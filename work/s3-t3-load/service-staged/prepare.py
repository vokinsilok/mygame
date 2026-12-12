#!/usr/bin/env python3
"""Подготовка одного staged варианта; active source не записывает."""
from pathlib import Path
import ast
import hashlib

HERE = Path(__file__).resolve().parent
BEFORE = HERE / 'before/tools/s3/load-clients.py'
EXPECTED = '0f864c17447c48a123c2272baa7971ea0aa70c6380ca41816950bc70bbfdc076'
raw = BEFORE.read_bytes()
assert hashlib.sha256(raw).hexdigest() == EXPECTED, 'preimage drift'
source = raw.decode()


def replace(old, new):
    global source
    assert source.count(old) == 1, old[:100]
    source = source.replace(old, new)


replace("PURPOSE = native.PURPOSE\n", """PURPOSE = native.PURPOSE
TRAFFIC_PROFILE = 'perimeter14-fifo-storage-v1'
TRAFFIC_LAYOUT_SHA256 = 'f52f1d7cca61c0bdcbf440fdf5d94251c75cfce3e7a240264b88f4b4520ebb09'
TRAFFIC_BOUNDS_SHA256 = 'ee664241e5bd225bbfcf7e3c01de3409dbcb2356f428758326d428371f7feed9'
STORAGE_PERIMETER_POSES = {**{i: (-7.5 + i * 1.5, -3.0) for i in range(11)},
                           21: (7.5, -1.5), 32: (7.5, 0.0), 42: (7.5, 1.5)}
STORAGE_ORDINALS = tuple(STORAGE_PERIMETER_POSES)
STORAGE_EAST_APPROACH = ((7.75, 3.25), (7.75, 5.5), (7.25, 6.0), (6.5, 7.0), (6.0, 6.0))
""")
replace('\n\nclass Actor:\n', '''

class ServiceQueue:
    """FIFO одного storage подхода; claim не ждёт, отказ возврата закрывает очередь."""
    def __init__(self, count):
        if not 1 <= count <= 50:
            raise ValueError('SERVICE_QUEUE_POPULATION_INVALID')
        self.capacity = count
        self.waiting = deque()
        self.owner = None
        self.failed_closed = False
        self.grants = self.returns = self.return_failures = self.max_pending = 0

    def enqueue(self, ordinal):
        if self.failed_closed or not 0 <= ordinal < self.capacity:
            raise ValueError('SERVICE_QUEUE_UNAVAILABLE')
        if ordinal == self.owner or ordinal in self.waiting:
            return
        if len(self.waiting) + (self.owner is not None) >= self.capacity:
            raise ValueError('SERVICE_QUEUE_CAPACITY_EXCEEDED')
        self.waiting.append(ordinal)
        self.max_pending = max(self.max_pending, len(self.waiting))

    def claim(self, ordinal):
        if self.failed_closed:
            raise ValueError('SERVICE_QUEUE_RETURN_FAILED')
        if self.owner is not None or not self.waiting or self.waiting[0] != ordinal:
            return False
        self.owner = self.waiting.popleft()
        self.grants += 1
        return True

    def release(self, ordinal, returned):
        if self.owner != ordinal:
            raise ValueError('SERVICE_QUEUE_OWNER_MISMATCH')
        if returned:
            self.returns += 1
        else:
            self.return_failures += 1
            self.failed_closed = True
        self.owner = None

    def summary(self):
        return {'capacity': self.capacity, 'concurrent_service_limit': 1,
                'pending_ordinals': list(self.waiting), 'owner_ordinal': self.owner,
                'failed_closed': self.failed_closed, 'grants': self.grants,
                'actual_returns': self.returns, 'return_failures': self.return_failures,
                'maximum_queued': self.max_pending}


class Actor:
''')
replace('def __init__(self, args, values, row, credential, evidence, namespace, rest_queue):',
        'def __init__(self, args, values, row, credential, evidence, namespace, rest_queue, service_queue):')
replace('        self.sleep_events = deque(maxlen=32)\n', '''        self.sleep_events = deque(maxlen=32)
        self.service_queue = service_queue
        self.storage_role = self.ordinal in STORAGE_ORDINALS
        self.storage_pending = False
        self.storage_phase = 'idle'
        self.storage_wait_started = None
        self.storage_wait_seconds = self.storage_max_wait_seconds = 0
        self.storage_deposits = self.storage_withdrawals = self.storage_cycles = 0
        self.storage_actual_returned = None
        self.storage_failure = None
''')
old = """        if measured and turn % 16 == self.ordinal % 16 and self.initial_material:
            item = self.initial_material
            await self.command('move', x=4, z=6, tolerance=.5, sprint=False)
            deposited = await self.request('storage', command='DepositPersonal', point='storage-main', item=item)
            inventory = deposited.get('response', {}).get('inventory', {}).get('items')
            if not isinstance(inventory, list):
                raise ValueError('AUTHORITATIVE_INVENTORY_NOT_OBSERVED')
            if any(row['id'] == item for row in inventory):
                raise ValueError('MATERIAL_DEPOSIT_NOT_OBSERVED')
            withdrawn = await self.request('storage', command='WithdrawPersonal', point='storage-main', item=item)
            inventory = withdrawn.get('response', {}).get('inventory', {}).get('items')
            if not isinstance(inventory, list):
                raise ValueError('AUTHORITATIVE_INVENTORY_NOT_OBSERVED')
            if not any(row['id'] == item and row.get('quantity') == self.initial_material_quantity for row in inventory):
                raise ValueError('MATERIAL_WITHDRAW_NOT_OBSERVED')
            await self.move(turn)
"""
replace(old, '''        if (measured and self.storage_role and turn % 16 == self.ordinal % 16
                and self.initial_material and not self.storage_pending):
            self.service_queue.enqueue(self.ordinal)
            self.storage_pending = True
            self.storage_wait_started = time.monotonic()
            self.storage_phase = 'queued'
        # Latch остаётся после trigger: очередь не блокирует localmove/view/nourish/bank выше.
        if measured and self.storage_pending and self.service_queue.claim(self.ordinal):
            await self.storage_roundtrip(turn)

    async def storage_roundtrip(self, turn):
        waited = time.monotonic() - self.storage_wait_started
        self.storage_wait_seconds += waited
        self.storage_max_wait_seconds = max(self.storage_max_wait_seconds, waited)
        self.storage_wait_started = None
        self.storage_actual_returned = False
        returned = transactions_complete = False
        reached = []
        try:
            anchor = self.latest['current_position']
            x, z = number(anchor.get('x')), number(anchor.get('z'))
            expected = STORAGE_PERIMETER_POSES.get(self.ordinal)
            if (expected != (self.row['x'], self.row['z'])
                    or abs(x - self.row['x']) > .38001 or abs(z - self.row['z']) > .08001):
                raise ValueError('SERVICE_LOCAL_ANCHOR_MISMATCH')
            reached.append((x, z))
            # Выйти наружу, затем обойти сетку. Ни один маршрут не прорезает ряды тел.
            perimeter = ((x, -4.0), (9.0, -4.0), (9.0, 3.25)) if self.ordinal < 11 else ((9.0, z), (9.0, 3.25))
            self.storage_phase = 'outbound'
            for px, pz in (*perimeter, *STORAGE_EAST_APPROACH):
                await self.command('move', x=px, z=pz, tolerance=.08, sprint=False)
                reached.append((px, pz))
            self.storage_phase = 'transacting'
            item = self.initial_material
            deposited = await self.request('storage', command='DepositPersonal', point='storage-main', item=item)
            inventory = deposited.get('response', {}).get('inventory', {}).get('items')
            if not isinstance(inventory, list):
                raise ValueError('AUTHORITATIVE_INVENTORY_NOT_OBSERVED')
            if any(row['id'] == item for row in inventory):
                raise ValueError('MATERIAL_DEPOSIT_NOT_OBSERVED')
            self.storage_deposits += 1
            withdrawn = await self.request('storage', command='WithdrawPersonal', point='storage-main', item=item)
            inventory = withdrawn.get('response', {}).get('inventory', {}).get('items')
            if not isinstance(inventory, list):
                raise ValueError('AUTHORITATIVE_INVENTORY_NOT_OBSERVED')
            if not any(row['id'] == item and row.get('quantity') == self.initial_material_quantity for row in inventory):
                raise ValueError('MATERIAL_WITHDRAW_NOT_OBSERVED')
            self.storage_withdrawals += 1
            transactions_complete = True
        except BaseException as error:
            self.storage_failure = safe_error(error)
            raise
        finally:
            try:
                self.storage_phase = 'returning'
                # При interrupted outbound сначала возвращаемся к последней достигнутой точке.
                if not reached:
                    raise ValueError('SERVICE_RETURN_ANCHOR_NOT_OBSERVED')
                for px, pz in reversed(reached):
                    await self.command('move', x=px, z=pz, tolerance=.08, sprint=False)
                await self.move(turn)
                returned = self.storage_actual_returned = True
            except BaseException as error:
                self.storage_failure = self.storage_failure or safe_error(error)
                raise
            finally:
                # Никакого следующего grant до actual return; ошибка возврата fail-closed.
                self.service_queue.release(self.ordinal, returned)
                self.storage_phase = 'idle' if returned and transactions_complete else 'failed'
            if transactions_complete:
                self.storage_cycles += 1
                self.storage_pending = False
''')
replace("                'rest_phase': self.rest_phase, 'sleep_cycles': self.sleep_cycles,", """                'storage_role': self.storage_role, 'storage_phase': self.storage_phase,
                'storage_pending': self.storage_pending, 'storage_actual_returned': self.storage_actual_returned,
                'storage_deposits': self.storage_deposits, 'storage_withdrawals': self.storage_withdrawals,
                'storage_cycles': self.storage_cycles, 'storage_failure': self.storage_failure,
                'storage_queue_wait_seconds': round(self.storage_wait_seconds +
                    (time.monotonic() - self.storage_wait_started if self.storage_wait_started is not None else 0), 3),
                'storage_queue_max_wait_seconds': round(max(self.storage_max_wait_seconds,
                    time.monotonic() - self.storage_wait_started if self.storage_wait_started is not None else 0), 3),
                'rest_phase': self.rest_phase, 'sleep_cycles': self.sleep_cycles,""")
replace("    layout, _ = native.isolated.load_sites_report(private / 'load-sites.json', values['load_sites_sha256'])", """    if values['load_sites_sha256'] != TRAFFIC_LAYOUT_SHA256:
        raise ValueError('TRAFFIC_PROFILE_LAYOUT_MISMATCH')
    layout, _ = native.isolated.load_sites_report(private / 'load-sites.json', values['load_sites_sha256'])""")
replace("    rest_queue = RestQueue(args.count)\n    actors = [Actor(args, values, row, row.pop('credential'), evidence, namespace, rest_queue) for row in population(args, values)]", """    rest_queue = RestQueue(args.count)
    service_queue = ServiceQueue(args.count)
    actors = [Actor(args, values, row, row.pop('credential'), evidence, namespace, rest_queue, service_queue)
              for row in population(args, values)]""")
replace("            'local_move': {'axis': 'x', 'amplitude': .3, 'tolerance': .08, 'z_constant': True},", """            'local_move': {'axis': 'x', 'amplitude': .3, 'tolerance': .08, 'z_constant': True},
            'traffic_profile': {'name': TRAFFIC_PROFILE, 'kind': 'predeclared-mixed-perimeter-traffic',
                'layout_sha256': TRAFFIC_LAYOUT_SHA256, 'static_bounds_sha256': TRAFFIC_BOUNDS_SHA256,
                'configured_storage_ordinals': list(STORAGE_ORDINALS),
                'applicable_storage_ordinals': [a.ordinal for a in actors if a.storage_role],
                'actual_completed_storage_ordinals': [a.ordinal for a in actors if a.storage_cycles > 0],
                'actual_storage_deposits': sum(a.storage_deposits for a in actors),
                'actual_storage_withdrawals': sum(a.storage_withdrawals for a in actors),
                'actual_storage_roundtrips': sum(a.storage_cycles for a in actors),
                'all_applicable_storage_roles_completed': all(a.storage_cycles > 0 for a in actors if a.storage_role),
                'storage_population_scope': '14_of_50_perimeter_roles; all_5_in_smoke5',
                'all_50_storage_claimed': False, 'ordinary_cycle_roles': 'all_requested_actors',
                'queued_policy': 'continue_ordinary_cycle; FIFO_latch; grant1_until_actual_return',
                'new_transit_preverified_in_runtime': False, 'transit_preparation': 'static_only',
                'queue': service_queue.summary()},""")
replace("        measured_end = time.monotonic()\n        stop.set()\n        drain_deadline = time.monotonic() + 120", """        if not all(actor.storage_cycles > 0 for actor in actors if actor.storage_role):
            raise ValueError('STORAGE_ROLE_CYCLE_NOT_OBSERVED')
        measured_end = time.monotonic()
        stop.set()
        drain_deadline = time.monotonic() + 120""")
replace("        self.storage_deposits = self.storage_withdrawals = self.storage_cycles = 0", """        self.storage_deposits = self.storage_withdrawals = self.storage_cycles = 0
        self.storage_first_completed_at = None
        self.storage_completion_times = []""")
replace("            if transactions_complete:\n                self.storage_cycles += 1", """            if transactions_complete:
                # Timestamp только после подтверждённого reverse + обычного localmove выше.
                completed_at = time.monotonic()
                if self.storage_first_completed_at is None:
                    self.storage_first_completed_at = completed_at
                self.storage_completion_times.append(completed_at)
                self.storage_cycles += 1""")
replace("    def summary(self):\n        return {'ordinal':", "    def summary(self, coverage_deadline=None):\n        return {'ordinal':")
replace("                'storage_cycles': self.storage_cycles, 'storage_failure': self.storage_failure,", """                'storage_cycles': self.storage_cycles, 'storage_failure': self.storage_failure,
                'storage_first_completed_at_monotonic': self.storage_first_completed_at,
                'storage_cycles_within_deadline': sum(t <= coverage_deadline for t in self.storage_completion_times)
                    if coverage_deadline is not None else 0,
                'storage_cycles_after_deadline_or_drain': sum(t > coverage_deadline for t in self.storage_completion_times)
                    if coverage_deadline is not None else 0,""")
replace("    measured_at = None\n", "    measured_at = None\n    measured_deadline = None\n")
replace("        measured_at, measured = time.monotonic(), True", """        measured_at, measured = time.monotonic(), True
        measured_deadline = measured_at + args.seconds""")
replace("        if not all(actor.storage_cycles > 0 for actor in actors if actor.storage_role):", """        if not all(actor.storage_first_completed_at is not None
                   and actor.storage_first_completed_at <= measured_deadline
                   for actor in actors if actor.storage_role):""")
replace("                'actual_completed_storage_ordinals': [a.ordinal for a in actors if a.storage_cycles > 0],", """                'coverage_deadline_monotonic': measured_deadline,
                'coverage_started_monotonic': measured_at,
                'actual_completed_storage_ordinals': [a.ordinal for a in actors
                    if a.storage_first_completed_at is not None and measured_deadline is not None
                    and a.storage_first_completed_at <= measured_deadline],
                'actual_completed_storage_ordinals_any_time': [a.ordinal for a in actors if a.storage_cycles > 0],""")
replace("                'actual_storage_deposits': sum(a.storage_deposits for a in actors),", "                'actual_storage_deposits_raw': sum(a.storage_deposits for a in actors),")
replace("                'actual_storage_withdrawals': sum(a.storage_withdrawals for a in actors),", "                'actual_storage_withdrawals_raw': sum(a.storage_withdrawals for a in actors),")
replace("                'actual_storage_roundtrips': sum(a.storage_cycles for a in actors),", """                'actual_storage_roundtrips_raw': sum(a.storage_cycles for a in actors),
                'actual_storage_roundtrips_within_deadline': sum(t <= measured_deadline for a in actors
                    for t in a.storage_completion_times) if measured_deadline is not None else 0,
                'actual_storage_roundtrips_after_deadline_or_drain': sum(t > measured_deadline for a in actors
                    for t in a.storage_completion_times) if measured_deadline is not None else 0,""")
replace("                'all_applicable_storage_roles_completed': all(a.storage_cycles > 0 for a in actors if a.storage_role),", """                'all_applicable_storage_roles_completed': measured_deadline is not None and all(
                    a.storage_first_completed_at is not None and a.storage_first_completed_at <= measured_deadline
                    for a in actors if a.storage_role),
                'all_applicable_storage_roles_completed_any_time': all(a.storage_cycles > 0 for a in actors if a.storage_role),""")
replace("            'clients': [actor.summary() for actor in actors],", "            'clients': [actor.summary(measured_deadline) for actor in actors],")
ast.parse(source)
(HERE / 'after/tools/s3/load-clients.py').write_text(source)
print('staged after prepared; active untouched')
