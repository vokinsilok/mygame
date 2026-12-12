#!/usr/bin/env python3
"""Readonly bounded observer owned load/soak container; no T3 performance verdict."""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import re
import stat
import subprocess
import time
import uuid

ROOT = Path(__file__).resolve().parents[4]
BUILD = ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64'
DOCKER = ['docker', '--context', 'desktop-linux']
PINS = {'apps/unity/DevGame/Assets/DevGame/S1/Server/S2RuntimeMetricsServer.cs': '4c2403c7d5b4ba248b9d5090afae734b4b12d57d69d83d9ea97cc95515ca0d49', 'tools/s3/load-metrics.py': '9b87d287ecdd4fd73832d35f78a46c167fc89481f18332d7bc4f6e8f2bb48ab7', 'tools/s3/run-isolated.py': 'e1842fac5c35bab34439642e16c885adedc6d6b6137fa74ad0cfa37b76508b8b', 'work/s3-t3-integration/candidate-63-final-visual-budget/runtime-recovery-20261121/source-pins.json': '2dac0717ae14243d43aa16e31bec51001394b8c40ec28b57f0f249eb4773031e', 'work/s3-t3-integration/candidate-63-final-visual-budget/runtime-recovery-20261121/FROZEN_BUILD_HASHES.json': '751bee3cbfc590d0a2e5bbff8382bdea607f40aac9d301fdcb3277f1d9512fa7', 'work/s3-t3-integration/candidate-63-final-visual-budget/runtime-recovery-20261121/compile-witness.json': '9d6b65c7611517795bea97222c14099ee212bb47b7ead286493229d4dfead0f1', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs': '952e056474c4f0bb5e0785bd24c8bc61819ed5140fb5b86b7e516af8baa22129', 'work/s3-t3-load/worker-bounded-v9-staged/run-isolated-workers2.py': '515511f88042dc32f18a5e96f870254907a96455b9908d4e2f9b12c8fb5a55fb'}


def require(ok, code):
    if not ok:
        raise ValueError(code)


def digest(path):
    require(not any(p.is_symlink() for p in (path, *path.parents)), 'SYMLINK_REJECTED')
    result = hashlib.sha256()
    with path.open('rb') as stream:
        for part in iter(lambda: stream.read(1024 * 1024), b''):
            result.update(part)
    return result.hexdigest()


def private(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        stream.write(json.dumps(value, ensure_ascii=False, allow_nan=False) + '\n')


def docker(args):
    env = {k: v for k, v in os.environ.items() if not k.startswith('DOCKER_')}
    result = subprocess.run(DOCKER + args, capture_output=True, text=True, timeout=5, env=env)
    require(result.returncode == 0 and len(result.stdout) <= 131072, 'DOCKER_READ_FAILED')
    return json.loads(result.stdout)


def sources():
    require(all(digest(ROOT / p) == sha for p, sha in PINS.items()), 'SOURCE_DRIFT')


def inspected(runtime, expected=None):
    name = runtime['world_container']
    info = docker(['inspect', '--format', '{{json .}}', name])
    labels = info['Config'].get('Labels') or {}
    env = dict(x.split('=', 1) for x in info['Config']['Env'])
    require(info['Name'] == '/' + name and info['Image'] == runtime['world_image']
            and info['Config']['Image'] == runtime['world_image'] and info['State']['Running'], 'CONTAINER_IDENTITY')
    require(all(labels.get(k) == v for k, v in {
        'devgame.s3.qa': 'devgame-s3-qa-v1', 'devgame.s3.run': runtime['run_id'],
        'devgame.s3.owner': runtime['world_owner']}.items()), 'CONTAINER_OWNER')
    require(env.get('DEVGAME_S3_QA_PURPOSE') == 'devgame-s3-qa-v1'
            and env.get('DEVGAME_S3_QA_RUN_ID') == runtime['run_id']
            and env.get('DEVGAME_S3_QA_SERVER_ID') == runtime['server_id'], 'CONTAINER_NAMESPACE')
    require(not any('s3-qa-' in str(arg) for arg in info['Args']), 'PERFORMANCE_QA_ARGUMENT')
    require(not any(('TRACE' in k or 'FAULT' in k or 'ACK_DROP' in k or 'RACE_OP' in k)
                    and v not in ('', '0') for k, v in env.items()), 'PERFORMANCE_TRACE_OR_FAULT_ENABLED')
    require(sum(m.get('Source') == str(BUILD) and m.get('Destination') == '/game'
                and m.get('RW') is False for m in info['Mounts']) == 1, 'BUILD_MOUNT_MISMATCH')
    identity = (info['Id'], info['State']['StartedAt'], info['RestartCount'])
    require(re.fullmatch(r'[0-9a-f]{64}', identity[0]) and (expected is None or identity == expected), 'CONTAINER_RESTARTED')
    return identity


def amount(text):
    match = re.fullmatch(r'([0-9]+(?:\.[0-9]+)?)\s*(B|[kMGTPE]B|[KMGTPE]iB)', text.strip())
    require(match is not None, 'STATS_BYTE_FORMAT')
    units = {'B': 1, **{u + 'B': 1000 ** i for i, u in enumerate('kMGTPE', 1)},
             **{u + 'iB': 1024 ** i for i, u in enumerate('KMGTPE', 1)}}
    value = float(match[1]) * units[match[2]]
    require(math.isfinite(value), 'STATS_NONFINITE')
    return value


def sample(identity):
    raw = docker(['stats', '--no-stream', '--no-trunc', '--format', '{{json .}}', identity[0]])
    require(raw['ID'] == identity[0], 'STATS_CONTAINER_MISMATCH')
    cpu = float(raw['CPUPerc'].removesuffix('%'))
    require(math.isfinite(cpu) and cpu >= 0, 'STATS_CPU_INVALID')
    row = {'cpu_percent': cpu, 'pids_and_threads': int(raw['PIDs']), 'docker_cli_raw': raw}
    for field, names in [('NetIO', ('net_rx', 'net_tx')), ('BlockIO', ('block_read', 'block_write')),
                         ('MemUsage', ('memory_usage', 'memory_limit'))]:
        parts = raw[field].split('/')
        require(len(parts) == 2, 'STATS_PAIR_INVALID')
        row.update({name + '_bytes_approx': amount(part) for name, part in zip(names, parts)})
    return row


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--execute-owned-qa', action='store_true')
    parser.add_argument('--runtime', type=Path, required=True)
    parser.add_argument('--runtime-sha256', required=True)
    parser.add_argument('--game-assembly-sha256', required=True)
    parser.add_argument('--seconds', type=int, required=True)
    args = parser.parse_args()
    require(args.execute_owned_qa and 10 <= args.seconds <= 28800, 'EXPLICIT_BOUNDED_QA_REQUIRED')
    require(all(re.fullmatch(r'[0-9a-f]{64}', s) for s in
                (args.runtime_sha256, args.game_assembly_sha256)), 'HASH_REQUIRED')
    path = args.runtime.absolute()
    require(digest(path) == args.runtime_sha256 and path.stat().st_size <= 1048576, 'RUNTIME_PIN')
    require(stat.S_IMODE(path.stat().st_mode) == 0o600 and path.stat().st_uid == os.getuid()
            and path.stat().st_nlink == 1, 'RUNTIME_PRIVATE_REQUIRED')
    runtime = json.loads(path.read_text())
    require(re.fullmatch(r'devgame-s3-qa-[0-9a-f]{12}', runtime['world_container']) and re.fullmatch(r'[0-9a-f]{24}', runtime['world_owner']), 'RUNTIME_CONTAINER_OWNER')
    require(re.fullmatch(r'[0-9a-f]{32}', runtime['run_id']) and str(uuid.UUID(runtime['server_id'])) == runtime['server_id'], 'RUNTIME_NAMESPACE')
    require(re.fullmatch(r't3-(?:load|soak)-[a-z0-9-]{1,32}', runtime['run']) is not None, 'LOAD_SOAK_ONLY')
    require(path.parent == ROOT / 'work/s3-t3-stand/stands' / runtime['run']
            and re.fullmatch(r'runtime-[0-9]{8}-[0-9]{6}-[0-9a-f]{8}-[0-9]+\.json', path.name), 'RUNTIME_PATH')
    require(runtime['profile'] == 's3.0.0-dev' and runtime['protocol_revision'] == 204
            and not any(k.startswith('qa_') and v for k, v in runtime.items()), 'RUNTIME_PROFILE_TRACE')
    require(runtime['world_image'] == json.loads((ROOT / 'tools/s1/runtime-image.arm64.lock.json').read_text())['image_id'], 'IMAGE_LOCK')
    sources()
    require(digest(BUILD / 'GameAssembly.so') == args.game_assembly_sha256, 'ASSEMBLY_PIN')
    identity = inspected(runtime)
    folder = path.parent / 'private'
    require(not any(p.is_symlink() for p in (folder, *folder.parents)) and stat.S_IMODE(folder.stat().st_mode) == 0o700 and folder.stat().st_uid == os.getuid(), 'PRIVATE_DIRECTORY')
    out = folder / ('dockerstats-' + uuid.uuid4().hex)
    out.mkdir(mode=0o700)
    bound = {'runtime_sha256': args.runtime_sha256, 'game_assembly_sha256': args.game_assembly_sha256,
             'container_identity': identity, 'run': runtime['run'], 'source_pins': PINS, 'seconds': args.seconds}
    private(out / 'binding.json', bound)
    fd = os.open(out / 'metrics.jsonl', os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    start, wall = time.monotonic(), time.time()
    deadline, total, count, previous, failure = start + args.seconds, 0, 0, None, None
    try:
        with os.fdopen(fd, 'w') as stream:
            while time.monotonic() < deadline:
                sources()
                require(digest(path) == args.runtime_sha256, 'RUNTIME_CHANGED')
                inspected(runtime, identity)
                row = sample(identity)
                now = time.monotonic()
                require(abs((time.time() - wall) - (now - start)) <= 5, 'WALL_CLOCK_JUMP')
                if now > deadline:
                    break
                row.update(unix_seconds=time.time(), elapsed_seconds=now - start)
                if previous:
                    dt = row['elapsed_seconds'] - previous['elapsed_seconds']
                    for key in ('net_rx', 'net_tx', 'block_read', 'block_write'):
                        field = key + '_bytes_approx'
                        require(row[field] >= previous[field], 'IO_COUNTER_REGRESSION')
                        row[key + '_bytes_per_second_approx'] = (row[field] - previous[field]) / dt
                wire = json.dumps(row, allow_nan=False) + '\n'
                total += len(wire.encode())
                require(total <= 8 * 1024 * 1024 and len(wire) <= 8192, 'OUTPUT_LIMIT')
                stream.write(wire)
                stream.flush()
                count, previous = count + 1, row
                time.sleep(min(10, max(0, deadline - time.monotonic())))
        sources()
        inspected(runtime, identity)
        require(digest(path) == args.runtime_sha256 and digest(BUILD / 'GameAssembly.so') == args.game_assembly_sha256, 'FINAL_PIN')
    except (Exception, KeyboardInterrupt) as error:
        failure = type(error).__name__ + ':' + str(error) if isinstance(error, ValueError) else type(error).__name__
    summary = {'status': 'COLLECTED' if failure is None else 'FAILED', 'failure': failure, 'samples': count,
               'elapsed_seconds_with_final_pins': time.monotonic() - start, 'observation_window_seconds': args.seconds, 'binding': bound, 'gate_verdict_claimed': False,
               'gpu_per_process_verified': False, 'leak_absence_verified': False, 'io_values_are_cli_rounded': True}
    private(out / 'summary.json', summary)
    print(json.dumps({'status': summary['status'], 'samples': count, 'output': str(out)}))
    return 1 if failure else 0


if __name__ == '__main__':
    raise SystemExit(main())
