#!/usr/bin/env python3
"""Root-only readonly linked D1/prelist partials + A1-only after; no combined native PASS."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]


def need(value, code):
    if not value:
        raise ValueError(code)


def sha(path):
    need(not any(p.is_symlink() for p in (path, *path.parents)), 'INPUT_SYMLINK')
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(path, value):
    fd = os.open(path, os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2, allow_nan=False)
        stream.write('\n')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--execute-owned-read-only', action='store_true')
    p.add_argument('--confirm-world-stopped', action='store_true')
    p.add_argument('--helper-sha256', required=True)
    p.add_argument('--after-manifest-sha256', required=True)
    for name in ('before', 'native', 'dissolve-native', 'pre-race-native', 'server-build-artifact', 'calendar-metadata'):
        p.add_argument('--'+name, type=Path, required=True);p.add_argument('--'+name+'-sha256', required=True)
    args = p.parse_args()
    need(args.execute_owned_read_only and args.confirm_world_stopped, 'ROOT_READONLY_AND_STOPPED_DECLARATION_BEFORE_ENV')
    own = json.loads((HERE/'composite-wrapper-manifest-v5.json').read_text())
    need(sha(Path(__file__).resolve()) == own['wrapper_sha256'], 'REVIEWED_COMPOSITE_WRAPPER')
    pins = {ROOT/name: h for name, h in own['fixed_input_sha256'].items()}
    need(all(sha(path) == h for path, h in pins.items()), 'FIXED_HISTORICAL_INPUT_CHANGED')
    pins[Path(__file__).resolve()] = own['wrapper_sha256'];pins[HERE/'composite-wrapper-manifest-v5.json'] = sha(HERE/'composite-wrapper-manifest-v5.json')
    def pin(path, h=None):
        path = path.absolute();observed = sha(path)
        need((h is None or observed == h) and (path not in pins or pins[path] == observed), 'LINK_CHANGED_DURING_PREFLIGHT')
        pins[path] = observed
        return observed
    stage = HERE/'after-v5'
    need(re.fullmatch('[0-9a-f]{64}', args.after_manifest_sha256) and sha(stage/'manifest.json') == args.after_manifest_sha256, 'REVIEWED_AFTER_MANIFEST')
    manifest = json.loads((stage/'manifest.json').read_text())
    for name, h in manifest['input_sha256'].items():pin(ROOT/name, h)
    need(all(sha(path) == h for path, h in pins.items()), 'SOURCE_DECODER_OR_INPUT_PIN_CHANGED')
    helper = stage/'bin/Release/net10.0/TypedFinalCases.After.dll'
    need(re.fullmatch('[0-9a-f]{64}', args.helper_sha256) and sha(helper) == args.helper_sha256, 'ACTUAL_COMPILED_HELPER_SHA')
    pins[helper] = args.helper_sha256;pins[stage/'manifest.json'] = args.after_manifest_sha256
    for name, h in manifest['decoder_sha256'].items():
        need(sha(helper.parent/name) == h, 'ACTUAL_LOCAL_PRODUCTION_DECODER_PIN');pins[helper.parent/name] = h
    spec = importlib.util.spec_from_file_location('typed_cases_native', ROOT/'tools/s3/gameplay-probe.py')
    n = importlib.util.module_from_spec(spec);spec.loader.exec_module(n)
    values = n.isolated.load('t3-r1')
    population = n.read_private(n.isolated.run_path('t3-r1')/'private/population.json')
    b = n.read_private(HERE.parent/'private/bindings.json')
    need(values['run_id'] == b['run_id'] == population['run_id'] and values['server'] == b['server_id'] == population['server_id']
         and values['ready'] is True and population['seeded'] is True, 'CANONICAL_EXISTING_T3_R1')
    roles = (1, 2, 3, 10, 11, 12)
    actors = {str(i): b['actors'][str(i)]['character_id'] for i in roles}
    for i in roles:
        row = next(r for r in population['accounts'] if r['ordinal'] == i)
        need(row['account_id'] == actors[str(i)] and row['world_owner'] is False, 'EXACT_ORDINARY_OWNERSHIP_NO_CREDENTIAL_READ')
    need(len(set(actors.values())) == 6 and values['owner_account'] not in actors.values(), 'ORDINARY_SIX_NOT_OWNER')
    operations = {f'{i}:{label}': str(uuid.uuid5(uuid.UUID(b['run_id']), f'finalcases:auction-r1:{i}:{label}')) for i, labels in
                  [(1, ('deposit-obligation', 'reject-nonempty', 'withdraw-obligation', 'dissolve-125', 'closed-room-reject',
                        'dissolve-group-room-enter', 'dissolve-exit-before-close-exit')), (10, ('list', 'list-quote')),
                   (11, ('buy', 'collect')), (12, ('buy', 'collect'))] for label in labels}
    links = {}
    for name in ('before', 'native', 'dissolve_native', 'pre_race_native', 'server_build_artifact', 'calendar_metadata'):
        path = getattr(args, name).absolute();h = getattr(args, name+'_sha256')
        need(re.fullmatch('[0-9a-f]{64}', h) and sha(path) == h, 'EXPLICIT_LINKED_AFTER_INPUT_SHA')
        pin(path, h);links[name] = {'path': str(path), 'sha256': h}
        if name != 'native':need(h == own['fixed_roles'][name]['sha256'] and str(path) == str(ROOT/own['fixed_roles'][name]['path']), 'FIXED_LINK_ROLE')
    before = n.read_private(args.before, 67108864)
    native = n.read_private(args.native);dissolve = n.read_private(args.dissolve_native);prelist = n.read_private(args.pre_race_native)
    need(before['mode'] == 'before' and before['readonly_verified'] is True and before['run_id'] == b['run_id']
         and before['server_id'] == b['server_id'], 'EXACT_READONLY_BEFORE_CHAIN')
    need(args.native.absolute().parent.parent == HERE.parent/'runs' and args.native.name == 'summary.json'
         and native['status'] == 'NATIVE_A1_ONLY_TYPED_PENDING' and native['failure'] is None
         and not native['cleanup_errors'] and native['sources_inputs_unchanged'] is True, 'AUTHENTIC_A1_ONLY_COMPLETE_CLEAN')
    need(native['mode'] == 'linked-native-continuation-a1-only' and native['linked_d1_partial'] == own['a1_linked_d1_contract']
         and native['pre_race_native'] == own['a1_pre_race_contract'], 'AUTHENTIC_LINKED_CONTINUATION_CONTRACT')
    need(dissolve['status'] == 'FAILED' and dissolve['failure'] == 'UNREVIEWED_ARRIVAL_ANCHOR' and not dissolve['cleanup_errors']
         and dissolve['sources_inputs_unchanged'] is True and dissolve['cases']['dissolve']['native'] == 'passed'
         and set(dissolve['cases']) == {'dissolve'}, 'AUTHENTIC_D1_PARTIAL_NOT_MACRO_PASS')
    need(prelist['status'] == 'FAILED' and prelist['failure'] == 'UNREVIEWED_ARRIVAL_ANCHOR' and not prelist['cases']
         and not prelist['cleanup_errors'] and prelist['sources_inputs_unchanged'] is True, 'AUTHENTIC_PRELIST_PARTIAL_NO_AUCTION_CASE')
    need(native['cases']['race']['server_overlap'] is True and native['cases']['race']['native'] == 'passed'
         and native['cases']['race']['winner_ordinal'] in (11, 12) and set(native['cases']) == {'race'}, 'A1_RACE_ONLY')
    need(native['runtime_sha256'] == dissolve['runtime_sha256'] == prelist['runtime_sha256'] == own['runtime_sha256']
         and native['linux13_sha256'] == dissolve['linux13_sha256'] == prelist['linux13_sha256'] == own['linux13_bootstrap_sha256'], 'SAME_ACTUAL_RUNTIME_LINUX13')
    for summary, live, absent in ((dissolve, {1, 10}, {11, 12}), (prelist, {10, 11}, {12}), (native, {10, 11, 12}, set())):
        rows = {a['ordinal']: a for a in summary['actors']}
        need(len(rows) == len(summary['actors']) and set(rows) == live | absent and 0 < summary['elapsed_seconds'] <= 600, 'NATIVE_SEGMENT_SCOPE_BOUND')
        need(all(rows[i]['sessions'] == 1 and rows[i]['metrics']['native_exit_code'] == 0
                 and rows[i]['metrics']['lease_cleanup_confirmed'] is True for i in live), 'SEVEN_REAL_CLEAN_LEASES')
        need(all(rows[i]['sessions'] == 0 and rows[i]['metrics'] is None for i in absent), 'PARTIAL_BUYERS_NEVER_BOOTED')
    selected, pre_race = {}, {}
    labels = set(operations_key.split(':', 1)[1] for operations_key in operations) | {
        'dissolve-replay', 'list-quote', 'barrier-buy', 'winner-replay', 'loser-repeat', 'collect-replay', 'arrival-continue'}
    for summary_path, segment in ((args.dissolve_native, 'd1'), (args.pre_race_native, 'prelist'), (args.native, 'final')):
        index = summary_path.parent/'private-steps.json';pin(index)
        rows = n.read_private(index)
        if segment == 'd1':need([r['label'] for r in rows if r['ordinal'] == 10] == own['partial_seller_labels'], 'NO_D1_SELLER_AUCTION_BUSINESS')
        if segment == 'prelist':need([(r['ordinal'], r['label']) for r in rows] == [tuple(x) for x in own['prelist_index_labels']], 'NO_PRELIST_QUOTE_LIST_BUY_BUSINESS')
        for row in rows:
            ordinal = row['ordinal']
            need(ordinal in ({1, 10} if segment == 'd1' else {10, 11} if segment == 'prelist' else {10, 11, 12}), 'STEP_ORDINAL_SCOPE')
            extra = segment == 'prelist' or segment == 'd1' and ordinal == 10
            path = Path(row['evidence']);key = (summary_path.parent.name+':' if extra else '')+f"{ordinal}:{row['label']}"
            need(path.parent.parent == n.isolated.run_path('t3-r1')/'private'
                 and re.fullmatch(r'step-[0-9]{4}\.json', path.name), 'OWN_NATIVE_STEP_PATH')
            sample = n.read_private(path)
            need(sample['owner_public_id'] == b['actors'][str(ordinal)]['public_id']
                 and sample['run_id'] == b['run_id'] and sample['server_id'] == b['server_id']
                 and sample['purpose'] == n.PURPOSE and sample['version'] == n.PROFILE and sample['protocol'] == 204
                 and sample['sequence'] == row['sequence'] and sample['status'] == row['status'], 'NATIVE_STEP_OWNER_SEQUENCE_SCOPE')
            observed = pin(path)
            if not extra and row['label'] not in labels:continue
            target = pre_race if extra else selected;need(key not in target, 'NO_DUPLICATE_SELECTED_STEP')
            target[key] = {'metadata': row, 'sample': sample, 'sha256': observed}
    required = {f'1:{label}' for label in ('deposit-obligation', 'reject-nonempty', 'withdraw-obligation', 'dissolve-125',
        'closed-room-reject', 'dissolve-replay', 'dissolve-group-room-enter', 'dissolve-exit-before-close-exit', 'arrival-continue')}
    winner = native['cases']['race']['winner_ordinal'];loser = 12 if winner == 11 else 11
    required |= {'10:list-quote', '10:list', '10:arrival-continue', f'{loser}:loser-repeat'}
    required |= {f'{i}:{label}' for i in (11, 12) for label in ('barrier-buy', 'arrival-continue')}
    required |= {f'{winner}:{label}' for label in ('winner-replay', 'collect', 'collect-replay')}
    need(required <= selected.keys() and len(pre_race) == 42, 'ALL_SELECTED_ACKS_SEVEN_LEASES_NO_OVERWRITE')
    traces = {}
    for name in ('server-race-trace.json', 'server-buy-replay-trace.json'):
        path = args.native.parent/name;pin(path);traces[name] = n.read_private(path)
        need(len(traces[name]) == 6, 'TWO_AUTHENTIC_SIX_EVENT_TRACES')
    calendar_metadata = n.read_private(args.calendar_metadata)
    need(set(calendar_metadata) == {'rows', 'startup_readonly', 'transaction_readonly'}
         and calendar_metadata['startup_readonly'] == calendar_metadata['transaction_readonly'] == 'on', 'FIXED_CALENDAR_METADATA_READONLY')
    calendars = calendar_metadata['rows']
    need(type(calendars) is list and len(calendars) == 2 and len({row['operation_id'] for row in calendars}) == 2
         and all(row['character_id'] not in actors.values() and row['has_world_receipt'] is True for row in calendars), 'TWO_FIXED_CALENDAR_RECEIPTS_OUTSIDE_SIX')
    input_data = {'purpose': 'devgame-s3-finalcases-readonly-v1', 'mode': 'after', 'run_id': b['run_id'], 'server_id': b['server_id'],
        'foreign_server_id': values['foreign_server'], 'actors': actors, 'bindings': b, 'operations': operations,
        'before': before, 'native': native, 'dissolve_native': dissolve, 'pre_race_native': prelist, 'native_steps': selected, 'pre_race_boot_steps': pre_race,
        'traces': traces, 'calendar_metadata': calendar_metadata, 'server_build_artifact': n.read_private(args.server_build_artifact), 'linked_kind': 'D1_PARTIAL_PLUS_A1_ONLY'}
    output_parent = HERE/'runs';n.isolated.private_directory(output_parent, create=True)
    output = output_parent/('after-composite-'+uuid.uuid4().hex);output.mkdir(mode=0o700)
    save(output/'input.json', input_data)
    env = {k: v for k, v in os.environ.items() if k in {'PATH', 'HOME', 'USER', 'LOGNAME', 'TMPDIR', 'LANG', 'DOTNET_ROOT'} or k.startswith('LC_')}
    env.update(DEVGAME_PLATFORM_DB=n.isolated.connection(values, 'common'), DEVGAME_WORLD_DATABASE=n.isolated.connection(values, 'world'),
        DEVGAME_S3_QA_PURPOSE=n.PURPOSE, DEVGAME_S3_QA_RUN_NAME='t3-r1', DEVGAME_S3_QA_RUN_ID=b['run_id'],
        DEVGAME_S3_QA_SERVER_ID=b['server_id'], DEVGAME_WORLD_ID=b['server_id'], DEVGAME_SERVER_ID=b['server_id'],
        DEVGAME_WORLD_OWNER_CHARACTER_ID=values['owner_account'], DEVGAME_S3_QA_FINALCASES_READ_ONLY='1')
    start = time.time();monotonic = time.monotonic()
    result = subprocess.run(['dotnet', str(helper), '--execute-owned-read-only', str(output/'input.json'), str(output)],
                            env=env, capture_output=True, text=True, timeout=150)
    end = time.time();elapsed = time.monotonic()-monotonic
    save(output/'helper-output.json', {'stdout': result.stdout[-65536:], 'stderr': result.stderr[-65536:], 'exit_code': result.returncode})
    need(result.returncode == 0 and elapsed <= 150, 'READONLY_HELPER_SUCCESS_DEADLINE')
    report = n.read_private(output/'summary.json');capture = n.read_private(output/'capture.json', 67108864)
    need(capture['readonly_verified'] is True and report['readonly_verified'] is True, 'ACTUAL_TYPED_READONLY_VERDICT')
    need(report['decoder_sha256'] == manifest['decoder_sha256'], 'ACTUALLY_LOADED_PRODUCTION_DECODERS')
    need(all(sha(path) == h for path, h in pins.items()), 'SOURCE_BINARY_LINKED_INPUTS_STEPS_UNCHANGED')
    save(output/'binding.json', {'mode': 'after-linked-composite', 'input_sha256': sha(output/'input.json'),
        'capture_sha256': sha(output/'capture.json'), 'helper_sha256': args.helper_sha256, 'decoder_sha256': manifest['decoder_sha256'],
        'after_manifest_sha256': args.after_manifest_sha256, 'wrapper_manifest_sha256': sha(HERE/'composite-wrapper-manifest-v5.json'),
        'linked_inputs': links, 'all_observed_file_sha256': {str(path): h for path, h in pins.items()},
        'original_d1_macro_failed': True, 'original_prelist_failed': True, 'combined_native_pass_claimed': False, 'world_stopped_root_declared': True,
        'started_unix': start, 'completed_unix': end, 'elapsed_monotonic': elapsed, 'exit_code': result.returncode})
    print(json.dumps({'status': report['status'], 'checks': report['checks'], 'capture': str(output/'capture.json'),
        'sha256': sha(output/'capture.json'), 'summary_sha256': sha(output/'summary.json'), 'combined_native_pass_claimed': False}))


if __name__ == '__main__':
    try:main()
    except Exception as error:
        print('TYPED_FINAL_COMPOSITE_REFUSED_'+(str(error) if isinstance(error, ValueError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
