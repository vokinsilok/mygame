#!/usr/bin/env python3
"""Только известный failed r2 prefix → оставшийся business tail; старый macro остаётся FAIL."""
import argparse, ast, asyncio, fcntl, hashlib, importlib.util, json, os, re, signal, sys, time, uuid
from pathlib import Path
HERE = Path(__file__).resolve().parent
ROOT = Path('/Users/vokinsilok/DevGame')
N, D = 1793527727, 1793527907

def need(value, code):
    if not value:
        raise ValueError(code)

def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()

def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    value = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(value)
    return value

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--client', required=True, type=Path)
    parser.add_argument('--execute', action='store_true')
    parser.add_argument('--runtime', required=True, type=Path)
    parser.add_argument('--runtime-sha256', required=True)
    args = parser.parse_args()
    manifest = json.loads((HERE / 'manifest.json').read_text())
    for name, expected in manifest['source_pins'].items():
        need(digest(ROOT / name) == expected, 'PINNED_SOURCE_CHANGED')
    need(digest(HERE / 'remaining-business.py') == manifest['runner_sha256'], 'RUNNER_CHANGED')
    need(digest(ROOT / manifest['failed_summary']) == manifest['failed_summary_sha256'], 'FAILED_PREFIX_CHANGED')
    stand = ROOT / 'work/s3-t3-stand/stands/t3-calendar-r2'
    need(args.runtime.absolute().parent == stand and not args.runtime.is_symlink()
         and re.fullmatch(r'runtime-[0-9]{8}-[0-9]{6}-[0-9a-f]{8}-[1-9][0-9]*\.json', args.runtime.name), 'RUNTIME_CANONICAL')
    need(args.runtime.absolute() == max(stand.glob('runtime-*.json'), key=lambda p: p.stat().st_mtime_ns), 'RUNTIME_NOT_LATEST')
    need(digest(args.runtime) == args.runtime_sha256, 'ROOT_RUNTIME_CHANGED')
    need(args.client.absolute() == Path(manifest['client']) and digest(args.client) == manifest['client_sha256'], 'CLIENT_BINDING')
    args.client, args.client_sha256 = args.client.absolute(), manifest['client_sha256']
    need(N <= time.time() < N + 860, 'ORIGINAL_WORK_DEADLINE_EXPIRED')
    if not args.execute:
        print('Addressed source bindings present; no runtime started')
        return 0
    cal = module('r2_original_calendar', ROOT / 'tools/s3/calendar-route.py')
    native = cal.module('r2_native', 'gameplay-probe.py')
    economy = cal.module('r2_economy', 'economic-route.py')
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
            args.run, args.label = 't3-calendar-r2', 'addr-r2-' + uuid.uuid4().hex[:8]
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
            os.kill(ready['world_pid'], 0)
            self.seed = native.read_private(self.stand / 'evidence/population-seed.json', 1048576)
            need(self.seed['run_id'] == self.values['run_id'] and self.seed['server_id'] == self.values['server'], 'SEED_IDENTITY')
            self.calendar = self.seed['result']['calendar']
            self.n, self.d = self.calendar['captured_real_unix_seconds'], self.calendar['deadline_unix_seconds']
            need(self.n == N and self.d == D and self.d == self.n + 180 and self.calendar['outage_lot_deadline_unix_seconds'] == D + 150
                 and self.calendar['clock_override'] is False and self.calendar['profile'] == 'calendar-offline-v1', 'UNCHANGED_REAL_TIME_PROFILE')
            self.started_wall, self.started_mono = time.time(), time.monotonic()
            self.end = self.started_mono + (N + 900 - self.started_wall)
            self.work_end = self.end - 40
            population = native.read_private(self.stand / 'private/population.json', 1048576)
            need(population['seeded'] is True and population['run_id'] == self.values['run_id'] and population['server_id'] == self.values['server'], 'POPULATION_IDENTITY')
            self.rows = {r['ordinal']: r for r in population['accounts']}
            self.initial = {r['ordinal']: r['snapshot'] for r in self.seed['result']['declarations']}
            need(len(self.rows) == len(self.initial) == 50, 'POPULATION_COUNT')
            self.output = self.stand / 'private' / ('calendar-business-' + args.label)
            need(not self.output.exists(), 'OUTPUT_EXISTS')
            self.output.mkdir(mode=0o700)
            self.lock = os.open(self.stand / '.calendar-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
            fcntl.flock(self.lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            self.phase_lock = os.open(self.output / '.unused-phase.lock', os.O_RDWR | os.O_CREAT | os.O_EXCL, 0o600)
            marker = self.stand / 'private/calendar-addressed-business-r2-started.json'
            self.iso.private_write(marker, json.dumps({'purpose': cal.PURPOSE, 'run_id': self.values['run_id'], 'failed_summary_sha256': manifest['failed_summary_sha256'], 'output': str(self.output)}) + '\n')
            self.counter, self.last_note = 0, self.started_mono
            self.world_stopped = False
            self.child = self.actor = self.context = self.heartbeat = None
            self.interrupted = asyncio.Event()
            self.summary = {'purpose': cal.PURPOSE, 'run': args.run, 'label': args.label, 'N': N, 'D': D,
                'maximum_end_unix_seconds': N + 900, 'checks': {}, 'values': {}, 'phases': [], 'children': [], 'cleanup': {},
                'gaps': ['ORIGINAL_MACRO_FAILED_ROOM_RENDERER_NOT_FOCUSED', 'OUTAGE_NOT_REPEATED_IN_R2', 'R9_ROOT_SEPARATE', 'NOT_WHOLE_CALENDAR'],
                'failure': None, 'remaining_business_complete': False, 'programmatic_sequence_complete': False,
                'runtime_pass': False, 'full_t3_complete': False, 'original_failed_summary_sha256': manifest['failed_summary_sha256']}
            self.before_sources = dict(manifest['source_pins'])
            self.before_sources[str(HERE.relative_to(ROOT) / 'remaining-business.py')] = digest(__file__)
            self.save('sources-before.json', self.before_sources)
        async def execute_remaining(self):
            world, path = await self.inspect('current-before-business')
            self.check_rent_storage(world)
            for key, outcome, recipient in [('active_lot', 1, 3), ('unsold_lot', 2, 1)]:
                lot = self.lot(world, key)
                self.check(lot['Status'] == 2 and lot['Outcome'] == outcome and lot['EscrowsReleased'] is True
                    and lot['Item'] is not None and lot['RecipientId'] == self.rows[recipient]['account_id'], 'CURRENT_PENDING_' + key)
            for ordinal, delta in [(1, 142), (2, 100), (3, 0)]:
                actor = await self.inspect('current-wallet', ordinal)
                self.check(actor['money'] == self.initial[ordinal]['money'] + delta, 'BEFORE_BUSINESS_WALLET_' + str(ordinal))
            self.summary['original_macro_still_failed'] = True
            await scope['remaining_tail'](self, path)
    async def run():
        driver = Remaining()
        for sig in (signal.SIGINT, signal.SIGTERM):
            asyncio.get_running_loop().add_signal_handler(sig, driver.interrupted.set)
        try:
            await driver.execute_remaining()
        except Exception as error:
            driver.summary['failure'] = cal.error_code(error)
        finally:
            await driver.cleanup()
        print('R2 remaining business only; summary=' + str(driver.output / 'summary.json'), flush=True)
        cleanup = driver.summary['cleanup']
        clean = not any(k in cleanup for k in ('actor_error', 'room_actor_error', 'world_error', 'forced_child_group', 'forced_actor_process')) and not cleanup['owned_native_processes_remaining']
        return 0 if driver.summary['remaining_business_complete'] and not driver.summary['failure'] and clean else 1
    return asyncio.run(run())

if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        print('Addressed r2 rejected: ' + (str(error) if isinstance(error, ValueError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
