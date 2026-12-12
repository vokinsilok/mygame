#!/usr/bin/env python3
"""Два обычных headless no-fire viewer; запуск только с отдельной reviewed binding."""
import argparse
import asyncio
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import signal
import stat
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
RUN = 't3-visual-corpse-s3b-r1'
RID = '4ecfdf74f82b4ea8aef81413cc001ef4'
WORLD = '627b1fae-7420-4177-9128-3ad5e7bab657'
ACTOR = '949dd73b-82e1-4536-8f5b-67bdc719d6fd'
TARGET = '7665a210-3c36-4140-ad6e-be016e198541'
OWNERS = {2: 'DG-0dc6e70d3d37f8356f0b02eb03b4e947', 3: 'DG-77f4db2a1813a1e999ae8e6ae1747080'}
SOURCE = '41bbbedaf98032a3f39d70c4893c55c6cb526aae1e91e1797eac093af7aa5b14'
CLIENT = '9cf524d235ebe34ec1285a1c84ba2c399e66e667c47ae96c7875499c61746a1e'
OVERLAY = '6a68f7a2d93ef72f0dff4bd2946858ba275fd4f8f157e006afd5b4473179807c'
SERVER = '267a4189f963397ae91afd2572d7554d16b41bae5d75691d9f517fff1de7ea4b'
HELPER = 'ca806b15bd50336fe02a75f7af1c6bb245fe96ea33e72e4e8b0f751a35c9bd63'


def need(ok, code):
    if not ok:
        raise ValueError(code)


def sha(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def load(path, limit=1048576):
    path = Path(path)
    need(path.is_absolute() and not any(p.is_symlink() for p in (path, *path.parents)), 'ABSOLUTE_NO_SYMLINK')
    need(path.is_file() and path.stat().st_size <= limit, 'BOUNDED_JSON_FILE')
    return json.loads(path.read_text(), parse_constant=lambda _: need(False, 'NONFINITE_JSON'))


def ref(value):
    need(isinstance(value, dict) and set(value) == {'path', 'sha256'}, 'EXPLICIT_REF_REQUIRED')
    need(isinstance(value['sha256'], str) and len(value['sha256']) == 64 and sha(value['path']) == value['sha256'], 'INPUT_SHA_CHANGED')
    return load(value['path'])


def inventory_tree(base, files, count):
    base = Path(base)
    need(len(files) == count, 'EXACT_BUNDLE_COUNT')
    actual = {str(p.relative_to(base)) for p in base.rglob('*') if p.is_file()}
    need(actual == set(files), 'FULL_BUNDLE_INVENTORY_CHANGED')
    for relative, expected in files.items():
        path = base / relative
        need(not path.is_symlink() and path.is_relative_to(base) and sha(path) == expected, 'BUNDLE_BYTE_CHANGED')


def route_guard(route, ordinal):
    need(route.get('purpose') == 'devgame-s3-qa-v1' and route.get('run_id') == RID, 'ROUTE_IDENTITY')
    expected = [('arrival', None), ('request', None), ('snapshot', None)]
    expected += [(kind, seconds if kind == 'wait' else None) for seconds in (10, 10, 10, 5) for kind in ('wait', 'snapshot')]
    need(len(route['steps']) == len(expected), 'EXACT_READONLY_ROUTE')
    for step, (kind, seconds) in zip(route['steps'], expected):
        need(step['kind'] == kind and 0.2 <= step['timeout'] <= 30 and step['expect']['owner_public_id'] == OWNERS[ordinal], 'READONLY_ROUTE_ORDER')
        allowed = {'id', 'kind', 'timeout', 'expect'}
        if kind == 'arrival':
            allowed.add('choice'); need(step.get('choice') == 0, 'CONTINUE_ONLY')
        if kind == 'request':
            allowed.update(('action', 'args')); need(step.get('action') == 'view' and step.get('args') == {}, 'READONLY_VIEW_ONLY')
        if kind == 'wait':
            allowed.add('seconds'); need(step.get('seconds') == seconds and seconds <= 10, 'NEUTRAL_WAIT_CAP10')
        need(set(step) <= allowed, 'NO_EXTRA_COMMAND_FIELDS')
    def recursive(value):
        if isinstance(value, dict):
            if 'kind' in value:
                need(value['kind'] in {'arrival', 'request', 'snapshot', 'wait'}, 'NO_FIRE_OR_MUTATING_COMMAND')
            need(not {'operation', 'target', 'aim', 'item', 'button_name', 'menu', '$ref'} & set(value), 'NO_HIDDEN_INTENT')
            for item in value.values(): recursive(item)
        elif isinstance(value, list):
            for item in value: recursive(item)
    recursive(route)


def guards(b):
    need(b.get('purpose') == 'devgame-s3-no-fire-shape-viewers-v1' and b.get('execution_ready') is True, 'ROOT_READY_BINDING_REQUIRED')
    need(b['viewer_sha256'] == sha(__file__) and b['run'] == RUN and b['run_id'] == RID and b['server_id'] == WORLD, 'VIEWER_BINDING_IDENTITY')
    query = str(uuid.UUID(b['query_id']))
    need(query == b['query_id'] and query not in {'4fbf5271-2c8b-5d30-a2cd-c8373c7fb321', '4d19bd7c-42a6-4d12-a769-80fb73709a84'}, 'QUERY_NOT_WEAPON_OPERATION')
    sources = ref(b['source_manifest']); need(b['source_manifest']['sha256'] == SOURCE and len(sources) == 459, 'SOURCE459_EXACT')
    for path, expected in sources.items(): need(sha(ROOT / path) == expected, 'ACTIVE_SOURCE_CHANGED')
    need(sha(ROOT / 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs') == HELPER, 'CLIENT_HELPER_CHANGED')
    need(sha(ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3QaWeaponFault.cs') == 'cc7bef2fac7743a70fa3c8c8a749a72b893af2c9f929689deb3983a2a3cdf802', 'ACTIVE_QA_SOURCE_NOT_RESTORED')
    client = ref(b['client_manifest']); need(b['client_manifest']['sha256'] == CLIENT and client['source_flat_pins_sha256'] == SOURCE, 'CANONICAL_MAC33_SOURCE')
    app = client['builds']['Mac33']; inventory_tree(app['path'], app['files'], 311)
    need(str(Path(app['path']) / app['executable']) == b['client'] and sha(b['client']) == app['executable_sha256'], 'CLIENT_ENTRY_EXACT')
    server = ref(b['server_manifest']); need(b['server_manifest']['sha256'] == SERVER and server['source_flat_pins_sha256'] == SOURCE and server['outside459_QA_overlay_sha256'] == OVERLAY, 'SEPARATE_SHAPE20_SOURCE')
    need(server['kind'] == 'TEMPORARY_NO_FIRE_SHAPE_QUERY_NOT_CANONICAL_LOAD_IMAGE' and server['actual_compile_exit_code'] == 0 and server['protocol'] == 204, 'TEMPORARY_SERVER_NOT_CANONICAL')
    inventory_tree(server['path'], server['files'], 955)
    for value in b['source_inputs'].values(): need(sha(value['path']) == value['sha256'], 'SDK_SOURCE_CHANGED')
    ref(b['compile_witness']); ref(b['observer_manifest'])
    plan = ref(b['controller_plan']); runtime = ref(b['runtime']); outer = ref(b['preflight'])
    need(plan['execution_ready'] is True and plan['new_fire_authorized'] is False and plan['accepted_shots_preserved'] == 2, 'NO_NEW_FIRE_AUTHORIZATION')
    need((plan['run'], plan['run_id'], plan['server_id'], plan['actor'], plan['target'], plan['query_id']) == (RUN, RID, WORLD, ACTOR, TARGET, query), 'START_PLAN_IDENTITY')
    need(plan['temporary_server_manifest'] == b['server_manifest'] and plan['QA_overlay_sha256'] == OVERLAY, 'START_PLAN_TEMP_IMAGE')
    need(plan['allowed_client_commands'] == ['arrival-continue-only', 'read-only-view', 'snapshot', 'neutral-wait'], 'START_PLAN_NO_FIRE_WHITELIST')
    need(runtime['run'] == RUN and runtime['run_id'] == RID and runtime['server_id'] == WORLD and runtime['profile'] == 's3.0.0-dev' and runtime['protocol_revision'] == 204, 'CURRENT_RUNTIME_IDENTITY')
    need(runtime['qa_shape_query'] == {'plan_sha256': b['controller_plan']['sha256'], 'query_id': query, 'outside459_QA_overlay_sha256': OVERLAY}, 'EXACT_NO_FIRE_RUNTIME_QA')
    need(not any(v for k, v in runtime.items() if k.startswith('qa_') and k != 'qa_shape_query'), 'NO_OTHER_QA_MODE')
    need(runtime['world_bundle_manifest'] == b['server_manifest'] and runtime['world_bundle_path'] == server['path'] and runtime['canonical_default_or_perf_image'] is False, 'DIAGNOSTIC_IMAGE_SCOPE')
    need(outer['runtime_sha256'] == b['runtime']['sha256'] and outer['runtime_path'] == b['runtime']['path'] and outer['run_id'] == RID and outer['server_id'] == WORLD and outer['world_log'] == runtime['world_log'], 'OWNED_PREFLIGHT_CURRENT_RUNTIME')
    need(outer['source_manifest_sha256'] == SOURCE and outer['build_manifest_sha256'] == CLIENT and outer['server_game_assembly_sha256'] == server['game_assembly_sha256'], 'PREFLIGHT_SOURCE_IMAGE')
    need(all(outer[k] is True for k in ('fault_flags_off', 'shape_query_exact', 'source459_exact', 'server955_exact', 'actual_readonly_temp_mount_verified', 'actual_binary_arguments_verified', 'actual_explicit_environment_flags_verified')) and outer['authoritative_online_before_native'] == 0 and outer['new_fire_authorized'] is False, 'ROOT_OWNED_LIVE_PREFLIGHT')
    need(plan['before_checkpoints'] == b['checkpoints'], 'ACTUAL_POSTMISS_CP_REFS')
    for ordinal, value in zip((2, 3), b['checkpoints']):
        cp = ref(value); s = cp['result']['snapshot']
        need(cp['run_id'] == RID and cp['server_id'] == WORLD and s['public_id'] == OWNERS[ordinal] and s['money'] == 100000 and s['ammunition'] == {2: 58, 3: 60}[ordinal] and s['health'] == 100 and s['blood_ml'] == 5000 and s['life'] == 'Conscious' and s['sleeping'] is False and len(s['items']) == 18, 'POSTMISS_HEALTHY_SAVED_CHECKPOINT')
    for ordinal in (2, 3): route_guard(ref(b['routes'][str(ordinal)]), ordinal)
    return runtime


def create(path, value):
    raw = (json.dumps(value, ensure_ascii=False, allow_nan=False, separators=(',', ':')) + '\n').encode()
    need(len(raw) <= 65536, 'PRIVATE_OUTPUT64K')
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream: stream.write(raw)


def rows_since(path, identity, offset, query):
    marker = b'S3_QA_SHAPE_QUERY '
    with Path(path).open('rb') as stream:
        st = os.fstat(stream.fileno())
        need((st.st_dev, st.st_ino) == identity and offset <= st.st_size <= offset + 1048576, 'OWNED_LOG_WINDOW1M_NO_ROTATION')
        stream.seek(offset); raw = stream.read(1048576 + 1)
    expected = {kind + '_hash': hashlib.sha256(('s3-qa-shape-v1:' + RID + ':' + kind + ':' + value).encode()).hexdigest() for kind, value in (('world', WORLD), ('actor', ACTOR), ('target', TARGET), ('query', query))}
    result = []
    for line in raw[:raw.rfind(b'\n') + 1].splitlines():
        if marker not in line: continue
        need(len(line) <= 16384, 'SHAPE_ROW16K')
        row = json.loads(line.split(marker, 1)[1])
        need(row.get('query_hash') == expected['query_hash'], 'UNEXPECTED_OWN_LOG_QUERY')
        need(row.get('purpose') == 'devgame-s3-qa-v1' and row.get('kind') == 'no_fire_shape_query_v1' and type(row.get('sequence')) is int and 1 <= row['sequence'] <= 3, 'SHAPE_ROW_SOURCE_SCHEMA')
        for key, value in expected.items():
            if key in row: need(row[key] == value, 'SHAPE_ROW_CORRELATION')
        complete_identity = all(key in row for key in expected)
        need(complete_identity or isinstance(row.get('diagnostic_error'), str), 'PARTIAL_ROW_MUST_DECLARE_ERROR')
        if complete_identity: need(row.get('protocol') == 204 and row.get('read_only') is True and row.get('no_fire') is True and row.get('runtime_hit_proof') is False, 'READONLY_NOT_HIT_PROOF_ROW')
        result.append({'raw_line_sha256': hashlib.sha256(line).hexdigest(), 'raw_line_bytes': len(line), 'identity_complete': complete_identity, 'row': row})
    need(len(result) <= 3 and len({r['row']['sequence'] for r in result}) == len(result), 'MAX3_UNIQUE_ACTUAL_ROWS')
    return result


async def execute(b, output, started, runtime):
    spec = importlib.util.spec_from_file_location('shape_existing_economic', ROOT / 'tools/s3/economic-route.py')
    e = importlib.util.module_from_spec(spec); spec.loader.exec_module(e)
    n = e.native
    clients, launches, ready, owner_ids = {}, {}, {}, {}
    tasks = []
    original_expectations = n.expectations
    def checked(sample, step):
        original_expectations(sample, step)
        ordinal = next(i for i in (2, 3) if sample.get('owner_public_id') == OWNERS[i])
        owner_id = sample.get('owner_client_id')
        need(type(owner_id) is int and owner_id >= 0 and owner_ids.get(ordinal, owner_id) == owner_id, 'CURRENT_OWN_CLIENT_ID')
        owner_ids[ordinal] = owner_id
        medical = sample.get('medical', {})
        need(sample.get('life') == 0 and sample.get('sleeping') is False and sample.get('blood') == 5000 and medical.get('shock') == medical.get('pain') == 0 and medical.get('body_health') == [40,100,80,60,60,80,80] and medical.get('body_bleeding') == [0]*7, 'ORDINARY_NO_FIRE_HEALTH')
        items = sample.get('inventory', [])
        need(len(items) == 18 and len({v['id'] for v in items}) == 18 and sum(v['quantity'] for v in items if v['template'] in (3,32)) == {2:58,3:60}[ordinal] and sample.get('shots') == 0, 'NO_NEW_SHOTS_AMMO18UID')
        if step['id'] == 'continue_saved': ready[ordinal] = time.monotonic()
    class Tracked(e.GuardedNative):
        def __init__(self, args, *rest):
            super().__init__(args, *rest); clients[args.ordinal] = self; self.stop_complete = False
        async def start(self):
            if self.args.ordinal == 3: need(2 in ready and time.monotonic() - ready[2] <= 1, 'SECOND_START_AFTER_FIRST_CONTINUE_WITHIN1S')
            await super().start()
            launches[self.args.ordinal] = time.monotonic()
            if self.args.ordinal == 3: need(launches[3] - ready[2] <= 1, 'SECOND_PROCESS_SPAWN_WITHIN1S')
        async def stop(self):
            await super().stop(); self.stop_complete = True
    n.NativeClient, n.expectations = Tracked, checked
    log = Path(runtime['world_log']); info = log.stat()
    need(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600 and info.st_uid == os.getuid() and info.st_nlink == 1 and not log.is_symlink(), 'CURRENT_PRIVATE_WORLD_LOG')
    offset, identity = info.st_size, (info.st_dev, info.st_ino)
    failure = None
    try:
        def args(ordinal):
            return argparse.Namespace(run=RUN, ordinal=ordinal, client=Path(b['client']), route=Path(b['routes'][str(ordinal)]['path']), seconds=70, headless=True, expected_owner=OWNERS[ordinal], probe_command_limit=80, probe_status_interval=.2, probe_metrics_only=False)
        tasks.append(asyncio.create_task(n.run(args(2))))
        while 2 not in ready:
            need(time.monotonic() < started + 90 and not tasks[0].done(), 'FIRST_CONTINUE_NOT_OBSERVED')
            await asyncio.sleep(.01)
        tasks.append(asyncio.create_task(n.run(args(3))))
        loop = asyncio.get_running_loop()
        for sig in (signal.SIGINT, signal.SIGTERM): loop.add_signal_handler(sig, lambda: [t.cancel() for t in tasks])
        results = await asyncio.wait_for(asyncio.gather(*tasks), max(.01, started + 90 - time.monotonic()))
        need(results == [0, 0], 'READONLY_NATIVE_ROUTE_FAILED')
        need(set(owner_ids) == {2,3} and owner_ids[2] != owner_ids[3], 'TWO_DISTINCT_ACTUAL_OWNERS')
    except BaseException as error:
        failure = str(error)[:96] if isinstance(error, ValueError) else type(error).__name__
    finally:
        for task in tasks:
            if not task.done(): task.cancel()
        try:
            await asyncio.wait_for(asyncio.gather(*tasks, return_exceptions=True), max(.01, started + 119 - time.monotonic()))
            incomplete = [client for client in clients.values() if not client.stop_complete]
            if incomplete:
                await asyncio.wait_for(asyncio.gather(*(c.stop() for c in incomplete), return_exceptions=True), max(.01, started + 119 - time.monotonic()))
        except BaseException:
            failure = failure or 'OWNED_CLEANUP_DEADLINE'
        n.NativeClient, n.expectations = e.GuardedNative, original_expectations
    summaries = []
    for ordinal, client in clients.items():
        path = client.directory / 'summary.json'
        summaries.append({'ordinal': ordinal, 'summary': {'path': str(path), 'sha256': sha(path)} if path.exists() else None, 'metrics': client.metrics})
        if not (client.stop_complete and client.metrics.get('native_exit_code') == 0 and client.metrics.get('lease_cleanup_confirmed') is True and not client.metrics.get('logout_error') and not client.metrics.get('cleanup_error')): failure = failure or 'OWNED_CLEANUP_NOT_CONFIRMED'
    rows = []
    try:
        rows = rows_since(log, identity, offset, b['query_id'])
        create(output / 'shape-rows.json', {'actual_rows': rows, 'observed_rows': len(rows), 'not_all_three_required': True, 'runtime_hit_proof': False})
        guards(b)
    except Exception as error:
        failure = failure or (str(error)[:96] if isinstance(error, ValueError) else type(error).__name__)
    if time.monotonic() >= started + 120: failure = failure or 'WHOLE_DEADLINE120'
    create(output / 'summary.json', {'purpose': b['purpose'], 'status': 'FAILED' if failure else 'SCOPED_NO_FIRE_VIEWERS_COMPLETE', 'failure': failure, 'run_id': RID, 'server_id': WORLD, 'binding_sha256': b['_binding_sha256'], 'query_id': b['query_id'], 'clients': summaries, 'owner_client_ids': owner_ids, 'elapsed_seconds': time.monotonic()-started, 'launch_after_first_continue_seconds': launches.get(3, ready.get(2,0))-ready.get(2,0), 'actor3_continue_observed': 3 in ready, 'world_log_offset_before_viewers': offset, 'shape_rows_observed': len(rows), 'shape_observation_pending': not rows, 'diagnostic_errors': [r['row'].get('diagnostic_error') for r in rows if r['row'].get('diagnostic_error')], 'new_fire_intents': 0, 'accepted_shots_preserved': 2, 'raw_hit_ACK_or_ballistic_proof': False, 'canonical_or_performance_claim': False, 'T3_PASS': False})
    return 1 if failure else 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--binding', required=True, type=Path)
    parser.add_argument('--binding-sha256', required=True)
    parser.add_argument('--execute-owned-qa', action='store_true')
    args = parser.parse_args()
    need(args.execute_owned_qa, 'EXPLICIT_ROOT_EXECUTE_REQUIRED')
    started = time.monotonic()
    need(sha(args.binding) == args.binding_sha256, 'BINDING_SHA')
    b = load(args.binding); runtime = guards(b); b['_binding_sha256'] = args.binding_sha256
    need(time.monotonic() < started + 90, 'PRECHECK_WORK_DEADLINE90')
    create(HERE / ('first-only-' + b['query_id'] + '.json'), {'binding_sha256': args.binding_sha256, 'new_fire_intents': 0})
    parent = HERE / 'runs'; parent.mkdir(mode=0o700, exist_ok=True)
    output = parent / ('shape-viewers-' + uuid.uuid4().hex); output.mkdir(mode=0o700)
    return asyncio.run(execute(b, output, started, runtime))


if __name__ == '__main__':
    raise SystemExit(main())
