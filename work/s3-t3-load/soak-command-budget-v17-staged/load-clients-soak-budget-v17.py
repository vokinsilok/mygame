#!/usr/bin/env python3
"""T3: реальные native NGO клиенты, ramp5→10→25→50, bounded load/8h soak. Только S3 QA."""
import argparse
import asyncio
from collections import Counter, deque
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import secrets
import signal
import stat
import sys
import time
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]


def module(name, file):
    spec = importlib.util.spec_from_file_location(name, file)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


native = module('s3_load_native', ROOT / 'work/s3-t3-load/soak-command-budget-v17-staged/gameplay-probe-step5-v17.py')
startup_policy_path = ROOT / 'work/s3-t3-load/native-first-response30-staged/bind-startup30.py'
if hashlib.sha256(startup_policy_path.read_bytes()).hexdigest() != 'b758431c5175e355c6a707302405424717dde38e5c7236f2941a12e4d53f6b57':
    raise ValueError('PINNED_ACCEPTED_STARTUP_POLICY_REQUIRED')
startup_policy = module('s3_load_accepted_startup30', startup_policy_path)
native.NativeClient = startup_policy.bind(native)
metrics = module('s3_load_metrics', ROOT / 'tools/s3/load-metrics.py')
PURPOSE = native.PURPOSE
TRAFFIC_PROFILE = 'perimeter14-fifo-storage-v13-head-wake-wait-refresh-cleanup-parking-resource-audit-busy-retry-start-clock-workers-client1-server2-host-receipt-clock-exact-world-view-retry-lease-confirmation-first-valid-response-startup30'
HOST_CLOCK_MAX_SKEW_SECONDS = 5  # Прежний порог wall/monotonic audit collectors.
PARTICIPANT_BUSY_ERROR = 'Участник занят другим действием. Повторите позже'
WORLD_VIEW_BUSY_ERROR = 'Мир занят. Повторите действие'
REQUEST_ATTEMPT_LIMIT = 4
REQUEST_RETRY_DELAY_SECONDS = .25
REQUEST_LOGICAL_TIMEOUT_SECONDS = 25
TRAFFIC_LAYOUT_SHA256 = '44634eca5f3da423d9c669fcc3e4eb25e7cae7e1f6d25877134a25f008784f64'
TRAFFIC_BOUNDS_SHA256 = 'ee664241e5bd225bbfcf7e3c01de3409dbcb2356f428758326d428371f7feed9'
STORAGE_PERIMETER_POSES = {**{i: (-7.5 + i * 1.5, -3.0) for i in range(11)},
                           21: (7.5, -1.5), 32: (7.5, 0.0), 42: (7.5, 1.5)}
STORAGE_ORDINALS = tuple(STORAGE_PERIMETER_POSES)
STORAGE_EAST_APPROACH = ((7.75, 3.25), (7.75, 5.5), (7.25, 6.0), (6.5, 7.0), (6.0, 6.0))


def number(value, code='NATIVE_NUMERIC_FIELD_INVALID'):
    if not metrics.finite(value):
        raise ValueError(code)
    return value


def safe_error(error):
    value = str(error)
    return value if isinstance(error, ValueError) and re.fullmatch(r'[A-Z_]{3,96}', value) else 'LOAD_CONTROLLER_FAILED'


class RestQueue:
    """FIFO, максимум4 реальных спящих; ожидающие продолжают свой игровой цикл."""
    def __init__(self, count):
        self.limit = min(4, count)
        self.waiting = deque()
        self.sleeping = set()

    def claim(self, ordinal):
        if ordinal in self.sleeping:
            return False
        if ordinal not in self.waiting and ordinal not in self.sleeping:
            self.waiting.append(ordinal)
        if len(self.sleeping) < self.limit and self.waiting[0] == ordinal:
            self.waiting.popleft()
            self.sleeping.add(ordinal)
            return True
        return False

    def release(self, ordinal):
        self.sleeping.discard(ordinal)


class ServiceQueue:
    """FIFO одного storage подхода; claim не ждёт, отказ возврата закрывает очередь."""
    def __init__(self, count):
        if not 1 <= count <= 50:
            raise ValueError('SERVICE_QUEUE_POPULATION_INVALID')
        self.capacity = count
        self.waiting = deque()
        self.owner = None
        self.failed_closed = False
        self.grants = self.returns = self.return_failures = self.max_pending = 0
        self.head_wakes = [asyncio.Event() for _ in range(count)]

    def notify_head(self):
        # Уведомление уровня, не передача grant; ordinal0 остаётся обычным owner.
        if not self.failed_closed and self.owner is None and self.waiting:
            self.head_wakes[self.waiting[0]].set()

    def enqueue(self, ordinal):
        if self.failed_closed or not 0 <= ordinal < self.capacity:
            raise ValueError('SERVICE_QUEUE_UNAVAILABLE')
        if ordinal == self.owner or ordinal in self.waiting:
            return
        if len(self.waiting) + (self.owner is not None) >= self.capacity:
            raise ValueError('SERVICE_QUEUE_CAPACITY_EXCEEDED')
        self.waiting.append(ordinal)
        self.max_pending = max(self.max_pending, len(self.waiting))
        self.notify_head()

    def claim(self, ordinal):
        if self.failed_closed:
            raise ValueError('SERVICE_QUEUE_RETURN_FAILED')
        if self.owner is not None or not self.waiting or self.waiting[0] != ordinal:
            return False
        self.head_wakes[ordinal].clear()
        self.owner = self.waiting.popleft()
        self.grants += 1
        return True

    def release(self, ordinal, returned):
        if self.owner != ordinal:
            raise ValueError('SERVICE_QUEUE_OWNER_MISMATCH')
        if returned:
            self.returns += 1
        else:
            self.return_failures += 1
            self.failed_closed = True
        self.owner = None
        if returned:
            self.notify_head()

    def summary(self):
        return {'capacity': self.capacity, 'concurrent_service_limit': 1,
                'pending_ordinals': list(self.waiting), 'owner_ordinal': self.owner,
                'failed_closed': self.failed_closed, 'grants': self.grants,
                'actual_returns': self.returns, 'return_failures': self.return_failures,
                'maximum_queued': self.max_pending}


class Actor:
    def __init__(self, args, values, row, credential, evidence, namespace, rest_queue, service_queue):
        self.args, self.values, self.row = args, values, row
        self.ordinal = row['ordinal']
        self.directory = native.isolated.run_path(args.run) / 'private' / ('native-' + uuid.uuid4().hex)
        self.directory.mkdir(mode=0o700)
        self.client = native.NativeClient(args, values, self.directory, credential, row['account_id'])
        self.sequence, self.owner, self.latest, self.latest_full, self.last_step = -1, '', None, None, None
        self._native_terminal_task = None
        self._native_control_unusable = False
        self.cancelled_terminal_proof = None
        self.history = deque(maxlen=128)
        self.clock_wall_anchor, self.clock_mono_anchor = time.time(), time.monotonic()
        self.clock_last_mono = self.clock_mono_anchor
        self.host_clock_skew_max_seconds = 0
        self.network_clock_backsteps = self.network_clock_backstep_max_seconds = 0
        self.network_clock_backstep_first = self.network_clock_backstep_last = None
        self.last_activity = None
        self.steps = deque(maxlen=8)
        self.counts = Counter()
        self.request_busy_counts = Counter()
        self.request_busy_actions = {key: Counter() for key in ('rejections', 'retry_attempts', 'successful_requests')}
        self.request_busy_first_rejection = self.request_busy_first_success = None
        self.request_terminal_error = None
        self._validated_request_step = None
        self._request_proof_paths = set()
        self.expenses = self.fees = 0
        self.supply_use_acks = {}
        self.last_supply_uid = None
        self.namespace = namespace
        self.failure = None
        self.evidence = evidence
        self.initial_money = None
        self.initial_material = None
        self.initial_material_quantity = None
        self.final_snapshot = None
        self.cleanup_started = self.cleanup_complete = False
        self.cleanup_started_at = self.cleanup_completed_at = None
        self.cleanup_snapshots = []
        self.completed_commands = self.movement_metres = 0
        self.started = False
        self.rest_queue = rest_queue
        self.rest_phase = 'awake'
        self.rest_phase_since = 0
        self.sleep_cycles = 0
        self.sleep_seconds = 0
        self.sleep_events = deque(maxlen=32)
        self.service_queue = service_queue
        self.storage_role = self.ordinal in STORAGE_ORDINALS
        self.storage_pending = False
        self.storage_phase = 'idle'
        self.storage_wait_started = None
        self.storage_wait_seconds = self.storage_max_wait_seconds = 0
        self.storage_deposits = self.storage_withdrawals = self.storage_cycles = 0
        self.storage_first_completed_at = None
        self.storage_completion_times = []
        self.storage_actual_returned = None
        self.storage_failure = None

    def observe(self):
        path = self.directory / 'status.json'
        if not path.exists():
            return None
        return self.ingest(native.read_private(path))

    def host_clock_sample(self):
        wall, mono = time.time(), time.monotonic()
        if (not metrics.finite(wall) or not metrics.finite(mono)
                or mono < self.clock_mono_anchor or mono < self.clock_last_mono):
            raise ValueError('HOST_CAPTURE_CLOCK_INVALID')
        skew = abs((wall - self.clock_wall_anchor) - (mono - self.clock_mono_anchor))
        self.host_clock_skew_max_seconds = max(self.host_clock_skew_max_seconds, skew)
        if skew > HOST_CLOCK_MAX_SKEW_SECONDS:
            raise ValueError('HOST_WALL_MONOTONIC_DIVERGENCE')
        self.clock_last_mono = mono
        return wall, mono

    def ingest(self, row):
        # Actual status/step: NGO clock — диагностика, прогресс измеряет host receipt time.
        wall, receipt_mono = self.host_clock_sample()
        if (row.get('purpose') != PURPOSE or row.get('run_id') != self.values['run_id']
                or row.get('server_id') != self.values['server'] or row.get('version') != native.PROFILE
                or row.get('protocol') != 204 or not metrics.finite(row.get('unix_seconds'))
                or not -.5 <= wall - row['unix_seconds'] <= self.args.status_interval + 3):
            raise ValueError('NATIVE_STATUS_IDENTITY_OR_FRESHNESS')
        if row.get('failure'):
            raise ValueError('NATIVE_PROBE_FAILED')
        # Старый periodic status не заменяет более свежее состояние/прогресс команды.
        if self.latest and row['unix_seconds'] < self.latest['unix_seconds']:
            return self.latest
        if self.owner and row.get('owner_public_id') != self.owner:
            raise ValueError('NATIVE_OWNER_CHANGED')
        if row.get('ready') is not True:
            if self.owner:
                raise ValueError('NATIVE_READY_LOST')
            return row
        if self.args.rest_profile:
            fatigue = number(row.get('fatigue'), 'REST_FATIGUE_NOT_OBSERVED')
            if not 0 <= fatigue <= 100:
                raise ValueError('REST_FATIGUE_INVALID')
        inp, position = row.get('network_input', {}), row.get('current_position', {})
        server_clock = number(inp.get('server_time'), 'NATIVE_SERVER_CLOCK_INVALID')
        if server_clock < 0:
            raise ValueError('NATIVE_SERVER_CLOCK_INVALID')
        current = (row['unix_seconds'], number(inp.get('accepted')), server_clock,
                   number(position.get('x')), number(position.get('z')), number(row.get('frame')), receipt_mono)
        if self.latest:
            previous = self.latest
            old_accepted = number(previous['network_input'].get('accepted'))
            old_frame = number(previous.get('frame'))
            if current[1] < old_accepted or current[5] < old_frame:
                raise ValueError('NATIVE_COUNTER_REGRESSION')
            old_clock = number(previous['network_input'].get('server_time'))
            if current[2] < old_clock:
                step = old_clock - current[2]
                proof = {'before_unix': previous['unix_seconds'], 'after_unix': current[0],
                         'before_accepted': old_accepted, 'after_accepted': current[1],
                         'before_frame': old_frame, 'after_frame': current[5],
                         'before_server_time': old_clock, 'after_server_time': current[2],
                         'backstep_seconds': step, 'receipt_monotonic': receipt_mono}
                self.network_clock_backsteps += 1
                self.network_clock_backstep_max_seconds = max(self.network_clock_backstep_max_seconds, step)
                if self.network_clock_backstep_first is None:
                    self.network_clock_backstep_first = proof
                self.network_clock_backstep_last = proof
        new_frame = (not self.history or current[5] > self.history[-1][5])
        new_capture = (not self.history or current[0] > self.history[-1][0])
        if self.history and new_frame and new_capture:
            old = self.history[-1]
            distance = math.hypot(current[3] - old[3], current[4] - old[4])
            if distance > max(4, (current[0] - old[0]) * 7):
                raise ValueError('AUTHORITATIVE_POSITION_JUMP')
            self.movement_metres += distance
        if new_frame and new_capture:
            self.history.append(current)
        self.latest = row
        return row

    def active(self, now):
        row = self.latest or {}
        wall, receipt_now = self.host_clock_sample()
        age = wall - row['unix_seconds'] if row else None
        points = [point for point in self.history if point[6] >= receipt_now - 60]
        accepted = points[-1][1] - points[0][1] if len(points) > 1 else 0
        server = points[-1][2] - points[0][2] if len(points) > 1 else 0  # Диагностика исходного NGO clock.
        receipt = points[-1][6] - points[0][6] if len(points) > 1 else 0
        frames = points[-1][5] - points[0][5] if len(points) > 1 else 0
        motion = sum(math.hypot(b[3] - a[3], b[4] - a[4]) for a, b in zip(points, points[1:]))
        hz = self.input_hz()
        bits = {'row': bool(row), 'ready': row.get('ready') is True, 'life0': row.get('life') == 0,
                'awake': row.get('sleeping') is not True, 'arrival_clear': row.get('arrival_selection_allowed') is not True,
                'control_clear': row.get('s3_control_blocked') is not True,
                'fresh': age is not None and age <= self.args.status_interval + 3,
                'points': len(points) > 1, 'input_hz': hz >= self.args.min_input_hz,
                'accepted': accepted > 0, 'host_receipt_time': receipt > 0, 'frame': frames > 0,
                'motion': motion >= .15, 'view': self.counts['view'] > 0}
        result = all(bits.values())
        position = row.get('current_position')
        near = self.near_cluster() if isinstance(position, dict) and all(metrics.finite(position.get(k)) for k in ('x', 'z')) else None
        self.last_activity = {'ordinal': self.ordinal, 'active': result, 'evaluated_unix_seconds': wall,
            'bits': bits, 'latest_unix_seconds': row.get('unix_seconds'), 'latest_age_seconds': age,
            'window_points': len(points), 'window_first_unix': points[0][0] if points else None,
            'window_last_unix': points[-1][0] if points else None, 'motion_metres': motion,
            'accepted_delta': accepted, 'server_time_delta': server, 'frame_delta': frames,
            'host_receipt_span_seconds': receipt, 'input_hz_clock': 'host_monotonic_receipt_new_frames',
            'input_hz': hz, 'view_count': self.counts['view'], 'near_cluster': near,
            'state': {key: row.get(key) for key in ('ready', 'life', 'sleeping', 'arrival_selection_allowed', 's3_control_blocked')}}
        return result

    def input_hz(self):
        _, receipt_now = self.host_clock_sample()
        points = [point for point in self.history if point[6] >= receipt_now - 60]
        if len(points) < 2 or points[-1][6] <= points[0][6]:
            return 0
        return (points[-1][1] - points[0][1]) / (points[-1][6] - points[0][6])

    def near_cluster(self):
        if not self.latest:
            return False
        pos = self.latest['current_position']
        return math.hypot(pos['x'] - self.args.cluster_x, pos['z'] - self.args.cluster_z) <= 10

    def in_cluster(self):
        return self.ordinal < self.args.cluster and self.near_cluster()

    def sleeping_active(self):
        if (not self.latest or self.latest.get('sleeping') is not True or self.latest.get('life') != 0
                or self.rest_phase not in {'sleep_requested', 'sleeping', 'wake_requested'}):
            return False
        points = list(self.history)
        return (len(points) > 1 and points[-1][6] > points[-2][6]
                and points[-1][1] > points[-2][1] and points[-1][5] > points[-2][5])

    def rest_transition(self, now):
        if not self.latest or self.latest.get('life') != 0 or self.latest.get('ready') is not True:
            return False
        elapsed = now - self.rest_phase_since
        return ((self.rest_phase in {'sleep_requested', 'wake_requested'} and elapsed <= 25)
                or (self.rest_phase == 'resuming' and self.latest.get('sleeping') is False and elapsed <= 45))

    async def command(self, kind, timeout=25, existing=False, _allow_request_error=False, **payload):
        if self._native_control_unusable or self._native_terminal_task is not None:
            raise ValueError('NATIVE_CONTROL_CHANNEL_NOT_TERMINAL')
        if _allow_request_error and kind != 'request':
            raise ValueError('NATIVE_REQUEST_RETRY_KIND_INVALID')
        if self.sequence >= self.args.probe_command_limit - 2:
            raise ValueError('COMMAND_BUDGET_EXHAUSTED')
        self.sequence += 1
        if kind == 'request' and 'operation' in payload:
            operation = payload['operation']
            try:
                parsed = uuid.UUID(operation) if type(operation) is str else None
            except ValueError:
                parsed = None
            if parsed is None or parsed.int == 0 or str(parsed) != operation:
                raise ValueError('NATIVE_REQUEST_OPERATION_INVALID')
        elif kind in {'request', 'item-action'}:
            payload['operation'] = str(uuid.uuid5(self.namespace, f'{self.ordinal}:{self.sequence}:{kind}'))
        outgoing = dict(payload, purpose=PURPOSE, run_id=self.values['run_id'], server_id=self.values['server'],
                        sequence=self.sequence, expected_owner=self.owner, kind=kind,
                        expires_unix_seconds=time.time() + min(29, timeout))
        if not existing:
            native.write_private(self.directory / 'control.json', outgoing)
        until = time.monotonic() + timeout + self.args.status_interval + 1
        step = self.directory / f'step-{self.sequence:04}.json'
        # Dispatch выше синхронный: отмена на первом await уже относится к реально отправленному control.
        terminal = asyncio.create_task(self._await_control_terminal(kind, payload, _allow_request_error, until, step))
        self._native_terminal_task = terminal
        try:
            return await self._bounded_control_terminal(terminal, until)
        except asyncio.CancelledError:
            try:
                # Тот же исходный command deadline; ни нового sequence, ни продления срока.
                full = await self._bounded_control_terminal(terminal, until)
                if self.cancelled_terminal_proof is not None:
                    raise ValueError('CANCELLED_TERMINAL_PROOF_BUDGET_EXHAUSTED')
                # ONE byteexact CreateNew copy/actor: Probe вправе заменить current step после expiry.
                # Никакого business-success/cycle credit/retry; native action counters сохраняют факт.
                descriptor = os.open(step, os.O_RDONLY | os.O_NOFOLLOW)
                with os.fdopen(descriptor, 'rb') as receipt:
                    raw = receipt.read(native.LIMIT + 1)
                if len(raw) > native.LIMIT or json.loads(raw) != full:
                    raise ValueError('CANCELLED_TERMINAL_RAW_MISMATCH')
                pinned = self.directory / 'cancelled-terminal.json'
                descriptor = os.open(pinned, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
                with os.fdopen(descriptor, 'wb') as receipt:
                    receipt.write(raw)
                self.cancelled_terminal_proof = {
                    'path': str(pinned), 'source_path': str(step), 'sha256': hashlib.sha256(raw).hexdigest(),
                    'sequence': full['sequence'], 'kind': kind, 'operation': payload.get('operation'),
                    'status': full['status'], 'caller_cancelled': True}
            except BaseException:
                # Fatal/нет terminal/repeated cancellation: никакого reverse в этот канал.
                self._native_control_unusable = True
            raise
        except BaseException:
            self._native_control_unusable = True
            raise
        finally:
            if terminal.done():
                self._native_terminal_task = None

    async def _bounded_control_terminal(self, terminal, until):
        done, _ = await asyncio.wait((terminal,), timeout=max(0, until - time.monotonic()))
        if not done or time.monotonic() >= until:
            self._native_control_unusable = True
            terminal.cancel()  # Отменён только reader/tick task; Native остановит прежний owned cleanup.
            raise ValueError('NATIVE_COMMAND_DEADLINE')
        return terminal.result()

    async def _await_control_terminal(self, kind, payload, _allow_request_error, until, step):
        while time.monotonic() < until:
            await self.client.tick()
            if time.monotonic() >= until:
                raise ValueError('NATIVE_COMMAND_DEADLINE')
            self.observe()
            if step.exists():
                full = native.read_private(step)
                if (full.get('sequence') != self.sequence or full.get('complete') is not True
                        or full.get('purpose') != PURPOSE or full.get('run_id') != self.values['run_id']
                        or full.get('server_id') != self.values['server'] or full.get('version') != native.PROFILE
                        or full.get('protocol') != 204 or full.get('ready') is not True
                        or (self.owner and full.get('owner_public_id') != self.owner)):
                    raise ValueError('NATIVE_STEP_IDENTITY_MISMATCH')
                expected = {'snapshot': 'snapshot_ready', 'move': 'movement_arrived', 'request': 'response_received',
                            'item-action': 'item_action_confirmed', 'wait': 'wait_complete'}[kind]
                action = payload.get('action')
                allowed = ({'wake_observed', 'wake_already_awake'} if action == 'Wake'
                           else {'sleep_observed'} if action == 'Sleep' else {expected})
                if kind == 'request' and _allow_request_error:
                    allowed.add('response_error')
                if full.get('failure') or full.get('status') not in allowed:
                    raise ValueError('NATIVE_ACTION_FAILED')
                if kind == 'request' and _allow_request_error:
                    response = full.get('response')
                    if not isinstance(response, dict) or response.get('operation') != payload['operation']:
                        raise ValueError('NATIVE_REQUEST_OPERATION_MISMATCH')
                    # Снимок байтов сохраняется до следующего await: Probe вправе заменить current step при expiry.
                    descriptor = os.open(step, os.O_RDONLY | os.O_NOFOLLOW)
                    with os.fdopen(descriptor, 'rb') as receipt:
                        info = os.fstat(receipt.fileno())
                        if (not stat.S_ISREG(info.st_mode) or stat.S_IMODE(info.st_mode) != 0o600
                                or info.st_uid != os.getuid() or info.st_nlink > 1
                                or not 2 <= info.st_size <= native.LIMIT):
                            raise ValueError('REQUEST_PROOF_FILE_INVALID')
                        raw = receipt.read(native.LIMIT + 1)
                    if len(raw) > native.LIMIT or json.loads(raw) != full:
                        raise ValueError('REQUEST_PROOF_RAW_MISMATCH')
                    self._validated_request_step = (full, raw)
                if action in {'Sleep', 'Wake'}:
                    if full.get('response', {}).get('ack_observed') is not False:
                        raise ValueError('REST_RECEIPT_MUST_NOT_BE_CLAIMED')
                    if full.get('sleeping') is not (action == 'Sleep'):
                        raise ValueError('REST_SLEEPING_TRANSITION_NOT_OBSERVED')
                self.ingest(full)
                self.last_step = full
                if 'inventory' in full:
                    self.latest_full = full
                    self.check_inventory(full)
                elif kind not in {'move', 'wait', 'menu', 'arrival'}:
                    raise ValueError('FULL_COMMAND_RESPONSE_MISSING')
                self.completed_commands += 1
                if full.get('status') != 'response_error':
                    self.counts[payload.get('action', kind)] += 1
                if len(self.steps) == self.steps.maxlen:
                    # Только валидированные собственные replies; непрочитанный failed/current сохранён.
                    self.steps.popleft().unlink(missing_ok=True)
                self.steps.append(step)
                return full
            await asyncio.sleep(.1)
        raise ValueError('NATIVE_COMMAND_DEADLINE')

    @staticmethod
    def check_inventory(full):
        items = full.get('inventory')
        if not isinstance(items, list):
            raise ValueError('INVENTORY_NOT_OBSERVED')
        identifiers = []
        for item in items:
            identifiers.append(str(uuid.UUID(item['id'])))
            if type(item.get('quantity')) is not int or item['quantity'] <= 0:
                raise ValueError('ITEM_QUANTITY_INVALID')
        if len(identifiers) != len(set(identifiers)):
            raise ValueError('DUPLICATE_ITEM_UID')

    def pin_request_busy_step(self, full, operation, raw=None):
        if raw is None:
            validated, raw = self._validated_request_step
            if validated != full:
                raise ValueError('REQUEST_PROOF_VALIDATED_STEP_MISMATCH')
        if len(raw) > native.LIMIT or json.loads(raw) != full:
            raise ValueError('REQUEST_PROOF_RAW_MISMATCH')
        step = self.directory / f'step-{full["sequence"]:04}.json'
        pinned = self.directory / f'request-proof-{full["sequence"]:04}.json'
        if pinned in self._request_proof_paths:
            if native.read_private(pinned) != full or pinned.read_bytes() != raw:
                raise ValueError('REQUEST_PROOF_EXISTING_BYTES_MISMATCH')
        else:
            # FIRST busy, его success и terminal error: максимум три независимых immutable доказательства на actor.
            if len(self._request_proof_paths) >= 3:
                raise ValueError('REQUEST_PROOF_BUDGET_EXHAUSTED')
            descriptor = os.open(pinned, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
            with os.fdopen(descriptor, 'wb') as receipt:
                receipt.write(raw)
            self._request_proof_paths.add(pinned)
        return {'path': str(pinned), 'source_path': str(step), 'sha256': hashlib.sha256(raw).hexdigest(),
                'sequence': full['sequence'], 'operation': operation}

    async def request(self, action, **args):
        # UUID совпадает с прежней ПЕРВОЙ command(request); на retries меняется только control sequence.
        operation = str(uuid.uuid5(self.namespace, f'{self.ordinal}:{self.sequence + 1}:request'))
        deadline = time.monotonic() + REQUEST_LOGICAL_TIMEOUT_SECONDS
        last_error, last_error_raw, successful = None, None, False
        try:
            for attempt in range(REQUEST_ATTEMPT_LIMIT):
                remaining = deadline - time.monotonic()
                if remaining <= 0:
                    raise ValueError('NATIVE_COMMAND_DEADLINE')
                if attempt:
                    if self.sequence >= self.args.probe_command_limit - 2:
                        raise ValueError('COMMAND_BUDGET_EXHAUSTED')
                    self.request_busy_counts['retry_attempts'] += 1
                    self.request_busy_actions['retry_attempts'][action] += 1
                full = await self.command('request', timeout=remaining, _allow_request_error=True,
                                          operation=operation, action=action, args=args)
                if full['status'] == 'response_received':
                    successful = True
                    if attempt:
                        self.request_busy_counts['successful_requests'] += 1
                        self.request_busy_actions['successful_requests'][action] += 1
                    if (self.request_busy_first_rejection is not None
                            and self.request_busy_first_rejection['operation'] == operation
                            and self.request_busy_first_success is None):
                        self.request_busy_first_success = self.pin_request_busy_step(full, operation)
                    return full
                if full['status'] == 'response_error':
                    last_error = full
                    validated, last_error_raw = self._validated_request_step
                    if validated != full:
                        raise ValueError('REQUEST_PROOF_VALIDATED_STEP_MISMATCH')
                error = full['response'].get('error')
                if error != PARTICIPANT_BUSY_ERROR and not (action == 'view' and error == WORLD_VIEW_BUSY_ERROR):
                    raise ValueError('NATIVE_ACTION_FAILED')
                if error == WORLD_VIEW_BUSY_ERROR:
                    self.request_busy_counts['world_view_rejections'] += 1
                self.request_busy_counts['rejections'] += 1
                self.request_busy_actions['rejections'][action] += 1
                if self.request_busy_first_rejection is None:
                    self.request_busy_first_rejection = self.pin_request_busy_step(full, operation)
                if attempt + 1 == REQUEST_ATTEMPT_LIMIT:
                    raise ValueError('NATIVE_ACTION_FAILED')
                if deadline - time.monotonic() <= REQUEST_RETRY_DELAY_SECONDS:
                    raise ValueError('NATIVE_COMMAND_DEADLINE')
                await asyncio.sleep(REQUEST_RETRY_DELAY_SECONDS)
        finally:
            if not successful and last_error is not None:
                proof = self.pin_request_busy_step(last_error, operation, last_error_raw)
                self.request_terminal_error = dict(proof, status=last_error['status'])

    async def start(self):
        if self.started or self.client.proc is not None:
            raise ValueError('NATIVE_START_ONCE')
        # 12s heartbeat начинается с запуска этого actor, независимо от задержки его batch.
        self.client.last_pong = time.monotonic()
        native.write_private(self.directory / 'control.json', dict(purpose=PURPOSE, run_id=self.values['run_id'],
            server_id=self.values['server'], sequence=0, expected_owner='', kind='snapshot',
            expires_unix_seconds=time.time() + 29))
        # start() считывает заранее существующий control. command() ниже сохраняет его immutable.
        await asyncio.wait_for(self.client.start(), 25)
        self.started = True
        initial = await self.command('snapshot', existing=True)
        self.owner = initial['owner_public_id']
        if not self.owner:
            raise ValueError('OWNER_IDENTITY_MISSING')
        if initial.get('arrival_selection_allowed'):
            await self.request('spawn-select', point='continue', kit='base')
        if initial.get('sleeping'):
            await self.command('item-action', action='Wake')
        await self.request('view')
        await self.move(0)
        self.initial_money = number(self.latest_full.get('money'))
        self.initial_material = next((item['id'] for item in self.latest_full['inventory'] if item.get('template') == 17), None)
        if not self.initial_material:
            raise ValueError('SYNTHETIC_MATERIAL_NOT_AVAILABLE')
        self.initial_material_quantity = next(item['quantity'] for item in self.latest_full['inventory'] if item['id'] == self.initial_material)

    async def move(self, turn):
        direction = 1 if turn % 2 else -1
        await self.command('move', x=self.row['x'] + direction * .3,
                           z=self.row['z'], tolerance=.08, sprint=False)

    async def nourish(self):
        for metric, template, catalog in (('thirst', 10, 'Water'), ('hunger', 9, 'Food')):
            if number(self.latest_full.get(metric)) >= 60:
                continue
            item = next((row for row in self.latest_full['inventory'] if row.get('template') == template), None)
            if item is None:
                if self.args.rest_profile:
                    raise ValueError('INITIAL_SURVIVAL_SUPPLIES_EXHAUSTED')
                # Обычный путь к торговцу; исходный маршрут восстанавливается следующим move.
                await self.command('move', x=self.args.trader_x, z=self.args.trader_z, tolerance=.5, sprint=False)
                view = await self.request('view')
                traders = view.get('owner_view', {}).get('traders', [])
                trader = next((row for row in traders if row.get('near') is True
                               and any(stock.get('id') == catalog and stock.get('sell') is True for stock in row.get('rows', []))), None)
                if trader is None:
                    raise ValueError('SURVIVAL_TRADER_UNAVAILABLE')
                quote = (await self.request('shop-quote', trader=trader['id'], catalog=catalog, quantity=1))['response']['detail']['trade']
                total = number(quote.get('Total'))
                await self.request('shop-buy', trader=trader['id'], catalog=catalog, quantity=1, token=quote['Token'])
                self.expenses += total
                await asyncio.sleep(.3)
                await self.command('snapshot')
                item = next((row for row in self.latest_full['inventory'] if row.get('template') == template), None)
                if item is None:
                    raise ValueError('PURCHASED_SUPPLY_NOT_OBSERVED')
            before = number(self.latest_full.get(metric))
            pre_quantity, pre_water_ml = item['quantity'], None
            if template == 10:
                water_charge = item.get('charge')
                if (type(water_charge) not in (int, float) or not metrics.finite(water_charge)
                        or water_charge <= 0 or int(water_charge) != water_charge):
                    raise ValueError('SUPPLY_WATER_ML_INVALID')
                pre_water_ml = int(water_charge)
            await self.command('item-action', action='Hands', item=item['id'])
            use_ack = await self.command('item-action', action='Use', item=item['id'])
            # Use ack подтверждает постановку action, физиология — только завершение её таймера.
            for _ in range(3):
                observed = await self.command('wait', seconds=5, timeout=8)
                if number(observed.get(metric)) > before:
                    break
            else:
                raise ValueError('SUPPLY_EFFECT_NOT_OBSERVED')
            await self.command('snapshot')
            operation = use_ack['last_action_operation']
            aggregate = self.supply_use_acks.get(item['id'])
            if aggregate is None:
                aggregate = {'Template': template, 'confirmedUseCount': 0, 'expected_food_units': 0,
                             'expected_water_ml': 0, 'first_preQuantity': pre_quantity}
                if pre_water_ml is not None:
                    aggregate['first_preWaterMl'] = pre_water_ml
                self.supply_use_acks[item['id']] = aggregate
            elif aggregate['Template'] != template:
                raise ValueError('SUPPLY_UID_TEMPLATE_CHANGED')
            aggregate['confirmedUseCount'] += 1
            aggregate['expected_food_units'] += 1 if template == 9 else 0
            aggregate['expected_water_ml'] += min(250, pre_water_ml) if template == 10 else 0
            aggregate['last_confirmed_operation'] = operation
            self.last_supply_uid = item['id']

    async def rest(self, stop):
        fatigue = number(self.latest.get('fatigue'), 'REST_FATIGUE_NOT_OBSERVED')
        if fatigue < 70 and self.rest_phase != 'queued':
            return
        if fatigue >= 95:
            raise ValueError('REST_FATIGUE_SAFETY_CAP')
        self.rest_phase = 'queued'
        if not self.rest_queue.claim(self.ordinal):
            return
        before = fatigue
        sleep_started = None
        finished = None
        wait_budget_exhausted = False
        self.rest_phase, self.rest_phase_since = 'sleep_requested', time.monotonic()
        try:
            asleep = await self.command('item-action', action='Sleep')
            before = number(asleep.get('fatigue'), 'REST_FATIGUE_NOT_OBSERVED')
            sleep_started = time.monotonic()
            self.rest_phase, self.rest_phase_since = 'sleeping', sleep_started
            wait_polls = 0
            while time.monotonic() - sleep_started < 90 and not stop.is_set():
                if self.args.probe_command_limit == 65536 and wait_polls >= 8:
                    wait_budget_exhausted = True
                    raise ValueError('REST_WAIT_COMMAND_BUDGET_EXHAUSTED')
                wait_polls += 1
                seconds = min(20, 90 - (time.monotonic() - sleep_started))
                observed = await self.command('wait', seconds=max(.01, seconds), timeout=min(25, seconds + 4))
                if observed.get('sleeping') is not True or observed.get('life') != 0:
                    raise ValueError('REST_SLEEP_INTERRUPTED')
                finished = observed
        finally:
            # Обычный Wake даже при окончании interval; сохранённое тело не heal/reset.
            self.rest_phase, self.rest_phase_since = 'wake_requested', time.monotonic()
            awake = await self.command('item-action', action='Wake')
            self.rest_queue.release(self.ordinal)
            self.rest_phase, self.rest_phase_since = 'resuming', time.monotonic()
            if sleep_started is not None:
                seconds = time.monotonic() - sleep_started
                after = number(awake.get('fatigue'), 'REST_FATIGUE_NOT_OBSERVED')
                self.sleep_seconds += seconds
                complete = not wait_budget_exhausted and seconds >= 89 and finished is not None
                self.sleep_events.append({'seconds': round(seconds, 3), 'fatigue_before': before,
                    'fatigue_after': after, 'sleep_nv_observed': True, 'awake_nv_observed': True,
                    'operation_receipt_claimed': False, 'complete': complete})
                if complete:
                    if before - after < seconds * .15:
                        raise ValueError('REST_FATIGUE_RECOVERY_NOT_OBSERVED')
                    self.sleep_cycles += 1

    async def cycle(self, turn, peers, measured, stop):
        if self.latest and self.latest.get('life') != 0:
            # Смерть разрывает непрерывный active interval; не заменяется мёртвым bot/fixture refill.
            raise ValueError('LIFE_CHANGED_ACTIVE_INTERVAL_BROKEN')
        if self.args.rest_profile and measured:
            if self.rest_phase == 'resuming' and self.active(time.monotonic()):
                self.rest_phase = 'awake'
            if self.latest.get('sleeping') is True:
                raise ValueError('UNSCHEDULED_SLEEP')
            if self.rest_phase != 'resuming':
                await self.rest(stop)
        elif self.latest and self.latest.get('sleeping') is True:
            if measured:
                raise ValueError('SLEEP_CHANGED_STRICT_AWAKE_INTERVAL')
            await self.command('item-action', action='Wake')
        if stop.is_set():
            return
        await self.move(turn)
        if turn % 4 == self.ordinal % 4:
            await self.request('view')
            await self.nourish()
        if measured and len(peers) > 1 and turn % 12 == self.ordinal % 12:
            recipient = next(actor.owner for actor in peers if actor.ordinal == (self.ordinal + 1) % len(peers))
            quote = (await self.request('bank-quote', recipient=recipient, amount=1))['response']['detail']['transfer']
            if quote.get('RecipientPublicId') != recipient or quote.get('Amount') != 1:
                raise ValueError('TRANSFER_QUOTE_MISMATCH')
            fee = number(quote.get('Fee'))
            await self.request('bank-transfer', recipient=recipient, amount=1, token=quote['Token'])
            self.fees += fee
        if stop.is_set():
            return
        if (measured and self.storage_role
                and (self.storage_first_completed_at is None or turn % 16 == self.ordinal % 16)
                and self.initial_material and not self.storage_pending):
            self.service_queue.enqueue(self.ordinal)
            self.storage_pending = True
            self.storage_wait_started = time.monotonic()
            self.storage_phase = 'queued'
        # Latch остаётся после trigger: очередь не блокирует localmove/view/nourish/bank выше.
        if measured and self.storage_pending and self.service_queue.claim(self.ordinal):
            await self.storage_roundtrip(turn)

    async def storage_roundtrip(self, turn):
        waited = time.monotonic() - self.storage_wait_started
        self.storage_wait_seconds += waited
        self.storage_max_wait_seconds = max(self.storage_max_wait_seconds, waited)
        self.storage_wait_started = None
        self.storage_actual_returned = False
        returned = transactions_complete = False
        reached = []
        try:
            # Один обычный localmove перед свежим anchor ACK, включая пробуждение после idle.
            await self.move(turn)
            anchor = self.latest['current_position']
            x, z = number(anchor.get('x')), number(anchor.get('z'))
            expected = STORAGE_PERIMETER_POSES.get(self.ordinal)
            if (expected != (self.row['x'], self.row['z'])
                    or abs(x - self.row['x']) > .38001 or abs(z - self.row['z']) > .08001):
                raise ValueError('SERVICE_LOCAL_ANCHOR_MISMATCH')
            reached.append((x, z))
            # Выйти наружу, затем обойти сетку. Ни один маршрут не прорезает ряды тел.
            perimeter = ((x, -4.0), (9.0, -4.0), (9.0, 3.25)) if self.ordinal < 11 else ((9.0, z), (9.0, 3.25))
            self.storage_phase = 'outbound'
            for px, pz in (*perimeter, *STORAGE_EAST_APPROACH):
                await self.command('move', x=px, z=pz, tolerance=.08, sprint=False)
                reached.append((px, pz))
            self.storage_phase = 'transacting'
            item = self.initial_material
            deposited = await self.request('storage', command='DepositPersonal', point='storage-main', item=item)
            inventory = deposited.get('response', {}).get('inventory', {}).get('items')
            if not isinstance(inventory, list):
                raise ValueError('AUTHORITATIVE_INVENTORY_NOT_OBSERVED')
            if any(row['id'] == item for row in inventory):
                raise ValueError('MATERIAL_DEPOSIT_NOT_OBSERVED')
            self.storage_deposits += 1
            withdrawn = await self.request('storage', command='WithdrawPersonal', point='storage-main', item=item)
            inventory = withdrawn.get('response', {}).get('inventory', {}).get('items')
            if not isinstance(inventory, list):
                raise ValueError('AUTHORITATIVE_INVENTORY_NOT_OBSERVED')
            if not any(row['id'] == item and row.get('quantity') == self.initial_material_quantity for row in inventory):
                raise ValueError('MATERIAL_WITHDRAW_NOT_OBSERVED')
            self.storage_withdrawals += 1
            transactions_complete = True
        except BaseException as error:
            self.storage_failure = safe_error(error)
            raise
        finally:
            try:
                self.storage_phase = 'returning'
                # При interrupted outbound сначала возвращаемся к последней достигнутой точке.
                if not reached:
                    raise ValueError('SERVICE_RETURN_ANCHOR_NOT_OBSERVED')
                for px, pz in reversed(reached):
                    await self.command('move', x=px, z=pz, tolerance=.08, sprint=False)
                await self.move(turn)
                returned = self.storage_actual_returned = True
            except BaseException as error:
                self.storage_failure = self.storage_failure or safe_error(error)
                raise
            finally:
                # Никакого следующего grant до actual return; ошибка возврата fail-closed.
                self.service_queue.release(self.ordinal, returned)
                self.storage_phase = 'idle' if returned and transactions_complete else 'failed'
            if transactions_complete:
                # Timestamp только после подтверждённого reverse + обычного localmove выше.
                completed_at = time.monotonic()
                if self.storage_first_completed_at is None:
                    self.storage_first_completed_at = completed_at
                self.storage_completion_times.append(completed_at)
                self.storage_cycles += 1
                self.storage_pending = False

    async def park_after_cutoff(self):
        self.cleanup_started, self.cleanup_started_at = True, time.monotonic()
        await self.command('move', x=self.row['x'], z=self.row['z'], tolerance=.05, sprint=False, stance=2)
        await self.command('wait', seconds=1)
        prone = await self.command('snapshot')
        prone_stance = prone.get('owner_aim_projection', {}).get('stance')
        if type(prone_stance) is not int or prone_stance != 2:
            raise ValueError('CLEANUP_PRONE_NOT_OBSERVED')
        position = prone.get('current_position', {})
        px, pz = number(position.get('x')), number(position.get('z'))
        number(position.get('y'))
        # Нулевая XZ-дельта по свежему snapshot, обычный stance0; скорость/физика прежние.
        await self.command('move', x=px, z=pz, tolerance=.05, sprint=False, stance=0)
        await self.command('wait', seconds=1)
        for index in range(2):
            if index:
                await self.command('wait', seconds=1)
            full = await self.command('snapshot')
            stance = full.get('owner_aim_projection', {}).get('stance')
            position = full.get('current_position', {})
            if (type(stance) is not int or stance != 0
                    or full.get('life') != 0 or full.get('sleeping') is not False
                    or any(abs(number(position.get(axis)) - number(self.row.get(axis))) > .08
                           for axis in ('x', 'y', 'z'))):
                raise ValueError('CLEANUP_STANDING_CENTER_NOT_OBSERVED')
            step = self.directory / f'step-{self.sequence:04}.json'
            self.cleanup_snapshots.append({'path': str(step), 'sha256': hashlib.sha256(step.read_bytes()).hexdigest(),
                'sequence': full['sequence'], 'unix_seconds': full['unix_seconds'],
                'actual_position': dict(position), 'stance': stance})
            # Только эти 2 проверенных proof сохраняются; обычная deque8 и aggregate caps прежние.
            self.steps.remove(step)
        self.final_snapshot = full
        self.cleanup_complete, self.cleanup_completed_at = True, time.monotonic()

    def summary(self, coverage_deadline=None):
        return {'ordinal': self.ordinal, 'owner_public_id': self.owner, 'native_directory': str(self.directory),
                'commands': self.completed_commands, 'movement_metres': round(self.movement_metres, 3),
                'actions': dict(self.counts), 'fees': self.fees, 'purchases': self.expenses,
                'input_hz_clock': 'host_monotonic_receipt_new_frames',
                'host_clock_max_abs_skew_seconds': self.host_clock_skew_max_seconds,
                'network_clock_adjustments': {'backsteps': self.network_clock_backsteps,
                    'max_backstep_seconds': self.network_clock_backstep_max_seconds,
                    'first': self.network_clock_backstep_first, 'last': self.network_clock_backstep_last},
                'request_busy_retry': {key: self.request_busy_counts[key]
                    for key in ('rejections', 'retry_attempts', 'successful_requests', 'world_view_rejections')} | {
                    'actions': {key: dict(value) for key, value in self.request_busy_actions.items()},
                    'first_rejection': self.request_busy_first_rejection,
                    'same_operation_success': self.request_busy_first_success},
                'request_terminal_error': self.request_terminal_error,
                'cancelled_terminal': self.cancelled_terminal_proof,
                'supply_use_acks': self.supply_use_acks, 'last_supply_uid': self.last_supply_uid,
                'storage_role': self.storage_role, 'storage_phase': self.storage_phase,
                'storage_pending': self.storage_pending, 'storage_actual_returned': self.storage_actual_returned,
                'storage_deposits': self.storage_deposits, 'storage_withdrawals': self.storage_withdrawals,
                'storage_cycles': self.storage_cycles, 'storage_failure': self.storage_failure,
                'storage_first_completed_at_monotonic': self.storage_first_completed_at,
                'storage_cycles_within_deadline': sum(t <= coverage_deadline for t in self.storage_completion_times)
                    if coverage_deadline is not None else 0,
                'storage_cycles_after_deadline_or_drain': sum(t > coverage_deadline for t in self.storage_completion_times)
                    if coverage_deadline is not None else 0,
                'storage_queue_wait_seconds': round(self.storage_wait_seconds +
                    (time.monotonic() - self.storage_wait_started if self.storage_wait_started is not None else 0), 3),
                'storage_queue_max_wait_seconds': round(max(self.storage_max_wait_seconds,
                    time.monotonic() - self.storage_wait_started if self.storage_wait_started is not None else 0), 3),
                'rest_phase': self.rest_phase, 'sleep_cycles': self.sleep_cycles,
                'sleep_seconds': round(self.sleep_seconds, 3), 'sleep_events': list(self.sleep_events),
                'cleanup_started': self.cleanup_started, 'cleanup_complete': self.cleanup_complete,
                'cleanup_started_monotonic': self.cleanup_started_at,
                'cleanup_completed_monotonic': self.cleanup_completed_at, 'cleanup_snapshots': self.cleanup_snapshots,
                'failure': self.failure, 'cleanup': self.client.metrics}


def population(args, values):
    private = native.isolated.run_path(args.run) / 'private'
    result = native.read_private(private / 'population.json')
    rows = result.get('accounts')
    if (result.get('purpose') != PURPOSE or result.get('run_id') != values['run_id']
            or result.get('server_id') != values['server'] or result.get('seeded') is not True
            or not isinstance(rows, list) or len(rows) != 50):
        raise ValueError('SEEDED_POPULATION_REQUIRED')
    if (result.get('sustain_supplies') is not True or not re.fullmatch(r'[0-9a-f]{64}', values.get('load_sites_sha256', ''))
            or result.get('load_sites_sha256') != values['load_sites_sha256']
            or result.get('load_sites_scene_sha256') != values.get('load_sites_scene_sha256')):
        raise ValueError('VALIDATED_LOAD_LAYOUT_REQUIRED')
    if values['load_sites_sha256'] != TRAFFIC_LAYOUT_SHA256:
        raise ValueError('TRAFFIC_PROFILE_LAYOUT_MISMATCH')
    layout, _ = native.isolated.load_sites_report(private / 'load-sites.json', values['load_sites_sha256'])
    if layout['author_sha_before'][layout['scene']] != values['load_sites_scene_sha256']:
        raise ValueError('LOAD_LAYOUT_SCENE_MISMATCH')
    identities = set()
    for ordinal, row in enumerate(rows):
        if row.get('ordinal') != ordinal:
            raise ValueError('POPULATION_ORDINAL_MISMATCH')
        account = str(uuid.UUID(row['account_id']))
        if account in identities or uuid.UUID(account).int == 0:
            raise ValueError('POPULATION_IDENTITY_COLLISION')
        identities.add(account)
        for key in ('x', 'z'):
            number(row.get(key))
        expected = native.isolated.initial_position(ordinal, True, layout)
        if (any(abs(number(row.get(key)) - expected[i]) > .00001 for i, key in enumerate(('x', 'y', 'z')))
                or row.get('placement') != expected[3]):
            raise ValueError('LOAD_POPULATION_POSE_MISMATCH')
        if ordinal < args.cluster and any(math.hypot(p['x'] - args.cluster_x, p['z'] - args.cluster_z) > 10
                                         for p in (layout['poses'][ordinal][key] for key in ('center', 'minus', 'plus'))):
            raise ValueError('DESIGNATED_LOAD_CLUSTER_CENTER_INVALID')
        credential = native.read_private(private / f'client-{ordinal:02}.json', 2048)
        if (set(credential) != {'login', 'email', 'password'}
                or not re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
                or credential.get('email') != credential['login'] + '@invalid'
                or not re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', ''))):
            raise ValueError('S3_CREDENTIAL_SCHEMA')
        row = dict(row, credential=credential)
        if ordinal < args.count:
            yield row


def world_log(args, values):
    base = native.isolated.run_path(args.run)
    path = args.world_log.absolute()
    if path.parent != base / 'logs':
        raise ValueError('OWNED_WORLD_LOG_REQUIRED')
    owned = False
    for manifest in base.glob('runtime-*.json'):
        item = native.read_private(manifest, 16384)
        if (item.get('world_log') == str(path) and item.get('server_id') == values['server']
                and item.get('run_id') == values['run_id'] and item.get('run') == args.run
                and item.get('profile') == native.PROFILE and item.get('protocol_revision') == 204):
            owned = True
            break
    if not owned:
        raise ValueError('OWNED_RUNTIME_MANIFEST_REQUIRED')
    return metrics.WorldLogMetrics(path, values, require_paired=True, max_tick_age_ms=args.max_frame_ms)


async def run(args):
    values = native.isolated.load(args.run)
    if values.get('sustain_supplies') is not True or not re.fullmatch(r't3-(load|soak)-[a-z0-9][a-z0-9-]{0,35}', args.run):
        raise ValueError('NEW_VALIDATED_SUSTAIN_LOAD_STAND_REQUIRED')
    helper = (ROOT / 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs').read_text()
    minimum = re.findall(r'\btolerance\s*<\s*(\d*\.?\d+)f\b', helper)
    if len(minimum) != 1 or not 0 < float(minimum[0]) <= .08:
        raise ValueError('QA_HELPER_MOVE_TOLERANCE_008_REQUIRED')
    await asyncio.to_thread(native.owned_common_preflight, values)
    telemetry = world_log(args, values)
    executable = args.client.absolute()
    if executable.name not in {'DevGameS3', 'DevGameS3.exe'} or not executable.is_file() or not os.access(executable, os.X_OK):
        raise ValueError('S3_NATIVE_EXECUTABLE_REQUIRED')
    args.client = executable
    args.headless, args.probe_metrics_only = True, True
    # Большой конечный бюджет только для явно выбранного исходного8h профиля.
    soak_budget = (args.rest_profile and args.seconds == 28800 and args.count == 50
                   and args.cluster == 30 and args.run == 't3-soak-meshy-r1')
    args.probe_command_limit, args.probe_status_interval = (65536 if soak_budget else 4096), args.status_interval
    base = native.isolated.run_path(args.run)
    lock_fd = os.open(base / '.load.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    lock = os.fdopen(lock_fd, 'w')
    fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    evidence = ROOT / 'work/s3-t3-load' / (args.run + '-' + time.strftime('%Y%m%d-%H%M%S') + '-' + secrets.token_hex(4))
    evidence.mkdir(parents=True, mode=0o700)
    os.chmod(evidence, 0o700)
    journal = evidence / 'metrics.jsonl'
    journal_fd = os.open(journal, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    stream = os.fdopen(journal_fd, 'w', buffering=1)
    namespace = uuid.uuid4()
    rest_queue = RestQueue(args.count)
    service_queue = ServiceQueue(args.count)
    actors = [Actor(args, values, row, row.pop('credential'), evidence, namespace, rest_queue, service_queue)
              for row in population(args, values)]
    live, workers, start_tasks = [], [], []
    interrupted, stop = asyncio.Event(), asyncio.Event()
    for sig in (signal.SIGINT, signal.SIGTERM):
        asyncio.get_running_loop().add_signal_handler(sig, interrupted.set)
    started = time.monotonic()
    measured_at = None
    measured_deadline = None
    measured_end = None
    initial_cash = None
    failure = None
    series = {}
    measured_series = {}
    stages = []
    stale_since = None
    next_summary = started
    measured = normal_cutoff = False
    last_world = {}
    activity_failure_attempted = activity_failure_written = False
    activity_failure_error = None
    client_sha256 = hashlib.sha256(args.client.read_bytes()).hexdigest()

    def summary(final=False):
        elapsed = (measured_end or time.monotonic()) - measured_at if measured_at is not None else 0
        complete = final and failure is None and elapsed >= args.seconds
        awake_window = complete and not args.rest_profile and args.count == 50 and args.cluster == 30 and elapsed >= 600
        mixed_rest = (complete and args.rest_profile and args.count == 50 and args.cluster == 30
                      and args.seconds >= 28800 and elapsed >= 28800 and all(a.sleep_cycles for a in actors))
        outcome = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
            'version': native.PROFILE, 'protocol': 204, 'synthetic_initial_state': True,
            'fixture_gameplay_progress': False, 'client_sha256': client_sha256,
            'requested_count': args.count, 'requested_cluster': args.cluster, 'requested_seconds': args.seconds,
            'initial_layout_sha256': values['load_sites_sha256'], 'initial_layout_scene_sha256': values['load_sites_scene_sha256'],
            'local_move': {'axis': 'x', 'amplitude': .3, 'tolerance': .08, 'z_constant': True},
            'traffic_profile': {'name': TRAFFIC_PROFILE, 'kind': 'predeclared-mixed-perimeter-traffic',
                'layout_sha256': TRAFFIC_LAYOUT_SHA256, 'static_bounds_sha256': TRAFFIC_BOUNDS_SHA256,
                'configured_storage_ordinals': list(STORAGE_ORDINALS),
                'applicable_storage_ordinals': [a.ordinal for a in actors if a.storage_role],
                'coverage_deadline_monotonic': measured_deadline,
                'coverage_started_monotonic': measured_at,
                'actual_completed_storage_ordinals': [a.ordinal for a in actors
                    if a.storage_first_completed_at is not None and measured_deadline is not None
                    and a.storage_first_completed_at <= measured_deadline],
                'actual_completed_storage_ordinals_any_time': [a.ordinal for a in actors if a.storage_cycles > 0],
                'actual_storage_deposits_raw': sum(a.storage_deposits for a in actors),
                'actual_storage_withdrawals_raw': sum(a.storage_withdrawals for a in actors),
                'actual_storage_roundtrips_raw': sum(a.storage_cycles for a in actors),
                'actual_storage_roundtrips_within_deadline': sum(t <= measured_deadline for a in actors
                    for t in a.storage_completion_times) if measured_deadline is not None else 0,
                'actual_storage_roundtrips_after_deadline_or_drain': sum(t > measured_deadline for a in actors
                    for t in a.storage_completion_times) if measured_deadline is not None else 0,
                'all_applicable_storage_roles_completed': measured_deadline is not None and all(
                    a.storage_first_completed_at is not None and a.storage_first_completed_at <= measured_deadline
                    for a in actors if a.storage_role),
                'all_applicable_storage_roles_completed_any_time': all(a.storage_cycles > 0 for a in actors if a.storage_role),
                'storage_population_scope': '14_of_50_perimeter_roles; all_5_in_smoke5',
                'all_50_storage_claimed': False, 'ordinary_cycle_roles': 'all_requested_actors',
                'queued_policy': 'continue_ordinary_cycle; FIFO_latch; grant1_until_actual_return',
                'new_transit_preverified_in_runtime': False, 'transit_preparation': 'static_only',
                'queue': service_queue.summary()},
            'cluster_measurement': {'x': args.cluster_x, 'z': args.cluster_z, 'radius': 10,
                'designated_first_ordinals': args.cluster, 'claim': 'at_least_designated_count', 'exact_total_claimed': False},
            'elapsed_total_seconds': round(time.monotonic() - started, 3), 'measured_seconds': round(elapsed, 3),
            'ramp': stages, 'failure': failure, 'final': final,
            'profile': 'connected-mixed-rest' if args.rest_profile else 'strict-awake',
            'qa_command_budget': {'probe_limit': args.probe_command_limit, 'last_actor_sequence': args.probe_command_limit - 2,
                                  'rest_wait_poll_limit': 8 if args.probe_command_limit == 65536 else None,
                                  'cadence_retry_FIFO_deadline_changed': False},
            'complete': complete, 'fifty_awake_window': awake_window,
            'fifty_active_thirty_cluster': awake_window,
            'eight_hour_fifty_connected_mixed_rest': mixed_rest,
            'rest_policy': {'enabled': args.rest_profile, 'fatigue_threshold': 70, 'sleep_seconds': 90,
                            'concurrent_sleep_limit': rest_queue.limit, 'wake_activity_grace_seconds': 45,
                            'operation_receipts_claimed': False, 'automatic_shop': not args.rest_profile},
            'metrics': {key: item.summary() for key, item in series.items()},
            'measured_metrics': {key: item.summary() for key, item in measured_series.items()},
            'activity_failure': {'attempted': activity_failure_attempted,
                'file': 'activity-failure.json' if activity_failure_written else None, 'write_error': activity_failure_error},
            'actual_online_min': measured_series.get('authoritative_online', metrics.Series()).low,
            'awake_active_min': measured_series.get('awake_active', metrics.Series()).low,
            'sleeping_active_min': measured_series.get('sleeping_active', metrics.Series()).low,
            'sleeping_active_max': measured_series.get('sleeping_active', metrics.Series()).high,
            'clients': [actor.summary(measured_deadline) for actor in actors],
            'not_verified': ['GPU и рендеринг headless-клиентов', 'Windows runtime', 'Общий вердикт T3 GO',
                             'Сетевые байты/дисковый I/O сервера без отдельного измерения',
                             'Durable readback мира и backup restore — отдельный маршрут T3',
                             'CPU контейнера и ресурсы чужих приложений',
                             'Число сборок GC при отсутствии счётчиков; managed bytes не равно GC rate'],
            'metrics_file': str(journal), 'world_log': str(args.world_log)}
        native.write_private(evidence / 'summary.json', outcome)
        return outcome

    async def worker(actor):
        turn = actor.ordinal
        try:
            while not stop.is_set():
                began = time.monotonic()
                cycle_turn = turn
                await actor.cycle(cycle_turn, live, measured, stop)
                turn += 1
                # Прежний минимум15s обычного цикла и существующий нижний предел .1s.
                idle_deadline = time.monotonic() + max(.1, 15 - (time.monotonic() - began))
                head_wake = service_queue.head_wakes[actor.ordinal]
                while not stop.is_set():
                    remaining = idle_deadline - time.monotonic()
                    if remaining <= 0:
                        break
                    if measured and actor.storage_pending and head_wake.is_set():
                        # Предыдущий cycle/command завершён; параллельных control/sequence нет.
                        ready = (actor.latest and actor.latest.get('ready') is True
                                 and actor.latest.get('life') == 0 and actor.latest.get('sleeping') is False)
                        if not ready:
                            # Уровень сохраняется; следующий обычный цикл проверит life/rest как прежде.
                            try:
                                await asyncio.wait_for(stop.wait(), remaining)
                            except TimeoutError:
                                pass
                            break
                        if service_queue.claim(actor.ordinal):
                            await actor.storage_roundtrip(cycle_turn)
                            continue  # После service прежний idle deadline не начинается заново.
                        # Устаревшее уведомление: между отказом claim и clear нет await.
                        head_wake.clear()
                    waiters = [asyncio.create_task(stop.wait())]
                    if measured and actor.storage_pending:
                        waiters.append(asyncio.create_task(head_wake.wait()))
                    try:
                        await asyncio.wait(waiters, timeout=remaining, return_when=asyncio.FIRST_COMPLETED)
                    finally:
                        # Отмена только этих уведомлений, никогда Actor.command/cycle.
                        for waiter in waiters:
                            waiter.cancel()
                        await asyncio.gather(*waiters, return_exceptions=True)
            await asyncio.sleep(.3)
            if normal_cutoff and failure is None:
                await actor.park_after_cutoff()
            else:
                actor.final_snapshot = await actor.command('snapshot')
            # Пока другие actor заканчивают атомарную команду, не просрочить immutable control.
            while True:
                await actor.command('wait', seconds=15, timeout=20)
        except asyncio.CancelledError:
            raise
        except Exception as error:
            actor.failure = safe_error(error)
            stop.set()

    async def sample(require_count=None, pending=()):
        nonlocal last_world, stale_since, next_summary, activity_failure_attempted, activity_failure_written, activity_failure_error
        now = time.monotonic()
        if interrupted.is_set():
            raise ValueError('INTERRUPTED')
        if stop.is_set():
            raise ValueError(next((a.failure for a in actors if a.failure), 'LOAD_STOPPED'))
        observed = live + [actor for actor in pending if actor not in live and actor.client.proc is not None]
        for actor in observed:
            await actor.client.tick()
            actor.observe()
        last_world = telemetry.sample(now)
        if last_world['authoritative_online'] > len(live) + len(pending):
            raise ValueError('UNEXPECTED_WORLD_SESSION')
        resources = await asyncio.to_thread(metrics.resource_metrics, evidence, [a.client.proc.pid for a in observed])
        resource = resources['processes']
        if resource['rss_bytes'] > args.max_rss_mb * 1024 * 1024:
            raise ValueError('CLIENT_RSS_CAP')
        if (not metrics.finite(last_world.get('working_set_bytes'))
                or last_world['working_set_bytes'] <= 0):
            raise ValueError('WORLD_RSS_UNAVAILABLE')
        if last_world.get('working_set_bytes', 0) > args.max_world_rss_mb * 1024 * 1024:
            raise ValueError('WORLD_RSS_CAP')
        if (metrics.finite(resources.get('host_memory_available_percent'))
                and resources['host_memory_available_percent'] < args.min_memory_free_percent):
            raise ValueError('HOST_MEMORY_PRESSURE_CAP')
        if resources['disk_free_bytes'] < args.min_disk_gb * 1024 ** 3:
            raise ValueError('DISK_FREE_CAP')
        if metrics.directory_bytes(evidence) > args.max_evidence_mb * 1024 * 1024:
            raise ValueError('EVIDENCE_SIZE_CAP')
        if metrics.directory_bytes(base / 'logs') > args.max_logs_mb * 1024 * 1024:
            raise ValueError('WORLD_LOG_SIZE_CAP')
        if sum(metrics.directory_bytes(a.directory) for a in observed) > args.max_private_mb * 1024 * 1024:
            raise ValueError('PRIVATE_EVIDENCE_SIZE_CAP')
        if last_world.get('frame_interval_ms_p99', 0) > args.max_frame_ms:
            raise ValueError('WORLD_FRAME_INTERVAL_CAP')
        decisions = {actor.ordinal: actor.active(now) for actor in live}
        active = sum(decisions.values())
        cluster = sum(actor.in_cluster() and decisions[actor.ordinal] for actor in live)
        sleeping = sum(actor.latest.get('sleeping') is True for actor in live if actor.latest)
        sleeping_active = sum(actor.sleeping_active() for actor in live)
        transitions = sum(not decisions[actor.ordinal] and not actor.sleeping_active() and actor.rest_transition(now) for actor in live)
        cluster_connected = sum(actor.in_cluster() for actor in live)
        cluster_sleeping = sum(actor.in_cluster() and actor.sleeping_active() for actor in live)
        cluster_actual = sum(actor.near_cluster() for actor in live)
        cluster_others = sum(actor.ordinal >= args.cluster and actor.near_cluster() for actor in live)
        cluster_actual_awake = sum(actor.near_cluster() and decisions[actor.ordinal] for actor in live)
        rest_measured = args.rest_profile and measured
        roles_healthy = (active + sleeping_active + transitions == require_count if rest_measured else active == require_count)
        cluster_healthy = (cluster_connected == min(args.cluster, require_count) if rest_measured and require_count is not None
                           else require_count is None or cluster == min(args.cluster, require_count))
        healthy = (require_count is None or (roles_healthy
                   and last_world['authoritative_online'] == require_count
                   and last_world['simulated_bodies'] == require_count and cluster_healthy))
        if require_count is not None and not healthy:
            stale_since = stale_since or now
            if not activity_failure_attempted and (measured or now - stale_since > args.activity_grace):
                activity_failure_attempted = True
                try:
                    detail = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
                        'elapsed_seconds': now - started, 'measured': measured, 'expected_count': require_count,
                        'active_count': active, 'cluster_count': cluster, 'cluster_connected': cluster_connected,
                        'authoritative_online': last_world['authoritative_online'], 'simulated_bodies': last_world['simulated_bodies'],
                        'inactive': [actor.last_activity for actor in live if not decisions[actor.ordinal]]}
                    if len(detail['inactive']) > 50 or len(json.dumps(detail, ensure_ascii=False, allow_nan=False).encode()) > 64 * 1024:
                        raise ValueError('ACTIVITY_FAILURE_PROOF_TOO_LARGE')
                    if (evidence / 'activity-failure.json').exists():
                        raise ValueError('ACTIVITY_FAILURE_PROOF_EXISTS')
                    native.write_private(evidence / 'activity-failure.json', detail)
                    activity_failure_written = True
                except Exception as error:
                    # Диагностика не заменяет исходную причину разрыва interval.
                    activity_failure_error = safe_error(error)
            if now - stale_since > args.activity_grace:
                raise ValueError('ACTIVE_OR_CLUSTER_INTERVAL_BROKEN')
        else:
            stale_since = None
        if measured and last_world.get('network_hz', 0) < args.min_network_hz:
            raise ValueError('WORLD_NETWORK_RATE_CAP')
        row = {'elapsed_seconds': round(now - started, 3), 'phase': 'measured' if measured else 'ramp',
               'profile': 'connected-mixed-rest' if args.rest_profile else 'strict-awake',
            'qa_command_budget': {'probe_limit': args.probe_command_limit, 'last_actor_sequence': args.probe_command_limit - 2,
                                  'rest_wait_poll_limit': 8 if args.probe_command_limit == 65536 else None,
                                  'cadence_retry_FIFO_deadline_changed': False},
               'clients': len(live), 'starting_clients': len(pending), 'active': active, 'cluster': cluster,
               'awake_active': active, 'sleeping_connected': sleeping, 'sleeping_active': sleeping_active,
               'rest_transition_connected': transitions, 'rest_waiting': len(rest_queue.waiting),
               'cluster_connected': cluster_connected, 'cluster_awake_active': cluster, 'cluster_sleeping_active': cluster_sleeping,
               'cluster_actual_near_connected': cluster_actual, 'cluster_others_near_connected': cluster_others,
               'cluster_actual_near_awake_active': cluster_actual_awake,
               'authoritative_online': last_world['authoritative_online'],
               'rss_bytes': resource['rss_bytes'], 'cpu_percent': resource['cpu_percent'],
               'disk_free_bytes': resources['disk_free_bytes'], 'world': last_world,
               'host_memory_available_percent': resources.get('host_memory_available_percent'),
               'tick_hz': last_world.get('tick_hz'), 'network_hz': last_world.get('network_hz'),
               'commands': sum(a.completed_commands for a in live),
               'input_accepted_hz_min': min((a.input_hz() for a in live), default=0),
               'awake_input_accepted_hz_min': min((a.input_hz() for a in live if a.latest and a.latest.get('sleeping') is False), default=0),
               'sleeping_input_accepted_hz_min': min((a.input_hz() for a in live if a.latest and a.latest.get('sleeping') is True), default=None),
               'movement_metres': round(sum(a.movement_metres for a in live), 3)}
        fatigue = [actor.latest.get('fatigue') for actor in live if actor.latest and metrics.finite(actor.latest.get('fatigue'))]
        row['fatigue_max'] = max(fatigue) if fatigue else None
        row['fatigue_min'] = min(fatigue) if fatigue else None
        for key in ('frame_delta_seconds', 'managed_bytes', 'transport_rtt_ms'):
            observed = [a.latest.get('client_metrics', {}).get(key) for a in live if a.latest]
            observed = [item for item in observed if metrics.finite(item)]
            row['client_' + key + '_max'] = max(observed) if observed else None
        stream.write(json.dumps(row, allow_nan=False, separators=(',', ':')) + '\n')
        for key in ('active', 'cluster', 'cluster_actual_near_connected', 'cluster_others_near_connected',
                    'cluster_actual_near_awake_active', 'authoritative_online', 'rss_bytes', 'cpu_percent', 'tick_hz', 'network_hz'):
            series.setdefault(key, metrics.Series()).add(row.get(key))
        if measured:
            for key in ('authoritative_online', 'awake_active', 'sleeping_connected', 'sleeping_active',
                        'rest_transition_connected', 'cluster_connected', 'cluster_awake_active', 'cluster_sleeping_active',
                        'cluster_actual_near_connected', 'cluster_others_near_connected', 'cluster_actual_near_awake_active',
                        'input_accepted_hz_min', 'awake_input_accepted_hz_min', 'sleeping_input_accepted_hz_min',
                        'fatigue_max', 'fatigue_min'):
                measured_series.setdefault(key, metrics.Series()).add(row.get(key))
        if now >= next_summary:
            summary()
            print(f'S3 load: {row["phase"]} clients={len(live)} awake_active={active} sleeping={sleeping} designated_cluster={cluster_connected} actual_near={cluster_actual} others_near={cluster_others} '
                  f'world={last_world["authoritative_online"]} elapsed={round(now-started)}s', flush=True)
            next_summary = now + args.summary_interval
        return healthy

    try:
        # Запуск не подменяет функциональный маршрут; all credentials/native accounts уже созданы stand.
        first = telemetry.sample(time.monotonic())
        if first['authoritative_online'] != 0:
            raise ValueError('WORLD_MUST_START_WITHOUT_CLIENTS')
        ramp_deadline = started + args.ramp_seconds
        await sample()

        async def start_actor(actor):
            try:
                await actor.start()
            except Exception as error:
                actor.failure = safe_error(error)
                stop.set()
                raise
            live.append(actor)
            workers.append(asyncio.create_task(worker(actor)))

        for target in sorted({min(args.count, value) for value in (5, 10, 25, 50)}):
            while len(live) < target:
                batch = actors[len(live):min(target, len(live) + 5)]
                tasks = [asyncio.create_task(start_actor(actor)) for actor in batch]
                start_tasks.extend(tasks)
                while not all(task.done() for task in tasks):
                    await asyncio.wait(tasks, timeout=2, return_when=asyncio.FIRST_EXCEPTION)
                    if time.monotonic() > ramp_deadline:
                        raise ValueError('RAMP_DEADLINE')
                    await sample(pending=[actor for actor in batch if actor not in live])
                outcomes = await asyncio.gather(*tasks, return_exceptions=True)
                if any(isinstance(outcome, BaseException) for outcome in outcomes):
                    raise ValueError(next((actor.failure for actor in batch if actor.failure), 'NATIVE_START_FAILED'))
                await sample()
            hold_at = None
            while time.monotonic() < ramp_deadline:
                healthy = await sample()
                if (healthy and last_world['authoritative_online'] == target
                        and all(actor.active(time.monotonic()) for actor in live)):
                    hold_at = hold_at or time.monotonic()
                    if time.monotonic() - hold_at >= args.stage_seconds:
                        break
                else:
                    hold_at = None
                await asyncio.sleep(2)
            else:
                raise ValueError('RAMP_STAGE_NOT_ACTIVE')
            stages.append({'count': target, 'seconds': round(time.monotonic() - hold_at, 3),
                           'elapsed_seconds': round(time.monotonic() - started, 3)})
        # Непрерывный measured interval начинается только при фактическом active/cluster/NGO count.
        while time.monotonic() < ramp_deadline:
            if await sample(args.count):
                break
            await asyncio.sleep(2)
        else:
            raise ValueError('MEASURED_PRECONDITIONS_NOT_OBSERVED')
        initial_cash = sum(a.initial_money for a in actors)
        measured_at, measured = time.monotonic(), True
        measured_deadline = measured_at + args.seconds
        while time.monotonic() - measured_at < args.seconds:
            # Потеря active интервала даже на одном sample лишает полного PASS; grace только startup.
            if not await sample(args.count):
                raise ValueError('ACTIVE_OR_CLUSTER_INTERVAL_BROKEN')
            await asyncio.sleep(min(10, max(.01, args.seconds - (time.monotonic() - measured_at))))
        if not await sample(args.count):
            raise ValueError('ACTIVE_OR_CLUSTER_INTERVAL_BROKEN')
        if not all(actor.storage_first_completed_at is not None
                   and actor.storage_first_completed_at <= measured_deadline
                   for actor in actors if actor.storage_role):
            raise ValueError('STORAGE_ROLE_CYCLE_NOT_OBSERVED')
        measured_end = time.monotonic()
        normal_cutoff = True
        stop.set()
        drain_deadline = time.monotonic() + 120
        while not all(actor.final_snapshot for actor in actors):
            if any(actor.failure for actor in actors):
                raise ValueError(next(actor.failure for actor in actors if actor.failure))
            if time.monotonic() > drain_deadline:
                raise ValueError('FINAL_SNAPSHOT_DEADLINE')
            for actor in live:
                await actor.client.tick()
                actor.observe()
            await asyncio.sleep(.2)
        # Первый actor мог снять деньги до последнего входящего transfer другого actor.
        # Все циклы уже завершились; дождаться ещё одного compact hold response каждого actor.
        quiet_after = time.time() + .3
        while not all(actor.last_step.get('unix_seconds', 0) >= quiet_after for actor in actors):
            if any(actor.failure for actor in actors):
                raise ValueError(next(actor.failure for actor in actors if actor.failure))
            if time.monotonic() > drain_deadline:
                raise ValueError('FINAL_SNAPSHOT_DEADLINE')
            for actor in live:
                await actor.client.tick()
                actor.observe()
            await asyncio.sleep(.2)
        final_cash = sum(number(actor.last_step.get('money')) for actor in actors)
        expected_cash = initial_cash - sum(a.fees + a.expenses for a in actors)
        if final_cash != expected_cash:
            raise ValueError('CURRENCY_CONSERVATION_FAILED')
        uid_sets = [set(item['id'] for item in actor.final_snapshot['inventory']) for actor in actors]
        all_uids = [uid for group in uid_sets for uid in group]
        if len(all_uids) != len(set(all_uids)):
            raise ValueError('CROSS_OWNER_DUPLICATE_UID')
        if args.rest_profile and args.seconds >= 28800 and not all(actor.sleep_cycles for actor in actors):
            raise ValueError('REST_CYCLE_NOT_OBSERVED')
    except Exception as error:
        failure = safe_error(error)
    finally:
        if measured_at is not None and measured_end is None:
            measured_end = time.monotonic()
        stop.set()
        cleanup_started = time.monotonic()
        for task in start_tasks:
            task.cancel()
        if start_tasks:
            await asyncio.wait(start_tasks, timeout=10)
        # Failure/cutoff и measured_end уже заморожены. Все границы ниже абсолютны.
        # Текущие custody/return завершаются, нового grant после stop нет.
        graceful_until = cleanup_started + 90
        while (time.monotonic() < graceful_until and any(
                actor.started and actor.failure is None and actor.final_snapshot is None for actor in actors)):
            try:
                for actor in live:
                    remaining_grace = graceful_until - time.monotonic()
                    if remaining_grace <= 0:
                        break
                    await asyncio.wait_for(actor.client.tick(), remaining_grace)
                    actor.observe()
            except Exception as error:
                failure = failure or safe_error(error)
                break
            await asyncio.sleep(min(.2, max(0, graceful_until - time.monotonic())))
        for task in workers:
            task.cancel()
        # live.append/worker.append следуют без await: порядок пары фиксируется start_actor.
        worker_by_actor = {a.ordinal: task for a, task in zip(live, workers)}
        drain_timed_out = set()
        async def stop_after_own_terminal(actor):
            task = worker_by_actor.get(actor.ordinal)
            if task is not None:
                done, _ = await asyncio.wait((task,), timeout=max(0, cleanup_started + 126 - time.monotonic()))
                if not done:
                    drain_timed_out.add(actor.ordinal)
                    actor._native_control_unusable = True
                    task.cancel()
            # Не ждём другие Native: complete wait15 не должен дожить до своего control expiry.
            await asyncio.wait_for(actor.client.stop(), max(.01, min(28, cleanup_started + 154 - time.monotonic())))
        cleanup = await asyncio.gather(*(stop_after_own_terminal(a) for a in actors), return_exceptions=True)
        if drain_timed_out:
            failure = failure or 'NATIVE_CONTROL_DRAIN_DEADLINE'
        pending_workers = {task for task in workers if not task.done()}
        terminal_tasks = [a._native_terminal_task for a in actors if a._native_terminal_task is not None]
        remaining = [*pending_workers, *terminal_tasks]
        if remaining:
            _, unfinished = await asyncio.wait(remaining, timeout=max(0, cleanup_started + 164 - time.monotonic()))
            if unfinished:
                failure = failure or 'NATIVE_CONTROL_DRAIN_UNFINISHED'
                for task in unfinished:
                    task.cancel()
        # 90+36+28+10 <= прежних180с outer cleanup; late replies не меняют failure/deadline.
        if any(isinstance(result, BaseException) for result in cleanup) or any(
                a.client.lease is not None and not a.client.metrics.get('lease_cleanup_confirmed') for a in actors):
            failure = failure or 'LEASE_CLEANUP_UNCONFIRMED'
        stream.close()
        outcome = summary(True)
        lock.close()
    print('S3 load: ' + ('complete' if outcome['complete'] else 'not verified') + '; ' + str(evidence / 'summary.json'), flush=True)
    return 0 if outcome['complete'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--client', required=True, type=Path)
    parser.add_argument('--world-log', required=True, type=Path, help='Owned current stand logs/*world.log0600')
    parser.add_argument('--seconds', type=int, default=600, help='Измеренный interval после ramp;8h=28800')
    parser.add_argument('--count', type=int, default=50)
    parser.add_argument('--cluster', type=int, default=30)
    parser.add_argument('--cluster-x', type=float, default=0)
    parser.add_argument('--cluster-z', type=float, default=0)
    parser.add_argument('--rest-profile', action='store_true', help='Отдельный8h RP профиль:50 connected, настоящий сон; не50 awake')
    parser.add_argument('--ramp-seconds', type=int, default=420)
    parser.add_argument('--stage-seconds', type=int, default=20)
    parser.add_argument('--status-interval', type=float, default=None)
    parser.add_argument('--summary-interval', type=int, default=30)
    parser.add_argument('--activity-grace', type=int, default=30)
    parser.add_argument('--max-rss-mb', type=int, default=12288)
    parser.add_argument('--max-world-rss-mb', type=int, default=4096)
    parser.add_argument('--min-memory-free-percent', type=float, default=10)
    parser.add_argument('--min-disk-gb', type=float, default=5)
    parser.add_argument('--max-evidence-mb', type=int, default=64)
    parser.add_argument('--max-private-mb', type=int, default=256)
    parser.add_argument('--max-logs-mb', type=int, default=512)
    parser.add_argument('--max-frame-ms', type=float, default=500)
    parser.add_argument('--min-network-hz', type=float, default=27)
    parser.add_argument('--min-input-hz', type=float, default=5)
    parser.add_argument('--trader-x', type=float, default=0)
    parser.add_argument('--trader-z', type=float, default=6)
    args = parser.parse_args()
    if args.status_interval is None:
        args.status_interval = 2 if args.rest_profile else 5
    if not (30 <= args.seconds <= 28800 and 1 <= args.count <= 50 and 0 <= args.cluster <= min(30, args.count)
            and 60 <= args.ramp_seconds <= 420 and 10 <= args.stage_seconds <= 60
            and 1 <= args.status_interval <= 10 and 10 <= args.summary_interval <= 60
            and (not args.rest_profile or args.status_interval <= 2)
            and 0 <= args.activity_grace <= 60 and 256 <= args.max_rss_mb <= 65536
            and 128 <= args.max_world_rss_mb <= 32768 and 5 <= args.min_memory_free_percent <= 50
            and 1 <= args.min_disk_gb <= 100 and 1 <= args.max_evidence_mb <= 64
            and 16 <= args.max_private_mb <= 512 and 32 <= args.max_logs_mb <= 2048
            and 50 <= args.max_frame_ms <= 2000 and 1 <= args.min_network_hz <= 30
            and 1 <= args.min_input_hz <= 20
            and all(metrics.finite(value) and abs(value) < 1000 for value in (args.trader_x, args.trader_z, args.cluster_x, args.cluster_z))):
        parser.error('Недопустимые bounded limits/count/seconds; maximum8h,50clients,30cluster')
    try:
        return asyncio.run(run(args))
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z][A-Z0-9_]{2,95}', str(error)) else 'SETUP_REJECTED'
        print('S3 load: ' + code + '; проверьте stand/build/owned private world log; секреты не выведены', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
