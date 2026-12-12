#!/usr/bin/env python3
"""Actor8 linked-native-continuation: explicit owned readonly PG; --prepare-only читает только файлы."""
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
MODE = 'linked-native-continuation'
BASELINE_SHA = 'd40f6e9dd6a89f87592dcd3e3d6fe21e3b4b2a3d4e665fe2d72e35dc2c558913'
THIN = 'work/s3-t3-economy/c2-followup-candidate24/runs/followup8-37add8892e9f462faac0cd2aa8627e6d'
WARM = 'work/s3-c2-reconnect-timer/warm-staged/runs/warm8-89b3c35176bd4522b797d8e4d5355569'
THIN_SHA = 'bab5e87d9b1ff7a445ad09be5e0b1a24c4abd948482bad95a20ed5f40c1053a4'
WARM_SHA = '16399e725e78e069c0f4a5fe5abf5096c6a25a08a65b6e42e9f8375f9700c563'
REFERENCES = {}


def require(ok, code):
    if not ok:
        raise ValueError(code)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def unique(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result


def read(path, maximum=64*1024*1024):
    path = Path(path).absolute()
    require(not any(p.is_symlink() for p in (path, *path.parents)), 'PRIVATE_SYMLINK')
    info = path.stat()
    require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
            and stat.S_IMODE(info.st_mode) == 0o600 and 2 <= info.st_size <= maximum, 'PRIVATE_INPUT_FILE')
    REFERENCES[str(path)] = digest(path)
    return json.loads(path.read_text(), object_pairs_hook=unique)


def write(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2, allow_nan=False)
        stream.write('\n')


def core(view):
    fields = ('id', 'parent', 'template', 'slot', 'quantity', 'condition', 'maximum', 'charge', 'waterMl', 'boltState', 'chamberState')
    return {'money': view['self']['money'], 'items': sorted(({k: row.get(k) for k in fields}
            for row in view['inventory']['items']), key=lambda r: r['id'])}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('mode', choices=(MODE,))
    parser.add_argument('--run', required=True, choices=('t3-r1',))
    flags = parser.add_mutually_exclusive_group(required=True)
    flags.add_argument('--execute-owned-read-only', action='store_true')
    flags.add_argument('--prepare-only', action='store_true', help='Только linked input/artifact SHA, без dotnet/PG/native')
    args = parser.parse_args()
    require(args.run == 't3-r1', 'CANONICAL_T3_R1_ONLY')
    require(digest(BASE/'linked-baseline.json') == BASELINE_SHA, 'FROZEN_BASELINE_SHA')
    baseline, build = read(BASE/'linked-baseline.json'), read(BASE/'build-manifest.json')
    REFERENCES.pop(str((BASE/'build-manifest.json').absolute()))  # Own build metadata is sealed separately, not a historical native input.
    for name, expected in build['sources'].items():
        require(digest(ROOT/name) == expected, 'FROZEN_READER_DOMAIN_OR_BINARY_CHANGED')
    for name, expected in baseline['old_artifacts_sha256'].items():
        read(ROOT/name)
        require(digest(ROOT/name) == expected, 'OLD_PARTIAL_ARTIFACT_CHANGED')
    spec = importlib.util.spec_from_file_location('composite_readonly_isolated', ROOT/'tools/s3/isolated-world.py')
    isolated = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(isolated)
    values = isolated.load(args.run)  # Canonical private files only; no service startup.
    require(values.get('run') == 't3-r1' and values['run_id'] == baseline['run_id']
            and values['server'] == baseline['server_id'], 'CANONICAL_OLD_ACTOR8_NAMESPACE')
    stand = isolated.run_path(args.run)
    population = read(stand/'private/population.json')
    rows = [r for r in population['accounts'] if r.get('ordinal') == 8]
    require(population.get('purpose') == isolated.PURPOSE and population['run_id'] == values['run_id']
            and population['server_id'] == values['server'] and len(rows) == 1, 'OWNED_POPULATION')
    row = rows[0]
    require(row['account_id'] == baseline['actor_account_id'] and row['account_id'] != values['owner_account']
            and row.get('world_owner') is False and row.get('kind') == 'economy-basic', 'FIXED_ORDINARY_ACTOR8')
    before_summary_path = ROOT/baseline['before44']['summary']
    before_summary = read(before_summary_path)
    before_path = before_summary_path.parent/'snapshot.json'
    before = read(before_path)
    require(digest(before_summary_path) == baseline['before44']['sha256'] and before_summary.get('status') == 'PASS'
            and before_summary.get('phase') == 'before' and before_summary.get('checks') == 44
            and digest(before_path) == before_summary['snapshot_sha256'], 'ORIGINAL_BEFORE44_IMMUTABLE')
    require(before['actor_id'] == row['account_id'] and before['run_id'] == values['run_id']
            and before['server_id'] == values['server'] and before['run'] == 't3-r1', 'ORIGINAL_BEFORE_NAMESPACE')
    roots = {'partial': (ROOT/baseline['partial_summary']).parent, 'thin': ROOT/THIN, 'warm': ROOT/WARM}
    summaries = {role: read(path/'summary.json') for role, path in roots.items()}
    require(digest(roots['thin']/'summary.json') == THIN_SHA and digest(roots['warm']/'summary.json') == WARM_SHA,
            'EXPLICIT_ACTUAL_THIN_WARM_SUMMARY_SHA')
    require(summaries['partial']['failure'] == 'NATIVE_PROBE_FAILED'
            and summaries['thin']['followup_complete'] is True and summaries['warm']['warm8_native_window_complete'] is True,
            'AUTHENTIC_PARTIAL_THIN_WARM_CLASSIFICATION')
    transports = {role: read(path/'private-transports.json') for role, path in roots.items()}
    require([len(transports[k]) for k in ('partial', 'thin', 'warm')] == [2, 1, 2]
            and all(t['metrics'].get('lease_cleanup_confirmed') is True and t['metrics'].get('native_exit_code') == 0
                    for group in transports.values() for t in group), 'ALL_FIVE_OWN_NATIVE_LEASES_CLEANED')
    for path in roots.values():
        require(read(path/'sources-before.json') == read(path/'sources-after.json'), 'AUTHENTIC_STAGE_SOURCE_UNCHANGED')
    steps = {role: read(path/'private-steps.json') for role, path in roots.items()}

    def actual(role, label):
        candidates = [r for r in steps[role] if r['label'] == label or r['label'].startswith(label+'-busy-retry-')]
        require(candidates and len({r.get('operation') for r in candidates}) == 1, 'ACTUAL_LABEL_OPERATION_UNIQUE')
        accepted = []
        for entry in candidates:
            path = Path(entry['evidence'])
            require(path.parent.parent == stand/'private' and re.fullmatch(r'native-[0-9a-f]{32}', path.parent.name)
                    and re.fullmatch(r'step-[0-9]{4}\.json', path.name), 'ACTUAL_NATIVE_STEP_SCOPE')
            sample = read(path, 600*1024)
            require(sample['purpose'] == isolated.PURPOSE and sample['run_id'] == values['run_id']
                    and sample['server_id'] == values['server'] and sample['protocol'] == 204
                    and sample['owner_public_id'] == baseline['owner_public_id'], 'ACTUAL_NATIVE_OWNER_NAMESPACE')
            if sample['status'] == 'response_error' and sample.get('response', {}).get('error') == 'Busy':
                continue
            accepted.append({'operation': entry.get('operation'), 'sample': sample, 'source_sha256': digest(path),
                             'source_path': str(path), 'source_role': role})
        require(len(accepted) == 1, 'ACTUAL_STEP_MISSING_OR_AMBIGUOUS')
        return accepted[0]

    old_labels = ['accept-supply', 'accept-workshop', 'submit-supply-cloth', 'complete-supply', 'claim-supply-first',
        'claim-supply-second', 'reject-synthetic-metal', 'craft-bandage', 'craft-saved-replay-after-hands',
        'crafted-bandage-sale-quote', 'crafted-bandage-sale', 'C2-reservation-pending-observed']
    for label in ['gather-supply-cloth', 'gather-workshop-metal-a', 'gather-workshop-metal-b', 'gather-craft-cloth', 'gather-interrupted-craft-cloth']:
        old_labels.extend((label, label+'-saved-replay'))
    selected = {label: actual('partial', label) for label in old_labels}
    selected.update({label: actual('thin', label) for label in ['C2-reservation-only-replay-reject',
        'submit-workshop-metal-a', 'submit-workshop-metal-b', 'complete-workshop']})
    selected.update({label: actual('warm', label) for label in ['C3-real-pending', 'C3-reservation-replay-reject']})
    initial = actual('partial', 'unused-ordinary-view-5')['sample']['response']
    thin_final, warm_final = read(roots['thin']/'native-final.json'), read(roots['warm']/'native-final.json')
    require(thin_final['core'] == warm_final['core'] == baseline['expected_final_core'], 'ACTUAL_LINKED_FINAL_CORES_EXACT')
    final_labels = [r['label'] for r in steps['warm'] if r.get('kind') == 'request'
                    and 'C3-final-readback-view-' in r['label'] and '-busy-retry-' not in r['label']]
    require(len(final_labels) == 1, 'WARM_FINAL_ACTUAL_READBACK_LABEL')
    final_wire = actual('warm', final_labels[0])['sample']
    require(core(final_wire['response']) == warm_final['core'], 'WARM_FINAL_CORE_BINDS_ACTUAL_RESPONSE')
    observer_path = stand/'private/native-993c73dcc03d41618da044cd3ffac7cf/summary.json'
    observer = read(observer_path)
    require(observer.get('route_complete') is True and observer.get('failure') is None
            and observer.get('ordinal') == 8 and observer.get('owner_public_id') == baseline['owner_public_id']
            and observer.get('client', {}).get('native_exit_code') == 0
            and observer.get('client', {}).get('lease_cleanup_confirmed') is True
            and all(s['kind'] in ('arrival', 'snapshot', 'menu', 'wait', 'capture') and s['passed'] for s in observer['steps']),
            'SUBSEQUENT_READONLY_GUI_OBSERVER_ONLY')
    payload = {'purpose': isolated.PURPOSE, 'run': 't3-r1', 'run_id': values['run_id'], 'server_id': values['server'],
        'bootstrap_owner_id': values['owner_account'], 'actor_id': row['account_id'], 'actor_ordinal': 8, 'before': before,
        'before_sha256': digest(before_path), 'native_summary': summaries['partial'], 'native_final': warm_final,
        'native_steps': selected, 'native_plan': {'initial_core': core(initial), 'expected_final_core': baseline['expected_final_core'],
            'expected_earned_delta': {'GeneralXp': 335, 'GatheringXp': 75, 'CraftingXp': 5, 'TradingXp': 5}},
        'composite': {'mode': MODE, 'thin_summary': summaries['thin'], 'warm_summary': summaries['warm'], 'thin_final': thin_final,
            'warm_window': read(roots['warm']/'private-warm-window.json'), 'final_wire': final_wire,
            'authentic_summary_references': {role: {'path': str(path/'summary.json'), 'sha256': digest(path/'summary.json')}
                                            for role, path in roots.items()},
            'subsequent_readonly_gui_observer': {'path': str(observer_path), 'sha256': digest(observer_path), 'not_gameplay_segment': True},
            'one_uninterrupted_native_run_claimed': False, 'intermediate_cold_thin_body_id_available': False}}
    require(all(digest(Path(path)) == expected for path, expected in REFERENCES.items()), 'INPUT_CHANGED_DURING_COMPOSITION')
    sealed_path = BASE/'actual-input-pins.json'
    require(args.prepare_only or sealed_path.is_file(), 'ACTUAL_INPUT_FREEZE_REQUIRED_BEFORE_PG')
    if sealed_path.is_file():
        sealed = read(sealed_path)
        current = {p: h for p, h in REFERENCES.items() if p != str(sealed_path.absolute())}
        require(current == sealed, 'FROZEN_ACTUAL_COMPOSITE_INPUT_CHANGED')
    output = BASE/(('prepared-' if args.prepare_only else 'after-')+uuid.uuid4().hex)
    output.mkdir(mode=0o700)
    write(output/'input.json', payload)
    write(output/'input-sha256.json', REFERENCES)
    write(output/'source-build-manifest.json', build)
    if args.prepare_only:
        write(output/'prepare-summary.json', {'status': 'ACTUAL_COMPOSITE_PREPARED_NO_PG', 'actual_native_segments': 3,
            'own_native_sessions': 5, 'selected_actual_steps': len(selected), 'input_files': len(REFERENCES), 'db_connections': 0,
            'typed_verified': False, 't3_go': False})
        print('Composite prepared: segments=3; database=0; '+str(output/'prepare-summary.json'))
        return 0
    env = isolated.child_environment(values)
    env.update(DEVGAME_QA_READBACK_INPUT=str(output/'input.json'), DEVGAME_QA_READBACK_OUTPUT=str(output),
               DEVGAME_QA_ALLOW_OWNED_READ_ONLY='1')
    fd = os.open(output/'process.log', os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(fd, 'w') as log:
        result = subprocess.run([str(Path.home()/'.dotnet/dotnet'), str(BASE/'bin/Release/net10.0/Composite.dll'), MODE],
            env=env, stdout=log, stderr=subprocess.STDOUT, timeout=150)
    require(all(digest(Path(path)) == expected for path, expected in REFERENCES.items())
            and all(digest(ROOT/path) == expected for path, expected in build['sources'].items()), 'SOURCE_OR_INPUT_CHANGED_DURING_READBACK')
    summary = read(output/'summary.json')
    print(json.dumps({'mode': MODE, 'status': summary['status'], 'checks': summary.get('checks'), 'code': summary.get('code'),
        'summary': str(output/'summary.json'), 'sha256': digest(output/'summary.json'), 'one_uninterrupted_native_run': False}))
    return result.returncode


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z][A-Z0-9_]{2,95}', str(error)) else 'COMPOSITE_SETUP_REJECTED'
        print('Composite: '+code, file=sys.stderr)
        raise SystemExit(1)
