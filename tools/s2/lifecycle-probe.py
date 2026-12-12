#!/usr/bin/env python3
"""Ограниченный native lifecycle T2 в isolated QA; миром управляет только root --phases."""
import argparse
import asyncio
import base64
import hashlib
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

ROOT = Path(__file__).resolve().parents[2]


def module(name, path):
    import importlib.util
    spec = importlib.util.spec_from_file_location(name, path)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


gameplay = module('s2_lifecycle_gameplay', ROOT / 'tools/s2/gameplay-probe.py')
isolated = gameplay.isolated


def check(condition, code):
    if not condition:
        raise ValueError(code)


def read_private(path, limit=1024 * 1024):
    path = Path(path)
    check(not any(p.is_symlink() for p in (path, *path.parents)), 'PRIVATE_SYMLINK')
    with path.open('rb') as stream:
        info = os.fstat(stream.fileno())
        check(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
              and info.st_uid == os.getuid() and info.st_nlink == 1
              and 0 < info.st_size <= limit, 'PRIVATE_FILE_REJECTED')
        return json.load(stream)


def number(row, key):
    value = row.get(key)
    check(type(value) in (int, float) and math.isfinite(value), 'INVALID_NUMBER')
    return value


def digest(value):
    return hashlib.sha256(str(value).encode()).hexdigest()


def count(snapshot, template):
    return sum(item['quantity'] for item in snapshot['items'] if item['template'] == template)


class AuditedClient:
    async def read(self):
        original = self.proc.stdout
        metrics = self.metrics
        class Stream:
            async def readline(self):
                line = await original.readline()
                if any(code in line for code in (b'Exception:', b'S1_BOOTSTRAP_FAILED', b'S2_SIMULATION_FAILED')):
                    metrics['errors'] += 1
                return line
        self.proc.stdout = Stream()
        try:
            await super().read()
        finally:
            self.proc.stdout = original


class HoldClient(AuditedClient, gameplay.ProbeClient):
    """Тот же login/ticket/owner probe; hold разрешает только штатный ChooseArrival(0)."""
    pass


class PairClient(AuditedClient, gameplay.load.Client):
    async def http(self, path, body=None):
        result = await asyncio.to_thread(gameplay.qa_api, self.args.common, path, self.token, body)
        if path == 'login':
            check(result.get('account_id') == self.args.pair_accounts[self.index], 'PAIR_LOGIN_IDENTITY')
        if path == 'catalog':
            servers = result.get('servers', [])
            check(len(servers) == 1 and servers[0].get('server_id') == self.args.server_id
                  and servers[0].get('host') == '127.0.0.1' and servers[0].get('port') == 7877
                  and servers[0].get('profile_version') == 's2.0.2-dev'
                  and servers[0].get('protocol_version') == 's1-v1'
                  and servers[0].get('available') is True
                  and type(servers[0].get('online')) is int and 0 <= servers[0]['online'] <= 2,
                  'PAIR_CATALOG_IDENTITY')
        return result


class Run:
    def __init__(self, args):
        self.args = args
        self.started = time.monotonic()
        args.total_deadline = self.started + args.seconds
        self.deadline = args.total_deadline
        self.values = isolated.load(args.run)
        args.common, args.server_id = 'http://127.0.0.1:5180', self.values['server']
        args.reuse_private, args.scenario = True, 'h0'
        self.base = isolated.run_path(args.run)
        self.private = self.base / ('native-lifecycle-' + secrets.token_hex(6))
        isolated.private_directory(self.private, True)
        isolated.private_directory(args.phases)
        self.nonce = secrets.token_hex(16)
        self.phase_number = 0
        self.client = None
        self.pair = []
        self.pair_owners = []
        self.runner = None
        self.runner_reader = None
        self.runner_private = None
        self.interrupted = asyncio.Event()
        self.sequence = 0
        self.owner = None
        self.next_ping = 0
        self.result = {'purpose': isolated.PURPOSE, 'profile': 's2.0.2-dev', 'mode': args.mode,
                       'synthetic_initial_state': True, 'fixture_gameplay_progress': False,
                       'restart_kind': 'graceful' if args.mode != 'freeze' else None,
                       'verified': {}, 'not_verified': [], 'failure': None, 'phases': []}

    def remaining(self, reserve=0):
        check(not self.interrupted.is_set(), 'INTERRUPTED')
        remaining = self.deadline - time.monotonic() - reserve
        check(remaining > 0, 'TOTAL_DEADLINE')
        return remaining

    async def wait(self, predicate, seconds, label, guard=None):
        until = min(self.deadline - 35, time.monotonic() + seconds)
        while time.monotonic() < until:
            self.remaining()
            if guard:
                await guard()
            answer = predicate()
            if answer:
                return answer
            await asyncio.sleep(.05)
        raise ValueError('UNOBSERVED_' + re.sub(r'[^A-Z0-9_]', '_', label.upper()))

    async def fixture(self, label):
        # inspect идёт только через проверенный typed ScenarioFixture. Нет SQL/повторного seed.
        report, path = await gameplay.fixture(self.args, 'inspect', self.args.account_id,
            label=label + '-' + self.private.name.removeprefix('native-lifecycle-'))
        check(report.get('account_id') == self.args.account_id
              and report.get('server_id') == self.values['server'], 'READBACK_IDENTITY')
        return report, path

    async def phase(self, name, before_request=None):
        directory = self.args.phases
        self.phase_number += 1
        nonce = self.nonce + '-' + str(self.phase_number)
        if before_request:
            before_request()
        requested = time.monotonic()
        gameplay.write_json(directory / 'request.json', {'phase': name, 'nonce': nonce,
            'number': self.phase_number}, replace=True)
        self.result['phases'].append({'phase': name, 'requested_monotonic': requested})

        def completed():
            response = directory / 'response.json'
            if not response.exists():
                return False
            answer = read_private(response, 1024)
            return answer == {'phase': name, 'nonce': nonce, 'completed': True}

        await self.wait(completed, 95, 'root_' + name)
        self.result['phases'][-1]['completed_monotonic'] = time.monotonic()
        return requested

    def refresh(self):
        gameplay.write_json(Path(self.args.control), {'phase': 'hold', 'sequence': self.sequence,
            'expected_owner': self.owner, 'expires_unix_seconds': time.time() + 12}, replace=True)

    async def guard_native(self):
        client = self.client
        check(client and client.proc and client.proc.returncode is None, 'NATIVE_EXITED')
        check(client.metrics['errors'] == 0, 'NATIVE_ERRORS')
        check(not client.reader.done(), 'NATIVE_READER_STOPPED')
        now = time.monotonic()
        check(now - client.last_pong <= 15, 'NATIVE_HEARTBEAT')
        if now >= self.next_ping:
            self.refresh()
            await client.send(kind='ping')
            self.next_ping = now + .5
        if not getattr(client, 'sample_time', 0):
            return
        check(now - client.sample_time <= 1.5, 'NATIVE_SAMPLE_STALE')
        row = client.latest
        check(row.get('probe_kind') == 'isolated-hunger-craft-use', 'WRONG_PROBE')
        check(not str(row.get('phase_status', '')).endswith('_abort'), 'PROBE_ABORT')
        if row.get('projection_ready') is True:
            check(row.get('owner_public_id') == self.owner, 'OWNER_CHANGED')
            check(row.get('life') == 0 and row.get('bleeding_total') == 0, 'LIFE_OR_BLEEDING')

    async def connect(self, private):
        self.sequence += 1
        self.args.control = str(self.private / ('hold-' + str(self.sequence) + '.json'))
        self.refresh()
        self.client = HoldClient(self.args, 0, private)
        await self.client.start()
        def ready():
            row = getattr(self.client, 'latest', {})
            return (row.get('projection_ready') is True and row.get('connected') is True
                and row.get('avatar_ready') is True and row.get('streaming_ready') is True
                and row.get('sequence') == self.sequence and row.get('phase_status') == 'hold'
                and not row.get('arrival_selection_allowed') and row)
        return dict(await self.wait(ready, 45, 'hold_ready', self.guard_native))

    async def disconnect(self):
        client = self.client
        check(client is not None, 'NO_NATIVE_CLIENT')
        stop = asyncio.create_task(client.stop())
        try:
            await asyncio.wait_for(client.proc.wait(), min(12, self.remaining()))
            native_exited = time.monotonic()
            await asyncio.wait_for(stop, min(33, self.remaining()))
        except BaseException:
            stop.cancel()
            await asyncio.gather(stop, return_exceptions=True)
            raise
        check(client.proc.returncode == 0, 'NATIVE_EXIT_NONZERO')
        check(client.metrics.get('lease_cleanup_confirmed') is True
              and not client.metrics.get('cleanup_error') and not client.metrics.get('logout_error'),
              'LEASE_CLEANUP_UNCONFIRMED')
        check(client.metrics['errors'] == 0, 'NATIVE_ERRORS')
        metrics = {key: client.metrics.get(key) for key in ('samples', 'errors', 'pongs', 'lease_cleanup_confirmed')}
        self.result.setdefault('clients', []).append(dict(metrics, exit_code=client.proc.returncode))
        self.client = None
        return native_exited

    async def read_runner(self):
        while line := await self.runner.stdout.readline():
            check(len(line) <= 4096, 'RUNNER_OUTPUT_REJECTED')
            text = line.decode(errors='replace').strip()
            prefix = 'S2 H0 private control/signals: '
            if text.startswith(prefix):
                candidate = Path(text[len(prefix):])
                check(candidate.parent == self.base and re.fullmatch(r'native-h0-[a-f0-9]{12}', candidate.name),
                      'RUNNER_PRIVATE_REJECTED')
                isolated.private_directory(candidate)
                check(self.runner_private is None, 'RUNNER_PRIVATE_REPEATED')
                self.runner_private = candidate

    async def restart(self):
        stage = 'craft' if self.args.mode == 'craft-restart' else 'water'
        command = [sys.executable, str(ROOT / 'tools/s2/gameplay-probe.py'), '--run', self.args.run,
            '--client', self.args.client, '--fixture-dll', str(self.args.fixture_dll),
            '--pause-at', stage + '-start', '--seconds', '180']
        if self.args.window:
            command.append('--window')
        self.runner = await asyncio.create_subprocess_exec(*command, stdout=asyncio.subprocess.PIPE,
            stderr=asyncio.subprocess.DEVNULL, start_new_session=True, limit=8192)
        check(os.getpgid(self.runner.pid) == self.runner.pid, 'OWN_RUNNER_GROUP_NOT_CONFIRMED')
        self.result['runner_process'] = {'pid': self.runner.pid, 'process_group': self.runner.pid}
        self.runner_reader = asyncio.create_task(self.read_runner())

        def marker():
            check(self.runner.returncode is None, 'PAUSED_RUNNER_EARLY_EXIT')
            check(not self.runner_reader.done(), 'PAUSED_RUNNER_READER_STOPPED')
            path = self.runner_private / 'signals/restart-ready.json' if self.runner_private else None
            return read_private(path) if path and path.exists() else False

        ready = await self.wait(marker, 90, 'restart_marker')
        self.args.account_id = ready['account_id']
        check(ready['stage'] == stage and ready['server_id'] == self.values['server'], 'MARKER_IDENTITY')
        original, current = ready['original_action'], ready['ready_snapshot']
        self.owner = original['owner_public_id']
        check(re.fullmatch(r'DG-[a-f0-9]{32}', self.owner) is not None, 'MARKER_OWNER')
        check(Path(ready['control']) == self.runner_private / 'phase.json', 'MARKER_CONTROL')
        duration = 15 if stage == 'craft' else 5

        def active_before_stop():
            now = time.monotonic()
            check(now < number(ready, 'observed_monotonic') + 1.5
                  and 0 <= now - number(ready, 'sample_monotonic') <= 1.5,
                  'RESTART_MARKER_STALE')
            check(time.time() < number(ready, 'deadline_unix_seconds'), 'RESTART_WINDOW_EXPIRED')
            check(current.get('phase_status') == 'restart_stage_ready' and current.get('projection_ready') is True
                  and current.get('owner_public_id') == self.owner and current.get('life') == 0
                  and current.get('bleeding_total') == 0, 'RESTART_STAGE_NOT_READY')
            check(abs(number(original, 'action_duration') - duration) < .05
                  and abs(number(current, 'action_duration') - duration) < .05
                  and number(original, 'action_ends') == number(current, 'action_ends'), 'ORIGINAL_ACTION_CHANGED')
            remaining = number(current, 'action_ends') - number(current, 'server_time') - (now - ready['sample_monotonic'])
            check(remaining > .5, 'ORIGINAL_DUE_BEFORE_STOP_REQUEST')
            self.result['verified']['active_at_stop_request'] = {'stage': stage, 'duration_seconds': duration,
                'remaining_lower_bound_seconds': round(remaining, 4),
                'sample_age_seconds': round(now - ready['sample_monotonic'], 4)}

        await self.phase('world-stop', active_before_stop)
        # ACK подтверждает фактическую остановку own container; это graceful restart, не crash.
        await self.phase('world-start')
        await asyncio.wait_for(self.runner.wait(), min(110, self.remaining(70)))
        await self.runner_reader
        child = read_private(self.runner_private / 'summary.json')
        check(self.runner.returncode == 1 and child.get('failure') is None
              and child.get('paused_stage') == stage and child.get('interrupted') is False,
              'PAUSED_RUNNER_RESULT')
        check(child.get('account_id') == self.args.account_id and child.get('server_id') == self.values['server'],
              'CHILD_IDENTITY')
        check(child.get('not_verified') == ['restart_requested_root_controls_dedicated_and_reconnect'],
              'PAUSED_RUNNER_UNVERIFIED')
        metrics = child.get('client', {})
        check(metrics.get('exit_code') == 0 and metrics.get('errors') == 0
              and metrics.get('lease_cleanup_confirmed') is True
              and not metrics.get('cleanup_error') and not metrics.get('logout_error'), 'PAUSED_CHILD_CLEANUP')
        self.result['paused_runner'] = {'exit_code': self.runner.returncode, 'passed': False,
            'expected_not_verified': True, 'native_exit_code': metrics['exit_code'],
            'lease_cleanup_confirmed': True}
        seed = read_private(Path(child['fixture_evidence']))
        check(seed.get('account_id') == self.args.account_id and seed.get('server_id') == self.values['server'],
              'SEED_IDENTITY')
        before = seed['after']
        check(before['public_id'] == self.owner, 'SEED_OWNER')
        baseline = child.get('durable_after')
        check(isinstance(baseline, dict), 'CHILD_READBACK_MISSING')
        self.result.update(account_id=self.args.account_id, server_id=self.values['server'],
            child_summary=str(self.runner_private / 'summary.json'), seed_evidence=child['fixture_evidence'])
        self.verify_inventory(before, baseline, stage)
        connected = await self.connect(self.runner_private)
        check(connected.get('action_ends') == 0 and connected.get('hunger') == 0
              and connected.get('thirst') == 0, 'RECONNECT_RESULT_OR_RELIEF')
        check(connected.get('cloth') == (4 if stage == 'craft' else 2)
              and connected.get('bandages') == (2 if stage == 'craft' else 3)
              and connected.get('water_ml') == 1000 and connected.get('food') == 1,
              'RECONNECT_INVENTORY')
        self.result['verified']['native_reconnect'] = {'same_owner': True, 'action_ends': 0,
            'hunger': 0, 'thirst': 0, 'cloth': connected['cloth'], 'bandages': connected['bandages'],
            'water_ml': connected['water_ml'], 'food': connected['food']}
        # Получить новый sample после исходного due: hold не отправляет Craft/Use.
        observe_until = time.monotonic() + duration + 2
        await self.wait(lambda: time.monotonic() >= observe_until and self.client.sample_time >= observe_until,
            duration + 4, 'no_late_result', self.guard_native)
        late = dict(self.client.latest)
        check(late['action_ends'] == 0 and all(late[k] == connected[k] for k in
              ('cloth', 'bandages', 'water_ml', 'food', 'money', 'weight_grams', 'hunger', 'thirst')),
              'LATE_RESULT_OR_RELIEF')
        check(number(late, 'health') < number(connected, 'health'), 'NO_NATURAL_HP_DRIFT')
        await self.disconnect()
        final, path = await self.fixture('after-reconnect')
        self.verify_inventory(before, final['snapshot'], stage, baseline)
        self.verify_vitals(before, baseline, final['snapshot'])
        check(final['snapshot']['craft'] is None, 'PERSISTENT_CRAFT_NOT_CLEARED')
        self.result['verified']['restart_cancellation'] = {'persistent_craft_null': True,
            'no_late_result': True, 'no_relief': True, 'natural_hp_drift': True,
            'before_state_sha256': seed['seeded_state_sha256'], 'after_state_sha256': final['state_sha256']}
        self.result['durable_evidence'] = str(path)

    def verify_inventory(self, before, after, stage, baseline=None):
        before_items = {item['uid']: item for item in before['items']}
        after_items = {item['uid']: item for item in after['items']}
        check(len(before_items) == len(before['items']) and len(after_items) == len(after['items']), 'DUPLICATE_UID')
        added = set(after_items) - set(before_items)
        check(not (set(before_items) - set(after_items)), 'ORIGINAL_UID_REMOVED')
        check(len(added) == (0 if stage == 'craft' else 1), 'UNEXPECTED_RESULT_UID')
        for uid, item in before_items.items():
            expected = dict(item)
            if stage == 'water' and item['template'] == 'Cloth':
                expected['quantity'] -= 2
            if stage == 'water' and uid == after['hands_uid']:
                check(item['template'] == 'Water', 'UNEXPECTED_HANDS_ITEM')
                expected['slot'] = 'Hands'
            elif stage == 'water' and uid == before['hands_uid']:
                check(after_items[uid]['slot'] in ('Storage', 'Weapon'), 'UNEXPECTED_PREVIOUS_HANDS_SLOT')
                expected['slot'] = after_items[uid]['slot']
            check(after_items[uid] == expected, 'ITEM_FIELDS_CHANGED')
        check(after['hands_uid'] == before['hands_uid'] if stage == 'craft' else
              after['hands_uid'] in before_items and before_items[after['hands_uid']]['template'] == 'Water',
              'DURABLE_HANDS_IDENTITY')
        for uid in added:
            check(after_items[uid]['template'] == 'Bandage' and after_items[uid]['quantity'] == 1,
                  'UNEXPECTED_CRAFT_RESULT')
        if baseline:
            check(after['items'] == baseline['items'], 'RECONNECT_UID_OR_ITEM_CHANGE')
        deltas = {key: after[key] - before[key] for key in
                  ('money', 'ammunition', 'loaded_ammo', 'water_ml', 'weight_grams')}
        check(deltas == {'money': 0, 'ammunition': 0, 'loaded_ammo': 0, 'water_ml': 0,
                         'weight_grams': 0 if stage == 'craft' else -150}, 'DURABLE_CONSERVATION')
        check(count(after, 'Cloth') == (4 if stage == 'craft' else 2)
              and count(after, 'Bandage') == (2 if stage == 'craft' else 3)
              and count(after, 'Food') == 1, 'DURABLE_QUANTITY')
        skill_delta = {key: after['skills'][key] - before['skills'][key] for key in before['skills']}
        check(skill_delta == {'general': 0 if stage == 'craft' else 5, 'medicine': 0,
            'crafting': 0 if stage == 'craft' else 5, 'repair': 0}, 'DURABLE_XP')
        self.result['verified']['inventory'] = {'exact_original_uids_and_expected_fields': True,
            'uids_unchanged_after_reconnect': baseline is not None, 'added_bandage_uids': len(added),
            'deltas': deltas, 'skill_delta': skill_delta,
            'original_uids_sha256': digest('\n'.join(sorted(before_items))),
            'final_uids_sha256': digest('\n'.join(sorted(after_items)))}

    def verify_vitals(self, before, baseline, after):
        check(after['life'] == 'Conscious' and sum(after['bleeding']) == 0
              and after['hunger'] == 0 and after['thirst'] == 0, 'DURABLE_LIFE_OR_RELIEF')
        check(after['blood_ml'] == before['blood_ml'] and after['fractures'] == before['fractures']
              and after['stabilized_fractures'] == before['stabilized_fractures']
              and after['diseases'] == before['diseases'], 'DURABLE_UNEXPECTED_INJURY')
        check(len(after['body_health']) == 7 and len(baseline['body_health']) == 7,
              'DURABLE_BODY_SHAPE')
        check(all(a <= b + .001 for a, b in zip(after['body_health'], baseline['body_health']))
              and after['health'] < baseline['health'], 'RECONNECT_HEALED_OR_NO_DRIFT')

    async def prepare_common(self):
        await asyncio.to_thread(gameplay.owned_common_preflight, self.values)
        descriptor = await asyncio.to_thread(gameplay.qa_api, self.args.common, 'releases/current')
        check(descriptor.get('compatibility', {}).get('profile_revision') == 's2.0.2-dev'
              and descriptor['compatibility'].get('profile_id') == 's2', 'PROFILE_INCOMPATIBLE')
        envelope = await asyncio.to_thread(gameplay.qa_api, self.args.common,
            '/releases/' + descriptor['release_id'] + '/manifest.json')
        encoded = envelope['payload']
        payload = base64.urlsafe_b64decode(encoded + '=' * ((4 - len(encoded) % 4) % 4))
        check(hashlib.sha256(payload).hexdigest() == descriptor['payload_sha256']
              and json.loads(payload).get('channel') == 'TEST_ONLY', 'TEST_CHANNEL_REQUIRED')

    async def new_account(self, index, kind, position=None):
        # Единственный CREATE/seed нового account, до первого session; existing rows не меняются.
        record = {'login': 's2_' + secrets.token_hex(10), 'password': secrets.token_urlsafe(32)}
        record['email'] = record['login'] + '@invalid'
        gameplay.write_json(self.private / ('client-' + str(index).zfill(2) + '.json'), record)
        account = await asyncio.to_thread(gameplay.qa_api, self.args.common, 'accounts', None, record)
        return await gameplay.fixture(self.args, 'seed', account['account_id'], kind=kind, position=position)

    async def freeze(self):
        await self.prepare_common()
        seed, path = await self.new_account(0, 'hunger-thirst-zero')
        self.args.account_id = seed['account_id']
        self.owner = seed['after']['public_id']
        before = await self.connect(self.private)
        check(before['hunger'] == 0 and before['thirst'] == 0 and before['action_ends'] == 0,
              'H0_HOLD_REQUIRED')
        disconnected = await self.disconnect()
        # Отсчёт от фактического native exit; cleanup подтверждён до любого readback.
        check(time.monotonic() - disconnected < 4, 'EARLY_DISCONNECT_READBACK_MISSED')
        reports = []
        previous_read_completed = None
        for elapsed, label in ((2, 'detached-early'), (125, 'detached-frozen'), (140, 'detached-still-frozen')):
            due = previous_read_completed + 15 if elapsed == 140 else disconnected + elapsed
            await self.wait(lambda: time.monotonic() >= due, elapsed + 2, label)
            requested = time.monotonic()
            report, evidence = await self.fixture(label)
            previous_read_completed = time.monotonic()
            reports.append(report)
            self.result.setdefault('readbacks', []).append({'elapsed_after_native_exit_seconds':
                round(requested - disconnected, 3), 'evidence': str(evidence),
                'state_sha256': report['state_sha256'], 'version': report['version']})
        early, frozen, later = reports
        for report in reports:
            state = report['snapshot']
            check(state['public_id'] == self.owner and state['items'] == seed['after']['items']
                  and state['money'] == seed['after']['money'] and state['ammunition'] == seed['after']['ammunition']
                  and state['loaded_ammo'] == seed['after']['loaded_ammo'] and state['craft'] is None,
                  'FREEZE_INVENTORY_OR_IDENTITY')
        self.verify_vitals(seed['after'], early['snapshot'], frozen['snapshot'])
        check(frozen['state_sha256'] == later['state_sha256'] and frozen['version'] == later['version']
              and frozen['snapshot'] == later['snapshot'], 'OFFLINE_PHYSIOLOGY_NOT_FROZEN')
        rejoined = await self.connect(self.private)
        check(rejoined['owner_public_id'] == self.owner and rejoined['action_ends'] == 0
              and rejoined['hunger'] == 0 and rejoined['thirst'] == 0
              and rejoined['health'] <= later['snapshot']['health'] + .01,
              'FREEZE_REJOIN_HEALED_OR_CHANGED')
        await self.disconnect()
        self.result['verified']['lif_001'] = {'real_wait_seconds': 140, 'detached_physiology_drift': True,
            'frozen_state_sha256': frozen['state_sha256'], 'version_unchanged_after_125s': True,
            'state_unchanged_for_further_15s': True, 'helper_requested_no_world_restart': True,
            'same_owner_native_rejoin_after_frozen_readbacks': True,
            'inventory_exact_uids_and_fields': True}
        self.result.update(account_id=self.args.account_id, seed_evidence=str(path))

    def pair_phase(self, name, bind=True):
        owners = self.pair_owners if bind else ['', '']
        gameplay.write_json(Path(self.args.scenario_control), {'phase': name,
            'attacker': owners[0], 'patient': owners[1]}, replace=True)

    async def guard_pair(self):
        now = time.monotonic()
        for index, client in enumerate(self.pair):
            check(client.proc and client.proc.returncode is None, 'PAIR_NATIVE_EXITED')
            check(client.metrics['errors'] == 0 and not client.reader.done(), 'PAIR_NATIVE_ERROR')
            check(now - client.last_pong <= 15, 'PAIR_HEARTBEAT')
            if now >= self.next_ping:
                await client.send(kind='ping')
            if not getattr(client, 'sample_time', 0):
                continue
            check(now - client.sample_time <= 2.5, 'PAIR_SAMPLE_STALE')
            row = client.latest
            complete = (row.get('connected') is True and row.get('avatar_ready') is True
                and isinstance(row.get('owner_public_id'), str) and bool(row['owner_public_id'])
                and row.get('chest_health', -1) >= 0 and row.get('chest_bleeding', -1) >= 0
                and row.get('bleeding_total', -1) >= 0 and row.get('bandages', 0) > 0)
            if getattr(client, 'lifecycle_joined', False):
                check(complete, 'PAIR_PROJECTION_LOST')
            if complete:
                check(row.get('owner_public_id') == self.pair_owners[index], 'PAIR_OWNER_CHANGED')
                check(row.get('life') == 0 and row.get('chest_health') == (100 if index == 0 else 80)
                      and row.get('chest_bleeding') == index and row.get('bleeding_total') == index,
                      'PAIR_UNEXPECTED_INJURY_OR_HEALING')
                client.lifecycle_joined = True
        if now >= self.next_ping:
            self.next_ping = now + .5

    async def connect_pair(self):
        self.pair = []
        for index in (0, 1):
            client = PairClient(self.args, index, self.private)
            self.pair.append(client)
            await client.start()
        def ready():
            return all(getattr(client, 'lifecycle_joined', False)
                and getattr(client, 'latest', {}).get('connected') is True
                and client.latest.get('avatar_ready') is True and client.latest.get('streaming_ready') is True
                and client.latest.get('scenario_phase') == 'done' and client.latest.get('bandages') == 2
                and client.latest.get('owner_public_id') == self.pair_owners[index]
                for index, client in enumerate(self.pair))
        try:
            await self.wait(ready, 45, 'pair_full_projection', self.guard_pair)
        except Exception:
            fields=('connected','avatar_ready','streaming_ready','scenario_phase','scenario_step','current_position','life','chest_health','chest_bleeding','bleeding_total','bandages','blood','action_ends','action_duration','server_time','accepted_sequence','rejected_inputs')
            self.result['pair_failed_projection']=[{k:getattr(client,'latest',{}).get(k) for k in fields}|{'sample_age':time.monotonic()-getattr(client,'sample_time',0),'lifecycle_joined':getattr(client,'lifecycle_joined',False),'owner_matches':getattr(client,'latest',{}).get('owner_public_id')==self.pair_owners[index]} for index,client in enumerate(self.pair)]
            raise

    async def disconnect_pair(self):
        clients = self.pair[:]
        if not clients:
            return
        answers = await asyncio.wait_for(asyncio.gather(*(client.stop() for client in clients),
            return_exceptions=True), min(45, self.remaining()))
        for client, answer in zip(clients, answers):
            check(not isinstance(answer, BaseException) and client.proc and client.proc.returncode == 0
                  and client.metrics['errors'] == 0 and client.metrics.get('lease_cleanup_confirmed') is True
                  and not client.metrics.get('cleanup_error') and not client.metrics.get('logout_error'),
                  'PAIR_CLEANUP_UNCONFIRMED')
            self.result.setdefault('clients', []).append({key: client.metrics.get(key) for key in
                ('samples', 'errors', 'pongs', 'lease_cleanup_confirmed')})
            self.result['clients'][-1]['exit_code'] = client.proc.returncode
        self.pair = []

    def verify_aid_state(self, seed, after, index, baseline=None):
        before = seed['after']
        first = {item['uid']: item for item in before['items']}
        final = {item['uid']: item for item in after['items']}
        check(len(first) == len(before['items']) and len(final) == len(after['items'])
              and set(first) == set(final), 'AID_UID_CHANGED')
        for uid, item in first.items():
            expected = dict(item)
            if index == 0 and uid == after['hands_uid']:
                check(item['template'] == 'Bandage', 'AID_HANDS_NOT_BANDAGE')
                expected['slot'] = 'Hands'
            elif index == 0 and uid == before['hands_uid']:
                check(final[uid]['slot'] in ('Storage', 'Weapon'), 'AID_PREVIOUS_HANDS_SLOT')
                expected['slot'] = final[uid]['slot']
            check(final[uid] == expected, 'AID_ITEM_FIELD_CHANGED')
        check(after['hands_uid'] in first and first[after['hands_uid']]['template'] == 'Bandage'
              if index == 0 else after['hands_uid'] == before['hands_uid'], 'AID_HANDS_IDENTITY')
        check(after['public_id'] == before['public_id'] and after['life'] == 'Conscious'
              and after['body_health'] == before['body_health'] and after['bleeding'] == before['bleeding']
              and after['fractures'] == before['fractures']
              and after['stabilized_fractures'] == before['stabilized_fractures']
              and after['diseases'] == before['diseases'] and after['craft'] is None, 'AID_BODY_HEALED_OR_CHANGED')
        check(all(after[key] == before[key] for key in
            ('money', 'ammunition', 'loaded_ammo', 'water_ml', 'weight_grams', 'skills'))
              and count(after, 'Bandage') == 2, 'AID_CONSERVATION')
        check(after['blood_ml'] == before['blood_ml'] if index == 0 else
              0 < after['blood_ml'] < before['blood_ml'], 'AID_BLOOD_DRIFT')
        if baseline:
            check(after['items'] == baseline['items'] and after['hands_uid'] == baseline['hands_uid'],
                  'AID_RECONNECT_INVENTORY')
            check(after['blood_ml'] <= baseline['blood_ml'], 'AID_RECONNECT_BLOOD_REFILL')

    async def aid_restart(self):
        await self.prepare_common()
        seeds = []
        for index, kind, z in ((0, 'fresh', 382), (1, 'aid-patient', 380)):
            seed, path = await self.new_account(index, kind, (0, .09, z))
            seeds.append(seed)
            self.result.setdefault('seed_evidence', []).append(str(path))
        self.args.pair_accounts = [seed['account_id'] for seed in seeds]
        self.pair_owners = [seed['after']['public_id'] for seed in seeds]
        check(len(set(self.args.pair_accounts)) == 2 and len(set(self.pair_owners)) == 2, 'PAIR_IDENTITIES_NOT_DISTINCT')
        self.args.scenario = 'survival-pair'
        self.args.scenario_reconnecting = True
        self.args.headless = not self.args.window
        self.args.scenario_control = str(self.private / 'pair-control.json')
        self.pair_phase('done', bind=False)
        await self.connect_pair()
        self.pair_phase('aid')
        def active():
            row = self.pair[0].latest
            if (row.get('scenario_phase') == 'aid' and row.get('scenario_step') == 1
                    and row.get('bandages') == 2 and row.get('chest_health') == 100
                    and abs(number(row, 'action_duration') - 5) < .05
                    and number(row, 'action_ends') - number(row, 'server_time') > .7):
                return dict(row)
            return False
        original = await self.wait(active, 20, 'aid_active', self.guard_pair)
        sample_at = self.pair[0].sample_time
        original_due = number(original, 'action_ends')
        def active_before_stop():
            check(self.pair[0].proc.returncode is None and self.pair[1].proc.returncode is None
                  and all(client.metrics['errors'] == 0 for client in self.pair), 'PAIR_STOP_NATIVE_GUARD')
            remaining = original_due - number(original, 'server_time') - (time.monotonic() - sample_at)
            check(0 <= time.monotonic() - sample_at <= 2.5 and remaining > .7, 'AID_ORIGINAL_DUE_BEFORE_STOP_REQUEST')
            check(self.pair[1].latest.get('chest_health') == 80 and self.pair[1].latest.get('chest_bleeding') == 1
                  and self.pair[1].latest.get('life') == 0, 'AID_PATIENT_ALREADY_TREATED')
            self.result['verified']['active_at_stop_request'] = {'stage': 'aid', 'duration_seconds': 5,
                'remaining_lower_bound_seconds': round(remaining, 4),
                'sample_age_seconds': round(time.monotonic() - sample_at, 4)}
        await self.phase('world-stop', active_before_stop)
        self.pair_phase('done')
        await self.disconnect_pair()
        baselines = []
        for index in (0, 1):
            self.args.account_id = self.args.pair_accounts[index]
            report, path = await self.fixture('aid-stopped-' + str(index))
            self.verify_aid_state(seeds[index], report['snapshot'], index)
            baselines.append(report['snapshot'])
            self.result.setdefault('durable_evidence', []).append(str(path))
        await self.phase('world-start')
        await self.connect_pair()
        self.pair_phase('done')
        observe_until = time.monotonic() + 7
        await self.wait(lambda: time.monotonic() >= observe_until
            and all(client.sample_time >= observe_until and client.latest.get('action_ends') == 0
                    for client in self.pair), 10, 'aid_no_late_result', self.guard_pair)
        await self.disconnect_pair()
        for index in (0, 1):
            self.args.account_id = self.args.pair_accounts[index]
            report, path = await self.fixture('aid-reconnected-' + str(index))
            self.verify_aid_state(seeds[index], report['snapshot'], index, baselines[index])
            self.result['durable_evidence'].append(str(path))
        self.result['verified']['aid_restart_cancellation'] = {'same_two_accounts': True,
            'actual_two_native_clients_before_and_after_restart': True,
            'patient_chest_health': 80, 'patient_chest_bleeding': 1, 'actor_bandages': 2,
            'exact_original_uids_and_fields_except_declared_hands_slot': True,
            'money_ammo_water_weight_xp_unchanged': True, 'no_late_heal_or_bandage_expense': True,
            'patient_blood_naturally_decreased_without_refill': True}

    async def cleanup(self):
        if self.pair:
            try:
                self.pair_phase('done')
                await self.disconnect_pair()
            except Exception:
                self.result['not_verified'].append('pair_cleanup_unconfirmed')
                for client in self.pair:
                    if client.proc and client.proc.returncode is None:
                        client.proc.terminate()
                        try:
                            await asyncio.wait_for(client.proc.wait(), 3)
                        except TimeoutError:
                            client.proc.kill()
                            try:
                                await asyncio.wait_for(client.proc.wait(), 3)
                            except TimeoutError:
                                self.result['not_verified'].append('own_pair_native_still_running')
        if self.client:
            try:
                await self.disconnect()
            except Exception:
                self.result['not_verified'].append('native_cleanup_unconfirmed')
                # Только собственный native child; после fallback passed невозможен.
                if self.client and self.client.proc and self.client.proc.returncode is None:
                    self.client.proc.terminate()
                    try:
                        await asyncio.wait_for(self.client.proc.wait(), 3)
                    except TimeoutError:
                        self.client.proc.kill()
                        try:
                            await asyncio.wait_for(self.client.proc.wait(), 3)
                        except TimeoutError:
                            self.result['not_verified'].append('own_native_still_running')
        if self.runner and self.runner.returncode is None:
            self.result['not_verified'].append('paused_runner_cleanup_unconfirmed')
            # Выделенная process group содержит только наш runner и его native child.
            check(os.getpgid(self.runner.pid) == self.runner.pid, 'OWN_RUNNER_GROUP_NOT_CONFIRMED')
            os.killpg(self.runner.pid, signal.SIGTERM)
            try:
                await asyncio.wait_for(self.runner.wait(), 8)
            except TimeoutError:
                os.killpg(self.runner.pid, signal.SIGKILL)
                try:
                    await asyncio.wait_for(self.runner.wait(), 3)
                except TimeoutError:
                    self.result['not_verified'].append('own_runner_still_running')
        elif self.runner and not self.result.get('paused_runner', {}).get('lease_cleanup_confirmed'):
            # Parent уже вышел: без подтверждённого child exit/lease PID нельзя считать безопасно убранным.
            self.result['not_verified'].append('paused_native_group_cleanup_unconfirmed')
        if self.runner_reader:
            try:
                await asyncio.wait_for(asyncio.gather(self.runner_reader, return_exceptions=True), 3)
            except TimeoutError:
                self.result['not_verified'].append('runner_reader_cleanup_unconfirmed')

    async def run(self):
        for sig in (signal.SIGINT, signal.SIGTERM):
            asyncio.get_running_loop().add_signal_handler(sig, self.interrupted.set)
        try:
            async with asyncio.timeout(self.args.seconds - 35):
                if self.args.mode == 'freeze':
                    await self.freeze()
                elif self.args.mode == 'aid-restart':
                    await self.aid_restart()
                else:
                    await self.restart()
        except Exception as error:
            code = str(error)
            self.result['failure'] = code if isinstance(error, ValueError) and re.fullmatch(r'[A-Z0-9_]+', code) else type(error).__name__
        finally:
            try:
                await asyncio.wait_for(self.cleanup(), 30)
            except Exception:
                self.result['not_verified'].append('own_child_cleanup_unconfirmed')
        if self.pair:
            fields=('connected','avatar_ready','streaming_ready','scenario_phase','scenario_step','current_position','life','chest_health','chest_bleeding','bleeding_total','bandages','blood','action_ends','action_duration','server_time')
            self.result['pair_final_projection']=[{k:getattr(client,'latest',{}).get(k) for k in fields} for client in self.pair]
        self.result['elapsed_seconds'] = round(time.monotonic() - self.started, 3)
        required = ({'lif_001'} if self.args.mode == 'freeze' else
            {'active_at_stop_request', 'aid_restart_cancellation'} if self.args.mode == 'aid-restart' else
            {'active_at_stop_request', 'inventory', 'native_reconnect', 'restart_cancellation'})
        self.result['passed'] = (required <= self.result['verified'].keys()
            and not (self.result['failure'] or self.result['not_verified'] or self.interrupted.is_set()))
        gameplay.write_json(self.private / 'summary.json', self.result)
        # Публичный результат строится по allowlist: IDs, paths, payload и credentials сюда не попадают.
        public = {key: self.result[key] for key in ('purpose', 'profile', 'mode', 'restart_kind',
            'synthetic_initial_state', 'fixture_gameplay_progress', 'verified', 'failure',
            'not_verified', 'elapsed_seconds', 'passed')}
        public['clients'] = self.result.get('clients', [])
        if 'paused_runner' in self.result:
            public['paused_runner'] = self.result['paused_runner']
        gameplay.write_json(self.private / 'public-summary.json', public)
        print('S2 lifecycle evidence: ' + str(self.private / 'summary.json'))
        print('S2 lifecycle sanitized evidence: ' + str(self.private / 'public-summary.json'))
        return 0 if self.result['passed'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--mode', required=True, choices=('craft-restart', 'water-restart', 'aid-restart', 'freeze'))
    parser.add_argument('--client', required=True)
    parser.add_argument('--fixture-dll', type=Path, default=ROOT / 'tests/s2/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll')
    parser.add_argument('--phases', type=Path, required=True, help='Приватный каталог0700 существующего root controller --phases')
    parser.add_argument('--seconds', type=int, default=300)
    parser.add_argument('--window', action='store_true')
    args = parser.parse_args()
    if args.seconds != 300:
        parser.error('Lifecycle имеет фиксированный bounded budget300с')
    binary = Path(args.client)
    if not binary.is_absolute() or binary.is_symlink() or not binary.is_file() or not os.access(binary, os.X_OK):
        parser.error('Нужен полный путь к готовому native executable')
    if not args.phases.is_absolute():
        parser.error('Нужен полный путь к приватному root phase каталогу')
    return asyncio.run(Run(args).run())


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, RuntimeError, ValueError, KeyError):
        print('S2 lifecycle: ошибка изолированной конфигурации/инструмента', file=sys.stderr)
        raise SystemExit(1)
