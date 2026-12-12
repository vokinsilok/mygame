#!/usr/bin/env python3
"""Настоящий native хозяйственный маршрут S3 QA; подготовка не запускает игру/сервисы."""
import argparse
import asyncio
from collections import Counter
from decimal import Decimal, ROUND_HALF_UP
from datetime import datetime
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import signal
import stat
import sys
import time
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location('s3_economic_native', ROOT / 'tools/s3/gameplay-probe.py')
native = importlib.util.module_from_spec(spec)
spec.loader.exec_module(native)
PURPOSE = native.PURPOSE
NGO_PROTOCOL = 204
# Фиксированные наземные пути из scene157/v3 и завершённого native-маршрута v4.
# Обратные/составные участки ещё требуют функционального прогона; коллизии не меняются.
SURFACE_FRONT_TRADER = ((.5, 3.25), (-1, 4.75), (-1, 5), (-1.25, 5.25), (-1.25, 5.5), (-1.5, 5.75), (-1.5, 6))
SURFACE_FRONT_REGISTRAR = ((.5, 3.25), (7.75, 3.25), (7.75, 4), (7.75, 5.5), (7.25, 6), (6.5, 6), (6.5, 7.75), (7.25, 8.5), (7.25, 8.75), (7.5, 9))
SURFACE_REGISTRAR_STORAGE = ((7.5, 9), (7.25, 8.75), (7.25, 8.5), (6.5, 7.75), (6.5, 7), (6.25, 6.75), (6.25, 6.5), (6, 6.25), (6, 6))
SURFACE_STORAGE_FRONT = ((6, 6), (7.25, 6), (7.75, 5.5), (7.75, 3.25), (.5, 3.25))
SURFACE_BENCH_FRONT = ((-2.5, 6.5), (.5, 3.5), (.5, 3.25))
SURFACE_TRADER_BENCH = ((-1.5, 6), (-1.75, 6.25), (-2.25, 6.25), (-2.5, 6.5))
SURFACE_SHARED_BENCH = ((-5.5, 5.5), (-4.5, 5.5), (-4.25, 5.75), (-4, 5.75), (-3.75, 6), (-3.5, 6), (-3.25, 6.25), (-2.75, 6.25), (-2.5, 6.5))
SURFACE_FRONT_AUCTION = ((.5, 3.25), (7.75, 3.25), (7.75, 4), (9.5, 5.75), (9.5, 7.75), (8.5, 8.75), (8.5, 9))
SURFACE_AUCTION_GUIDE = ((11.5, 9), (9.5, 7), (9.5, 5.75), (8, 4.25), (8, 4))
OUTPUT = ROOT / 'work/s3-t3-economy'
PHASES = ('npc', 'bank', 'quests', 'group', 'group-quests', 'storage', 'r1', 'r2', 'r4')
TRANSIENT_BUSY = {'Участник занят другим действием. Повторите позже', 'Мир занят. Повторите действие'}
DEPENDENCIES = (
    'tools/s3/gameplay-probe.py', 'tools/s3/isolated-world.py',
    'apps/common-server/Program.cs', 'tests/s3/ScenarioFixture/Program.cs',
    'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/ZoneExpedition.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Economy.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Auction.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Society.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Storage.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Progress.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3CommandsServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ProjectionServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3InventoryProjectionServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ServiceOffersServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3CalendarServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3EventsServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S2CombatServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S3LiveConfigurationServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3LiveConfiguration.cs',
)
SETTING_NAMES = {
    'bunker.equipment.trader.lease.price': 'Торговец: продление на период',
    'bunker.equipment.trader.group.level': 'Торговец: минимальный уровень группы',
    'bunker.cupboard.capacity': 'Шкаф: начальная вместимость',
    'guide.combat.seconds': 'Проводник: запрет после боевого события',
}
GAPS = [
    {'id': 'PERSONAL_GATHER_PROVENANCE', 'status': 'unsupported',
     'reason': 'Gather/Craft не доступны через текущий helper. Society-ready intro chain — исходная '
               'synthetic fixture; фактически выполняются repeat/group accept→submit→complete→claim.'},
    {'id': 'CALENDAR_RESTART_LOAD_SOAK', 'status': 'not_in_route',
     'reason': '20-минутный маршрут не изменяет часы, не перезапускает dedicated/БД и не доказывает load/soak/Windows.'},
]


class RouteError(ValueError):
    pass


def require(condition, code):
    if not condition:
        raise RouteError(code)


def digest(path):
    with Path(path).open('rb') as stream:
        result = hashlib.file_digest(stream, 'sha256').hexdigest()
    return result


def source_hashes():
    return {path: digest(ROOT / path) for path in (('tools/s3/economic-route.py',) + DEPENDENCIES)}


def code(error):
    text = str(error)
    return text if isinstance(error, ValueError) and re.fullmatch(r'[A-Z][A-Z0-9_]{2,95}', text) else 'ECONOMIC_ROUTE_FAILED'


def inventory(view):
    rows = view.get('inventory', {}).get('items')
    require(isinstance(rows, list) and len(rows) <= 64, 'OWN_INVENTORY_SCHEMA_OR_LIMIT')
    ids = [row.get('id') for row in rows]
    require(all(isinstance(value, str) and str(uuid.UUID(value)) == value for value in ids)
            and len(set(ids)) == len(ids), 'OWN_INVENTORY_UID_INVALID')
    return rows


def uid_hash(rows):
    value = [(row['id'], row.get('parent'), row.get('template'), row.get('quantity')) for row in rows]
    return hashlib.sha256(json.dumps(sorted(value), separators=(',', ':')).encode()).hexdigest()


def ids(view):
    return {row['id'] for row in inventory(view)}


def item(view, template, quantity=1):
    candidates = [row for row in inventory(view) if row.get('template') == template
                  and row.get('quantity', 0) >= quantity and row.get('parent') == str(uuid.UUID(int=0))
                  and row.get('slot') == 0]
    require(bool(candidates), 'REQUIRED_OWN_STORAGE_ITEM_MISSING')
    return min(candidates, key=lambda row: (row['quantity'], row['id']))


def subtree(view, root):
    rows = inventory(view)
    selected = {root}
    while True:
        before = len(selected)
        selected.update(row['id'] for row in rows if row.get('parent') in selected)
        if len(selected) == before:
            return [row for row in rows if row['id'] in selected]


def money(view):
    value = view.get('self', {}).get('money')
    require(type(value) is int and value >= 0, 'SELF_MONEY_MISSING')
    return value


def find(rows, predicate, code_value):
    found = [row for row in rows if predicate(row)]
    require(len(found) == 1, code_value)
    return found[0]


class GuardedNative(native.NativeClient):
    """Не вытеснять уже занятую сессию даже в объявленном synthetic namespace."""
    async def http(self, path, body=None):
        if path == 'sessions/issue':
            current = await super().http('sessions/current')
            if current and current.get('state') != 'stopped':
                try:
                    expiry = datetime.fromisoformat(current['expires_at'].replace('Z', '+00:00'))
                    require(expiry.tzinfo is not None, 'LEASE_EXPIRY_SCHEMA')
                except (KeyError, ValueError, TypeError, AttributeError):
                    self.metrics['existing_lease_rejected'] = True
                    raise RouteError('QA_EXISTING_LEASE_EXPIRY_INVALID') from None
                if expiry.timestamp() > time.time():
                    self.metrics['existing_lease_rejected'] = True
                    raise RouteError('QA_ORDINAL_LEASE_ALREADY_ACTIVE')
        return await super().http(path, body)


class Actor:
    def __init__(self, route, ordinal, row, credential):
        self.route, self.ordinal, self.row, self.credential = route, ordinal, row, credential
        self.client = None
        self.directory = None
        self.sequence = 0
        self.owner = ''
        self.view = None
        self.initial = None
        self.transports = []
        self.active = False
        self.idle_ready = False
        self.idle_task = None
        self.command_lock = asyncio.Lock()
        self.control_expires = 0
        self.commands = 0
        self.counts = Counter()

    async def boot(self, reconnect=False):
        self.directory = native.isolated.run_path(self.route.args.run) / 'private' / ('native-' + uuid.uuid4().hex)
        self.directory.mkdir(mode=0o700)
        native.isolated.private_directory(self.directory)
        self.sequence = 0
        self.idle_ready = False
        self.client = GuardedNative(self.route.args, self.route.values, self.directory,
                                    self.credential, self.row['account_id'])
        native.write_private(self.directory / 'control.json', self.envelope(0, {'kind': 'snapshot'}, 30, owner=''))
        self.active = True
        await asyncio.wait_for(self.client.start(), min(25, self.route.remaining()))
        sample = await self.command({'kind': 'snapshot'}, 'boot', sequence=0, existing=True)
        require(sample.get('owner_public_id') and (not self.owner or sample['owner_public_id'] == self.owner),
                'NATIVE_OWNER_IDENTITY_MISMATCH')
        self.owner = sample['owner_public_id']
        arrival = await self.command({'kind': 'arrival', 'choice': 0}, 'arrival-continue')
        require(arrival.get('status') == 'arrival_complete' and arrival.get('arrival_selection_allowed') is False,
                'ACTUAL_ARRIVAL_NOT_CONFIRMED')
        ready = False
        ready_until = time.monotonic() + min(20, self.route.remaining())
        while time.monotonic() < ready_until:
            check = await self.command({'kind': 'snapshot'}, 'arrival-avatar-ready-' + str(self.sequence + 1))
            if (check.get('avatar_ready') is True and check.get('life') == 0
                    and check.get('arrival_selection_allowed') is False and check.get('s3_control_blocked') is False):
                ready = True
                break
            await asyncio.sleep(.1)
        require(ready, 'ARRIVAL_AVATAR_NOT_READY')
        closed = await self.command({'kind': 'menu', 'menu': 'close'}, 'close-initial-menu')
        require(closed.get('status') == 'presentation_hook_invoked', 'INITIAL_MENU_NOT_CLOSED')
        await self.refresh('initial' if not reconnect else 'reconnected')
        if self.initial is None:
            self.initial = {'money': money(self.view), 'uid_hash': uid_hash(inventory(self.view)),
                            'inventory_count': len(inventory(self.view))}
        self.route.check(self.view['self'].get('publicId') == self.owner, 'OWNER_PUBLIC_ID_BOUND')
        self.idle_ready = True

    def envelope(self, sequence, payload, seconds, owner=None):
        return dict(payload, purpose=PURPOSE, run_id=self.route.values['run_id'],
                    server_id=self.route.values['server'], sequence=sequence,
                    expected_owner=self.owner if owner is None else owner,
                    expires_unix_seconds=time.time() + seconds)

    async def command(self, payload, label, sequence=None, existing=False):
        async with self.command_lock:
            return await self._command(payload, label, sequence, existing)

    async def _command(self, payload, label, sequence, existing):
        if not label.startswith('_idle'):
            self.route.step = f'{self.ordinal}:{label}'
        if sequence is None:
            self.sequence += 1
            sequence = self.sequence
        require(sequence < self.route.args.probe_command_limit, 'ECONOMIC_COMMAND_BUDGET')
        timeout = min(30, self.route.remaining())
        require(timeout > .5, 'ECONOMIC_TOTAL_DEADLINE')
        if existing:
            self.control_expires = native.read_private(self.directory / 'control.json')['expires_unix_seconds']
            timeout = min(timeout, self.control_expires - time.time())
        else:
            outgoing = self.envelope(sequence, payload, timeout)
            self.control_expires = outgoing['expires_unix_seconds']
            native.write_private(self.directory / 'control.json', outgoing)
        until = time.monotonic() + timeout
        while time.monotonic() < until:
            self.route.live()
            await self.client.tick()
            status = self.directory / 'status.json'
            if status.exists():
                sample = native.read_private(status)
                require(sample.get('purpose') == PURPOSE and sample.get('run_id') == self.route.values['run_id']
                        and sample.get('server_id') == self.route.values['server']
                        and sample.get('version') == native.PROFILE and sample.get('protocol') == NGO_PROTOCOL,
                        'NATIVE_STATUS_IDENTITY_MISMATCH')
                require(not sample.get('failure'), 'NATIVE_PROBE_FAILED')
                require(not self.owner or sample.get('owner_public_id') in ('', self.owner), 'NATIVE_OWNER_CHANGED')
                if sample.get('sequence') == sequence and sample.get('complete') is True:
                    require(sample.get('ready') is True, 'NATIVE_OWNER_NOT_READY')
                    require(-.5 <= time.time() - sample['unix_seconds'] <= 3, 'NATIVE_STATUS_NOT_FRESH')
                    self.commands += 1
                    self.counts[payload['kind']] += 1
                    self.route.private_steps.append({'ordinal': self.ordinal, 'label': label, 'sequence': sequence,
                        'kind': payload['kind'], 'status': sample.get('status'),
                        'operation': payload.get('operation'), 'evidence': str(self.directory / f'step-{sequence:04}.json')})
                    native.write_private(self.route.evidence / 'private-steps.json', self.route.private_steps)
                    return sample
            await asyncio.sleep(.05)
        raise RouteError('NATIVE_COMMAND_DEADLINE')

    async def request(self, action, parameters, label, *, expect_error=None, operation=None):
        operation = operation or self.route.operation(self.ordinal, label)
        for attempt in range(6):
            sample = await self.command({'kind': 'request', 'action': action, 'args': parameters,
                                         'operation': operation}, label if attempt == 0 else label + '-busy-retry-' + str(attempt))
            reply = sample.get('response')
            require(isinstance(reply, dict) and reply.get('server') == self.route.values['server']
                    and reply.get('operation') == operation, 'REQUEST_RESPONSE_BINDING_MISSING')
            error = reply.get('error')
            expected = expect_error is not None and isinstance(error, str) and any(fragment in error.casefold() for fragment in expect_error)
            if error not in TRANSIENT_BUSY or expected or attempt == 5:
                break
            require(sample.get('status') == 'response_error', 'BUSY_RESPONSE_STATUS_MISMATCH')
            self.route.check(True, 'EXACT_TRANSIENT_BUSY_SAME_OPERATION_RETRY')
            await asyncio.sleep(.25 * (attempt + 1))
            self.route.live()
        if expect_error is not None:
            require(sample.get('status') == 'response_error' and isinstance(error, str) and error,
                    'EXPECTED_SERVER_REJECTION_NOT_OBSERVED')
            require(any(fragment in error.casefold() for fragment in expect_error), 'SERVER_REJECTION_WRONG_REASON')
            self.route.check(True, 'EXPECTED_REJECTION')
        else:
            require(sample.get('status') == 'response_received' and not error, 'OWNER_REQUEST_REJECTED')
            if isinstance(reply.get('self'), dict) and reply['self'].get('publicId'):
                self.view = reply
                inventory(reply)
            self.counts['request:' + action] += 1
        return reply

    async def refresh(self, label='view'):
        return await self.request('view', {}, label + '-view-' + str(self.sequence + 1))

    async def move(self, x, z, label, *, tolerance=.15):
        close = await self.command({'kind': 'menu', 'menu': 'close'}, label + '-close')
        require(close.get('status') == 'presentation_hook_invoked', 'MOVEMENT_MENU_NOT_CLOSED')
        result = await self.command({'kind': 'move', 'x': x, 'z': z, 'tolerance': tolerance, 'sprint': False}, label)
        require(result.get('status') == 'movement_arrived', 'NATIVE_REAL_MOVEMENT_NOT_ARRIVED')
        position = result.get('current_position', {})
        require(math.hypot(position.get('x', 1e8) - x, position.get('z', 1e8) - z) <= .75,
                'AUTHORITATIVE_MOVEMENT_READBACK_MISMATCH')
        start = close.get('current_position', {})
        initial_distance = math.hypot(start.get('x', 1e8) - x, start.get('z', 1e8) - z)
        if initial_distance > .75:
            before_input = close.get('network_input', {}).get('accepted')
            after_input = result.get('network_input', {}).get('accepted')
            require(type(before_input) is int and type(after_input) is int and after_input > before_input,
                    'REAL_NETWORK_INPUT_NOT_ACCEPTED')
            self.route.check(True, 'REAL_NETWORK_MOVEMENT')
        else:
            self.route.check(True, 'MOVEMENT_ALREADY_AT_TARGET')

    async def walk(self, points, label):
        for index, (x, z) in enumerate(points):
            await self.move(x, z, label + '-waypoint-' + str(index), tolerance=.15)

    async def paid(self, action, parameters, label):
        quote = await self.request('service-quote', {'action': action, 'params': parameters}, label + '-quote')
        service = quote.get('detail', {}).get('service')
        require(isinstance(service, dict) and service.get('Action') == action and service.get('Args') == parameters
                and isinstance(service.get('Token'), str), 'SERVICE_QUOTE_SCHEMA')
        return await self.request(action, dict(parameters, token=service['Token']), label), service

    async def sleep_wake(self, label):
        for action, target, statuses in [('Sleep', True, ('sleep_observed',)), ('Wake', False, ('wake_observed',))]:
            result = await self.command({'kind': 'item-action', 'action': action,
                'operation': self.route.operation(self.ordinal, label + '-' + action)}, label + '-' + action)
            require(result.get('status') in statuses and result.get('sleeping') is target,
                    'ACTUAL_SLEEP_WAKE_TRANSITION_NOT_OBSERVED')
            self.route.check(True, 'ACTUAL_' + action.upper())

    async def stop(self):
        self.active = False
        self.idle_ready = False
        if self.idle_task:
            self.idle_task.cancel()
            await asyncio.gather(self.idle_task, return_exceptions=True)
        if self.client is not None:
            await asyncio.wait_for(self.client.stop(), 28)
            self.transports.append({'private_directory': str(self.directory), 'metrics': dict(self.client.metrics)})


class Route:
    def __init__(self, args, values, evidence, started):
        self.args, self.values, self.evidence = args, values, evidence
        self.started = started
        self.deadline = self.started + args.seconds
        self.work_deadline = self.deadline - 35
        self.interrupted = asyncio.Event()
        self.actors = {}
        self.private_steps = []
        self.checks = Counter()
        self.phases = []
        self.phase = self.step = 'setup'
        self.heartbeat_error = None
        self.group = self.group_room = self.cupboard = self.bunker_trader = None
        self.resume_npc = None

    def remaining(self):
        return max(0, self.work_deadline - time.monotonic())

    def live(self):
        require(not self.interrupted.is_set(), 'ECONOMIC_INTERRUPTED')
        require(self.remaining() > 0, 'ECONOMIC_TOTAL_DEADLINE')
        require(not self.heartbeat_error, 'NATIVE_HEARTBEAT_FAILED')

    def operation(self, ordinal, label):
        return str(uuid.uuid5(uuid.UUID(self.values['run_id']), f'economic:{self.args.route_id}:{ordinal}:{label}'))

    def check(self, condition, name):
        require(condition, 'CHECK_' + name)
        self.checks[name] += 1

    async def heartbeat(self):
        try:
            while not self.interrupted.is_set():
                for actor in self.actors.values():
                    if actor.active and actor.client and actor.client.proc:
                        await actor.client.tick()
                        # Helper проверяет expiry даже у уже завершённой команды. Idle client
                        # получает новую read-only sequence, прежний control не переписывается.
                        if (actor.idle_ready and not actor.command_lock.locked()
                                and time.time() >= actor.control_expires - 8
                                and (actor.idle_task is None or actor.idle_task.done())):
                            actor.idle_task = asyncio.create_task(self.idle_snapshot(actor))
                await asyncio.sleep(.25)
        except asyncio.CancelledError:
            raise
        except Exception:
            self.heartbeat_error = True

    async def idle_snapshot(self, actor):
        try:
            result = await actor.command({'kind': 'snapshot'}, '_idle-snapshot-' + str(actor.sequence + 1))
            require(result.get('status') == 'snapshot_ready', 'IDLE_SNAPSHOT_NOT_CONFIRMED')
        except asyncio.CancelledError:
            raise
        except Exception:
            self.heartbeat_error = True

    async def fresh(self):
        for ordinal in (1, 2, 3):
            actor = self.actors[ordinal]
            self.check(actor.view.get('group') is None and not actor.view.get('runs') and not actor.view.get('rewards')
                       and not actor.view.get('bunkers') and not actor.view.get('equipment')
                       and not any(row.get('own') or row.get('recipient') for row in actor.view.get('lots', [])),
                       'ACTOR_PREPARED_NOT_ALREADY_MUTATED')
            self.check(money(actor.view) >= 20000 and actor.row.get('kind') == 'society-ready', 'SYNTHETIC_SOCIETY_READY')
        await self.admin_view()

    async def admin_view(self):
        owner = self.actors[0]
        await owner.refresh('owner-administration')
        settings = owner.view.get('settings', {})
        require(type(settings.get('revision')) is int and settings.get('rights', 0) & 63 == 63,
                'OWNER_LOCAL_ADMINISTRATION_REQUIRED')
        return settings

    async def setting(self, key):
        settings = await self.admin_view()
        # Helper redaction removes every field named key; use exact current authored label.
        label = SETTING_NAMES[key]
        row = find(settings.get('entries', []), lambda value: value.get('name') == label,
                   'ADMIN_SETTING_LABEL_NOT_OBSERVED')
        return row['value']

    async def admin_change(self, key, value, label):
        settings = await self.admin_view()
        await self.actors[0].request('admin-change', {'revision': settings['revision'], 'key': key,
            'value': value, 'reason': 'T3 economic native: ' + label}, 'admin-' + label)
        current = await self.admin_view()
        self.check(current['revision'] == settings['revision'] + 1, 'ADMIN_REVISION_COMMITTED')
        self.check(await self.setting(key) == value, 'ADMIN_VALUE_READBACK')

    async def phase_npc(self):
        actor = self.actors[1]
        for ordinal, point in [(1, (-1.5, 6)), (2, (1.5, 6)), (3, (0, 8))]:
            # В одобренной сцене вход в мастерскую проверен native-показом по x=0.
            if ordinal == 1:
                await self.actors[ordinal].walk(SURFACE_FRONT_TRADER[::-1], 'trader-known-front-clear')
            await self.actors[ordinal].move(0, 2.4, 'trader-south-approach')
            await self.actors[ordinal].move(0, 5.2, 'trader-doorway')
            await self.actors[ordinal].move(*point, 'trader-arrival')
            await self.actors[ordinal].refresh('at-trader')
        trader = find(actor.view.get('traders', []), lambda row: row.get('near') and row.get('name') == 'Торговец заставы',
                      'MAIN_TRADER_NOT_OBSERVED')['id']
        parameters = {'trader': trader, 'catalog': 'Cloth', 'quantity': 1}
        baseline, previous = money(actor.view), ids(actor.view)
        first = await actor.request('shop-quote', parameters, 'npc-buy-quote')
        quote = first.get('detail', {}).get('trade', {})
        second = await actor.request('shop-quote', parameters, 'npc-same-semantic-quote')
        self.check(quote.get('Token') and second.get('detail', {}).get('trade', {}).get('Token') == quote['Token'],
                   'NPC_QUOTE_STABLE')
        await actor.request('shop-buy', dict(parameters, token=quote['Token']), 'npc-buy')
        self.check(money(actor.view) == baseline - quote['Total'], 'NPC_BUY_BALANCE')
        purchased = ids(actor.view) - previous
        self.check(len(purchased) == 1, 'NPC_NEW_UID')
        uid = next(iter(purchased))
        sale_args = {'trader': trader, 'item': uid}
        sale = await actor.request('shop-sale-quote', sale_args, 'npc-sale-quote')
        sale_quote = sale.get('detail', {}).get('trade', {})
        before_sale = money(actor.view)
        await actor.request('shop-sell', dict(sale_args, token=sale_quote['Token']), 'npc-sale')
        self.check(uid not in ids(actor.view) and money(actor.view) == before_sale + sale_quote['Total'], 'NPC_SALE_UID_AND_MONEY')
        self.check(sale_quote['Total'] <= quote['Total'], 'NPC_ROUNDTRIP_NO_PROFIT')

    async def phase_bank(self):
        sender, recipient = self.actors[1], self.actors[2]
        await sender.refresh('before-bank'); await recipient.refresh('before-bank')
        before = (money(sender.view), money(recipient.view))
        quote_reply = await sender.request('bank-quote', {'recipient': recipient.owner, 'amount': 50}, 'bank-quote')
        quote = quote_reply.get('detail', {}).get('transfer', {})
        self.check(quote.get('Amount') == 50 and quote.get('Total') == 50 + quote.get('Fee', -1), 'BANK_QUOTE_EXPLICIT_FEE')
        parameters = {'recipient': recipient.owner, 'amount': 50, 'token': quote['Token']}
        operation = self.operation(1, 'bank-transfer')
        await sender.request('bank-transfer', parameters, 'bank-transfer', operation=operation)
        await recipient.refresh('after-bank')
        self.check(money(sender.view) == before[0] - quote['Total'] and money(recipient.view) == before[1] + 50,
                   'BANK_BOTH_BALANCES')
        after = (money(sender.view), money(recipient.view))
        replay = await sender.request('bank-transfer', parameters, 'bank-transfer-explicit-replay', operation=operation)
        await recipient.refresh('after-bank-replay')
        self.check(replay.get('replayed') is True and (money(sender.view), money(recipient.view)) == after,
                   'BANK_DURABLE_OPERATION_REPLAY')

    async def submit(self, actor, run, objective, template, quantity, label):
        await actor.refresh(label + '-before')
        chosen = item(actor.view, template, quantity)
        uid, before_quantity = chosen['id'], chosen['quantity']
        await actor.request('quest-submit', {'run': run, 'objective': objective, 'item': uid, 'quantity': quantity}, label)
        after = next((row['quantity'] for row in inventory(actor.view) if row['id'] == uid), 0)
        self.check(after == before_quantity - quantity, 'QUEST_SUBMISSION_CONSUMED_EXACT_UID')

    async def claims(self, actor, label):
        await actor.refresh(label + '-rewards')
        reward = find(actor.view.get('rewards', []), lambda row: bool(row.get('items')), 'QUEST_PENDING_REWARD_MISSING')
        right = reward['id']
        first = reward['items'][0]
        quantity = 1
        await actor.request('quest-claim', {'reward': right, 'item': first['id'], 'quantity': quantity}, label + '-partial')
        remaining = first['remaining'] - quantity
        current = next((row for row in actor.view.get('rewards', []) if row['id'] == right), None)
        if remaining:
            self.check(current is not None and next(row for row in current['items'] if row['id'] == first['id'])['remaining'] == remaining,
                       'QUEST_PARTIAL_REWARD_REMAINING')
        for index in range(8):
            current = next((row for row in actor.view.get('rewards', []) if row['id'] == right), None)
            if current is None:
                break
            choice = current['items'][0]
            await actor.request('quest-claim', {'reward': right, 'item': choice['id'], 'quantity': choice['remaining']},
                                label + '-remaining-' + str(index))
        self.check(all(row['id'] != right for row in actor.view.get('rewards', [])), 'QUEST_REWARD_FULLY_CLAIMED')

    async def phase_quests(self):
        actor = self.actors[1]
        require(any(row.get('id') == 'zastava-supply-repeat' for row in actor.view.get('questDefinitions', [])),
                'PREPARED_REPEAT_QUEST_NOT_AVAILABLE')
        await actor.request('quest-accept', {'quest': 'zastava-supply-repeat', 'group': False}, 'repeat-accept')
        run = find(actor.view.get('runs', []), lambda row: row.get('status') == 0 and row.get('group') is False,
                   'ACCEPTED_PERSONAL_RUN_MISSING')['id']
        await self.submit(actor, run, 'cloth', 17, 2, 'repeat-submit-cloth')
        await self.submit(actor, run, 'metal', 19, 1, 'repeat-submit-metal')
        before = money(actor.view)
        await actor.request('quest-complete', {'run': run}, 'repeat-complete')
        self.check(money(actor.view) == before + 100, 'PREPARED_REPEAT_MONEY_REWARD')
        self.check(find(actor.view.get('runs', []), lambda row: row['id'] == run, 'COMPLETED_RUN_MISSING')['status'] == 1,
                   'QUEST_ACTUAL_COMPLETION')
        await self.claims(actor, 'repeat-reward')

    async def phase_group(self):
        leader, member = self.actors[1], self.actors[2]
        await leader.walk(SURFACE_FRONT_TRADER[::-1] + SURFACE_FRONT_REGISTRAR[1:], 'registrar-arrival')
        suffix = hashlib.sha256((self.values['run_id'] + self.args.route_id).encode()).hexdigest()[:8]
        parameters = {'command': 'Create', 'kind': 'Squad', 'name': 'Караван ' + suffix, 'tag': 'К' + suffix}
        before = money(leader.view)
        reply, quote = await leader.paid('society', parameters, 'group-create')
        group = reply.get('group')
        self.check(isinstance(group, dict) and group.get('kind') == 'Squad' and group.get('leaderSelf') is True
                   and money(reply) == before - quote['Personal'], 'GROUP_CREATED_WITH_SEPARATE_FEE')
        self.group = group['id']
        await leader.request('society', {'command': 'Invite', 'group': self.group, 'recipient': member.owner}, 'group-invite')
        await member.refresh('group-invitation')
        self.check(member.view.get('group') is None and any(row['id'] == self.group and row.get('invited') for row in member.view.get('groups', [])),
                   'GROUP_INVITE_REQUIRES_CONSENT')
        await member.request('society', {'command': 'AcceptInvitation', 'group': self.group}, 'group-consent')
        self.check(member.view.get('group', {}).get('id') == self.group, 'GROUP_ACTUAL_CONSENT')
        for actor, amount in ((leader, 100), (member, 25)):
            await actor.refresh('before-treasury-deposit')
            personal, treasury = money(actor.view), actor.view['group']['treasury']
            await actor.request('society', {'command': 'Deposit', 'group': self.group, 'amount': amount}, 'treasury-deposit')
            self.check(money(actor.view) == personal - amount and actor.view['group']['treasury'] == treasury + amount,
                       'TREASURY_DEPOSIT_BOTH_SIDES')
        before = money(member.view), member.view['group']['treasury'], uid_hash(inventory(member.view))
        await member.request('society', {'command': 'Withdraw', 'group': self.group, 'amount': 1},
                             'treasury-withdraw-no-rank-right', expect_error=('прав',))
        await member.refresh('after-negative-withdraw')
        self.check((money(member.view), member.view['group']['treasury'], uid_hash(inventory(member.view))) == before,
                   'TREASURY_PERMISSION_REJECTION_UNCHANGED')

    async def phase_group_quests(self):
        leader, member = self.actors[1], self.actors[2]
        await leader.walk(SURFACE_FRONT_REGISTRAR[::-1] + SURFACE_FRONT_TRADER[1:], 'group-quest-trader')
        await leader.request('quest-accept', {'quest': 'zastava-group-materials', 'group': True}, 'group-quest-accept')
        run = find(leader.view.get('runs', []), lambda row: row.get('group') is True and row.get('status') == 0,
                   'GROUP_QUEST_RUN_MISSING')['id']
        await self.submit(leader, run, 'metal', 19, 5, 'group-quest-leader-metal')
        await self.submit(member, run, 'metal', 19, 5, 'group-quest-member-metal')
        await self.submit(leader, run, 'cloth', 17, 4, 'group-quest-leader-cloth')
        await self.submit(member, run, 'cloth', 17, 1, 'group-quest-member-cloth')
        await leader.refresh('group-quest-before-complete'); await member.refresh('group-quest-before-complete')
        before = money(leader.view), money(member.view)
        await leader.request('quest-complete', {'run': run}, 'group-quest-complete')
        await member.refresh('group-quest-after-complete')
        self.check((money(leader.view), money(member.view)) == (before[0] + 200, before[1] + 200), 'GROUP_CONTRIBUTORS_BOTH_REWARDED')
        await self.claims(leader, 'group-leader-reward'); await self.claims(member, 'group-member-reward')

    async def enter(self, actor, bunker, label):
        await actor.move(*((-5.5, 5.5) if actor.ordinal == 1 else (-4, 5.5)), label + '-shared-entrance')
        await actor.request('storage', {'command': 'EnterBunker', 'bunker': bunker, 'point': 'shared'}, label + '-enter')
        await actor.refresh(label + '-geometry')
        room = find(actor.view.get('rooms', []), lambda row: row.get('Id') == bunker, 'VISITED_ROOM_GEOMETRY_UNAVAILABLE')
        origin = room.get('InteriorOrigin', {})
        require(all(type(origin.get(axis)) in (float, int) and math.isfinite(origin[axis]) for axis in ('X', 'Y', 'Z')),
                'VISITED_ROOM_ORIGIN_INVALID')
        self.check(any(row['id'] == bunker and row.get('inside') for row in actor.view.get('bunkers', [])), 'ACTUAL_BUNKER_ENTRY')
        await actor.move(origin['X'] + (1.5 if actor.ordinal == 1 else -1.5), origin['Z'] + 2, label + '-clear-interior-entry', tolerance=.45)
        return origin

    async def exit_room(self, actor, origin, label):
        await actor.move(origin['X'] + (1.5 if actor.ordinal == 1 else -1.5), origin['Z'] + 2, label + '-central-front-before-exit', tolerance=.45)
        await actor.move(origin['X'] + (0 if actor.ordinal == 1 else 1), origin['Z'], label + '-walk-to-exit', tolerance=.45)
        await actor.request('storage', {'command': 'ExitBunker'}, label + '-exit')
        self.check(not any(row.get('inside') for row in actor.view.get('bunkers', [])), 'ACTUAL_BUNKER_EXIT')

    async def phase_storage(self):
        actor = self.actors[1]
        await actor.walk(SURFACE_FRONT_TRADER[::-1] + SURFACE_FRONT_REGISTRAR[1:] + SURFACE_REGISTRAR_STORAGE[1:], 'personal-storage-point')
        await actor.refresh('personal-storage-baseline')
        chosen = item(actor.view, 17)
        uid, quantity, before = chosen['id'], chosen['quantity'], ids(actor.view)
        await actor.request('storage', {'command': 'DepositPersonal', 'point': 'storage-main', 'item': uid}, 'personal-deposit')
        container = find(actor.view.get('containers', []), lambda row: row.get('kind') == 'Personal', 'PERSONAL_STORAGE_MISSING')
        self.check(uid not in ids(actor.view) and any(row['id'] == uid and row['quantity'] == quantity for row in container['items']),
                   'PERSONAL_DEPOSIT_UID_READBACK')
        await actor.request('storage', {'command': 'WithdrawPersonal', 'point': 'storage-main', 'item': uid}, 'personal-withdraw')
        self.check(ids(actor.view) == before, 'PERSONAL_WITHDRAW_SAME_UID_SET')
        await actor.walk(SURFACE_STORAGE_FRONT + SURFACE_BENCH_FRONT[::-1][1:] + SURFACE_SHARED_BENCH[::-1][1:], 'personal-bunker-purchase-point')
        reply, quote = await actor.paid('storage', {'command': 'BuyPersonalBunker', 'point': 'shared'}, 'personal-bunker-buy')
        personal = find(reply.get('bunkers', []), lambda row: row.get('title') == 'Личный бункер', 'PERSONAL_BUNKER_MISSING')['id']
        self.check(quote['Personal'] > 0, 'PERSONAL_BUNKER_PRICE_EXPLICIT')
        origin = await self.enter(actor, personal, 'personal-room')
        await actor.sleep_wake('personal-room-rest')
        await self.exit_room(actor, origin, 'personal-room')
        await actor.refresh('group-room-select')
        self.group_room = find(actor.view.get('bunkers', []), lambda row: row.get('title', '').startswith('Бункер отряда'),
                               'GROUP_BUNKER_MISSING')['id']
        self.origin = await self.enter(actor, self.group_room, 'group-room-owner')
        await self.actors[2].walk(((0, 5.2), (.5, 3.25)) + SURFACE_BENCH_FRONT[::-1][1:] + SURFACE_SHARED_BENCH[::-1][1:] + ((-4, 5.5),), 'group-room-member-surface')
        self.member_origin = await self.enter(self.actors[2], self.group_room, 'group-room-member')
        reply, _ = await actor.paid('storage', {'command': 'BuyEquipment', 'kind': 'Cupboard', 'permanent': False}, 'cupboard-buy')
        self.cupboard = find(reply.get('equipment', []), lambda row: row.get('kind') == 'Cupboard' and row.get('owned'),
                             'OWNED_CUPBOARD_MISSING')['id']
        await actor.request('storage', {'command': 'PlaceEquipment', 'equipment': self.cupboard, 'bunker': self.group_room, 'slot': 0},
                            'cupboard-place')
        await actor.move(self.origin['X'] - 2.8, self.origin['Z'] + 5, 'cupboard-owner-approach', tolerance=.45)
        await self.actors[2].move(self.origin['X'] - 5.2, self.origin['Z'] + 5, 'cupboard-member-approach', tolerance=.45)

    async def phase_r1(self):
        actor, member = self.actors[1], self.actors[2]
        price_key, level_key = 'bunker.equipment.trader.lease.price', 'bunker.equipment.trader.group.level'
        old_price, old_level = await self.setting(price_key), await self.setting(level_key)
        parameters = {'command': 'BuyEquipment', 'kind': 'Trader', 'permanent': False}
        quote_reply = await actor.request('service-quote', {'action': 'storage', 'params': parameters}, 'r1-stale-trader-quote')
        quote = quote_reply.get('detail', {}).get('service', {})
        await self.admin_change(price_key, old_price + 1, 'r1-price-change')
        await actor.refresh('r1-before-stale-buy')
        before = money(actor.view), uid_hash(inventory(actor.view)), len(actor.view.get('equipment', []))
        await actor.request('storage', dict(parameters, token=quote['Token']), 'r1-stale-buy', expect_error=('изменил',))
        await actor.refresh('r1-after-stale-buy')
        self.check((money(actor.view), uid_hash(inventory(actor.view)), len(actor.view.get('equipment', []))) == before,
                   'R1_STALE_OFFER_NO_CHARGE_OR_ISSUE')
        reply, fresh_quote = await actor.paid('storage', parameters, 'r1-fresh-trader-buy')
        self.check(fresh_quote['Personal'] == old_price + 1, 'R1_NEW_PRICE_USED')
        self.bunker_trader = find(reply.get('equipment', []), lambda row: row.get('kind') == 'Trader' and row.get('owned'),
                                  'OWNED_BUNKER_TRADER_MISSING')['id']
        await actor.request('storage', {'command': 'PlaceEquipment', 'equipment': self.bunker_trader,
            'bunker': self.group_room, 'slot': 1}, 'r1-place-trader')
        await self.admin_change(price_key, old_price, 'r1-price-restore')
        await actor.refresh('r1-service-initial')
        service = find(actor.view.get('equipment', []), lambda row: row['id'] == self.bunker_trader, 'PLACED_SERVICE_MISSING')
        require(service.get('usable') is True and old_level == 1, 'R1_EXPECTED_LEVEL_ONE_SERVICE')
        identity = (service['id'], service['paid'], service['bunker'], service['slot'], service['owned'])
        cash = money(actor.view)
        await self.admin_change(level_key, 2, 'r1-service-raise-level')
        await actor.refresh('r1-service-disabled')
        raised = find(actor.view['equipment'], lambda row: row['id'] == self.bunker_trader, 'PLACED_SERVICE_MISSING')
        self.check(raised.get('usable') is False and (raised['id'], raised['paid'], raised['bunker'], raised['slot'], raised['owned']) == identity
                   and money(actor.view) == cash, 'R1_SERVICE_DISABLED_WITHOUT_LEASE_OR_OWNER_LOSS')
        await self.admin_change(level_key, old_level, 'r1-service-restore-level')
        await actor.refresh('r1-service-restored')
        self.check(find(actor.view['equipment'], lambda row: row['id'] == self.bunker_trader, 'PLACED_SERVICE_MISSING').get('usable') is True
                   and money(actor.view) == cash, 'R1_SERVICE_RESTORED_WITHOUT_PAYMENT')
        cap_key = 'bunker.cupboard.capacity'
        old_capacity = await self.setting(cap_key)
        chosen = item(actor.view, 17)
        uid, quantity = chosen['id'], chosen['quantity']
        deposit = {'command': 'DepositCupboard', 'equipment': self.cupboard, 'item': uid}
        await actor.request('storage', deposit, 'r1-cupboard-deposit')
        await self.admin_change(cap_key, 0, 'r1-capacity-lower')
        await actor.refresh('r1-lowered-capacity')
        container = find(actor.view.get('containers', []), lambda row: row.get('equipment') == self.cupboard, 'CUPBOARD_CONTENTS_NOT_VISIBLE')
        self.check(container['capacity'] == 0 and any(row['id'] == uid and row['quantity'] == quantity for row in container['items']),
                   'R1_CAPACITY_LOWER_PRESERVES_UID_CONTENTS')
        rejected_uid = item(actor.view, 11)['id']
        before = money(actor.view), uid_hash(inventory(actor.view))
        await actor.request('storage', {'command': 'DepositCupboard', 'equipment': self.cupboard, 'item': rejected_uid},
                            'r1-capacity-deposit-rejected', expect_error=('вместим',))
        await actor.refresh('r1-after-capacity-rejection')
        self.check((money(actor.view), uid_hash(inventory(actor.view))) == before, 'R1_CAPACITY_REJECTION_UNCHANGED')
        await actor.request('storage', {'command': 'WithdrawCupboard', 'equipment': self.cupboard, 'item': uid}, 'r1-capacity-withdraw')
        self.check(uid in ids(actor.view), 'R1_REDUCED_CAPACITY_WITHDRAW_ALLOWED')
        await self.admin_change(cap_key, old_capacity, 'r1-capacity-restore')
        await actor.request('storage', deposit, 'r1-before-revoke-deposit')
        await member.refresh('r1-before-revoke')
        self.check(any(row.get('equipment') == self.cupboard and any(value['id'] == uid for value in row['items'])
                       for row in member.view.get('containers', [])), 'R1_MEMBER_SEES_SHARED_UID')
        await actor.request('society', {'command': 'Kick', 'group': self.group, 'recipient': member.owner}, 'r1-revoke-membership')
        before = money(member.view), uid_hash(inventory(member.view))
        await member.request('storage', {'command': 'WithdrawCupboard', 'equipment': self.cupboard, 'item': uid},
                             'r1-revoked-withdraw', expect_error=('доступ',))
        await member.refresh('r1-revoked-view')
        self.check(member.view.get('group') is None and (money(member.view), uid_hash(inventory(member.view))) == before,
                   'R1_REVOKED_MEMBER_NO_UID_OR_MONEY_CHANGE')
        await actor.request('society', {'command': 'Invite', 'group': self.group, 'recipient': member.owner}, 'r1-reinvite')
        await member.request('society', {'command': 'AcceptInvitation', 'group': self.group}, 'r1-renew-consent')
        if not any(row.get('id') == self.group_room and row.get('inside') for row in member.view.get('bunkers', [])):
            self.member_origin = await self.enter(member, self.group_room, 'r1-rejoined-member')
            await member.move(self.origin['X'] - 5.2, self.origin['Z'] + 5, 'r1-rejoined-cupboard-approach', tolerance=.45)
        await member.request('storage', {'command': 'WithdrawCupboard', 'equipment': self.cupboard, 'item': uid}, 'r1-restored-member-withdraw')
        self.check(uid in ids(member.view), 'R1_MEMBER_RESTORED_ACTUAL_SHARED_WITHDRAW')
        await member.request('storage', deposit, 'r1-member-return-shared-item')
        await actor.request('storage', {'command': 'WithdrawCupboard', 'equipment': self.cupboard, 'item': uid}, 'r1-owner-withdraw-shared-item')
        self.check(uid in ids(actor.view), 'R1_SHARED_UID_RETURNED_BY_GAMEPLAY')
        await self.exit_room(member, self.member_origin, 'r1-member-room')
        await member.move(-4, 5.5, 'r1-member-clear-outside')
        await self.exit_room(actor, self.origin, 'r1-owner-room')

    async def phase_r2(self):
        seller, first, second, owner = (self.actors[index] for index in (1, 2, 3, 0))
        # Дальние места занимаются первыми, чтобы клиенты не перекрывали общий подход.
        for actor, approach, point in (
                (second, ((0, 5.2), (.5, 3.25)) + SURFACE_FRONT_AUCTION[1:], (11.5, 9)),
                (first, ((-4, 5.5),) + SURFACE_SHARED_BENCH[3:] + SURFACE_BENCH_FRONT[1:] + SURFACE_FRONT_AUCTION[1:], (10, 9)),
                (seller, SURFACE_SHARED_BENCH + SURFACE_BENCH_FRONT[1:] + SURFACE_FRONT_AUCTION[1:], (8.5, 9))):
            await actor.walk(approach + (point,), 'auction-physical-arrival')
            await actor.refresh('auction-before')
        weapons = [row for row in inventory(seller.view) if row.get('template') in (1, 30)
                   and row.get('parent') == str(uuid.UUID(int=0))]
        require(weapons, 'SELLER_FIREARM_TREE_MISSING')
        root = min(weapons, key=lambda row: (row.get('slot') != 9, row['id']))['id']
        tree = subtree(seller.view, root)
        require(len(tree) >= 3, 'AUCTION_FULL_TREE_NOT_AVAILABLE')
        tree_ids = {row['id'] for row in tree}
        baseline = money(seller.view), money(first.view), money(second.view)
        before_ids = ids(seller.view)
        terms = seller.view.get('auctionTerms', {})
        durations = terms.get('durations', [])
        require(durations and all(type(value) is int and value >= 3600 for value in durations), 'AUCTION_CALENDAR_DURATION_UNSUPPORTED')
        initial = 100
        step = max(1, int((Decimal(initial) * Decimal(str(terms['bidStepPercent'])) / 100).quantize(Decimal('1'), rounding=ROUND_HALF_UP)))
        listing = {'item': root, 'kind': 1, 'initial': initial, 'buyout': 0, 'duration': min(durations)}
        reply, quote = await seller.paid('auction-list', listing, 'auction-list')
        fee = quote['Personal']
        lot = find(reply.get('lots', []), lambda row: row.get('own') and row.get('status') == 0, 'OWN_ACTIVE_AUCTION_MISSING')
        lot_id = lot['id']
        self.check(money(reply) == baseline[0] - fee and ids(reply) == before_ids - tree_ids, 'R2_LISTING_FEE_AND_WHOLE_UID_ESCROW')
        await first.request('auction-bid', {'lot': lot_id, 'version': lot['version'], 'amount': initial}, 'auction-first-bid')
        lot = find(first.view['lots'], lambda row: row['id'] == lot_id, 'AUCTION_AFTER_FIRST_BID_MISSING')
        await second.request('auction-bid', {'lot': lot_id, 'version': lot['version'], 'amount': initial + step}, 'auction-second-bid')
        lot = find(second.view['lots'], lambda row: row['id'] == lot_id, 'AUCTION_AFTER_SECOND_BID_MISSING')
        await first.refresh('auction-overbid-first')
        self.check(money(first.view) == baseline[1] - initial and first.view['self']['reserved'] == initial
                   and money(second.view) == baseline[2] - initial - step and second.view['self']['reserved'] == initial + step,
                   'R2_BOTH_ESCROWS_HELD_AFTER_OVERBID')
        expected_owner = seller.owner
        await seller.stop()
        self.check(seller.client.proc.returncode is not None and seller.client.metrics.get('lease_cleanup_confirmed') is True,
                   'R2_SELLER_NATIVE_OFFLINE_AND_LEASE_STOPPED')
        settings = await self.admin_view()
        owner_balance = money(owner.view)
        await owner.request('auction-technical-cancel', {'lot': lot_id, 'version': lot['version'], 'revision': settings['revision'],
            'reason': 'T3 R2: native offline seller, full escrow and listing fee return'}, 'auction-technical-cancel')
        self.check(money(owner.view) == owner_balance, 'R2_ADMINISTRATOR_NO_MONEY_DELTA')
        for actor, balance in ((first, baseline[1]), (second, baseline[2])):
            await actor.refresh('auction-after-technical-cancel')
            self.check(money(actor.view) == balance and actor.view['self']['reserved'] == 0, 'R2_ALL_BID_ESCROWS_REFUNDED')
        await seller.boot(reconnect=True)
        self.check(seller.owner == expected_owner and money(seller.view) == baseline[0] and ids(seller.view) == before_ids - tree_ids,
                   'R2_OFFLINE_SELLER_FEE_REFUND_NO_NEW_ENTRY_KIT')
        returned = find(seller.view.get('lots', []), lambda row: row['id'] == lot_id, 'R2_PENDING_SELLER_RETURN_MISSING')
        self.check(returned.get('status') == 1 and returned.get('recipient') is True, 'R2_ITEM_PENDING_FOR_SELLER')
        await seller.request('auction-collect', {'lot': lot_id, 'version': returned['version']}, 'auction-return-collect')
        restored = [row for row in inventory(seller.view) if row['id'] in tree_ids]
        self.check(ids(seller.view) == before_ids and uid_hash(restored) == uid_hash(tree), 'R2_SAME_FULL_UID_TREE_ISSUED_ONCE')
        await seller.request('auction-collect', {'lot': lot_id, 'version': returned['version']},
                             'auction-collect-new-operation-negative', expect_error=('версия', 'ожида'))
        replay = await seller.request('auction-collect', {'lot': lot_id, 'version': returned['version']},
            'auction-collect-explicit-replay', operation=self.operation(1, 'auction-return-collect'))
        self.check(replay.get('replayed') is True and ids(seller.view) == before_ids
                   and money(seller.view) == baseline[0], 'R2_COLLECT_REPLAY_NO_DUPLICATION_OR_PAYMENT')

    async def wait_until(self, actor, target_unix, label):
        counter = 0
        while time.time() < target_unix:
            self.live()
            delay = min(25, target_unix - time.time())
            sample = await actor.command({'kind': 'wait', 'seconds': delay}, label + '-' + str(counter))
            require(sample.get('status') == 'wait_complete', 'R4_BOUNDED_WAIT_NOT_CONFIRMED')
            counter += 1

    async def r4_rejected_guide(self, actor, label, confirmation_token):
        await actor.refresh(label + '-before')
        start = await actor.command({'kind': 'snapshot'}, label + '-position-before')
        before = money(actor.view), uid_hash(inventory(actor.view))
        require(isinstance(confirmation_token, str) and confirmation_token, 'R4_PREPARED_GUIDE_QUOTE_MISSING')
        await actor.request('storage', {'command': 'Travel', 'point': 'guide-main', 'route': 'camp-road',
            'destination': 'backup', 'token': confirmation_token},
            label + '-guide-confirm-rejected', expect_error=('боев',))
        await actor.refresh(label + '-after')
        end = await actor.command({'kind': 'snapshot'}, label + '-position-after')
        a, b = start.get('current_position', {}), end.get('current_position', {})
        distance = math.sqrt(sum((a.get(axis, 1e8) - b.get(axis, -1e8)) ** 2 for axis in ('x', 'y', 'z')))
        self.check((money(actor.view), uid_hash(inventory(actor.view))) == before and distance <= .15,
                   'R4_COMBAT_REJECTION_NO_MONEY_UID_OR_POSITION_CHANGE')

    async def r4_travel(self, actor, point, route, destination, label):
        await actor.refresh(label + '-before')
        before = money(actor.view)
        reply, quote = await actor.paid('storage', {'command': 'Travel', 'point': point,
            'route': route, 'destination': destination}, label)
        detail = reply.get('detail', {}).get('storage', {})
        expected = detail.get('Position', {})
        self.check(detail.get('Teleported') is True and quote['Personal'] > 0
                   and money(actor.view) == before - quote['Personal'], 'R4_ALLOWED_GUIDE_PRICE_COMMITTED')
        sample = await actor.command({'kind': 'snapshot'}, label + '-actual-position')
        actual = sample.get('current_position', {})
        self.check(all(type(expected.get(axis.upper())) in (int, float) for axis in ('x', 'y', 'z'))
                   and math.sqrt(sum((actual.get(axis, 1e8) - expected[axis.upper()]) ** 2
                                     for axis in ('x', 'y', 'z'))) <= .75, 'R4_ALLOWED_GUIDE_AUTHORITATIVE_POSITION')

    async def phase_r4(self):
        actor = self.actors[3]
        # Два остальных QA игрока уходят с направления выстрела; command=move остаётся сетевым вводом.
        await self.actors[1].walk(SURFACE_FRONT_AUCTION[::-1] + ((0, 2.4), (-2, 2.4)), 'r4-peer-one-away-from-shot')
        await self.actors[2].walk(((8.5, 9),) + SURFACE_FRONT_AUCTION[::-1][1:] + ((2, 2.4),), 'r4-peer-two-away-from-shot')
        await actor.walk(SURFACE_AUCTION_GUIDE, 'r4-guide-south-approach')
        await actor.move(8.75, 4, 'r4-east-facing-guide-range')
        original = await self.setting('guide.combat.seconds')
        await self.admin_change('guide.combat.seconds', 60, 'r4-period60')
        await actor.refresh('r4-before-fire')
        held = [row for row in inventory(actor.view) if row.get('slot') == 9 and row.get('template') in (1, 30)]
        require(len(held) == 1, 'R4_HELD_READY_FIREARM_REQUIRED')
        pre_fire_offer = await actor.request('service-quote', {'action': 'storage', 'params': {'command': 'Travel',
            'point': 'guide-main', 'route': 'camp-road', 'destination': 'backup'}}, 'r4-pre-fire-guide-quote')
        pre_fire_token = pre_fire_offer.get('detail', {}).get('service', {}).get('Token')
        ammunition = sum(row['quantity'] for row in inventory(actor.view) if row.get('template') in (3, 32))
        before = await actor.command({'kind': 'snapshot'}, 'r4-shots-before')
        require(type(before.get('shots')) is int, 'R4_NATIVE_SHOTS_COUNTER_UNAVAILABLE')
        fire_started = time.time()
        shot = await actor.command({'kind': 'fire', 'operation': self.operation(3, 'r4-one-real-shot')}, 'r4-one-real-shot')
        self.check(shot.get('status') == 'fire_commit_observed' and shot.get('response', {}).get('shot_commit_observed') is True
                   and shot.get('response', {}).get('shots_delta') == 1 and shot.get('shots') == before['shots'] + 1,
                   'R4_EXACTLY_ONE_REAL_SHOT_COMMIT')
        observed = shot['unix_seconds']
        require(fire_started - .5 <= observed <= time.time() + .5, 'R4_SHOT_TIME_WINDOW_INVALID')
        native.write_private(self.evidence / 'r4-shot-window.json', {'command_start_unix': fire_started,
            'commit_observed_unix': observed, 'shots_before': before['shots'], 'shots_after': shot['shots'],
            'note': 'Native observed UTC window; exact server LastCombat timestamp is not exposed by projection.'})
        await actor.refresh('r4-after-fire')
        self.check(sum(row['quantity'] for row in inventory(actor.view) if row.get('template') in (3, 32)) == ammunition - 1,
                   'R4_ONE_ROUND_CONSUMED')
        require(time.time() - observed < 45, 'R4_BEFORE60_WINDOW_MISSED')
        await self.r4_rejected_guide(actor, 'r4-before60', pre_fire_token)
        require(time.time() - observed < 60, 'R4_BEFORE60_OBSERVATION_LATE')
        # Командный RTT не доказывает точную серверную границу60; +62 гарантирует проверку после неё.
        await self.wait_until(actor, observed + 62, 'r4-wait-after60')
        await self.r4_travel(actor, 'guide-main', 'camp-road', 'backup', 'r4-after60-travel')
        await actor.move(8, 380, 'r4-backup-guide-approach')
        await self.r4_travel(actor, 'guide-backup', 'road-camp', 'main', 'r4-return-main')
        await actor.walk(((0, 5.2), (.5, 3.25), (7.75, 3.25), (8, 4)), 'r4-late-main-approach')
        await actor.move(8.75, 4, 'r4-late-guide-position')
        late_offer = await actor.request('service-quote', {'action': 'storage', 'params': {'command': 'Travel',
            'point': 'guide-main', 'route': 'camp-road', 'destination': 'backup'}}, 'r4-pre-late-extension-quote')
        late_token = late_offer.get('detail', {}).get('service', {}).get('Token')
        await self.wait_until(actor, observed + 121, 'r4-wait-old120-expired')
        require(time.time() - observed >= 121, 'R4_OLD120_NOT_EXPIRED')
        await self.admin_change('guide.combat.seconds', 240, 'r4-late-period240')
        require(time.time() - fire_started < 220, 'R4_LATE240_WINDOW_MISSED')
        await self.r4_rejected_guide(actor, 'r4-after121-period240', late_token)
        await self.admin_change('guide.combat.seconds', 60, 'r4-period60-again')
        await self.r4_travel(actor, 'guide-main', 'camp-road', 'backup', 'r4-current60-allowed-again')
        await self.admin_change('guide.combat.seconds', original, 'r4-original-period-restore')

    async def execute(self):
        await self.fresh()
        if self.resume_npc is not None:
            previous = {row['ordinal']: row for row in self.resume_npc['summary']['actors']}
            for ordinal, actor in self.actors.items():
                self.check(actor.initial == previous[ordinal]['final'], 'LINKED_NPC_FINAL_MATCHES_CURRENT_NATIVE_INITIAL')
            self.phases.append(dict(self.resume_npc['summary']['phases'][0],
                executed_this_process=False, linked_native_summary=self.resume_npc['path'],
                linked_native_summary_sha256=self.resume_npc['sha256']))
        for phase in PHASES:
            if phase == 'npc' and self.resume_npc is not None:
                continue
            self.live(); self.phase = phase
            started = time.monotonic()
            await getattr(self, 'phase_' + phase.replace('-', '_'))()
            self.phases.append({'id': phase, 'status': 'passed', 'seconds': round(time.monotonic() - started, 3)})
            if phase == self.args.stop_after:
                break
        for actor in self.actors.values():
            if actor.active:
                await actor.refresh('final-readback')
        owned = [row['id'] for actor in self.actors.values() if actor.view for row in inventory(actor.view)]
        self.check(len(owned) == len(set(owned)), 'GLOBAL_NATIVE_INVENTORY_UIDS_UNIQUE')


async def run(args):
    started = time.monotonic()
    require(not args.require_r4 or args.stop_after == 'r4', 'R4_PHASE_NOT_REQUESTED')
    values = native.isolated.load(args.run)
    require(values.get('purpose') == PURPOSE, 'S3_ISOLATION_REQUIRED')
    executable = args.client.absolute()
    require(executable.name in ('DevGameS3', 'DevGameS3.exe') and executable.is_file()
            and os.access(executable, os.X_OK) and not executable.is_symlink(), 'S3_NATIVE_EXECUTABLE_REQUIRED')
    require(digest(executable) == args.client_sha256, 'COHERENT_CLIENT_SHA_MISMATCH')
    args.client = executable
    population = native.read_private(native.isolated.run_path(args.run) / 'private/population.json')
    require(population.get('purpose') == PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True,
            'S3_SEEDED_POPULATION_REQUIRED')
    await asyncio.to_thread(native.owned_common_preflight, values)
    native.isolated.private_directory(OUTPUT, create=True)
    evidence = OUTPUT / (args.run + '-' + args.route_id + '-' + uuid.uuid4().hex[:12])
    native.isolated.private_directory(evidence, create=True)
    before_sources = source_hashes()
    native.write_private(evidence / 'sources-before.json', before_sources)
    route = Route(args, values, evidence, started)
    if getattr(args, 'resume_after_npc_evidence', None) is not None:
        prior_path = args.resume_after_npc_evidence.absolute()
        require(prior_path.name == 'summary.json' and prior_path.parent.parent == OUTPUT
                and prior_path.parent.name.startswith(args.run + '-' + args.route_id + '-'), 'NPC_RESUME_ARTIFACT_SCOPE')
        prior = native.read_private(prior_path)
        require(args.run == 't3-r1' and prior.get('purpose') == PURPOSE and prior.get('run_id') == values['run_id']
                and prior.get('server_id') == values['server'] and prior.get('route_id') == args.route_id
                and prior.get('client_sha256') == args.client_sha256 and args.stop_after != 'npc', 'NPC_RESUME_IDENTITY')
        require(prior.get('failure') == 'OWNER_REQUEST_REJECTED' and prior.get('failure_phase') == 'bank'
                and prior.get('failure_step') == '1:bank-quote' and prior.get('source_snapshot_unchanged') is True
                and not prior.get('cleanup_errors') and len(prior.get('phases', [])) == 1
                and prior['phases'][0].get('id') == 'npc' and prior['phases'][0].get('status') == 'passed'
                and prior.get('checks', {}).get('NPC_ROUNDTRIP_NO_PROFIT') == 1, 'NPC_RESUME_PREFIX_NOT_CONFIRMED')
        require(len(prior.get('actors', [])) == 4 and {a['ordinal'] for a in prior['actors']} == {0, 1, 2, 3}
                and all(a.get('leases_cleaned') is True and a.get('native_sessions') == 1 for a in prior['actors']), 'NPC_RESUME_CLEANUP')
        old_sources = native.read_private(prior_path.parent / 'sources-before.json')
        require(old_sources == native.read_private(prior_path.parent / 'sources-after.json')
                and old_sources.get('tools/s3/economic-route.py') == '6aabbb08673ef93f762d6ee7d3841890132d85ded7eb94f96ea96ce1a50c1d4f'
                and all(old_sources.get(name) == before_sources[name] for name in DEPENDENCIES), 'NPC_RESUME_SOURCE_DRIFT')
        operations = prior.get('operations', [])
        require(operations and operations[-1].get('label') == 'bank-quote'
                and operations[-1].get('status') == 'response_error'
                and not any(row.get('label', '').startswith('bank-transfer') for row in operations), 'NPC_RESUME_BANK_ALREADY_STARTED')
        steps = native.read_private(prior_path.parent / 'private-steps.json')
        failed = [row for row in steps if row.get('ordinal') == 1 and row.get('label') == 'bank-quote']
        require(len(failed) == 1, 'NPC_RESUME_FAILED_STEP')
        step_path = Path(failed[0]['evidence'])
        require(step_path.parent.parent == native.isolated.run_path(args.run) / 'private'
                and step_path.parent.name.startswith('native-') and re.fullmatch(r'step-[0-9]{4}\.json', step_path.name), 'NPC_RESUME_NATIVE_PATH')
        failed_sample = native.read_private(step_path)
        reply = failed_sample.get('response', {})
        require(failed_sample.get('status') == 'response_error' and reply.get('error') in TRANSIENT_BUSY
                and reply.get('server') == values['server'] and reply.get('operation') == operations[-1]['operation'], 'NPC_RESUME_NOT_EXACT_BUSY')
        route.resume_npc = {'path': str(prior_path), 'sha256': digest(prior_path), 'summary': prior}
        native.write_private(evidence / 'linked-prior-native.json', route.resume_npc)
    for ordinal in (0, 1, 2, 3):
        row = find(population.get('accounts', []), lambda value: value.get('ordinal') == ordinal, 'QA_ORDINAL_NOT_PREPARED')
        require((ordinal != 0 or row.get('world_owner') is True) and (ordinal == 0 or row.get('world_owner') is False),
                'QA_OWNER_ORDINAL_GUARD')
        account = str(uuid.UUID(row['account_id']))
        require(account == row['account_id'], 'QA_ACCOUNT_IDENTITY')
        credential = native.read_private(native.isolated.run_path(args.run) / 'private' / f'client-{ordinal:02}.json', 2048)
        require(set(credential) == {'login', 'email', 'password'}
                and re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
                and credential.get('email') == credential['login'] + '@invalid'
                and re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', '')), 'S3_CREDENTIAL_SCHEMA')
        route.actors[ordinal] = Actor(route, ordinal, row, credential)
    lock = os.open(native.isolated.run_path(args.run) / 'private/.economic-route.lock', os.O_RDWR | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    info = os.fstat(lock)
    if not (stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid()
            and stat.S_IMODE(info.st_mode) == 0o600 and info.st_nlink == 1):
        os.close(lock)
        raise RouteError('ECONOMIC_LOCK_FILE_REJECTED')
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
    except BlockingIOError:
        os.close(lock)
        raise RouteError('ECONOMIC_ROUTE_ALREADY_RUNNING') from None
    loop = asyncio.get_running_loop()
    for sig in (signal.SIGINT, signal.SIGTERM):
        loop.add_signal_handler(sig, route.interrupted.set)
    heartbeat = asyncio.create_task(route.heartbeat())
    failure = None
    cleanup = []
    try:
        # Четыре bounded процесса: новый seller1, bidders2/3 и существующая QA owner identity0.
        for ordinal in (0, 1, 2, 3):
            await route.actors[ordinal].boot()
        await route.execute()
    except Exception as error:
        failure = ('QA_ORDINAL_LEASE_ALREADY_ACTIVE' if any(actor.client and actor.client.metrics.get('existing_lease_rejected')
                   for actor in route.actors.values()) else code(error))
    finally:
        route.interrupted.set()
        heartbeat.cancel()
        await asyncio.gather(heartbeat, return_exceptions=True)
        # Только процессы/leases, созданные данным контроллером; нет reset/rollback/DB writes.
        stopped = await asyncio.gather(*(actor.stop() for actor in route.actors.values() if actor.active), return_exceptions=True)
        cleanup = [code(error) for error in stopped if isinstance(error, BaseException)]
        fcntl.flock(lock, fcntl.LOCK_UN)
        os.close(lock)
    after_sources = source_hashes()
    native.write_private(evidence / 'sources-after.json', after_sources)
    if before_sources != after_sources:
        failure = failure or 'SOURCE_SNAPSHOT_CHANGED'
    public_actors = []
    for ordinal, actor in route.actors.items():
        summary = {'ordinal': ordinal, 'commands': actor.commands, 'counts': dict(actor.counts), 'initial': actor.initial,
                   'native_sessions': len(actor.transports),
                   'leases_cleaned': all(row['metrics'].get('lease_cleanup_confirmed') is True for row in actor.transports)}
        if actor.view is not None:
            summary['final'] = {'money': money(actor.view), 'uid_hash': uid_hash(inventory(actor.view)),
                                'inventory_count': len(inventory(actor.view))}
        public_actors.append(summary)
    result = {'purpose': PURPOSE, 'profile': native.PROFILE, 'protocol': NGO_PROTOCOL, 'route_id': args.route_id,
        'run_id': values['run_id'], 'server_id': values['server'], 'headless': True,
        'client_sha256': args.client_sha256, 'elapsed_seconds': round(time.monotonic() - route.started, 3),
        'deadline_seconds': args.seconds, 'phases': route.phases, 'failure': failure, 'failure_phase': route.phase if failure else None,
        'failure_step': route.step if failure else None, 'checks': dict(route.checks), 'actors': public_actors,
        'operations': [{key: row[key] for key in ('ordinal', 'label', 'operation', 'status')}
                       for row in route.private_steps if row.get('operation')],
        'not_executed_phases': [phase for phase in PHASES if phase not in {row['id'] for row in route.phases}],
        'supported_prefix_complete': failure is None, 'full_t3_complete': False, 'gaps': GAPS,
        'synthetic_initial_state': True, 'intro_chain_is_fixture_not_earned': True,
        'cleanup_errors': cleanup, 'source_snapshot_unchanged': before_sources == after_sources}
    if route.resume_npc is not None:
        require(digest(Path(route.resume_npc['path'])) == route.resume_npc['sha256'], 'NPC_RESUME_PRIOR_CHANGED')
        result['continuation'] = {k: route.resume_npc[k] for k in ('path', 'sha256')}
    native.write_private(evidence / 'summary.json', result)
    native.write_private(evidence / 'private-transports.json', {str(k): actor.transports for k, actor in route.actors.items()})
    print('S3 economy: ' + ('supported prefix complete' if failure is None else 'not verified: ' + failure)
          + '; ' + str(evidence / 'summary.json'))
    return 0 if failure is None and not cleanup and all(actor['leases_cleaned'] for actor in public_actors) else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__, epilog='Только уже подготовленный isolated stand; '
        'никакого seed/reset/DB доступа. Запуск требует отдельного разрешённого native окна. '
        'Требует coherent NGO204/Format6 с kind=fire. Gather/Craft отсутствуют в helper.')
    parser.add_argument('--run', required=True, help='Имя готового S3 QA stand')
    parser.add_argument('--client', required=True, type=Path, help='Coherent native DevGameS3 executable')
    parser.add_argument('--client-sha256', required=True, help='Проверенный SHA-256 согласованного native executable')
    parser.add_argument('--route-id', required=True, help='Стабильное имя маршрута для UUID5 operation/replay; 1..48 ASCII')
    parser.add_argument('--seconds', type=int, default=1200, help='Общий бюджет включая резерв cleanup, максимум1200с')
    parser.add_argument('--stop-after', choices=PHASES, default='r4', help='Выполнить только связный префикс маршрута')
    parser.add_argument('--require-r4', action='store_true', help='Не допускать префикс, обрывающийся до R4')
    parser.add_argument('--resume-after-npc-evidence', type=Path, help='Только подтверждённый NPC prefix и первый bank-quote exact Busy; ни одна выполненная торговая операция не повторяется')
    args = parser.parse_args()
    if not 90 <= args.seconds <= 1200 or not re.fullmatch(r'[a-zA-Z0-9_-]{1,48}', args.route_id):
        parser.error('--seconds:90..1200; --route-id:1..48 ASCII letters/digits/_/-')
    if not re.fullmatch(r'[0-9a-f]{64}', args.client_sha256):
        parser.error('--client-sha256:64 lowercase hex')
    args.headless, args.probe_command_limit, args.probe_status_interval = True, 600, .2
    args.probe_metrics_only = False
    try:
        return asyncio.run(run(args))
    except Exception as error:
        print('S3 economy: setup rejected: ' + code(error) + '; credentials не выведены', file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
