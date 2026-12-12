#!/usr/bin/env python3
"""Адресные AST/pure-Python checks staged patch. Не запускает игровой код или сеть."""
import ast
import asyncio
from collections import deque
import hashlib
import json
import math
from pathlib import Path
import time
from types import SimpleNamespace

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
before = (HERE / 'before/tools/s3/load-clients.py').read_text()
after = (HERE / 'after/tools/s3/load-clients.py').read_text()
btree, atree = ast.parse(before), ast.parse(after)
checks = []


def check(name, value):
    if not value:
        raise AssertionError(name)
    checks.append(name)


def node(tree, *names):
    current = tree
    for name in names:
        current = next(row for row in current.body if getattr(row, 'name', None) == name)
    return current


def same(*names):
    return ast.dump(node(btree, *names)) == ast.dump(node(atree, *names))


for name in ('module', 'number', 'safe_error', 'RestQueue', 'world_log', 'main'):
    check('unchanged_' + name, same(name))
for name in ('observe', 'active', 'input_hz', 'near_cluster', 'in_cluster', 'sleeping_active',
             'rest_transition', 'command', 'check_inventory', 'request', 'start', 'move', 'nourish', 'rest'):
    check('unchanged_Actor_' + name, same('Actor', name))
for name in ('worker', 'sample', 'start_actor'):
    b = next(n for n in ast.walk(node(btree, 'run')) if isinstance(n, ast.AsyncFunctionDef) and n.name == name)
    a = next(n for n in ast.walk(node(atree, 'run')) if isinstance(n, ast.AsyncFunctionDef) and n.name == name)
    check('unchanged_run_' + name, ast.dump(b) == ast.dump(a))
# Старые localmove/view/nourish/bank statements остаются точными AST перед новым scheduler.
bcycle, acycle = node(btree, 'Actor', 'cycle'), node(atree, 'Actor', 'cycle')
check('cycle_before_storage_unchanged', [ast.dump(n) for n in bcycle.body[:-1]] == [ast.dump(n) for n in acycle.body[:-2]])
# Старые точные Deposit/Withdraw requests и inventory/UID/quantity guards остаются внутри roundtrip.
old_storage = bcycle.body[-1].body
roundtrip = node(atree, 'Actor', 'storage_roundtrip')
transaction = next(n for n in roundtrip.body if isinstance(n, ast.Try)).body
for n in old_storage:
    if isinstance(n, ast.Assign) and isinstance(n.value, ast.Await) and isinstance(n.value.value, ast.Call) and isinstance(n.value.value.func, ast.Attribute) and n.value.value.func.attr == 'command':
        continue
    if isinstance(n, ast.Expr):
        continue
    check('storage_statement_preserved_line_' + str(n.lineno), any(ast.dump(n) == ast.dump(a) for a in transaction))
check('straight_storage_move_removed', "x=4, z=6" not in after)
check('exact_layout_hash_guard', "values['load_sites_sha256'] != TRAFFIC_LAYOUT_SHA256" in after)
check('coverage_gate_before_measured_end', after.index("raise ValueError('STORAGE_ROLE_CYCLE_NOT_OBSERVED')") < after.index("        measured_end = time.monotonic()\n        stop.set()\n        drain_deadline"))
check('latch_not_lost_on_next_turn', 'if measured and self.storage_pending and self.service_queue.claim(self.ordinal):' in after)
check('no_async_queue_wait', not any(isinstance(n, (ast.Await, ast.AsyncFunctionDef)) for n in ast.walk(node(atree, 'ServiceQueue'))))
# Только constants/queue из AST, без импорта native/isolated и без run().
constant_names = {'TRAFFIC_PROFILE', 'TRAFFIC_LAYOUT_SHA256', 'TRAFFIC_BOUNDS_SHA256', 'STORAGE_PERIMETER_POSES', 'STORAGE_ORDINALS', 'STORAGE_EAST_APPROACH'}
parts = [n for n in atree.body if (isinstance(n, ast.Assign) and any(isinstance(t, ast.Name) and t.id in constant_names for t in n.targets)) or isinstance(n, ast.ClassDef) and n.name == 'ServiceQueue']
space = {'deque': deque}
exec(compile(ast.fix_missing_locations(ast.Module(body=parts, type_ignores=[])), '<pure-staged-queue>', 'exec'), space)
Queue = space['ServiceQueue']
q = Queue(50)
for ordinal in range(50):
    q.enqueue(ordinal)
    q.enqueue(ordinal)
check('bounded50_duplicate_enqueue_idempotent', list(q.waiting) == list(range(50)))
check('non_head_claim_nonblocking', q.claim(49) is False)
check('first_grant', q.claim(0) is True)
check('exclusive_owner', q.claim(1) is False)
q.release(0, True)
check('pending_latch_FIFO_after_earlier_turn', q.claim(1) is True)
q.release(1, False)
try:
    q.claim(2)
except ValueError as error:
    check('failed_return_fails_closed', str(error) == 'SERVICE_QUEUE_RETURN_FAILED')
else:
    check('failed_return_fails_closed', False)
# Исполняем только извлечённый storage_roundtrip с журналом команд, не fake runtime PASS.
# Проверяет control flow: возврат до release, точные бизнес-вызовы, failure latch/counters.
method_space = dict(space, time=time, number=lambda v: v, safe_error=lambda e: str(e))
exec(compile(ast.fix_missing_locations(ast.Module(body=[roundtrip], type_ignores=[])), '<pure-staged-flow>', 'exec'), method_space)


async def flow_case(fail_deposit=False):
    events = []
    q = Queue(5)
    q.enqueue(0)
    check('flow_claim_' + str(fail_deposit), q.claim(0))
    original_release = q.release
    def release(ordinal, returned):
        events.append(('release', returned))
        original_release(ordinal, returned)
    q.release = release
    actor = SimpleNamespace(ordinal=0, latest={'current_position': {'x': -7.8, 'z': -3.0}},
        row={'x': -7.5, 'z': -3.0}, initial_material='same-uid', initial_material_quantity=2,
        storage_wait_started=time.monotonic(), storage_wait_seconds=0, storage_max_wait_seconds=0,
        storage_deposits=0, storage_withdrawals=0, storage_cycles=0, storage_pending=True,
        storage_first_completed_at=None, storage_completion_times=[],
        storage_actual_returned=None, storage_failure=None, service_queue=q)
    async def command(kind, **payload):
        events.append((kind, payload))
    async def request(action, **payload):
        events.append((action, payload))
        if payload['command'] == 'DepositPersonal':
            if fail_deposit:
                raise ValueError('ADDRESSED_TEST_DEPOSIT_FAILURE')
            items = []
        else:
            items = [{'id': 'same-uid', 'quantity': 2}]
        return {'response': {'inventory': {'items': items}}}
    async def move(turn):
        events.append(('localmove', turn))
    actor.command, actor.request, actor.move = command, request, move
    try:
        await method_space['storage_roundtrip'](actor, 0)
    except ValueError as error:
        check('failure_propagates', fail_deposit and str(error) == 'ADDRESSED_TEST_DEPOSIT_FAILURE')
    else:
        check('success_not_failure', not fail_deposit)
    check('release_after_local_return_' + str(fail_deposit), events[-2:] == [('localmove', 0), ('release', True)])
    check('captured_anchor_return_' + str(fail_deposit), events[-3] == ('move', {'x': -7.8, 'z': -3.0, 'tolerance': .08, 'sprint': False}))
    check('transaction_count_' + str(fail_deposit), (actor.storage_deposits, actor.storage_withdrawals, actor.storage_cycles) == ((0, 0, 0) if fail_deposit else (1, 1, 1)))
    check('pending_latch_' + str(fail_deposit), actor.storage_pending is fail_deposit)


asyncio.run(flow_case())
asyncio.run(flow_case(True))

async def failed_return_case():
    q = Queue(5)
    q.enqueue(0)
    assert q.claim(0)
    actor = SimpleNamespace(ordinal=0, latest={'current_position': {'x': -7.5, 'z': -3.0}},
        row={'x': -7.5, 'z': -3.0}, initial_material='same-uid', initial_material_quantity=2,
        storage_wait_started=time.monotonic(), storage_wait_seconds=0, storage_max_wait_seconds=0,
        storage_deposits=0, storage_withdrawals=0, storage_cycles=0, storage_pending=True,
        storage_first_completed_at=None, storage_completion_times=[],
        storage_actual_returned=None, storage_failure=None, service_queue=q)
    async def command(kind, **payload):
        if actor.storage_withdrawals:
            raise ValueError('ADDRESSED_TEST_RETURN_FAILURE')
    async def request(action, **payload):
        return {'response': {'inventory': {'items': [] if payload['command'] == 'DepositPersonal' else [{'id': 'same-uid', 'quantity': 2}]}}}
    async def move(turn):
        raise AssertionError('local return must not be claimed')
    actor.command, actor.request, actor.move = command, request, move
    try:
        await method_space['storage_roundtrip'](actor, 0)
    except ValueError as error:
        check('return_failure_propagated', str(error) == 'ADDRESSED_TEST_RETURN_FAILURE')
    else:
        check('return_failure_propagated', False)
    check('return_failure_keeps_actual_transactions_without_completed_roundtrip',
          (actor.storage_deposits, actor.storage_withdrawals, actor.storage_cycles) == (1, 1, 0))
    check('return_failure_keeps_latch', actor.storage_pending is True and actor.storage_actual_returned is False)
    check('return_failure_closed_before_next_grant', q.failed_closed and q.return_failures == 1 and q.owner is None)

asyncio.run(failed_return_case())
report = {'status': 'SOURCE_ONLY_CHECKED', 'runtime_verified': False, 'active_changed': False,
          'checks': checks, 'checks_count': len(checks),
          'before_sha256': hashlib.sha256(before.encode()).hexdigest(),
          'after_sha256': hashlib.sha256(after.encode()).hexdigest(),
          'note': 'AST/source invariants and extracted pure scheduler control flow; no Unity/native/services/network/SQL.'}
(HERE / 'source-checks.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
print('addressed source checks', len(checks), '; runtime not verified')
