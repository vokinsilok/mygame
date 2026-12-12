#!/usr/bin/env python3
"""Root: проверка уже запущенного common в ещё не засеянном fresh namespace."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import selectors
import signal
import stat
import subprocess
import sys
import time
import uuid


ROOT = Path('/Users/vokinsilok/DevGame')
RUNS = ('t3-load-meshy-r1', 't3-soak-meshy-r1')
PURPOSE = 'devgame-s3-qa-v1'
PROOF_PURPOSE = 'devgame-s3-fresh-load-common-ready-v1'
ISOLATION = ROOT / 'tools/s3/isolated-world.py'
ISOLATION_SHA256 = '308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3'
COMMON_DLL = ROOT / 'apps/common-server/bin/Release/net10.0/CommonServer.dll'
OUTPUT_LIMIT = 64 * 1024
PROCESS_LIMIT_SECONDS = 15
WHOLE_LIMIT_SECONDS = 60
WORK_LIMIT_SECONDS = 57  # Резерв до 2s для reap только своего readonly subprocess.
NATIVE_NAMES = frozenset(('DevGameS3', 'DevGameS3.exe', 'DevGameS1Server', 'DevGameS3Server'))
HEAVY_NAMES = frozenset(('Unity', 'UnityEditor', 'UnityShaderCompiler', 'AssetImportWorker',
                         'bee_backend', 'il2cpp', 'blender', 'Blender', 'ffmpeg', 'xcodebuild'))


class Refused(Exception):
    pass


class StrictParser(argparse.ArgumentParser):
    def error(self, message):
        raise Refused('CLI_ARGUMENTS')


def need(condition, code):
    if not condition:
        raise Refused(code)


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        need(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result


def sha_file(path):
    need(not any(p.is_symlink() for p in (path, *path.parents)), 'NO_SYMLINK_SOURCE')
    need(path.is_file() and path.stat().st_size <= 1024 * 1024, 'BOUNDED_SOURCE_FILE')
    return hashlib.sha256(path.read_bytes()).hexdigest()


def remaining(deadline):
    seconds = deadline - time.monotonic()
    need(seconds > 0, 'WHOLE60_TIMEOUT')
    return seconds


def read_command(command, environment, deadline, timeout=PROCESS_LIMIT_SECONDS,
                 payload=None, allowed_codes=(0,)):
    """Только фиксированные readonly argv; общий stdout+stderr ограничен во время чтения."""
    process_deadline = time.monotonic() + min(timeout, remaining(deadline))
    output = {'stdout': bytearray(), 'stderr': bytearray()}
    process = subprocess.Popen(command, stdin=subprocess.PIPE if payload is not None else subprocess.DEVNULL,
                               stdout=subprocess.PIPE, stderr=subprocess.PIPE, env=environment,
                               close_fds=True)
    try:
        if payload is not None:
            need(len(payload) <= 8192, 'BOUNDED_SQL_INPUT')
            process.stdin.write(payload)
            process.stdin.close()
        with selectors.DefaultSelector() as selector:
            selector.register(process.stdout, selectors.EVENT_READ, 'stdout')
            selector.register(process.stderr, selectors.EVENT_READ, 'stderr')
            while selector.get_map():
                wait = min(process_deadline, deadline) - time.monotonic()
                need(wait > 0, 'READ_PROCESS_TIMEOUT')
                for key, _ in selector.select(min(wait, .2)):
                    chunk = os.read(key.fileobj.fileno(), 8192)
                    if not chunk:
                        selector.unregister(key.fileobj)
                        continue
                    output[key.data].extend(chunk)
                    need(sum(map(len, output.values())) <= OUTPUT_LIMIT, 'READ_OUTPUT64K')
            wait = min(process_deadline, deadline) - time.monotonic()
            need(wait > 0, 'READ_PROCESS_TIMEOUT')
            process.wait(timeout=wait)
        need(process.returncode in allowed_codes, 'READ_PROCESS_FAILED')
        return bytes(output['stdout']), bytes(output['stderr']), process.returncode
    finally:
        if process.poll() is None:
            process.kill()  # Только созданная здесь команда чтения; не common/world/чужой PID.
        try:
            process.wait(timeout=2)
        finally:
            for pipe in (process.stdin, process.stdout, process.stderr):
                if pipe is not None:
                    pipe.close()


def fresh_config(iso, args, expected_values=None):
    values = iso.load(args.run)
    need(values.get('purpose') == PURPOSE and values.get('root') == str(ROOT)
         and values.get('run') == args.run and values.get('ready') is True
         and values.get('run_id') == args.expected_run_id
         and values.get('server') == args.expected_server, 'EXACT_FRESH_NAMESPACE')
    need(values.get('initial_profile', 'baseline') == 'baseline'
         and values.get('owner_account') is None
         and values.get('sustain_supplies', False) is False, 'FRESH_DEFAULT_NO_OWNER_NO_SUSTAIN')
    need(not any(key.startswith('load_sites') or key in ('population', 'client_credentials')
                 for key in values), 'NO_PREPARED_CONFIG_FIELDS')
    stand = iso.run_path(args.run)
    need(stand == ROOT / 'work/s3-t3-stand/stands' / args.run, 'EXACT_STAND_PATH')
    # Только первые два уровня известного stand; никаких обходов других namespaces/кэшей.
    seen = 0
    for directory in (stand, stand / 'private', stand / 'evidence', stand / 'logs'):
        if not directory.exists():
            need(directory != stand / 'private' and not directory.is_symlink(), 'FRESH_PRIVATE_EXISTS')
            continue
        need(directory.is_dir() and not any(p.is_symlink() for p in (directory, *directory.parents)),
             'REAL_FRESH_DIRECTORIES')
        for child in directory.iterdir():
            seen += 1
            need(seen <= 256, 'FRESH_DIRECTORY_ENTRIES256')
            name = child.name.lower()
            need(not child.is_symlink(), 'NO_FRESH_ENTRY_SYMLINK')
            need(name not in ('population.json', 'load-sites.json', 'population-seed.json')
                 and not (name.startswith('client-') and name.endswith('.json'))
                 and not name.startswith('native-') and 'once' not in name,
                 'NO_POPULATION_LAYOUT_CREDENTIALS_NATIVE_OR_ONCE')
    if expected_values is not None:
        need(values == expected_values, 'FRESH_CONFIG_UNCHANGED')
    return values, stand


def common_listener(environment, deadline):
    raw, _, _ = read_command(['lsof', '-nP', '-a', '-iTCP:5280', '-sTCP:LISTEN', '-Fpn'],
                             environment, deadline, timeout=5)
    pids, endpoints = set(), set()
    for line in raw.decode('utf-8').splitlines():
        if line.startswith('p') and line[1:].isdigit():
            pids.add(int(line[1:]))
        elif line.startswith('n'):
            endpoints.add(line[1:])
        elif line.startswith('f') and line[1:].isdigit():
            pass  # lsof -F always includes the numeric file-descriptor field.
        else:
            raise Refused('COMMON_LISTENER_FIELDS')
    need(len(pids) == 1 and min(pids) > 1 and endpoints == {'127.0.0.1:5280'},
         'ONE_EXACT_LOOPBACK_COMMON_LISTENER')
    return next(iter(pids))


def common_snapshot(pid, environment, deadline):
    # Дословно тот же raw SHA, который затем проверяет fresh population wrapper.
    raw, _, _ = read_command(['ps', '-ww', '-p', str(pid), '-o', 'uid=', '-o', 'lstart=',
                             '-o', 'command='], environment, deadline, timeout=5)
    need(0 < len(raw) <= 16384 and len(raw.splitlines()) == 1, 'COMMON_PS_SINGLE_BOUNDED')
    fields = raw.decode('utf-8').strip().split(None, 6)
    need(len(fields) == 7 and fields[0].isdigit() and int(fields[0]) == os.getuid(),
         'COMMON_PROCESS_OWN_UID')
    time.strptime(' '.join(fields[1:6]), '%a %b %d %H:%M:%S %Y')
    argv = fields[6].split()
    need(len(argv) == 2 and argv[1] == str(COMMON_DLL)
         and (argv[0] == 'dotnet' or (Path(argv[0]).is_absolute() and Path(argv[0]).name == 'dotnet')),
         'EXACT_COMMON_DLL_NO_EXTRA_ARGUMENTS')
    return hashlib.sha256(raw).hexdigest()


def clear_window(run_id, environment, deadline):
    raw, _, _ = read_command(['ps', '-ww', '-axo', 'pid=,uid=,comm='], environment, deadline, timeout=5)
    native_count = heavy_count = process_count = 0
    own_process_seen = False
    for line in raw.decode('utf-8').splitlines():
        fields = line.strip().split(None, 2)
        need(len(fields) == 3 and fields[0].isdigit() and fields[1].isdigit(), 'GLOBAL_PS_FIELDS')
        process_count += 1
        if int(fields[0]) == os.getpid() and int(fields[1]) == os.getuid():
            own_process_seen = True
        name = Path(fields[2]).name
        native_count += name in NATIVE_NAMES
        heavy_count += name in HEAVY_NAMES
    need(process_count > 0 and own_process_seen, 'GLOBAL_PS_INCLUDES_OWN_PROCESS')
    need(native_count == 0 and heavy_count == 0, 'NO_GLOBAL_NATIVE_EDITOR_OR_KNOWN_HEAVY')
    docker = ['docker', '--context', 'desktop-linux', 'ps', '--all', '--quiet', '--no-trunc']
    # Оба label scopes: все собственные QA worlds и точный run даже при неверном purpose.
    for label in ('devgame.s3.qa=' + PURPOSE, 'devgame.s3.run=' + run_id):
        containers, _, _ = read_command(docker + ['--filter', 'label=' + label], environment,
                                        deadline, timeout=10)
        need(not containers.strip(), 'NO_OWNED_WORLD_CONTAINER_ANY_STATE')
    udp, _, udp_code = read_command(['lsof', '-nP', '-a', '-iUDP:7977', '-Fp'], environment,
                                    deadline, timeout=5, allowed_codes=(0, 1))
    need(udp_code == 1 and not udp.strip(), 'WORLD_UDP7977_UNUSED')
    return {'native_count': native_count, 'known_heavy_process_count': heavy_count,
            'observed_process_count': process_count,
            'global_process_snapshot_sha256': hashlib.sha256(raw).hexdigest(),
            'owned_world_container_count': 0, 'world_udp7977_unused': True}


def capture_database(iso, values, kind, deadline):
    tables = ({'accounts': 'public.platform_accounts', 'leases': 'public.platform_leases',
               'snapshots': 'public.platform_snapshots'} if kind == 'common' else
              {'characters': 'devgame_world.characters', 'entities': 'devgame_world.entities',
               'operations': 'devgame_world.operations', 'identities': 'devgame_world.identities',
               'resource_generations': 'devgame_world.resource_generations'})
    counts = ','.join("'" + label + "',(SELECT count(*) FROM " + table + ')'
                      for label, table in tables.items())
    marker = ("'marker_count',(SELECT count(*) FROM devgame_s3_qa.isolation),"
              "'marker',(SELECT row_to_json(m) FROM (SELECT purpose,run_id::text,"
              "server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)m)")
    query = ("BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;"
             "SET LOCAL statement_timeout='5000ms';SET LOCAL lock_timeout='5000ms';"
             "SELECT json_build_object('default_transaction_read_only',"
             "current_setting('default_transaction_read_only'),'transaction_read_only',"
             "current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),"
             "'database',current_database(),'role',current_user,'captured_at',current_timestamp,"
             + marker + ",'counts',json_build_object(" + counts + '));ROLLBACK;')
    db = 's3qa_' + values['run_id'] + '_' + kind
    need(values[kind + '_database'] == db, 'EXACT_DATABASE_BEFORE_SQL')
    pg_environment = iso.pg_environment(55432, db, db, values[kind])
    pg_environment.update(LC_ALL='C', PGCONNECT_TIMEOUT='5',
                          PGOPTIONS='-c default_transaction_read_only=on -c statement_timeout=5000 '
                                    '-c lock_timeout=5000 -c idle_in_transaction_session_timeout=5000')
    raw, _, _ = read_command([str(iso.PG_BIN / 'psql'), '-X', '-v', 'ON_ERROR_STOP=1', '-Atq'],
                             pg_environment, deadline, payload=query.encode('utf-8'))
    row = json.loads(raw, object_pairs_hook=unique_object)
    need(row.get('default_transaction_read_only') == row.get('transaction_read_only') == 'on'
         and row.get('isolation') == 'repeatable read', 'ACTUAL_STARTUP_AND_TRANSACTION_RO_RR')
    need(row.get('database') == row.get('role') == db
         and type(row.get('marker_count')) is int and row['marker_count'] == 1
         and row.get('marker') == {'purpose': PURPOSE, 'run_id': str(uuid.UUID(values['run_id'])),
                                   'server_id': values['server'], 'database_kind': kind},
         'EXACT_DATABASE_ROLE_AND_ISOLATION_MARKER')
    need(type(row.get('counts')) is dict and set(row['counts']) == set(tables)
         and all(type(value) is int and value == 0 for value in row['counts'].values()),
         'ALL_REQUIRED_TABLES_EMPTY')
    return {'capture': row, 'query_sha256': hashlib.sha256(query.encode('utf-8')).hexdigest(),
            'stdout_sha256': hashlib.sha256(raw).hexdigest()}


def save_proof(iso, stand, proof):
    private = stand / 'private'
    iso.private_directory(private)
    raw = (json.dumps(proof, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode('utf-8')
    need(len(raw) <= OUTPUT_LIMIT, 'PROOF_OUTPUT64K')
    name = 'fresh-common-ready-' + uuid.uuid4().hex + '.json'
    need(re.fullmatch(r'fresh-common-ready-[0-9a-f]{32}\.json', name) is not None,
         'EXACT_NEW_PROOF_NAME')
    directory_fd = os.open(private, os.O_RDONLY | os.O_DIRECTORY | os.O_NOFOLLOW)
    try:
        directory_info = os.fstat(directory_fd)
        need(directory_info.st_uid == os.getuid() and stat.S_IMODE(directory_info.st_mode) == 0o700,
             'EXACT_PRIVATE_PARENT700')
        fd = os.open(name, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW,
                     0o600, dir_fd=directory_fd)
        with os.fdopen(fd, 'wb') as stream:
            os.fchmod(stream.fileno(), 0o600)
            info = os.fstat(stream.fileno())
            need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid()
                 and info.st_nlink == 1 and stat.S_IMODE(info.st_mode) == 0o600,
                 'NEW_PROOF_OWN_PRIVATE600')
            stream.write(raw)
            stream.flush()
            os.fsync(stream.fileno())
        current = private.stat()
        need((current.st_dev, current.st_ino) == (directory_info.st_dev, directory_info.st_ino),
             'PRIVATE_PARENT_NOT_REPLACED')
    finally:
        os.close(directory_fd)
    return {'path': str(private / name), 'sha256': hashlib.sha256(raw).hexdigest(),
            'counts': {kind: proof['databases'][kind]['capture']['counts'] for kind in ('common', 'world')}}


def alarm_expired(*_):
    raise Refused('WHOLE60_TIMEOUT')


def main():
    parser = StrictParser(description=__doc__, allow_abbrev=False, add_help=False)
    parser.add_argument('--execute-owned-readonly', action='store_true', required=True)
    parser.add_argument('--run', choices=RUNS, required=True)
    parser.add_argument('--expected-run-id', required=True, metavar='32LOWERHEX')
    parser.add_argument('--expected-server', required=True, metavar='UUID-D')
    args = parser.parse_args()
    need(args.execute_owned_readonly, 'EXPLICIT_ROOT_READONLY_EXECUTION')
    need(re.fullmatch(r'[0-9a-f]{32}', args.expected_run_id) is not None
         and uuid.UUID(args.expected_run_id).int != 0, 'EXPECTED_RUN_ID32')
    need(re.fullmatch(r'[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}', args.expected_server) is not None
         and str(uuid.UUID(args.expected_server)) == args.expected_server
         and uuid.UUID(args.expected_server).int != 0
         and args.expected_server != '75e6925e-44e7-4786-9a25-6cb21ff6f904', 'EXPECTED_CANONICAL_SERVER_UUID')
    signal.signal(signal.SIGALRM, alarm_expired)
    signal.alarm(WHOLE_LIMIT_SECONDS)
    started = time.time()
    deadline = time.monotonic() + WORK_LIMIT_SECONDS
    own_source_sha = sha_file(Path(__file__).absolute())
    need(sha_file(ISOLATION) == ISOLATION_SHA256, 'PINNED_ISOLATION_HELPER')
    sys.dont_write_bytecode = True
    # Единственное место импорта проектного helper: только explicit future Root main.
    spec = importlib.util.spec_from_file_location('fresh_common_ready_isolation', ISOLATION)
    iso = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(iso)
    values, stand = fresh_config(iso, args)
    config_sha = sha_file(iso.config_path(args.run))
    environment = dict(os.environ, LC_ALL='C')
    pid = common_listener(environment, deadline)
    process_sha = common_snapshot(pid, environment, deadline)
    before_clear = clear_window(values['run_id'], environment, deadline)
    iso.prove_common(values)  # Только authenticated invalid heartbeat ->400; heartbeat row не пишется.
    need(common_listener(environment, deadline) == pid
         and common_snapshot(pid, environment, deadline) == process_sha, 'SAME_COMMON_AFTER_OWNERSHIP')
    fresh_config(iso, args, values)
    need(sha_file(iso.config_path(args.run)) == config_sha, 'CONFIG_EXACT_BEFORE_SQL')
    databases = {kind: capture_database(iso, values, kind, deadline)
                 for kind in ('common', 'world')}
    fresh_config(iso, args, values)
    need(sha_file(iso.config_path(args.run)) == config_sha, 'CONFIG_EXACT_AFTER_SQL')
    after_clear = clear_window(values['run_id'], environment, deadline)
    need(common_listener(environment, deadline) == pid
         and common_snapshot(pid, environment, deadline) == process_sha, 'SAME_COMMON_BEFORE_PROOF')
    need(sha_file(ISOLATION) == ISOLATION_SHA256 and sha_file(Path(__file__).absolute()) == own_source_sha,
         'SOURCE_BYTES_UNCHANGED')
    remaining(deadline)
    proof = {'purpose': PROOF_PURPOSE, 'run': args.run, 'run_id': values['run_id'],
             'server_id': values['server'], 'common_host': '127.0.0.1', 'common_port': 5280,
             'world_port': 7977, 'world_pid': None, 'native_count': 0,
             'root_world_native_editor_heavy_clear': True, 'common_pid': pid,
             'common_listener_pid': pid, 'common_process_snapshot_sha256': process_sha,
             'source_sha256': own_source_sha, 'isolation_source_sha256': ISOLATION_SHA256,
             'config_sha256': config_sha, 'started_unix_seconds': started,
             'ended_unix_seconds': time.time(), 'fresh_default_unseeded': True,
             'common_ownership_authenticated_invalid400': True,
             'actual_both_startup_and_transaction_RO_RR': True, 'databases': databases,
             'clear_window_before': before_clear, 'clear_window_after': after_clear,
             'checked_global_heavy_executable_names': sorted(HEAVY_NAMES),
             'point_in_time_only_no_persistent_lock': True,
             'no_database_or_service_or_seed_creation': True,
             'limits': {'whole_seconds': WHOLE_LIMIT_SECONDS, 'work_seconds': WORK_LIMIT_SECONDS,
                        'read_process_seconds_max': PROCESS_LIMIT_SECONDS, 'statement_seconds': 5,
                        'combined_stdout_stderr_bytes_per_process': OUTPUT_LIMIT,
                        'proof_bytes_max': OUTPUT_LIMIT}}
    return save_proof(iso, stand, proof)


if __name__ == '__main__':
    try:
        result = main()
    except (Exception, KeyboardInterrupt) as error:
        signal.alarm(0)
        code = str(error) if type(error) is Refused else type(error).__name__
        if re.fullmatch(r'[A-Z0-9_]{1,96}', code) is None:
            code = 'READINESS_REFUSED'
        print(json.dumps({'error': {'code': code, 'type': type(error).__name__}}), flush=True)
        raise SystemExit(1)
    else:
        signal.alarm(0)
        print(json.dumps(result, separators=(',', ':')), flush=True)
