#!/usr/bin/env python3
"""P2: чистый control-flow deadline check, не игровой clock/runtime/test stand."""
import ast
from collections import deque
import json
from pathlib import Path
from types import SimpleNamespace
import asyncio

HERE = Path(__file__).resolve().parent
source = (HERE / 'after/tools/s3/load-clients.py').read_text()
tree = ast.parse(source)
actor_class = next(n for n in tree.body if isinstance(n, ast.ClassDef) and n.name == 'Actor')
method = next(n for n in actor_class.body if getattr(n, 'name', '') == 'storage_roundtrip')
run = next(n for n in tree.body if getattr(n, 'name', '') == 'run')
gate = next(n for n in ast.walk(run) if isinstance(n, ast.If) and any(
    isinstance(r, ast.Raise) and isinstance(r.exc, ast.Call) and r.exc.args
    and isinstance(r.exc.args[0], ast.Constant) and r.exc.args[0].value == 'STORAGE_ROLE_CYCLE_NOT_OBSERVED'
    for r in n.body))
parts = [n for n in tree.body if isinstance(n, ast.Assign) and any(
    isinstance(t, ast.Name) and t.id in {'STORAGE_PERIMETER_POSES', 'STORAGE_ORDINALS', 'STORAGE_EAST_APPROACH'} for t in n.targets)]
parts += [next(n for n in tree.body if isinstance(n, ast.ClassDef) and n.name == 'ServiceQueue'), method]
clock = {'now': 100.0, 'returned': False, 'completion_clock_after_return': []}
def monotonic():
    clock['completion_clock_after_return'].append(clock['returned'])
    return clock['now']
space = {'deque': deque, 'time': SimpleNamespace(monotonic=monotonic), 'number': lambda v: v, 'safe_error': lambda e: str(e)}
exec(compile(ast.fix_missing_locations(ast.Module(body=parts, type_ignores=[])), '<pure-staged-timing>', 'exec'), space)
gate_code = compile(ast.fix_missing_locations(ast.Expression(body=gate.test)), '<actual-staged-coverage-gate>', 'eval')
checks = []
def check(name, condition):
    if not condition:
        raise AssertionError(name)
    checks.append(name)

async def once(completed_at):
    clock.update(now=100.0, returned=False, completion_clock_after_return=[])
    q = space['ServiceQueue'](5)
    q.enqueue(0)
    assert q.claim(0)
    a = SimpleNamespace(ordinal=0, storage_role=True, latest={'current_position': {'x': -7.5, 'z': -3.0}},
        row={'x': -7.5, 'z': -3.0}, initial_material='same-uid', initial_material_quantity=2,
        storage_wait_started=100.0, storage_wait_seconds=0, storage_max_wait_seconds=0,
        storage_deposits=0, storage_withdrawals=0, storage_cycles=0, storage_pending=True,
        storage_first_completed_at=None, storage_completion_times=[],
        storage_actual_returned=None, storage_failure=None, service_queue=q)
    async def command(kind, **payload):
        pass
    async def request(action, **payload):
        return {'response': {'inventory': {'items': [] if payload['command'] == 'DepositPersonal' else [{'id': 'same-uid', 'quantity': 2}]}}}
    async def move(turn):
        clock['now'], clock['returned'] = completed_at, True
    a.command, a.request, a.move = command, request, move
    await space['storage_roundtrip'](a, 0)
    check('first_timestamp_after_actual_local_return_' + str(completed_at), clock['completion_clock_after_return'][-1] is True)
    check('first_timestamp_exact_' + str(completed_at), a.storage_first_completed_at == completed_at)
    check('raw_cycle_recorded_' + str(completed_at), a.storage_cycles == 1 and a.storage_completion_times == [completed_at])
    # Моделируем только Python sample latency: 600 deadline, sample вернулся в605.
    clock['now'] = 605.0
    rejected = eval(gate_code, {'actors': [a], 'measured_deadline': 600.0})
    check('late_sample_cannot_reclassify_' + str(completed_at), rejected is (completed_at > 600.0))
    within = sum(t <= 600.0 for t in a.storage_completion_times)
    after = sum(t > 600.0 for t in a.storage_completion_times)
    check('raw_late_counts_separate_' + str(completed_at), (within, after) == ((1, 0) if completed_at <= 600.0 else (0, 1)))
    return a

async def cases():
    for completed_at in (599.0, 600.0, 601.0):
        await once(completed_at)
    a = await once(599.0)
    clock.update(now=605.0, returned=False)
    a.storage_wait_started, a.storage_pending = 605.0, True
    a.service_queue.enqueue(0)
    assert a.service_queue.claim(0)
    async def later_move(turn):
        clock['now'], clock['returned'] = 610.0, True
    a.move = later_move
    await space['storage_roundtrip'](a, 1)
    check('later_raw_cycle_does_not_replace_first_timestamp', a.storage_first_completed_at == 599.0)
    check('early_first_remains_covered_after_drain', eval(gate_code, {'actors': [a], 'measured_deadline': 600.0}) is False)
    check('raw_two_cycles_include_one_after_deadline', (sum(t <= 600 for t in a.storage_completion_times), sum(t > 600 for t in a.storage_completion_times)) == (1, 1))
asyncio.run(cases())
check('fixed_deadline_derived_once', source.count('measured_deadline = measured_at + args.seconds') == 1)
check('first_timestamp_not_raw_counter_gate', 'storage_first_completed_at' in ast.unparse(gate.test) and 'storage_cycles' not in ast.unparse(gate.test))
report = {'status': 'SOURCE_ONLY_TIMING_CHECKED', 'runtime_verified': False, 'checks': checks, 'checks_count': len(checks),
    'scenario': 'fixed deadline600, return599/600/601, subsequent sample605, later drain610; extracted actual source gate',
    'no_native_game_clock_or_services_used': True}
(HERE / 'timing-checks.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
print('P2 targeted timing checks', len(checks), '; no runtime')
