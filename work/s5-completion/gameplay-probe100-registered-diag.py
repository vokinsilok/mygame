#!/usr/bin/env python3
"""Ограниченный native S4 route: private IPC, реальные owner intents, без fixture/state writes."""
import argparse
import asyncio
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import secrets
import signal as process_signal
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.request
import uuid

sys.dont_write_bytecode = True
def repository_root():
    # Works from tools/s4, from this isolated proposal, and through an absolute invocation.
    for candidate in Path(__file__).resolve().parents:
        if ((candidate / 'CURRENT.md').is_file()
                and (candidate / 'tools/s3/isolated-world.py').is_file()
                and (candidate / 'apps/unity/DevGame').is_dir()):
            return candidate
    raise ValueError('PROJECT_ROOT_NOT_FOUND')

ROOT = repository_root()
PURPOSE = 'devgame-s3-qa-v1'
PROFILE = 's5.0.0-dev'
NETWORK_PROTOCOL = 209
WORLD_PORT = 8077
COMMON = 'http://127.0.0.1:5380'
LIMIT = 600 * 1024
spec = importlib.util.spec_from_file_location('s3_qa_isolation', ROOT / 'tools/s3/isolated-world.py')
isolated = importlib.util.module_from_spec(spec)
spec.loader.exec_module(isolated)


def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError('DUPLICATE_JSON_KEY')
        result[key] = value
    return result


def read_private(path, maximum=LIMIT):
    path = Path(os.path.abspath(path))
    if any(item.is_symlink() for item in (path, *path.parents)):
        raise ValueError('PRIVATE_SYMLINK_REJECTED')
    descriptor = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    # Atomic status/step replacement can unlink an already opened immutable inode.
    ipc_snapshot = path.name == 'status.json' or re.fullmatch(r'step-[0-9]{4}\.json', path.name) is not None
    with os.fdopen(descriptor, 'rb') as stream:
        info = os.fstat(stream.fileno())
        if (not stat.S_ISREG(info.st_mode) or stat.S_IMODE(info.st_mode) != 0o600
                or info.st_uid != os.getuid() or info.st_nlink > 1 or (info.st_nlink == 0 and not ipc_snapshot) or not 2 <= info.st_size <= maximum):
            raise ValueError('PRIVATE_FILE_REJECTED')
        raw = stream.read(maximum + 1)
    if len(raw) > maximum:
        raise ValueError('PRIVATE_PACKET_TOO_LARGE')
    return json.loads(raw, object_pairs_hook=unique, parse_constant=lambda _: invalid('NONFINITE_JSON'))


def load_s4(name):
    directory = isolated.run_path(name)
    for path in (isolated.BASE, directory, directory / 'private'):
        isolated.private_directory(path)
    values = read_private(isolated.config_path(name), 16384)
    run_id = values.get('run_id', '')
    if (values.get('purpose') != PURPOSE or values.get('root') != str(ROOT)
            or values.get('run') != name or not re.fullmatch(r'[0-9a-f]{32}', run_id)
            or values.get('common_database') != 's3qa_' + run_id + '_common'
            or values.get('world_database') != 's3qa_' + run_id + '_world'
            or type(values.get('common_port')) is not int or values.get('common_port') != 5380
            or type(values.get('world_port')) is not int or values.get('world_port') != 8077
            or type(values.get('port')) is not int or values.get('port') != 55432 or values.get('ready') is not True):
        raise RuntimeError('QA namespace не подтверждён либо создание не закончено')
    for key in ('server', 'foreign_server'):
        value = str(uuid.UUID(values[key]))
        if value != values[key] or value == isolated.DEFAULT_SERVER or uuid.UUID(value).int == 0:
            raise RuntimeError('QA serverId недопустим')
    if values['server'] == values['foreign_server']:
        raise RuntimeError('Foreign serverId должен отличаться')
    for key in ('common', 'world', 'key'):
        if not isinstance(values.get(key), str) or not re.fullmatch(r'[A-Za-z0-9_-]{40,80}', values[key]):
            raise RuntimeError('Неверный приватный QA secret')
    if values.get('owner_account') and str(uuid.UUID(values['owner_account'])) != values['owner_account']:
        raise RuntimeError('Неверный QA owner bootstrap')
    if type(values.get('sustain_supplies', False)) is not bool:
        raise RuntimeError('Неверный QA профиль запасов')
    if values.get('initial_profile', 'baseline') not in ('baseline', 'calendar-offline-v1'):
        raise RuntimeError('S3_QA_INITIAL_PROFILE_REJECTED')
    if values.get('initial_profile') == 'calendar-offline-v1' and (name not in ('t3-calendar-r1', 't3-calendar-r2') or values.get('sustain_supplies')):
        raise RuntimeError('S3_QA_CALENDAR_NEW_RUN_ONLY')
    return values


def invalid(code):
    raise ValueError(code)


def write_private(path, value):
    isolated.private_directory(path.parent)
    encoded = (json.dumps(value, ensure_ascii=False, allow_nan=False, separators=(',', ':')) + '\n').encode()
    if len(encoded) > LIMIT:
        raise ValueError('PRIVATE_PACKET_TOO_LARGE')
    if path.exists():
        read_private(path)
    temporary = path.parent / ('.native-' + secrets.token_hex(16))
    descriptor = os.open(temporary, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    try:
        os.fchmod(descriptor, 0o600)
        with os.fdopen(descriptor, 'wb') as stream:
            stream.write(encoded)
        os.replace(temporary, path)
    finally:
        temporary.unlink(missing_ok=True)


def qa_api(path, token=None, body=None):
    if not (path.startswith('/s1/v1/') and '?' not in path and '..' not in path):
        raise ValueError('QA_API_PATH_REJECTED')
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(COMMON + path, headers=headers,
        data=None if body is None else json.dumps(body, allow_nan=False).encode())
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open(request, timeout=5) as response:
        raw = response.read(LIMIT + 1)
        if len(raw) > LIMIT:
            raise ValueError('QA_API_PACKET_TOO_LARGE')
        return json.loads(raw, object_pairs_hook=unique) if raw else None


def owned_common_preflight(values):
    # Auth проверяется раньше диапазона capacity. Такой запрос никогда не пишет heartbeat.
    request = urllib.request.Request(COMMON + '/s1/v1/server/heartbeat',
        data=json.dumps({'server_id': values['server'], 'online': 0, 'capacity': -1,
                         'profile_version': PROFILE, 'protocol_version': 's1-v1'}).encode(),
        headers={'Content-Type': 'application/json', 'X-Server-Key': values['key']})
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        opener.open(request, timeout=5).close()
    except urllib.error.HTTPError as response:
        if response.code == 400 and json.loads(response.read(2048)).get('error') == 'HEARTBEAT_INVALID':
            return
    raise ValueError('OWNED_S3_COMMON_NOT_CONFIRMED')


def redact(value):
    if isinstance(value, list):
        return [redact(item) for item in value]
    if not isinstance(value, dict):
        return value
    output = {}
    for key, item in value.items():
        normalized = key.replace('_', '').replace('-', '').lower()
        if (normalized in {'account', 'accountid', 'ticket', 'password', 'key', 'accesstoken',
                           'refreshtoken', 'authorization', 'connectionstring', 'credentials'}
                or normalized.startswith(('session', 'devgame'))):
            continue
        output[key] = redact(item)
    return output


def select_path(value, path):
    for part in path.split('.'):
        if isinstance(value, dict) and part in value:
            value = value[part]
        elif isinstance(value, list) and part.isdigit() and int(part) < len(value):
            value = value[int(part)]
        else:
            raise ValueError('ROUTE_REFERENCE_MISSING')
    return value


def resolve(value, results):
    if isinstance(value, dict):
        if set(value) == {'$ref'} and isinstance(value['$ref'], str):
            return select_path(results, value['$ref'])
        return {key: resolve(item, results) for key, item in value.items()}
    if isinstance(value, list):
        return [resolve(item, results) for item in value]
    return value


def expectations(sample, step):
    kind = step['kind']
    success = {'request': 'response_received', 'snapshot': 'snapshot_ready', 'move': 'movement_arrived',
               'wait': 'wait_complete', 'manual': 'manual_window_complete', 'arrival': 'arrival_complete', 'menu': 'presentation_hook_invoked',
               'capture': 'capture_written', 'vehicle-input': 'vehicle_input_completed', 'vehicle-stop': 'vehicle_input_stopped', 'stop': 'vehicle_input_stopped', 'fire': 'fire_commit_observed', 'weapon-action': 'weapon_action_confirmed', 'item-action': 'item_action_confirmed', 'ui-button': 'ui_action_confirmed' if step.get('expect_ack') is True else 'ui_button_invoked'}[kind]
    if kind == 'item-action' and step.get('action') == 'Melee' and step.get('melee_owner_commit') is not True:
        success = 'melee_intent_submitted'
    if kind == 'weapon-action' and step.get('owner_nv_commit') is True:
        success = 'weapon_action_owner_rejected' if step.get('expect_result', 1) == 2 else 'weapon_action_owner_confirmed'
    elif kind == 'weapon-action':
        success = 'weapon_action_ack_lost' if step.get('allow_ack_lost') is True else 'weapon_action_rejected' if step.get('expect_result', 1) == 2 else 'weapon_action_confirmed'
    if kind == 'weapon-action' and step.get('observe_pending') is True:
        success = 'weapon_action_pending_observed'
    if kind == 'item-action' and step.get('action') == 'Wake' and sample.get('status') in {'wake_observed', 'wake_already_awake'}:
        success = sample['status']
    if kind == 'item-action' and step.get('action') == 'Sleep' and sample.get('status') in {'sleep_observed', 'sleep_already_asleep'}:
        success = sample['status']
    if sample.get('status') != success:
        if not (step.get('allow_error') is True and sample.get('status') in {'response_error', 'item_action_rejected'}):
            raise ValueError('STEP_RESULT_' + str(sample.get('status', 'MISSING')).upper())
    if kind == 'capture' and sample.get('capture', {}).get('actual_screen_readback') is not True:
        raise ValueError('ACTUAL_FRAME_NOT_OBSERVED')
    for path, expected in step.get('expect', {}).items():
        try:
            actual = select_path(sample, path)
        except ValueError:
            if expected == {'$exists': False}:
                continue
            raise ValueError('EXPECT_PATH_MISSING') from None
        if isinstance(expected, dict) and set(expected) == {'$exists'}:
            if expected['$exists'] is not True:
                raise ValueError('EXPECT_UNEXPECTED_PATH')
        elif isinstance(expected, dict) and len(expected) == 1 and next(iter(expected)) in ('$gte', '$lte'):
            operator, bound = next(iter(expected.items()))
            if type(actual) not in (int, float) or type(bound) not in (int, float) or not math.isfinite(actual):
                raise ValueError('EXPECT_NUMERIC_TYPE')
            if (operator == '$gte' and actual < bound) or (operator == '$lte' and actual > bound):
                raise ValueError('EXPECT_NUMERIC_BOUND')
        elif actual != expected or type(actual) != type(expected):
            raise ValueError('EXPECT_MISMATCH')


class NativeClient:
    def __init__(self, args, values, directory, credential, account):
        self.args, self.values, self.directory = args, values, directory
        self.credential, self.account = credential, account
        self.proc = self.reader = self.token = self.lease = None
        self.nonce = secrets.token_hex(32)
        self.error = None
        self.stopping = False
        self.last_pong = time.monotonic()
        self.native_started = None
        self.first_native_ipc = False
        self.next_ping = 0
        self.metrics = {'pongs': 0, 'lease_cleanup_confirmed': False, 'native_exit_code': None}
        self.registered_mac = False
        self.mac_scan_after = 0

    async def http(self, path, body=None):
        return await asyncio.to_thread(qa_api, '/s1/v1/' + path, self.token, body)

    def server(self, catalog):
        servers = catalog.get('servers', [])
        if len(servers) != 1:
            raise ValueError('QA_CATALOG_NOT_ISOLATED')
        item = servers[0]
        if (item.get('server_id') != self.values['server'] or item.get('host') != '127.0.0.1'
                or item.get('port') != WORLD_PORT or item.get('profile_version') != PROFILE
                or item.get('protocol_version') != 's1-v1' or item.get('available') is not True):
            raise ValueError('QA_CATALOG_IDENTITY_MISMATCH')
        return item

    async def send(self, **packet):
        raw = (json.dumps(dict(packet, nonce=self.nonce), allow_nan=False) + '\n').encode()
        if len(raw) > LIMIT:
            raise ValueError('IPC_PACKET_TOO_LARGE')
        self.proc.stdin.write(raw)
        await self.proc.stdin.drain()

    async def start(self):
        login = await self.http('login', {key: self.credential[key] for key in ('login', 'password')})
        self.token = login['access_token']
        if login.get('account_id') != self.account:
            raise ValueError('QA_LOGIN_IDENTITY_MISMATCH')
        self.server(await self.http('catalog'))
        allowed = {'PATH', 'HOME', 'USER', 'LOGNAME', 'SHELL', 'TMPDIR', 'LANG', 'TERM',
                   'XDG_CACHE_HOME', 'XDG_CONFIG_HOME', 'XDG_DATA_HOME', 'DOTNET_ROOT'}
        env = {key: value for key, value in os.environ.items() if key in allowed or key.startswith('LC_')}
        env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S3_QA_PURPOSE=PURPOSE,
            DEVGAME_S3_QA_SERVER_ID=self.values['server'], DEVGAME_S3_QA_RUN_ID=self.values['run_id'],
            DEVGAME_S3_QA_ACCOUNT_ID=self.account, DEVGAME_S3_QA_PROJECT_ROOT=str(ROOT),
            DEVGAME_S3_QA_STAND=str(isolated.run_path(self.args.run)), DEVGAME_COMMON_URL=COMMON)
        command = [str(self.args.client), '--s1-client', '--s3-gameplay-probe',
                   '--s3-probe-control', str(self.directory / 'control.json'), '--s4-world', '--s4-qa-adapter', '-logFile', '-']
        if getattr(self.args, 'vehicle_input', False):
            command += ['--s4-probe-vehicle-input']
        if getattr(self.args, 'probe_command_limit', None) is not None:
            command += ['--s3-probe-command-limit', str(self.args.probe_command_limit)]
        if getattr(self.args, 'probe_status_interval', None) is not None:
            command += ['--s3-probe-status-interval', str(self.args.probe_status_interval)]
        if getattr(self.args, 'probe_metrics_only', False):
            command += ['--s3-probe-metrics-only']
        if getattr(self.args, 'batch_rendered', False):
            command += ['-batchmode']
        if self.args.headless:
            command += ['-batchmode', '-nographics']
        game_command = command[:]
        self.registered_mac = sys.platform == 'darwin' and not self.args.headless and not getattr(self.args, 'batch_rendered', False)
        if self.registered_mac:
            app = self.args.client.parents[2]
            if app.suffix != '.app':
                raise ValueError('REGISTERED_APP_PATH_REQUIRED')
            command = ['/usr/bin/open', '-W', '-n', '-a', str(app), '--stdin', '/dev/stdin', '--stdout', '/dev/stdout', '--stderr', '/dev/null']
            # Only the existing nonsensitive local QA identity/configuration. Credentials/ticket/nonce stay in private stdio.
            for key, value in env.items():
                if key.startswith('DEVGAME_'):
                    command += ['--env', key + '=' + value]
            command += ['--args'] + game_command[1:]
        self.proc = await asyncio.create_subprocess_exec(*command, stdin=asyncio.subprocess.PIPE,
            stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.PIPE if self.registered_mac else asyncio.subprocess.DEVNULL, env=env,
            cwd=str(self.args.client.parent), limit=LIMIT + 1)
        self.native_started = time.monotonic()
        self.metrics['native_launch'] = {'pid': self.proc.pid, 'argv': game_command,
            'cwd': str(self.args.client.parent),
            'executable_sha256': hashlib.sha256(self.args.client.read_bytes()).hexdigest(),
            'scope': 'game arguments; macOS registered launch uses open wait wrapper; credentials and nonce only private stdio',
            'launch_method': 'macOS registered app with private stdio' if self.registered_mac else 'direct executable',
            'wrapper_pid': self.proc.pid if self.registered_mac else None,
            'qa_environment_names': sorted(k for k in env if k.startswith('DEVGAME_'))}
        self.reader = asyncio.create_task(self.read())
        await self.send(kind='bootstrap', common_url=COMMON)

    async def read(self):
        try:
            while line := await self.proc.stdout.readline():
                if len(line) > LIMIT:
                    raise ValueError('NATIVE_STDOUT_PACKET_TOO_LARGE')
                # В диагностике сохраняются только безопасные категории ошибок, без payload/nonce/credentials.
                if not line.startswith(b'{'):
                    decoded = line.decode('utf-8', errors='replace')
                    codes = re.findall(r'\b(?:S[1-4]_|ANIM73_)[A-Z0-9_]{3,96}\b', decoded)
                    types = re.findall(r'\b(?:InvalidOperation|InvalidData|NullReference|Argument|MissingReference|IOException|NotSupported|TypeLoad|DllNotFound|EntryPointNotFound)Exception\b', decoded)
                    observed = self.metrics.setdefault('native_diagnostic_categories', [])
                    for category in codes + types:
                        if category not in observed and len(observed) < 24:
                            observed.append(category)
                    if any(word in decoded.lower() for word in ('shader', 'animator', 'exception', 'error', 'failed')):
                        safe = re.sub(r'[A-Za-z0-9_+/=.-]{36,}', '[opaque]', decoded.strip())[:500]
                        if not any(word in safe.lower() for word in ('ticket', 'password', 'authorization', 'access_token', 'connectionstring', 'nonce')):
                            observed_lines = self.metrics.setdefault('native_safe_diagnostics', [])
                            if safe not in observed_lines and len(observed_lines) < 12:
                                observed_lines.append(safe)
                    diagnostic=re.fullmatch(rb'S3_PROBE_BOOT_FAILED ([A-Z_]{2,32}) ([A-Za-z_]{3,96})\r?\n?',line)
                    if diagnostic:
                        self.metrics['probe_boot_failure']=diagnostic.group(1).decode()+':'+diagnostic.group(2).decode()
                        self.error='NATIVE_PROBE_BOOT_FAILED'
                    continue
                try:
                    packet = json.loads(line, object_pairs_hook=unique)
                except (ValueError, UnicodeError):
                    continue
                if packet.get('nonce') != self.nonce:
                    continue
                kind = packet.get('kind')
                if not self.first_native_ipc and kind in {'ping', 'pong', 'catalog', 'select'}:
                    self.first_native_ipc = True
                    self.last_pong = time.monotonic()
                    self.metrics['startup_first_ipc_seconds'] = round(self.last_pong - self.native_started, 3)
                kinds = self.metrics.setdefault('ipc_kind_counts', {})
                kinds[kind] = kinds.get(kind, 0) + 1
                if kind == 'ping':
                    await self.send(kind='pong')
                elif kind == 'pong':
                    self.last_pong = time.monotonic()
                    self.metrics['pongs'] += 1
                elif kind == 'catalog':
                    catalog = await self.http('catalog')
                    self.server(catalog)
                    await self.send(kind='catalog', servers=catalog['servers'])
                elif kind == 'select' and not self.stopping:
                    server = self.server(await self.http('catalog'))
                    if packet.get('server_id') != self.values['server'] or self.lease is not None:
                        raise ValueError('QA_SELECT_REJECTED')
                    self.lease = await self.http('sessions/issue', {'server_id': self.values['server']})
                    if self.lease.get('server_id') != self.values['server'] or self.lease.get('account_id') != self.account:
                        raise ValueError('QA_ADMISSION_IDENTITY_MISMATCH')
                    fields = ('account_id', 'server_id', 'session_id', 'generation', 'expires_at', 'ticket')
                    await self.send(kind='admission', **{key: self.lease[key] for key in fields},
                                    **{key: server[key] for key in ('host', 'port', 'profile_version')})
        except asyncio.CancelledError:
            raise
        except Exception:
            self.error = 'NATIVE_IPC_FAILED'

    def owned_registered_game_pids(self):
        if not self.registered_mac:
            return []
        rows = subprocess.run(['ps', '-axo', 'pid=,command='], capture_output=True, text=True, timeout=5, check=True).stdout.splitlines()
        found = []
        for row in rows:
            fields = row.strip().split(None, 1)
            if len(fields) != 2:
                continue
            pid, command = fields
            if command.startswith(str(self.args.client) + ' ') and '--s3-gameplay-probe' in command and str(self.directory / 'control.json') in command:
                found.append(int(pid))
        if len(found) > 1:
            raise ValueError('DUPLICATE_OWNED_REGISTERED_GAME')
        return found

    async def tick(self):
        if self.registered_mac and 'registered_game_pid' not in self.metrics and time.monotonic() >= self.mac_scan_after:
            self.mac_scan_after = time.monotonic() + 1
            found = self.owned_registered_game_pids()
            if found:
                self.metrics['registered_game_pid'] = found[0]
        if self.error:
            raise ValueError(self.error)
        if self.proc.returncode is not None:
            raise ValueError('NATIVE_EXITED')
        if not self.first_native_ipc:
            if self.native_started is not None and time.monotonic() - self.native_started > 30:
                raise ValueError('NATIVE_STARTUP_HEARTBEAT_TIMEOUT')
        elif time.monotonic() - self.last_pong > 12:
            raise ValueError('NATIVE_HEARTBEAT_TIMEOUT')
        if time.monotonic() >= self.next_ping:
            await self.send(kind='ping')
            self.next_ping = time.monotonic() + 1

    async def stop(self):
        self.stopping = True
        if self.proc is not None and self.proc.returncode is None:
            try:
                await self.send(kind='stop')
                await asyncio.wait_for(self.proc.wait(), 5)
            except (TimeoutError, BrokenPipeError, ConnectionResetError):
                if self.proc.returncode is None:
                    self.proc.terminate()
                    try:
                        await asyncio.wait_for(self.proc.wait(), 3)
                    except TimeoutError:
                        self.proc.kill()
                        await self.proc.wait()
        if self.reader:
            self.reader.cancel()
            await asyncio.gather(self.reader, return_exceptions=True)
        if self.registered_mac:
            self.metrics['launch_wrapper_exit_code'] = None if self.proc is None else self.proc.returncode
            if self.proc is not None and self.proc.returncode not in (None,0):
                self.metrics['launch_wrapper_diagnostic'] = (await self.proc.stderr.read(4096)).decode(errors='replace')[:2048]
            remaining = self.owned_registered_game_pids()
            self.metrics['registered_game_forced_stop'] = bool(remaining)
            for pid in remaining:
                os.kill(pid, process_signal.SIGTERM)
            until = time.monotonic() + 5
            while remaining and time.monotonic() < until:
                await asyncio.sleep(.2)
                remaining = self.owned_registered_game_pids()
            self.metrics['registered_game_process_gone'] = not remaining
            if remaining:
                raise ValueError('REGISTERED_GAME_STOP_UNCONFIRMED')
            self.metrics['native_exit_code'] = None  # open -W does not prove the application's exit status.
        else:
            self.metrics['native_exit_code'] = None if self.proc is None else self.proc.returncode
        if self.lease is not None:
            try:
                await self.http('sessions/revoke', {key: self.lease[key] for key in ('session_id', 'generation')})
                current = await self.http('sessions/current')
                self.metrics['lease_cleanup_confirmed'] = not current or current.get('state') == 'stopped'
            except Exception:
                self.metrics['cleanup_error'] = True
        if self.token is not None:
            try:
                await self.http('logout', {})
            except Exception:
                self.metrics['logout_error'] = True


async def run(args):
    values = load_s4(args.run)
    if values.get('purpose') != PURPOSE:
        raise ValueError('S3_ISOLATION_REQUIRED')
    await asyncio.to_thread(owned_common_preflight, values)
    private = isolated.run_path(args.run) / 'private'
    population = read_private(private / 'population.json')
    if (population.get('purpose') != PURPOSE or population.get('run_id') != values['run_id']
            or population.get('server_id') != values['server'] or population.get('seeded') is not True):
        raise ValueError('S3_SEEDED_POPULATION_REQUIRED')
    actor = next((row for row in population.get('accounts', []) if row.get('ordinal') == args.ordinal), None)
    if actor is None:
        raise ValueError('QA_ORDINAL_NOT_PREPARED')
    account = str(uuid.UUID(actor['account_id']))
    credential = read_private(private / f'client-{args.ordinal:02}.json', 2048)
    if (set(credential) != {'login', 'email', 'password'}
            or not re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
            or credential.get('email') != credential['login'] + '@invalid'
            or not re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', ''))):
        raise ValueError('S3_CREDENTIAL_SCHEMA')
    route = read_private(args.route)
    steps = route.get('steps')
    if (route.get('purpose') != PURPOSE or not isinstance(steps, list) or not 1 <= len(steps) <= 255
            or route.get('run_id', values['run_id']) != values['run_id']):
        raise ValueError('ROUTE_SCHEMA')
    capture_warning_first_repaint = route.get('capture_warning_first_repaint', False)
    if type(capture_warning_first_repaint) is not bool:
        raise ValueError('WARNING_CAPTURE_FLAG_TYPE')
    if capture_warning_first_repaint and args.headless:
        raise ValueError('WARNING_CAPTURE_REQUIRES_RENDERED_CLIENT')
    identifiers = {'initial'}
    for step in steps:
        if (not isinstance(step, dict) or step.get('kind') not in {'request', 'snapshot', 'move', 'wait', 'manual', 'arrival', 'menu', 'capture', 'item-action', 'ui-button', 'fire', 'weapon-action', 'vehicle-input', 'vehicle-stop', 'stop'}
                or not re.fullmatch(r'[a-zA-Z][a-zA-Z0-9_-]{0,47}', step.get('id', '')) or step['id'] in identifiers
                or type(step.get('timeout', 20)) not in (int, float) or not 0.2 <= step.get('timeout', 20) <= 30):
            raise ValueError('ROUTE_STEP_SCHEMA')
        if 'retry_busy' in step and (type(step['retry_busy']) is not bool or
                step['kind'] != 'request' or step.get('action') not in {'bank-quote', 'bank-transfer', 'spawn-select', 'service-quote', 'storage'}):
            raise ValueError('BANK_BUSY_RETRY_FIELDS')
        if step.get('retry_busy') and step.get('action') == 'spawn-select':
            args_spawn = step.get('args')
            if (not isinstance(args_spawn, dict) or set(args_spawn) != {'point', 'kit'}
                    or args_spawn['point'] not in {'camp', 'backup'} or args_spawn['kit'] != 'base'):
                raise ValueError('SPAWN_BUSY_RETRY_FIELDS')
        if step.get('retry_busy') and step.get('action') in {'service-quote', 'storage'}:
            service = step.get('args') or {}
            travel = service.get('params') if step['action'] == 'service-quote' else service
            expected_keys = {'command', 'point', 'route', 'destination'} | ({'token'} if step['action'] == 'storage' else set())
            if (not isinstance(travel, dict) or set(travel) != expected_keys or travel.get('command') != 'Travel'
                    or travel.get('destination') not in {'zastava', 'depot', 'station'}
                    or not isinstance(travel.get('point'), str) or not re.fullmatch('guide-[a-z]+', travel['point'])
                    or not isinstance(travel.get('route'), str) or not re.fullmatch('hub-[a-z]+-[a-z]+', travel['route'])
                    or step['action'] == 'service-quote' and (set(service) != {'action', 'params'} or service.get('action') != 'storage')):
                raise ValueError('PREPARED_TRAVEL_BUSY_RETRY_FIELDS')
        if 'wait_signal' in step:
            signal = step['wait_signal']
            signal_root = args.route.absolute().parent / 'signals'
            if (step['kind'] != 'snapshot' or not isinstance(signal, dict) or set(signal) != {'name', 'seconds'}
                    or not isinstance(signal['name'], str) or not re.fullmatch('[a-z][a-z0-9-]{0,40}', signal['name'])
                    or type(signal['seconds']) not in (int, float) or not math.isfinite(signal['seconds']) or not 1 <= signal['seconds'] <= 300
                    or signal_root.is_symlink() or not signal_root.is_dir()
                    or signal_root.stat().st_uid != os.getuid() or signal_root.stat().st_mode & 0o777 != 0o700):
                raise ValueError('OWNED_COORDINATION_SIGNAL_FIELDS')

        if 'delay_after' in step:
            delay = step['delay_after']
            if (step['kind'] != 'request' or step.get('action') != 'spawn-select' or not isinstance(delay, dict)
                    or set(delay) != {'step', 'seconds'} or delay['step'] not in identifiers
                    or type(delay['seconds']) not in (int, float) or not 180 <= delay['seconds'] <= 300):
                raise ValueError('RESPAWN_DELAY_FIELDS')
        if step['kind'] in {'vehicle-input', 'vehicle-stop', 'stop'}:
            if args.headless:
                raise ValueError('VEHICLE_INPUT_REQUIRES_FOCUSED_RENDERED_CLIENT')
            if not getattr(args, 'vehicle_input', False):
                raise ValueError('VEHICLE_PROBE_OPT_IN_REQUIRED')
            if step['kind'] == 'vehicle-input':
                required = {'throttle', 'steer', 'brake', 'collective', 'pitch', 'roll', 'seconds'}
                allowed = required | {'kind', 'id', 'timeout', 'expect', 'allow_error'}
                if not required <= set(step) or set(step) - allowed:
                    raise ValueError('VEHICLE_INPUT_FIELDS_REJECTED')
                for key in required:
                    value = step[key]
                    if type(value) not in (int, float) or not math.isfinite(value):
                        raise ValueError('VEHICLE_INPUT_NUMBER_REQUIRED')
                    lower, upper = (0.01, 29) if key == 'seconds' else (0, 1) if key in {'brake', 'collective'} else (-1, 1)
                    if not lower <= value <= upper:
                        raise ValueError('VEHICLE_INPUT_RANGE')
                if step['seconds'] > step.get('timeout', 20) - 0.2:
                    raise ValueError('VEHICLE_INPUT_DEADLINE')
            elif set(step) - {'kind', 'id', 'timeout', 'expect', 'allow_error'}:
                raise ValueError('VEHICLE_STOP_FIELDS_REJECTED')
        if args.headless and step['kind'] == 'capture':
            raise ValueError('CAPTURE_REQUIRES_RENDERED_CLIENT')
        identifiers.add(step['id'])
    executable = args.client.absolute()
    if executable.name not in {'DevGameS4', 'DevGameS4.exe'} or not executable.is_file() or not os.access(executable, os.X_OK):
        raise ValueError('S4_NATIVE_EXECUTABLE_REQUIRED')
    args.client = executable
    directory = private / ('native-' + uuid.uuid4().hex)
    directory.mkdir(mode=0o700)
    isolated.private_directory(directory)
    print('S4 native evidence: ' + str(directory), flush=True)
    started = time.monotonic()
    deadline = started + args.seconds
    interrupted = asyncio.Event()
    loop = asyncio.get_running_loop()
    for sig in (process_signal.SIGINT, process_signal.SIGTERM):
        loop.add_signal_handler(sig, interrupted.set)
    client = NativeClient(args, values, directory, credential, account)
    results = {}
    summary = {'purpose': PURPOSE, 'profile': PROFILE, 'network_protocol': NETWORK_PROTOCOL,
        'run_id': values['run_id'], 'server_id': values['server'], 'ordinal': args.ordinal,
        'restored_qa_world': True, 'world_seeded_by_adapter': False, 'fixture_gameplay_progress': False, 'headless': args.headless, 'batchmode_graphics': getattr(args, 'batch_rendered', False),
        'capture_warning_first_repaint': capture_warning_first_repaint,
        'steps': [], 'failure': None, 'not_verified': ['Windows runtime', '1000 active / 200 hotspot (final T5)', '72 hour mixed load (final T5)'],
        'evidence_directory': str(directory)}
    owner = args.expected_owner or ''

    async def command(sequence, payload, seconds, existing=False):
        timeout = min(seconds, deadline - time.monotonic())
        if timeout <= 0:
            raise ValueError('TOTAL_DEADLINE')
        if existing:
            timeout = min(timeout, read_private(directory / 'control.json')['expires_unix_seconds'] - time.time())
        else:
            outgoing = dict(payload, purpose=PURPOSE, run_id=values['run_id'], server_id=values['server'],
                sequence=sequence, expected_owner=owner, expires_unix_seconds=time.time() + timeout)
            write_private(directory / 'control.json', outgoing)
        until = time.monotonic() + timeout + .25
        while time.monotonic() < until and time.monotonic() < deadline and not interrupted.is_set():
            if client.proc is not None:
                await client.tick()
            path = directory / 'status.json'
            if path.exists():
                sample = read_private(path)
                if (sample.get('purpose') != PURPOSE or sample.get('run_id') != values['run_id']
                        or sample.get('server_id') != values['server'] or sample.get('version') != PROFILE or sample.get('protocol') != NETWORK_PROTOCOL):
                    raise ValueError('NATIVE_STATUS_IDENTITY_MISMATCH')
                if sample.get('failure'):
                    raise ValueError('NATIVE_PROBE_FAILED')
                if owner and sample.get('owner_public_id') and sample['owner_public_id'] != owner:
                    raise ValueError('NATIVE_OWNER_CHANGED')
                if sample.get('sequence') == sequence and sample.get('complete') is True:
                    if sample.get('ready') is not True:
                        raise ValueError('NATIVE_OWNER_NOT_READY')
                    return redact(sample)
            await asyncio.sleep(.05)
        raise ValueError('INTERRUPTED' if interrupted.is_set() else 'NATIVE_COMMAND_DEADLINE')

    try:
        # Начальная read-only команда существует до запуска, чтобы helper не принимал произвольный путь.
        initial_control = {'purpose': PURPOSE, 'run_id': values['run_id'],
            'server_id': values['server'], 'sequence': 0, 'expected_owner': '', 'kind': 'snapshot',
            'expires_unix_seconds': time.time() + 30}
        if capture_warning_first_repaint:
            initial_control['capture_warning_first_repaint'] = True
        write_private(directory / 'control.json', initial_control)
        await asyncio.wait_for(client.start(), min(25, args.seconds))
        initial = await command(0, {'kind': 'snapshot'}, 30, existing=True)
        if not initial.get('owner_public_id') or (owner and initial['owner_public_id'] != owner):
            raise ValueError('NATIVE_OWNER_IDENTITY_MISSING')
        owner = initial['owner_public_id']
        summary['owner_public_id'] = owner
        results['initial'] = initial
        wire_sequence = 0
        for number, raw in enumerate(steps, 1):
            step = resolve(raw, results)
            if 'wait_signal' in step:
                signal = step['wait_signal']
                marker = args.route.absolute().parent / 'signals' / (signal['name'] + '.json')
                until = min(deadline - 3, time.monotonic() + signal['seconds'])
                while not marker.exists():
                    if time.monotonic() + 6 >= until:
                        raise ValueError('OWNED_COORDINATION_SIGNAL_DEADLINE')
                    wire_sequence += 1
                    held = await command(wire_sequence, {'kind': 'wait', 'seconds': 5}, 7)
                    if held.get('status') != 'wait_complete' or held.get('owner_public_id') != owner:
                        raise ValueError('OWNED_COORDINATION_WAIT_FAILED')
                    sealed_wait = directory / f'observed-{wire_sequence:04}.json'
                    if sealed_wait.exists():
                        raise ValueError('OBSERVED_SIGNAL_WAIT_ALREADY_EXISTS')
                    write_private(sealed_wait, redact(held))
                    summary.setdefault('coordination_waits', []).append({'before': step['id'], 'signal': signal['name'],
                        'seconds': 5, 'evidence': sealed_wait.name, 'observed_sha256': hashlib.sha256(sealed_wait.read_bytes()).hexdigest()})
                value = read_private(marker, 4096)
                if (set(value) != {'purpose', 'run_id', 'name', 'evidence_sha256'}
                        or value['purpose'] != 'devgame-s5-coordination-v1' or value['run_id'] != values['run_id']
                        or value['name'] != signal['name'] or not re.fullmatch('[0-9a-f]{64}', value['evidence_sha256'])):
                    raise ValueError('OWNED_COORDINATION_SIGNAL_IDENTITY')
                summary.setdefault('coordination_signals', []).append({'before': step['id'], 'name': signal['name'],
                    'marker_sha256': hashlib.sha256(marker.read_bytes()).hexdigest(), 'evidence_sha256': value['evidence_sha256']})

            if 'delay_after' in step:
                delay = step['delay_after']
                observed = results.get(delay['step']) or {}
                stamp = observed.get('unix_seconds')
                if (observed.get('owner_public_id') != owner or observed.get('life') != 2
                        or type(stamp) not in (int, float) or not math.isfinite(stamp)
                        or not 0 <= time.time() - stamp <= 600):
                    raise ValueError('RESPAWN_DELAY_REQUIRES_OWN_OBSERVED_DEATH')
                eligible = stamp + delay['seconds']
                while time.time() < eligible:
                    remaining = eligible - time.time()
                    if remaining <= .05:
                        break
                    seconds = min(28, remaining)
                    if time.monotonic() + seconds + 2 >= deadline:
                        raise ValueError('RESPAWN_DELAY_EXCEEDS_SESSION')
                    wire_sequence += 1
                    held = await command(wire_sequence, {'kind': 'wait', 'seconds': seconds}, seconds + 2)
                    if held.get('status') != 'wait_complete' or held.get('owner_public_id') != owner:
                        raise ValueError('RESPAWN_WAIT_FAILED')
                    sealed_wait = directory / f'observed-{wire_sequence:04}.json'
                    if sealed_wait.exists():
                        raise ValueError('OBSERVED_WAIT_ALREADY_EXISTS')
                    write_private(sealed_wait, redact(held))
                    summary.setdefault('pre_step_waits', []).append({'before': step['id'], 'seconds': seconds,
                        'evidence': sealed_wait.name, 'observed_sha256': hashlib.sha256(sealed_wait.read_bytes()).hexdigest()})
            step_started = time.monotonic()
            payload = {key: value for key, value in step.items() if key not in {'id', 'timeout', 'expect', 'allow_error', 'retry_busy', 'aim_target', 'aim_from', 'delay_after', 'wait_signal', 'aim_forward_from', 'aim_vertical'}}
            if 'aim_forward_from' in step:
                pose = results.get(step['aim_forward_from']) or {}
                projection = pose.get('owner_aim_projection') or {}
                vertical = step.get('aim_vertical', 0)
                yaw = projection.get('yaw_degrees')
                if (step.get('kind') != 'weapon-action' or step.get('action') != 'Fire' or 'aim' in step
                        or pose.get('owner_public_id') != owner or pose.get('life') != 0
                        or pose.get('weapon_template') not in {1, 30} or projection.get('remote_authoritative') is not False
                        or type(yaw) not in (int, float) or not math.isfinite(yaw)
                        or type(vertical) not in (int, float) or not math.isfinite(vertical) or not -.8 <= vertical <= .8):
                    raise ValueError('AIM_FORWARD_REQUIRES_OWN_FIREARM_POSE')
                horizontal = math.sqrt(1 - vertical * vertical)
                payload['aim'] = {'x': math.sin(math.radians(yaw)) * horizontal, 'y': vertical, 'z': math.cos(math.radians(yaw)) * horizontal}
            if 'aim_target' in step:
                if step.get('kind') != 'weapon-action' or step.get('action') != 'Fire' or 'aim' in step:
                    raise ValueError('AIM_TARGET_REQUIRES_FIRE')
                pose = results.get(step.get('aim_from')) or {}
                projection = pose.get('owner_aim_projection') or {}
                eye = projection.get('server_eye_position') or {}
                target = step['aim_target']
                if (pose.get('owner_public_id') != owner or pose.get('weapon_template') != 1
                        or pose.get('life') != 0 or projection.get('remote_authoritative') is not False
                        or not isinstance(target, dict) or set(target) != {'x', 'y', 'z'}):
                    raise ValueError('AIM_SOURCE_NOT_OWN_K1_POSE')
                values_aim = [eye.get(k) for k in ('x', 'y', 'z')] + [projection.get('yaw_degrees')] + [target[k] for k in ('x', 'y', 'z')]
                if any(type(x) not in (int, float) or not math.isfinite(x) for x in values_aim):
                    raise ValueError('AIM_TARGET_INVALID')
                yaw = math.radians(projection['yaw_degrees'])
                base = {'x': eye['x'] + math.cos(yaw) * .22, 'y': eye['y'] - .205, 'z': eye['z'] - math.sin(yaw) * .22}
                delta = {k: target[k] - base[k] for k in ('x', 'y', 'z')}
                reach = math.sqrt(sum(x * x for x in delta.values()))
                if not 2 <= reach <= 40:
                    raise ValueError('AIM_TARGET_REACH_INVALID')
                payload['aim'] = {k: x / reach for k, x in delta.items()}

            if step['kind'] in {'request', 'item-action', 'fire', 'weapon-action'}:
                # Повтор того же routeId/step после reconnect использует ту же устойчивую операцию.
                route_id = route.get('route_id')
                if not isinstance(route_id, str) or not re.fullmatch(r'[a-zA-Z0-9_-]{1,64}', route_id):
                    raise ValueError('STABLE_ROUTE_ID_REQUIRED')
                payload['operation'] = str(uuid.UUID(payload['operation'])) if payload.get('operation') else str(
                    uuid.uuid5(uuid.UUID(values['run_id']), f"native:{args.ordinal}:{route_id}:{step['id']}"))
            wire_sequence += 1
            entry = {'id': step['id'], 'kind': step['kind'], 'sequence': wire_sequence,
                     'evidence': f'step-{wire_sequence:04}.json', 'passed': False}
            summary['steps'].append(entry)
            step_until = min(deadline, step_started + step.get('timeout', 20))
            sample = await command(wire_sequence, payload, step_until - time.monotonic())
            # Только явный обычный backpressure; intent/operation/args остаются прежними.
            # Неоднозначный ACK, timeout и любые другие ответы автоматически не повторяются.
            busy_retries = []
            while (step.get('retry_busy') is True and sample.get('status') == 'response_error'
                   and (sample.get('response') or {}).get('error') == 'Мир занят. Повторите действие'
                   and len(busy_retries) < 8 and time.monotonic() + .35 < step_until):
                busy_retries.append({'sequence': wire_sequence, 'status': 'explicit_world_busy',
                                     'evidence': f'step-{wire_sequence:04}.json'})
                await asyncio.sleep(.25)
                wire_sequence += 1
                entry['sequence'] = wire_sequence
                entry['evidence'] = f'step-{wire_sequence:04}.json'
                sample = await command(wire_sequence, payload, step_until - time.monotonic())
            if busy_retries:
                entry['busy_retries'] = busy_retries
            results[step['id']] = sample
            entry['status'] = sample.get('status')
            entry['elapsed_seconds'] = round(time.monotonic() - step_started, 3)
            expectations(sample, step)
            # Engine may overwrite its last live snapshot during disconnect/cleanup.
            # Seal the actual validated in-memory observation before progressing or stopping.
            sealed = directory / f'observed-{wire_sequence:04}.json'
            if sealed.exists():
                raise ValueError('OBSERVED_STEP_ALREADY_EXISTS')
            write_private(sealed, redact(sample))
            entry['engine_evidence'] = entry['evidence']
            entry['evidence'] = sealed.name
            entry['observed_sha256'] = hashlib.sha256(sealed.read_bytes()).hexdigest()
            entry['passed'] = True
            print('S4 native step: ' + step['id'] + ' ' + entry['evidence'], flush=True)
    except Exception as error:
        summary['failure_type'] = type(error).__name__
        summary['failure'] = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z_]{3,96}', str(error)) else 'NATIVE_ROUTE_FAILED'
    finally:
        try:
            await asyncio.wait_for(client.stop(), 28)
        except Exception:
            summary['cleanup_incomplete'] = True
        summary['elapsed_seconds'] = round(time.monotonic() - started, 3)
        summary['client'] = client.metrics
        summary['route_complete'] = summary['failure'] is None and all(row['passed'] for row in summary['steps'])
        write_private(directory / 'summary.json', redact(summary))
    print('S4 native: ' + ('route complete' if summary['route_complete'] else 'not verified') + '; ' + str(directory / 'summary.json'))
    return 0 if summary['route_complete'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--ordinal', type=int, default=0, choices=range(50))
    parser.add_argument('--client', required=True, type=Path)
    parser.add_argument('--route', required=True, type=Path, help='Private JSON0600 with steps; no credentials')
    parser.add_argument('--seconds', type=int, default=180)
    parser.add_argument('--headless', action='store_true')
    parser.add_argument('--batch-rendered', action='store_true', help='Batch startup with the real graphics device; no claim of interactive desktop input')
    parser.add_argument('--vehicle-input', action='store_true', help='Explicit opt-in for guarded <=29s input through an existing normal driver grant')
    parser.add_argument('--expected-owner', help='PublicId из предыдущего native прогона после restart')
    args = parser.parse_args()
    if not 30 <= args.seconds <= 1800:
        parser.error('--seconds: 30..1800; отдельная команда максимум30с')
    try:
        return asyncio.run(run(args))
    except Exception as error:
        code=str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z_]{3,96}',str(error)) else type(error).__name__
        print('S4 native: setup rejected: '+code+'; секреты не выведены', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
