"""Owned QA namespace readback only; passes credentials privately, never prints them."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import uuid

sys.dont_write_bytecode = True
os.umask(0o077)
BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]
spec = importlib.util.spec_from_file_location('readback_isolated', ROOT / 'tools/s3/isolated-world.py')
isolated = importlib.util.module_from_spec(spec)
spec.loader.exec_module(isolated)


def require(valid, code):
    if not valid:
        raise ValueError(code)


def read(path, maximum=1_048_576):
    require(not any(p.is_symlink() for p in (path, *path.parents)), 'PRIVATE_SYMLINK')
    info = path.stat()
    require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
            and stat.S_IMODE(info.st_mode) == 0o600 and info.st_size <= maximum, 'PRIVATE_FILE')
    return json.loads(path.read_text())


def write(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write('\n')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--evidence', type=Path, required=True)
    args = parser.parse_args()
    values = isolated.load(args.run)
    source = args.evidence.absolute()
    require(source.parent == ROOT / 'work/s3-t3-economy/fault-native', 'EVIDENCE_SCOPE')
    isolated.private_directory(source)
    required = read(source / 'root-typed-readback-required.json')
    summary = read(source / 'summary.json')
    require(required['purpose'] == isolated.PURPOSE and required['run_id'] == values['run_id']
            and required['server_id'] == values['server'] and required['actor_ordinal'] == 4, 'NAMESPACE')
    population = read(isolated.run_path(args.run) / 'private/population.json')
    actor = next(row for row in population['accounts'] if row['ordinal'] == 4)
    require(population['run_id'] == values['run_id'] and population['server_id'] == values['server']
            and population['seeded'] is True and actor['account_id'] == required['actor_id']
            and actor['world_owner'] is False, 'ACTOR_FOUR')
    steps = read(source / 'private-steps.json')
    step = next(row for row in steps if row['label'] == 'F-after-real-commit-lost-response')
    step_path = Path(step['evidence'])
    native_dir = step_path.parent
    require(native_dir.parent == isolated.run_path(args.run) / 'private'
            and re.fullmatch(r'native-[0-9a-f]{32}', native_dir.name)
            and re.fullmatch(r'step-[0-9]{4}.json', step_path.name), 'F_STEP_SCOPE')
    fire = read(step_path)
    require(fire['response']['operation'] == required['fire_operation'] and fire['response']['result'] == 1,
            'F_ACTUAL_NATIVE_AIM')
    output = BASE / ('readback-' + uuid.uuid4().hex)
    output.mkdir(mode=0o700)
    inputs = {'required': required, 'native_summary': summary, 'native_r5': read(source / 'native-R5-readback.json'),
              'native_r6': read(source / 'native-R6-readback.json'), 'fire_reply': fire,
              'server_trace': read(source / 'server-trace.json')}
    write(output / 'input.json', inputs)
    paths = [BASE / name for name in ('Program.cs', 'TypedReadback.csproj', 'run.py')]
    paths += list((ROOT / 'packages/com.devgame.world/Runtime/Server').glob('*.cs'))
    paths += [ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime' / name for name in
              ('ZoneExpedition.cs', 'S1InventoryWeapons.cs', 'S3Progress.cs')]
    hashes = {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in paths}
    hashes.update({str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest()
                   for p in (source / 'summary.json', source / 'root-typed-readback-required.json', step_path)})
    write(output / 'sources-before.json', hashes)
    env = isolated.child_environment(values)
    env['DEVGAME_QA_READBACK_INPUT'] = str(output / 'input.json')
    env['DEVGAME_QA_READBACK_OUTPUT'] = str(output)
    dotnet = Path.home() / '.dotnet/dotnet'
    with (output / 'process.log').open('x') as log:
        result = subprocess.run([str(dotnet), str(BASE / 'bin/Release/net10.0/TypedReadback.dll')],
                                env=env, stdout=log, stderr=subprocess.STDOUT, timeout=120)
    after = {name: hashlib.sha256((ROOT / name).read_bytes()).hexdigest() for name in hashes}
    write(output / 'sources-after.json', after)
    require(hashes == after, 'SOURCE_CHANGED_DURING_READBACK')
    readback = read(output / 'summary.json')
    print(json.dumps({'exit_code': result.returncode, 'summary': str(output / 'summary.json'),
                      'status': readback['status'], 'checks': readback.get('checks'),
                      'code': readback.get('code'), 'processes_remaining': 0}, ensure_ascii=False))
    return result.returncode


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z_]+', str(error)) else type(error).__name__
        print('READBACK_WRAPPER_FAILED ' + code, file=sys.stderr)
        raise SystemExit(1)
