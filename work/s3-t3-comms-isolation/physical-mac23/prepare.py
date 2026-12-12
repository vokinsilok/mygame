#!/usr/bin/env python3
"""Только JSON/source/static geometry. Native, сеть, БД и модули runner не запускаются."""
import ast
import hashlib
import json
import math
from pathlib import Path

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(name, value):
    p = BASE / name
    p.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
    p.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n'); p.chmod(0o600)


runtime_source = ROOT / 'work/s3-t3-comms-isolation/runtime-source-mac23.json'
pins = json.loads(runtime_source.read_text())
if any(sha(ROOT / name) != expected for name, expected in pins['runtime_sources'].items()):
    raise SystemExit('REVIEWED_RUNTIME_SOURCE_PIN_CHANGED')
native9 = ROOT / 'work/s3-t3-stand/stands/t3-r1/private/native-0b7c4bd507b940f99c1888a046b8faf0/summary.json'
if sha(native9) != 'b172c181b02263c1b37cf0e0e879bdd4610da52adbba360cf4e69e2c8c5d2a50':
    raise SystemExit('NATIVE9_NAMESPACE_ARTIFACT_CHANGED')
run_id = json.loads(native9.read_text())['run_id']
travel = {'command': 'Travel', 'point': 'guide-backup', 'route': 'road-camp', 'destination': 'main'}
route = {'purpose': 'devgame-s3-qa-v1', 'run_id': run_id, 'route_id': 'mac23-comms-actor3-guide-return-v1', 'steps': [
    {'id': 'backup-before', 'kind': 'snapshot', 'timeout': 10, 'expect': {'life': 0, 'sleeping': False, 'money': 99400,
        'current_position.z': {'$gte': 379}, 'current_position.x': {'$gte': -3.25}}},
    {'id': 'continue', 'kind': 'arrival', 'choice': 0, 'timeout': 25, 'expect': {'life': 0, 'arrival_selection_allowed': False}},
    {'id': 'close', 'kind': 'menu', 'menu': 'close', 'timeout': 5},
    {'id': 'arrival-settle', 'kind': 'wait', 'seconds': 1, 'timeout': 3},
    {'id': 'backup-ready', 'kind': 'snapshot', 'timeout': 10, 'expect': {'avatar_ready': True, 'life': 0, 'sleeping': False,
        's3_control_blocked': False, 'money': 99400, 'current_position.z': {'$lte': 381}, 'current_position.x': {'$lte': 3.25}}},
    {'id': 'backup-guide-approach', 'kind': 'move', 'x': 6.75, 'z': 380, 'tolerance': .15, 'sprint': False, 'timeout': 25},
    {'id': 'return-quote', 'kind': 'request', 'action': 'service-quote', 'args': {'action': 'storage', 'params': travel}, 'timeout': 30,
     'expect': {'response.detail.service.Action': 'storage', 'response.detail.service.Args': travel,
        'response.detail.service.Personal': {'$gte': 1}, 'response.detail.service.Total': {'$lte': 99400},
        'response.detail.service.Treasury': 0, 'response.detail.service.UsesTreasury': False, 'response.detail.service.Token': {'$exists': True}}},
    {'id': 'return-pay', 'kind': 'request', 'action': 'storage', 'args': dict(travel, token={'$ref': 'return-quote.response.detail.service.Token'}),
     'timeout': 30, 'expect': {'response.detail.storage.Teleported': True,
        'response.detail.storage.Charged': {'$ref': 'return-quote.response.detail.service.Personal'},
        'response.detail.storage.Position.X': {'$exists': True}, 'response.detail.storage.Position.Y': {'$exists': True},
        'response.detail.storage.Position.Z': {'$exists': True}, 'response.self.money': {'$lte': 99399}}},
    {'id': 'main-nv-settle', 'kind': 'wait', 'seconds': 1, 'timeout': 3},
    {'id': 'main-lower-bounds', 'kind': 'snapshot', 'timeout': 10, 'expect': {'life': 0, 'sleeping': False,
        'arrival_selection_allowed': False, 'money': {'$ref': 'return-pay.response.self.money'},
        'current_position.x': {'$gte': -3.25}, 'current_position.z': {'$gte': 4.25}}},
    {'id': 'main-upper-bounds', 'kind': 'snapshot', 'timeout': 10, 'expect': {'life': 0, 'avatar_ready': True,
        's3_control_blocked': False, 'money': {'$ref': 'return-pay.response.self.money'},
        'current_position.x': {'$lte': 3.25}, 'current_position.z': {'$lte': 7.75}}},
    {'id': 'main-final-view', 'kind': 'request', 'action': 'view', 'args': {}, 'timeout': 20,
     'expect': {'response.self.money': {'$ref': 'return-pay.response.self.money'},
        'response.self.publicId': {'$ref': 'initial.owner_public_id'}}},
]}
physical = {
    'contacts': {'1': [[-.6, 2.75]], '3': [[0, 5.2], [.5, 3.25], [.75, 3.25]]},
    'storage': {
        'point': 'storage-main',
        '1': [[-.6, 1], [3.5, 1], [3.5, 3.25], [7.75, 3.25], [7.75, 4], [7.75, 5.5], [7.25, 6], [6.5, 6], [6, 6]],
        '3': [[.75, 1], [3.5, 1], [3.5, 3.25], [7.75, 3.25], [7.75, 4], [9.5, 5.75], [9.5, 7.75],
              [8.5, 8.75], [7.25, 8.75], [6.5, 7.75], [6.5, 7.1], [5.35, 7.18]],
    },
}
write('routes/actor3-return-main.json', route)
write('routes/com-physical-plan.json', physical)

# Ordinary resolve/expectation schema проверяется по source/AST, без импорта и fake server DTO.
gameplay = ROOT / 'tools/s3/gameplay-probe.py'
ast.parse(gameplay.read_text())
seen = {'initial'}
def references(value):
    if isinstance(value, dict):
        if set(value) == {'$ref'}: yield value['$ref']
        else:
            for child in value.values(): yield from references(child)
    elif isinstance(value, list):
        for child in value: yield from references(child)
for step in route['steps']:
    if step['id'] in seen or not .2 <= step['timeout'] <= 30: raise SystemExit('ROUTE_STEP_ID_OR_TIMEOUT')
    if any(path.split('.')[0] not in seen for path in references(step)): raise SystemExit('FORWARD_OR_UNKNOWN_ROUTE_REF')
    seen.add(step['id'])
if set(physical) != {'contacts', 'storage'}: raise SystemExit('PHYSICAL_ROOT')
for phase in physical.values():
    for ordinal in ('1', '3'):
        if len(phase[ordinal]) > 32 or any(len(p) != 2 or not all(type(v) in (int, float) and math.isfinite(v) for v in p) for p in phase[ordinal]):
            raise SystemExit('PHYSICAL_POINTS')

dump_path = ROOT / 'work/s3-t3-navigation/scene-colliders-south.json'
dump = json.loads(dump_path.read_text())
for relative, expected in dump['author_sha_before'].items():
    if dump['author_sha_after'][relative] != expected or sha(ROOT / 'apps/unity/DevGame' / relative) != expected:
        raise SystemExit('PROTECTED_SCENE_CHANGED')
radius = .53  # body.35 + skin.03 + move tolerance.15
blocks = []
for row in dump['colliders']:
    lo, hi = row['min'], row['max']
    if hi['y'] <= .35 or lo['y'] >= 2.2 or row['type'] == 'TerrainCollider' or hi['x'] - lo['x'] > 25 and hi['z'] - lo['z'] > 25:
        continue
    blocks.append((lo['x'] - radius, hi['x'] + radius, lo['z'] - radius, hi['z'] + radius, row['path']))
def segment_hits(a, b):
    found = []
    for x0, x1, z0, z1, name in blocks:
        low, high = 0., 1.
        for p, d, minimum, maximum in ((a[0], b[0] - a[0], x0, x1), (a[1], b[1] - a[1], z0, z1)):
            if abs(d) < 1e-12:
                if p < minimum or p > maximum: low, high = 1., 0.; break
            else:
                u, v = sorted(((minimum - p) / d, (maximum - p) / d)); low, high = max(low, u), min(high, v)
            if low > high: break
        if low <= high: found.append(name)
    return found
def point_segment(point, a, b):
    delta = (b[0] - a[0], b[1] - a[1]); length = delta[0] ** 2 + delta[1] ** 2
    t = max(0, min(1, ((point[0] - a[0]) * delta[0] + (point[1] - a[1]) * delta[1]) / length)) if length else 0
    return math.dist(point, (a[0] + t * delta[0], a[1] + t * delta[1]))
starts = {'contacts': {'1': [-2, 2.4], '3': [0, 6]}, 'storage': {'1': physical['contacts']['1'][-1], '3': physical['contacts']['3'][-1]}}
segments = []
for phase in ('contacts', 'storage'):
    for ordinal in ('1', '3'):
        points = [starts[phase][ordinal], *physical[phase][ordinal]]
        for a, b in zip(points, points[1:]):
            hits = segment_hits(a, b)
            if hits: raise SystemExit('STATIC_AABB_BLOCKED: ' + phase + ':' + ordinal)
            fixed = [[2, 2.4], physical['contacts']['1'][-1]] if phase == 'contacts' and ordinal == '3' else [[2, 2.4]]
            if phase == 'contacts' and ordinal == '1': fixed.append([0, 6])
            if phase == 'storage' and ordinal == '1': fixed.append(physical['contacts']['3'][-1])
            if phase == 'storage' and ordinal == '3': fixed.append(physical['storage']['1'][-1])
            gap = min(point_segment(p, a, b) for p in fixed)
            if gap <= 1.0: raise SystemExit('PLANNED_OTHER_BODY_TOO_CLOSE: ' + phase + ':' + ordinal)
            segments.append({'phase': phase, 'ordinal': int(ordinal), 'from': a, 'to': b, 'expanded_bounds_hits': [], 'minimum_other_body_center_distance': gap})
owner, outsider = physical['storage']['1'][-1], physical['storage']['3'][-1]
gap = math.dist(owner, outsider)
if gap - .3 < 1: raise SystemExit('STORAGE_FINAL_BODY_GAP_MARGIN')
geometry = {'kind': 'static_plan_only_not_native_verified', 'source_bounds_sha256': sha(dump_path), 'protected_scene_sha256': dump['author_sha_before'],
    'expanded_radius': radius, 'ignored_below_y': .35, 'ignored_above_y': 2.2, 'segments': segments,
    'backup_guide_source_distance_xz': 1.25, 'backup_leg_in_bounds_dump': False,
    'contacts_owner_to_recipient_xz': math.dist(physical['contacts']['1'][-1], physical['contacts']['3'][-1]),
    'contacts_owner_to_member2_xz': math.dist(physical['contacts']['1'][-1], [2, 2.4]),
    'contacts_recipient_to_member2_xz': math.dist(physical['contacts']['3'][-1], [2, 2.4]),
    'storage_owner_point_distance_xz': math.dist(owner, [4, 6]), 'storage_outsider_point_distance_xz': math.dist(outsider, [4, 6]),
    'storage_outsider_distance_xyz_assuming_y_difference_max_035': math.sqrt(math.dist(outsider, [4, 6]) ** 2 + .35 ** 2),
    'storage_final_body_gap_xz': gap, 'storage_final_gap_minus_two_tolerances': gap - .3,
    'current_actual_positions_checked': False, 'native_verified': False, 'return_price_queried': False}
write('geometry.json', geometry)
artifacts = ('README.md', 'prepare.py', 'routes/actor3-return-main.json', 'routes/com-physical-plan.json', 'geometry.json')
deps = ('tools/s3/gameplay-probe.py', 'tools/s3/comms-isolation-route.py', 'tools/s3/economic-route.py',
        'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Storage.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3CalendarServer.cs',
        'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ServiceOffersServer.cs', 'work/s3-t3-navigation/scene-colliders.json',
        'work/s3-t3-navigation/scene-colliders-south.json', 'work/s3-t3-comms-isolation/runtime-source-mac23.json')
ast.parse((BASE / 'prepare.py').read_text())
write('manifest.json', {'status': 'STAGED_JSON_STATIC_ONLY_NOT_RUN', 'runtime_source_mac23_sha256': sha(runtime_source),
    'runtime_source_pins_match': True, 'artifacts_sha256': {name: sha(BASE / name) for name in artifacts},
    'dependencies_sha256': {name: sha(ROOT / name) for name in deps}, 'active_writes': 0, 'native_runs': 0, 'database_queries': 0,
    'apps_started': 0, 'own_processes_remaining': 0, 't3_go': False})
print(json.dumps({'status': 'JSON_AND_STATIC_PREPARATION_ONLY', 'return_steps': len(route['steps']), 'static_segments': len(segments),
    'manifest_sha256': sha(BASE / 'manifest.json'), 'return_route_sha256': sha(BASE / 'routes/actor3-return-main.json'),
    'physical_plan_sha256': sha(BASE / 'routes/com-physical-plan.json'), 'native_runs': 0}, ensure_ascii=False))
