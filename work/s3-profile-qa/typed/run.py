#!/usr/bin/env python3
"""Четыре immutable readonly снимка профиля: только t3-r1, synthetic ordinary actor1."""
import argparse
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import shutil
import stat
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = next(p for p in HERE.parents if (p / 'CURRENT.md').is_file())
isolated = None
PURPOSE = 'devgame-s3-qa-v1'
PHASES = ('before', 'nonempty', 'unchanged', 'clear')
EXPECTED = 'Проверка профиля S3 R8'
READ_CONTRACT = 'actor1-four-readonly-phases-v2-initial-time'
LIMIT = 1024 * 1024
IDENTITY_KEYS = {'Callsign', 'Biography', 'ServerCode', 'Appearance', 'SkinTone', 'Hair',
                 'LastCallsignChangeUnixSeconds', 'LastAppearanceChangeUnixSeconds'}
ITEM_KEYS = {'Id', 'Template', 'Quantity', 'ParentId', 'Slot', 'H', 'M', 'ChargeSeconds',
             'WaterMl', 'BoltState', 'ChamberState', 'Contaminated', 'Origin'}
TIME_KEYS = ('LastCallsignChangeUnixSeconds', 'LastAppearanceChangeUnixSeconds')


class Rejected(ValueError):
    pass


def need(value, code):
    if not value:
        raise Rejected(code)


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def unique(pairs):
    result = {}
    for key, value in pairs:
        need(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result


def no_links(path):
    need(not any(part.is_symlink() for part in (path, *path.parents)), 'SYMLINK_REJECTED')


def private_dir(path, create=False):
    no_links(path)
    if create:
        try:
            path.mkdir(mode=0o700)
        except FileExistsError:
            raise Rejected('CREATE_NEW_DIRECTORY_ALREADY_EXISTS') from None
    info = path.stat()
    need(stat.S_ISDIR(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o700
         and info.st_uid == os.getuid(), 'PRIVATE_DIRECTORY_REQUIRED')


def read_json(path, private=False, maximum=LIMIT):
    no_links(path)
    descriptor = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(descriptor, 'rb') as stream:
        info = os.fstat(stream.fileno())
        need(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and info.st_size <= maximum,
             'JSON_FILE_REJECTED')
        if private:
            need(info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) == 0o600,
                 'PRIVATE_FILE_REQUIRED')
        raw = stream.read(maximum + 1)
    need(len(raw) <= maximum, 'JSON_SIZE_LIMIT')
    return json.loads(raw, object_pairs_hook=unique)


def create_file(path):
    private_dir(path.parent)
    return os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)


def write_private(path, value):
    with os.fdopen(create_file(path), 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2, allow_nan=False)
        stream.write('\n')
        stream.flush()
        os.fsync(stream.fileno())


def canonical(value, empty=False):
    need(isinstance(value, str) and str(uuid.UUID(value)) == value
         and (empty or uuid.UUID(value).int > 0), 'CANONICAL_UUID_REQUIRED')
    return value


def freeze_guard():
    freeze_path = HERE / 'freeze.json'
    frozen = read_json(freeze_path, maximum=262144)
    need(frozen.get('purpose') == PURPOSE and frozen.get('profile') == READ_CONTRACT,
         'SOURCE_FREEZE_REQUIRED')
    for group in ('sources', 'binaries', 'production_read_decoders'):
        entries = frozen.get(group)
        need(isinstance(entries, dict) and 1 <= len(entries) <= 128, 'SOURCE_FREEZE_GROUP_REJECTED')
        for relative, expected in entries.items():
            path = Path(relative)
            need(not path.is_absolute() and '..' not in path.parts and re.fullmatch(r'[0-9a-f]{64}', expected),
                 'SOURCE_FREEZE_ENTRY_REJECTED')
            actual = ROOT / path
            no_links(actual)
            need(actual.is_file() and sha(actual) == expected, 'SOURCE_OR_BINARY_DRIFT_REVIEW_REQUIRED')
    need(frozen['sources'].get('work/s3-profile-qa/typed/run.py') == sha(Path(__file__)),
         'WRAPPER_NOT_IN_SOURCE_FREEZE')
    host = Path(frozen['dotnet_host']['path'])
    need(host.is_absolute() and host.is_file() and not host.is_symlink()
         and sha(host) == frozen['dotnet_host']['sha256'], 'DOTNET_HOST_DRIFT')
    return frozen, sha(freeze_path), host


def isolated_actor():
    values = isolated.load('t3-r1')
    need(values.get('purpose') == PURPOSE and values.get('run') == 't3-r1'
         and values.get('initial_profile', 'baseline') == 'baseline'
         and values.get('sustain_supplies', False) is False and uuid.UUID(values['run_id']).int > 0,
         'ONLY_EXISTING_BASELINE_T3_R1_ALLOWED')
    stand = isolated.run_path('t3-r1')
    population_path = stand / 'private/population.json'
    population = read_json(population_path, private=True)
    rows = population.get('accounts')
    need(population.get('purpose') == PURPOSE and population.get('run_id') == values['run_id']
         and population.get('server_id') == values['server'] and population.get('seeded') is True
         and isinstance(rows, list) and len(rows) == 50 and all(isinstance(row, dict) for row in rows)
         and all(type(row.get('ordinal')) is int for row in rows)
         and {row.get('ordinal') for row in rows} == set(range(50)), 'OWNED_POPULATION_REQUIRED')
    accounts = [canonical(row.get('account_id')) for row in rows]
    need(len(set(accounts)) == 50, 'POPULATION_ACCOUNT_COLLISION')
    owner = next(row for row in rows if row['ordinal'] == 0)
    actor = next(row for row in rows if row['ordinal'] == 1)
    need(owner.get('world_owner') is True and owner['account_id'] == values.get('owner_account')
         and sum(row.get('world_owner') is False for row in rows) == 49
         and actor.get('world_owner') is False and actor.get('kind') == 'society-ready'
         and actor['account_id'] != owner['account_id'], 'ORDINARY_ACTOR_ONE_REQUIRED')
    credential_path = stand / 'private/client-01.json'
    credential = read_json(credential_path, private=True, maximum=2048)
    need(set(credential) == {'login', 'email', 'password'}
         and re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
         and credential.get('email') == credential['login'] + '@invalid'
         and re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', '')), 'OWN_SYNTHETIC_CREDENTIAL_REQUIRED')
    return values, actor, {'population_sha256': sha(population_path), 'credential_sha256': sha(credential_path)}


def snapshot_guard(value, values, actor):
    need(isinstance(value, dict) and value.get('purpose') == PURPOSE and value.get('run') == values['run_id']
         and value.get('world') == values['server'] and value.get('actor') == actor['account_id']
         and value.get('readonly_verified') is True, 'ACTUAL_READONLY_RESULT_BINDING_REQUIRED')
    canonical(value.get('body'))
    need(isinstance(value.get('publicId'), str) and 1 <= len(value['publicId']) <= 96
         and type(value.get('money')) is int and value['money'] >= 0
         and type(value.get('xp')) is int and value['xp'] >= 0
         and type(value.get('version')) is int and value['version'] >= 0
         and type(value.get('format')) is int and 1 <= value['format'] <= 6, 'TYPED_STATE_SCHEMA_REJECTED')
    profile, items = value.get('profile'), value.get('items')
    need(isinstance(profile, dict) and set(profile) == IDENTITY_KEYS
         and all(isinstance(profile[k], str) for k in ('Callsign', 'Biography', 'ServerCode'))
         and all(type(profile[k]) is int and profile[k] >= 0 for k in TIME_KEYS),
         'IDENTITY_SCHEMA_REJECTED')
    need(isinstance(items, list) and len(items) <= 64, 'TYPED_ITEM_LIMIT')
    seen = set()
    for item in items:
        need(isinstance(item, dict) and set(item) == ITEM_KEYS, 'TYPED_ITEM_SCHEMA_REJECTED')
        uid = canonical(item.get('Id'))
        canonical(item.get('ParentId'), empty=True)
        need(uid not in seen, 'TYPED_ITEM_UID_COLLISION')
        seen.add(uid)
    return value


def previous_phases(series, phase, freeze_sha, values, actor):
    before = None
    before_sha = None
    history = {}
    for previous in PHASES[:PHASES.index(phase)]:
        folder = series / previous
        private_dir(folder)
        summary = read_json(folder / 'summary.json', private=True)
        snapshot = snapshot_guard(read_json(folder / 'snapshot.json', private=True), values, actor)
        current_sha = sha(folder / 'snapshot.json')
        need(summary.get('phase') == previous and summary.get('passed') is True
             and summary.get('read_contract') == READ_CONTRACT
             and summary.get('source_freeze_sha256') == freeze_sha and summary.get('snapshot_sha256') == current_sha
             and valid_read_window(summary.get('read_started_unix'), summary.get('read_completed_unix'))
             and type(summary.get('read_elapsed_monotonic_seconds')) in (int, float)
             and math.isfinite(summary['read_elapsed_monotonic_seconds']) and summary['read_elapsed_monotonic_seconds'] >= 0,
             'PREVIOUS_IMMUTABLE_PHASE_NOT_VERIFIED')
        history[previous] = {'summary': summary, 'snapshot': snapshot}
        if previous == 'before':
            before, before_sha = snapshot, current_sha
        else:
            need(summary.get('before_snapshot_sha256') == before_sha, 'BASELINE_CHAIN_CHANGED')
    return before, before_sha, history


def valid_read_window(start, completed):
    return (type(start) in (int, float) and type(completed) in (int, float)
            and math.isfinite(start) and math.isfinite(completed) and 0 < start <= completed)


def helper_env(values, actor):
    allowed = {'PATH', 'HOME', 'USER', 'LOGNAME', 'SHELL', 'TMPDIR', 'LANG', 'DOTNET_ROOT'}
    env = {k: v for k, v in os.environ.items() if k in allowed or k.startswith('LC_')}
    namespace = isolated.environment(values)
    for key in ('DEVGAME_WORLD_DATABASE', 'DEVGAME_WORLD_ID', 'DEVGAME_SERVER_ID',
                'DEVGAME_S3_QA_RUN_ID', 'DEVGAME_S3_QA_RUN_NAME', 'DEVGAME_S3_QA_PURPOSE',
                'DEVGAME_S3_QA_SERVER_ID', 'DEVGAME_WORLD_OWNER_CHARACTER_ID'):
        env[key] = namespace[key]
    env.update(DEVGAME_S3_QA_PROFILE_READ_ONLY='1', DEVGAME_S3_QA_PROFILE_ACTOR=actor['account_id'],
               DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_SKIP_FIRST_TIME_EXPERIENCE='1',
               DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE='true', DOTNET_NOLOGO='1', DOTNET_EnableDiagnostics='0')
    return env


def execute_read(folder, dotnet, values, actor):
    process = None
    try:
        with os.fdopen(create_file(folder / 'snapshot.json'), 'wb') as output, os.fdopen(create_file(folder / 'helper-stderr.log'), 'wb') as errors:
            process = subprocess.Popen([str(dotnet), str(HERE / 'bin/Release/net10.0/TypedProfile.dll')],
                cwd=HERE, env=helper_env(values, actor), stdin=subprocess.DEVNULL, stdout=output,
                stderr=errors, start_new_session=True)
            process.wait(timeout=45)
            need(process.returncode == 0, 'READONLY_HELPER_REJECTED')
    except subprocess.TimeoutExpired:
        raise Rejected('READONLY_HELPER_DEADLINE') from None
    finally:
        if process is not None and process.poll() is None:
            process.terminate()
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.kill()
                process.wait(timeout=3)
    return snapshot_guard(read_json(folder / 'snapshot.json', private=True), values, actor)


def run(args):
    global isolated
    frozen, freeze_sha, host = freeze_guard()
    spec = importlib.util.spec_from_file_location('profile_qa_isolated', ROOT / 'tools/s3/isolated-world.py')
    isolated = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(isolated)
    values, actor, provenance = isolated_actor()
    evidence = HERE / 'evidence'
    if not evidence.exists():
        private_dir(evidence, create=True)
    else:
        private_dir(evidence)
    series = evidence / args.series
    if args.phase == 'before':
        private_dir(series, create=True)
    else:
        private_dir(series)
    before, before_sha, history = previous_phases(series, args.phase, freeze_sha, values, actor)
    folder = series / args.phase
    private_dir(folder, create=True)  # CreateNew: существующую фазу не изменяем.
    write_private(folder / 'binding.json', dict(provenance, purpose=PURPOSE, run_id=values['run_id'],
        server_id=values['server'], actor_ordinal=1, actor=actor['account_id'], source_freeze_sha256=freeze_sha))
    started, failure, checks, snapshot = time.monotonic(), None, {}, None
    read_started_unix, read_completed_unix, read_elapsed = time.time(), None, None
    timestamp_rule = None
    try:
        snapshot = execute_read(folder, host, values, actor)
        read_completed_unix, read_elapsed = time.time(), time.monotonic() - started
        need(valid_read_window(read_started_unix, read_completed_unix), 'READONLY_UTC_WINDOW_INVALID')
        checks['production_readonly_decoder_binding'] = True
        if args.phase != 'before':
            checks.update({key + '_exact_before': snapshot[key] == before[key]
                           for key in ('body', 'publicId', 'money', 'xp', 'items')})
            checks['identity_except_biography_and_timestamps_exact_before'] = ({k: v for k, v in snapshot['profile'].items() if k not in ('Biography', *TIME_KEYS)}
                == {k: v for k, v in before['profile'].items() if k not in ('Biography', *TIME_KEYS)})
            initial = all(before['profile'][key] == 0 for key in TIME_KEYS)
            if args.phase == 'nonempty' and initial:
                # Production S2Identity.ProposeIdentityChange: first Save ставит ОБА
                # поля одним now (Unix seconds), даже при одном biography-only изменении.
                low = math.floor(history['before']['summary']['read_completed_unix'])
                high = math.floor(read_completed_unix)
                first, second = (snapshot['profile'][key] for key in TIME_KEYS)
                checks['initial_timestamps_equal_positive_in_observed_window'] = (first == second and first > 0 and low <= first <= high)
                timestamp_rule = {'kind': 'initial_zero_to_equal_positive', 'lower_inclusive': low, 'upper_inclusive': high}
            else:
                accepted = before['profile'] if args.phase == 'nonempty' else history['nonempty']['snapshot']['profile']
                checks['timestamps_exact_' + ('before' if args.phase == 'nonempty' else 'accepted_nonempty')] = all(
                    snapshot['profile'][key] == accepted[key] for key in TIME_KEYS)
                timestamp_rule = {'kind': 'exact_before' if args.phase == 'nonempty' else 'exact_accepted_nonempty'}
            checks['biography_expected_phase_value'] = snapshot['profile']['Biography'] == ('' if args.phase == 'clear' else EXPECTED)
            need(all(checks.values()), 'PROFILE_STATE_ASSERTION_FAILED')
        need(freeze_guard()[1] == freeze_sha, 'SOURCE_FREEZE_CHANGED_DURING_READ')
    except KeyboardInterrupt:
        failure = 'READONLY_WRAPPER_INTERRUPTED'
    except Exception as error:
        failure = str(error) if isinstance(error, Rejected) else 'READONLY_WRAPPER_FAILED'
    if read_completed_unix is None:
        read_completed_unix, read_elapsed = time.time(), time.monotonic() - started
    snapshot_path = folder / 'snapshot.json'
    initial_biography = (before if before is not None else snapshot)['profile']['Biography'] if (before is not None or snapshot is not None) else None
    summary = {'purpose': PURPOSE, 'read_contract': READ_CONTRACT, 'phase': args.phase, 'actor_ordinal': 1, 'passed': failure is None,
        'failure': failure, 'checks': checks, 'source_freeze_sha256': freeze_sha,
        'snapshot_sha256': sha(snapshot_path) if snapshot_path.exists() else None,
        'before_snapshot_sha256': before_sha, 'elapsed_seconds': round(time.monotonic() - started, 3),
        'read_started_unix': read_started_unix, 'read_completed_unix': read_completed_unix,
        'read_elapsed_monotonic_seconds': read_elapsed, 'timestamp_rule': timestamp_rule,
        'initial_biography_assumed_empty': False,
        'initial_biography_sha256': hashlib.sha256(initial_biography.encode('utf-8')).hexdigest() if initial_biography is not None else None,
        'biography_changed_from_before': (snapshot['profile']['Biography'] != initial_biography) if snapshot is not None and initial_biography is not None else None,
        'profile_write_or_gui_action_verified': False, 'wrapper_database_writes': False,
        'helper_readonly_execution_requested': True, 'full_t3_verified': False}
    write_private(folder / 'summary.json', summary)
    print('Профиль QA ' + args.phase + ': ' + ('readonly snapshot проверен' if failure is None else 'не проверено: ' + failure)
          + '; ' + str(folder / 'summary.json'))
    return 0 if failure is None else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__, epilog='Без явного execute flag C# helper не запускается. '
        'Readonly phases не доказывают GUI Save; actual изменение выполняет root отдельно.')
    parser.add_argument('phase', choices=PHASES)
    parser.add_argument('--series', required=True, help='Одно новое имя серии1..48 ASCII для всех четырёх фаз')
    parser.add_argument('--execute-owned-read-only', action='store_true', help='Явно разрешить одно readonly чтение своего synthetic actor1 через C# helper')
    args = parser.parse_args()
    if not args.execute_owned_read_only:
        parser.error('Требуется --execute-owned-read-only; helper/БД не вызваны')
    if not re.fullmatch(r'[A-Za-z0-9_-]{1,48}', args.series):
        parser.error('--series:1..48 ASCII letters/digits/_/-')
    try:
        return run(args)
    except Exception as error:
        code = str(error) if isinstance(error, Rejected) else 'SETUP_REJECTED'
        print('Профиль QA: setup отказ: ' + code + '; helper output/credentials не выводятся', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
