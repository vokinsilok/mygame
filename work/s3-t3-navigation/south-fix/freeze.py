#!/usr/bin/env python3
"""Source/AST, bounded offline geometry и чтение уже выполненного root Native9 evidence."""
import ast
import difflib
import hashlib
import json
import math
from pathlib import Path
import re

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]
SUMMARY = ROOT / 'work/s3-t3-stand/stands/t3-r1/private/native-0b7c4bd507b940f99c1888a046b8faf0/summary.json'
SUMMARY_SHA = 'b172c181b02263c1b37cf0e0e879bdd4610da52adbba360cf4e69e2c8c5d2a50'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(name, value):
    p = BASE / name
    p.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    p.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n'); p.chmod(0o600)


def dump(node):
    return ast.dump(node, include_attributes=False)


def methods(tree, names):
    return [dump(n) for n in ast.walk(tree) if isinstance(n, (ast.FunctionDef, ast.AsyncFunctionDef)) and n.name in names]


def calls(tree, names):
    found = []
    class Visitor(ast.NodeVisitor):
        def visit_Call(self, n):
            name = n.func.id if isinstance(n.func, ast.Name) else n.func.attr if isinstance(n.func, ast.Attribute) else ''
            if name in names: found.append(n)
            self.generic_visit(n)
    Visitor().visit(tree)
    return found


files = {}
for name, before in json.loads((BASE / 'before-sha256.json').read_text()).items():
    old, new = BASE / 'before' / name, BASE / 'after' / name
    if sha(ROOT / name) != before or sha(old) != before: raise SystemExit('PREIMAGE_CHANGED: ' + name)
    files[name] = {'before_sha256': before, 'after_sha256': sha(new)}
    ast.parse(new.read_text())
    lines = difflib.unified_diff(old.read_text().splitlines(True), new.read_text().splitlines(True), fromfile='a/' + name, tofile='b/' + name)
    target = 'provenance.patch' if name.startswith('tools/') else 'planner.patch'
    (BASE / target).write_text(''.join(lines)); (BASE / target).chmod(0o600)
name = 'tools/s3/provenance-route.py'
old, new = (ast.parse((BASE / slot / name).read_text()) for slot in ('before', 'after'))
added_tags = {'GATHER_STAND_READBACK_SCHEMA', 'GATHER_LEGAL_STAND_PRECISION', 'GATHER_ACTUAL_NODE_IN_PRODUCTION_RANGE'}
old_checks = calls(old, {'require', 'check'})
new_checks = [n for n in calls(new, {'require', 'check'}) if not (n.args and isinstance(n.args[-1], ast.Constant) and n.args[-1].value in added_tags)]
if [dump(n) for n in old_checks] != [dump(n) for n in new_checks]: raise SystemExit('EXISTING_ASSERTION_CHANGED')
business = {'intent', 'request', 'paid', 'operation', 'submit', 'complete', 'accept'}
if [dump(n) for n in calls(old, business)] != [dump(n) for n in calls(new, business)]: raise SystemExit('BUSINESS_CALL_CHANGED')
if methods(old, {'core', 'operation', 'intent', 'main', 'run'}) != methods(new, {'core', 'operation', 'intent', 'main', 'run'}):
    raise SystemExit('CORE_OPERATION_TIMER_OR_GUARD_BODY_CHANGED')
def constant(tree, name):
    return ast.literal_eval(next(n.value for n in tree.body if isinstance(n, ast.Assign) and any(isinstance(t, ast.Name) and t.id == name for t in n.targets)))
if constant(old, 'SOURCES') != constant(new, 'SOURCES'): raise SystemExit('SERVER_SOURCE_COORDINATES_CHANGED')
checks = {'ast_parsed': True, 'old_assertions_identical_ordered': len(old_checks), 'added_navigation_assertions': 3,
          'business_call_ast_identical': len(calls(old, business)), 'core_operation_intent_main_run_bodies_identical': True,
          'server_sources_wire_index_template_quantity_unchanged': True, 'new_timeout_or_fixture_override': False}

scene_path = 'apps/unity/DevGame/Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity'
prefab_path = 'apps/unity/DevGame/Assets/DevGame/S1/Content/Generated/ZastavaPump.prefab'
scene, prefab = (ROOT / scene_path).read_text(), (ROOT / prefab_path).read_text()
if scene.count('  mutantSpawn: {fileID: 1014019176}') != 1: raise SystemExit('SCENE_MARKER_REFERENCE_DRIFT')
stripped = re.search(r'^--- !u!4 &1014019176 stripped\n(.*?)(?=^--- |\Z)', scene, re.M | re.S).group(1)
if ('m_CorrespondingSourceObject: {fileID: 7247228044231227332, guid: 4f78c75798f5a43dd9b051e057161a50, type: 3}' not in stripped
        or 'm_PrefabInstance: {fileID: 1014019172}' not in stripped): raise SystemExit('STRIPPED_MARKER_SOURCE_DRIFT')
instance = re.search(r'^--- !u!1001 &1014019172\n(.*?)(?=^--- |\Z)', scene, re.M | re.S).group(1)
if 'm_SourcePrefab: {fileID: 100100000, guid: 4f78c75798f5a43dd9b051e057161a50, type: 3}' not in instance:
    raise SystemExit('PREFAB_INSTANCE_GUID_DRIFT')
if 'm_TransformParent: {fileID: 0}' not in instance: raise SystemExit('PREFAB_SCENE_PARENT_REQUIRES_REVIEW')
entries = re.findall(r'    - target: \{fileID: (\d+), guid: [^\n]+\n      propertyPath: ([^\n]+)\n      value:([^\n]*)\n      objectReference:[^\n]*', instance)
chain, current = [], 7247228044231227332
while current:
    b = re.search(r'^--- !u!4 &' + str(current) + r'\n(.*?)(?=^--- |\Z)', prefab, re.M | re.S).group(1)
    def vector(key):
        value = re.search(r'^  ' + key + r': \{([^}]+)\}', b, re.M).group(1)
        return {k: float(v) for k, v in re.findall(r'(\w+): ([^, ]+)', value)}
    father = int(re.search(r'm_Father: \{fileID: (\d+)\}', b).group(1))
    row = {'transform': current, 'local_position': vector('m_LocalPosition'), 'rotation': vector('m_LocalRotation'), 'scale': vector('m_LocalScale'), 'father': father}
    if row['rotation'] != {'x': 0., 'y': 0., 'z': 0., 'w': 1.} or row['scale'] != {'x': 1., 'y': 1., 'z': 1.}:
        raise SystemExit('NON_IDENTITY_MARKER_CHAIN_REQUIRES_REVIEW')
    chain.append(row); current = father
ids = {str(n['transform']) for n in chain}
overrides = [{'target': int(t), 'property': p, 'value': v.strip()} for t, p, v in entries if t in ids]
if any(r['target'] != 2681514024174305913 for r in overrides): raise SystemExit('MARKER_OR_ANCHOR_OVERRIDE_REQUIRES_REVIEW')
if any(float(r['value']) != (1. if r['property'] == 'm_LocalRotation.w' else 0.) for r in overrides): raise SystemExit('NON_IDENTITY_ROOT_OVERRIDE')
spawn = {axis: sum(n['local_position'][axis] for n in chain) for axis in ('x', 'y', 'z')}
dedicated = ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs'
if 'mutantPosition = game.mutantSpawn.position;' not in dedicated.read_text(): raise SystemExit('MUTANT_INITIALIZATION_DRIFT')
write('mutant-source.json', {'kind': 'source_transform_resolution_only', 'scene': scene_path, 'scene_sha256': sha(ROOT / scene_path),
    'prefab': prefab_path, 'prefab_sha256': sha(ROOT / prefab_path), 'prefab_guid': '4f78c75798f5a43dd9b051e057161a50',
    'scene_game_reference': 1014019176, 'prefab_instance': 1014019172, 'chain': chain, 'relevant_transform_overrides': overrides,
    'world_spawn': spawn, 'initialization_source_sha256': sha(dedicated), 'aggro_range_source_metres': 18, 'trader_safe_radius_source_metres': 12,
    'current_runtime_position_checked': False, 'mutant_hp_checked': False, 'source_stock_checked': False})

if sha(SUMMARY) != SUMMARY_SHA: raise SystemExit('ROOT_NATIVE9_SUMMARY_SHA_CHANGED')
summary = json.loads(SUMMARY.read_text())
if (summary.get('ordinal') != 9 or summary.get('network_protocol') != 204 or summary.get('route_complete') is not True
        or summary.get('failure') is not None or summary['client'].get('native_exit_code') != 0 or summary['client'].get('lease_cleanup_confirmed') is not True
        or any(s.get('kind') not in ('arrival', 'menu', 'snapshot', 'move') or s.get('passed') is not True for s in summary['steps'])):
    raise SystemExit('ROOT_NATIVE9_EVIDENCE_NOT_COMPLETE')
rows = []
for p in sorted(SUMMARY.parent.glob('step-*.json')):
    value = json.loads(p.read_text())
    rows.append({'sequence': value['sequence'], 'source_sha256': sha(p), 'status': value.get('status'), 'actual_position': value.get('current_position'),
                 'blood': value.get('blood'), 'life': value.get('life'), 'accepted': value.get('network_input', {}).get('accepted'),
                 'rejected': value.get('network_input', {}).get('rejected')})
write('native9-movement-evidence.json', {'summary': str(SUMMARY.relative_to(ROOT)), 'summary_sha256': SUMMARY_SHA,
    'executed_by': 'root', 'source_agent_native_runs': 0, 'elapsed_seconds': summary['elapsed_seconds'], 'steps': rows,
    'client': summary['client'], 'gather_executed': False, 'stock_checked': False, 'mutant_hp_checked': False,
    'full_gather_craft_quest_provenance_verified': False})
paths = {k: constant(new, k) for k in ('SOUTH_FRONT_CLOTH', 'SOUTH_FRONT_METAL', 'SOUTH_CLOTH_METAL')}
selected = {
    'selected-front-cloth': (paths['SOUTH_FRONT_CLOTH'], True, 'Native9 step0005→0006'),
    'selected-cloth-metal': (paths['SOUTH_CLOTH_METAL'], True, 'Native9 step0006→0007→0008'),
    'selected-metal-front': (paths['SOUTH_FRONT_METAL'][::-1], True, 'Native9 step0008→0009→0010'),
    'selected-cloth-front': (paths['SOUTH_FRONT_CLOTH'][::-1], False, 'Reverse of native forward; not executed in that direction'),
    'selected-front-metal': (paths['SOUTH_FRONT_METAL'], False, 'Reverse of native return; not executed in that direction'),
    'selected-metal-cloth': (paths['SOUTH_CLOTH_METAL'][::-1], False, 'Metal→gate native; gate→Cloth reverse not executed'),
}
for name, (points, verified, basis) in selected.items():
    write('plans/' + name + '.json', {'kind': 'fixed_movement_goals', 'waypoints': points, 'tolerance': .15,
        'direction_native_verified': verified, 'basis': basis, 'native_summary_sha256': SUMMARY_SHA,
        'no_gather_or_rpc': True, 'perfectly_straight_trajectory_claimed': False})
for source, stand in constant(new, 'GATHER_STANDS').items():
    node = constant(new, 'SOURCES')[source]
    checks['source_' + str(source) + '_nominal_xz_node_distance'] = math.hypot(stand[0] - node['x'], stand[1] - node['z'])
    checks['source_' + str(source) + '_nominal_xz_spawn_distance'] = math.hypot(stand[0] - spawn['x'], stand[1] - spawn['z'])
checks.update(our_runtime_runs=0, apps_started=0, database_connections=0, test_suites=0, full_provenance_verified=False)
write('source-integrity.json', checks)
for name in ('freeze.py', 'apply-staged.py'): ast.parse((BASE / name).read_text())
deps = ('work/s3-t3-navigation/scene-colliders-south.json', 'tools/s3/economic-route.py',
        'apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs', scene_path, prefab_path)
south = json.loads((ROOT / deps[0]).read_text())
for relative, expected in south['author_sha_before'].items():
    if south['author_sha_after'].get(relative) != expected or sha(ROOT / 'apps/unity/DevGame' / relative) != expected:
        raise SystemExit('PROTECTED_SCENE_CHANGED: ' + relative)
artifacts = ('README.md', 'before-sha256.json', 'provenance.patch', 'planner.patch', 'freeze.py', 'apply-staged.py',
             'source-integrity.json', 'mutant-source.json', 'native9-movement-evidence.json')
write('manifest.json', {'status': 'STAGED_SOUTH_WRITTEN_NATIVE9_MOVEMENT_BASIS_ONLY', 'files': files,
    'apply_files': ['tools/s3/provenance-route.py'], 'artifacts_sha256': {name: sha(BASE / name) for name in artifacts},
    'plans_sha256': {p.name: sha(p) for p in sorted((BASE / 'plans').glob('*.json'))},
    'dependencies_sha256': {name: sha(ROOT / name) for name in deps}, 'root_native9_summary_sha256': SUMMARY_SHA,
    'active_writes': 0, 'our_native_runs': 0, 'database_connections': 0, 'test_suites': 0, 'own_processes_remaining': 0, 't3_go': False})
print(json.dumps({'status': 'SOURCE_INTEGRITY_AND_EXISTING_ROOT_EVIDENCE_ONLY', 'runtime_apply_files': 1,
    'our_native_runs': 0, 'manifest_sha256': sha(BASE / 'manifest.json'), 'provenance_patch_sha256': sha(BASE / 'provenance.patch')}, ensure_ascii=False))
