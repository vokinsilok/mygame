#!/usr/bin/env python3
"""Source/AST и offline XZ-арифметика; Unity physics, modules и services не запускаются."""
import ast
import difflib
import hashlib
import json
import math
from pathlib import Path
import re

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(name, value):
    p = BASE / name
    p.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n'); p.chmod(0o600)


def method(tree, name, owner=None):
    source = next(n for n in tree.body if isinstance(n, ast.ClassDef) and n.name == owner).body if owner else tree.body
    return next(n for n in source if isinstance(n, (ast.FunctionDef, ast.AsyncFunctionDef)) and n.name == name)


def dump(node):
    return ast.dump(node, include_attributes=False)


files, patch = {}, []
before = json.loads((BASE / 'before-sha256.json').read_text())
for name, expected in before.items():
    old, new = BASE / 'before' / name, BASE / 'after' / name
    if sha(old) != expected or sha(ROOT / name) != expected:
        raise SystemExit('ACTIVE_PREIMAGE_CHANGED: ' + name)
    files[name] = {'before_sha256': expected, 'after_sha256': sha(new)}
    patch.extend(difflib.unified_diff(old.read_text().splitlines(True), new.read_text().splitlines(True), fromfile='a/' + name, tofile='b/' + name))

isolated = 'tools/s3/isolated-world.py'
load = 'tools/s3/load-clients.py'
trees = {name: [ast.parse((BASE / slot / name).read_text()) for slot in ('before', 'after')] for name in (isolated, load)}
checks = {}
for name in ('load', 'create', 'prove_common', 'read_json', 'replace_private', 'private_write', 'private_directory'):
    a, b = (method(t, name) for t in trees[isolated])
    if dump(a) != dump(b): raise SystemExit('ISOLATED_GUARD_CHANGED: ' + name)
    checks['isolated_' + name + '_unchanged'] = True
for name in ('observe', 'active', 'input_hz', 'command', 'request', 'nourish', 'rest', 'rest_transition', 'cycle', 'check_inventory'):
    a, b = (method(t, name, 'Actor') for t in trees[load])
    if dump(a) != dump(b): raise SystemExit('LOAD_BUSINESS_OR_ACTIVITY_CHANGED: ' + name)
    checks['actor_' + name + '_unchanged'] = True
for assignment in ('roles_healthy', 'cluster_healthy', 'healthy'):
    def values(tree):
        return [dump(n.value) for n in ast.walk(tree) if isinstance(n, ast.Assign)
                and any(isinstance(t, ast.Name) and t.id == assignment for t in n.targets)]
    if values(trees[load][0]) != values(trees[load][1]): raise SystemExit('HEALTH_INVARIANT_CHANGED: ' + assignment)
    checks[assignment + '_expression_unchanged'] = True
def parser_args(tree):
    return {n.args[0].value: dump(n) for n in ast.walk(method(tree, 'main'))
            if isinstance(n, ast.Call) and isinstance(n.func, ast.Attribute) and n.func.attr == 'add_argument'
            and n.args and isinstance(n.args[0], ast.Constant)}
a, b = (parser_args(t) for t in trees[load])
if any(b.get(k) != v for k, v in a.items()): raise SystemExit('EXISTING_LOAD_CLI_LIMIT_CHANGED')
checks['existing_cli_limits_unchanged'] = True
# Выполняется только определение чистой initial_position, без импорта модуля/IO/API.
baseline = []
for tree in trees[isolated]:
    node = method(tree, 'initial_position'); space = {}
    exec(compile(ast.fix_missing_locations(ast.Module(body=[node], type_ignores=[])), '<initial-position-only>', 'exec'), space)
    baseline.append([space['initial_position'](index, False) for index in range(50)])
if baseline[0] != baseline[1]: raise SystemExit('BASELINE_INITIAL_POSITIONS_CHANGED')
checks['baseline_and_calendar_50_initial_outputs_equal'] = True
checks['baseline_positions_sha256'] = hashlib.sha256(json.dumps(baseline[0], separators=(',', ':')).encode()).hexdigest()
editor = 'apps/unity/DevGame/Assets/DevGame/S1/Editor/S3NavigationDiagnostics.cs'
old, new = ((BASE / slot / editor).read_text() for slot in ('before', 'after'))
start = '        static void DumpTo('
if old[old.index(start):] != new[new.index(start):]: raise SystemExit('EXISTING_EDITOR_DUMP_CHANGED')
checks['existing_editor_dump_hash_dirty_createnew_body_unchanged'] = True
fixture = 'tests/s3/ScenarioFixture/Program.cs'
old, new = ((BASE / slot / fixture).read_text() for slot in ('before', 'after'))
report_start = new.index('    JArray? sustainPoses = null;')
report_end = new.index('    var rows = population["accounts"] as JArray;', report_start)
normalized = new[:report_start] + new[report_end:]
guard_start = normalized.index('        if (sustainSupplies)\n        {\n            var center = sustainPoses!')
guard_end = normalized.index('        var prepared = Initial(', guard_start)
normalized = normalized[:guard_start] + '        if (sustainSupplies) Require(Math.Abs(y - 1.12f) < .0001f && z >= 2 && z <= 16, "SUPPLIES_CAMP_POSITION");\n' + normalized[guard_end:]
if normalized != old: raise SystemExit('FIXTURE_CHANGED_OUTSIDE_LAYOUT_GUARDS')
checks['fixture_all_other_bodies_db_initial_supplies_and_guards_unchanged'] = True

points = [(x, z) for z in (-3, -1.5, 0, 1.5, 3) for x in (-7.5, -6, -4.5, -3, -1.5, 0, 1.5, 3, 4.5, 6, 7.5)]
spacing = min(math.hypot(x - u, z - v) for i, (x, z) in enumerate(points) for u, v in points[i + 1:])
ends = [(x + dx, z) for x, z in points for dx in (-.3, 0, .3)]
geometry = {'kind': 'offline-load-layout-arithmetic-only', 'candidate_count': len(points), 'query_points': len(ends),
            'minimum_center_spacing': spacing, 'worst_phased_gap': spacing - .6,
            'worst_gap_including_two_tolerances': spacing - .6 - .16, 'body_diameter': .7,
            'max_horizontal_cluster_radius': max(math.hypot(x, z) for x, z in ends),
            'max_horizontal_trader_radius': max(math.hypot(x, z - 6) for x, z in ends),
            'max_trader_radius_at_pose_upper_bound': max(math.sqrt(x*x + .44*.44 + (z-6)**2) for x, z in ends),
            'supported_poses': None, 'actual_y_values': None, 'editor_physics_checked': False, 'native_checked': False}
if len(points) != 55 or geometry['worst_gap_including_two_tolerances'] <= .7 or geometry['max_trader_radius_at_pose_upper_bound'] > 12 or geometry['max_horizontal_cluster_radius'] > 10:
    raise SystemExit('OFFLINE_GRID_ARITHMETIC_INVALID')
bounds_path = ROOT / 'work/s3-t3-navigation/scene-colliders-south.json'
bounds = json.loads(bounds_path.read_text())
for name, expected in bounds['author_sha_before'].items():
    if bounds['author_sha_after'].get(name) != expected or sha(ROOT / 'apps/unity/DevGame' / name) != expected:
        raise SystemExit('SOUTH_BOUND_SOURCE_SCENE_CHANGED')
geometry['source_bounds_colliders'] = len(bounds['colliders'])
geometry['source_bounds_sha256'] = sha(bounds_path)
geometry['protected_scene_sha256'] = bounds['author_sha_before']
write('offline-geometry.json', geometry)
helper = ROOT / 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs'
minimum = re.findall(r'\btolerance\s*<\s*(\d*\.?\d+)f\b', helper.read_text())
checks['current_helper_minimum_tolerance'] = float(minimum[0]) if len(minimum) == 1 else None
checks['helper_008_dependency_resolved'] = len(minimum) == 1 and 0 < float(minimum[0]) <= .08
checks.update(ast_only=True, csharp_compiled=False, editor_runs=0, native_runs=0, database_connections=0, active_writes=0, test_suites=0)
for name in ('freeze.py', 'apply-staged.py'): ast.parse((BASE / name).read_text())
write('source-integrity.json', checks)
(BASE / 'changes.patch').write_text(''.join(patch)); (BASE / 'changes.patch').chmod(0o600)
artifacts = ('README.md', 'before-sha256.json', 'freeze.py', 'apply-staged.py', 'changes.patch', 'source-integrity.json', 'offline-geometry.json')
write('manifest.json', {
    'status': 'STAGED_LAYOUT_WRITTEN_NOT_EDITOR_OR_NATIVE_VERIFIED', 'files': files,
    'artifacts_sha256': {name: sha(BASE / name) for name in artifacts},
    'dependencies_sha256': {str(bounds_path.relative_to(ROOT)): sha(bounds_path), str(helper.relative_to(ROOT)): sha(helper)},
    'unresolved': ['Actual Editor DumpLoadSites report supported50', 'QA helper minimum .05 + later coherent client build',
                   'Real storage/trader approaches and concurrency control', 'Separate controller load_sites argument handoff', 'Native5 smoke then50/load/soak'],
    'active_writes': 0, 'csharp_compiled': False, 'editor_runs': 0, 'native_runs': 0, 'database_connections': 0,
    'test_suites': 0, 'own_processes_remaining': 0, 't3_go': False,
})
print(json.dumps({'status': 'SOURCE_AND_OFFLINE_ARITHMETIC_ONLY', 'files': len(files), 'candidates': len(points),
                  'helper_008_dependency_resolved': checks['helper_008_dependency_resolved'], 'supported_poses': None,
                  'manifest_sha256': sha(BASE / 'manifest.json'), 'patch_sha256': sha(BASE / 'changes.patch'), 'active_writes': 0}, ensure_ascii=False))
