#!/usr/bin/env python3
"""Реальные HTTP-проверки common в НОВОМ isolated namespace; actual запускает только Root."""
import concurrent.futures
import copy
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import shlex
import signal
import socket
import stat
import subprocess
import sys
import threading
import time
import urllib.error
import urllib.request
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
SELF = Path(__file__).absolute()
CONTRACT = {'window_seconds': 60, 'window_anchor': 'first_request_monotonic', 'queue_limit': 0,
            'auth_login_accounts_shared_IP': 120, 'validated_account_shared_tokens': 120,
            'protected_coarse_IP_before_DB': 1024, 'trusted_world': 4096, 'map_hard_cap': 4096,
            'active_bucket_eviction': False, 'stamina_max': 125, 'hunger_thirst_max': 100}
MAX_BODY = 65536
EXEC_SECONDS, WHOLE_SECONDS = 165, 180
GUARD_SQL = """BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SELECT json_build_object('database',current_database(),'role',current_user,
 'safe_role',(SELECT NOT rolsuper AND NOT rolcreatedb AND NOT rolcreaterole AND NOT rolreplication FROM pg_roles WHERE rolname=current_user),
 'marker',(SELECT json_build_object('purpose',purpose,'run_id',run_id,'server_id',server_id,'kind',database_kind) FROM devgame_s3_qa.isolation WHERE singleton),
 'accounts',(SELECT count(*) FROM platform_accounts),'access',(SELECT count(*) FROM platform_access),
 'leases',(SELECT count(*) FROM platform_leases),'unstopped',(SELECT count(*) FROM platform_leases WHERE state<>'stopped'),
 'snapshots',(SELECT count(*) FROM platform_snapshots),'heartbeats',(SELECT count(*) FROM platform_world_heartbeats),
 'snapshot125',(SELECT count(*) FROM platform_snapshots WHERE revision=2 AND (payload->'view'->>'stamina')::numeric=125));
ROLLBACK;"""


def need(ok, code):
    if not ok:
        raise ValueError(code)


def code(error):
    value = str(error)
    return value if isinstance(error, (ValueError, RuntimeError)) and re.fullmatch('[A-Z0-9_]{1,96}', value) else type(error).__name__


def safe(p):
    p = Path(p)
    need(p.is_absolute() and not any(q.is_symlink() for q in (p, *p.parents)), 'ABSOLUTE_NO_SYMLINK')
    return p


def pinned(ref, private=False, limit=256 * 1024 * 1024):
    need(type(ref) is dict and set(ref) == {'path', 'sha256'}
         and type(ref['sha256']) is str and re.fullmatch('[0-9a-f]{64}', ref['sha256']), 'EXACT_PIN_REF')
    p = safe(ref['path'])
    info = p.stat()
    need(stat.S_ISREG(info.st_mode) and info.st_size <= limit and info.st_nlink == 1
         and info.st_uid in (0, os.getuid()) and not (info.st_mode & 0o022), 'OWN_BOUNDED_PIN')
    if private:
        need(info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) == 0o600, 'PRIVATE600')
    with p.open('rb') as stream:
        digest = hashlib.file_digest(stream, 'sha256').hexdigest()
    need(digest == ref['sha256'], 'INPUT_PIN_DRIFT')
    return p


def read(ref, private=False):
    raw = pinned(ref, private, 2 * 1024 * 1024).read_bytes()
    need(len(raw) <= 2 * 1024 * 1024 and hashlib.sha256(raw).hexdigest() == ref['sha256'], 'INPUT_PIN_DRIFT')
    return json.loads(raw)


def save(p, value):
    raw = (json.dumps(value, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()
    need(len(raw) <= 65536, 'RESULT64K')
    fd = os.open(p, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)


def directory(p):
    p = safe(p)
    info = p.stat()
    need(stat.S_ISDIR(info.st_mode) and info.st_uid == os.getuid()
         and stat.S_IMODE(info.st_mode) == 0o700, 'OWN_DIRECTORY700')
    return p


def process_identity(pid, argv):
    result = subprocess.run(['/bin/ps', '-ww', '-p', str(pid), '-o', 'lstart=', '-o', 'command='],
                            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            text=True, timeout=3, env={**os.environ, 'LC_ALL': 'C'})
    need(result.returncode == 0 and 0 < len(result.stdout.encode()) <= 8192, 'OWN_PID_IDENTITY')
    parts = result.stdout.strip().split(None, 5)
    need(len(parts) == 6, 'OWN_PID_START')
    actual = shlex.split(parts[5])
    need(len(actual) == len(argv) and actual[1:] == argv[1:]
         and Path(actual[0]).resolve() == Path(argv[0]).resolve(), 'OWN_PID_ARGS')
    return {'pid': pid, 'lstart': ' '.join(parts[:5]), 'argv': actual}


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, status, message, headers, newurl):
        return None


class Test:
    def __init__(self, config, values, bundle, started, out):
        self.c, self.v, self.bundle, self.out = config, values, bundle, out
        self.started, self.deadline, self.whole_deadline = started, started + EXEC_SECONDS, started + WHOLE_SECONDS
        self.opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
        self.base = 'http://127.0.0.1:' + str(config['listen_port']) + '/s1/v1/'
        self.child = self.identity = None
        self.stage = None
        self.stages, self.checks, self.histogram = [], [], {}
        self.alias_support = {}
        self.hist_lock = threading.Lock()
        self.cleanup_manual, self.forced_kill = False, False
        self.heartbeat = {'server_id': values['server'], 'online': 0, 'capacity': 50,
                          'profile_version': 's3.0.0-dev', 'protocol_version': 's1-v1'}
        self.env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'PG', 'ASPNETCORE_'))}
        name = values['common_database']
        self.env.update(DEVGAME_PLATFORM_DB=f"Host=127.0.0.1;Port=55432;Database={name};Username={name};Password={values['common']};Timeout=3;Command Timeout=3",
                        DEVGAME_WORLD_KEY=values['key'], DEVGAME_WORLD_ID=values['server'],
                        DEVGAME_WORLD_HOST='127.0.0.1', DEVGAME_WORLD_PORT='7977',
                        ASPNETCORE_URLS='http://127.0.0.1:' + str(config['listen_port']),
                        DOTNET_ENVIRONMENT='Development')

    def check(self, label, ok):
        self.checks.append({'check': label, 'passed': bool(ok)})
        need(ok, label)

    def pins(self):
        for ref in [self.c['test_source'], self.c['test_manifest'], self.c['bundle_manifest'],
                    self.c['namespace_config'], self.c['dotnet'], self.c['psql'], *self.c['afterfix_sources']]:
            pinned(ref)
        bundle_root = safe(self.bundle['root'])
        actual = set()
        total = 0
        for p in bundle_root.rglob('*'):
            need(not p.is_symlink(), 'BUNDLE_SYMLINK')
            if p.is_file():
                relative = str(p.relative_to(bundle_root))
                actual.add(relative)
                need(len(actual) <= 64 and relative in self.bundle['files'], 'BUNDLE_FILE_SET')
                total += p.stat().st_size
                need(total <= 256 * 1024 * 1024, 'BUNDLE256M')
                pinned({'path': str(p), 'sha256': self.bundle['files'][relative]})
        need(actual == set(self.bundle['files']), 'BUNDLE_EXACT_FILES')

    def request(self, route, body=None, token=None, server_key=None, nonfinite=False):
        left = self.deadline - time.monotonic()
        need(left > 0, 'EXEC165_DEADLINE')
        headers = {'Content-Type': 'application/json', 'Connection': 'close'}
        if token is not None:
            headers['Authorization'] = 'Bearer ' + token
        if server_key is not None:
            headers['X-Server-Key'] = server_key
        raw = None if body is None else json.dumps(body, allow_nan=nonfinite, separators=(',', ':')).encode()
        need(raw is None or len(raw) <= 16384, 'REQUEST16K')
        req = urllib.request.Request(self.base + route, data=raw, headers=headers)
        try:
            response = self.opener.open(req, timeout=min(3, left))
        except urllib.error.HTTPError as error:
            response = error
        with response:
            status = response.status
            raw_response = response.read(MAX_BODY + 1)
        need(len(raw_response) <= MAX_BODY, 'RESPONSE64K')
        try:
            data = json.loads(raw_response) if raw_response else None
        except json.JSONDecodeError:
            need(status == 404, 'NON_JSON_API_RESPONSE')
            data = None
        with self.hist_lock:
            bucket = self.histogram.setdefault(self.stage, {}).setdefault(route, {})
            bucket[str(status)] = bucket.get(str(status), 0) + 1
        return status, data

    def expect(self, label, status, route, body=None, **kwargs):
        got, data = self.request(route, body, **kwargs)
        need(got == status, label)
        if status == 429:
            need(data == {'error': 'RATE_LIMITED'}, 'RATE_LIMIT_JSON_CONTRACT')
        return data

    def start(self, label):
        need(self.child is None or self.child.poll() is not None, 'NO_PARALLEL_COMMON')
        self.pins()
        need(time.monotonic() < self.deadline, 'EXEC165_DEADLINE')
        with socket.socket() as probe:
            probe.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
            probe.bind(('127.0.0.1', self.c['listen_port']))
        self.stage = label
        argv = [self.c['dotnet']['path'], str(safe(self.bundle['root']) / self.bundle['dll'])]
        self.child = subprocess.Popen(argv, env=self.env, stdin=subprocess.DEVNULL,
                                      stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        self.identity = None
        need(self.child.poll() is None, 'COMMON_EXITED_AT_START')
        self.identity = process_identity(self.child.pid, argv)
        save(self.out / (label + '-owned.json'), {'identity': self.identity,
             'DLL_sha256': self.bundle['files'][self.bundle['dll']], 'dotnet_sha256': self.c['dotnet']['sha256'],
             'started_monotonic': time.monotonic(), 'started_unix_seconds': time.time()})
        end = min(self.deadline, time.monotonic() + 12)
        invalid_capacity = dict(self.heartbeat, capacity=0, online=0)
        while time.monotonic() < end:
            need(self.child.poll() is None, 'OWN_COMMON_EXITED_BEFORE_READY')
            try:
                status, data = self.request('server/heartbeat', invalid_capacity, server_key=self.v['key'])
                need(status == 400 and data.get('error') == 'HEARTBEAT_INVALID', 'OWN_KEY_WORLD_READY_400')
                return
            except (urllib.error.URLError, ConnectionError, TimeoutError):
                time.sleep(.1)
        raise ValueError('COMMON_READY12_DEADLINE')

    def stop(self):
        if self.child is None or self.child.poll() is not None:
            return
        try:
            need(self.identity is not None, 'OWN_COMMON_UNAUDITED')
            argv = self.identity['argv']
            need(process_identity(self.child.pid, argv) == self.identity, 'OWN_COMMON_PID_REPLACED')
            self.child.terminate()
            try:
                self.child.wait(timeout=max(.001, min(8, self.whole_deadline - time.monotonic())))
            except subprocess.TimeoutExpired:
                need(process_identity(self.child.pid, argv) == self.identity, 'OWN_COMMON_PID_REPLACED')
                self.child.kill()
                self.forced_kill = True
                self.child.wait(timeout=max(.001, min(2, self.whole_deadline - time.monotonic())))
        except Exception:
            self.cleanup_manual = True
            raise ValueError('OWN_COMMON_MANUAL_ROOT_CLEANUP_REQUIRED') from None

    def bounded_parallel(self, count, work):
        with concurrent.futures.ThreadPoolExecutor(max_workers=8) as pool:
            # Конечный count; каждый request имеет deadline/3s timeout. Нет retries429.
            return list(pool.map(work, range(count)))

    def window_done(self, began, label):
        elapsed = time.monotonic() - began
        self.stages.append({'stage': self.stage, 'probe_seconds': elapsed, 'within_single_60s_bucket': elapsed < 55})
        self.check(label, elapsed < 55)

    def database_guard(self, empty):
        left = min(5, self.deadline - time.monotonic())
        need(left > 0, 'EXEC165_DEADLINE')
        name = self.v['common_database']
        env = {k: v for k, v in os.environ.items() if not k.startswith('PG')}
        env.update(PGHOST='127.0.0.1', PGPORT='55432', PGDATABASE=name, PGUSER=name,
                   PGPASSWORD=self.v['common'], PGCONNECT_TIMEOUT='3',
                   PGOPTIONS='-c statement_timeout=3000 -c default_transaction_read_only=on')
        result = subprocess.run([self.c['psql']['path'], '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'],
                    input=GUARD_SQL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                    text=True, env=env, timeout=left)
        need(result.returncode == 0 and len(result.stdout.encode()) <= 4096, 'OWN_DB_READONLY_GUARD')
        row = json.loads(result.stdout.strip())
        marker = row.get('marker')
        need(row['database'] == name and row['role'] == name and row['safe_role'] is True
             and marker == {'purpose': 'devgame-s3-qa-v1', 'run_id': str(uuid.UUID(self.v['run_id'])),
                            'server_id': self.v['server'], 'kind': 'common'}, 'OWN_EMPTY_NAMESPACE_IDENTITY')
        if empty:
            self.check('FRESH_DB_ALL_TEST_TABLES_EMPTY', all(row[k] == 0 for k in ('accounts', 'access', 'leases', 'snapshots', 'heartbeats')))
        else:
            self.check('ONLY50_TEST_ACCOUNTS_AND_STOPPED_LEASES', row['accounts'] == row['leases'] == 50 and row['unstopped'] == 0)
            self.check('ONLY_OWN_SNAPSHOT125_REVISION2', row['snapshots'] == row['snapshot125'] == 1)


def run_cases(t):
    credentials = [{'login': 'rate_' + uuid.uuid4().hex[:20], 'email': uuid.uuid4().hex + '@example.invalid',
                    'password': secrets.token_urlsafe(32)} for _ in range(50)]
    t.start('provision')
    def register(index):
        data = t.expect('REGISTER50_201', 201, 'accounts', credentials[index])
        need(str(uuid.UUID(data['account_id'])) == data['account_id'], 'REGISTER_UUID')
        return data['account_id']
    account_ids = t.bounded_parallel(50, register)
    t.check('HTTP_CREATED50_DISTINCT_ACCOUNTS', len(set(account_ids)) == 50)
    t.stop()

    t.start('boot50_and_snapshots')
    boot_began = time.monotonic()
    def boot(index):
        login = t.expect('BOOT_LOGIN200', 200, 'login', credentials[index])
        need(login['account_id'] == account_ids[index], 'LOGIN_OWN_ACCOUNT')
        token = login['access_token']
        for _ in range(3):
            catalog = t.expect('BOOT_CATALOG200', 200, 'catalog', token=token)
            need(len(catalog['servers']) == 1 and catalog['servers'][0]['server_id'] == t.v['server']
                 and catalog['servers'][0]['available'] is True, 'OWN_CATALOG_WORLD_AVAILABLE')
        lease = t.expect('BOOT_ISSUE200', 200, 'sessions/issue', {'server_id': t.v['server']}, token=token)
        need(lease['account_id'] == account_ids[index] and lease['server_id'] == t.v['server'], 'BOOT_OWN_LEASE')
        return {'token': token, 'lease': lease}
    accounts = []
    for offset in range(0, 50, 8):
        t.expect('BOOT_TRUSTED_CATALOG_HEARTBEAT200', 200, 'server/heartbeat', t.heartbeat, server_key=t.v['key'])
        accounts.extend(t.bounded_parallel(min(8, 50 - offset), lambda index: boot(offset + index)))
    t.check('50_BOOT_250_HTTP_SAME_REAL_IP_NO429', len(accounts) == 50)
    t.window_done(boot_began, '50_BOOT250_SINGLE_WINDOW')
    view = {'health': 100, 'money': 1000, 'ammunition': 20, 'quest': '', 'rifle_id': None,
            'detector_id': None, 'artifact_id': None, 'view_version': 2, 'life_state': 'conscious',
            'hunger': 50, 'thirst': 50, 'stamina': 110, 'blood_ml': 5000,
            'equipped_hands_template': 'None', 'carried_weight_kg': 1, 'level': 1, 'stash_taken': False}
    snapshot = {'server_id': t.v['server'], 'account_id': account_ids[0], 'character_id': str(uuid.uuid4()),
                'revision': 1, 'captured_at': datetime.datetime.now(datetime.timezone.utc).isoformat(), 'view': view}
    t.expect('STAMINA110_ACCEPTED', 200, 'server/snapshots', snapshot, server_key=t.v['key'])
    snapshot = copy.deepcopy(snapshot)
    snapshot['revision'], snapshot['view']['stamina'] = 2, 125
    t.expect('STAMINA125_ACCEPTED', 200, 'server/snapshots', snapshot, server_key=t.v['key'])
    invalid = [('stamina', 125.001), ('stamina', -.001), ('hunger', 101), ('hunger', -.001),
               ('thirst', 101), ('thirst', -.001), ('health', 101), ('blood_ml', 5000.001)]
    for field, value in invalid:
        bad = copy.deepcopy(snapshot)
        bad['revision'], bad['view'][field] = 3, value
        t.expect('SNAPSHOT_BOUNDARY400', 400, 'server/snapshots', bad, server_key=t.v['key'])
    for value in (float('nan'), float('inf'), -float('inf')):
        bad = copy.deepcopy(snapshot)
        bad['revision'], bad['view']['stamina'] = 3, value
        t.expect('SNAPSHOT_NONFINITE_JSON400', 400, 'server/snapshots', bad, server_key=t.v['key'], nonfinite=True)
    own = t.expect('OWN_SNAPSHOT_READBACK200', 200, 'snapshots', token=accounts[0]['token'])
    foreign = t.expect('OTHER_ACCOUNT_SNAPSHOT_PRIVACY200', 200, 'snapshots', token=accounts[1]['token'])
    rows = own.get('snapshots')
    same_snapshot = type(rows) is list and len(rows) == 1 and set(rows[0]) == set(snapshot)
    if same_snapshot:
        same_snapshot = all(rows[0][k] == snapshot[k] for k in snapshot if k != 'captured_at')
        same_snapshot = same_snapshot and datetime.datetime.fromisoformat(rows[0]['captured_at'].replace('Z', '+00:00')) == datetime.datetime.fromisoformat(snapshot['captured_at'])
    t.check('SNAPSHOT125_UNCHANGED_AFTER400_AND_PRIVATE', same_snapshot and foreign == {'snapshots': []})
    t.expect('ANONYMOUS_SNAPSHOT401', 401, 'snapshots')
    def cleanup(index):
        token, lease = accounts[index]['token'], accounts[index]['lease']
        t.expect('CLEANUP_CURRENT200', 200, 'sessions/current', token=token)
        t.expect('CLEANUP_REVOKE200', 200, 'sessions/revoke',
                 {k: lease[k] for k in ('session_id', 'generation')}, token=token)
        ticket = {k: lease[k] for k in ('server_id', 'account_id', 'session_id', 'generation', 'ticket')}
        stopped = t.expect('CLEANUP_STOPPED200', 200, 'server/stopped', ticket, server_key=t.v['key'])
        need(stopped['state'] == 'stopped', 'CLEANUP_STOPPED_STATE')
        t.expect('CLEANUP_LOGOUT204', 204, 'logout', {}, token=token)
        return True
    t.check('50_CLEANUP_150_PUBLIC_PLUS50_TRUSTED_NO429', all(t.bounded_parallel(50, cleanup)))
    t.window_done(boot_began, 'BOOT_AND_CLEANUP_SINGLE_WINDOW')
    t.stop()

    t.start('account_guid_limit')
    first = t.expect('ACCOUNT_TOKEN1_LOGIN', 200, 'login', credentials[0])
    rotated = t.expect('ACCOUNT_TOKEN2_LOGIN', 200, 'login', credentials[0])
    other = t.expect('OTHER_ACCOUNT_LOGIN', 200, 'login', credentials[1])
    need(first['account_id'] == rotated['account_id'] != other['account_id']
         and first['access_token'] != rotated['access_token'], 'REAL_ROTATED_TOKEN_SAME_GUID')
    began = time.monotonic()
    status, _ = t.request('CATALOG/', token=first['access_token'])
    need(status in (200, 404), 'CASE_CATALOG_ALIAS_CLASSIFICATION')
    t.alias_support['CATALOG/'] = status == 200
    aliases = ['catalog', 'catalog/'] + (['CATALOG/'] if status == 200 else [])
    used_first = int(status == 200)
    for index in range(120 - used_first):
        token = first if index < 60 - used_first else rotated
        t.expect('ACCOUNT120_CATALOG_ALIAS200', 200, aliases[index % len(aliases)], token=token['access_token'])
    for alias in aliases:
        t.expect('ACCOUNT121_ROTATED_TOKEN_ALIAS429', 429, alias, token=rotated['access_token'])
    t.expect('ANOTHER_ACCOUNT_STILL200', 200, 'catalog/', token=other['access_token'])
    t.window_done(began, 'ACCOUNT120_GUID_ACROSS_TOKENS_SINGLE_WINDOW')
    t.stop()

    t.start('credential_shared_ip_limit')
    began = time.monotonic()
    login = t.expect('AUTH_FIRST_VALID_LOGIN_ALIAS200', 200, 'login/', credentials[0])
    negative_login = {'login': 'none', 'password': None}
    negative_account = {'login': '', 'password': None, 'email': ''}
    login_aliases, account_aliases = ['login', 'login/'], ['accounts', 'accounts/']
    used = 1
    for alias, body, accepted, target in [('LOGIN/', negative_login, 401, login_aliases),
                                           ('ACCOUNTS/', negative_account, 400, account_aliases)]:
        status, _ = t.request(alias, body)
        need(status in (accepted, 404), 'CASE_CREDENTIAL_ALIAS_CLASSIFICATION')
        t.alias_support[alias] = status == accepted
        if status == accepted:
            target.append(alias)
            used += 1
    routes = [(a, negative_login, 401) for a in login_aliases] + [(a, negative_account, 400) for a in account_aliases]
    for index in range(120 - used):
        alias, body, expected = routes[index % len(routes)]
        t.expect('AUTH_NEGATIVE_MIXED_ALIASES', expected, alias, body)
    for alias in login_aliases:
        t.expect('AUTH_SHARED121_LOGIN_ALIAS429', 429, alias, credentials[0])
    for alias in account_aliases:
        t.expect('AUTH_SHARED121_ACCOUNTS_ALIAS429', 429, alias, negative_account)
    t.expect('AUTH_IP_EXHAUSTION_NOT_ACCOUNT_BUCKET', 200, 'catalog', token=login['access_token'])
    t.window_done(began, 'SHARED_LOGIN_ACCOUNTS120_SINGLE_WINDOW')
    t.stop()

    t.start('trusted_world2200')
    wrong_key = secrets.token_urlsafe(48)
    t.expect('WRONG_WORLD_KEY401_BEFORE', 401, 'server/heartbeat', t.heartbeat, server_key=wrong_key)
    began = time.monotonic()
    def heartbeat(_):
        data = t.expect('TRUSTED_HEARTBEAT2200_200', 200, 'server/heartbeat', t.heartbeat, server_key=t.v['key'])
        need(data['server_id'] == t.v['server'], 'TRUSTED_OWN_WORLD')
        return True
    t.check('2200_REAL_TRUSTED_HEARTBEATS_NO429', all(t.bounded_parallel(2200, heartbeat)))
    t.expect('WRONG_WORLD_KEY401_AFTER', 401, 'server/heartbeat', t.heartbeat, server_key=wrong_key)
    t.window_done(began, 'TRUSTED2200_SINGLE_WINDOW')
    t.stop()

    t.start('anonymous_coarse_ip_limit')
    began = time.monotonic()
    aliases = ['catalog', 'catalog/'] + (['CATALOG/'] if t.alias_support['CATALOG/'] else [])
    for index in range(1024):
        t.expect('ANONYMOUS_COARSE1024_ALIAS401', 401, aliases[index % len(aliases)])
    for alias in aliases:
        t.expect('ANONYMOUS_COARSE1025_ALIAS429', 429, alias)
    t.window_done(began, 'ANONYMOUS_COARSE1024_SINGLE_WINDOW')
    t.stop()


def main():
    need(len(sys.argv) == 3, 'EXACT_ROOT_CONFIG_AND_SHA')
    config_ref = {'path': sys.argv[1], 'sha256': sys.argv[2]}
    c = read(config_ref, True)
    need(set(c) == {'purpose', 'source_review_accepted', 'test_source', 'test_manifest', 'namespace_config',
                   'bundle_manifest', 'dotnet', 'psql', 'listen_port', 'afterfix_sources', 'expected_rate_contract'}, 'ROOT_CONFIG_SCHEMA')
    need(c['purpose'] == 'ROOT_TARGETED_COMMON_API_AFTERFIX_V1' and c['source_review_accepted'] is True
         and c['expected_rate_contract'] == CONTRACT and c['test_source']['path'] == str(SELF), 'REVIEWED_FINAL_POLICY')
    need(type(c['listen_port']) is int and 1024 <= c['listen_port'] <= 65000
         and c['listen_port'] not in (5080, 5280, 7977, 55432)
         and type(c['afterfix_sources']) is list and 1 <= len(c['afterfix_sources']) <= 8, 'EXPLICIT_PORT_AND_SOURCE_REFS')
    v = read(c['namespace_config'], True)
    need(v['purpose'] == 'devgame-s3-qa-v1' and v['root'] == str(ROOT)
         and re.fullmatch(r't3-common-rate-r[1-9][0-9]{0,2}', v['run']) and v['ready'] is True
         and re.fullmatch('[0-9a-f]{32}', v['run_id']) and uuid.UUID(v['run_id']).int != 0
         and v['common_database'] == 's3qa_' + v['run_id'] + '_common'
         and v['world_database'] == 's3qa_' + v['run_id'] + '_world' and v['port'] == 55432
         and str(uuid.UUID(v['server'])) == v['server'] and uuid.UUID(v['server']).int != 0
         and v['server'] != '75e6925e-44e7-4786-9a25-6cb21ff6f904'
         and re.fullmatch('[A-Za-z0-9_-]{40,80}', v['common'])
         and re.fullmatch('[A-Za-z0-9_-]{40,80}', v['key']), 'NEW_ISOLATED_COMMON_ONLY')
    private = directory(ROOT / 'work/s3-t3-stand/stands' / v['run'] / 'private')
    need(safe(c['namespace_config']['path']) == private / 'config.json'
         and safe(config_ref['path']).parent == private, 'ROOT_BINDING_IN_TEST_PRIVATE')
    bundle = read(c['bundle_manifest'])
    need(set(bundle) == {'purpose', 'root', 'dll', 'files'} and bundle['purpose'] == 'ROOT_COMMON_API_TEST_BUNDLE_V1'
         and bundle['dll'] == 'CommonServer.dll' and type(bundle['files']) is dict
         and {'CommonServer.dll', 'CommonServer.deps.json', 'CommonServer.runtimeconfig.json', 'schema.sql'} <= set(bundle['files'])
         and 4 <= len(bundle['files']) <= 64 and safe(bundle['root']).is_relative_to(ROOT / 'work'), 'PINNED_COMPLETE_COMMON_BUNDLE')
    need(all(type(p) is str and not Path(p).is_absolute() and '..' not in Path(p).parts
             and re.fullmatch('[0-9a-f]{64}', h) for p, h in bundle['files'].items()), 'BUNDLE_RELATIVE_PIN_MAP')
    out = private / ('targeted-common-api-' + uuid.uuid4().hex)
    started = time.monotonic()
    t = Test(c, v, bundle, started, out)
    t.pins()
    t.database_guard(True)
    save(private / 'Root-targeted-common-api.once.json', {'config_sha256': config_ref['sha256'], 'automatic_retry': False})
    out.mkdir(mode=0o700)
    failure, passed = None, False
    def interrupted(*_):
        raise RuntimeError('OWN_TEST_INTERRUPTED')
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGINT, interrupted)
    try:
        run_cases(t)
        t.database_guard(False)
        t.pins()
        need(time.monotonic() < t.deadline, 'EXEC165_DEADLINE')
        passed = True
    except BaseException as error:
        failure = code(error)
    finally:
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
        signal.signal(signal.SIGINT, signal.SIG_IGN)
        try:
            t.stop()
        except Exception as error:
            failure = failure or code(error)
        passed = passed and not t.cleanup_manual and not t.forced_kill
        failure = failure or ('OWN_COMMON_FORCED_KILL' if t.forced_kill else None)
        save(out / 'RESULTS.json', {'status': 'PASSED_TARGETED_API' if passed else 'FAILED_OR_UNVERIFIED',
             'failure': failure, 'checks': t.checks, 'stages': t.stages, 'HTTP_status_counts': t.histogram,
             'optional_case_alias_supported': t.alias_support,
             'elapsed_seconds': time.monotonic() - started, 'test_source_sha256': c['test_source']['sha256'],
             'bundle_manifest_sha256': c['bundle_manifest']['sha256'], 'common_DLL_sha256': bundle['files'][bundle['dll']],
             'same_real_loopback_IP': True, 'fake_IP_or_429_retry': False,
             'own_common_stopped': t.child is None or t.child.poll() is not None,
             'manual_Root_process_cleanup_required': t.cleanup_manual,
             'test_DB_retained_not_dropped': True, 'existing_load_or_soak_namespace_touched': False,
             'logical_IDs_tokens_passwords_rawlogs_in_results': False, 'game50_capacity_or_T3_PASS': False})
    print(json.dumps({'status': 'PASSED_TARGETED_API' if passed else 'FAILED_OR_UNVERIFIED',
                      'result': str(out / 'RESULTS.json'), 'failure': failure}))
    return int(not passed)


if __name__ == '__main__':
    try:
        result = main()
    except BaseException as error:
        print(json.dumps({'status': 'REFUSED', 'failure': code(error), 'actual_API_PASS_claimed': False}))
        result = 1
    raise SystemExit(result)
