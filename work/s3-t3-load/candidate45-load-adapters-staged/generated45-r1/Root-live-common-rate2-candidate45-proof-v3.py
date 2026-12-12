#!/usr/bin/env python3
"""Readonly Root proof: common R2 disk pins and owned launch identity; no process-memory hash."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import stat
import subprocess
import sys
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
RUN = 't3-load-meshy-r1'
FREEZE = ROOT / 'work/s3-t3-common-rate-staged/Root-common-build-r2/FROZEN_COMMON_HASHES.json'
FREEZE_SHA = '236ee90eecb56e6131146da70ad7b103f2c0f117ea3a50de300fad9eca0c4014'
SOURCE_REF = {"path":"/Users/vokinsilok/DevGame/work/s3-t3-common-rate-staged/Root-common-build-r2/source-pins.json","sha256":"649c8aa07cdee416650f463d2dbdd7ce3fc19e369c39f621eb6a3332c3ff80d9"}
SOURCES = {
    "apps/common-server/Program.cs": "772e5d75ec1561dafe017f7c54be9905114de956ba2a872f919b0386b3781643",
    "apps/common-server/CommonRequestRateLimits.cs": "32a4dfbd36516737ead26438debd4be79b5a636784760c1b0e198a45d6cc77ce",
    "apps/common-server/S1ReleaseEndpoints.cs": "97dcd640b03c4d781a749101ad62181e8ad77ab1129e3dd74447ef413704d783",
    "apps/common-server/CommonServer.csproj": "bed601734706a0a20498cfbf708d21209165ecf88c6e320fa6629b8c93e7b2fa",
    "apps/common-server/schema.sql": "446dde69f1b4bffb22401f31cc60aa75b391aa7625230e6c9890c88c317ca4b9",
    "apps/common-server/packages.lock.json": "ef0b1094a4ffbf71f97742bf7e8ffc6a232e1a11aefd31161fb469345ed67d86"
}
FILES = {
    "CommonServer.staticwebassets.endpoints.json": "eb6525c892afda953a2560f151f9c5e5bc6e79ef6741d886488ac450262c91e3",
    "CommonServer.deps.json": "8e401c8feeb665aa8018bb5dc8450f53f50ba8bab52e5047d9f55f8705564d40",
    "schema.sql": "446dde69f1b4bffb22401f31cc60aa75b391aa7625230e6c9890c88c317ca4b9",
    "Npgsql.dll": "e2bcafe1660fe4543fe9dfcabed972ec8d32259e5ea8009462ce1de23c7034c2",
    "CommonServer": "e4ae5d733f8819013329900e2d76ccec83c8628c59a4caf9c4c4df0a9f351cb8",
    "CommonServer.pdb": "291ae788346be2f7b356f74f8d6fce377e906badb107bd19220d58f82976fb82",
    "CommonServer.runtimeconfig.json": "f71b4c67b5233a19be9131b5fe4b45fe7829997cf2b42e762d6baa037da93863",
    "global.json": "9b9825e14735c9623a531d5235f714c1011e9ca1d87578a0879e534a12e8facf",
    "CommonServer.dll": "45592a1cd3b35238fcfb430f6fe5607a56c7980b127d4405596e14ebb3381e76"
}
ACTIVE = ROOT / 'apps/common-server/bin/Release/net10.0'
FROZEN = ROOT / 'work/s3-t3-common-rate-staged/Root-common-build-r2/FrozenBundle'
DLL_SHA = '45592a1cd3b35238fcfb430f6fe5607a56c7980b127d4405596e14ebb3381e76'
ROUTE = ROOT / 'work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py'
ROUTE_SHA = '515511f88042dc32f18a5e96f870254907a96455b9908d4e2f9b12c8fb5a55fb'
ISOLATED = ROOT / 'tools/s3/isolated-world.py'
ISOLATED_SHA = '308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3'
WORLD_READER = Path('/Users/vokinsilok/DevGame/work/s3-t3-load/candidate45-load-adapters-staged/generated44-r1/Root-preflight-current45-workers2-live-pid-v2.py')
WORLD_READER_SHA = 'edd8914b22a68678dbc702e3df401ed436bc97d839a31bcd1c42c76553e1e5c2'
SOURCE45 = '0092f01d1663d95421b3b63eee701e577b20ce03ee5aadd760d2af6e57b829eb'
BUILD45 = '227101fb42095ab9cc992f5dd94eb297dd67a43c34ef44192a763b86bf3573ca'


def need(ok, code):
    if not ok:
        raise ValueError(code)

def safe(path, private=False):
    p = Path(path)
    need(p.is_absolute() and '..' not in p.parts and not any(q.is_symlink() for q in (p, *p.parents)), 'ABSOLUTE_OWN_NO_SYMLINK')
    info = p.stat()
    need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1, 'OWN_REGULAR_FILE')
    if private:
        need(stat.S_IMODE(info.st_mode) == 0o600, 'PRIVATE600_REQUIRED')
    return p

def sha(path):
    with safe(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def unique(pairs):
    result = {}
    for key, value in pairs:
        need(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result

def read(ref, private=False):
    need(type(ref) is dict and set(ref) == {'path', 'sha256'} and re.fullmatch('[0-9a-f]{64}', ref['sha256']) is not None, 'EXPLICIT_REF_SCHEMA')
    p = safe(ref['path'], private)
    need(p.stat().st_size <= 1048576 and sha(p) == ref['sha256'], 'EXACT_JSON1M_PIN')
    return json.loads(p.read_bytes(), object_pairs_hook=unique, parse_constant=lambda _: need(False, 'NONFINITE_JSON'))

def command(args, code):
    result = subprocess.run(args, capture_output=True, text=True, timeout=3)
    need(result.returncode == 0 and 0 < len(result.stdout.encode()) <= 32768 and len(result.stderr.encode()) <= 4096, code)
    return result.stdout

def process(pid):
    uid = command(['ps', '-p', str(pid), '-o', 'uid='], 'OWN_COMMON_PID_UID').strip()
    need(uid.isdigit() and int(uid) == os.getuid(), 'COMMON_PID_NOT_OWNED')
    started = command(['ps', '-p', str(pid), '-o', 'lstart='], 'COMMON_LSTART_REQUIRED').strip()
    need(0 < len(started.encode()) <= 128, 'COMMON_LSTART_BOUND')
    raw = command(['ps', '-ww', '-p', str(pid), '-o', 'comm=', '-o', 'command='], 'COMMON_LAUNCH_REQUIRED')
    words = shlex.split(raw)
    need(len(words) == 3 and Path(words[0]).name == Path(words[1]).name == 'dotnet' and words[2] == str(ACTIVE / 'CommonServer.dll'), 'EXACT_DOTNET_AND_ACTIVE_DLL_TWO_ARGV')
    return {'pid': pid, 'lstart': started, 'owned_uid': int(uid), 'argv_count': 2, 'executable_basename': 'dotnet', 'dll_argument': words[2]}

def lsof_names(args, pid, code):
    raw = command(['/usr/sbin/lsof', '-nP', '-a', '-p', str(pid)] + args + ['-Fpnf'], code)
    names, pids = [], []
    for line in raw.splitlines():
        if line.startswith('p') and line[1:].isdigit():
            pids.append(int(line[1:]))
        elif line.startswith('f') and line[1:].isdigit():
            pass  # lsof emits numeric f-fields even for restricted field selection.
        elif line.startswith('n'):
            names.append(line[1:])
        else:
            need(False, 'UNEXPECTED_LSOF_FIELD')
    need(pids == [pid] and len(names) == 1, 'ONE_OWN_LSOF_NAME')
    return names[0]

def launch_details(pid, stand):
    identity = process(pid)
    listener = lsof_names(['-iTCP:5280', '-sTCP:LISTEN'], pid, 'COMMON_LISTENER_REQUIRED')
    need(listener == '127.0.0.1:5280', 'EXACT_COMMON_LOOPBACK5280')
    log = safe(lsof_names(['-d', '1'], pid, 'COMMON_FD1_REQUIRED'), private=True)
    need(log.parent == stand / 'logs' and re.fullmatch('[0-9]{8}-[0-9]{6}-[0-9a-f]{8}-[0-9]+-common[.]log', log.name) is not None, 'OWN_PHASE_COMMON_LOG')
    return dict(identity, listener=listener, log_path=str(log))

def disk_pins():
    frozen = read({'path': str(FREEZE), 'sha256': FREEZE_SHA})
    need(frozen['source_manifest'] == SOURCE_REF and frozen['source_files'] == SOURCES and len(SOURCES) == 6, 'COMMON_SOURCE6_FREEZE_EXACT')
    need(read(SOURCE_REF) == SOURCES and all(sha(ROOT / path) == pin for path, pin in SOURCES.items()), 'COMMON_SOURCE6_CURRENT_EXACT')
    need(frozen['files'] == FILES and frozen['full_file_count'] == len(FILES) == 9 and frozen['bundle_path'] == str(FROZEN) and frozen['active_bundle_path'] == str(ACTIVE), 'COMMON_BUNDLE9_SCHEMA')
    need(frozen['entrypoint'] == 'CommonServer.dll' and frozen['dll_sha256'] == DLL_SHA and frozen['build_exit_code'] == 0 and frozen['source_review_accepted'] is True, 'COMMON_R2_REVIEWED_BUILD')
    for root in (ACTIVE, FROZEN):
        need(root.is_dir() and not any(q.is_symlink() for q in (root, *root.parents)), 'OWN_COMMON_BUNDLE_ROOT')
        entries = list(root.iterdir())
        need(len(entries) == 9 and all(p.name in FILES and p.is_file() for p in entries), 'EXACT_COMMON_FLAT9_INVENTORY')
        need({p.name: sha(p) for p in entries} == FILES, 'COMMON_ACTIVE_OR_FROZEN9_DRIFT')
    need(sha(ACTIVE / 'CommonServer.dll') == DLL_SHA and sha(ROUTE) == ROUTE_SHA and sha(ISOLATED) == ISOLATED_SHA and sha(WORLD_READER) == WORLD_READER_SHA, 'REVIEWED_ROUTE_AND_READER_EXACT')

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--execute-owned-readonly', action='store_true')
    for name in ('world-preflight', 'world-preflight-sha256', 'runtime', 'runtime-sha256', 'config', 'config-sha256', 'common-freeze', 'common-freeze-sha256', 'output'):
        parser.add_argument('--' + name, required=True)
    args = parser.parse_args()
    need(args.execute_owned_readonly and Path(args.common_freeze) == FREEZE and args.common_freeze_sha256 == FREEZE_SHA, 'EXPLICIT_ROOT_R2_READONLY')
    runtime_ref = {'path': args.runtime, 'sha256': args.runtime_sha256}
    world_ref = {'path': args.world_preflight, 'sha256': args.world_preflight_sha256}
    config_ref = {'path': args.config, 'sha256': args.config_sha256}
    runtime, world, config = read(runtime_ref, True), read(world_ref), read(config_ref, True)
    stand = ROOT / 'work/s3-t3-stand/stands' / RUN
    need(Path(args.runtime).parent == stand and runtime['run'] == RUN and runtime['profile'] == 's3.0.0-dev' and runtime['protocol_revision'] == 204 and not any(k.startswith('qa_') and value for k, value in runtime.items()), 'EXACT_R1_DEFAULT_RUNTIME')
    need(re.fullmatch('[0-9a-f]{32}', runtime['run_id']) is not None and str(uuid.UUID(runtime['server_id'])) == runtime['server_id'], 'R1_NAMESPACE_IDS')
    need(world['runtime_path'] == args.runtime and world['runtime_sha256'] == args.runtime_sha256 and world['run_id'] == runtime['run_id'] and world['server_id'] == runtime['server_id'] and world['reader_source_sha256'] == WORLD_READER_SHA, 'STRONG_WORLD_PREFLIGHT_REFS')
    need(world['source_manifest_sha256'] == SOURCE45 and world['build_manifest_sha256'] == BUILD45 and world['canonical_server_build_key'] == 'LinuxARM64r30' and world['authoritative_online_before_native'] == 0 and world['server_job_worker_count'] == 2 and world['actual_server_argv'] == ['-batchmode','-nographics','-logFile','-','--s1-server','-job-worker-count','2'], 'DEFAULT44_WORKERS2_BEFORE_LOAD')
    need(all(world.get(key) is True for key in ('source587_exact', 'server957_exact', 'actual_readonly_canonical_mount_verified', 'actual_binary_arguments_verified', 'fault_flags_off')), 'WORLD_STRONG_CHECKS')
    pid = world['common_pid']
    need(type(pid) is int and pid > 1 and runtime['common_pid'] == pid, 'EXACT_RUNTIME_COMMON_PID')
    need(Path(args.config) == stand / 'private/config.json' and config.get('purpose') == 'devgame-s3-qa-v1' and config.get('root') == str(ROOT) and config.get('run') == RUN and config.get('run_id') == runtime['run_id'] and config.get('server') == runtime['server_id'], 'PINNED_ROLE_NAMESPACE_CONFIG')
    need(config.get('common_database') == 's3qa_' + runtime['run_id'] + '_common' and config.get('world_database') == 's3qa_' + runtime['run_id'] + '_world' and config.get('common_port') == 5280 and config.get('world_port') == 7977 and config.get('port') == 55432 and config.get('ready') is True, 'REVIEWED_CONFIG_ROLE_PORTS')
    output = Path(args.output)
    need(output.parent == stand / 'private' and re.fullmatch('common-rate2-live-[0-9a-f]{32}[.]json', output.name) is not None and not output.exists() and not any(q.is_symlink() for q in (output, *output.parents)), 'NEW_OWN_PRIVATE_PROOF')
    parent_info = output.parent.stat()
    need(parent_info.st_uid == os.getuid() and stat.S_IMODE(parent_info.st_mode) == 0o700, 'PRIVATE_PARENT700')
    disk_pins()
    before = launch_details(pid, stand)
    disk_pins()
    after = launch_details(pid, stand)
    need(before == after and sha(ACTIVE / 'CommonServer.dll') == DLL_SHA, 'COMMON_PID_LSTART_DLL_CHANGED')
    for value in (runtime_ref, world_ref, config_ref):
        need(sha(value['path']) == value['sha256'], 'INPUT_CHANGED_DURING_PREFLIGHT')
    proof = {'status':'COMMON_RATE2_DISK_AND_LAUNCH_VERIFIED', 'run':RUN, 'run_id':runtime['run_id'], 'server_id':runtime['server_id'],
             'runtime_path':args.runtime, 'runtime_sha256':args.runtime_sha256, 'world_preflight':world_ref, 'private_config':config_ref,
             'common_pid':pid, 'common_lstart':after['lstart'], 'common_log':after['log_path'], 'listener':after['listener'],
             'exact_dotnet_active_dll_two_argv':True, 'active_dll_path':str(ACTIVE/'CommonServer.dll'), 'active_dll_sha256':DLL_SHA,
             'common_manifest':{'path':str(FREEZE),'sha256':FREEZE_SHA}, 'source_manifest':SOURCE_REF,
             'source6_active9_frozen9_exact':True, 'disk_pins_verified':True, 'process_identity_stable_before_after':True,
             'configured_role_namespace_verified':True, 'role_binding_basis':'pinned config + reviewed route + same runtime/launch identity; environment and DB not queried',
             'route':{'path':str(ROUTE),'sha256':ROUTE_SHA}, 'reader_source_sha256':sha(Path(__file__)),
             'process_memory_hash_verified':False, 'process_environment_read':False, 'database_queried':False, 'secrets_serialized':False}
    raw = (json.dumps(proof, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()
    need(len(raw) <= 65536, 'PROOF64K_BOUND')
    fd = os.open(output, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)
    print(json.dumps({'status':proof['status'],'proof':str(output),'sha256':sha(output),'common_pid':pid,'process_memory_hash_verified':False}))

if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        code = str(error) if type(error) is ValueError and re.fullmatch('[A-Z0-9_]{1,96}', str(error)) else type(error).__name__
        print(json.dumps({'status':'COMMON_RATE2_PREFLIGHT_REFUSED','code':code}))
        raise SystemExit(1)
