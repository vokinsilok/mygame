#!/usr/bin/env python3
"""S3 QA backup/restore без wipe: новые роли/БД, typed equality, собственный runtime."""
import argparse
import base64
import contextlib
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import secrets
import select
import signal
import socket
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.request
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('s3_recovery_isolation', ROOT / 'tools/s3/isolated-world.py')
iso = importlib.util.module_from_spec(spec)
spec.loader.exec_module(iso)
PURPOSE = 'devgame-s3-recovery-v1'
DOCKER = ['docker', '--context', 'desktop-linux']
BUILD = ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64'
RELEASES = ROOT.parent / 'DevGame-local-s3-qa/releases'
PROFILE_HASH = 'fbee582889c3872ac082a4d5416a62d04199d45f51f969b5d4903f1f18128d11'
DOCUMENTS = ('economy', 'auction', 'society', 'storage', 'progress', 'administration', 'spawn')


def require(value, code):
    if not value:
        raise RuntimeError(code)


def label(value):
    require(isinstance(value, str) and re.fullmatch(r'[a-z0-9][a-z0-9-]{0,47}', value), 'RECOVERY_LABEL_INVALID')
    return value


def canonical(value):
    return json.dumps(value, sort_keys=True, separators=(',', ':'), ensure_ascii=False, allow_nan=False).encode()


def digest(value):
    return hashlib.sha256(canonical(value)).hexdigest()


def file_hash(path):
    hasher = hashlib.sha256()
    with path.open('rb') as stream:
        while block := stream.read(1048576):
            hasher.update(block)
    return hasher.hexdigest()


def write(path, value):
    iso.private_write(path, json.dumps(value, indent=2, ensure_ascii=False, allow_nan=False) + '\n')


def private_file(path, maximum=1048576):
    require(not any(item.is_symlink() for item in (path, *path.parents)), 'RECOVERY_SYMLINK_REJECTED')
    info = path.lstat()
    require(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
            and info.st_uid == os.getuid() and info.st_nlink == 1 and 0 < info.st_size <= maximum,
            'RECOVERY_PRIVATE_FILE_REJECTED')
    return path


def read_typed(path):
    private_file(path, 67108864)
    with path.open() as stream:
        return json.load(stream)


@contextlib.contextmanager
def lock(path):
    fd = os.open(path, os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    try:
        require(stat.S_IMODE(os.fstat(fd).st_mode) == 0o600 and os.fstat(fd).st_uid == os.getuid(), 'RECOVERY_LOCK_REJECTED')
        fcntl.flock(fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
        yield
    finally:
        os.close(fd)


def process(command, env=None, timeout=60, stdout=subprocess.PIPE):
    try:
        result = subprocess.run(command, env=env, stdout=stdout, stderr=subprocess.PIPE, timeout=timeout)
    except (OSError, subprocess.TimeoutExpired):
        raise RuntimeError('RECOVERY_TOOL_FAILED_OR_TIMEOUT') from None
    require(result.returncode == 0, 'RECOVERY_TOOL_FAILED')
    return result.stdout


def pg(values, which, statement):
    return iso.sql(55432, values[which + '_database'], values[which + '_database'], values[which], statement)


def marker(values, which):
    result = pg(values, which, "SELECT json_build_array(purpose,run_id::text,server_id::text,database_kind,current_database(),current_user) FROM devgame_s3_qa.isolation WHERE singleton=true")
    expected = [iso.PURPOSE, str(uuid.UUID(values['run_id'])), values['server'], which,
                values[which + '_database'], values[which + '_database']]
    require(json.loads(result) == expected, 'RECOVERY_DATABASE_MARKER_MISMATCH')


def source_values(name):
    values = iso.load(label(name))
    # Источник всегда исходный stand, а не другая восстановленная копия.
    require('recovery_purpose' not in values, 'RECOVERY_SOURCE_MUST_BE_ORIGINAL')
    return values


def ports_free(common_port, world_port):
    for family, kind, port in ((socket.AF_INET, socket.SOCK_STREAM, common_port),
                                (socket.AF_INET, socket.SOCK_DGRAM, world_port)):
        try:
            with socket.socket(family, kind) as probe:
                probe.bind(('127.0.0.1', port))
        except OSError:
            raise RuntimeError('RECOVERY_PORT_BUSY') from None


def source_stopped(values):
    # Caller держит исходный route lock: controller уже прошёл quit и не перезапустится.
    ports_free(5280, 7977)
    directory = iso.run_path(values['run'])
    paths = sorted(directory.glob('runtime-*.json'), key=lambda p: p.stat().st_mtime_ns)
    require(bool(paths), 'RECOVERY_SOURCE_RUNTIME_PROOF_MISSING')
    path = paths[-1]
    runtime = iso.read_json(path, private=True)
    require(runtime.get('run_id') == values['run_id'] and runtime.get('server_id') == values['server']
            and runtime.get('profile') == iso.PROFILE, 'RECOVERY_SOURCE_RUNTIME_MISMATCH')
    name = runtime.get('world_container', '')
    require(re.fullmatch(r'devgame-s3-qa-[0-9a-f]{12}', name), 'RECOVERY_SOURCE_CONTAINER_NAME')
    state = subprocess.run(DOCKER + ['inspect', name], capture_output=True, text=True, timeout=8)
    if state.returncode:
        require(re.search(r'no such (object|container)', state.stdout + state.stderr, re.I), 'RECOVERY_SOURCE_DOCKER_UNCONFIRMED')
    else:
        details = json.loads(state.stdout)[0]
        labels = details.get('Config', {}).get('Labels', {}) or {}
        require(details.get('Name') == '/' + name and labels.get('devgame.s3.qa') == iso.PURPOSE
                and labels.get('devgame.s3.run') == values['run_id']
                and labels.get('devgame.s3.owner') == runtime.get('world_owner')
                and details.get('Config', {}).get('Image') == runtime.get('world_image'), 'RECOVERY_SOURCE_OWNERSHIP_MISMATCH')
        require(not details.get('State', {}).get('Running'), 'RECOVERY_SOURCE_WORLD_RUNNING')
    log = Path(runtime['world_log'])
    require(log.parent == directory / 'logs', 'RECOVERY_SOURCE_LOG_PATH')
    private_file(log, 134217728)
    with log.open('rb') as stream:
        stream.seek(max(0, log.stat().st_size - 1048576))
        tail = stream.read().decode(errors='replace')
    stopped = tail.rfind('S1_SERVER_STOPPED')
    ready = tail.rfind('S1_SERVER_READY s3.0.0-dev')
    errors = ('S2_STOP_COMBAT_UNSAVED', 'S1_SHUTDOWN_PENDING_COMMIT', 'S2_STOP_SAVE_FAILED',
              'S2_STOCK_STOP_SAVE_FAILED', 'S1_STOP_ACK_PENDING_LEASE')
    require(stopped >= 0 and (ready < 0 or stopped > ready) and not any(code in tail for code in errors),
            'RECOVERY_SOURCE_GRACEFUL_STOP_UNCONFIRMED')
    return {'source_runtime_sha256': file_hash(path), 'source_stop_log_sha256': file_hash(log),
            'graceful_stop_confirmed': True, 'ports_free': [5280, 7977]}


def no_connections(values, cluster):
    common, world = values['common_database'], values['world_database']
    deadline = time.monotonic() + 5
    while True:
        count = iso.sql(55432, 's1_admin', 'postgres', cluster['admin'],
                        f"SELECT count(*) FROM pg_stat_activity WHERE datname IN ('{common}','{world}')")
        if count == '0':
            return
        require(time.monotonic() < deadline, 'RECOVERY_SOURCE_DATABASE_CONNECTIONS_ACTIVE')
        time.sleep(.1)


def table_metadata(values, which):
    # Прямые persisted row digests; raw credentials/payload/receipt не выходят из PostgreSQL.
    tables = json.loads(pg(values, which,
        "SELECT coalesce(json_agg(json_build_array(schemaname,tablename) ORDER BY schemaname,tablename),'[]'::json) FROM pg_tables WHERE schemaname IN ('public','devgame_world')"))
    result = {}
    for schema, table in tables:
        require(re.fullmatch(r'[a-z_][a-z0-9_]{0,62}', schema) and re.fullmatch(r'[a-z_][a-z0-9_]{0,62}', table), 'RECOVERY_TABLE_NAME')
        statement = ("SELECT json_build_object('rows',count(*),'sha256',encode(sha256(convert_to("
                     "coalesce(string_agg(h,'' ORDER BY h),''),'UTF8')),'hex')) FROM ("
                     f"SELECT encode(sha256(convert_to(to_jsonb(t)::text,'UTF8')),'hex') h FROM {schema}.{table} t) hashes")
        result[schema + '.' + table] = json.loads(pg(values, which, statement))
    return result


def fixture(values, arguments, deadline):
    require(time.monotonic() < deadline - 1, 'RECOVERY_READBACK_DEADLINE')
    raw = process(['dotnet', str(iso.FIXTURE)] + arguments, env=iso.child_environment(values),
                  timeout=max(1, min(30, deadline - time.monotonic())))
    report = json.loads(raw)
    require(report.get('purpose') == iso.PURPOSE and report.get('run_id') == values['run_id']
            and report.get('server_id') == values['server'], 'RECOVERY_TYPED_IDENTITY_MISMATCH')
    return report['result']


def capture(values, population):
    deadline = time.monotonic() + 240
    require(population.get('purpose') == iso.PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True,
            'RECOVERY_POPULATION_MARKER')
    rows = population.get('accounts', [])
    require(len(rows) == 50 and len({row['account_id'] for row in rows}) == 50
            and sorted(row['ordinal'] for row in rows) == list(range(50)), 'RECOVERY_POPULATION_COUNT')
    for which in ('common', 'world'):
        marker(values, which)
    characters = [fixture(values, ['inspect', '--account-id', row['account_id']], deadline)
                  for row in sorted(rows, key=lambda row: row['ordinal'])]
    documents = fixture(values, ['inspect-world'], deadline)['documents']
    require(len(documents) == 7 and {doc['name'] for doc in documents} == set(DOCUMENTS)
            and all(doc.get('persisted') is True and doc.get('FormatVersion') == 1 for doc in documents),
            'RECOVERY_TYPED_DOCUMENTS_MISSING')
    # Не мигрировать старые записи ради backup: fixture уже сверяет сохранённый
    # format с production decoder, а equality ниже включает исходные bytes/hash.
    require(all(type(character['format']) is int and 1 <= character['format'] <= 6
                for character in characters), 'RECOVERY_CHARACTER_FORMAT')
    uids = [item['uid'] for character in characters for item in character['snapshot']['items']]
    require(len(uids) == len(set(uids)), 'RECOVERY_CHARACTER_UID_DUPLICATE')
    tables = {which: table_metadata(values, which) for which in ('common', 'world')}
    require(tables['world'].get('devgame_world.characters', {}).get('rows') == 50
            and tables['common'].get('public.platform_accounts', {}).get('rows') == 50, 'RECOVERY_DATABASE_POPULATION_COUNT')
    receipts = int(pg(values, 'world', 'SELECT count(*) FROM devgame_world.operations WHERE world_receipt IS NOT NULL'))
    return {'characters': characters, 'documents': documents, 'tables': tables,
            'receipt_count': receipts, 'summary': {'characters': 50, 'named_documents': 7,
                'money_total': sum(row['snapshot']['money'] for row in characters),
                'character_item_uids': len(uids), 'character_uid_set_sha256': digest(sorted(uids)),
                'characters_typed_sha256': digest(characters), 'documents_typed_sha256': digest(documents),
                'tables_sha256': digest(tables), 'world_receipt_count': receipts}}


def backup_path(source, backup):
    return iso.run_path(label(source)) / 'private/recovery' / label(backup)


def backup(args):
    values = source_values(args.source_run)
    directory = iso.run_path(values['run'])
    with lock(directory / '.route.lock'), lock(directory / '.fixture.lock'):
        require(args.confirm_source_stopped, 'RECOVERY_EXPLICIT_FREEZE_REQUIRED')
        proof = source_stopped(values)
        cluster = iso.existing_cluster()
        no_connections(values, cluster)
        base = directory / 'private/recovery'
        iso.private_directory(base, True)
        target = backup_path(args.source_run, args.backup)
        require(not target.exists() and not target.is_symlink(), 'RECOVERY_BACKUP_EXISTS')
        iso.private_directory(target, True)
        population = iso.read_json(directory / 'private/population.json', private=True)
        before = capture(values, population)
        write(target / 'typed-source.json', before)
        manifest = {'purpose': PURPOSE, 'source_run': values['run'], 'source_run_id': values['run_id'],
                    'server': values['server'], 'backup': args.backup, 'complete': False,
                    'source_freeze': proof, 'dumps': {}, 'summary': before['summary']}
        write(target / 'backup.json', manifest)
        for which in ('common', 'world'):
            no_connections(values, cluster)
            output = target / (which + '.dump')
            fd = os.open(output, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
            with os.fdopen(fd, 'wb') as stream:
                process([str(iso.PG_BIN / 'pg_dump'), '--format=custom', '--no-owner', '--no-privileges',
                         '--lock-wait-timeout=10s'], env=iso.pg_environment(55432, values[which + '_database'],
                         values[which + '_database'], values[which]), stdout=stream, timeout=60)
            manifest['dumps'][which] = {'bytes': output.stat().st_size, 'sha256': file_hash(output)}
            iso.replace_private(target / 'backup.json', manifest)
        no_connections(values, cluster)
        after = capture(values, population)
        require(before == after, 'RECOVERY_SOURCE_CHANGED_DURING_BACKUP')
        source_stopped(values)
        manifest['complete'] = True
        iso.replace_private(target / 'backup.json', manifest)
        print('S3_RECOVERY_BACKUP_COMPLETE; typed50/doc7/source unchanged; private archive retained', flush=True)


def load_recovery(name, ready=True):
    name = label(name)
    directory = iso.run_path(name)
    for path in (iso.BASE, directory, directory / 'private'):
        iso.private_directory(path)
    values = iso.read_json(directory / 'private/config.json', private=True)
    run_id = values.get('run_id', '')
    require(values.get('purpose') == iso.PURPOSE and values.get('recovery_purpose') == PURPOSE
            and values.get('root') == str(ROOT) and values.get('run') == name
            and re.fullmatch(r'[0-9a-f]{32}', run_id) and values.get('port') == 55432
            and values.get('common_database') == 's3qa_' + run_id + '_common'
            and values.get('world_database') == 's3qa_' + run_id + '_world'
            and ((values.get('common_port'), values.get('world_port')) in ((5380, 8077), (5280, 7977)))
            and (not ready or values.get('ready') is True), 'RECOVERY_CONFIG_MISMATCH')
    source = source_values(values['source_run'])
    require(source['run_id'] == values.get('source_run_id') and source['server'] == values.get('server')
            and source['run_id'] != run_id and source['owner_account'] == values.get('owner_account')
            and source['foreign_server'] == values.get('foreign_server')
            and values.get('server') != iso.DEFAULT_SERVER, 'RECOVERY_SOURCE_IDENTITY_MISMATCH')
    for key in ('common', 'world', 'key'):
        require(isinstance(values.get(key), str) and re.fullmatch(r'[A-Za-z0-9_-]{40,80}', values[key]), 'RECOVERY_SECRET_INVALID')
    require((values.get('common_port') == 5280) == (values.get('reuse_source_ports') is True), 'RECOVERY_PORT_MODE_MISMATCH')
    return values, source


def restore(args):
    source = source_values(args.source_run)
    source_dir = iso.run_path(source['run'])
    backup_dir = backup_path(args.source_run, args.backup)
    iso.private_directory(backup_dir)
    manifest = iso.read_json(backup_dir / 'backup.json', private=True)
    require(manifest.get('purpose') == PURPOSE and manifest.get('complete') is True
            and manifest.get('source_run_id') == source['run_id'] and manifest.get('server') == source['server'], 'RECOVERY_BACKUP_MANIFEST_MISMATCH')
    expected = read_typed(backup_dir / 'typed-source.json')
    require(expected.get('summary') == manifest.get('summary'), 'RECOVERY_BASELINE_MISMATCH')
    for which in ('common', 'world'):
        path = private_file(backup_dir / (which + '.dump'), 10737418240)
        require(path.stat().st_size == manifest['dumps'][which]['bytes']
                and file_hash(path) == manifest['dumps'][which]['sha256'], 'RECOVERY_DUMP_HASH_MISMATCH')
    name = label(args.recovery_run)
    require(name != source['run'], 'RECOVERY_TARGET_IS_SOURCE')
    target = iso.run_path(name)
    require(not target.exists() and not target.is_symlink(), 'RECOVERY_TARGET_EXISTS')
    with contextlib.ExitStack() as stack:
        if args.reuse_source_ports:
            stack.enter_context(lock(source_dir / '.route.lock'))
            source_stopped(source)
        cluster = iso.existing_cluster()
        iso.private_directory(target, True)
        stack.enter_context(lock(target / '.route.lock'))
        for part in ('private', 'evidence', 'logs'):
            iso.private_directory(target / part, True)
        run_id = uuid.uuid4().hex
        values = {**source, 'run': name, 'run_id': run_id,
                  'recovery_purpose': PURPOSE, 'source_run': source['run'], 'source_run_id': source['run_id'],
                  'source_backup': args.backup, 'reuse_source_ports': args.reuse_source_ports,
                  'common_port': 5280 if args.reuse_source_ports else 5380,
                  'world_port': 7977 if args.reuse_source_ports else 8077,
                  'common_database': 's3qa_' + run_id + '_common', 'world_database': 's3qa_' + run_id + '_world',
                  'common': secrets.token_urlsafe(36), 'world': secrets.token_urlsafe(36),
                  'key': secrets.token_urlsafe(48), 'ready': False}
        write(target / 'private/config.json', values)
        admin = lambda statement: iso.sql(55432, 's1_admin', 'postgres', cluster['admin'], statement, True)
        for which in ('common', 'world'):
            database = values[which + '_database']
            require(admin(f"SELECT EXISTS(SELECT 1 FROM pg_roles WHERE rolname='{database}') OR EXISTS(SELECT 1 FROM pg_database WHERE datname='{database}')") == 'f', 'RECOVERY_NEW_NAME_COLLISION')
            admin(f"CREATE ROLE {database} LOGIN PASSWORD '{values[which]}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION")
            admin(f'CREATE DATABASE {database} OWNER {database}')
            admin(f'REVOKE ALL ON DATABASE {database} FROM PUBLIC; GRANT CONNECT ON DATABASE {database} TO {database}')
            process([str(iso.PG_BIN / 'pg_restore'), '--dbname=' + database, '--no-owner', '--no-privileges',
                     '--exit-on-error', '--single-transaction', '--exclude-schema=devgame_s3_qa',
                     str(backup_dir / (which + '.dump'))], env=iso.pg_environment(55432, database, database, values[which]), timeout=60)
            pg(values, which, f'REVOKE ALL ON SCHEMA public FROM PUBLIC; GRANT ALL ON SCHEMA public TO {database}')
            pg(values, which, "CREATE SCHEMA IF NOT EXISTS devgame_s3_qa; CREATE TABLE devgame_s3_qa.isolation(singleton boolean PRIMARY KEY CHECK(singleton),purpose text NOT NULL,run_id uuid NOT NULL,server_id uuid NOT NULL,database_kind text NOT NULL);"
               f"INSERT INTO devgame_s3_qa.isolation VALUES(true,'{iso.PURPOSE}','{uuid.UUID(run_id)}','{values['server']}','{which}');")
        population = iso.read_json(source_dir / 'private/population.json', private=True)
        require(population.get('run_id') == source['run_id'] and population.get('server_id') == source['server'], 'RECOVERY_SOURCE_POPULATION_MISMATCH')
        population = {**population, 'run_id': run_id, 'recovered_from_run_id': source['run_id']}
        write(target / 'private/population.json', population)
        for index in range(50):
            credential = source_dir / 'private' / f'client-{index:02}.json'
            private_file(credential, 2048)
            record = iso.read_json(credential, private=True)
            require(set(record) == {'login', 'email', 'password'}, 'RECOVERY_CREDENTIAL_SCHEMA')
            write(target / 'private' / f'client-{index:02}.json', record)
        actual = capture(values, population)
        write(target / 'private/typed-restored.json', actual)
        require(expected == actual, 'RECOVERY_RESTORED_EQUALITY_FAILED')
        values['ready'] = True
        iso.replace_private(target / 'private/config.json', values)
        report = {'purpose': PURPOSE, 'source_run': source['run'], 'source_run_id': source['run_id'],
                  'run': name, 'run_id': run_id, 'server_id': values['server'],
                  'common_port': values['common_port'], 'world_port': values['world_port'],
                  'new_database_roles': True, 'source_data_deleted': False,
                  'typed_equality': True, 'all_persisted_table_digests_equal': True, 'summary': actual['summary'],
                  'runtime_checked': False, 'native_login_route_checked': False, 't3_passed': False}
        write(target / 'evidence/restore-equality.json', report)
        write(target / 'manifest.json', {**iso.public_manifest(values), 'recovery_purpose': PURPOSE,
                                         'source_run': source['run'], 'restored_equal_before_runtime': True})
        print('S3_RECOVERY_RESTORE_EQUAL; new run=' + name + '; typed50/doc7/UID/money/receipts preserved; runtime not checked', flush=True)


def environment(values, container=False):
    env = iso.environment(values, container)
    common = values['common_port']
    env.update(DEVGAME_COMMON_URL=f'http://host.docker.internal:{common}' if container else f'http://127.0.0.1:{common}',
               ASPNETCORE_URLS=f'http://127.0.0.1:{common}', DEVGAME_WORLD_PORT=str(values['world_port']))
    return env


def child_environment(values):
    result = {key: value for key, value in os.environ.items() if not key.startswith(('DEVGAME_', 'PG', 'ASPNETCORE_'))}
    result.update(environment(values))
    return result


def api(values, path, body=None, token=None):
    require(re.fullmatch(r'[a-z0-9/-]{1,64}', path), 'RECOVERY_API_PATH')
    headers = {'Content-Type': 'application/json'}
    if token:
        headers['Authorization'] = 'Bearer ' + token
    request = urllib.request.Request(f"http://127.0.0.1:{values['common_port']}/s1/v1/" + path,
                                    data=None if body is None else canonical(body), headers=headers)
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        with opener.open(request, timeout=8) as response:
            raw = response.read(1048576)
            return json.loads(raw) if raw else None
    except Exception:
        raise RuntimeError('RECOVERY_API_FAILED') from None


def common_owned(values):
    request = urllib.request.Request(f"http://127.0.0.1:{values['common_port']}/s1/v1/server/heartbeat",
        data=canonical({'server_id': values['server'], 'capacity': 0, 'online': 0,
                        'profile_version': iso.PROFILE, 'protocol_version': 's1-v1'}),
        headers={'Content-Type': 'application/json', 'X-Server-Key': values['key']})
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        opener.open(request, timeout=5).close()
    except urllib.error.HTTPError as error:
        if error.code == 400 and json.loads(error.read(4096)).get('error') == 'HEARTBEAT_INVALID':
            return
    except Exception:
        pass
    raise RuntimeError('RECOVERY_COMMON_OWNERSHIP_UNCONFIRMED')


class Route:
    def __init__(self, values):
        self.values = values
        self.directory = iso.run_path(values['run'])
        self.common = self.world = None
        self.owner = secrets.token_hex(12)
        self.name = 'devgame-s3-recovery-' + secrets.token_hex(6)
        self.session = time.strftime('%Y%m%d-%H%M%S') + '-' + secrets.token_hex(4)
        self.count = 0
        self.image = iso.read_json(ROOT / 'tools/s1/runtime-image.arm64.lock.json')['image_id']
        require(process(DOCKER + ['image', 'inspect', self.image, '--format', '{{.Id}}']).decode().strip() == self.image,
                'RECOVERY_IMAGE_MISMATCH')

    def spawn(self, command, env, name):
        self.count += 1
        path = self.directory / 'logs' / (self.session + '-' + str(self.count) + '-' + name + '.log')
        fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'wb') as stream:
            result = subprocess.Popen(command, env=env, stdout=stream, stderr=subprocess.STDOUT, start_new_session=True)
        return result, path

    def start_common(self):
        if self.common and self.common.poll() is None:
            return
        with socket.socket() as probe:
            require(probe.connect_ex(('127.0.0.1', self.values['common_port'])) != 0, 'RECOVERY_COMMON_PORT_BUSY')
        env = child_environment(self.values)
        env['DEVGAME_RELEASE_ROOT'] = str(RELEASES)
        self.common, _ = self.spawn(['dotnet', str(ROOT / 'apps/common-server/bin/Release/net10.0/CommonServer.dll')], env, 'common')
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            require(self.common.poll() is None, 'RECOVERY_COMMON_EXITED')
            try:
                compatible = api(self.values, 'releases/current')['compatibility']
                require(compatible.get('profile_revision') == iso.PROFILE
                        and compatible.get('profile_id') == 's3' and compatible.get('profile_sha256') == PROFILE_HASH,
                        'RECOVERY_RELEASE_PROFILE_MISMATCH')
                common_owned(self.values)
                print('S3_RECOVERY_COMMON_READY', flush=True)
                return
            except RuntimeError:
                time.sleep(.2)
        raise RuntimeError('RECOVERY_COMMON_TIMEOUT')

    def start_world(self):
        if self.world and self.world.poll() is None:
            return
        binary = BUILD / 'DevGameS1Server'
        require(binary.is_file() and not binary.is_symlink() and os.access(binary, os.X_OK), 'RECOVERY_LINUX_BUNDLE_MISSING')
        with binary.open('rb') as stream:
            header = stream.read(20)
        require(header[:5] == b'\x7fELF\x02' and int.from_bytes(header[18:20], 'little') == 183
                and (BUILD / 'UnityPlayer.so').is_file() and (BUILD / 'DevGameS1Server_Data').is_dir(), 'RECOVERY_LINUX_BUNDLE_INVALID')
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
            probe.bind(('127.0.0.1', self.values['world_port']))
        env = environment(self.values, True)
        for key in ('DEVGAME_PLATFORM_DB', 'ASPNETCORE_URLS'):
            env.pop(key, None)
        env.update(DEVGAME_GAME_BIND='0.0.0.0', DEVGAME_GAME_PORT='7777', DEVGAME_LOCAL_CONTAINER='1')
        transport = ROOT.parent / 'DevGame-local-s2/transport'
        iso.private_directory(transport)
        for file, key in (('server-cert.pem', 'DEVGAME_S2_TLS_CERTIFICATE_BASE64'),
                          ('server-key.pem', 'DEVGAME_S2_TLS_PRIVATE_KEY_BASE64')):
            path = private_file(transport / file, 65536)
            env[key] = base64.b64encode(path.read_bytes()).decode('ascii')
        private = self.directory / 'private' / ('.recovery-env-' + secrets.token_hex(8))
        require(not any('\n' in str(value) or '\r' in str(value) for value in env.values()), 'RECOVERY_ENV_MULTILINE')
        iso.private_write(private, ''.join(key + '=' + str(value) + '\n' for key, value in env.items()))
        command = DOCKER + ['run', '--rm', '--init', '--sig-proxy=false', '--platform', 'linux/arm64',
            '--name', self.name, '--label', 'devgame.s3.recovery=' + PURPOSE,
            '--label', 'devgame.s3.run=' + self.values['run_id'], '--label', 'devgame.s3.owner=' + self.owner,
            '--cap-drop', 'ALL', '--security-opt', 'no-new-privileges', '--read-only', '--tmpfs', '/tmp:rw,nosuid,size=256m',
            '--publish', f"127.0.0.1:{self.values['world_port']}:7777/udp", '--env-file', str(private),
            '--mount', 'type=bind,src=' + str(BUILD) + ',dst=/game,readonly', self.image, '--s1-server']
        try:
            self.world, path = self.spawn(command, child_environment(self.values), 'world')
            deadline = time.monotonic() + 60
            while time.monotonic() < deadline:
                require(self.world.poll() is None, 'RECOVERY_WORLD_EXITED')
                with path.open('rb') as stream:
                    stream.seek(max(0, path.stat().st_size - 131072))
                    tail = stream.read().decode(errors='replace')
                require('S1_SERVER_BOOT_FAILED' not in tail, 'RECOVERY_WORLD_BOOT_FAILED')
                if 'S1_SERVER_READY s3.0.0-dev' in tail:
                    report = {'purpose': PURPOSE, 'run_id': self.values['run_id'], 'server_id': self.values['server'],
                        'world_container': self.name, 'world_owner': self.owner, 'world_image': self.image,
                        'world_log': str(path), 'common_pid': self.common.pid if self.common else None,
                        'world_pid': self.world.pid, 'profile': iso.PROFILE, 'runtime_ready': True,
                        'native_login_route_checked': False, 'source_data_deleted': False}
                    write(self.directory / 'evidence' / ('recovery-runtime-' + self.session + '-' + str(self.count) + '.json'), report)
                    print('S3_RECOVERY_WORLD_READY s3.0.0-dev; backup runtime boot only; NGO verified by native probe', flush=True)
                    return
                time.sleep(.2)
            raise RuntimeError('RECOVERY_WORLD_TIMEOUT')
        finally:
            private.unlink(missing_ok=True)

    def owned(self):
        result = subprocess.run(DOCKER + ['inspect', self.name], capture_output=True, text=True, timeout=5)
        if result.returncode:
            require(re.search(r'no such (object|container)', result.stdout + result.stderr, re.I), 'RECOVERY_WORLD_OWNERSHIP_UNCONFIRMED')
            return None
        state = json.loads(result.stdout)[0]
        labels = state.get('Config', {}).get('Labels', {}) or {}
        require(state.get('Name') == '/' + self.name and state.get('Config', {}).get('Image') == self.image
                and labels.get('devgame.s3.recovery') == PURPOSE
                and labels.get('devgame.s3.run') == self.values['run_id']
                and labels.get('devgame.s3.owner') == self.owner, 'RECOVERY_FOREIGN_CONTAINER_RETAINED')
        return state

    def stop_world(self):
        state = self.owned()
        if state and state.get('State', {}).get('Running'):
            target = state['Id']
            try:
                process(DOCKER + ['exec', target, '/bin/sh', '-c', 'touch /tmp/devgame-s1.stop'], timeout=5)
                deadline = time.monotonic() + 15
            except RuntimeError:
                deadline = time.monotonic()
            while time.monotonic() < deadline:
                state = self.owned()
                if not state or not state.get('State', {}).get('Running'):
                    break
                time.sleep(.25)
            else:
                state = self.owned()
                if state and state['Id'] == target:
                    process(DOCKER + ['stop', '--timeout', '10', target], timeout=15)
        if self.world and self.world.poll() is None:
            self.world.wait(timeout=20)
        state = self.owned()
        require(not state or not state.get('State', {}).get('Running'), 'RECOVERY_WORLD_STOP_UNCONFIRMED')
        print('S3_RECOVERY_WORLD_STOPPED; source/backup/DB retained', flush=True)

    def stop_common(self):
        if self.common and self.common.poll() is None:
            self.common.terminate()
            self.common.wait(timeout=15)
        print('S3_RECOVERY_COMMON_STOPPED', flush=True)

    def command(self, command):
        if command == 'world-restart':
            self.stop_world()
            self.start_world()
        elif command == 'world-stop':
            self.stop_world()
        elif command == 'world-start':
            self.start_world()
        elif command == 'common-stop':
            self.stop_common()
        elif command == 'common-start':
            self.start_common()
        elif command == 'up':
            self.start_common()
            self.start_world()
        elif command == 'status':
            print('S3_RECOVERY_STATUS common=' + str(bool(self.common and self.common.poll() is None))
                  + ' world=' + str(bool(self.world and self.world.poll() is None)), flush=True)
        else:
            raise RuntimeError('RECOVERY_COMMAND_INVALID')

    def close(self):
        try:
            self.stop_world()
        finally:
            self.stop_common()


def up(args):
    values, source = load_recovery(args.recovery_run)
    directory = iso.run_path(values['run'])
    with contextlib.ExitStack() as stack:
        if values['reuse_source_ports']:
            stack.enter_context(lock(iso.run_path(source['run']) / '.route.lock'))
            source_stopped(source)
        stack.enter_context(lock(directory / '.route.lock'))
        ports_free(values['common_port'], values['world_port'])
        for which in ('common', 'world'):
            marker(values, which)
        route = Route(values)
        try:
            route.start_common()
            route.start_world()
            print('S3_RECOVERY_ROUTE_READY; stdin up/world-restart/world-stop/world-start/common-stop/common-start/status/quit', flush=True)
            while True:
                ready, _, _ = select.select([sys.stdin], [], [], .2)
                if ready:
                    line = sys.stdin.readline()
                    if not line or line.strip() == 'quit':
                        break
                    route.command(line.strip())
        finally:
            route.close()


def login_check(args):
    values, _ = load_recovery(args.recovery_run)
    common_owned(values)
    private = iso.run_path(values['run']) / 'private'
    population = iso.read_json(private / 'population.json', private=True)
    row = next(item for item in population['accounts'] if item['ordinal'] == args.ordinal)
    credential = iso.read_json(private / f'client-{args.ordinal:02}.json', private=True)
    result = api(values, 'login', {key: credential[key] for key in ('login', 'password')})
    token = result.get('access_token')
    require(isinstance(token, str), 'RECOVERY_LOGIN_TOKEN_MISSING')
    try:
        require(result.get('account_id') == row['account_id'], 'RECOVERY_LOGIN_IDENTITY')
        deadline = time.monotonic() + 20
        while True:
            servers = api(values, 'catalog', token=token).get('servers', [])
            require(len(servers) == 1 and servers[0].get('server_id') == values['server']
                    and servers[0].get('host') == '127.0.0.1' and servers[0].get('port') == values['world_port']
                    and servers[0].get('profile_version') == iso.PROFILE, 'RECOVERY_LOGIN_CATALOG_MISMATCH')
            if servers[0].get('available') is True:
                break
            require(time.monotonic() < deadline, 'RECOVERY_RESTORED_WORLD_UNAVAILABLE')
            time.sleep(.2)
        report = {'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
                  'ordinal': args.ordinal, 'account_id': row['account_id'], 'login_api_confirmed': True,
                  'restored_world_available': True, 'native_admission_or_route_checked': False}
    finally:
        api(values, 'logout', {}, token)
    path = iso.run_path(values['run']) / 'evidence' / ('recovery-login-' + secrets.token_hex(6) + '.json')
    write(path, report)
    print('S3_RECOVERY_LOGIN_API_CONFIRMED; native gameplay route not checked', flush=True)


def compare(args):
    values, source = load_recovery(args.recovery_run)
    directory = iso.run_path(values['run'])
    # Только до runtime: после появления новых операций равенство с frozen backup не требуется.
    with lock(directory / '.route.lock'), lock(directory / '.fixture.lock'):
        ports_free(values['common_port'], values['world_port'])
        expected = read_typed(backup_path(source['run'], values['source_backup']) / 'typed-source.json')
        population = iso.read_json(directory / 'private/population.json', private=True)
        actual = capture(values, population)
        require(actual == expected, 'RECOVERY_COMPARISON_DIFFERENT_FROM_FROZEN_BACKUP')
        print('S3_RECOVERY_COMPARE_EQUAL typed50/doc7/all row digests', flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='action', required=True)
    backup_parser = commands.add_parser('backup')
    backup_parser.add_argument('--source-run', required=True)
    backup_parser.add_argument('--backup', required=True)
    backup_parser.add_argument('--confirm-source-stopped', action='store_true')
    restore_parser = commands.add_parser('restore')
    restore_parser.add_argument('--source-run', required=True)
    restore_parser.add_argument('--backup', required=True)
    restore_parser.add_argument('--recovery-run', required=True)
    restore_parser.add_argument('--reuse-source-ports', action='store_true')
    for action in ('up', 'compare', 'login-check', 'profile'):
        command = commands.add_parser(action)
        command.add_argument('--recovery-run', required=True)
        if action == 'login-check':
            command.add_argument('--ordinal', type=int, choices=range(50), default=0)
    args = parser.parse_args()
    if args.action == 'backup':
        backup(args)
    elif args.action == 'restore':
        restore(args)
    elif args.action == 'up':
        up(args)
    elif args.action == 'compare':
        compare(args)
    elif args.action == 'login-check':
        login_check(args)
    else:
        values, _ = load_recovery(args.recovery_run)
        print(json.dumps({**iso.public_manifest(values), 'recovery_purpose': PURPOSE,
                          'source_run': values['source_run'], 'reuse_source_ports': values['reuse_source_ports']}, indent=2))


if __name__ == '__main__':
    for signum in (signal.SIGTERM, signal.SIGHUP):
        signal.signal(signum, lambda *_: (_ for _ in ()).throw(KeyboardInterrupt()))
    try:
        main()
    except KeyboardInterrupt:
        print('S3_RECOVERY_INTERRUPTED; source/dumps/DB retained', file=sys.stderr)
        raise SystemExit(130)
    except Exception as error:
        print('S3_RECOVERY_FAILED ' + (str(error) if isinstance(error, RuntimeError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
