#!/usr/bin/env python3
"""Один новый isolated QA account: H0 craft/use через обычный native клиент, до180с."""
import argparse
import asyncio
import base64
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import secrets
import signal
import sys
import time
import urllib.error
import urllib.request

ROOT = Path(__file__).resolve().parents[2]


def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


isolated = module('s2_isolated', ROOT / 'tools/s2/isolated-world.py')
load = module('s2_load', ROOT / 'tools/s2/load-clients.py')


def write_json(path, value, replace=False):
    # Файл phase обновляется атомарно с0600; readers не видят частичный JSON.
    temporary = path.with_name('.' + path.name + '-' + secrets.token_hex(6)) if replace else path
    isolated.private_write(temporary, json.dumps(value, ensure_ascii=False, indent=2) + '\n')
    if replace:
        os.replace(temporary, path)


def owned_common_preflight(values):
    # Невалидный heartbeat проверяет новый random key/serverId ДО любого I/O записи.
    # На чужом common auth даёт401; только наш config возвращает400 invalidcapacity.
    request = urllib.request.Request('http://127.0.0.1:5180/s1/v1/server/heartbeat',
        data=json.dumps({'server_id': values['server'], 'online': 0, 'capacity': 11,
                         'profile_version': 's2.0.2-dev', 'protocol_version': 's1-v1'}).encode(),
        headers={'Content-Type': 'application/json', 'X-Server-Key': values['key']})
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        opener.open(request, timeout=5)
    except urllib.error.HTTPError as response:
        payload = response.read(2048)
        if response.code == 400 and json.loads(payload).get('error') == 'HEARTBEAT_INVALID':
            return
    raise ValueError('QA_COMMON_CONFIG_NOT_CONFIRMED')


def qa_api(base, path, token=None, body=None):
    if base != 'http://127.0.0.1:5180':
        raise ValueError('QA_COMMON_ORIGIN_REJECTED')
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(base + (path if path.startswith('/') else '/s1/v1/' + path),
        data=None if body is None else json.dumps(body).encode(), headers=headers)
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open(request, timeout=8) as response:
        raw = response.read(1024 * 1024 + 1)
        if len(raw) > 1024 * 1024:
            raise ValueError('QA_RESPONSE_TOO_LARGE')
        return json.loads(raw) if raw else None


class ProbeClient(load.Client):
    async def http(self, path, body=None):
        return await asyncio.to_thread(qa_api, self.args.common, path, self.token, body)

    async def start(self):
        record = load.read_credentials(self.private, self.index)
        result = await self.http('login', {'login': record['login'], 'password': record['password']})
        if result['account_id'] != self.args.account_id:
            raise ValueError('ACCOUNT_ID_MISMATCH')
        self.token = result['access_token']
        servers = (await self.http('catalog'))['servers']
        if (len(servers) != 1 or servers[0]['server_id'] != self.args.server_id
                or servers[0]['host'] != '127.0.0.1' or servers[0]['port'] != 7877
                or servers[0]['profile_version'] != 's2.0.2-dev'
                or servers[0]['protocol_version'] != 's1-v1' or servers[0].get('online') != 0
                or servers[0].get('available') is not True):
            raise ValueError('ISOLATED_QA_WORLD_NOT_READY')
        allowed = {'PATH', 'HOME', 'USER', 'LOGNAME', 'SHELL', 'TMPDIR', 'LANG', 'TERM',
                   'XDG_CACHE_HOME', 'XDG_CONFIG_HOME', 'XDG_DATA_HOME', 'DOTNET_ROOT'}
        env = {k: v for k, v in os.environ.items() if k in allowed or k.startswith('LC_')}
        env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S2_QA_PURPOSE=isolated.PURPOSE,
                   DEVGAME_S2_QA_SERVER_ID=self.args.server_id, DEVGAME_COMMON_URL=self.args.common)
        command = [self.args.client, '--s1-client', '--s2-gameplay-probe',
                   '--s2-probe-control', self.args.control, '--s2-probe-scenario', self.args.scenario or 'h0', '-logFile', '-']
        if not self.args.window:
            command += ['-batchmode', '-nographics']
        self.proc = await asyncio.create_subprocess_exec(*command, stdin=asyncio.subprocess.PIPE,
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL, env=env,
            cwd=str(Path(self.args.client).parent), limit=1024 * 1024)
        await self.send(kind='bootstrap', common_url=self.args.common)
        self.reader = asyncio.create_task(self.read())


async def fixture(args, action, account, kind=None, label=None, position=None):
    command = [sys.executable, str(ROOT / 'tools/s2/isolated-world.py'), action,
               '--run', args.run, '--account-id', account, '--fixture-dll', str(args.fixture_dll)]
    if kind:
        command += ['--kind', kind]
    if label:
        command += ['--label', label]
    if position:
        for axis, value in zip(('x', 'y', 'z'), position):
            command += ['--' + axis, str(value)]
    process = await asyncio.create_subprocess_exec(*command, stdout=asyncio.subprocess.DEVNULL,
        stderr=asyncio.subprocess.PIPE, env={k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'PG'))})
    remaining = getattr(args, 'total_deadline', time.monotonic() + 60) - time.monotonic()
    if remaining <= 0:
        process.kill()
        await process.wait()
        raise ValueError('FIXTURE_BUDGET_EXPIRED')
    try:
        _, error = await asyncio.wait_for(process.communicate(), min(60, remaining))
    except TimeoutError:
        # Только собственный typed fixture child; commit мог успеть — reset/retry нет.
        # Store сохраняет атомарность; результат честно остаётся неподтверждённым.
        if process.returncode is None:
            process.kill()
        await process.wait()
        raise ValueError('FIXTURE_DEADLINE')
    if process.returncode:
        # Только фиксированный короткий код; raw stderr не выносится в evidence.
        raise ValueError('FIXTURE_' + action.upper() + '_FAILED')
    path = isolated.run_path(args.run) / 'evidence' / (account + '-' + action + '-' + (kind or label) + '.json')
    return isolated.read_json(path, private=True), path


async def run(args):
    values = isolated.load(args.run)
    args.common = 'http://127.0.0.1:5180'
    args.server_id = values['server']
    args.scenario = None
    args.reuse_private = True
    base = isolated.run_path(args.run)
    private = base / ('native-h0-' + secrets.token_hex(6))
    isolated.private_directory(private, True)
    signals = private / 'signals'
    isolated.private_directory(signals, True)
    print('S2 H0 private control/signals: ' + str(private), flush=True)
    args.control = str(private / 'phase.json')
    started = time.monotonic()
    args.total_deadline = started + args.seconds
    # Последние35с бюджета оставлены на штатный stop/lease cleanup/durable inspect.
    deadline = started + args.seconds - 35
    interrupted = asyncio.Event()
    for sig in (signal.SIGINT, signal.SIGTERM):
        asyncio.get_running_loop().add_signal_handler(sig, interrupted.set)
    result = {'purpose': isolated.PURPOSE, 'profile': 's2.0.2-dev', 'server_id': values['server'],
              'synthetic_initial_state': True, 'fixture_gameplay_progress': False,
              'requested_seconds': args.seconds, 'phases': [], 'observations': [],
              'verified': {}, 'not_verified': [], 'failure': None}
    client = None
    seeded = None
    owner = ''
    sequence = 0
    phase_name = 'hold'
    last_observation = None
    next_ping = 0

    def phase(name):
        nonlocal sequence, phase_name
        sequence += 1
        phase_name = name
        result['phases'].append({'phase': name, 'sequence': sequence, 'elapsed_seconds': round(time.monotonic() - started, 3)})
        refresh()

    def refresh():
        write_json(Path(args.control), {'phase': phase_name, 'sequence': sequence,
            'expected_owner': owner, 'expires_unix_seconds': time.time() + 12}, replace=True)

    def sample():
        return getattr(client, 'latest', {}) if client else {}

    def number(row, key):
        value = row.get(key)
        if type(value) not in (int, float) or not math.isfinite(value):
            raise ValueError('INVALID_SAMPLE')
        return value

    def snapshot():
        row = sample()
        keys = ('phase', 'sequence', 'phase_status', 'phase_step', 'owner_public_id', 'life',
                'hunger', 'thirst', 'health', 'blood', 'bleeding_total', 'money', 'weight_grams',
                'water_ml', 'food', 'cloth', 'bandages', 'action_ends', 'action_duration',
                'server_time', 'current_position', 'arrival_selection_allowed')
        return {key: row.get(key) for key in keys}

    async def wait(predicate, seconds, label):
        nonlocal next_ping, last_observation
        until = min(deadline, time.monotonic() + seconds)
        while time.monotonic() < until and not interrupted.is_set():
            now = time.monotonic()
            if client.proc.returncode is not None:
                raise ValueError('NATIVE_EXITED')
            if now >= next_ping:
                if now - client.last_pong > 15:
                    raise ValueError('NATIVE_HEARTBEAT_TIMEOUT')
                await client.send(kind='ping')
                refresh()
                next_ping = now + 1
            row = sample()
            if row:
                if row.get('probe_kind') != 'isolated-hunger-craft-use':
                    raise ValueError('WRONG_PROBE')
                if str(row.get('phase_status', '')).endswith('_abort'):
                    raise ValueError('PROBE_' + row['phase_status'].upper())
                if row.get('owner_public_id') and row['owner_public_id'] != owner:
                    raise ValueError('OWNER_CHANGED')
                if row.get('projection_ready') is True and (row.get('life') != 0 or row.get('bleeding_total') != 0):
                    raise ValueError('LIFE_OR_BLEEDING_CHANGED')
                observed = snapshot()
                if observed != last_observation:
                    result['observations'].append(observed)
                    del result['observations'][:-256]
                    last_observation = observed
                if now - getattr(client, 'sample_time', 0) < 2 and predicate(row):
                    return snapshot()
            await asyncio.sleep(.1)
        raise ValueError('UNOBSERVED_' + label.upper())

    def active(row, duration):
        return (row.get('sequence') == sequence and row.get('phase_step') == 1
            and abs(number(row, 'action_duration') - duration) < .05
            and number(row, 'action_ends') - number(row, 'server_time') > duration - 1.5)

    def signal_active(name, row):
        write_json(signals / (name + '-active.json'), {'stage': name, 'server_id': values['server'],
            'account_id': args.account_id, 'snapshot': row, 'sample_monotonic': client.sample_time,
            'observed_monotonic': time.monotonic(), 'elapsed_seconds': round(time.monotonic() - started, 3)})

    async def pause_if_requested(name):
        if args.pause_at != name + '-start':
            return False
        phase('restart')
        result['not_verified'].append('restart_requested_root_controls_dedicated_and_reconnect')
        result['paused_stage'] = name
        original = isolated.read_json(signals / (name + '-active.json'), private=True)['snapshot']
        await wait(lambda row: row.get('phase_status') == 'restart_stage_ready', 3, 'restart_stage')
        ready = dict(sample())
        write_json(signals / 'restart-ready.json', {'stage': name, 'server_id': values['server'],
            'account_id': args.account_id, 'control': args.control, 'original_action': original,
            'ready_snapshot': ready, 'sample_monotonic': client.sample_time,
            'observed_monotonic': time.monotonic(),
            'deadline_unix_seconds': time.time() + min(20, max(0, deadline - time.monotonic()))})
        # Marker появляется только после actual native stage_ready; lifecycle сам сверяет исходный due.
        until = min(deadline, time.monotonic() + 20)
        while time.monotonic() < until and not interrupted.is_set():
            refresh()
            if client.proc.returncode is not None:
                break
            await client.send(kind='ping')
            await asyncio.sleep(.5)
        return True

    try:
        await asyncio.to_thread(owned_common_preflight, values)
        result['common_config_auth_preflight'] = True
        descriptor = await asyncio.to_thread(qa_api, args.common, 'releases/current')
        if descriptor.get('compatibility', {}).get('profile_id') != 's2' or descriptor['compatibility'].get('profile_revision') != 's2.0.2-dev':
            raise ValueError('PROFILE_INCOMPATIBLE')
        envelope = await asyncio.to_thread(qa_api, args.common, '/releases/' + descriptor['release_id'] + '/manifest.json')
        encoded = envelope['payload']
        payload = base64.urlsafe_b64decode(encoded + '=' * ((4 - len(encoded) % 4) % 4))
        if hashlib.sha256(payload).hexdigest() != descriptor['payload_sha256'] or json.loads(payload).get('channel') != 'TEST_ONLY':
            raise ValueError('TEST_CHANNEL_REQUIRED')
        record = {'login': 's2_' + secrets.token_hex(10), 'password': secrets.token_urlsafe(32)}
        record['email'] = record['login'] + '@invalid'
        write_json(private / 'client-00.json', record)
        args.account_id = (await asyncio.to_thread(qa_api, args.common, 'accounts', None, record))['account_id']
        seeded, seeded_path = await fixture(args, 'seed', args.account_id, kind='hunger-thirst-zero-craft')
        owner = seeded['after']['public_id']
        result.update(account_id=args.account_id, release_id=descriptor['release_id'],
                      fixture_evidence=str(seeded_path), base_state_sha256=seeded['base_state_sha256'],
                      seeded_state_sha256=seeded['seeded_state_sha256'])
        phase('hold')
        client = ProbeClient(args, 0, private)
        await client.start()
        before = await wait(lambda row: row.get('projection_ready') is True and row.get('avatar_ready')
            and row.get('streaming_ready') and not row.get('arrival_selection_allowed')
            and row.get('hunger') == 0 and row.get('thirst') == 0 and row.get('cloth') == 4,
            40, 'h0_arrival')
        result['verified']['initial_native'] = before

        # Реальное движение должно отменить craft без расхода; затем обычный retry.
        phase('craft')
        first = await wait(lambda row: active(row, 15), 8, 'first_craft_start')
        signal_active('craft', first)
        if await pause_if_requested('craft'):
            return 1
        phase('move')
        await wait(lambda row: row.get('sequence') == sequence and row.get('action_ends') == 0
            and row.get('cloth') == 4 and row.get('bandages') == before['bandages'], 5, 'craft_movement_interrupt')
        phase('hold')
        stopped = await wait(lambda row: row.get('sequence') == sequence and row.get('phase_status') == 'hold', 3, 'move_stop')
        position=stopped['current_position']
        if math.sqrt((number(position,'x')+4)**2+(number(position,'y')-.03)**2+(number(position,'z')-8)**2)>2.45:
            raise ValueError('LEFT_WORKBENCH_RANGE')
        result['verified']['craft_movement_interrupt'] = {'before': first, 'after': stopped, 'consumed_cloth': 0}
        phase('craft')
        craft_started = await wait(lambda row: active(row, 15), 8, 'craft_retry_start')
        crafted = await wait(lambda row: row.get('sequence') == sequence and row.get('action_ends') == 0
            and row.get('cloth') == 2 and row.get('bandages') == before['bandages'] + 1, 20, 'craft_complete')
        if crafted['health'] >= craft_started['health'] or crafted['money'] != before['money']:
            raise ValueError('CRAFT_HP_DRIFT_OR_CONSERVATION')
        result['verified']['craft_15s_during_h0_hp_drift'] = {'started': craft_started, 'completed': crafted,
            'consumed_cloth': 2, 'created_bandages': 1}

        phase('water')
        water_start = await wait(lambda row: active(row, 5), 8, 'water_start')
        signal_active('water', water_start)
        if await pause_if_requested('water'):
            return 1
        watered = await wait(lambda row: row.get('sequence') == sequence and row.get('action_ends') == 0
            and row.get('water_ml') == water_start['water_ml'] - 250 and row.get('thirst', 0) > 24, 9, 'water_complete')
        if watered['weight_grams'] != water_start['weight_grams'] - 250 or watered['health'] >= water_start['health']:
            raise ValueError('WATER_HP_DRIFT_OR_CONSERVATION')
        result['verified']['water_5s_during_h0_hp_drift'] = {'started': water_start, 'completed': watered, 'consumed_ml': 250}

        phase('food')
        food_start = await wait(lambda row: active(row, 5), 8, 'food_start')
        fed = await wait(lambda row: row.get('sequence') == sequence and row.get('action_ends') == 0
            and row.get('food') == food_start['food'] - 1 and row.get('hunger', 0) > 29, 9, 'food_complete')
        if fed['weight_grams'] != food_start['weight_grams'] - 400 or fed['money'] != before['money']:
            raise ValueError('FOOD_CONSERVATION')
        result['verified']['food_5s'] = {'started': food_start, 'completed': fed, 'consumed_food': 1}
        phase('done')
    except Exception as error:
        result['failure'] = str(error) if isinstance(error, ValueError) and str(error).replace('_', '').isalnum() else type(error).__name__
    finally:
        if client:
            try:
                phase('hold')
                await asyncio.wait_for(client.stop(), 30)
            except Exception:
                result['not_verified'].append('lease_cleanup_unconfirmed')
                if client.proc and client.proc.returncode is None:
                    client.proc.terminate()
                    try:
                        await asyncio.wait_for(client.proc.wait(), 3)
                    except TimeoutError:
                        result['not_verified'].append('own_client_still_running')
            result['client'] = dict(client.metrics, exit_code=client.proc.returncode if client.proc else None)
        if getattr(args, 'account_id', None):
            try:
                after, path = await fixture(args, 'inspect', args.account_id, label='after-' + private.name)
                result.update(durable_after_evidence=str(path), durable_after=after['snapshot'], durable_after_sha256=after['state_sha256'])
                if seeded and len(result['verified']) == 5 and not args.pause_at:
                    before = seeded['after']
                    final = after['snapshot']
                    def count(state, template):
                        return sum(item['quantity'] for item in state['items'] if item['template'] == template)
                    before_uids = {item['uid'] for item in before['items']}
                    after_uids = {item['uid'] for item in final['items']}
                    removed = before_uids - after_uids
                    added = after_uids - before_uids
                    expected_removed = {item['uid'] for item in before['items'] if item['template'] == 'Food'}
                    new_bandage_only = len(added) == 1 and all(item['template'] == 'Bandage' and item['quantity'] == 1 for item in final['items'] if item['uid'] in added)
                    deltas = {key: final[key] - before[key] for key in ('money', 'ammunition', 'loaded_ammo', 'water_ml', 'weight_grams')}
                    deltas.update(food=count(final, 'Food') - count(before, 'Food'),
                                  cloth=count(final, 'Cloth') - count(before, 'Cloth'),
                                  bandages=count(final, 'Bandage') - count(before, 'Bandage'))
                    expected = {'money': 0, 'ammunition': 0, 'loaded_ammo': 0, 'water_ml': -250,
                                'weight_grams': -800, 'food': -1, 'cloth': -2, 'bandages': 1}
                    skill_delta = {key: final['skills'][key] - before['skills'][key] for key in before['skills']}
                    passed = (deltas == expected and removed == expected_removed and new_bandage_only
                              and skill_delta == {'general': 5, 'medicine': 0, 'crafting': 5, 'repair': 0}
                              and final['life'] == 'Conscious' and sum(final['bleeding']) == 0)
                    result['durable_conservation'] = {'passed': passed, 'before_state_sha256': seeded['seeded_state_sha256'],
                        'after_state_sha256': after['state_sha256'], 'deltas': deltas,
                        'expected_deltas': expected, 'skill_delta': skill_delta,
                        'removed_uids': sorted(removed), 'added_uids': sorted(added),
                        'only_consumed_food_uid_removed': removed == expected_removed,
                        'only_new_crafted_bandage_uid_added': new_bandage_only}
                    if not passed:
                        result['failure'] = 'DURABLE_CONSERVATION_FAILED'
            except Exception:
                result['not_verified'].append('durable_after_unconfirmed')
        result['elapsed_seconds'] = round(time.monotonic() - started, 3)
        result['interrupted'] = interrupted.is_set()
        write_json(private / 'summary.json', result)
        print('S2 H0 native evidence: ' + str(private / 'summary.json'))
    return 1 if (result['failure'] or result['not_verified'] or interrupted.is_set()
        or len(result['verified']) != 5 or not client or client.metrics['errors']
        or client.metrics.get('lease_cleanup_confirmed') is not True) else 0


async def run_extended(args):
    values = isolated.load(args.run)
    args.common = 'http://127.0.0.1:5180'
    args.server_id = values['server']
    args.reuse_private = True
    private = isolated.run_path(args.run) / ('native-' + args.scenario + '-' + secrets.token_hex(6))
    isolated.private_directory(private, True)
    print('S2 private control/evidence: ' + str(private), flush=True)
    started = time.monotonic()
    args.total_deadline = started + args.seconds
    deadline = started + args.seconds - 35
    interrupted = asyncio.Event()
    for sig in (signal.SIGINT, signal.SIGTERM):
        asyncio.get_running_loop().add_signal_handler(sig, interrupted.set)
    result = {'purpose': isolated.PURPOSE, 'scenario': args.scenario, 'profile': 's2.0.2-dev',
              'server_id': values['server'], 'synthetic_initial_state': True,
              'fixture_gameplay_progress': False, 'requested_seconds': args.seconds,
              'phases': [], 'observations': [], 'verified': {}, 'not_verified': [], 'clients': [], 'failure': None}
    client = None
    active_setup = None
    owner = ''
    phase_name = 'hold'
    phase_fields = {}
    sequence = 0
    next_ping = 0
    allow_drowning = False
    health_baseline = None

    def refresh():
        if client or getattr(args, 'control', None):
            write_json(Path(args.control), dict(phase=phase_name, sequence=sequence,
                expected_owner=owner, expires_unix_seconds=time.time() + 12, **phase_fields), replace=True)

    def phase(name, **fields):
        nonlocal sequence, phase_name, phase_fields
        sequence += 1
        phase_name, phase_fields = name, fields
        result['phases'].append({'phase': name, 'sequence': sequence,
                                'elapsed_seconds': round(time.monotonic() - started, 3), **fields})
        refresh()

    def sample():
        return getattr(client, 'latest', {}) if client else {}

    def snap(row=None):
        row = sample() if row is None else row
        keys = ('phase', 'sequence', 'phase_step', 'phase_status', 'server_time', 'action_ends', 'action_duration',
                'current_position', 'body_health', 'life', 'health', 'blood', 'bleeding_total', 'hunger', 'thirst',
                'oxygen', 'stamina', 'phase_min_stamina', 'wetness', 'stance', 'lean', 'money', 'weight_grams', 'water_ml',
                'food', 'cloth', 'metal', 'bandages', 'repair_kits', 'medkits', 'rifle_h', 'rifle_m',
                'armor_h', 'armor_m', 'repair_skill', 'crafting_skill', 'denial_code', 'pulse_to_close_ms',
                'close_ack_ms', 'capture_requested', 'capture_path', 'owner_public_id')
        return {key: row.get(key) for key in keys}

    def num(row, key):
        value = row.get(key)
        if type(value) not in (int, float) or not math.isfinite(value):
            raise ValueError('INVALID_SAMPLE_' + key.upper())
        return value

    def close(value, expected, tolerance=.08):
        return type(value) in (int, float) and abs(value - expected) <= tolerance

    async def wait(predicate, seconds, label):
        nonlocal next_ping
        until = min(deadline, time.monotonic() + seconds)
        while time.monotonic() < until and not interrupted.is_set():
            if client.proc.returncode is not None:
                raise ValueError('NATIVE_EXITED_' + label.upper())
            now = time.monotonic()
            if now >= next_ping:
                if now - client.last_pong > 15:
                    raise ValueError('NATIVE_HEARTBEAT_TIMEOUT')
                refresh()
                await client.send(kind='ping')
                next_ping = now + .5
            row = sample()
            if row and now - getattr(client, 'sample_time', 0) < 2:
                if row.get('probe_kind') != 'isolated-hunger-craft-use':
                    raise ValueError('WRONG_PROBE')
                if str(row.get('phase_status', '')).endswith('_abort'):
                    raise ValueError('PROBE_' + row['phase_status'].upper())
                if row.get('owner_public_id') and row['owner_public_id'] != owner:
                    raise ValueError('OWNER_CHANGED')
                if row.get('projection_ready') is True and (row.get('life') != 0 or row.get('bleeding_total') != 0 or row.get('blood', 5000) < 4999):
                    raise ValueError('UNEXPECTED_INJURY_OR_LIFE_CHANGE')
                parts = row.get('body_health', [])
                if health_baseline and len(parts) == 7:
                    if any(parts[i] < health_baseline[i] - .02 for i in range(7) if not (allow_drowning and i == 1)):
                        raise ValueError('UNEXPECTED_BODY_INJURY')
                observed = snap(row)
                if not result['observations'] or observed != result['observations'][-1]:
                    result['observations'].append(observed)
                    del result['observations'][:-2048]
                if predicate(row):
                    return observed
            await asyncio.sleep(.025)
        raise ValueError('UNOBSERVED_' + label.upper())

    async def stop_client(label):
        nonlocal client
        if client is None:
            return
        stopped = client
        try:
            phase('hold')
            await asyncio.wait_for(stopped.stop(), 30)
        except Exception:
            result['not_verified'].append(label + '_lease_cleanup_unconfirmed')
            if stopped.proc and stopped.proc.returncode is None:
                stopped.proc.terminate()
                try:
                    await asyncio.wait_for(stopped.proc.wait(), 3)
                except TimeoutError:
                    result['not_verified'].append(label + '_own_client_still_running')
        result['clients'].append(dict(stopped.metrics, stage=label,
            exit_code=stopped.proc.returncode if stopped.proc else None))
        client = None

    async def prepare(kind, name, position=None):
        nonlocal client, owner, sequence, phase_name, phase_fields, next_ping, active_setup, health_baseline
        directory = private / name
        isolated.private_directory(directory, True)
        record = {'login': 's2_' + secrets.token_hex(10), 'password': secrets.token_urlsafe(32)}
        record['email'] = record['login'] + '@invalid'
        write_json(directory / 'client-00.json', record)
        args.account_id = (await asyncio.to_thread(qa_api, args.common, 'accounts', None, record))['account_id']
        seeded, path = await fixture(args, 'seed', args.account_id, kind=kind, position=position)
        active_setup = {'account_id': args.account_id, 'seed': seeded, 'seed_path': str(path)}
        result.setdefault('fixtures', []).append({'account_id': args.account_id, 'kind': kind,
            'evidence': str(path), 'base_state_sha256': seeded['base_state_sha256'], 'seeded_state_sha256': seeded['seeded_state_sha256']})
        owner = seeded['after']['public_id']
        health_baseline = seeded['after']['body_health']
        args.control = str(directory / 'phase.json')
        sequence, phase_name, phase_fields, next_ping = 0, 'hold', {}, 0
        refresh()
        client = ProbeClient(args, 0, directory)
        await client.start()
        arrived = await wait(lambda row: row.get('projection_ready') is True and row.get('avatar_ready')
            and row.get('streaming_ready') and not row.get('arrival_selection_allowed'), 40, name + '_arrival')
        active_setup['native_before'] = arrived
        return active_setup

    def active(row, duration):
        return (row.get('sequence') == sequence and row.get('phase_step') == 1
                and close(row.get('action_duration'), duration, .15)
                and num(row, 'action_ends') - num(row, 'server_time') > duration - 2)

    async def inspect(setup, label):
        report, path = await fixture(args, 'inspect', setup['account_id'], label=label + '-' + private.name)
        result.setdefault('durable', []).append({'stage': label, 'evidence': str(path),
            'state_sha256': report['state_sha256'], 'snapshot': report['snapshot']})
        return report

    def inventory_same(a, b, allow_hands=False):
        def items(state):
            return [{k: v for k, v in item.items() if not (allow_hands and k == 'slot')} for item in state['items']]
        return (a['money'] == b['money'] and a['ammunition'] == b['ammunition']
                and a['skills'] == b['skills'] and items(a) == items(b))

    async def navigate(x, z, seconds=15, tolerance=.3):
        phase('navigate', destination_x=x, destination_z=z, tolerance=tolerance)
        return await wait(lambda row: row.get('sequence') == sequence and row.get('phase_status') == 'navigation_arrived', seconds, 'navigate')

    async def locomotion(seconds, **fields):
        phase('locomotion', **fields)
        acknowledged = await wait(lambda row: row.get('sequence') == sequence and row.get('phase_status') == 'ordinary_locomotion_input', 3, 'locomotion_start')
        # BAL-025 acceleration/braking are real gameplay: measure steady speed after a separate settling interval.
        initial = await wait(lambda row: row.get('sequence') == sequence and num(row,'server_time') >= acknowledged['server_time'] + 1.2, 3, 'locomotion_settled')
        return initial, await wait(lambda row: row.get('sequence') == sequence and num(row, 'server_time') >= initial['server_time'] + seconds, seconds + 3, 'locomotion_interval')

    try:
        await asyncio.to_thread(owned_common_preflight, values)
        descriptor = await asyncio.to_thread(qa_api, args.common, 'releases/current')
        if descriptor.get('compatibility', {}).get('profile_id') != 's2' or descriptor['compatibility'].get('profile_revision') != 's2.0.2-dev':
            raise ValueError('PROFILE_INCOMPATIBLE')
        envelope = await asyncio.to_thread(qa_api, args.common, '/releases/' + descriptor['release_id'] + '/manifest.json')
        encoded = envelope['payload']
        payload = base64.urlsafe_b64decode(encoded + '=' * ((4 - len(encoded) % 4) % 4))
        if hashlib.sha256(payload).hexdigest() != descriptor['payload_sha256'] or json.loads(payload).get('channel') != 'TEST_ONLY':
            raise ValueError('TEST_CHANNEL_REQUIRED')
        result['release_id'] = descriptor['release_id']
        if args.scenario == 'skill-denial':
            fresh = await prepare('workshop-unskilled', 'skill-denial')
            for action, denial in (('repair-rifle', 'repair_skill_denied'), ('medkit', 'crafting_skill_denied')):
                phase(action)
                denied = await wait(lambda row: row.get('sequence') == sequence and row.get('phase_step') == 1
                    and row.get('denial_code') == denial and row.get('action_ends') == 0, 8, denial)
                result['verified'][denial] = denied
        elif args.scenario == 'workshop':
            skilled = await prepare('workshop-skilled', 'workshop')
            start = skilled['native_before']
            if not (start['repair_skill'] == 40 and start['crafting_skill'] == 40 and start['cloth'] == 6
                    and start['metal'] == 6 and start['repair_kits'] == 2 and start['rifle_h'] == 0
                    and start['armor_h'] == 10 and start['money'] == 500):
                raise ValueError('WORKSHOP_DECLARED_BASELINE_MISMATCH')
            phase('repair-rifle')
            cancelled_start = await wait(lambda row: active(row, 52.8), 8, 'cancel_repair_start')
            original_due = cancelled_start['action_ends']
            phase('close-pulse')
            cancelled = await wait(lambda row: row.get('sequence') == sequence and row.get('phase_step') == 2
                and row.get('action_ends') == 0 and 0 < num(row, 'pulse_to_close_ms') < 120
                and num(row, 'close_ack_ms') >= 0, 3, 'window_close_under_throttle')
            if cancelled['rifle_h'] != 0 or cancelled['money'] != 500 or cancelled['cloth'] != 6 or cancelled['metal'] != 6 or cancelled['repair_kits'] != 2:
                raise ValueError('CANCEL_CLOSE_CONSUMED_STATE')
            result['verified']['close_pulse_under120ms'] = {'started': cancelled_start, 'cancelled': cancelled}
            if cancelled['close_ack_ms'] >= 120:
                result['not_verified'].append('replicated_cancel_ack_under120ms')
            phase('repair-armor')
            armor_start = await wait(lambda row: active(row, 52.8), 8, 'armor_repair_start')
            late = await wait(lambda row: num(row, 'server_time') > original_due + .25, 56, 'cancel_original_due_elapsed')
            if late['rifle_h'] != 0 or late['rifle_m'] != 100 or late['money'] not in (500, 485):
                raise ValueError('CANCELLED_REPAIR_LATE_EFFECT')
            result['verified']['no_cancelled_effect_after_original_due'] = late
            armor = await wait(lambda row: row.get('action_ends') == 0 and close(row.get('armor_h'), 82)
                and close(row.get('armor_m'), 94.24) and row.get('money') == 485
                and row.get('cloth') == 4 and row.get('metal') == 5 and row.get('repair_kits') == 1, 8, 'armor_repair_complete')
            result['verified']['armor_repair52_8s'] = {'started': armor_start, 'completed': armor}
            phase('repair-rifle')
            rifle_start = await wait(lambda row: active(row, 52.8), 8, 'rifle_repair_start')
            rifle = await wait(lambda row: row.get('action_ends') == 0 and close(row.get('rifle_h'), 82)
                and close(row.get('rifle_m'), 93.44) and row.get('money') == 465
                and row.get('cloth') == 3 and row.get('metal') == 3 and row.get('repair_kits') == 0, 57, 'rifle_repair_complete')
            result['verified']['rifle_repair52_8s'] = {'started': rifle_start, 'completed': rifle}
            phase('medkit')
            medkit_start = await wait(lambda row: active(row, 52.8), 8, 'medkit_start')
            medkit = await wait(lambda row: row.get('action_ends') == 0 and row.get('medkits') == start['medkits'] + 1
                and row.get('cloth') == 1 and row.get('metal') == 2 and row.get('money') == 465, 57, 'medkit_complete')
            result['verified']['medkit52_8s'] = {'started': medkit_start, 'completed': medkit}
        elif args.scenario == 'movement-edges':
            await prepare('fresh', 'movement-edges', position=(-4, .03, 6.1))
            await navigate(-4, 4, 6)
            await navigate(-10.5, 15, 10)
            await navigate(-6, 15, 7)
            await navigate(8, 12, 12)
            await navigate(8, 26, 10)
            await navigate(-5, 26.1, 9, tolerance=.15)
            await locomotion(.2, yaw=0)
            vault_before=snap()
            phase('locomotion', yaw=0, vault=True)
            vault=await wait(lambda row: row.get('sequence')==sequence
                and num(row,'phase_min_stamina')<=vault_before['stamina']-19
                and num(row['current_position'],'y')>vault_before['current_position']['y']+.3,
                5,'vault20_stamina_and_rise')
            result['verified']['server_vault20_stamina']={'before':vault_before,'during':vault}
            await navigate(-1, 26, 6)
            await navigate(-1, 12, 10)
            await navigate(8, 12, 8)
            base=await navigate(12, 12.9, 7,tolerance=.15)
            phase('locomotion', vertical=1, vault=True)
            mid=await wait(lambda row: row.get('sequence')==sequence
                and num(row['current_position'],'y')>base['current_position']['y']+1,
                6,'ladder_midheight')
            phase('locomotion', vault=True)
            falling=await wait(lambda row: row.get('sequence')==sequence
                and num(row['current_position'],'y')<mid['current_position']['y']-.25,
                3,'ladder_zero_axis_explicit_detach_fall')
            phase('locomotion', move_forward=1, yaw=270)
            detached=await wait(lambda row: row.get('sequence')==sequence
                and num(row['current_position'],'x')<mid['current_position']['x']-1
                and num(row['current_position'],'y')<base['current_position']['y']+.15,
                4,'ladder_detached_sideways_and_ground')
            result['verified']['ladder_explicit_detachment']={'base':base,'attached_midheight':mid,'falling_with_zero_axis':falling,'detached':detached}
        else:
            setup = await prepare('fresh', 'movement', position=(-4, .03, 6.1))
            await navigate(-4, 4, 6)
            await navigate(-8, 4, 6)
            speeds = {}
            for name, stance, walking, sprinting, expected in (('run', 0, False, False, (2.4, 3.6)),
                    ('sprint', 0, False, True, (4.5, 6)), ('walk', 0, True, False, (1.1, 1.7)),
                    ('crouch', 1, False, False, (.85, 1.4)), ('prone', 2, False, False, (.3, .65))):
                heading=90 if name in ('sprint','crouch') else 270
                first, last = await locomotion(1.5, stance=stance, walk=walking, sprint=sprinting, move_forward=1, yaw=heading)
                a, b = first['current_position'], last['current_position']
                speed = math.hypot(b['x'] - a['x'], b['z'] - a['z']) / (last['server_time'] - first['server_time'])
                if not expected[0] <= speed <= expected[1] or last['stance'] != stance:
                    raise ValueError('MOVEMENT_SPEED_' + name.upper())
                speeds[name] = {'metres_per_second': speed, 'before': first, 'after': last}
            result['verified']['replicated_stance_speeds'] = speeds
            for direction in (1, -1):
                _, leaned = await locomotion(1, stance=0, lean=direction)
                if leaned['lean'] * direction < .15:
                    raise ValueError('LEAN_UNOBSERVED')
            result['verified']['replicated_lean_both_sides'] = True
            jump_base = snap()
            phase('locomotion', jump=True)
            jump_before = await wait(lambda row: row.get('sequence') == sequence, 3, 'jump_start')
            jump = await wait(lambda row: num(row['current_position'], 'y') > jump_base['current_position']['y'] + .55
                and num(row, 'phase_min_stamina') <= jump_base['stamina'] - 9.5, 3, 'server_jump_height_stamina')
            result['verified']['jump'] = {'before': jump_before, 'apex_observed': jump}
            phase('hold')
            await wait(lambda row: num(row['current_position'], 'y') <= jump_base['current_position']['y'] + .15, 4, 'jump_landing')
            await navigate(-10.5, 15, 10)
            phase('locomotion', move_forward=1, yaw=90, vault=True)
            vault = await wait(lambda row: row.get('sequence') == sequence and num(row['current_position'], 'y') > .7
                and num(row['current_position'], 'x') > -9.8, 4, 'server_vault_height')
            result['verified']['vault_barrier'] = vault
            await navigate(-6, 15, 7)
            await navigate(8, 12, 12)
            ladder_base = await navigate(12, 12.9, 7)
            ladder_ground_y = ladder_base['current_position']['y']
            phase('locomotion', vertical=1, vault=True)
            ladder_up = await wait(lambda row: row.get('sequence') == sequence and num(row['current_position'], 'y') > ladder_ground_y + 2, 8, 'ladder_up')
            phase('locomotion', vertical=-1)
            ladder_down = await wait(lambda row: row.get('sequence') == sequence and num(row['current_position'], 'y') < ladder_ground_y + .15, 8, 'ladder_down')
            phase('locomotion', vault=True)
            await wait(lambda row: row.get('sequence') == sequence and num(row['current_position'], 'y') < ladder_ground_y + .15, 4, 'ladder_detach')
            result['verified']['ladder_up_down_detach'] = {'up': ladder_up, 'down': ladder_down}
            await navigate(8, 12, 6)
            await navigate(8, 26, 10)
            await navigate(-1, 28, 12)
            await navigate(-1, 31, 8)
            await navigate(-5, 34, 10)
            afloat = await wait(lambda row: num(row, 'wetness') > 3 and num(row, 'oxygen') >= 29, 6, 'swim_surface')
            phase('locomotion', vertical=-1)
            submerged = await wait(lambda row: num(row, 'oxygen') < 28, 7, 'submerged_oxygen_depletion')
            # Только естественное утопление: кровь/bleeding и остальные6 частей неизменны.
            allow_drowning = True
            oxygen_zero = await wait(lambda row: num(row, 'oxygen') == 0, 33, 'oxygen_zero')
            damaged = await wait(lambda row: len(row.get('body_health', [])) == 7 and row['body_health'][1] < 95, 3, 'drowning_chest_damage')
            phase('locomotion', vertical=1)
            surfaced = await wait(lambda row: num(row, 'oxygen') >= 29 and row['body_health'][1] > 35, 8, 'surface_oxygen_recovery')
            health_baseline = list(surfaced['body_health'])
            allow_drowning = False
            result['verified']['water_oxygen_damage_recovery'] = {'afloat': afloat, 'submerged': submerged,
                'oxygen_zero': oxygen_zero, 'drowning': damaged, 'surfaced': surfaced}
            await navigate(-1, 31, 10)
            await navigate(-1, 28, 8)
        if args.window:
            phase('capture')
            captured = await wait(lambda row: row.get('phase_status') == 'capture_written' and bool(row.get('capture_path')), 5, 'native_ui_capture')
            result['verified']['native_ui_capture'] = captured['capture_path']
        phase('done')
    except Exception as error:
        result['failure'] = str(error) if isinstance(error, ValueError) and str(error).replace('_', '').isalnum() else type(error).__name__
    finally:
        await stop_client(args.scenario)
        if active_setup:
            try:
                after = await inspect(active_setup, 'after')
                before, final = active_setup['seed']['after'], after['snapshot']
                if args.scenario in ('movement','movement-edges'):
                    conserved = inventory_same(before, final)
                    result['durable_conservation'] = {'passed': conserved, 'before_state_sha256': active_setup['seed']['seeded_state_sha256'], 'after_state_sha256': after['state_sha256']}
                elif args.scenario == 'skill-denial':
                    conserved = inventory_same(before, final, allow_hands=True)
                    result['durable_conservation'] = {'passed': conserved, 'before_state_sha256': active_setup['seed']['seeded_state_sha256'], 'after_state_sha256': after['state_sha256']}
                    if conserved:
                        result['verified']['skill_denial_durable_conservation'] = True
                elif active_setup['seed']['kind'] == 'workshop-skilled':
                    original = {i['uid']: i for i in before['items']}
                    final_items = {i['uid']: i for i in final['items']}
                    removed = set(original) - set(final_items)
                    added = set(final_items) - set(original)
                    expected_removed = {uid for uid, item in original.items() if item['template'] == 'RepairKit'}
                    rifle = next(i for i in final['items'] if i['template'] == 'Rifle')
                    armor = next(i for i in final['items'] if i['template'] == 'ArmorVest')
                    count = lambda template: sum(i['quantity'] for i in final['items'] if i['template'] == template)
                    exact_items = True
                    for uid, item in original.items():
                        if item['template'] == 'RepairKit':
                            exact_items = exact_items and uid not in final_items
                            continue
                        expected_item = dict(item)
                        if item['template'] == 'Cloth':
                            expected_item['quantity'] = 1
                        elif item['template'] == 'Metal':
                            expected_item['quantity'] = 2
                        elif item['template'] == 'Rifle':
                            expected_item.update(h=82, m=93.44, slot='Weapon')
                        elif item['template'] == 'ArmorVest':
                            expected_item.update(h=82, m=94.24)
                        actual = final_items.get(uid, {})
                        exact_items = exact_items and all(close(actual.get(key), value) if key in ('h', 'm') else actual.get(key) == value for key, value in expected_item.items())
                    conserved = (final['money'] == 465 and final['ammunition'] == before['ammunition']
                        and final['loaded_ammo'] == before['loaded_ammo'] and final['water_ml'] == before['water_ml']
                        and final['weight_grams'] == before['weight_grams'] - 2000 and count('Cloth') == 1 and count('Metal') == 2
                        and count('RepairKit') == 0 and count('Medkit') == 2 and removed == expected_removed and len(added) == 1
                        and all(final_items[uid]['template'] == 'Medkit' and final_items[uid]['quantity'] == 1 for uid in added) and exact_items
                        and close(rifle['h'], 82) and close(rifle['m'], 93.44) and close(armor['h'], 82) and close(armor['m'], 94.24)
                        and final['skills'] == {'general': 15, 'medicine': 0, 'crafting': 80005, 'repair': 80010})
                    result['durable_conservation'] = {'passed': conserved, 'before_state_sha256': active_setup['seed']['seeded_state_sha256'],
                        'after_state_sha256': after['state_sha256'], 'removed_uids': sorted(removed), 'added_uids': sorted(added),
                        'money_delta': final['money'] - before['money'], 'weight_grams_delta': final['weight_grams'] - before['weight_grams'],
                        'exact_original_item_fields_conserved': exact_items, 'rifle': rifle, 'armor': armor, 'skills': final['skills']}
                if result.get('durable_conservation', {}).get('passed') is not True:
                    result['not_verified'].append('durable_conservation')
            except Exception:
                result['not_verified'].append('durable_after_unconfirmed')
        result['elapsed_seconds'] = round(time.monotonic() - started, 3)
        result['interrupted'] = interrupted.is_set()
        write_json(private / 'summary.json', result)
        print('S2 ' + args.scenario + ' native evidence: ' + str(private / 'summary.json'))
    required = 5 if args.scenario == 'workshop' else 3 if args.scenario == 'skill-denial' else 2 if args.scenario=='movement-edges' else 6
    return 1 if (result['failure'] or result['not_verified'] or interrupted.is_set()
        or len(result['verified']) < required or not result['clients']
        or any(c['errors'] or c.get('lease_cleanup_confirmed') is not True for c in result['clients'])) else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--client', required=True)
    parser.add_argument('--fixture-dll', type=Path, default=ROOT / 'tests/s2/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll')
    parser.add_argument('--scenario', choices=('h0', 'workshop', 'skill-denial', 'movement', 'movement-edges'), default='h0')
    parser.add_argument('--seconds', type=int)
    parser.add_argument('--window', action='store_true', help='Обычное native окно; не подтверждает человеческий ввод')
    parser.add_argument('--pause-at', choices=('craft-start', 'water-start'))
    args = parser.parse_args()
    args.seconds = args.seconds or (300 if args.scenario == 'workshop' else 120 if args.scenario == 'skill-denial' else 180)
    if not 120 <= args.seconds <= (300 if args.scenario == 'workshop' else 180):
        parser.error('seconds120..180, workshop120..300')
    if args.pause_at and args.scenario != 'h0':
        parser.error('pause-at доступен только для h0')
    binary = Path(args.client)
    if not binary.is_absolute() or binary.is_symlink() or not binary.is_file() or not os.access(binary, os.X_OK):
        parser.error('Нужен полный путь к готовому native executable')
    return asyncio.run(run(args) if args.scenario == 'h0' else run_extended(args))


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (RuntimeError, OSError, ValueError, KeyError):
        print('S2 H0: ошибка изолированной конфигурации/инструмента', file=sys.stderr)
        raise SystemExit(1)
