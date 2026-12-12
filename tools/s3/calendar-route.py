#!/usr/bin/env python3
"""Один bounded calendar QA run существующего READY stand; без create/seed/reset/clock override."""
import argparse
import asyncio
import copy
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import signal
import stat
import sys
import time
import uuid

ROOT = Path(__file__).resolve().parents[2]
PURPOSE = 'devgame-s3-qa-v1'
SCRIPTS = ROOT / 'tools/s3'
PAINT = ROOT / 'work/s3-t3-calendar-prep/paint-staged/routes'


def need(value, code):
    if not value:
        raise ValueError(code)


def module(name, file):
    spec = importlib.util.spec_from_file_location(name, SCRIPTS / file)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def error_code(error):
    text = str(error)
    return text if isinstance(error, ValueError) and re.fullmatch(r'[A-Z][A-Z0-9_]{2,95}', text) else type(error).__name__


class CalendarRun:
    def __init__(self, args, native, economy):
        self.args, self.native, self.economy = args, native, economy
        self.iso = native.isolated
        self.values = self.iso.load(args.run)
        need(self.values.get('initial_profile') == 'calendar-offline-v1', 'CALENDAR_PROFILE')
        self.stand = self.iso.run_path(args.run)
        self.seed = native.read_private(self.stand / 'evidence/population-seed.json', 1048576)
        need(self.seed.get('run_id') == self.values['run_id'] and self.seed.get('server_id') == self.values['server'], 'SEED_IDENTITY')
        self.calendar = self.seed['result']['calendar']
        need(self.calendar.get('profile') == 'calendar-offline-v1' and self.calendar.get('clock_override') is False, 'SEED_PROFILE')
        self.n = self.calendar['captured_real_unix_seconds']
        self.d = self.calendar['deadline_unix_seconds']
        need(self.d == self.n + 180 and self.calendar['outage_lot_deadline_unix_seconds'] == self.d + 150, 'SEED_DEADLINES')
        self.started_wall, self.started_mono = time.time(), time.monotonic()
        need(self.n <= self.started_wall <= self.d - 65, 'TOO_LATE_FOR_NEW_CALENDAR_RUN')
        self.end = self.started_mono + (self.n + 900 - self.started_wall)
        self.work_end = self.end - 40
        population = native.read_private(self.stand / 'private/population.json', 1048576)
        need(population.get('seeded') is True and population.get('run_id') == self.values['run_id']
             and population.get('server_id') == self.values['server'], 'POPULATION_IDENTITY')
        self.rows = {r['ordinal']: r for r in population['accounts']}
        self.initial = {r['ordinal']: r['snapshot'] for r in self.seed['result']['declarations']}
        need(len(self.rows) == len(self.initial) == 50, 'POPULATION_COUNT')
        self.output = self.stand / 'private' / ('calendar-route-' + args.label)
        need(not self.output.exists() and not self.output.is_symlink(), 'OUTPUT_EXISTS_RETAINED')
        self.output.mkdir(mode=0o700)
        self.iso.private_directory(args.phases)
        need(args.phases.absolute().parent == self.stand / 'private', 'PHASE_DIRECTORY_LOCATION')
        need(not (args.phases / 'request.json').exists() and not (args.phases / 'response.json').exists(), 'PHASE_DIRECTORY_NOT_FRESH')
        self.phase_lock = os.open(args.phases / '.calendar-driver.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        fcntl.flock(self.phase_lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        self.lock = os.open(self.stand / '.calendar-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        fcntl.flock(self.lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        marker = self.stand / 'private/calendar-route-started.json'
        self.iso.private_write(marker, json.dumps({'purpose': PURPOSE, 'run_id': self.values['run_id'],
            'label': args.label, 'started_at': self.started_wall}) + '\n')
        self.nonce, self.phase_number = uuid.uuid4().hex, 0
        self.counter, self.last_note = 0, self.started_mono
        ready_files = sorted(self.stand.glob('runtime-*.json'), key=lambda p: p.stat().st_mtime)
        need(bool(ready_files), 'READY_WORLD_MARKER_MISSING')
        ready = native.read_private(ready_files[-1], 16384)
        need(ready.get('run_id') == self.values['run_id'] and ready.get('server_id') == self.values['server']
             and ready.get('protocol_revision') == 204, 'READY_WORLD_IDENTITY')
        self.world_stopped = False
        self.child = self.actor = self.context = self.heartbeat = None
        self.interrupted = asyncio.Event()
        self.summary = {'purpose': PURPOSE, 'run': args.run, 'label': args.label, 'client_sha256': args.client_sha256,
            'initial_state_is_synthetic': True, 'gameplay_progress_claimed': False, 'N': self.n, 'D': self.d,
            'maximum_end_unix_seconds': self.n + 900, 'checks': {}, 'values': {}, 'phases': [], 'children': [],
            'gaps': ['ROOM_NOTICE_FRAME_NEEDS_VISUAL_REVIEW', 'WARNING_FIRST_FRAME_NEEDS_VISUAL_REVIEW',
                     'DEFAULT_EXTRA_STORAGE_86400_EXPIRY_NOT_EXECUTED', 'WARNING_DELIVERY_OPERATION_RECEIPT_ID_NOT_EXPORTED',
                     'WINDOWS_LOAD_SOAK_BACKUP_OUTSIDE_THIS_ROUTE'],
            'failure': None, 'cleanup': {}, 'actors_started_before_primary_deadline': [5], 'programmatic_sequence_complete': False, 'runtime_pass': False,
            'full_t3_complete': False}
        self.before_sources = economy.source_hashes()
        for name in ('calendar-route.py', 'calendar-native.py', 'calendar-materialize.py', 'run-isolated.py'):
            self.before_sources['tools/s3/' + name] = digest(SCRIPTS / name)
        self.save('sources-before.json', self.before_sources)

    def save(self, name, value):
        self.native.write_private(self.output / name, value)

    def live(self, cleanup=False):
        need(cleanup or not self.interrupted.is_set(), 'CALENDAR_INTERRUPTED')
        need(time.monotonic() < (self.end if cleanup else self.work_end), 'GLOBAL_CALENDAR_DEADLINE')
        drift = (time.time() - self.started_wall) - (time.monotonic() - self.started_mono)
        need(abs(drift) <= 2, 'HOST_CLOCK_DISCONTINUITY')

    def check(self, condition, name):
        need(condition, 'CHECK_' + name)
        self.summary['checks'][name] = True

    def note(self, state):
        if time.monotonic() - self.last_note >= 60:
            print('S3 calendar: ' + state + '; summary=' + str(self.output / 'summary.json'), flush=True)
            self.last_note = time.monotonic()

    async def until(self, wall, cleanup=False):
        while time.time() < wall:
            self.live(cleanup)
            self.note('bounded wait')
            await asyncio.sleep(min(.25, max(.01, wall - time.time())))

    async def child_command(self, command, label, seconds=30):
        self.live()
        self.counter += 1
        self.summary['current_child'] = label
        timeout = min(seconds, self.work_end - time.monotonic())
        need(timeout >= 2, 'CHILD_BUDGET')
        log = self.output / f'child-{self.counter:03}.log'
        fd = os.open(log, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'PG', 'ASPNETCORE_'))}
        started = time.time()
        with os.fdopen(fd, 'wb') as stream:
            self.child = await asyncio.create_subprocess_exec(*command, cwd=ROOT, env=env,
                stdout=stream, stderr=asyncio.subprocess.STDOUT, start_new_session=True)
            pid = self.child.pid
            try:
                while self.child.returncode is None:
                    self.live()
                    need(time.time() - started < timeout, 'CHILD_TIMEOUT')
                    self.note(label)
                    try:
                        await asyncio.wait_for(self.child.wait(), .25)
                    except TimeoutError:
                        pass
                exit_code = self.child.returncode
            finally:
                if self.child.returncode is None:
                    self.child.send_signal(signal.SIGTERM)
                    try:
                        await asyncio.wait_for(self.child.wait(), min(30, max(1, self.end - time.monotonic())))
                    except TimeoutError:
                        try:
                            os.killpg(pid, signal.SIGKILL)
                        except ProcessLookupError:
                            pass
                        await self.child.wait()
                        self.summary['cleanup']['forced_child_group'] = True
                self.summary['children'].append({'label': label, 'pid': pid, 'exit_code': self.child.returncode,
                    'log': log.name, 'started': started, 'finished': time.time()})
                self.child = None
        need(exit_code == 0, 'CHILD_' + label.upper().replace('-', '_') + '_FAILED')
        return log

    async def inspect(self, label, ordinal=None):
        self.counter += 1
        evidence_label = f'cal-{self.args.label}-{self.counter:03}'
        action = 'inspect-world' if ordinal is None else 'inspect'
        command = [sys.executable, str(SCRIPTS / 'isolated-world.py'), action, '--run', self.args.run, '--label', evidence_label]
        if ordinal is not None:
            command += ['--account-id', self.rows[ordinal]['account_id']]
        await self.child_command(command, 'inspect-' + label, 30)
        prefix = '' if ordinal is None else self.rows[ordinal]['account_id'] + '-'
        path = self.stand / 'evidence' / f'{prefix}{action}-{evidence_label}.json'
        report = self.native.read_private(path, 1048576)
        need(report.get('run_id') == self.values['run_id'] and report.get('server_id') == self.values['server'], 'INSPECT_IDENTITY')
        self.summary['values'][label + ('' if ordinal is None else '-' + str(ordinal))] = {'evidence': str(path),
            'captured_at': report.get('captured_at'), 'state_sha256': report.get('result', {}).get('state_sha256')}
        if ordinal is not None:
            need(report['result']['format'] == 6 and report['result']['readonly_inspection'] is True, 'NEW_CHARACTER_READBACK_FORMAT')
            return report['result']['snapshot']
        return report, path

    @staticmethod
    def document(report, name):
        rows = [r for r in report['result']['documents'] if r['name'] == name]
        need(len(rows) == 1 and rows[0].get('persisted') is True and rows[0].get('foreign_namespace_document_missing') is True, 'WORLD_DOCUMENT')
        return rows[0]['typed_state']

    def lot(self, report, key):
        return next(r for r in self.document(report, 'auction')['Lots'] if r['Id'] == self.calendar[key])

    async def phase(self, phase, seconds=60, cleanup=False):
        self.live(cleanup)
        self.phase_number += 1
        if phase in ('world-stop', 'world-restart'):
            self.world_stopped = True  # Возможный собственный stop учитывается и при потерянном ACK.
        request = {'purpose': PURPOSE, 'run_id': self.values['run_id'], 'nonce': self.nonce,
                   'number': self.phase_number, 'phase': phase}
        self.save(f'phase-{self.phase_number:02}-request.json', request)
        self.native.write_private(self.args.phases / 'request.json', request)
        until = min(time.monotonic() + seconds, self.end if cleanup else self.work_end)
        while time.monotonic() < until:
            self.live(cleanup)
            path = self.args.phases / 'response.json'
            if path.exists():
                response = self.iso.read_json(path, private=True)  # Controller atomic replace: допускаем прежний immutable ACK до следующего poll.
                if all(response.get(k) == v and type(response.get(k)) is type(v) for k, v in request.items()):
                    need(response.get('completed') is True, 'PHASE_NOT_COMPLETED')
                    self.save(f'phase-{self.phase_number:02}-ack.json', response)
                    self.summary['phases'].append({'phase': phase, 'number': self.phase_number, 'acked_at': time.time()})
                    self.world_stopped = phase == 'world-stop'
                    return
            self.note(phase)
            await asyncio.sleep(.2)
        raise ValueError('PHASE_ACK_TIMEOUT')

    async def run_wrapper(self, index, file, label):
        command = [sys.executable, str(SCRIPTS / 'calendar-native.py'), '--run', self.args.run,
            '--index', str(index), '--route', file, '--client', str(self.args.client), '--client-sha256', self.args.client_sha256]
        log = await self.child_command(command, label, 210)
        pattern = re.escape(str(self.stand / 'private')) + r'/native-[0-9a-f]{32}/summary\.json'
        matches = re.findall(pattern, log.read_text())
        need(len(matches) == 1, 'NATIVE_SUMMARY_PATH')
        summary_path = Path(matches[0])
        result = self.native.read_private(summary_path)
        need(result.get('run_id') == self.values['run_id'] and result.get('server_id') == self.values['server']
             and result.get('route_complete') is True and result.get('failure') is None, 'NATIVE_ROUTE_RESULT')
        self.check(result.get('client', {}).get('lease_cleanup_confirmed') is True, 'LEASE_' + label.upper().replace('-', '_'))
        self.check(result.get('client', {}).get('native_exit_code') == 0 and result.get('cleanup_incomplete') is not True
            and result.get('client', {}).get('cleanup_error') is not True and result.get('client', {}).get('logout_error') is not True,
            'NATIVE_EXIT_' + label.upper().replace('-', '_'))
        samples = {step['id']: self.native.read_private(summary_path.parent / step['evidence']) for step in result['steps']}
        self.save('native-' + label + '.json', {'summary': str(summary_path), 'ordinal': result['ordinal'],
            'steps': list(samples), 'lease_cleanup_confirmed': True})
        return samples, summary_path.parent

    async def custom_route(self, ordinal, suffix, value, rendered):
        directory = self.stand / 'private' / ('calendar-' + self.args.label + '-' + suffix)
        directory.mkdir(mode=0o700)
        self.native.write_private(directory / 'route.json', value)
        index = {'purpose': PURPOSE, 'run_id': self.values['run_id'], 'routes': [{'ordinal': ordinal,
            'file': 'route.json', 'rendered_required': rendered, 'expected_owner': self.initial[ordinal]['public_id']}]}
        self.native.write_private(directory / 'index.json', index)
        return await self.run_wrapper(directory / 'index.json', 'route.json', suffix)

    async def live_room(self):
        await self.until(self.d - 60)
        native_lock = os.open(self.stand / '.calendar-native.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        fcntl.flock(native_lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        context_args = copy.copy(self.args)
        context_args.seconds = int(self.work_end - time.monotonic()) + 35
        context_args.route_id = 'calendar-' + self.args.label
        context_args.headless, context_args.probe_command_limit = False, 600
        context_args.probe_status_interval, context_args.probe_metrics_only = .2, False
        self.context = self.economy.Route(context_args, self.values, self.output, time.monotonic())
        credentials = self.native.read_private(self.stand / 'private/client-05.json', 2048)
        self.actor = self.economy.Actor(self.context, 5, self.rows[5], credentials)
        self.context.actors[5] = self.actor
        self.heartbeat = asyncio.create_task(self.context.heartbeat())
        try:
            await asyncio.wait_for(self.actor.boot(), 25)
            boot = await self.actor.command({'kind': 'snapshot'}, 'live-renderer-preflight')
            need(boot.get('application_focused') is True and boot.get('graphics_device') not in (None, 'Null')
                and 'actor_message' in boot, 'PAINT_CANDIDATE_OR_FOCUS_UNAVAILABLE')
            original_uids = self.economy.ids(self.actor.view)
            original_money = self.economy.money(self.actor.view)
            rifle = next(i['uid'] for i in self.initial[5]['items'] if i['template'] == 'Rifle' and i['slot'] == 'Hands')
            async def prime():
                await self.actor.command({'kind': 'menu', 'menu': 'inventory'}, 'cache-inventory')
                select = await self.actor.command({'kind': 'ui-button', 'button_name': 'item:' + rifle,
                    'label': 'Карабин К-1', 'expect_ack': False}, 'cache-select-rifle')
                need(select.get('status') == 'ui_button_invoked', 'UGUI_SELECT_NOT_OBSERVED')
                ack = await self.actor.command({'kind': 'ui-button', 'button_name': 'action:StowHands',
                    'label': 'Убрать из рук', 'expect_ack': True}, 'cache-stow-ack')
                need(ack.get('status') == 'ui_action_confirmed' and ack.get('response', {}).get('owner_action_ack') is True
                     and ack.get('last_action_operation') == ack['response'].get('operation')
                     and ack.get('last_action_result') == 1, 'UGUI_ITEM_ACK_NOT_OBSERVED')
                self.check(ack['unix_seconds'] < self.d - 9, 'UGUI_CACHE_PRIMED_BEFORE_DEADLINE')
                self.save('room-prime-ack.json', ack)
                self.summary['values']['room_prime_ack_unix_seconds'] = ack['unix_seconds']
                await self.actor.command({'kind': 'menu', 'menu': 'close'}, 'cache-close')
                await self.actor.refresh('cache-readback')
                self.check(self.economy.ids(self.actor.view) == original_uids
                    and self.economy.money(self.actor.view) == original_money, 'PRIME_PRESERVES_UID_AND_MONEY')
                await self.until(ack['unix_seconds'] + 8.5)
            await asyncio.wait_for(prime(), max(.5, min(30, self.d - 8.5 - time.time())))
            self.check(self.summary['values']['room_prime_ack_unix_seconds'] + 8 < time.time() < self.d, 'CACHE_AGED_MORE_THAN_8_SECONDS')
            self.summary['values']['room_prime'] = {'ugui_item_ack': True, 'direct_item_rpc_used': False,
                'aged_before_D': True}
            await self.until(self.d - 2)
            notice_frame = eviction_frame = None
            invalid_since = None
            initial_room = next(r for r in self.document(self.initial_world, 'storage')['Bunkers'] if r['Id'] == self.calendar['faction_room'])
            origin = initial_room['InteriorOrigin']
            while time.time() <= self.d + 42:
                self.live()
                sample = await self.actor.command({'kind': 'snapshot'}, 'room-state-' + str(self.actor.sequence + 1))
                need(sample.get('application_focused') is True and sample.get('graphics_device') not in (None, 'Null'), 'ROOM_RENDERER_NOT_FOCUSED')
                capture = await self.actor.command({'kind': 'capture'}, 'room-frame-' + str(self.actor.sequence + 1))
                frame = capture.get('capture', {})
                self.check(frame.get('actual_screen_readback') is True and capture.get('application_focused') is True
                    and frame.get('focused_at_capture') is True and frame.get('graphics_device') not in (None, 'Null'), 'ROOM_ACTUAL_FRAME')
                text = capture.get('actor_message', '')
                if capture['unix_seconds'] >= self.d and text.startswith('Доступ к комнате закрыт. Выход через '):
                    if notice_frame is None:
                        notice_frame = {'snapshot': sample, 'capture': capture}
                        self.save('room-notice-frame.json', notice_frame)
                        grace, _ = await self.inspect('room-grace')
                        visits = [v for v in self.document(grace, 'storage')['Visits'] if v['CharacterId'] == self.rows[5]['account_id']]
                        need(len(visits) == 1 and visits[0]['InvalidSinceUnixSeconds'] > 0, 'ROOM_GRACE_NOT_OBSERVED')
                        invalid_since = visits[0]['InvalidSinceUnixSeconds']
                        self.summary['values']['room_invalid_since_unix_seconds'] = invalid_since
                position = capture.get('current_position', {})
                outside = abs(position.get('x', origin['X']) - origin['X']) > 64 or abs(position.get('z', origin['Z']) - origin['Z']) > 64
                if invalid_since and capture['unix_seconds'] >= invalid_since + 30 and outside and capture.get('life') == 0:
                    eviction_frame = {'snapshot': sample, 'capture': capture}
                if notice_frame and eviction_frame and time.time() >= self.d + 35:
                    break
                await self.until(min(self.d + 42, time.time() + 1.5))
            self.check(notice_frame is not None, 'ROOM_NOTICE_NV_AND_FRAME_SAVED')
            self.check(eviction_frame is not None, 'ROOM_EVICTION_NV_AND_FRAME_SAVED')
            self.save('room-eviction-frame.json', eviction_frame)
            self.summary['values']['room_renderer_directory'] = str(self.actor.directory)
        finally:
            if self.actor:
                try:
                    await self.actor.stop()
                    self.summary['cleanup']['room_lease_cleaned'] = self.actor.client.metrics.get('lease_cleanup_confirmed') is True
                    self.summary['cleanup']['room_native_exit'] = self.actor.client.metrics.get('native_exit_code')
                    self.summary['cleanup']['room_logout_ok'] = self.actor.client.metrics.get('logout_error') is not True
                    self.save('room-transports.json', self.actor.transports)
                except Exception as error:
                    self.summary['cleanup']['room_actor_error'] = error_code(error)
            if self.heartbeat:
                self.heartbeat.cancel()
                await asyncio.gather(self.heartbeat, return_exceptions=True)
            os.close(native_lock)

    async def warning_legs(self):
        before, _ = await self.inspect('warning-before-headless')
        lot = self.lot(before, 'warning_lot')
        self.check(lot['NeedsLoginWarning'] is True and lot['OfflineWarningDeliveredUnixSeconds'] == 0, 'WARNING_UNDELIVERED')
        template = json.loads((PAINT / 'before-paint-private-template.json').read_text())
        await self.custom_route(7, 'warning-headless', template, False)
        unpainted, _ = await self.inspect('warning-after-headless')
        self.check(self.lot(unpainted, 'warning_lot')['OfflineWarningDeliveredUnixSeconds'] == 0, 'HEADLESS_DID_NOT_DELIVER')
        template = json.loads((PAINT / 'focused-first-frame-private-template.json').read_text())
        samples, directory = await self.custom_route(7, 'warning-focused', template, True)
        sample = samples['first-frame-proof']
        image = sample['automatic_warning_frames'][0]
        match = next(p for p in image['warning_repaints_in_frame'] if p['warning_key'] == image['trigger_warning_key'])
        self.check(image['frame'] == match['first_frame'] == match['last_frame']
            and match['lot'] == self.calendar['warning_lot'] and match['kind'] == 3 and match['actualRepaint'] is True
            and image['graphics_device'] != 'Null' and image['focused_at_capture'] is True, 'FIRST_REPAINT_FRAME_CORRELATION')
        file = directory / image['file']
        need(file.name == image['file'] and file.is_file() and not file.is_symlink()
            and stat.S_IMODE(file.stat().st_mode) == 0o600 and file.stat().st_uid == os.getuid()
            and digest(file) == image['sha256'], 'WARNING_PNG_SHA')
        delivered, _ = await self.inspect('warning-delivered')
        stamp = self.lot(delivered, 'warning_lot')['OfflineWarningDeliveredUnixSeconds']
        self.check(stamp > 0, 'WARNING_DURABLE_DELIVERY')
        self.summary['values']['warning'] = {'first_frame_png': str(file), 'sha256': image['sha256'],
            'frame': image['frame'], 'durable_delivery_unix_seconds': stamp, 'visual_review': 'pending',
            'delivery_operation_receipt_id': 'not_exported_by_current_typed_inspect'}
        await self.phase('world-restart')
        no_warning = {'purpose': PURPOSE, 'route_id': 'calendar-warning-reconnect', 'steps': [
            {'id': 'no-second-warning', 'kind': 'snapshot', 'expect': {'s3_control_blocked': False}}]}
        await self.custom_route(7, 'warning-reconnect', no_warning, False)
        restarted, _ = await self.inspect('warning-after-second-restart')
        self.check(self.lot(restarted, 'warning_lot')['OfflineWarningDeliveredUnixSeconds'] == stamp, 'WARNING_RESTART_DOES_NOT_REARM')

    async def generated(self, phase, world_path):
        label = self.args.label + '-' + phase
        await self.child_command([sys.executable, str(SCRIPTS / 'calendar-materialize.py'), '--run', self.args.run,
            '--phase', phase, '--world', str(world_path), '--label', label], 'materialize-' + phase, 20)
        index = self.stand / 'private' / ('calendar-' + label) / 'index.json'
        rows = self.native.read_private(index)['routes']
        if phase == 'rent-recovery':
            order = ['04-insufficient-rent.json', '06-insufficient-rent.json', '00-fund-rents.json',
                     '04-renew-faction.json', '06-renew-personal.json']
            rows.sort(key=lambda r: order.index(r['file']))
        all_samples = {}
        for i, row in enumerate(rows):
            samples, _ = await self.run_wrapper(index, row['file'], phase + '-' + str(i))
            all_samples[row['file']] = samples
            if phase == 'rent-recovery' and i == 1:
                refused, _ = await self.inspect('after-rent-refusals')
                self.check_rent_storage(refused)
                for ordinal in (4, 6):
                    character = await self.inspect('refused-wallet', ordinal)
                    self.check(character['money'] == 0, 'REFUSAL_PRESERVES_WALLET_' + str(ordinal))
        return all_samples

    def check_rent_storage(self, report, expired=True, empty=False):
        storage = self.document(report, 'storage')
        rooms = {r['Id']: r for r in storage['Bunkers']}
        for key, debt in [('faction_room', 2000), ('personal_room', 500)]:
            room = rooms[self.calendar[key]]
            self.check(room['Debt'] == (debt if expired else 0) and room['DebtRecorded'] is expired, 'RENT_' + key.upper())
            self.check(room['PaidUntilUnixSeconds'] == self.d if expired else room['PaidUntilUnixSeconds'] > self.d + 604800,
                       'RENT_PERIOD_' + key.upper())
        for row in self.calendar['cupboards']:
            equipment = next(e for e in storage['Equipment'] if e['Id'] == row['cupboard'])
            container = next(c for c in storage['Containers'] if c['Id'] == row['cupboard'])
            self.check(equipment['PaidUntilUnixSeconds'] == self.d and equipment['BunkerId'] == row['room'], 'CUPBOARD_LEASE_' + str(row['owner_ordinal']))
            self.check(container['Items'] == [] if empty else any(i['Id'] == row['item'] and i['Quantity'] == 6 for i in container['Items']),
                       'CUPBOARD_CONTENTS_' + str(row['owner_ordinal']))

    async def execute(self):
        self.summary['active_stage'] = 'fresh-readback'
        initial, _ = await self.inspect('initial')
        self.initial_world = initial
        self.check(self.lot(initial, 'active_lot')['Status'] == 1 and self.lot(initial, 'unsold_lot')['Status'] == 1, 'LOTS_INITIAL_ACTIVE')
        active = self.lot(initial, 'active_lot')
        self.check(active['EndsUnixSeconds'] == self.d and active['Escrows'].get(self.rows[2]['account_id']) == 100
            and active['Escrows'].get(self.rows[3]['account_id']) == 150, 'EXPECTED_FRESH_ESCROW')
        initial_visits = self.document(initial, 'storage')['Visits']
        self.check(len(initial_visits) == 3 and all(v['InvalidSinceUnixSeconds'] == 0 for v in initial_visits), 'EXPECTED_FRESH_VISITS')
        for ordinal in (5, 7):
            await asyncio.wait_for(self.inspect('fresh-profile', ordinal), max(1, self.d - 65 - time.time()))
            declaration = next(r for r in self.seed['result']['declarations'] if r['ordinal'] == ordinal)
            self.check(self.summary['values']['fresh-profile-' + str(ordinal)]['state_sha256'] == declaration['seeded_sha256'], 'FRESH_INITIAL_BYTES_' + str(ordinal))
        self.summary['active_stage'] = 'live-room'
        await self.live_room()
        self.summary['active_stage'] = 'offline-settlement-and-stop'
        await self.until(self.d + 45)
        before_stop, _ = await self.inspect('before-stop')
        self.check(self.lot(before_stop, 'unsold_lot')['Status'] == 1, 'UNSOLD_ACTIVE_BEFORE_STOP')
        primary = self.lot(before_stop, 'active_lot')
        self.check(primary['Status'] == 2 and primary['Outcome'] == 1 and primary['EscrowsReleased'] is True, 'OFFLINE_PRIMARY_SETTLED')
        self.check_rent_storage(before_stop)
        self.check(not any(v['CharacterId'] == self.rows[5]['account_id'] for v in self.document(before_stop, 'storage')['Visits']), 'ROOM_VISIT_DURABLY_CLOSED')
        actor5 = await self.inspect('evicted-character', 5)
        frame5 = self.native.read_private(self.output / 'room-eviction-frame.json')['capture']
        position5 = frame5['current_position']
        self.check(actor5['body_id'] == self.initial[5]['body_id'] and abs(actor5['position']['x'] - position5['x']) <= 2
            and abs(actor5['position']['z'] - position5['z']) <= 2, 'ROOM_SAFE_POSITION_DURABLE_READBACK')
        self.check(self.summary['cleanup'].get('room_lease_cleaned') is True and self.summary['cleanup'].get('room_native_exit') == 0
            and self.summary['cleanup'].get('room_logout_ok') is True, 'ROOM_LEASE_CLEANED')
        need(time.time() < self.d + 140, 'MISSED_STOP_REQUEST_WINDOW')
        await self.phase('world-stop')
        self.check(time.time() < self.d + 150, 'STOP_ACK_BEFORE_UNSOLD_DEADLINE')
        stopped, _ = await self.inspect('stopped')
        self.check(self.lot(stopped, 'unsold_lot')['Status'] == 1, 'UNSOLD_STILL_ACTIVE_WHEN_STOPPED')
        self.summary['active_stage'] = 'outage-and-startup'
        await self.until(self.d + 160)
        await self.phase('world-start')
        after, path = await self.inspect('after-restart')
        unsold = self.lot(after, 'unsold_lot')
        self.check(unsold['Status'] == 2 and unsold['Outcome'] == 2, 'STARTUP_UNSOLD_CATCHUP')
        self.check(self.lot(after, 'active_lot')['SettlementOperationId'] == primary['SettlementOperationId'], 'SETTLEMENT_NOT_REPEATED')
        self.check_rent_storage(after)
        for ordinal, delta in [(1, 142), (2, 100), (3, 0)]:
            actor = await self.inspect('offline-wallet', ordinal)
            self.check(actor['money'] == self.initial[ordinal]['money'] + delta, 'OFFLINE_MONEY_' + str(ordinal))
            self.summary['values']['wallet-' + str(ordinal)] = actor['money']
        self.summary['active_stage'] = 'mandatory-warning'
        await self.warning_legs()
        after, path = await self.inspect('before-collect')
        self.summary['active_stage'] = 'collect'
        collect = await self.generated('collect', path)
        for file in ('03-active_lot.json', '01-unsold_lot.json'):
            error = collect[file]['collect-new-operation']['response'].get('error', '').casefold()
            self.check('версия лота изменилась' in error, 'COLLECT_REPEAT_EXACT_REASON_' + file[:2])
        for ordinal, key in [(3, 'active_item'), (1, 'unsold_item')]:
            actor = await self.inspect('collected', ordinal)
            self.check(sum(i['uid'] == self.calendar[key] for i in actor['items']) == 1, 'COLLECT_EXACT_UID_' + str(ordinal))
        world, path = await self.inspect('collected-world')
        self.check(all(self.lot(world, key)['Status'] == 3 and self.lot(world, key)['Item'] is None
            for key in ('active_lot', 'unsold_lot')), 'LOTS_ISSUED_NO_RETAINED_TREE')
        self.summary['active_stage'] = 'rent-recovery'
        recovery = await self.generated('rent-recovery', path)
        for file in ('04-insufficient-rent.json', '06-insufficient-rent.json'):
            error = recovery[file]['insufficient-renew']['response'].get('error', '').casefold()
            self.check(('казн' in error and ('недостат' in error or 'не хват' in error)) if file.startswith('04')
                else ('денег' in error and ('недостат' in error or 'не хват' in error)), 'EXACT_RENT_REFUSAL_' + file[:2])
        world, path = await self.inspect('renewed-world')
        self.check_rent_storage(world, expired=False)
        storage = self.document(world, 'storage')
        for ordinal, file, room_key, charged in [(4, '04-renew-faction.json', 'faction_room', 4000), (6, '06-renew-personal.json', 'personal_room', 1000)]:
            operation = recovery[file]['rent']['response']['operation']
            audit = next(a for a in storage['Audit'] if a['OperationId'] == operation and a['Reason'] == 'RenewRent')
            room = next(r for r in storage['Bunkers'] if r['Id'] == self.calendar[room_key])
            self.check(audit['Amount'] == charged and room['PaidUntilUnixSeconds'] == audit['UnixSeconds'] + 604800, 'RENT_EXACT_PAID_PERIOD_' + str(ordinal))
            wallet = await self.inspect('renewed-wallet', ordinal)
            self.check(wallet['money'] == 0, 'RENEWED_WALLET_' + str(ordinal))
        treasury = self.document(world, 'society')['Groups'][0]['TreasuryBalance']
        self.check(treasury == 0, 'RENEWED_TREASURY_ZERO')
        owner = await self.inspect('funding-owner', 0)
        funding = recovery['00-fund-rents.json']
        total = sum(funding['fund-' + str(i) + '-quote']['response']['detail']['transfer']['Total'] for i in (4, 6))
        self.check(owner['money'] == self.initial[0]['money'] - total, 'FUNDING_OWNER_EXACT_QUOTED_TOTAL')
        self.summary['active_stage'] = 'withdraw'
        withdrawn = await self.generated('withdraw', path)
        for file, samples in withdrawn.items():
            text = samples['expired-deposit']['response'].get('error', '').casefold()
            self.check('только для изъятия' in text, 'EXACT_CUPBOARD_REFUSAL_' + file[:2])
        final, _ = await self.inspect('final-world')
        self.check_rent_storage(final, expired=False, empty=True)
        for row in self.calendar['cupboards']:
            actor = await self.inspect('final-cupboard', row['owner_ordinal'])
            self.check(sum(i['uid'] == row['item'] and i['quantity'] == 6 for i in actor['items']) == 1,
                       'WITHDRAW_EXACT_UID_' + str(row['owner_ordinal']))
        self.summary['active_stage'] = 'final-census'
        characters = {}
        for ordinal in range(8):
            characters[ordinal] = await self.inspect('final-touched-actor', ordinal)
        for ordinal, expected in [(1, self.initial[1]['money'] + 142), (2, self.initial[2]['money'] + 100),
                (3, self.initial[3]['money']), (4, 0), (5, self.initial[5]['money']), (6, 0), (7, self.initial[7]['money'])]:
            self.check(characters[ordinal]['money'] == expected, 'FINAL_WALLET_' + str(ordinal))
        ownership = []
        for ordinal, character in characters.items():
            ownership += [(i['uid'], 'actor-' + str(ordinal)) for i in character['items']]
        for container in self.document(final, 'storage')['Containers']:
            ownership += [(i['Id'], 'container') for i in container['Items']]
        for lot in self.document(final, 'auction')['Lots']:
            if lot['Item'] is not None:
                ownership += [(i['Id'], 'auction') for i in lot['Item']['Items']]
        self.check(len(ownership) == len({uid for uid, _ in ownership}), 'TOUCHED_ACTORS_AND_WORLD_UID_UNIQUENESS')
        self.summary['values']['ownership_census'] = {'touched_characters': 8, 'known_owned_uids': len(ownership),
            'other_42_characters_loaded': False}
        self.summary['programmatic_sequence_complete'] = True

    async def cleanup(self):
        if self.actor and (self.actor.active or self.actor.client and self.actor.client.proc and self.actor.client.proc.returncode is None):
            try:
                await asyncio.wait_for(self.actor.stop(), min(30, max(1, self.end - time.monotonic())))
            except Exception as error:
                self.summary['cleanup']['actor_error'] = error_code(error)
        if self.heartbeat:
            self.heartbeat.cancel()
            await asyncio.gather(self.heartbeat, return_exceptions=True)
        proc = self.actor.client.proc if self.actor and self.actor.client else None
        if proc is not None and proc.returncode is None:
            self.summary['cleanup']['forced_actor_process'] = True
            proc.terminate()
            try:
                await asyncio.wait_for(proc.wait(), min(3, max(.1, self.end - time.monotonic())))
            except TimeoutError:
                proc.kill()
                await proc.wait()
        if self.world_stopped:
            try:
                await self.until(self.d + 160, cleanup=True)
                await self.phase('world-start', cleanup=True)
                self.summary['cleanup']['restored_own_stopped_world'] = True
            except Exception as error:
                self.summary['cleanup']['world_error'] = error_code(error)
        self.summary['cleanup']['owned_native_processes_remaining'] = [] if not self.actor or not self.actor.client or not self.actor.client.proc or self.actor.client.proc.returncode is not None else [self.actor.client.proc.pid]
        self.summary['cleanup']['controller_owned_by_root'] = True
        self.summary['cleanup']['controller_not_terminated_by_driver'] = True
        self.summary['cleanup']['controller_liveness_verified'] = False
        self.summary['cleanup']['world_last_known_stopped'] = self.world_stopped
        after = {}
        for path in self.before_sources:
            try:
                after[path] = digest(ROOT / path)
            except OSError:
                after[path] = None
        self.save('sources-after.json', after)
        self.summary['source_snapshot_unchanged'] = after == self.before_sources
        if after != self.before_sources:
            self.summary['failure'] = self.summary['failure'] or 'SOURCE_SNAPSHOT_CHANGED'
        self.summary['finished_unix_seconds'] = time.time()
        self.save('summary.json', self.summary)
        os.close(self.lock)
        os.close(self.phase_lock)


def check_source_contract():
    required = {
        'tools/s3/gameplay-probe.py': ('capture_warning_first_repaint', 'WARNING_CAPTURE_FLAG_TYPE'),
        'tools/s3/calendar-native.py': ('GuardedNative', 'client_sha256'),
        'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs': ('ReadDiagnosticWarningPaints', 'DiagnosticWarningFirstRepaint'),
        'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs': ('automatic_warning_frames', 'actor_message', 'application_focused'),
        'packages/com.devgame.presentation/Runtime/GameplayPresentation.cs': ('Убрать из рук', 'button.name = "action:" + action'),
        'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Hud.cs': ('Карабин К-1',),
    }
    for path, markers in required.items():
        text = (ROOT / path).read_text()
        need(all(marker in text for marker in markers), 'REQUIRED_QA_SOURCE_NOT_MERGED')
    for name in ('before-paint-private-template.json', 'focused-first-frame-private-template.json'):
        template = json.loads((PAINT / name).read_text())
        need(template.get('purpose') == PURPOSE and type(template.get('capture_warning_first_repaint')) is bool, 'PAINT_TEMPLATE_SCHEMA')


async def run(args):
    native, economy = module('calendar_native_transport', 'gameplay-probe.py'), module('calendar_existing_economy', 'economic-route.py')
    driver = CalendarRun(args, native, economy)
    loop = asyncio.get_running_loop()
    def interrupt():
        driver.interrupted.set()
        if driver.context is not None:
            driver.context.interrupted.set()
    for sig in (signal.SIGINT, signal.SIGTERM):
        loop.add_signal_handler(sig, interrupt)
    try:
        await driver.execute()
    except Exception as error:
        driver.summary['failure'] = error_code(error)
        driver.summary['failure_stage'] = driver.summary.get('active_stage')
        driver.summary['gaps'].append('SEQUENCE_STOPPED_WITHOUT_RESET')
    finally:
        await driver.cleanup()
    driver.note('finished; runtime_pass=false')
    cleanup = driver.summary['cleanup']
    clean = not any(k in cleanup for k in ('actor_error', 'room_actor_error', 'world_error', 'forced_child_group', 'forced_actor_process')) and not cleanup['owned_native_processes_remaining']
    return 0 if driver.summary['programmatic_sequence_complete'] and not driver.summary['failure'] and clean else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', choices=['t3-calendar-r1', 't3-calendar-r2'], required=True)
    parser.add_argument('--client', type=Path, required=True)
    parser.add_argument('--client-sha256', required=True)
    parser.add_argument('--phases', type=Path, required=True)
    parser.add_argument('--label', default='calendar-r1')
    parser.add_argument('--check-source-only', action='store_true', help='Без stand/network/app: SHA binary и наличие reviewed source contract; не runtime proof')
    args = parser.parse_args()
    need(re.fullmatch(r'[a-z0-9][a-z0-9-]{0,23}', args.label), 'LABEL')
    need(re.fullmatch(r'[0-9a-f]{64}', args.client_sha256), 'CLIENT_SHA_SCHEMA')
    args.client = args.client.absolute()
    args.phases = args.phases.absolute()
    need(args.client.name in ('DevGameS3', 'DevGameS3.exe') and args.client.is_file()
        and not any(p.is_symlink() for p in (args.client, *args.client.parents)), 'CLIENT_FILE')
    need(digest(args.client) == args.client_sha256, 'CLIENT_SHA_MISMATCH')
    check_source_contract()
    if args.check_source_only:
        print('S3 calendar source contract present; binary SHA matches; runtime not checked')
        return 0
    return asyncio.run(run(args))


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        raise SystemExit(error_code(error) + '; failed evidence retained; no reset')
