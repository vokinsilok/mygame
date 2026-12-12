#!/usr/bin/env python3
"""Ограниченные native T2 пробы. Только существующие synthetic accounts; сервисами управляет координатор."""
import argparse
import asyncio
import importlib.util
import json
import os
from pathlib import Path
import re
import secrets
import signal
import time
import urllib.error
import urllib.parse

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('s2_load_clients', Path(__file__).with_name('load-clients.py'))
load = importlib.util.module_from_spec(spec)
spec.loader.exec_module(load)


def write_private(path, value):
    path = Path(path)
    temporary = path.with_name('.' + path.name + '.' + secrets.token_hex(6))
    fd = os.open(temporary, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    try:
        with os.fdopen(fd, 'w') as stream:
            json.dump(value, stream, ensure_ascii=False)
            stream.write('\n')
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


class ProbeClient(load.Client):
    def __init__(self, args, index, private, hold=False, drop=False):
        super().__init__(args, index, private)
        self.hold, self.drop = hold, drop
        self.control = private / ('comms-control-' + secrets.token_hex(8) + '.json')
        self.latest = {}
        self.sample_time = 0
        self.connected_once = False
        self.disconnected_at = None
        self.expect_disconnect = False

    async def start(self):
        # Тот же normal login/ticket/IPC pattern, без accounts endpoint и без игрового synthetic driver.
        record = load.read_credentials(self.private, self.index)
        self.token = (await self.http('login', {'login': record['login'], 'password': record['password']}))['access_token']
        self.set_control('hold_ack' if self.hold else 'observe')
        env = {k: v for k, v in os.environ.items() if not (k.startswith('DEVGAME_') and any(x in k for x in ('KEY', 'DB', 'DATABASE', 'TOKEN')))}
        env['DEVGAME_SYNTHETIC_TEST'] = '1'
        command = [self.args.client, '--s1-client', '--s2-comms-probe', '--s2-comms-control', str(self.control), '-batchmode', '-nographics', '-logFile', '-']
        if self.hold:
            command.append('--s2-comms-allow-ack-hold')
        if self.drop:
            command.append('--s2-comms-drop-first-confirm')
        self.proc = await asyncio.create_subprocess_exec(*command, stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL, env=env, cwd=str(Path(self.args.client).parent), limit=1024 * 1024)
        await self.send(kind='bootstrap', common_url=self.args.common)
        self.reader = asyncio.create_task(self.read())

    def set_control(self, command, recipient=None):
        value = {'command': command, 'marker': self.args.marker}
        if recipient is not None:
            value['recipient_public_id'] = recipient
        write_private(self.control, value)

    async def read(self):
        while line := await self.proc.stdout.readline():
            if len(line) > 16384:
                continue
            text = line.decode(errors='replace').strip()
            try:
                if 'S2COMMS ' in text:
                    sample = json.loads(text.split('S2COMMS ', 1)[1])
                    if not isinstance(sample, dict):
                        raise ValueError('PROBE_SAMPLE')
                    self.latest, self.sample_time = sample, time.monotonic()
                    self.metrics['samples'] += 1
                    if sample.get('connected') is True:
                        self.connected_once = True
                    elif self.connected_once and self.disconnected_at is None:
                        self.disconnected_at = time.monotonic()
                    continue
                if not text.startswith('{'):
                    if any(code in text for code in ('Exception:', 'S1_BOOTSTRAP_FAILED', 'S2_SIMULATION_FAILED')):
                        self.metrics['errors'] += 1
                    continue
                packet = json.loads(text)
                if packet.get('nonce') != self.nonce:
                    continue
                kind = packet.get('kind')
                if kind == 'ping':
                    await self.send(kind='pong')
                elif kind == 'pong':
                    self.metrics['pongs'] += 1
                    self.last_pong = time.monotonic()
                elif kind == 'catalog':
                    await self.send(kind='catalog', servers=(await self.http('catalog'))['servers'])
                elif kind == 'select' and not self.stopping:
                    servers = (await self.http('catalog'))['servers']
                    server = next(s for s in servers if s['server_id'] == packet['server_id'])
                    if server['profile_version'] != 's2.0.2-dev' or server['protocol_version'] != 's1-v1' or server['host'] not in ('localhost', '127.0.0.1', '::1'):
                        raise ValueError('PROFILE_OR_WORLD')
                    if self.lease:
                        raise ValueError('SESSION_ALREADY_ISSUED')
                    self.lease = await self.http('sessions/issue', {'server_id': server['server_id']})
                    await self.send(kind='admission', **{k: self.lease[k] for k in ('account_id', 'server_id', 'session_id', 'generation', 'expires_at', 'ticket')}, **{k: server[k] for k in ('host', 'port', 'profile_version')})
            except asyncio.CancelledError:
                raise
            except Exception:
                self.metrics['errors'] += 1
                if not self.stopping:
                    try:
                        await self.send(kind='error', error='HARNESS_REQUEST_FAILED')
                    except (BrokenPipeError, ConnectionResetError):
                        pass

    async def finish(self):
        if not self.stopping:
            await super().stop()
        self.control.unlink(missing_ok=True)

    def counters(self):
        return self.latest.get('counters') or {}


class Run:
    def __init__(self, args):
        self.args = args
        self.private = load.private_directory(args.private, True)
        self.clients = []
        self.events = {}
        self.interrupted = asyncio.Event()
        self.phase_number = 0
        self.started = time.monotonic()
        self.deadline = self.started + args.timeout

    def check(self, condition, code):
        if not condition:
            raise ValueError(code)

    def guard_clients(self):
        now = time.monotonic()
        for client in self.clients:
            if client.stopping:
                continue
            self.check(client.proc is not None and client.proc.returncode is None, 'native_process_exited')
            self.check(client.metrics['errors'] == 0, 'client_errors')
            self.check(not hasattr(client, 'reader') or not client.reader.done(), 'native_reader_stopped')
            if client.sample_time:
                self.check(now - client.sample_time <= 1.5, 'native_samples_stale')
            if client.connected_once and not client.expect_disconnect:
                self.check(client.latest.get('connected') is True and client.disconnected_at is None, 'native_disconnected_unexpectedly')

    async def client(self, index, hold=False, drop=False):
        client = ProbeClient(self.args, index, self.private, hold, drop)
        self.clients.append(client)
        await client.start()
        await self.wait(lambda: client.latest.get('ready') is True and client.latest.get('connected') is True, 45, 'native_admission')
        self.check(re.fullmatch(r'DG-[0-9a-f]{32}', client.latest.get('owner_public_id', '')), 'owner_identity')
        self.check(client.latest.get('life') == 0 and client.latest.get('bleeding') == 0, 'requires_existing_conscious_nonbleeding_character')
        return client

    async def wait(self, predicate, seconds, code):
        end = min(self.deadline, time.monotonic() + seconds)
        while time.monotonic() < end and not self.interrupted.is_set():
            self.guard_clients()
            if predicate():
                return
            for client in self.clients:
                if client.proc and client.proc.returncode is None and not client.stopping:
                    try:
                        await client.send(kind='ping')
                    except (BrokenPipeError, ConnectionResetError):
                        pass
            await asyncio.sleep(.2)
        raise ValueError('interrupted' if self.interrupted.is_set() else code)

    async def observe(self, seconds, condition=None, code='observation_condition_failed'):
        until = time.monotonic() + seconds
        def observed():
            if condition is not None:
                self.check(condition(), code)
            active = [client for client in self.clients if not client.stopping]
            # Нужен actual sample после конца окна, а не старый snapshot + истёкший таймер.
            return time.monotonic() >= until and all(client.sample_time >= until for client in active)
        await self.wait(observed, seconds + 2, 'observation_timeout')

    async def phase(self, name):
        # Остановка/запуск чужих процессов запрещены этому helper; только явный root handshake.
        self.check(self.args.phases is not None, 'phase_directory_required')
        directory = load.private_directory(self.args.phases, True)
        self.phase_number += 1
        nonce = secrets.token_hex(16)
        request = directory / 'request.json'
        response = directory / 'response.json'
        response.unlink(missing_ok=True)
        write_private(request, {'phase': name, 'nonce': nonce, 'number': self.phase_number})
        print(json.dumps({'phase_ready': name, 'number': self.phase_number}), flush=True)
        def completed():
            if not response.exists():
                return False
            if response.is_symlink() or response.stat().st_size > 1024:
                raise ValueError('phase_response_rejected')
            try:
                answer = json.loads(response.read_text())
                return answer == {'phase': name, 'nonce': nonce, 'completed': True}
            except (json.JSONDecodeError, OSError):
                return False
        await self.wait(completed, 90, 'root_phase_timeout_' + name)
        self.events[name + '_acknowledged'] = True

    async def login_again(self, client):
        record = load.read_credentials(self.private, client.index)
        return (await asyncio.to_thread(load.api, self.args.common, 'login', None, {'login': record['login'], 'password': record['password']}))['access_token']

    async def pm(self):
        recipient = await self.client(self.args.recipient_index)
        identity = recipient.latest['owner_public_id']
        await recipient.finish()
        self.check(recipient.metrics.get('lease_cleanup_confirmed'), 'recipient_cleanup')
        sender = await self.client(self.args.sender_index)
        self.check(sender.latest['owner_public_id'] != identity, 'distinct_accounts_required')
        sender.set_control('send_private', identity)
        await self.wait(lambda: sender.latest.get('stored_notices') == 1, 12, 'offline_pm_not_confirmed')
        self.check(sender.latest.get('send_attempts') == 1 and sender.latest.get('refused_notices') == 0, 'offline_pm_send')
        self.events['offline_pm_durable_notice'] = True
        await sender.finish()
        if self.args.restart:
            await self.phase('world-restart')
        recipient = await self.client(self.args.recipient_index, hold=True, drop=True)
        self.check(recipient.latest['owner_public_id'] == identity, 'recipient_changed')
        await self.wait(lambda: recipient.latest.get('matching_private') == 1 and recipient.counters().get('pending_acks') == 1 and recipient.counters().get('acks_held', 0) > 0, 12, 'offline_pm_delivery_not_observed')
        await self.observe(2.5, lambda: recipient.latest.get('matching_private') == 1 and recipient.counters().get('acks_sent') == 0 and recipient.counters().get('pending_acks') == 1, 'ack_hold_window_failed')
        self.check(recipient.counters().get('acks_sent') == 0 and recipient.latest.get('matching_private') == 1, 'ack_hold_failed')
        self.events['delivery_before_ack'] = True
        recipient.set_control('release_ack')
        await self.wait(lambda: recipient.counters().get('acks_sent', 0) >= 2 and recipient.counters().get('confirms_dropped') == 1 and recipient.counters().get('confirms_accepted', 0) >= 1 and recipient.counters().get('pending_acks') == 0, 12, 'ack_retry_confirm_not_observed')
        self.check(recipient.latest.get('matching_private') == 1, 'same_process_display_duplicate')
        self.events.update(ack_retry_confirmed=True, same_process_single_display=True)
        self.events['pm_counters'] = {k: int(v) for k, v in recipient.counters().items() if isinstance(v, int) and not isinstance(v, bool) and 0 <= v <= 1000000}
        await recipient.finish()
        recipient = await self.client(self.args.recipient_index)
        await self.observe(3, lambda: recipient.latest.get('matching_private') == 0 and recipient.counters().get('deliveries') == 0, 'acked_pm_redelivered_after_reconnect')
        self.check(recipient.latest.get('matching_private') == 0 and recipient.counters().get('deliveries') == 0, 'acked_pm_redelivered_after_reconnect')
        self.events['reconnect_without_redelivery'] = True

    async def session(self):
        first = await self.client(self.args.sender_index)
        identity = first.latest['owner_public_id']
        token = await self.login_again(first)
        try:
            before = await first.http('sessions/current')
            await asyncio.to_thread(load.api, self.args.common, 'snapshots', token)
            current = await first.http('sessions/current')
            self.guard_clients()
            self.check(current == before and first.latest.get('connected'), 'second_login_replaced_control')
            try:
                await asyncio.to_thread(load.api, self.args.common, 'sessions/issue', token, {'server_id': first.lease['server_id']})
                raise ValueError('second_session_accepted')
            except urllib.error.HTTPError as error:
                self.check(error.code == 409 and json.loads(error.read(1024)).get('error') == 'SESSION_ACTIVE', 'wrong_session_rejection')
            self.events.update(second_login_preserved_session=True, simultaneous_issue_denied=True)
            first.expect_disconnect = True
            await asyncio.to_thread(load.api, self.args.common, 'sessions/revoke', token, {k: first.lease[k] for k in ('session_id', 'generation')})
            await self.wait(lambda: first.disconnected_at is not None, 36, 'revoked_native_still_connected')
            generation = first.lease['generation']
            await first.finish()
            self.check(first.metrics.get('lease_cleanup_confirmed'), 'old_lease_not_stopped')
            replacement = await self.client(self.args.sender_index)
            self.check(replacement.latest['owner_public_id'] == identity and replacement.lease['generation'] > generation, 'replacement_identity_or_generation')
            self.events.update(old_disconnected_before_new_admission=True, replacement_same_character=True)
        finally:
            await asyncio.to_thread(load.api, self.args.common, 'logout', token, {})

    async def common_unavailable(self):
        first = await self.client(self.args.sender_index)
        before = dict(first.latest)
        await self.phase('common-stop')
        began = time.monotonic()
        self.check(first.disconnected_at is None, 'outage_ack_too_late_for_grace_observation')
        try:
            await asyncio.to_thread(load.api, self.args.common, 'sessions/current', first.token)
            raise ValueError('common_still_available')
        except (urllib.error.URLError, TimeoutError):
            pass
        self.guard_clients()
        self.events['common_unavailable_observed'] = True
        self.check(first.latest.get('connected') is True, 'outage_has_no_live_grace')
        self.events['live_grace_after_common_failure'] = True
        first.expect_disconnect = True
        await self.wait(lambda: first.disconnected_at is not None, 36, 'lease_control_not_stopped')
        self.events['disconnect_after_outage_seconds'] = round(first.disconnected_at - began, 3)
        self.check(first.metrics['pongs'] >= 3, 'launcher_heartbeat_not_alive')
        await self.phase('common-start')
        await first.finish()
        replacement = await self.client(self.args.sender_index)
        self.events.update(same_character=replacement.latest['owner_public_id'] == before['owner_public_id'], inventory_preserved=replacement.latest['inventory_digest'] == before['inventory_digest'], money_preserved=replacement.latest['money'] == before['money'], ammunition_preserved=replacement.latest['ammo'] == before['ammo'])
        self.check(all(self.events[k] for k in ('same_character', 'inventory_preserved', 'money_preserved', 'ammunition_preserved')), 'reconnect_assets_changed')

    async def owner_snapshot(self):
        client = await self.client(self.args.sender_index)
        token = await self.login_again(client)
        try:
            await self.observe(6)
            copies = (await asyncio.to_thread(load.api, self.args.common, 'snapshots', token))['snapshots']
            before = next((s for s in copies if s['server_id'] == client.lease['server_id']), None)
            self.check(before is not None and before['revision'] > 0 and before['captured_at'], 'owner_snapshot_missing')
            await client.finish()
            await self.phase('world-stop')
            await self.observe(16)
            catalog = (await asyncio.to_thread(load.api, self.args.common, 'catalog', token))['servers']
            server = next(s for s in catalog if s['server_id'] == before['server_id'])
            self.check(server['available'] is False and server['availability_status'] == 'offline', 'offline_marker_missing')
            copies = (await asyncio.to_thread(load.api, self.args.common, 'snapshots', token))['snapshots']
            after = next(s for s in copies if s['server_id'] == before['server_id'])
            self.check(after['character_id'] == before['character_id'] and after['account_id'] == before['account_id'] and after['revision'] >= before['revision'] and after['captured_at'], 'owner_snapshot_lost_or_older')
            allowed = {'health', 'money', 'ammunition', 'quest', 'rifle_id', 'detector_id', 'artifact_id', 'view_version', 'life_state', 'hunger', 'thirst', 'stamina', 'blood_ml', 'equipped_hands_template', 'carried_weight_kg', 'level', 'stash_taken'}
            self.check(set(after['view']) <= allowed, 'snapshot_allowlist')
            self.events.update(second_login_read_snapshot=True, offline_world_marker=True, dated_own_snapshot_retained=True, snapshot_revision_monotonic=True, snapshot_view_allowlisted=True)
            await self.phase('world-start')
        finally:
            await asyncio.to_thread(load.api, self.args.common, 'logout', token, {})

    async def execute(self):
        failure = None
        for sig in (signal.SIGTERM, signal.SIGINT):
            asyncio.get_running_loop().add_signal_handler(sig, self.interrupted.set)
        try:
            # Чужие живые peers не участвуют в fault-пакете.
            record = load.read_credentials(self.private, self.args.sender_index)
            token = (await asyncio.to_thread(load.api, self.args.common, 'login', None, {'login': record['login'], 'password': record['password']}))['access_token']
            try:
                catalog = (await asyncio.to_thread(load.api, self.args.common, 'catalog', token))['servers']
                self.check(len(catalog) == 1 and catalog[0]['available'] is True and catalog[0].get('online') == 0, 'requires_isolated_online_default_world')
            finally:
                await asyncio.to_thread(load.api, self.args.common, 'logout', token, {})
            await getattr(self, self.args.mode.replace('-', '_'))()
        except ValueError as error:
            failure = str(error) if re.fullmatch(r'[A-Za-z0-9_-]{1,100}', str(error)) else 'invalid_observation'
        except Exception:
            failure = 'harness_or_service_failure'
        finally:
            cleanup_results = await asyncio.gather(*(client.finish() for client in self.clients), return_exceptions=True)
        cleanup = all(client.metrics.get('lease_cleanup_confirmed') is True for client in self.clients)
        if failure is None and any(isinstance(result, BaseException) for result in cleanup_results):
            failure = 'cleanup_failed'
        if not cleanup and failure is None:
            failure = 'cleanup_not_confirmed'
        if failure is None and (not self.clients or any(client.proc is None or client.proc.returncode != 0 for client in self.clients)):
            failure = 'native_exit_not_successful'
        if failure is None and any(client.metrics['errors'] for client in self.clients):
            failure = 'client_errors'
        if failure is None and self.interrupted.is_set():
            failure = 'interrupted'
        # Никаких строк PM, credentials, account/public/item/message/session ID или inventory digest.
        summary = {'profile': 's2.0.2-dev', 'test_only': True, 'mode': self.args.mode, 'elapsed_seconds': round(time.monotonic() - self.started, 3), 'passed': failure is None, 'failure': failure, 'observed': self.events, 'clients': [{'samples': c.metrics['samples'], 'pongs': c.metrics['pongs'], 'errors': c.metrics['errors'], 'exit_code': c.proc.returncode if c.proc else None, 'lease_cleanup_confirmed': c.metrics.get('lease_cleanup_confirmed') is True} for c in self.clients], 'not_verified': ['real_voice_devices', 'Windows_runtime', 'second_physical_computer', 'full_T2']}
        write_private(Path(self.args.summary), summary)
        print(json.dumps({'mode': self.args.mode, 'passed': summary['passed'], 'failure': summary['failure']}), flush=True)
        return 0 if summary['passed'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--mode', choices=['pm', 'session', 'common-unavailable', 'owner-snapshot'], required=True)
    parser.add_argument('--client', required=True)
    parser.add_argument('--private', required=True)
    parser.add_argument('--common', default='http://127.0.0.1:5080')
    parser.add_argument('--summary', required=True)
    parser.add_argument('--sender-index', type=int, default=0)
    parser.add_argument('--recipient-index', type=int, default=1)
    parser.add_argument('--timeout', type=int, default=300)
    parser.add_argument('--phases', help='Уже созданный закрытый каталог0700 для root handshake')
    parser.add_argument('--restart', action='store_true', help='pm: запросить root world-restart между offline storage и delivery')
    args = parser.parse_args()
    parsed = urllib.parse.urlsplit(args.common)
    if parsed.scheme != 'http' or parsed.hostname not in ('127.0.0.1', 'localhost', '::1') or parsed.path or parsed.query or parsed.fragment or parsed.username:
        parser.error('common должен быть локальным HTTP origin')
    if not 120 <= args.timeout <= 600 or not 0 <= args.sender_index < 10 or not 0 <= args.recipient_index < 10:
        parser.error('timeout120..600, indices0..9')
    if args.mode == 'pm' and args.sender_index == args.recipient_index:
        parser.error('pm требует два разных существующих аккаунта')
    if (args.mode in ('common-unavailable', 'owner-snapshot') or args.restart) and not args.phases:
        parser.error('для остановки/restart необходим --phases')
    if args.restart and args.mode != 'pm':
        parser.error('--restart используется только в pm')
    args.marker = 'S2QA-' + secrets.token_hex(16)
    return asyncio.run(Run(args).execute())


if __name__ == '__main__':
    raise SystemExit(main())
