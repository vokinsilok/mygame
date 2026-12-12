#!/usr/bin/env python3
"""Независимые обычные business cases на existing r2;600s нового окна, original900 FAIL."""
import argparse, ast, asyncio, fcntl, hashlib, importlib.util, json, os, re, signal, sys, time, uuid
from pathlib import Path
HERE = Path(__file__).resolve().parent
ROOT = Path('/Users/vokinsilok/DevGame')
N, D = 1793527727, 1793527907; LAUNCH_WALL, LAUNCH_MONO = time.time(), time.monotonic()
def need(value, code):
    if not value: raise ValueError(code)
def digest(path): return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    value = importlib.util.module_from_spec(spec); spec.loader.exec_module(value)
    return value
def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--execute', action='store_true')
    parser.add_argument('--native-child', action='store_true')
    parser.add_argument('--run', choices=['t3-calendar-r2'], default='t3-calendar-r2')
    for name in ('client', 'runtime', 'index', 'preflight'): parser.add_argument('--'+name, type=Path, required=name in ('client','runtime'))
    parser.add_argument('--route')
    parser.add_argument('--client-sha256')
    parser.add_argument('--runtime-sha256', required=True)
    args = parser.parse_args()
    manifest = json.loads((HERE / 'manifest.json').read_text())
    for name, expected in manifest['source_pins'].items():
        need(digest(ROOT / name) == expected, 'PINNED_SOURCE_CHANGED')
    need(digest(HERE / 'independent-business.py') == manifest['runner_sha256'], 'RUNNER_CHANGED')
    need(digest(ROOT / manifest['failed_summary']) == manifest['failed_summary_sha256'], 'FAILED_PREFIX_CHANGED')
    need(digest(ROOT / manifest['R9_summary']) == manifest['R9_summary_sha256'], 'R9_PREFIX_CHANGED')
    need(digest(ROOT / manifest['post_R9_current_export']) == manifest['post_R9_current_export_sha256'], 'POST_R9_CAPTURE_CHANGED')
    stand = ROOT / 'work/s3-t3-stand/stands/t3-calendar-r2'
    need(args.runtime.absolute().parent == stand and not args.runtime.is_symlink()
         and re.fullmatch(r'runtime-[0-9]{8}-[0-9]{6}-[0-9a-f]{8}-[1-9][0-9]*\.json', args.runtime.name), 'RUNTIME_CANONICAL')
    need(args.runtime.absolute() == max(stand.glob('runtime-*.json'), key=lambda p: p.stat().st_mtime_ns), 'RUNTIME_NOT_LATEST')
    need(digest(args.runtime) == args.runtime_sha256, 'ROOT_RUNTIME_CHANGED')
    need(args.client.absolute() == Path(manifest['client']) and digest(args.client) == manifest['client_sha256'], 'CLIENT_BINDING')
    args.client, args.client_sha256 = args.client.absolute(), manifest['client_sha256']
    if not args.execute: print('Independent source bindings present; no runtime started'); return 0
    cal = module('r2_original_calendar', ROOT / 'tools/s3/calendar-route.py')
    native = cal.module('r2_native', 'gameplay-probe.py')
    economy = cal.module('r2_economy', 'economic-route.py')
    if args.native_child:
        values = native.isolated.load(args.run)
        index = native.read_private(args.index)
        allowed = {'collect': {1, 2, 3}, 'rent-recovery': {0, 4, 6}, 'withdraw': {4, 6}}
        need(index['purpose'] == native.PURPOSE and index['run_id'] == values['run_id'] and index['phase'] in allowed and args.index.absolute().parent.parent == stand / 'private', 'CHILD_INDEX_IDENTITY')
        rows = [r for r in index['routes'] if r['file'] == args.route]
        need(len(rows) == 1 and Path(args.route).name == args.route, 'CHILD_ROUTE_INDEXED')
        row = rows[0]
        need(row['ordinal'] in allowed[index['phase']] and row['rendered_required'] is False, 'CHILD_OWNER_SCOPE_NO7')
        class IndependentNative(economy.GuardedNative):
            async def tick(self):
                await super().tick()
                status = self.directory / 'status.json'
                if status.exists(): need(native.read_private(status)['protocol'] == 204, 'CHILD_PROTOCOL')
        native.NativeClient = IndependentNative; pre = native.read_private(args.preflight)
        need(pre['run_id'] == values['run_id'] and pre['server_id'] == values['server'] and pre['readonly_inspection'] is True, 'NATIVE_PREFLIGHT_BINDING')
        expected = pre['snapshot']; need(expected['public_id'] == row['expected_owner'], 'NATIVE_PREFLIGHT_OWNER')
        route = native.read_private(args.index.absolute().parent / args.route)
        need(route['steps'][2]['id'] == 'before' and route['steps'][2]['action'] == 'view', 'PREFIX_VIEW_GATE')
        templates = 'Rifle Magazine Ammo Torso Pants Boots Backpack Knife Food Water Bandage Medkit Detector Battery ArtifactCase Artifact Cloth RepairKit Metal Saline Sedative Splint Painkiller Antiseptic Enterosorbent Antibiotic Radio ArmorVest Helmet M700 M700FixedMagazine Ammo308'.split()
        slots = 'Storage Weapon Torso Pants Boots Backpack Sheath CaseMount Attachment Hands Armor Headgear Chamber'.split()
        old_expect, checked = native.expectations, []
        def strict_before(sample, step):
            old_expect(sample, step)
            if step['id'] == 'before':
                reply = sample['response']; items = reply['inventory']['items']
                need(reply['self']['publicId'] == expected['public_id'] and reply['self']['money'] == expected['money'], 'NATIVE_PREFLIGHT_WALLET_OWNER')
                typed = [(i['uid'], i['parent_uid'], templates.index(i['template'])+1, slots.index(i['slot']), i['quantity'], i['h'], i['m'], (i['water_ml'] if i['template'] == 'Water' else i['charge_seconds']), i['water_ml'], i['contaminated'], i['bolt'], i['chamber']) for i in expected['items']]
                actual = [tuple(i[k] for k in ('id','parent','template','slot','quantity','condition','maximum','charge','waterMl','contaminated','boltState','chamberState')) for i in items]
                need(len(actual) == len({i[0] for i in actual}) and sorted(actual) == sorted(typed), 'NATIVE_PREFLIGHT_EXACT_UID_CORE')
                checked.append(True)
        native.expectations = strict_before  # Добавляет fail-closed gate до следующей команды; old expectations сохраняются.
        lock = os.open(stand / '.calendar-native.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            call = argparse.Namespace(run=args.run, ordinal=row['ordinal'], client=args.client, route=args.index.absolute().parent / args.route, seconds=145, headless=True, expected_owner=row['expected_owner'])
            result = asyncio.run(native.run(call))
            need(checked == [True], 'NATIVE_PREFLIGHT_NOT_OBSERVED')
            need(all(digest(ROOT / name) == expected for name, expected in manifest['source_pins'].items()), 'CHILD_SOURCE_CHANGED')
            return result
        finally:
            os.close(lock)
    tree = ast.parse((ROOT / 'tools/s3/calendar-route.py').read_text())
    klass = next(n for n in tree.body if isinstance(n, ast.ClassDef) and n.name == 'CalendarRun')
    execute = next(n for n in klass.body if getattr(n, 'name', '') == 'execute')
    start = next(i for i, n in enumerate(execute.body) if isinstance(n, ast.Assign)
                 and isinstance(n.value, ast.Constant) and n.value.value == 'collect')
    body = execute.body[start:-1]  # Только unchanged collect→rent→withdraw→final; не original success flag.
    body += ast.parse("self.summary['remaining_business_complete'] = True").body
    fn = ast.AsyncFunctionDef(name='remaining_tail', args=ast.arguments(posonlyargs=[], args=[ast.arg(arg='self'), ast.arg(arg='path')], kwonlyargs=[], kw_defaults=[], defaults=[]), body=body, decorator_list=[])
    scope = dict(cal.__dict__)
    exec(compile(ast.fix_missing_locations(ast.Module(body=[fn], type_ignores=[])), '<pinned-original-calendar-tail>', 'exec'), scope)
    class Remaining(cal.CalendarRun):
        def __init__(self):
            self.args, self.native, self.economy, self.iso = args, native, economy, native.isolated
            args.run, args.label = 't3-calendar-r2', 'ind-r2-' + uuid.uuid4().hex[:8]
            self.values = self.iso.load(args.run)
            need(self.values['run_id'] == manifest['run_id'] and self.values['server'] == manifest['server_id']
                 and self.values.get('initial_profile') == 'calendar-offline-v1', 'EXACT_R2_IDENTITY')
            self.stand = self.iso.run_path(args.run)
            failed = native.read_private(ROOT / manifest['failed_summary'])
            need(failed['failure'] == 'ROOM_RENDERER_NOT_FOCUSED' and failed['failure_stage'] == 'live-room'
                 and failed['N'] == N and failed['D'] == D and failed['maximum_end_unix_seconds'] == N + 900
                 and failed['programmatic_sequence_complete'] is False
                 and failed['cleanup']['owned_native_processes_remaining'] == [], 'EXACT_FAILED_PREFIX')
            ready = native.read_private(args.runtime, 16384)
            need(ready['run'] == args.run and ready['run_id'] == self.values['run_id'] and ready['server_id'] == self.values['server']
                 and ready['profile'] == native.PROFILE and ready['protocol_revision'] == 204
                 and ready['world_image'] == manifest['world_image']
                 and re.fullmatch(r'devgame-s3-qa-[0-9a-f]{12}', ready['world_container'])
                 and re.fullmatch(r'[0-9a-f]{24}', ready['world_owner']), 'ROOT_RUNTIME_IDENTITY')
            os.kill(ready['world_pid'], 0); self.seed = native.read_private(self.stand / 'evidence/population-seed.json', 1048576)
            need(self.seed['run_id'] == self.values['run_id'] and self.seed['server_id'] == self.values['server'], 'SEED_IDENTITY')
            self.calendar = self.seed['result']['calendar']
            self.n, self.d = self.calendar['captured_real_unix_seconds'], self.calendar['deadline_unix_seconds']
            need(self.n == N and self.d == D and self.d == self.n + 180 and self.calendar['outage_lot_deadline_unix_seconds'] == D + 150 and self.calendar['clock_override'] is False and self.calendar['profile'] == 'calendar-offline-v1', 'UNCHANGED_REAL_TIME_PROFILE')
            self.started_wall, self.started_mono = LAUNCH_WALL, LAUNCH_MONO
            self.end = self.started_mono + 600
            self.work_end = self.end - 40
            population = native.read_private(self.stand / 'private/population.json', 1048576)
            need(population['seeded'] is True and population['run_id'] == self.values['run_id'] and population['server_id'] == self.values['server'], 'POPULATION_IDENTITY')
            self.rows = {r['ordinal']: r for r in population['accounts']}; self.initial = {r['ordinal']: r['snapshot'] for r in self.seed['result']['declarations']}
            need(len(self.rows) == len(self.initial) == 50, 'POPULATION_COUNT')
            self.output = self.stand / 'private' / ('calendar-independent-business-' + args.label)
            self.output.mkdir(mode=0o700)
            self.lock = os.open(self.stand / '.calendar-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
            fcntl.flock(self.lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            self.phase_lock = os.open(self.output / '.unused-phase.lock', os.O_RDWR | os.O_CREAT | os.O_EXCL, 0o600)
            marker = self.stand / 'private/calendar-independent-business-r2-started.json'
            self.iso.private_write(marker, json.dumps({'purpose': cal.PURPOSE, 'run_id': self.values['run_id'], 'failed_summary_sha256': manifest['failed_summary_sha256'], 'output': str(self.output)}) + '\n')
            self.counter, self.last_note = 0, self.started_mono; self.world_stopped = False
            self.child = self.actor = self.context = self.heartbeat = None; self.interrupted = asyncio.Event()
            self.summary = {'purpose': cal.PURPOSE, 'run': args.run, 'label': args.label, 'N': N, 'D': D,
                'maximum_end_unix_seconds': self.started_wall + 600, 'independent_window_seconds': 600, 'original900macro_failed': True, 'checks': {}, 'values': {}, 'phases': [], 'children': [], 'cleanup': {},
                'gaps': ['ORIGINAL_MACRO_FAILED_ROOM_RENDERER_NOT_FOCUSED', 'OUTAGE_NOT_REPEATED_IN_R2', 'R9_ROOT_SEPARATE', 'NOT_WHOLE_CALENDAR'],
                'failure': None, 'remaining_business_complete': False, 'programmatic_sequence_complete': False,
                'runtime_pass': False, 'full_t3_complete': False, 'original_failed_summary_sha256': manifest['failed_summary_sha256']}
            self.before_sources = dict(manifest['source_pins'])
            self.before_sources[str(HERE.relative_to(ROOT) / 'independent-business.py')] = digest(__file__)
            self.save('sources-before.json', self.before_sources)
        async def child_command(self, command, label, seconds=30):
            if len(command) > 1 and command[1] == str(cal.SCRIPTS / 'calendar-native.py'):
                index = native.read_private(Path(command[command.index('--index')+1])); row = next(r for r in index['routes'] if r['file'] == command[command.index('--route')+1])
                if index['phase'] == 'collect' and row['ordinal'] == 1:
                    path = Path(command[command.index('--index')+1]).parent / row['file']; route = native.read_private(path)
                    moves = [x for x in route['steps'] if x['kind'] == 'move']
                    expected = [(.625, {'$ref': 'before.current_position.z'}), (.625,5.2), (.5,3.25), (7.75,3.25), (7.75,4), (9.5,5.75), (9.5,7.75), (8.5,8.75), (8.5,9)]
                    need(row['file'] == '01-unsold_lot.json' and moves == [dict(id='auction-walk-'+str(i), kind='move', x=x, z=z, tolerance=.15, sprint=False, timeout=25) for i,(x,z) in enumerate(expected)], 'ACTOR1_PATTERN_CHANGED')
                    before = digest(path); requests = [x for x in route['steps'] if x['kind'] == 'request']
                    route['steps'] = [x for x in route['steps'] if x['id'] not in {'auction-walk-7','auction-walk-8'}]
                    need([x for x in route['steps'] if x['kind'] == 'request'] == requests, 'ACTOR1_BUSINESS_CHANGED')
                    native.write_private(path, route)
                    self.save('actor1-private-route-audit.json', {'path': str(path), 'before_sha256': before, 'after_sha256': digest(path), 'stance': [9.5,7.75], 'business_requests_unchanged': True})
                    self.check(True, 'ACTOR1_PRIVATE_REVIEWED_STANCE_ONLY')
                pre = await self.inspect('native-preflight-' + label, row['ordinal'])
                pre_path = self.output / ('preflight-' + label + '.json')
                self.iso.private_write(pre_path, json.dumps({'run_id': self.values['run_id'], 'server_id': self.values['server'], 'readonly_inspection': True, 'snapshot': pre}) + '\n')
                command = [sys.executable, str(HERE / 'independent-business.py'), '--execute', '--native-child',
                    '--runtime', str(args.runtime), '--runtime-sha256', args.runtime_sha256, '--preflight', str(pre_path), *command[2:]]
                seconds = min(seconds, 150)
            return await super().child_command(command, label, seconds)
        async def execute_remaining(self):
            world, path = await self.inspect('current-before-business')
            self.check(world['result']['readonly_inspection'] is True, 'CURRENT_WORLD_READONLY')
            self.check_rent_storage(world)
            self.check(self.lot(world, 'warning_lot')['OfflineWarningDeliveredUnixSeconds'] == 1793528428, 'DURABLE_ROOT_R9_STAMP')
            for key, outcome, recipient in [('active_lot', 1, 3), ('unsold_lot', 2, 1)]:
                lot = self.lot(world, key)
                self.check(lot['Status'] == 2 and lot['Outcome'] == outcome and lot['EscrowsReleased'] is True
                    and lot['Item'] is not None and lot['RecipientId'] == self.rows[recipient]['account_id']
                    and all(lot[k] == manifest['pending_lots'][key][k] for k in ('Version','Item','Escrows','SettlementOperationId')),  'CURRENT_PENDING_' + key)
            for ordinal, delta in [(1, 142), (2, 100), (3, 0)]:
                actor = await self.inspect('current-wallet', ordinal)
                self.check(actor['money'] == self.initial[ordinal]['money'] + delta, 'BEFORE_BUSINESS_WALLET_' + str(ordinal))
            self.summary['original_macro_still_failed'] = True
            await scope['remaining_tail'](self, path)
    async def run():
        driver = Remaining()
        for sig in (signal.SIGINT, signal.SIGTERM): asyncio.get_running_loop().add_signal_handler(sig, driver.interrupted.set)
        try:
            await driver.execute_remaining()
        except Exception as error:
            driver.summary['failure'] = cal.error_code(error)
        finally:
            await driver.cleanup()
        print('Independent r2 business600 only; original900FAIL; summary=' + str(driver.output / 'summary.json'), flush=True)
        cleanup = driver.summary['cleanup']
        clean = not any(k in cleanup for k in ('actor_error', 'room_actor_error', 'world_error', 'forced_child_group', 'forced_actor_process')) and not cleanup['owned_native_processes_remaining']
        return 0 if driver.summary['remaining_business_complete'] and not driver.summary['failure'] and clean else 1
    return asyncio.run(run())
if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        print('Independent r2 rejected: ' + (str(error) if isinstance(error, ValueError) else type(error).__name__), file=sys.stderr); raise SystemExit(1)
