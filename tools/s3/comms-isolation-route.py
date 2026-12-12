#!/usr/bin/env python3
"""Ограниченный native COM/NAV маршрут собственного t3-r1; без seed/reset/микрофона."""
import argparse
import asyncio
from collections import Counter
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import signal
import stat
import sys
import time
import unicodedata
import uuid

sys.dont_write_bytecode = True
ROOT = next(p for p in Path(__file__).resolve().parents if (p / 'CURRENT.md').is_file())
spec = importlib.util.spec_from_file_location('s3_comms_economic', ROOT / 'tools/s3/economic-route.py')
economy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(economy)
native = economy.native
require, digest, find = economy.require, economy.digest, economy.find
PURPOSE = native.PURPOSE
OUTPUT = ROOT / 'work/s3-t3-comms-isolation/evidence'
GAPS = [
    {'id': 'PROFILE_GUI_SAVE_AND_INTENTIONAL_CLEAR', 'status': 'not_in_route',
     'reason': 'Owner profile читается readonly через public owner-bound API. Отражённые поля editor '
               'не считаются server truth. Реальные GUI Save/намеренная очистка и persisted readback '
               'проверяются root отдельно; runner не редактирует и не сохраняет профиль.'},
    {'id': 'GROUP_CHAT_SERVER_NEGATIVE_ACK', 'status': 'transport_gap',
     'reason': 'После свежего group-state с пустым stamp SendText(Squad) отказывает локально. '
               'Серверный ACK этого отклонённого публичного намерения отсутствует. '
               'Проверяются actual kick ACK, cache/stamp и отказ public client intent.'},
    {'id': 'NOTICE_OPERATION_BINDING', 'status': 'transport_gap',
     'reason': 'Formation-denial/offline-saved s2.t.down notices не несут operation/send-sequence. '
               'Сохраняются свежий wire ordinal и одиночный отправленный payload, но строгая '
               'привязка generic notice к request не объявляется PASS.'},
    {'id': 'OTHER_COM_NAV', 'status': 'not_in_route',
     'reason': 'Позывной/cooldown и profile writes, death/unconscious map, anomaly discovery, '
               'faction, voice, load/soak и Windows этим маршрутом не проверяются.'},
    {'id': 'NAV_PHYSICAL_REORDER_AND_REBIND', 'status': 'not_in_route',
     'reason': 'Проверяется явный software replay ранее реально доставленного собственного '
               'navigation DTO после kick. Физическое network reorder и настоящий same-publicId '
               'owner-object rebind этим не воспроизводятся.'},
]


def bounded_json(path, maximum=65536):
    require(path.is_file() and not path.is_symlink() and path.stat().st_size <= maximum, 'INPUT_JSON_FILE_REJECTED')
    raw = path.read_bytes()
    require(len(raw) <= maximum, 'INPUT_JSON_TOO_LARGE')
    return json.loads(raw)


class NamespaceTrace:
    """Только own current world stdout, новый append и exact structured rejection event."""
    PREFIX = b'S3_QA_NAMESPACE_TRACE '
    KEYS = {'purpose', 'run_id', 'profile', 'protocol', 'sequence', 'unix_ms', 'operation',
            'actor_hash', 'expected_world_hash', 'supplied_world_hash', 'code'}

    @staticmethod
    def world_hash(world):
        return hashlib.sha256(('s3-qa-world-v1:' + world).encode('utf-8')).hexdigest()

    def __init__(self, args, values):
        self.values = values
        stand = native.isolated.run_path(args.run)
        runtime = args.world_runtime.absolute()
        match = re.fullmatch(r'runtime-([0-9]{8}-[0-9]{6}-[0-9a-f]{8})-([1-9][0-9]{0,3})\.json', runtime.name)
        require(runtime.parent == stand and match is not None, 'CURRENT_WORLD_RUNTIME_PATH_REQUIRED')
        state = native.read_private(runtime, 16384)
        require(state.get('server_id') == values['server'] and state.get('run_id') == values['run_id']
                and state.get('run') == args.run and state.get('profile') == native.PROFILE
                and state.get('protocol_revision') == 204
                and re.fullmatch(r'devgame-s3-qa-[0-9a-f]{12}', state.get('world_container', ''))
                and re.fullmatch(r'[0-9a-f]{24}', state.get('world_owner', ''))
                and type(state.get('world_pid')) is int and state['world_pid'] > 1,
                'CURRENT_WORLD_RUNTIME_BINDING_REJECTED')
        try:
            os.kill(state['world_pid'], 0)
        except (ProcessLookupError, PermissionError):
            raise economy.RouteError('CURRENT_WORLD_PROCESS_NOT_RUNNING') from None
        self.path = stand / 'logs' / (match[1] + '-' + match[2] + '-world.log')
        require(state.get('world_log') == str(self.path)
                and not any(p.is_symlink() for p in (self.path, *self.path.parents)), 'CURRENT_WORLD_LOG_PATH_REJECTED')
        self.runtime, self.runtime_sha = runtime, digest(runtime)
        self.fd = os.open(self.path, os.O_RDONLY | os.O_NOFOLLOW)
        try:
            info = os.fstat(self.fd)
            require(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
                    and info.st_uid == os.getuid() and info.st_nlink == 1, 'CURRENT_WORLD_LOG_PRIVACY_REJECTED')
            self.identity = (info.st_dev, info.st_ino)
            self.offset, self.buffer, self.total = info.st_size, b'', 0
            self.sequence = 0
            os.lseek(self.fd, max(0, self.offset - 65536), os.SEEK_SET)
            tail = os.read(self.fd, min(self.offset, 65536))
            for row in self.parse(tail):
                self.sequence = max(self.sequence, row['sequence'])
        finally:
            os.close(self.fd)
            self.fd = None

    def parse(self, raw):
        rows = []
        for line in raw.splitlines():
            at = line.find(self.PREFIX)
            if at < 0:
                continue
            require(len(line) <= 4096, 'NAMESPACE_TRACE_LINE_LIMIT')
            try:
                row = json.loads(line[at + len(self.PREFIX):], object_pairs_hook=native.unique)
            except (ValueError, UnicodeDecodeError):
                raise economy.RouteError('NAMESPACE_TRACE_JSON_INVALID') from None
            require(isinstance(row, dict) and set(row) == self.KEYS
                    and row['purpose'] == PURPOSE and row['run_id'] == self.values['run_id']
                    and row['profile'] == native.PROFILE and type(row['protocol']) is int and row['protocol'] == 204
                    and row['code'] == 'namespace_rejected'
                    and type(row['sequence']) is int and 1 <= row['sequence'] <= 32
                    and type(row['unix_ms']) is int and row['unix_ms'] > 0
                    and isinstance(row['operation'], str) and str(uuid.UUID(row['operation'])) == row['operation']
                    and uuid.UUID(row['operation']).int > 0
                    and all(isinstance(row[k], str) and re.fullmatch(r'[0-9a-f]{64}', row[k])
                            for k in ('actor_hash', 'expected_world_hash', 'supplied_world_hash'))
                    and row['expected_world_hash'] == self.world_hash(self.values['server'])
                    and row['supplied_world_hash'] == self.world_hash(self.values['foreign_server']),
                    'NAMESPACE_TRACE_SCHEMA_OR_IDENTITY_REJECTED')
            rows.append(row)
        return rows

    def read_new(self):
        require(digest(self.runtime) == self.runtime_sha, 'CURRENT_WORLD_RUNTIME_CHANGED')
        descriptor = os.open(self.path, os.O_RDONLY | os.O_NOFOLLOW)
        try:
            info = os.fstat(descriptor)
            require((info.st_dev, info.st_ino) == self.identity and info.st_size >= self.offset
                    and stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
                    and info.st_uid == os.getuid() and info.st_nlink == 1, 'CURRENT_WORLD_LOG_REPLACED_OR_TRUNCATED')
            count = info.st_size - self.offset
            require(count <= 65536 and self.total + count <= 262144, 'CURRENT_WORLD_LOG_READ_BUDGET')
            os.lseek(descriptor, self.offset, os.SEEK_SET)
            raw = os.read(descriptor, count)
            self.offset += len(raw)
            self.total += len(raw)
        finally:
            os.close(descriptor)
        data = self.buffer + raw
        if b'\n' in data:
            complete, self.buffer = data.rsplit(b'\n', 1)
        else:
            complete, self.buffer = b'', data
        require(len(self.buffer) <= 4096, 'CURRENT_WORLD_LOG_PARTIAL_LINE_LIMIT')
        return self.parse(complete)

    def fresh(self):
        rows = self.read_new()
        for row in rows:
            require(row['sequence'] > self.sequence, 'NAMESPACE_TRACE_SEQUENCE_NOT_FRESH')
            self.sequence = row['sequence']
        return rows


def comms(sample):
    state = sample.get('communication')
    require(sample.get('comms_route_protocol') == 3 and isinstance(state, dict) and state.get('protocol') == 1
            and state.get('microphone_disabled') is True, 'COMMS_TEXT_ONLY_BINARY_HOOK_REQUIRED')
    require(isinstance(state.get('wire'), list) and len(state['wire']) <= 32
            and isinstance(state.get('history'), list) and len(state['history']) <= 32
            and isinstance(state.get('confirmed_message_ids'), list)
            and len(state['confirmed_message_ids']) <= 32, 'COMMS_BOUNDED_SCHEMA')
    return state


def owner_profile(sample, actor):
    wrapper = sample.get('owner_profile')
    require(isinstance(wrapper, dict) and wrapper.get('loaded') is True
            and wrapper.get('publicId') == actor.owner and isinstance(wrapper.get('data'), dict),
            'VALIDATED_OWN_PROFILE_SNAPSHOT_NOT_READY')
    profile = wrapper['data']
    require(set(profile) == {'clientContext', 'callsign', 'biography', 'appearance', 'skin', 'hair'}
            and all(isinstance(profile[k], str) for k in ('clientContext', 'callsign', 'biography'))
            and re.fullmatch(r'[0-9a-f]{32}', profile['clientContext']) and uuid.UUID(profile['clientContext']).int > 0
            and 3 <= len(profile['callsign'].encode('utf-16-le')) // 2 <= 24
            and len(profile['biography'].encode('utf-16-le')) // 2 <= 256
            and not any(unicodedata.category(c) in ('Cc', 'Cf') for c in profile['callsign'] + profile['biography'])
            and all(type(profile[k]) is int and 0 <= profile[k] <= limit for k, limit in (('appearance', 7), ('skin', 7), ('hair', 15)))
            and wrapper.get('scope') == actor.route.values['server'] + ':' + profile['clientContext'] + ':' + actor.owner
            and sample.get('owner_view', {}).get('navigation', {}).get('clientContext') == profile['clientContext']
            and profile['callsign'] == actor.view['self']['callsign'], 'OWN_PROFILE_SCHEMA_OR_SCOPE_MISMATCH')
    return wrapper


class TextNative(economy.GuardedNative):
    async def start(self):
        # Тот же bounded launcher IPC/admission, единственное добавление — text-only flag.
        login = await self.http('login', {k: self.credential[k] for k in ('login', 'password')})
        self.token = login['access_token']
        require(login.get('account_id') == self.account, 'QA_LOGIN_IDENTITY_MISMATCH')
        self.server(await self.http('catalog'))
        allowed = {'PATH', 'HOME', 'USER', 'LOGNAME', 'SHELL', 'TMPDIR', 'LANG', 'TERM',
                   'XDG_CACHE_HOME', 'XDG_CONFIG_HOME', 'XDG_DATA_HOME', 'DOTNET_ROOT'}
        env = {k: v for k, v in os.environ.items() if k in allowed or k.startswith('LC_')}
        env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S3_QA_PURPOSE=PURPOSE,
                   DEVGAME_S3_QA_SERVER_ID=self.values['server'], DEVGAME_S3_QA_RUN_ID=self.values['run_id'],
                   DEVGAME_S3_QA_ACCOUNT_ID=self.account, DEVGAME_S3_QA_PROJECT_ROOT=str(ROOT),
                   DEVGAME_S3_QA_STAND=str(native.isolated.run_path(self.args.run)),
                   DEVGAME_COMMON_URL=native.COMMON)
        argv = [str(self.args.client), '--s1-client', '--s3-gameplay-probe', '--s3-comms-text-only',
                '--s3-probe-control', str(self.directory / 'control.json'), '--s3-probe-command-limit', '256',
                '--s3-probe-status-interval', '.2', '-batchmode', '-nographics', '-logFile', '-']
        self.proc = await asyncio.create_subprocess_exec(*argv, stdin=asyncio.subprocess.PIPE,
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL, env=env,
            cwd=str(self.args.client.parent), limit=native.LIMIT + 1)
        self.reader = asyncio.create_task(self.read())
        await self.send(kind='bootstrap', common_url=native.COMMON)


class Actor(economy.Actor):
    async def boot(self, reconnect=False):
        self.directory = native.isolated.run_path(self.route.args.run) / 'private' / ('native-' + uuid.uuid4().hex)
        self.directory.mkdir(mode=0o700)
        native.isolated.private_directory(self.directory)
        self.sequence, self.idle_ready = 0, False
        self.client = TextNative(self.route.args, self.route.values, self.directory,
                                 self.credential, self.row['account_id'])
        native.write_private(self.directory / 'control.json', self.envelope(0, {'kind': 'snapshot'}, 30, owner=''))
        self.active = True
        await asyncio.wait_for(self.client.start(), min(25, self.route.remaining()))
        sample = await self.command({'kind': 'snapshot'}, 'boot', sequence=0, existing=True)
        require(sample.get('owner_public_id') and (not self.owner or sample['owner_public_id'] == self.owner),
                'NATIVE_OWNER_IDENTITY_MISMATCH')
        self.owner = sample['owner_public_id']
        require(sample.get('life') == 0, 'EXISTING_LIVING_ACTOR_REQUIRED_NO_RESPAWN')
        comms(sample)
        require(isinstance(sample.get('owner_view', {}).get('documents'), list), 'PRODUCT_DOCUMENTS_HUD_GETTER_REQUIRED')
        # Это обычное продолжение существующего ЖИВОГО тела. ApplyS3SpawnSelection
        # вызывает ApplyKit только при dead=true; seed/respawn/purchase здесь отсутствуют.
        if sample.get('arrival_selection_allowed') is True:
            before_items, before_money = sample.get('inventory'), sample.get('money')
            await self.request('spawn-select', {'point': 'continue', 'kit': 'base'},
                               'continue-existing-living-' + str(len(self.transports)))
            after = await self.sample('continue-living-readback')
            require(after.get('inventory') == before_items and after.get('money') == before_money
                    and after.get('life') == 0, 'CONTINUE_CHANGED_EXISTING_ITEMS_OR_MONEY')
            self.route.evidence_row('continue_existing_living', actor=self.ordinal,
                                    no_item_or_money_delta=True, owner=self.owner)
        until = time.monotonic() + min(15, self.route.remaining())
        while time.monotonic() < until:
            ready = await self.sample('existing-avatar-ready-' + str(self.sequence + 1))
            if (ready.get('avatar_ready') is True and ready.get('life') == 0
                    and ready.get('arrival_selection_allowed') is False and ready.get('s3_control_blocked') is False):
                break
            await asyncio.sleep(.1)
        else:
            raise economy.RouteError('EXISTING_AVATAR_NOT_READY')
        closed = await self.command({'kind': 'menu', 'menu': 'close'}, 'close-menu')
        require(closed.get('status') == 'presentation_hook_invoked', 'INITIAL_MENU_NOT_CLOSED')
        await self.refresh('reconnect' if reconnect else 'initial')
        require(self.view['self'].get('publicId') == self.owner, 'OWNER_PUBLIC_ID_BOUND')
        if self.initial is None:
            self.initial = {'money': economy.money(self.view), 'inventory_uid_hash': economy.uid_hash(economy.inventory(self.view))}
        self.idle_ready = True

    async def _command(self, payload, label, sequence, existing):
        wall_start, mono_start = time.time(), time.monotonic()
        result = await super()._command(payload, label, sequence, existing)
        if payload.get('kind') == 'request' and result.get('status') in ('response_received', 'response_error'):
            now_wall, now_mono = time.time(), time.monotonic()
            actual = result.get('response_received_unix_seconds')
            require(type(actual) in (int, float) and math.isfinite(actual) and 0 <= now_wall - actual <= 31,
                    'ACTUAL_OWNER_ACK_TIMESTAMP_REQUIRED')
            require(abs((now_wall - wall_start) - (now_mono - mono_start)) <= .05, 'ACK_CLOCK_MAPPING_CHANGED')
            # Helper timestamp ставится в actual owner ResponseReceived, до WriteStep.
            # Оба процесса на том же хосте; monotonic mapping включает IPC/disk delay.
            self.last_owner_ack = {'operation': result.get('response', {}).get('operation'),
                                   'unix': actual, 'monotonic': now_mono - (now_wall - actual)}
        # Сохраняются лишь последние32 полных шагов каждого нашего native процесса.
        old = self.directory / f'step-{self.sequence - 32:04}.json'
        if old.exists():
            native.read_private(old)
            old.unlink()
        return result

    async def sample(self, label):
        result = await self.command({'kind': 'snapshot'}, label)
        comms(result)
        return result

    async def request(self, action, parameters, label, *, expect_error=None, operation=None):
        reply = await super().request(action, parameters, label, expect_error=expect_error, operation=operation)
        self.route.reply_count += 1
        path = self.route.evidence / f'owner-reply-{self.route.reply_count:04}.json'
        native.write_private(path, {'ordinal': self.ordinal, 'owner_public_id': self.owner,
            'action': action, 'args': parameters, 'operation': reply.get('operation'), 'reply': reply})
        old = self.route.evidence / f'owner-reply-{self.route.reply_count - 128:04}.json'
        if old.exists():
            native.read_private(old)
            old.unlink()
        self.route.evidence_row('s3_owner_reply', actor=self.ordinal, owner=self.owner, action=action,
            operation=reply.get('operation'), reply_file=path.name, reply_sha256=digest(path),
            error=bool(reply.get('error')), replayed=reply.get('replayed') is True)
        return reply


class LastSteps(list):
    def append(self, value):
        super().append(value)
        if len(self) > 128:
            del self[:-128]


class Route(economy.Route):
    def __init__(self, args, values, evidence, started):
        super().__init__(args, values, evidence, started)
        self.private_steps = LastSteps()
        self.gaps = list(GAPS)
        self.observations = []
        self.residual = []
        self.retained_changes = []
        self.chat_times = {}
        self.payload_number = 0
        self.reply_count = 0

    def operation(self, ordinal, label):
        return str(uuid.uuid5(uuid.UUID(self.values['run_id']), f'comms:{self.args.route_id}:{ordinal}:{label}'))

    def evidence_row(self, kind, **fields):
        self.observations.append(dict(kind=kind, **fields))
        self.observations = self.observations[-128:]
        native.write_private(self.evidence / 'observations.json', self.observations)

    async def wait(self, actor, predicate, label, seconds=5):
        until = time.monotonic() + min(seconds, self.remaining())
        while time.monotonic() < until:
            sample = await actor.sample(label + '-' + str(actor.sequence + 1))
            # sample может занять дольше observer window: поздний natural refresh
            # после await не должен превращаться в своевременный PASS.
            require(time.monotonic() <= until, 'OBSERVATION_RETURNED_AFTER_DEADLINE')
            found = predicate(sample)
            if found:
                require(time.monotonic() <= until, 'OBSERVATION_MATCHED_AFTER_DEADLINE')
                return sample, found
            await asyncio.sleep(.15)
        raise economy.RouteError('COMMS_OBSERVATION_DEADLINE_' + label.upper().replace('-', '_')[:48])

    async def send(self, actor, channel, label, recipient='', local_reject=False):
        # Не более4 сообщений/10.5с/actor, ниже действующего server spam лимита5/10с.
        times = self.chat_times.setdefault(actor.ordinal, [])
        while len([t for t in times if time.monotonic() - t < 10.5]) >= 4:
            self.live()
            await asyncio.sleep(.1)
        self.payload_number += 1
        payload = 'qa-s3-' + self.args.route_id + '-' + str(self.payload_number)
        result = await actor.command({'kind': 'communication', 'channel': channel, 'text': payload,
                                      'recipient': recipient}, label)
        state = result.get('response', {})
        require(state.get('text') == payload and state.get('channel') == channel
                and state.get('recipient') == recipient and state.get('server_ack') is False,
                'LOCAL_CHAT_PAYLOAD_BINDING_MISSING')
        if local_reject:
            require(result.get('status') == 'communication_locally_rejected'
                    and state.get('local_submitted') is False
                    and state.get('sent_sequence_after') == state.get('sent_sequence_before'),
                    'PUBLIC_CHAT_LOCAL_REJECTION_MISSING')
        else:
            require(result.get('status') == 'communication_locally_submitted'
                    and state.get('local_submitted') is True
                    and state.get('sent_sequence_after') == state.get('sent_sequence_before', -2) + 1,
                    'LOCAL_CHAT_SUBMISSION_MISSING')
            times.append(time.monotonic())
        self.evidence_row('public_text_intent', actor=actor.ordinal, channel=channel, text=payload,
                          recipient=recipient, local=state, step_sequence=actor.sequence)
        return payload

    async def delivered(self, actor, text, channel, baseline, label):
        def matched(sample):
            return next((row for row in comms(sample)['wire'] if row.get('sequence', 0) > baseline
                         and row.get('channel') == channel and row.get('text') == text), None)
        sample, row = await self.wait(actor, matched, label, 10)
        require(row.get('remaining_bytes') == 0, 'WIRE_DTO_HAS_UNINSPECTED_TRAILER')
        self.evidence_row('server_delivery', actor=actor.ordinal, text=text, wire=row,
                          owner=actor.owner, step_sequence=sample['sequence'])
        return row

    async def group_cache(self, member, stamp, sequence, present, label, seconds=5):
        def matched(sample):
            observed = comms(sample)
            if not observed.get('group_state_received') or observed.get('group_sequence', 0) <= sequence:
                return False
            if present:
                return bool(observed.get('squad_stamp') and observed['squad_stamp'] != stamp)
            return (observed.get('squad_stamp') == ''
                    and not any(row.get('channel') == 3 for row in observed['history'])
                    and sample.get('owner_view', {}).get('group') is None
                    and sample.get('owner_view', {}).get('map', {}).get('members') == []
                    and sample.get('owner_view', {}).get('map', {}).get('groupMarks') == [])
        return await self.wait(member, matched, label, seconds)

    async def physical(self, phase):
        plan = self.args.physical_plan.get(phase)
        if plan is None:
            return False
        require(isinstance(plan, dict), 'PHYSICAL_PLAN_SCHEMA')
        for ordinal in (1, 3):
            points = plan.get(str(ordinal), [])
            require(isinstance(points, list) and len(points) <= 32, 'PHYSICAL_PATH_LIMIT')
            for index, point in enumerate(points):
                require(isinstance(point, list) and len(point) == 2 and all(
                    type(v) in (int, float) and math.isfinite(v) and abs(v) <= 2000 for v in point), 'PHYSICAL_WAYPOINT')
                await self.actors[ordinal].move(*point, f'{phase}-{index}')
        return True

    async def wrong_world(self, actor):
        self.phase = 'wrong-world-readonly-view'
        trace = self.namespace_trace
        trace.fresh()  # До отправки: уже существующий append не относится к новому intent.
        baseline = trace.sequence
        operation = self.operation(actor.ordinal, 'canonical-foreign-world-view')
        actor_hash = hashlib.sha256(('s3-qa-wrong-world-actor-v1:' + self.values['run_id'] + ':'
            + self.values['server'] + ':' + actor.row['account_id']).encode('utf-8')).hexdigest()
        before = economy.money(actor.view), economy.uid_hash(economy.inventory(actor.view))
        await asyncio.sleep(.2)  # Обычный server NextIntent=.15 не ослабляется.
        self.live()
        result = await actor.command({'kind': 'wrong-world-view', 'operation': operation}, 'canonical-foreign-world-view')
        submitted = result.get('response', {})
        expected = {'server': self.values['foreign_server'], 'operation': operation, 'action': 'view',
                    'args': {'qaNamespaceProbe': 's3-wrong-world-view-v1', 'qaRunId': self.values['run_id']}}
        require(result.get('status') == 'wrong_world_view_locally_submitted'
                and submitted.get('local_submitted') is True and submitted.get('server_ack') is False
                and submitted.get('payload') == expected and type(submitted.get('submitted_unix_ms')) is int,
                'FOREIGN_WORLD_REAL_READONLY_SUBMISSION_REQUIRED')
        until, matched = time.monotonic() + min(10, self.remaining()), None
        while time.monotonic() < until:
            self.live()
            for row in trace.fresh():
                if row['operation'] != operation:
                    continue
                require(row['actor_hash'] == actor_hash and row['sequence'] > baseline,
                        'FOREIGN_WORLD_TRACE_ACTOR_OPERATION_BINDING_FAILED')
                now = int(time.time() * 1000)
                require(submitted['submitted_unix_ms'] - 1000 <= row['unix_ms'] <= now + 1000
                        and now - row['unix_ms'] <= 10000, 'FOREIGN_WORLD_TRACE_TIME_NOT_FRESH')
                require(time.monotonic() <= until, 'FOREIGN_WORLD_TRACE_OBSERVED_AFTER_DEADLINE')
                matched = row
                break
            if matched:
                require(time.monotonic() <= until, 'FOREIGN_WORLD_TRACE_MATCHED_AFTER_DEADLINE')
                break
            await asyncio.sleep(.1)
        require(matched is not None, 'FOREIGN_WORLD_NO_STRUCTURED_REJECTION_OBSERVED')
        self.evidence_row('actual_current_world_namespace_rejection', actor=actor.ordinal, owner=actor.owner,
            payload=expected, server_trace=matched, runtime_artifact=trace.runtime.name,
            runtime_sha256=trace.runtime_sha, server_ack=False, timeout_is_rejection=False,
            tail_baseline_sequence=baseline, inspected_append_bytes=trace.total)
        self.check(True, 'FOREIGN_WORLD_AUTHENTICATED_STRUCTURED_SERVER_REJECTION')
        await actor.refresh('normal-own-world-view-after-namespace-rejection')
        self.check(actor.view.get('server') == self.values['server'] and actor.view['self']['publicId'] == actor.owner
                   and (economy.money(actor.view), economy.uid_hash(economy.inventory(actor.view))) == before,
                   'NORMAL_OWN_WORLD_READBACK_AFTER_FOREIGN_READONLY_VIEW')

    async def documents(self, owner, recipient, nonrecipient):
        self.phase = 'owner-consented-documents'
        for actor in (owner, recipient, nonrecipient):
            await actor.refresh('documents-before')
        require(any(r.get('publicId') == recipient.owner for r in owner.view.get('nearbyDocuments', [])),
                'ACTUAL_NEARBY_DOCUMENTS_RECIPIENT_REQUIRED')
        before_cards = {}
        before_property = {}
        own_truth = None
        own_truth_view_operation = None
        for actor in (owner, recipient, nonrecipient):
            sample = await actor.sample('documents-before-card-cache')
            if actor is owner:
                own_truth = owner_profile(sample, owner)
                own_truth_view_operation = owner.last_owner_ack['operation']
            cards = sample.get('owner_view', {}).get('documents')
            require(isinstance(cards, list) and len(cards) <= 8, 'DOCUMENTS_PUBLIC_CACHE_SCHEMA')
            if actor is not owner:
                require(not any(r.get('publicId') == owner.owner for r in cards), 'PREEXISTING_OWNER_CARD_REQUIRES_NEW_CONTEXT')
            before_cards[actor.ordinal] = cards
            before_property[actor.ordinal] = economy.money(actor.view), economy.uid_hash(economy.inventory(actor.view))
        operation = self.operation(owner.ordinal, 'owner-show-documents-to-three')
        parameters = {'recipient': recipient.owner}
        outcome = await owner.request('show-documents', parameters, 'owner-show-documents-to-three', operation=operation)
        self.check(outcome.get('replayed') is False and outcome.get('detail', {}).get('documents') ==
                   {'recipient': recipient.owner, 'receivedByClient': True}, 'DOCUMENTS_EXACT_OWNER_CLIENT_RECEIPT')
        sample, card = await self.wait(recipient, lambda s: next((r for r in s.get('owner_view', {}).get('documents', [])
            if r.get('publicId') == owner.owner), None), 'recipient-own-consented-card')
        self.check(set(card) == {'publicId', 'callsign', 'biography'} and all(isinstance(v, str) for v in card.values())
                   and card['publicId'] == owner.owner and card['callsign'] == owner.view['self']['callsign']
                   and len(card['biography']) <= 256 and not any(unicodedata.category(c) in ('Cc', 'Cf') for c in ''.join(card.values())),
                   'RECIPIENT_CARD_STRICT_PUBLIC_FIELDS_AND_EXACT_PUBLIC_ID')
        require(own_truth is not None and own_truth_view_operation, 'FRESH_OWN_PROFILE_VIEW_REQUIRED')
        expected_card = {'publicId': own_truth['publicId'], 'callsign': own_truth['data']['callsign'],
                         'biography': own_truth['data']['biography']}
        self.check(card == expected_card, 'RECIPIENT_DOCUMENTS_EQUAL_VALIDATED_OWN_PROFILE_EXACTLY')
        self.evidence_row('owner_consented_document_delivery', owner=owner.ordinal, recipient=recipient.ordinal,
                          operation=operation, owner_receipt=outcome, recipient_card=card,
                          recipient_cards_before=before_cards[recipient.ordinal],
                          recipient_step=sample['sequence'], actual_draw_or_human_read_verified=False,
                          validated_owner_profile=own_truth, owner_profile_view_operation=own_truth_view_operation,
                          exact_server_own_profile_biography_equality_verified=True,
                          editor_buffer_used_as_truth=False, profile_save_or_clear_performed=False)
        replay = await owner.request('show-documents', parameters, 'documents-exact-ephemeral-replay', operation=operation)
        self.check(replay.get('replayed') is True and replay.get('detail', {}).get('documents') == outcome['detail']['documents'],
                   'DOCUMENTS_EXACT_EPHEMERAL_OUTCOME_REPLAY')
        repeated = (await recipient.sample('documents-after-outcome-replay')).get('owner_view', {}).get('documents', [])
        self.check(len([r for r in repeated if r.get('publicId') == owner.owner]) == 1
                   and next(r for r in repeated if r.get('publicId') == owner.owner) == card,
                   'DOCUMENTS_OUTCOME_REPLAY_ONE_UNCHANGED_CARD')
        await owner.request('show-documents', {'recipient': nonrecipient.owner}, 'documents-operation-other-recipient-denied',
                            operation=operation, expect_error=('идентификатор', 'принадлежит'))
        for actor in (owner, recipient, nonrecipient):
            await actor.refresh('documents-after-properties')
            self.check((economy.money(actor.view), economy.uid_hash(economy.inventory(actor.view))) == before_property[actor.ordinal],
                       'DOCUMENTS_NO_MONEY_OR_UID_DELTA')
        peer = await nonrecipient.sample('documents-nonrecipient-fresh-owner-cache')
        self.check(not any(r.get('publicId') == owner.owner for r in peer.get('owner_view', {}).get('documents', [])),
                   'FRESH_NONRECIPIENT_OWNER_CACHE_HAS_NO_CARD')
        self.evidence_row('nonrecipient_document_cache', actor=nonrecipient.ordinal, owner=nonrecipient.owner,
                          owner_view_ack_fresh=True, cards=peer.get('owner_view', {}).get('documents'),
                          universal_wire_privacy_proof=False)

    async def execute(self):
        admin, leader, member, outsider = (self.actors[i] for i in (0, 1, 2, 3))
        self.phase = 'preconditions'
        for actor in self.actors.values():
            await actor.refresh('preconditions')
        group = leader.view.get('group')
        require(isinstance(group, dict) and group.get('kind') == 'Squad' and group.get('leaderSelf') is True
                and isinstance(member.view.get('group'), dict) and member.view['group'].get('id') == group.get('id')
                and outsider.view.get('group') is None, 'POST_ECONOMIC_GROUP_STATE_REQUIRED')
        self.group = group['id']
        require(not group.get('membersHasMore') and not group.get('ranksHasMore'), 'GROUP_PROJECTION_TRUNCATED')
        require(admin.view.get('settings', {}).get('rights', 0) & 16 == 16
                and member.view.get('settings', {}).get('rights', 0) & 16 == 0, 'ACTUAL_ADMIN_RIGHTS_REQUIRED')
        rank_before = find(group['members'], lambda r: r.get('publicId') == member.owner, 'GROUP_MEMBER_MISSING')['rankId']
        require({leader.owner, member.owner}.issubset({r.get('publicId') for r in member.view['map']['members']}),
                'CURRENT_GROUP_GPS_REQUIRED')
        baseline = await member.sample('initial-group-cache')
        require(comms(baseline).get('squad_stamp'), 'CURRENT_SQUAD_STAMP_REQUIRED')
        await self.wrong_world(outsider)

        self.phase = 'formation'
        rank_id = self.operation(1, 'qa-publication-rank')
        await leader.request('society', {'command': 'DefineRank', 'group': self.group, 'rank': rank_id,
                                       'name': 'Публикация QA', 'permissions': 64}, 'define-publish-rank')
        self.retained_changes.append({'kind': 'qa_rank_defined', 'rank': rank_id, 'final_permissions_expected': 0})
        await leader.request('society', {'command': 'AssignRank', 'group': self.group,
                                       'recipient': member.owner, 'rank': rank_id}, 'grant-publish-rank')
        self.residual.append({'kind': 'member_rank', 'group': self.group, 'recipient': member.owner, 'original_rank': rank_before})
        await member.refresh('publication-current-rights')
        self.check(any(r.get('id') == rank_id and r.get('permissions', 0) & 64 for r in member.view['group']['ranks'])
                   and find(member.view['group']['members'], lambda r: r.get('publicId') == member.owner,
                            'ASSIGNED_MEMBER_MISSING').get('rankId') == rank_id, 'PUBLISH_CURRENT_RIGHTS_READBACK')
        peer_base = comms(await outsider.sample('formation-peer-baseline'))['received_sequence']
        text = await self.send(member, 'Formation', 'formation-authorized')
        row = await self.delivered(outsider, text, 6, peer_base, 'formation-delivery')
        self.check(row.get('public_id') == '' and row.get('callsign') == group['name'], 'FORMATION_SERVER_DELIVERY')
        await leader.request('society', {'command': 'DefineRank', 'group': self.group, 'rank': rank_id,
                                       'name': 'Публикация QA', 'permissions': 0}, 'revoke-publish-right')
        await member.refresh('publication-revoked-readback')
        self.check(find(member.view['group']['ranks'], lambda r: r.get('id') == rank_id,
                        'REVOKED_RANK_MISSING').get('permissions') == 0, 'PUBLISH_RIGHT_REVOKED_ACK')
        before = comms(await member.sample('formation-denial-baseline'))['received_sequence']
        denied_text = await self.send(member, 'Formation', 'formation-after-revoke')
        _, notice = await self.wait(member, lambda s: next((r for r in comms(s)['wire']
            if r.get('sequence', 0) > before and r.get('public_id') == '' and r.get('callsign') == 'Система'
            and r.get('text') == 'Нет текущего права публиковать от имени формирования.'), None), 'formation-denial')
        self.evidence_row('fresh_unbound_server_notice', text_intent=denied_text, notice=notice, strict_operation_bound=False)

        self.phase = 'group-revocation'
        base = comms(await member.sample('group-message-baseline'))['received_sequence']
        text = await self.send(leader, 'Squad', 'before-kick-squad-message')
        await self.delivered(member, text, 3, base, 'member-squad-delivery')
        # Свежий view ДО kick отодвигает обычный periodic refresh на5с. Это не скрывает
        # stale cache после kick: следующий forced view вызывается только после проверки.
        await member.refresh('prime-map-before-kick')
        captured = await member.command({'kind': 'navigation-capture'}, 'capture-real-own-navigation')
        cap = captured.get('response', {})
        require(captured.get('status') == 'navigation_captured_actual_server_payload'
                and cap.get('actual_server_delivery') is True and cap.get('software_replay') is False
                and cap.get('captured_payload', {}).get('navigation', {}).get('owner') == member.owner
                and {leader.owner, member.owner}.issubset({r.get('publicId') for r in cap.get('captured_payload', {}).get('map', {}).get('members', [])}),
                'REAL_GROUP_NAVIGATION_CAPTURE_REQUIRED')
        capture_nav = cap['captured_payload']['navigation']
        capture_hash = cap.get('decoded_payload_sha256')
        require(re.fullmatch(r'[0-9a-f]{64}', capture_hash or ''), 'CAPTURE_HASH_REQUIRED')
        self.evidence_row('actual_navigation_capture', actor=2, owner=member.owner, capture=cap)
        before = await member.sample('before-kick-cache')
        old = comms(before)
        self.check(any(r.get('channel') == 3 and r.get('text') == text for r in old['history']), 'GROUP_CACHE_PRIMED')
        await leader.request('society', {'command': 'Kick', 'group': self.group, 'recipient': member.owner}, 'kick-member')
        self.residual.append({'kind': 'membership_removed', 'group': self.group, 'recipient': member.owner})
        kick_ack = getattr(leader, 'last_owner_ack', {})
        require(kick_ack.get('operation') == self.operation(1, 'kick-member'), 'ACTUAL_KICK_ACK_BINDING_REQUIRED')
        at = kick_ack['monotonic']
        require(time.monotonic() - at <= self.args.cache_seconds <= 2, 'KICK_ACK_ALREADY_OUTSIDE_CACHE_WINDOW')
        # До этого наблюдения НЕТ forced view/refresh на исключённом клиенте.
        cleared, _ = await self.group_cache(member, old['squad_stamp'], old['group_sequence'], False,
                                             'kick-cache-cleared', self.args.cache_seconds)
        elapsed = time.monotonic() - at
        require(elapsed <= self.args.cache_seconds <= 2, 'KICK_CACHE_RETURNED_AFTER_DEADLINE')
        require(time.monotonic() - at <= self.args.cache_seconds <= 2, 'KICK_CACHE_PASS_AFTER_DEADLINE')
        self.check(True, 'KICK_GROUP_CHAT_GPS_CACHE_CLEARED_WITHOUT_FORCED_REFRESH')
        self.evidence_row('revocation_cache', elapsed_after_kick_ack=elapsed,
                          cache=cleared.get('owner_view'), communication=comms(cleared))
        current_navigation = cleared.get('owner_view', {}).get('navigation', {})
        self.check(current_navigation.get('scope') == capture_nav.get('scope')
                   and current_navigation.get('clientContext') == capture_nav.get('clientContext')
                   and current_navigation.get('epoch', 0) > capture_nav.get('epoch', 0), 'KICK_NAVIGATION_EPOCH_ADVANCED')
        replay = await member.command({'kind': 'navigation-replay'}, 'software-replay-captured-navigation-after-kick')
        proof = replay.get('response', {})
        require(replay.get('status') == 'navigation_software_replay_observed' and proof.get('software_replay') is True
                and proof.get('actual_network_reorder') is False and proof.get('new_server_ack') is False
                and proof.get('decoded_payload_sha256') == capture_hash, 'CAPTURED_NAVIGATION_REPLAY_BINDING_REQUIRED')
        before_replay, after_replay = proof.get('before', {}), proof.get('after', {})
        self.check(before_replay.get('navigation') == after_replay.get('navigation') == current_navigation
                   and after_replay.get('group') is None and after_replay.get('map', {}).get('members') == []
                   and after_replay.get('map', {}).get('groupMarks') == [], 'SOFTWARE_REPLAY_OLD_OWN_EPOCH_CANNOT_RESTORE_GROUP_CACHE')
        self.evidence_row('captured_navigation_software_replay', actor=2, proof=proof,
                          actual_network_reorder=False, physical_network_race_verified=False)
        await self.send(member, 'Squad', 'kicked-public-squad-intent', local_reject=True)
        await member.refresh('kicked-server-readback')
        self.check(member.view.get('group') is None and member.view['map']['members'] == []
                   and member.view['map']['groupMarks'] == [], 'KICK_FRESH_OWNER_PROJECTION')
        await leader.request('society', {'command': 'Invite', 'group': self.group, 'recipient': member.owner}, 'reinvite')
        await member.refresh('invited-not-consented')
        self.check(member.view.get('group') is None and any(r.get('id') == self.group and r.get('invited') is True
                   for r in member.view.get('groups', [])), 'INVITE_DOES_NOT_RESTORE_MEMBERSHIP')
        await member.request('society', {'command': 'AcceptInvitation', 'group': self.group}, 'explicit-rejoin-consent')
        self.residual = [r for r in self.residual if r['kind'] != 'membership_removed']
        restored, _ = await self.group_cache(member, old['squad_stamp'], old['group_sequence'], True, 'new-membership-stamp')
        await member.refresh('restored-map')
        self.check({leader.owner, member.owner}.issubset({r.get('publicId') for r in member.view['map']['members']}),
                   'CONSENT_RESTORES_ACTUAL_GPS')
        base = comms(restored)['received_sequence']
        text = await self.send(leader, 'Squad', 'restored-squad-message')
        await self.delivered(member, text, 3, base, 'restored-squad-delivery')
        await leader.request('society', {'command': 'AssignRank', 'group': self.group,
                                       'recipient': member.owner, 'rank': rank_before}, 'restore-original-rank')
        self.residual = [r for r in self.residual if r['kind'] != 'member_rank']

        self.phase = 'anonymous-audit'
        peer_base = comms(await member.sample('anonymous-peer-baseline'))['received_sequence']
        text = await self.send(leader, 'Anonymous', 'anonymous-publication')
        anonymous = await self.delivered(member, text, 5, peer_base, 'anonymous-wire')
        reference = anonymous.get('anonymous_reference', '')
        require(re.fullmatch(r'[0-9a-f]{32}', reference) and uuid.UUID(reference).int, 'ANONYMOUS_REFERENCE_MISSING')
        self.check(anonymous.get('public_id') == '' and anonymous.get('callsign') == 'Аноним'
                   and anonymous.get('scope_length') == 0 and anonymous.get('server') == ''
                   and anonymous.get('stamp') == '' and anonymous.get('message_id') == '',
                   'ANONYMOUS_RAW_WIRE_HAS_NO_AUTHOR')
        await member.refresh('ordinary-reveal-rights')
        rejected = await member.request('admin-reveal', {'reference': reference,
            'revision': member.view['settings']['revision'], 'reason': 'QA обычный клиент без Audit'},
            'ordinary-reveal-denied', expect_error=('прав', 'доступ'))
        self.check(not rejected.get('detail', {}).get('anonymous_author'), 'ORDINARY_REVEAL_HAS_NO_AUTHOR')
        await admin.refresh('audit-revision')
        parameters = {'reference': reference, 'revision': admin.view['settings']['revision'],
                      'reason': 'QA COM-002 ' + self.args.route_id}
        operation = self.operation(0, 'admin-reveal-receipt')
        revealed = await admin.request('admin-reveal', parameters, 'admin-reveal-receipt', operation=operation)
        author = revealed.get('detail', {}).get('anonymous_author', {})
        self.check(author.get('reference') == reference and author.get('public_id') == leader.owner
                   and author.get('callsign') == leader.view['self']['callsign'], 'ADMIN_SEPARATE_REVEAL')
        revision = revealed['settings']['revision']
        def same_audit(row):
            # Публичная audit projection не содержит audit Id/operation/revision.
            # Receipt связывается exact operation/replay, audit — reference+unique reason.
            try:
                return (row.get('action') == 'Раскрытие анонимного автора' and row.get('reason') == parameters['reason']
                        and json.loads(row.get('before', ''))['reference'] == reference)
            except (ValueError, KeyError, TypeError):
                return False
        audit = find(revealed.get('audit', []), same_audit, 'AUDIT_REFERENCE_REASON_NOT_PROJECTED')
        self.check(audit.get('action') == 'Раскрытие анонимного автора' and audit.get('reason') == parameters['reason'],
                   'AUDITED_REVEAL_RECEIPT')
        replay = await admin.request('admin-reveal', parameters, 'admin-reveal-exact-replay', operation=operation)
        self.check(replay.get('replayed') is True and replay.get('detail', {}).get('anonymous_author') == author
                   and replay['settings']['revision'] == revision
                   and len([r for r in replay.get('audit', []) if same_audit(r)]) == 1,
                   'ADMIN_REVEAL_REPLAY_ONE_AUDIT')

        self.phase = 'offline-private'
        member_id = member.owner
        before = comms(await leader.sample('offline-pm-notice-baseline'))['received_sequence']
        await member.stop()
        require(member.client.proc.returncode is not None and member.client.metrics.get('lease_cleanup_confirmed') is True,
                'RECIPIENT_OFFLINE_NOT_CONFIRMED')
        text = await self.send(leader, 'Private', 'offline-private-send', recipient=member_id)
        _, notice = await self.wait(leader, lambda s: next((r for r in comms(s)['wire']
            if r.get('sequence', 0) > before and r.get('public_id') == '' and r.get('callsign') == 'Система'
            and r.get('text') == 'PM сохранено для доставки.'), None), 'offline-pm-saved-notice', 10)
        self.evidence_row('offline_saved_notice', notice=notice, text_intent=text, strict_operation_bound=False)
        await member.boot(reconnect=True)
        require(member.owner == member_id, 'RECONNECT_PUBLIC_ID_CHANGED')
        row = await self.delivered(member, text, 2, 0, 'offline-private-delivery')
        message_id = row.get('message_id', '')
        require(re.fullmatch(r'[0-9a-f]{32}', message_id) and uuid.UUID(message_id).int
                and row.get('public_id') == leader.owner and row.get('callsign') == leader.view['self']['callsign'],
                'OFFLINE_PRIVATE_DTO_IDENTITY_MISMATCH')
        await self.wait(member, lambda s: message_id in comms(s)['confirmed_message_ids'], 'offline-private-server-confirm', 10)
        self.check(True, 'OFFLINE_PM_REAL_MESSAGE_ID_SAME_PUBLIC_ID_AND_SERVER_CONFIRM')
        await admin.refresh('admin-after-pm')
        admin_state = comms(await admin.sample('admin-pm-privacy'))
        self.evidence_row('bounded_admin_pm_nonreceipt', private_text=text,
            absent_in_last32_wire=not any(r.get('text') == text for r in admin_state['wire']),
            strong_privacy_proof=False, fresh_admin_view_operation=True)
        self.check(not any(text in json.dumps(r, ensure_ascii=False) for r in admin.view.get('audit', [])),
                   'ADMIN_AUDIT_READBACK_NO_THIS_PM')
        self.gaps.append({'id': 'ADMIN_PM_STRONG_NONDISCLOSURE', 'status': 'bounded_observation',
            'reason': 'Сохранены свежие admin view ACK/audit и last32 wire; отсутствие PM в окне '
                      'не доказывает универсальную недоступность через все API.'})

        self.phase = 'contacts'
        await self.physical('contacts')
        positions = [await actor.sample('contact-position') for actor in (leader, outsider)]
        a, b = (r['current_position'] for r in positions)
        if sum((a[k] - b[k]) ** 2 for k in ('x', 'y', 'z')) > 9:
            self.gaps.append({'id': 'CONTACTS_PROXIMITY', 'status': 'not_executed',
                              'reason': 'Actors1/3 не сближены до3м; нужен проверенный physical-plan contacts.'})
            self.gaps.append({'id': 'OWNER_CONSENTED_DOCUMENTS_PROXIMITY', 'status': 'not_executed',
                              'reason': 'Нужна actual близость1/3≤3м; документы на расстоянии не показываются ради PASS.'})
            raise economy.RouteError('DOCUMENTS_ACTUAL_PROXIMITY_ROUTE_REQUIRED')
        else:
            await self.documents(leader, outsider, member)
            self.phase = 'contacts'
            await leader.refresh('contact-before-a')
            await outsider.refresh('contact-before-b')
            if any(r.get('publicId') == outsider.owner for r in leader.view.get('contacts', [])):
                self.gaps.append({'id': 'CONTACTS_NEW_CONSENT', 'status': 'preexisting_state',
                                  'reason': 'Actors1/3 уже контакты; существующую связь ради PASS не удаляем.'})
            else:
                await leader.request('society', {'command': 'RequestContact', 'recipient': outsider.owner}, 'request-contact')
                await outsider.refresh('contact-offer-readback')
                self.check(not any(r.get('publicId') == outsider.owner for r in leader.view['contacts'])
                           and not any(r.get('publicId') == leader.owner for r in outsider.view['contacts'])
                           and any(r.get('publicId') == leader.owner for r in outsider.view['contactRequests']),
                           'CONTACT_OFFER_WITHOUT_IMPLICIT_CONSENT')
                await outsider.request('society', {'command': 'AcceptContact', 'recipient': leader.owner}, 'explicit-contact-consent')
                await leader.refresh('contact-final-a')
                await outsider.refresh('contact-final-b')
                self.check(any(r.get('publicId') == outsider.owner for r in leader.view['contacts'])
                           and any(r.get('publicId') == leader.owner for r in outsider.view['contacts']),
                           'CONTACT_CONSENT_BOTH_OWNER_PROJECTIONS')
                self.retained_changes.append({'kind': 'consented_synthetic_contact', 'actors': [1, 3]})

        self.phase = 'personal-ownership'
        if not await self.physical('storage'):
            self.gaps.append({'id': 'PERSONAL_STORAGE_FOREIGN_UID', 'status': 'not_executed',
                              'reason': 'Нет проверенного physical-plan storage для actors1/3; перемещение не подменяется.'})
        else:
            point = self.args.physical_plan['storage'].get('point')
            require(isinstance(point, str) and re.fullmatch(r'[a-z0-9-]{1,64}', point), 'STORAGE_POINT_REQUIRED')
            await leader.refresh('personal-owner-before')
            await outsider.refresh('personal-outsider-before')
            candidates = [r for r in economy.inventory(leader.view) if r.get('parent') == str(uuid.UUID(int=0))
                          and r.get('slot') == 0 and not any(c.get('parent') == r['id'] for c in economy.inventory(leader.view))]
            require(candidates, 'OWN_LEAF_ITEM_REQUIRED')
            chosen = min(candidates, key=lambda r: r['id'])
            uid, quantity = chosen['id'], chosen['quantity']
            before1, before3 = economy.ids(leader.view), economy.ids(outsider.view)
            # Сначала тот же public API должен работать у outsider со СВОИМ UID; иначе
            # отказ чужого UID мог бы быть лишь geometry/weight/неверным point.
            own3 = next((r for r in economy.inventory(outsider.view) if r.get('parent') == str(uuid.UUID(int=0))
                         and r.get('slot') == 0 and not any(c.get('parent') == r['id'] for c in economy.inventory(outsider.view))), None)
            require(own3 is not None, 'OUTSIDER_OWN_CONTROL_ITEM_REQUIRED')
            for action in ('DepositPersonal', 'WithdrawPersonal'):
                await outsider.request('storage', {'command': action, 'point': point, 'item': own3['id']}, 'outsider-control-' + action)
            self.check(economy.ids(outsider.view) == before3, 'OUTSIDER_REAL_STORAGE_CONTROL')
            await leader.request('storage', {'command': 'DepositPersonal', 'point': point, 'item': uid}, 'owner-personal-deposit')
            self.residual.append({'kind': 'stored_personal_uid', 'actor': 1, 'uid': uid, 'point': point})
            container = find(leader.view['containers'], lambda r: r.get('kind') == 'Personal', 'OWN_PERSONAL_CONTAINER_MISSING')
            self.check(uid not in economy.ids(leader.view) and any(r.get('id') == uid and r.get('quantity') == quantity
                       for r in container['items']), 'OWNER_STORED_UID_READBACK')
            await outsider.request('storage', {'command': 'WithdrawPersonal', 'point': point, 'item': uid},
                                   'foreign-personal-uid-denied', expect_error=('предмет', 'найден', 'uid'))
            await leader.refresh('owner-after-foreign-withdraw')
            await outsider.refresh('outsider-after-foreign-withdraw')
            container = find(leader.view['containers'], lambda r: r.get('kind') == 'Personal', 'OWN_CONTAINER_AFTER_DENIAL_MISSING')
            self.check(any(r.get('id') == uid and r.get('quantity') == quantity for r in container['items'])
                       and economy.ids(outsider.view) == before3 and uid not in economy.ids(leader.view),
                       'FOREIGN_DENIAL_PRESERVES_OWNER_UID')
            await leader.request('storage', {'command': 'WithdrawPersonal', 'point': point, 'item': uid}, 'owner-normal-withdraw')
            container = find(leader.view['containers'], lambda r: r.get('kind') == 'Personal', 'OWN_CONTAINER_AFTER_WITHDRAW_MISSING')
            self.check(economy.ids(leader.view) == before1 and not any(r.get('id') == uid for r in container['items']),
                       'NORMAL_OWNER_WITHDRAW_SAME_UID_SET')
            self.residual = [r for r in self.residual if r['kind'] != 'stored_personal_uid']
        self.phase = 'complete'


async def run(args):
    started = time.monotonic()
    require(args.run == 't3-r1', 'ONLY_ASSIGNED_T3_R1_ALLOWED')
    values = native.isolated.load(args.run)
    require(values.get('purpose') == PURPOSE and re.fullmatch(r'[0-9a-f]{32}', values.get('run_id', ''))
            and uuid.UUID(values['run_id']).int > 0, 'S3_ISOLATION_REQUIRED')
    args.client = args.client.absolute()
    require(args.client.name in ('DevGameS3', 'DevGameS3.exe') and args.client.is_file()
            and os.access(args.client, os.X_OK) and not args.client.is_symlink(), 'S3_NATIVE_EXECUTABLE_REQUIRED')
    require(digest(args.client) == args.client_sha256, 'COHERENT_CLIENT_SHA_MISMATCH')
    manifest = bounded_json(args.source_manifest)
    sources = manifest.get('runtime_sources')
    require(isinstance(sources, dict) and 8 <= len(sources) <= 32, 'SOURCE_MANIFEST_REQUIRED')
    for path, expected in sources.items():
        require(not Path(path).is_absolute() and '..' not in Path(path).parts
                and re.fullmatch(r'[0-9a-f]{64}', expected), 'SOURCE_MANIFEST_ENTRY_REJECTED')
    actual = {path: digest(ROOT / path) for path in sources}
    require(actual == sources, 'SOURCE_BASELINE_CHANGED_REVIEW_AND_REBIND')
    require(sources.get('tools/s3/comms-isolation-route.py') == digest(Path(__file__)), 'RUNNER_NOT_BOUND_TO_SOURCE_MANIFEST')
    population = native.read_private(native.isolated.run_path(args.run) / 'private/population.json')
    require(population.get('purpose') == PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True
            and len(population.get('accounts', [])) == 50, 'ASSIGNED_SYNTHETIC_POPULATION_REQUIRED')
    await asyncio.to_thread(native.owned_common_preflight, values)
    native.isolated.private_directory(OUTPUT, create=True)
    evidence = OUTPUT / (args.route_id + '-' + uuid.uuid4().hex[:12])
    native.isolated.private_directory(evidence, create=True)
    native.write_private(evidence / 'sources-before.json', actual)
    route = Route(args, values, evidence, started)
    for ordinal in (0, 1, 2, 3):
        row = find(population['accounts'], lambda r: r.get('ordinal') == ordinal, 'QA_ORDINAL_NOT_PREPARED')
        require(row.get('world_owner') is (ordinal == 0), 'QA_OWNER_ORDINAL_GUARD')
        require(str(uuid.UUID(row['account_id'])) == row['account_id'], 'QA_ACCOUNT_IDENTITY')
        credential = native.read_private(native.isolated.run_path(args.run) / 'private' / f'client-{ordinal:02}.json', 2048)
        require(set(credential) == {'login', 'email', 'password'}
                and re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
                and credential.get('email') == credential['login'] + '@invalid'
                and re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', '')), 'S3_CREDENTIAL_SCHEMA')
        route.actors[ordinal] = Actor(route, ordinal, row, credential)
    route.namespace_trace = NamespaceTrace(args, values)
    # Тот же lock, что у экономического runner: нельзя пересекаться на actors/lease.
    lock = os.open(native.isolated.run_path(args.run) / 'private/.economic-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    info = os.fstat(lock)
    if not (stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) == 0o600
            and info.st_nlink == 1):
        os.close(lock)
        raise economy.RouteError('COMMS_LOCK_REJECTED')
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        os.close(lock)
        raise economy.RouteError('ECONOMIC_OR_COMMS_ROUTE_ALREADY_RUNNING') from None
    try:
        native.isolated.private_write(native.isolated.run_path(args.run) / 'private' / ('.comms-attempt-' + args.route_id + '.json'),
            json.dumps({'purpose': PURPOSE, 'run_id': values['run_id'], 'route_id': args.route_id,
                        'evidence': str(evidence)}, separators=(',', ':')))
    except FileExistsError:
        fcntl.flock(lock, fcntl.LOCK_UN)
        os.close(lock)
        raise economy.RouteError('COMMS_ROUTE_ID_ALREADY_USED') from None
    loop = asyncio.get_running_loop()
    for sig in (signal.SIGINT, signal.SIGTERM):
        loop.add_signal_handler(sig, route.interrupted.set)
    heartbeat = asyncio.create_task(route.heartbeat())
    failure, cleanup = None, []
    try:
        async with asyncio.timeout(max(1, args.seconds - 35)):
            for ordinal in (0, 1, 2, 3):
                await route.actors[ordinal].boot()
            await route.execute()
    except Exception as error:
        failure = ('QA_ORDINAL_LEASE_ALREADY_ACTIVE' if any(a.client and a.client.metrics.get('existing_lease_rejected')
                   for a in route.actors.values()) else economy.code(error))
    finally:
        route.interrupted.set()
        heartbeat.cancel()
        await asyncio.gather(heartbeat, return_exceptions=True)
        stopped = await asyncio.gather(*(a.stop() for a in route.actors.values() if a.active), return_exceptions=True)
        cleanup = [economy.code(e) for e in stopped if isinstance(e, BaseException)]
        fcntl.flock(lock, fcntl.LOCK_UN)
        os.close(lock)
    after = {p: digest(ROOT / p) for p in sources}
    native.write_private(evidence / 'sources-after.json', after)
    if after != actual:
        failure = failure or 'SOURCE_SNAPSHOT_CHANGED'
    leases = all(a.transports and all(t['metrics'].get('lease_cleanup_confirmed') is True for t in a.transports)
                 for a in route.actors.values())
    summary = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
        'client_sha256': args.client_sha256, 'source_manifest_sha256': digest(args.source_manifest), 'protocol': 204,
        'comms_route_protocol': 3,
        'route_id': args.route_id, 'elapsed_seconds': round(time.monotonic() - started, 3),
        'failure': failure, 'phase': route.phase, 'step': route.step, 'checks': dict(route.checks),
        'supported_route_complete': failure is None, 'full_com_nav_verified': False, 'full_t3_complete': False,
        'gaps': route.gaps, 'residual_state': route.residual, 'retained_changes': route.retained_changes, 'leases_cleaned': leases,
        'cleanup_errors': cleanup, 'source_snapshot_unchanged': after == actual, 'microphone_requested': False}
    native.write_private(evidence / 'summary.json', summary)
    native.write_private(evidence / 'private-transports.json', {str(i): a.transports for i, a in route.actors.items()})
    print('S3 COM/NAV: ' + ('ограниченный маршрут завершён, gaps сохранены' if failure is None else 'не проверено: ' + failure)
          + '; ' + str(evidence / 'summary.json'))
    return 0 if failure is None and leases and not cleanup else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__, epilog='Только после source review, интеграции hooks '
        'и coherent product documents/NAV/WrongWorld/R8 + QA v3 rebuild. Старые клиенты отклоняются до gameplay mutation; '
        'docs flow требует реальной близости1/3≤3м.')
    parser.add_argument('--run', required=True, choices=['t3-r1'])
    parser.add_argument('--client', required=True, type=Path)
    parser.add_argument('--client-sha256', required=True)
    parser.add_argument('--source-manifest', required=True, type=Path)
    parser.add_argument('--world-runtime', required=True, type=Path,
                        help='Новый private runtime-SESSION-N.json собственного trace-enabled world startup; старый Linux9 не годится')
    parser.add_argument('--route-id', required=True, help='Новое уникальное имя попытки: 1..40 ASCII; не переиспользовать после частичного прогона')
    parser.add_argument('--seconds', type=int, default=600)
    parser.add_argument('--cache-seconds', type=float, default=2, help='Предел очистки cache после actual kick ACK, .5..2с; нельзя расширять до natural refresh ради PASS')
    parser.add_argument('--physical-plan', type=Path, help='JSON с явными contacts/storage waypoints для actors1/3; optional, без teleport')
    args = parser.parse_args()
    if not 180 <= args.seconds <= 900 or not .5 <= args.cache_seconds <= 2 or not re.fullmatch(r'[A-Za-z0-9_-]{1,40}', args.route_id):
        parser.error('seconds180..900; cache-seconds.5..2; route-id1..40 ASCII')
    if not re.fullmatch(r'[0-9a-f]{64}', args.client_sha256):
        parser.error('client-sha256:64 lowercase hex')
    args.headless, args.probe_command_limit, args.probe_status_interval, args.probe_metrics_only = True, 256, .2, False
    try:
        args.physical_plan = bounded_json(args.physical_plan, 16384) if args.physical_plan else {}
        require(isinstance(args.physical_plan, dict) and set(args.physical_plan).issubset({'contacts', 'storage'}), 'PHYSICAL_PLAN_ROOT_SCHEMA')
        return asyncio.run(run(args))
    except Exception as error:
        print('S3 COM/NAV: setup отклонён: ' + economy.code(error) + '; credentials не выведены', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
