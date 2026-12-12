#!/usr/bin/env python3
"""STAGED R5/R6: actor4, настоящее оружие/commit uncertainty, без seed/reset/DB доступа."""
import argparse
import asyncio
from collections import Counter
import hashlib
import fcntl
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
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('s3_weapon_fault_economy', ROOT / 'tools/s3/economic-route.py')
economy = importlib.util.module_from_spec(spec)
spec.loader.exec_module(economy)
native, PURPOSE = economy.native, economy.PURPOSE
require = economy.require
TRACE_KEYS = {'purpose', 'run_id', 'server_id', 'version', 'protocol', 'instance', 'sequence', 'unix_ms',
              'kind', 'actor_hash', 'operation', 'action', 'payload_hash', 'result', 'replayed', 'source_operation'}
TRACE_KINDS = {'armed', 'intent', 'store_success', 'fault_after_real_commit', 'weapon_ack_suppressed', 'weapon_ack', 'launch'}
NGO_PROTOCOL = 204
WEAPON_ACTION_WIRE = {'Fire': 4, 'OpenBolt': 8, 'CloseBolt': 9, 'LoadFixedRound': 10}
TRACE_ACTIONS = frozenset((-1, *WEAPON_ACTION_WIRE.values()))


def operation(values, case, label):
    return str(uuid.uuid5(uuid.UUID(values['run_id']), 'weapon-fault:' + case + ':4:' + label))


def plan_path(values, case):
    ident = uuid.uuid5(uuid.UUID(values['run_id']), 'weapon-fault-plan:' + case).hex
    return native.isolated.run_path(values['run']) / 'private' / ('weapon-fault-plan-' + ident + '.json')


def population_actor(values):
    population = native.read_private(native.isolated.run_path(values['run']) / 'private/population.json')
    require(population.get('purpose') == PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True, 'FAULT_POPULATION_IDENTITY')
    row = economy.find(population.get('accounts', []), lambda item: item.get('ordinal') == 4, 'FAULT_ORDINAL_FOUR_MISSING')
    require(row.get('world_owner') is False and row.get('kind') == 'society-ready', 'FAULT_ORDINAL_FOUR_NOT_NEW_PROFILE')
    require(str(uuid.UUID(row['account_id'])) == row['account_id'], 'FAULT_ACCOUNT_IDENTITY')
    return row


def read_plan(values, case):
    plan = native.read_private(plan_path(values, case), 8192)
    actor = population_actor(values)
    expected = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'], 'actor_ordinal': 4,
        'actor_id': actor['account_id'], 'fire_operation': operation(values, case, 'F'),
        'load_operation': operation(values, case, 'L'), 'case_id': case}
    require(plan == expected, 'FAULT_LOCAL_PLAN_CHANGED')
    return plan, actor


def prepare(args):
    values = native.isolated.load(args.run)
    row = population_actor(values)
    path = plan_path(values, args.case_id)
    require(not path.exists(), 'FAULT_PLAN_ALREADY_EXISTS_NO_RESET')
    native.write_private(path, {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
        'actor_ordinal': 4, 'actor_id': row['account_id'], 'fire_operation': operation(values, args.case_id, 'F'),
        'load_operation': operation(values, args.case_id, 'L'), 'case_id': args.case_id})
    print('Private local plan: ' + str(path) + '; no server/native/DB started')
    return 0


class Collector:
    """Только incremental stdout capture. Иные строки читаются и отбрасываются без записи/вывода."""
    def __init__(self, route, runtime_path):
        self.route, self.rows, self.buffer = route, [], b''
        self.instance, self.sequence, self.error = None, 0, None
        runtime = native.read_private(runtime_path, 16384)
        require(runtime.get('run_id') == route.values['run_id'] and runtime.get('server_id') == route.values['server']
                and runtime.get('run') == route.args.run and runtime.get('profile') == native.PROFILE
                and runtime.get('protocol_revision') == 204, 'FAULT_RUNTIME_NAMESPACE')
        proof = runtime.get('qa_weapon_fault')
        require(proof == {key: route.plan[key] for key in ('fire_operation', 'load_operation', 'actor_ordinal', 'case_id')},
                'FAULT_WORLD_NOT_LOCALLY_ARMED')
        self.path = Path(os.path.abspath(runtime.get('world_log', '')))
        log_dir = native.isolated.run_path(route.args.run) / 'logs'
        require(self.path.parent == log_dir and self.path.name.endswith('-world.log')
                and not any(p.is_symlink() for p in (self.path, *self.path.parents)), 'FAULT_WORLD_LOG_PATH')
        native.isolated.private_directory(log_dir)
        self.fd = os.open(self.path, os.O_RDONLY | os.O_NOFOLLOW)
        info = os.fstat(self.fd)
        require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
                and stat.S_IMODE(info.st_mode) == 0o600 and info.st_size <= 128 * 1024 * 1024, 'FAULT_WORLD_LOG_PERMISSIONS')
        self.device, self.inode = info.st_dev, info.st_ino
        self.offset = os.lseek(self.fd, 0, os.SEEK_END)
        self.initial_offset, self.scanned = self.offset, 0
        self.actor_hash = hashlib.sha256(('s3-qa-actor:' + route.plan['actor_id']).encode()).hexdigest()

    def read(self):
        info = os.fstat(self.fd)
        require(info.st_dev == self.device and info.st_ino == self.inode and info.st_size >= self.offset,
                'FAULT_LOG_REPLACED_OR_TRUNCATED')
        chunk = os.read(self.fd, 131072)
        if not chunk:
            return
        self.offset += len(chunk); self.scanned += len(chunk)
        require(self.scanned <= 32 * 1024 * 1024, 'FAULT_LOG_SCAN_BUDGET')
        self.buffer += chunk
        while b'\n' in self.buffer:
            line, self.buffer = self.buffer.split(b'\n', 1)
            marker = b'S3_QA_NATIVE_TRACE '
            at = line.find(marker)
            if at < 0:
                continue
            raw = line[at + len(marker):].strip()
            require(len(raw) <= 8192, 'FAULT_TRACE_LINE_BUDGET')
            row = json.loads(raw, object_pairs_hook=native.unique, parse_constant=lambda _: native.invalid('FAULT_NONFINITE_TRACE'))
            self.accept(row)
        require(len(self.buffer) <= 131072, 'FAULT_WORLD_LOG_LINE_BUDGET')

    def accept(self, row):
        require(isinstance(row, dict) and set(row) == TRACE_KEYS and row['purpose'] == PURPOSE
                and row['run_id'] == self.route.values['run_id'] and row['server_id'] == self.route.values['server']
                and row['version'] == native.PROFILE and row['protocol'] == NGO_PROTOCOL
                and row['actor_hash'] == self.actor_hash and row['kind'] in TRACE_KINDS, 'FAULT_TRACE_IDENTITY')
        require(re.fullmatch(r'[0-9a-f]{32}', row['instance']) and row['instance'] != '0' * 32
                and type(row['sequence']) is int and self.sequence < row['sequence'] <= 4096
                and type(row['unix_ms']) is int and abs(time.time() - row['unix_ms'] / 1000) < 30,
                'FAULT_TRACE_SEQUENCE_OR_FRESHNESS')
        require(row['action'] in TRACE_ACTIONS and row['result'] in (0, 1, 2)
                and type(row['replayed']) is bool, 'FAULT_TRACE_RESULT_SCHEMA')
        for key in ('operation', 'source_operation'):
            require(str(uuid.UUID(row[key])) == row[key], 'FAULT_TRACE_OPERATION_SCHEMA')
        require(row['payload_hash'] == '' if row['kind'] == 'armed' else bool(re.fullmatch(r'[0-9a-f]{64}', row['payload_hash'])),
                'FAULT_TRACE_PAYLOAD_HASH')
        require(row['kind'] != 'launch' or row['source_operation'] == row['operation'], 'FAULT_LAUNCH_SOURCE_OPERATION')
        if self.instance is None:
            require(row['kind'] == 'armed', 'FAULT_TRACE_ARMING_ROW_MISSING')
            self.instance = row['instance']
        require(row['instance'] == self.instance, 'FAULT_TRACE_SERVER_INSTANCE_CHANGED')
        self.sequence = row['sequence']; self.rows.append(row)
        require(len(self.rows) <= 4096, 'FAULT_TRACE_ROWS_BUDGET')
        actor = self.route.actor
        require(actor.directory is not None, 'FAULT_TRACE_NATIVE_DIRECTORY_MISSING')
        native.write_private(actor.directory / f'weapon-trace-{self.sequence:04}.json', row)
        context = {key: row[key] for key in ('purpose', 'run_id', 'server_id', 'version', 'protocol', 'instance', 'actor_hash')}
        context['max_sequence'] = self.sequence
        native.write_private(actor.directory / 'weapon-trace-context.json', context)
        native.write_private(self.route.evidence / 'server-trace.json', self.rows)

    async def poll(self):
        try:
            while not self.route.interrupted.is_set():
                self.read()
                await asyncio.sleep(.05)
        except asyncio.CancelledError:
            raise
        except Exception as error:
            self.error = economy.code(error)
            self.route.heartbeat_error = True

    def count(self, kind, op):
        return sum(row['kind'] == kind and row['operation'] == op for row in self.rows)

    def close(self):
        try:
            self.read()
        finally:
            os.close(self.fd)


def core(view):
    keys = ('id', 'parent', 'template', 'slot', 'quantity', 'condition', 'maximum', 'charge', 'waterMl', 'boltState', 'chamberState')
    return {'money': economy.money(view), 'items': sorted(({key: row.get(key) for key in keys} for row in economy.inventory(view)), key=lambda row: row['id'])}


class FaultRoute(economy.Route):
    def __init__(self, args, values, evidence, plan, row, credential, started):
        super().__init__(args, values, evidence, started)
        self.plan, self.actor = plan, economy.Actor(self, 4, row, credential)
        self.actors = {4: self.actor}
        self.collector = None
        self.weapon_ack_evidence = []

    def operation(self, ordinal, label):
        return operation(self.values, self.args.case_id, label)

    async def weapon(self, action, label, op=None, aim=None, result=1, shots=0, lost=False, transition=None):
        payload = {'kind': 'weapon-action', 'action': action, 'operation': op or self.operation(4, label),
                   'expect_result': result, 'expect_shots_delta': shots, 'allow_ack_lost': lost}
        if aim is not None:
            payload['aim'] = aim
        sample = await self.actor.command(payload, label)
        response = sample.get('response', {})
        self.weapon_ack_evidence.append(dict(label=label, **{key: response.get(key) for key in (
            'operation', 'result', 'server_ack_suppressed', 'fresh_server_ack_trace', 'fresh_server_ack_suppression_trace',
            'owner_nv_matches', 'owner_nv_changed', 'transport_transition_observed',
            'owner_nv_before', 'owner_nv_after', 'trace_sequence', 'trace_after_sequence')}))
        expected = 'weapon_action_ack_lost' if lost else 'weapon_action_confirmed' if result == 1 else 'weapon_action_rejected'
        expected_transition = not lost if transition is None else transition
        self.check(sample.get('status') == expected and response.get('operation') == payload['operation']
                   and response.get('result') == result
                   and response.get('trace_sequence', 0) > response.get('trace_after_sequence', 0), 'FRESH_EXACT_WEAPON_SERVER_OUTCOME')
        self.check(response.get('fresh_server_ack_trace') is (not lost)
                   and response.get('fresh_server_ack_suppression_trace') is lost
                   and response.get('owner_nv_matches') is (not lost), 'SERVER_TRACE_AND_OWNER_NV_DISTINGUISHED')
        self.check(response.get('owner_nv_changed') is expected_transition
                   and response.get('transport_transition_observed') is expected_transition, 'OWNER_NV_TRANSITION_EVIDENCE')
        before, after = response.get('owner_nv_before'), response.get('owner_nv_after')
        self.check(isinstance(before, dict) and isinstance(after, dict)
                   and (before != after) is expected_transition
                   and (after == {'operation': payload['operation'], 'result': result}) is (not lost), 'OWNER_NV_BEFORE_AFTER_EXACT')
        return sample

    async def item_action(self, action, label, uid=None):
        payload = {'kind': 'item-action', 'action': action, 'operation': self.operation(4, label)}
        if uid:
            payload['item'] = uid
        sample = await self.actor.command(payload, label)
        wanted = {'Hands': 'item_action_confirmed', 'Sleep': 'sleep_observed', 'Wake': 'wake_observed'}[action]
        self.check(sample.get('status') == wanted, 'ACTUAL_' + action.upper())
        return sample

    async def execute_fault(self):
        a = self.actor
        await a.refresh('fault-fresh')
        require(economy.money(a.view) == 100000 and a.view.get('group') is None and not a.view.get('runs')
                and not a.view.get('rewards') and not any(row['template'] == 30 for row in economy.inventory(a.view)),
                'FAULT_ACTOR_FOUR_ALREADY_USED_NO_RESET')
        await a.move(-1.5, 6, 'fault-trader-approach')
        await a.refresh('fault-at-trader')
        trader = economy.find(a.view.get('traders', []), lambda row: row.get('near') and row.get('name') == 'Торговец заставы', 'FAULT_TRADER_MISSING')['id']
        for catalog, quantity, label in [('M700', 1, 'buy-m700'), ('Ammo308', 6, 'buy-ammo308')]:
            params = {'trader': trader, 'catalog': catalog, 'quantity': quantity}
            quote = await a.request('shop-quote', params, label + '-quote')
            await a.request('shop-buy', dict(params, token=quote['detail']['trade']['Token']), label)
        weapon = economy.find(economy.inventory(a.view), lambda row: row['template'] == 30, 'FAULT_M700_NOT_PURCHASED')['id']
        await self.item_action('Hands', 'm700-in-hands', weapon)
        # Физическое движение задаёт camera yaw; первое F берёт настоящую camera.forward.
        await a.move(.5, 5, 'fault-fire-line-start'); await a.move(1.5, 5, 'fault-east-fire-line')
        await self.weapon('OpenBolt', 'J-open-initial')
        await self.weapon('LoadFixedRound', 'J-preload')
        await self.weapon('CloseBolt', 'J-close-live')
        await a.refresh('before-F')
        before = core(a.view)
        before_weapon = economy.find(before['items'], lambda row: row['id'] == weapon, 'FAULT_M700_BEFORE_MISSING')
        ammo_before = sum(row['quantity'] for row in before['items'] if row['template'] == 32)
        snap = await a.command({'kind': 'snapshot'}, 'before-F-NV')
        F = self.plan['fire_operation']
        first = await self.weapon('Fire', 'F-after-real-commit-lost-response', op=F, shots=1)
        await a.refresh('after-F')
        after = core(a.view)
        after_weapon = economy.find(after['items'], lambda row: row['id'] == weapon, 'FAULT_M700_AFTER_MISSING')
        before_mag = economy.find(before['items'], lambda row: row['template'] == 31 and row['parent'] == weapon, 'FAULT_FIXED_MAG_BEFORE_MISSING')
        after_mag = economy.find(after['items'], lambda row: row['id'] == before_mag['id'], 'FAULT_FIXED_MAG_AFTER_MISSING')
        self.check(first.get('shots') == snap.get('shots', -1) + 1 and sum(row['quantity'] for row in after['items'] if row['template'] == 32) == ammo_before - 1
                   and after_weapon['chamberState'] == 3 and after_weapon['boltState'] == 1
                   and abs(before_weapon['condition'] - after_weapon['condition'] - .05) < .001
                   and abs(before_mag['condition'] - after_mag['condition'] - .02) < .001
                   and before_weapon['maximum'] == after_weapon['maximum'] and before_mag['maximum'] == after_mag['maximum']
                   and {row['id'] for row in before['items']} == {row['id'] for row in after['items']}
                   and before['money'] == after['money'], 'R5_ONE_ROUND_SPENT_ONE_WEAR_ONE_SHOT')
        require(self.collector.count('fault_after_real_commit', F) == 1 and self.collector.count('launch', F) == 1,
                'R5_REAL_COMMIT_FAULT_OR_SINGLE_LAUNCH_NOT_OBSERVED')
        commits = [row for row in self.collector.rows if row['kind'] == 'store_success' and row['operation'] == F]
        self.check(len(commits) == 2 and commits[0]['replayed'] is False and commits[1]['replayed'] is True,
                   'R5_REAL_SUCCESS_THEN_IMMUTABLE_DURABLE_REPLAY')
        aim = first['response']['sent_aim']
        repeated = await self.weapon('Fire', 'F-ordinary-replay', op=F, aim=aim, shots=0, transition=False)
        self.check(repeated['response'].get('new_timer_observed') is False, 'R5_REPLAY_NO_TIMER')
        await a.refresh('after-F-replay')
        self.check(core(a.view) == after and self.collector.count('launch', F) == 1, 'R5_REPLAY_NO_EXTRA_LAUNCH_AMMO_OR_WEAR')
        changed = dict(aim); changed['y'] += .01
        norm = math.sqrt(sum(value * value for value in changed.values())); changed = {key: value / norm for key, value in changed.items()}
        await self.weapon('Fire', 'F-changed-payload', op=F, aim=changed, result=2)
        await a.refresh('after-changed-F')
        self.check(core(a.view) == after and self.collector.count('launch', F) == 1, 'R5_CHANGED_PAYLOAD_REJECTED_WITHOUT_EFFECT')
        native.write_private(self.evidence / 'native-R5-readback.json', {'before': before, 'after': after, 'F': F})
        await self.weapon('OpenBolt', 'J-open-after-spent')
        await a.refresh('before-L')
        before_L = core(a.view)
        loose_before = sum(row['quantity'] for row in before_L['items'] if row['template'] == 32 and row['parent'] == str(uuid.UUID(int=0)))
        L = self.plan['load_operation']
        lost = await self.weapon('LoadFixedRound', 'L-first-ACK-suppressed', op=L, lost=True)
        self.check(lost['response'].get('server_ack_suppressed') is True and self.collector.count('weapon_ack_suppressed', L) == 1,
                   'R6_ACTUAL_FIRST_ACK_LOSS_OBSERVED')
        await a.refresh('after-L-committed')
        loaded = core(a.view)
        loaded_weapon = economy.find(loaded['items'], lambda row: row['id'] == weapon, 'FAULT_LOADED_WEAPON_MISSING')
        fixed_mag = economy.find(loaded['items'], lambda row: row['template'] == 31 and row['parent'] == weapon, 'FAULT_FIXED_MAGAZINE_MISSING')
        magazine_ammo = economy.find(loaded['items'], lambda row: row['template'] == 32 and row['parent'] == fixed_mag['id'], 'FAULT_MAGAZINE_AMMO_MISSING')
        self.check(sum(row['quantity'] for row in loaded['items'] if row['template'] == 32 and row['parent'] == str(uuid.UUID(int=0))) == loose_before - 1
                   and sum(row['quantity'] for row in loaded['items'] if row['template'] == 32) == ammo_before - 1
                   and magazine_ammo['quantity'] == 1 and loaded_weapon['boltState'] == 2 and loaded_weapon['chamberState'] == 1,
                   'R6_FIRST_LOAD_ONE_ROUND_TRANSFER_WITHOUT_LOSS')
        food = economy.item(a.view, 9)['id']
        await self.item_action('Hands', 'hands-food-after-L', food)
        await self.item_action('Sleep', 'sleep-after-L')
        await a.refresh('L-replay-prerequisites-changed')
        changed_state = core(a.view)
        replay_L = await self.weapon('LoadFixedRound', 'L-saved-replay-while-food-and-sleep', op=L)
        await a.refresh('after-L-replay')
        self.check(replay_L.get('sleeping') is True and replay_L['response'].get('new_timer_observed') is False
                   and replay_L.get('action_ends') == 0 and replay_L.get('weapon_action') == -1
                   and core(a.view) == changed_state, 'R6_SAVED_SUCCESS_NO_NEW_TIMER_OR_INVENTORY_CHANGE')
        L2 = self.operation(4, 'L2-new-intent-same-prerequisites')
        rejected = await self.weapon('LoadFixedRound', 'L2-new-intent-rejected', op=L2, result=2)
        await a.refresh('after-L2-rejected')
        self.check(rejected['response'].get('new_timer_observed') is False and core(a.view) == changed_state,
                   'R6_NEW_INTENT_STILL_REQUIRES_CURRENT_PREREQUISITES')
        self.check(self.collector.count('store_success', L) == 1 and self.collector.count('weapon_ack', L) == 1,
                   'R6_LOAD_COMMIT_ONCE_FRESH_SERVER_ACK_AND_OWNER_TRANSITION')
        await self.item_action('Wake', 'wake-after-replay')
        await self.item_action('Hands', 'restore-m700-in-hands', weapon)
        await a.refresh('final-native-readback')
        final_nv = await a.command({'kind': 'snapshot'}, 'final-weapon-NV')
        self.check(final_nv.get('shots') == snap.get('shots', -1) + 1 and sum(row['kind'] == 'launch' for row in self.collector.rows) == 1, 'R5_TOTAL_NATIVE_SHOTS_AND_LAUNCHES_EXACTLY_ONE')
        native.write_private(self.evidence / 'native-R6-readback.json', {'before_L': before_L, 'after_first_L': loaded,
            'while_asleep_before_replay': changed_state, 'final': core(a.view), 'L': L, 'L2': L2})
        native.write_private(self.evidence / 'root-typed-readback-required.json', {'purpose': PURPOSE,
            'run_id': self.values['run_id'], 'server_id': self.values['server'], 'actor_ordinal': 4,
            'actor_id': self.plan['actor_id'], 'fire_operation': F, 'load_operation': L, 'new_rejected_operation': L2,
            'expected_final_native_core': core(a.view), 'must_verify_after_native_cleanup': True,
            'checks': ['Load actor4 through existing read-only typed inspector', 'F receipt exact actor/action/aim; one fire event',
                       'M700 H/M, chamberEmpty boltOpen, magazine1, loose308 quantity4; original UIDs preserved',
                       'L receipt accepted exactly once; L2 has no accepted receipt; money matches native',
                       'Any actual SourceOperation F damage receipt at most once; no impact claimed without a target']})


async def run(args):
    started = time.monotonic()
    values = native.isolated.load(args.run); plan, row = read_plan(values, args.case_id)
    lock = os.open(native.isolated.run_path(args.run) / 'private/.weapon-fault-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    try:
        info = os.fstat(lock)
        require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1 and stat.S_IMODE(info.st_mode) == 0o600, 'FAULT_ROUTE_LOCK_PERMISSIONS')
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        return await run_locked(args, values, plan, row, started)
    finally:
        os.close(lock)


async def run_locked(args, values, plan, row, started):
    require(args.client.is_file() and args.client.name in ('DevGameS3', 'DevGameS3.exe')
            and os.access(args.client, os.X_OK) and not args.client.is_symlink() and economy.digest(args.client) == args.client_sha256, 'FAULT_CLIENT_BINARY_SHA')
    args.client = args.client.absolute()
    await asyncio.to_thread(native.owned_common_preflight, values)
    credential = native.read_private(native.isolated.run_path(args.run) / 'private/client-04.json', 2048)
    require(set(credential) == {'login', 'email', 'password'} and re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
            and credential.get('email') == credential['login'] + '@invalid'
            and re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', '')), 'FAULT_CREDENTIAL_SCHEMA')
    output = ROOT / 'work/s3-t3-economy/fault-native'
    native.isolated.private_directory(output, create=True)
    evidence = output / (args.run + '-' + args.case_id + '-' + uuid.uuid4().hex[:12])
    native.isolated.private_directory(evidence, create=True)
    route = FaultRoute(args, values, evidence, plan, row, credential, started)
    route.collector = Collector(route, args.world_runtime)
    source_paths = list(economy.source_hashes()) + ['tools/s3/weapon-fault-route.py',
        'apps/unity/DevGame/Assets/DevGame/S1/Server/S3QaWeaponFault.cs',
        'apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs',
        'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs']
    sources = {name: economy.digest(ROOT / name) for name in source_paths}
    native.write_private(evidence / 'sources-before.json', sources)
    for sig in (signal.SIGINT, signal.SIGTERM):
        asyncio.get_running_loop().add_signal_handler(sig, route.interrupted.set)
    heartbeat, collector = asyncio.create_task(route.heartbeat()), asyncio.create_task(route.collector.poll())
    failure, cleanup = None, None
    try:
        await route.actor.boot()
        await route.execute_fault()
    except Exception as error:
        failure = route.collector.error or economy.code(error)
    finally:
        route.interrupted.set(); heartbeat.cancel(); collector.cancel()
        await asyncio.gather(heartbeat, collector, return_exceptions=True)
        try:
            await route.actor.stop()
        except Exception as error:
            cleanup = economy.code(error)
        try:
            route.collector.close()
        except Exception as error:
            cleanup = cleanup or economy.code(error)
    after_sources = {name: economy.digest(ROOT / name) for name in source_paths}
    native.write_private(evidence / 'sources-after.json', after_sources)
    if sources != after_sources:
        failure = failure or 'FAULT_SOURCE_SNAPSHOT_CHANGED'
    summary = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'], 'profile': native.PROFILE,
        'protocol': 204, 'actor_ordinal': 4, 'case_id': args.case_id, 'native_targeted_complete': failure is None,
        'failure': failure, 'failure_step': route.step if failure else None, 'cleanup_error': cleanup,
        'lease_cleanup_confirmed': route.actor.client.metrics.get('lease_cleanup_confirmed') if route.actor.client else None,
        'checks': dict(route.checks),
        'initial_money': route.actor.initial.get('money') if route.actor.initial else None,
        'final_money': economy.money(route.actor.view) if route.actor.view else None,
        'final_uid_hash': economy.uid_hash(economy.inventory(route.actor.view)) if route.actor.view else None,
        'weapon_ack_evidence': route.weapon_ack_evidence,
        'trace_counts': dict(Counter(row['kind'] for row in route.collector.rows)),
        'trace_rows': len(route.collector.rows), 'trace_bytes_scanned': route.collector.scanned,
        'F': plan['fire_operation'], 'L': plan['load_operation'], 'elapsed_seconds': round(time.monotonic() - started, 3),
        'durable_typed_readback_by_root_pending': True, 't3_go': False,
        'optional_not_verified': ['Disconnect/revoke barrier BEFORE preDispatchGuard', 'Disconnect AFTER accepted commit and before retry receipt',
                                  'Delayed lookup pending cancellation race', 'Full process crash/in-flight projectile', 'Target impact outcome without a prepared target']}
    native.write_private(evidence / 'summary.json', summary)
    native.write_private(evidence / 'private-transports.json', route.actor.transports)
    print('R5/R6 native: ' + ('targeted route complete; root typed readback pending' if failure is None else failure)
          + '; ' + str(evidence / 'summary.json'))
    return 0 if failure is None and cleanup is None and summary['lease_cleanup_confirmed'] is True else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('prepare', 'run'))
    parser.add_argument('--run', required=True)
    parser.add_argument('--case-id', required=True)
    parser.add_argument('--client', type=Path)
    parser.add_argument('--client-sha256')
    parser.add_argument('--world-runtime', type=Path, help='Owned fault-enabled runtime-*.json with private world.log')
    parser.add_argument('--seconds', type=int, default=900)
    args = parser.parse_args()
    if not re.fullmatch(r'[a-zA-Z0-9_-]{1,48}', args.case_id) or not 90 <= args.seconds <= 1200:
        parser.error('case-id:1..48 ASCII; seconds:90..1200')
    if args.action == 'run' and (not args.client or not args.world_runtime or not re.fullmatch(r'[0-9a-f]{64}', args.client_sha256 or '')):
        parser.error('run requires client, checked client-sha256 and owned world-runtime')
    args.route_id = args.case_id; args.headless = True; args.probe_command_limit = 300
    args.probe_status_interval = .2; args.probe_metrics_only = False
    try:
        return prepare(args) if args.action == 'prepare' else asyncio.run(run(args))
    except Exception as error:
        print('R5/R6 setup rejected: ' + economy.code(error) + '; credentials not printed', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
