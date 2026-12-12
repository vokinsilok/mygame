#!/usr/bin/env python3
"""T2 native boundary probes; новые QA accounts, обычные owner requests, typed PG readback."""
import argparse
import asyncio
import base64
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import secrets
import signal
import sys
import time

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('s2_boundary_gameplay', ROOT / 'tools/s2/gameplay-probe.py')
gameplay = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gameplay)
isolated = gameplay.isolated


def check(value, code):
    if not value:
        raise ValueError(code)


def num(row, key):
    value = row.get(key)
    check(type(value) in (int, float) and math.isfinite(value), 'INVALID_SAMPLE_NUMBER')
    return value


class Client(gameplay.load.Client):
    async def stop(self):
        self.metrics.setdefault('boundary_cleanup_fallback', False)
        self.metrics.setdefault('boundary_terminate_attempts', 0)
        self.metrics.setdefault('boundary_kill_attempts', 0)
        process, metrics = self.proc, self.metrics
        if process is None:
            return await super().stop()
        class ProcessAudit:
            # Только собственный child; все обычные IPC/reader свойства идут к тому же Process.
            def __getattr__(self, name):
                return getattr(process, name)
            def __setattr__(self, name, value):
                setattr(process, name, value)
            def terminate(self):
                metrics['boundary_cleanup_fallback'] = True
                metrics['boundary_terminate_attempts'] += 1
                return process.terminate()
            def kill(self):
                metrics['boundary_cleanup_fallback'] = True
                metrics['boundary_kill_attempts'] += 1
                return process.kill()
        self.proc = ProcessAudit()
        try:
            return await super().stop()
        finally:
            self.proc = process

    async def http(self, path, body=None):
        result = await asyncio.to_thread(gameplay.qa_api, self.args.common, path, self.token, body)
        if path == 'login':
            check(result.get('account_id') == self.args.accounts[self.index], 'LOGIN_IDENTITY')
        if path == 'catalog':
            servers = result.get('servers', [])
            check(len(servers) == 1 and servers[0].get('server_id') == self.args.server_id
                and servers[0].get('host') == '127.0.0.1' and servers[0].get('port') == 7877
                and servers[0].get('profile_version') == 's2.0.2-dev'
                and servers[0].get('protocol_version') == 's1-v1' and servers[0].get('available') is True
                and type(servers[0].get('online')) is int
                and 0 <= servers[0]['online'] <= len(self.args.accounts), 'QA_CATALOG_REJECTED')
        return result

    async def start(self):
        record = gameplay.load.read_credentials(self.private, self.index)
        login = await self.http('login', {'login': record['login'], 'password': record['password']})
        self.token = login['access_token']
        await self.http('catalog')
        allowed = {'PATH', 'HOME', 'USER', 'LOGNAME', 'SHELL', 'TMPDIR', 'LANG', 'TERM',
                   'XDG_CACHE_HOME', 'XDG_CONFIG_HOME', 'XDG_DATA_HOME', 'DOTNET_ROOT'}
        env = {k: v for k, v in os.environ.items() if k in allowed or k.startswith('LC_')}
        env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S2_QA_PURPOSE=isolated.PURPOSE,
            DEVGAME_S2_QA_SERVER_ID=self.args.server_id, DEVGAME_S2_QA_TEST_ONLY='1',
            DEVGAME_COMMON_URL=self.args.common)
        command = [self.args.client, '--s1-client', '--s2-boundary-probe',
            '--s2-boundary-control', str(self.control), '-logFile', '-']
        if not self.args.window:
            command += ['-batchmode', '-nographics']
        self.proc = await asyncio.create_subprocess_exec(*command, stdin=asyncio.subprocess.PIPE,
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL, env=env,
            cwd=str(Path(self.args.client).parent), limit=1024 * 1024)
        await self.send(kind='bootstrap', common_url=self.args.common)
        self.reader = asyncio.create_task(self.read())

    async def read(self):
        # Сохраняем штатные nonce/login/ticket/IPC обработчики существующего Client.
        original, metrics = self.proc.stdout, self.metrics
        class Stream:
            async def readline(self):
                line = await original.readline()
                if any(code in line for code in (b'Exception:', b'S1_BOOTSTRAP_FAILED', b'S2_SIMULATION_FAILED')):
                    metrics['errors'] += 1
                return line.replace(b'S2BOUNDARY ', b'S2DRIVER ', 1)
        self.proc.stdout = Stream()
        try:
            await super().read()
        finally:
            self.proc.stdout = original


class Run:
    def __init__(self, args):
        self.args = args
        self.started = time.monotonic()
        self.deadline = self.started + 300
        self.values = isolated.load(args.run)
        args.common, args.server_id = 'http://127.0.0.1:5180', self.values['server']
        args.accounts = []
        self.private = isolated.run_path(args.run) / ('native-boundary-' + secrets.token_hex(6))
        isolated.private_directory(self.private, True)
        self.clients, self.seeds, self.owners, self.commands = [], [], [], []
        self.next_ping = 0
        self.fixture_number = 0
        self.interrupted = asyncio.Event()
        self.result = {'purpose': isolated.PURPOSE, 'profile': 's2.0.2-dev', 'mode': args.mode,
            'synthetic_initial_state': True, 'fixture_gameplay_progress': False,
            'verified': {}, 'not_verified': [], 'failure': None, 'durable': []}

    async def fixture(self, action, account, kind=None, position=None):
        self.fixture_number += 1
        command = ['dotnet', str(self.args.fixture_dll), action, '--account-id', account]
        if kind:
            command += ['--kind', kind]
        if position:
            for axis, value in zip(('x', 'y', 'z'), position):
                command += ['--' + axis, str(value)]
        process = await asyncio.create_subprocess_exec(*command,
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL,
            env=isolated.child_environment(self.values), limit=1024 * 1024)
        try:
            remaining = self.deadline - time.monotonic()
            check(remaining > 0, 'FIXTURE_BUDGET_EXPIRED')
            raw, _ = await asyncio.wait_for(process.communicate(), min(60, remaining))
        except BaseException:
            if process.returncode is None:
                process.kill()
            await process.wait()
            self.result['not_verified'].append('fixture_result_unknown_no_retry')
            raise
        check(process.returncode == 0 and len(raw) <= 65536, 'TYPED_FIXTURE_FAILED')
        report = json.loads(raw)
        check(report.get('account_id') == account and report.get('server_id') == self.values['server']
              and report.get('purpose') == isolated.PURPOSE and report.get('action') == action,
              'FIXTURE_IDENTITY')
        path = self.private / ('fixture-' + str(self.fixture_number).zfill(2) + '-' + action + '.json')
        gameplay.write_json(path, report)
        self.result['durable'].append({'action': action, 'account_id': account, 'evidence': str(path)})
        return report

    async def setup(self):
        await asyncio.to_thread(gameplay.owned_common_preflight, self.values)
        descriptor = await asyncio.to_thread(gameplay.qa_api, self.args.common, 'releases/current')
        check(descriptor.get('compatibility', {}).get('profile_id') == 's2'
            and descriptor['compatibility'].get('profile_revision') == 's2.0.2-dev', 'PROFILE_INCOMPATIBLE')
        envelope = await asyncio.to_thread(gameplay.qa_api, self.args.common,
            '/releases/' + descriptor['release_id'] + '/manifest.json')
        encoded = envelope['payload']
        payload = base64.urlsafe_b64decode(encoded + '=' * ((4 - len(encoded) % 4) % 4))
        check(hashlib.sha256(payload).hexdigest() == descriptor['payload_sha256']
            and json.loads(payload).get('channel') == 'TEST_ONLY', 'TEST_CHANNEL_REQUIRED')
        mode = self.args.mode
        kinds = (['fresh', 'fresh'] if mode == 'stock-race' else ['fresh', 'boundary-sleeper']
            if mode == 'sleep-wake' else ['boundary-' + ('dirty-water' if mode == 'process' else mode)])
        positions = ([(-5.7, .75, 28), (-4.3, .75, 28)] if mode == 'stock-race' else
            [(0, .09, 384), (0, .09, 386)] if mode == 'sleep-wake' else
            [(0, .09, 384)] if mode == 'overweight' else [(-4, .03, 6.1)])
        # Перед каждым CREATE уже подтверждён exact own common marker/key и TEST_ONLY.
        for index, (kind, position) in enumerate(zip(kinds, positions)):
            record = {'login': 's2_' + secrets.token_hex(10), 'password': secrets.token_urlsafe(32)}
            record['email'] = record['login'] + '@invalid'
            gameplay.write_json(self.private / ('client-' + str(index).zfill(2) + '.json'), record)
            account = (await asyncio.to_thread(gameplay.qa_api, self.args.common, 'accounts', None, record))['account_id']
            self.args.accounts.append(account)
            seed = await self.fixture('seed', account, kind, position)
            self.seeds.append(seed['after'])
            self.owners.append(seed['after']['public_id'])
        check(len(set(self.owners)) == len(self.owners), 'OWNER_IDENTITIES_NOT_DISTINCT')
        for index in range(len(kinds)):
            client = Client(self.args, index, self.private)
            client.control = self.private / ('control-' + str(index) + '.json')
            client.joined = False
            self.clients.append(client)
            self.commands.append({'phase': 'hold', 'sequence': 0, 'expected_owner': self.owners[index],
                'expected_peer': self.owners[1-index] if len(kinds) == 2 else ''})
            self.refresh(index)
        for client in self.clients:
            await client.start()
        await self.wait(lambda: all(self.row(i).get('projection_ready') is True
            and self.row(i).get('peer_ready') is True and self.row(i).get('phase_status') == 'hold'
            and not self.row(i).get('arrival_selection_allowed') for i in range(len(self.clients))), 45, 'admission')
        # Owner arrival projection can precede the final admission/pose commit and the ordinary intent throttle.
        # Remain in the unchanged hold phase before the first measured request.
        await self.observe(.5, lambda: all(self.row(i).get('phase_status')=='hold'
            and not self.row(i).get('arrival_selection_allowed') and self.row(i).get('action_ends')==0
            for i in range(len(self.clients))))
        self.initial = [dict(client.latest) for client in self.clients]

    def row(self, index):
        return getattr(self.clients[index], 'latest', {})

    def refresh(self, index):
        gameplay.write_json(self.clients[index].control,
            dict(self.commands[index], expires_unix_seconds=time.time() + 12), replace=True)

    def phase(self, index, phase, **fields):
        command = self.commands[index]
        self.commands[index] = {key: value for key, value in command.items()
            if key in ('sequence', 'expected_owner', 'expected_peer')}
        self.commands[index].update(phase=phase, sequence=command['sequence'] + 1, **fields)
        self.refresh(index)

    async def guard(self):
        now = time.monotonic()
        check(not self.interrupted.is_set(), 'INTERRUPTED')
        for index, client in enumerate(self.clients):
            check(client.proc and client.proc.returncode is None and not client.reader.done(), 'NATIVE_EXITED')
            check(client.metrics['errors'] == 0, 'NATIVE_ERRORS')
            check(now - client.last_pong <= 15, 'NATIVE_HEARTBEAT')
            if now >= self.next_ping:
                await client.send(kind='ping')
                self.refresh(index)
            if not getattr(client, 'sample_time', 0):
                continue
            check(now - client.sample_time <= 1.5, 'NATIVE_SAMPLE_STALE')
            row = self.row(index)
            check(row.get('probe_kind') == 'isolated-boundary-v1', 'WRONG_PROBE')
            check(not str(row.get('phase_status', '')).endswith('_abort'), 'NATIVE_PROBE_ABORT')
            if client.joined:
                check(row.get('connected') is True and row.get('projection_ready') is True, 'OWNER_PROJECTION_LOST')
            if row.get('projection_ready') is True:
                check(row.get('owner_public_id') == self.owners[index] and row.get('life') == 0
                    and row.get('bleeding') == 0, 'OWNER_LIFE_OR_BLEEDING_CHANGED')
                check(row.get('chest_health') == self.seeds[index]['body_health'][1], 'UNEXPECTED_HEAL_OR_DAMAGE')
                client.joined = True
                if row.get('peer_ready') is True:
                    check(row.get('peer_count') == len(self.clients)-1 and
                        (len(self.clients) == 1 or row.get('peer_public_id') == self.owners[1-index]), 'PEER_CHANGED')
        if now >= self.next_ping:
            self.next_ping = now + .5

    async def wait(self, predicate, seconds, label):
        until = min(self.deadline - 60, time.monotonic() + seconds)
        while time.monotonic() < until:
            await self.guard()
            if predicate():
                return
            await asyncio.sleep(.05)
        raise ValueError('UNOBSERVED_' + label.upper())

    def in_phase(self, index):
        row = self.row(index)
        return row.get('sequence') == self.commands[index]['sequence'] and row.get('phase_step') == 1

    async def observe(self, seconds, condition):
        until = time.monotonic() + seconds
        def observed():
            check(condition(), 'OBSERVATION_CHANGED')
            return time.monotonic() >= until and all(client.sample_time >= until for client in self.clients)
        await self.wait(observed, seconds + 2, 'stable_observation')

    async def route(self):
        mode = self.args.mode
        if mode in ('materials', 'overweight'):
            if mode == 'overweight':
                check(self.seeds[0]['weight_grams'] > self.seeds[0]['carry_limit_grams'], 'FIXTURE_NOT_OVERWEIGHT')
            self.phase(0, 'craft-missing' if mode == 'materials' else 'purchase-overweight')
            expected = 'insufficient_cloth' if mode == 'materials' else 'overweight'
            await self.wait(lambda: self.in_phase(0) and self.row(0).get('denial_code') == expected
                and self.row(0).get('action_ends') == 0, 8, 'ordinary_denial')
            await self.observe(3, lambda: self.row(0).get('inventory_digest') == self.initial[0]['inventory_digest']
                and self.row(0).get('money') == self.initial[0]['money']
                and self.row(0).get('weight_grams') == self.initial[0]['weight_grams'])
            self.result['verified']['ordinary_denial'] = {'reason': expected, 'native_inventory_digest_unchanged': True}
        elif mode == 'process':
            target = [item for item in self.seeds[0]['items'] if item['template'] == 'Water' and item['contaminated']]
            check(len(target) == 1, 'DIRTY_WATER_FIXTURE_UID')
            self.process_uid = target[0]['uid']
            self.phase(0, 'process', item_uid=self.process_uid)
            await self.wait(lambda: self.in_phase(0) and abs(num(self.row(0), 'action_duration')-5) < .05
                and num(self.row(0), 'action_ends')-num(self.row(0), 'server_time') > 3, 8, 'processing_active')
            await self.wait(lambda: self.in_phase(0) and self.row(0).get('action_ends') == 0
                and self.row(0).get('denial_code') == 'processed', 9, 'processing_complete')
            self.result['verified']['processing'] = {'ordinary_duration_seconds': 5, 'random_disease_not_claimed': True}
        elif mode == 'sleep-wake':
            self.phase(1, 'sleep')
            await self.wait(lambda: self.in_phase(1) and self.row(1).get('sleeping') is True, 8, 'sleep')
            asleep = dict(self.row(1))
            self.phase(1, 'hold')
            await self.observe(15, lambda: self.row(1).get('sleeping') is True
                and self.row(1).get('health') == asleep['health'] and self.row(1).get('blood') == asleep['blood'])
            check(self.row(1)['fatigue'] < asleep['fatigue'] - 2, 'SLEEP_FATIGUE_NOT_RECOVERED')
            self.phase(0, 'wake-peer')
            await self.wait(lambda: self.in_phase(0) and self.row(1).get('sleeping') is False, 8, 'wake_other')
            self.result['verified']['sleep_wake_other'] = {'native_sleep_observed': True, 'sleep_seconds': 15,
                'fatigue_recovered': True, 'ordinary_other_actor_wake': True, 'injured_chest_remains_80': True}
        else:
            await self.stock_race()

    async def stock_race(self):
        stock = await self.fixture('inspect-stock', self.args.accounts[0])
        check(stock['readonly_inspection'] is True and stock['source'] == 3
            and type(stock['count']) is int and 1 <= stock['count'] <= 5, 'STOCK_EMPTY_OR_INVALID_NO_REFILL')
        check(0 <= stock['elapsed_working_seconds'] < 1500, 'STOCK_REPLENISHMENT_TOO_CLOSE')
        self.claims = [stock['count']-1, 0]
        for _ in range(self.claims[0]):
            previous = num(self.row(0), 'water_ml')
            self.phase(0, 'gather')
            await self.wait(lambda: self.in_phase(0) and num(self.row(0), 'action_ends')-num(self.row(0), 'server_time') > 3,
                8, 'drain_gather_active')
            await self.wait(lambda: self.in_phase(0) and self.row(0).get('action_ends') == 0
                and self.row(0).get('water_ml') == previous+1000, 9, 'drain_gather_complete')
        one = await self.fixture('inspect-stock', self.args.accounts[0])
        check(one['count'] == 1, 'LAST_STOCK_NOT_ONE')
        baseline = [num(self.row(i), 'water_ml') for i in (0, 1)]
        fire = max(num(self.row(i), 'server_time') for i in (0, 1)) + 1.5
        for index in (0, 1):
            self.phase(index, 'gather', fire_at_server_time=fire)
        await self.wait(lambda: all(self.in_phase(i) and abs(num(self.row(i), 'action_duration')-5) < .05
            and num(self.row(i), 'action_ends')-num(self.row(i), 'server_time') > 3 for i in (0, 1)),
            8, 'two_overlapping_gather_jobs')
        sent = [num(self.row(i), 'requested_at_server_time') for i in (0, 1)]
        check(abs(sent[0]-sent[1]) <= .35, 'CLAIMS_NOT_CONCURRENT')
        await self.wait(lambda: all(self.in_phase(i) and self.row(i).get('action_ends') == 0 for i in (0, 1))
            and sum(num(self.row(i), 'water_ml')-baseline[i] for i in (0, 1)) == 1000,
            9, 'one_native_stock_winner')
        gains = [num(self.row(i), 'water_ml')-baseline[i] for i in (0, 1)]
        check(sorted(gains) == [0, 1000], 'STOCK_WINNER_COUNT')
        loser = gains.index(0)
        check(self.row(loser).get('denial_code') in ('source_busy', 'source_empty'), 'LOSER_S2_DENIAL_MISSING')
        self.claims[gains.index(1000)] += 1
        zero = await self.fixture('inspect-stock', self.args.accounts[0])
        check(zero['count'] == 0, 'FINAL_STOCK_NOT_ZERO')
        self.result['verified']['stock_race'] = {'initial_count': stock['count'], 'ordinary_preparation_claims': stock['count']-1,
            'before_race_count': 1, 'after_race_count': 0, 'concurrent_active_jobs': 2,
            'request_spread_seconds': round(abs(sent[0]-sent[1]), 4), 'winners': 1, 'new_race_water_uids': 1}

    def verify_final(self, index, final):
        before = self.seeds[index]
        mode = self.args.mode
        original = {item['uid']: item for item in before['items']}
        items = {item['uid']: item for item in final['items']}
        check(len(items) == len(final['items']) and set(original) <= set(items), 'FINAL_UID_MISSING_OR_DUPLICATE')
        for uid, item in original.items():
            expected = dict(item)
            if mode == 'process' and uid == self.process_uid:
                expected['contaminated'] = False
            check(items[uid] == expected, 'FINAL_ITEM_CHANGED')
        added = [item for uid, item in items.items() if uid not in original]
        expected_added = self.claims[index] if mode == 'stock-race' else 0
        check(len(added) == expected_added, 'FINAL_ADDED_UID_COUNT')
        check(all(item['template'] == 'Water' and item['quantity'] == 1 and item['water_ml'] == 1000
            and item['contaminated'] is True and item['slot'] == 'Storage'
            and item['parent_uid'] == '00000000-0000-0000-0000-000000000000'
            and item['h'] == 100 and item['m'] == 100 for item in added), 'FINAL_STOCK_ITEM_FIELDS')
        check(all(final[key] == before[key] for key in ('money', 'ammunition', 'loaded_ammo', 'hands_uid')),
              'FINAL_MONEY_AMMO_HANDS_CHANGED')
        check(final['water_ml']-before['water_ml'] == expected_added*1000
            and final['weight_grams']-before['weight_grams'] == expected_added*1100, 'FINAL_VOLUME_OR_WEIGHT')
        expected_skills = dict(before['skills'])
        if mode == 'process':
            expected_skills['general'] += 5
            expected_skills['crafting'] += 5
        check(final['skills'] == expected_skills, 'FINAL_XP')
        check(final['public_id'] == before['public_id'] and final['life'] == 'Conscious'
            and final['body_health'] == before['body_health'] and final['bleeding'] == before['bleeding']
            and final['blood_ml'] == before['blood_ml'] and final['fractures'] == before['fractures']
            and final['diseases'] == before['diseases'] and final['sleeping'] is False
            and final['craft'] is None, 'FINAL_HEALING_OR_VITALS_CHANGED')
        if mode == 'sleep-wake' and index == 1:
            check(final['fatigue'] < before['fatigue'] - 2, 'DURABLE_SLEEP_FATIGUE')
        return {'exact_original_uids_and_expected_fields': True, 'added_water_uids': expected_added,
            'inventory_money_ammo_weight_xp_conserved': True, 'body_hp_blood_not_refilled': True,
            'item_uids_sha256': hashlib.sha256('\n'.join(sorted(items)).encode()).hexdigest()}

    async def cleanup(self):
        for index, client in enumerate(self.clients):
            if client.proc and client.proc.returncode is None:
                self.phase(index, 'hold')
        answers = await asyncio.wait_for(asyncio.gather(*(client.stop() for client in self.clients),
            return_exceptions=True), min(40, max(.1, self.deadline-time.monotonic())))
        self.result['clients'] = self.client_evidence()
        for client, answer in zip(self.clients, answers):
            check(not isinstance(answer, BaseException) and client.proc and client.proc.returncode == 0
                and client.metrics['errors'] == 0 and client.metrics.get('lease_cleanup_confirmed') is True
                and client.metrics.get('boundary_cleanup_fallback') is False
                and not client.metrics.get('cleanup_error') and not client.metrics.get('logout_error'), 'CLIENT_CLEANUP_UNCONFIRMED')

    def client_evidence(self):
        return [{key: client.metrics.get(key) for key in ('samples', 'errors', 'pongs', 'lease_cleanup_confirmed',
            'boundary_cleanup_fallback', 'boundary_terminate_attempts', 'boundary_kill_attempts')}
            | {'exit_code': client.proc.returncode if client.proc else None} for client in self.clients]

    async def run(self):
        for sig in (signal.SIGINT, signal.SIGTERM):
            asyncio.get_running_loop().add_signal_handler(sig, self.interrupted.set)
        try:
            async with asyncio.timeout(240):
                await self.setup()
                await self.route()
        except Exception as error:
            value = str(error)
            self.result['failure'] = value if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]+', value) else type(error).__name__
            safe=('connected','projection_ready','peer_ready','phase','phase_status','sequence','phase_step','denial_code','life','chest_health','fatigue','sleeping','action_ends','action_duration','requested_at_server_time','server_time')
            self.result['failure_projection']=[{k:self.row(i).get(k) for k in safe} for i in range(len(self.clients))]
        try:
            await self.cleanup()
        except Exception:
            self.result['not_verified'].append('native_cleanup_unconfirmed')
            for client in self.clients:
                if client.proc and client.proc.returncode is None:
                    client.metrics['boundary_cleanup_fallback'] = True
                    client.metrics['boundary_terminate_attempts'] = client.metrics.get('boundary_terminate_attempts', 0) + 1
                    client.proc.terminate()
                    try:
                        await asyncio.wait_for(client.proc.wait(), 3)
                    except TimeoutError:
                        client.metrics['boundary_kill_attempts'] = client.metrics.get('boundary_kill_attempts', 0) + 1
                        client.proc.kill()
                        try:
                            await asyncio.wait_for(client.proc.wait(), 3)
                        except TimeoutError:
                            self.result['not_verified'].append('own_client_still_running')
        self.result['clients'] = self.client_evidence()
        finals = []
        for index, account in enumerate(self.args.accounts):
            try:
                report = await self.fixture('inspect', account)
                check(not self.result['failure'], 'ROUTE_FAILED_READBACK_DIAGNOSTIC_ONLY')
                finals.append(self.verify_final(index, report['snapshot']))
            except Exception:
                self.result['not_verified'].append('durable_conservation_unconfirmed_' + str(index))
        if len(finals) == len(self.seeds) == len(self.clients) and finals:
            self.result['verified']['durable_conservation'] = finals
        self.result['elapsed_seconds'] = round(time.monotonic()-self.started, 3)
        self.result['passed'] = bool(self.result['verified'].get('durable_conservation')) and not (
            self.result['failure'] or self.result['not_verified'] or self.interrupted.is_set())
        gameplay.write_json(self.private / 'summary.json', self.result)
        public = {key: self.result[key] for key in ('purpose', 'profile', 'mode', 'synthetic_initial_state',
            'fixture_gameplay_progress', 'verified', 'failure', 'not_verified', 'elapsed_seconds', 'passed')}
        public['clients'] = self.result.get('clients', [])
        gameplay.write_json(self.private / 'public-summary.json', public)
        print('S2 boundary private evidence: ' + str(self.private / 'summary.json'))
        print('S2 boundary sanitized evidence: ' + str(self.private / 'public-summary.json'))
        return 0 if self.result['passed'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--mode', required=True, choices=('materials', 'overweight', 'stock-race', 'sleep-wake', 'process'))
    parser.add_argument('--client', required=True)
    parser.add_argument('--fixture-dll', type=Path, required=True)
    parser.add_argument('--window', action='store_true')
    args = parser.parse_args()
    binary = Path(args.client)
    if not binary.is_absolute() or binary.is_symlink() or not binary.is_file() or not os.access(binary, os.X_OK):
        parser.error('Нужен полный путь к готовому native executable')
    if not args.fixture_dll.is_absolute() or args.fixture_dll.is_symlink() or not args.fixture_dll.is_file():
        parser.error('Нужен полный путь к отдельно собранному ScenarioFixture.dll')
    return asyncio.run(Run(args).run())


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except (OSError, RuntimeError, ValueError, KeyError):
        print('S2 boundary: ошибка изолированной конфигурации/инструмента', file=sys.stderr)
        raise SystemExit(1)
