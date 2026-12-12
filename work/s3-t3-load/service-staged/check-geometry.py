#!/usr/bin/env python3
"""Статическая оценка perimeter14. Не Unity Physics, не доказательство transit/нагрузки."""
import ast
from collections import deque
import hashlib
import json
import math
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
layout_path = ROOT / 'work/s3-t3-load/load-sites.json'
bounds_path = ROOT / 'work/s3-t3-navigation/scene-colliders-south.json'
layout = json.loads(layout_path.read_text())
bounds = json.loads(bounds_path.read_text())
assert hashlib.sha256(layout_path.read_bytes()).hexdigest() == 'f52f1d7cca61c0bdcbf440fdf5d94251c75cfce3e7a240264b88f4b4520ebb09'
assert hashlib.sha256(bounds_path.read_bytes()).hexdigest() == 'ee664241e5bd225bbfcf7e3c01de3409dbcb2356f428758326d428371f7feed9'
assert layout['status'] == 'supported50' and len(layout['poses']) == 50
assert len(bounds['colliders']) == 200
assert layout['author_sha_before'] == layout['author_sha_after'] == bounds['author_sha_before'] == bounds['author_sha_after']
roles = list(range(11)) + [21, 32, 42]
known = [(7.75, 3.25), (7.75, 5.5), (7.25, 6), (6.5, 7), (6, 6)]
plans = []
max_radius = 0


def point_rect_distance(p, q):
    return math.hypot(max(abs(p[0] - q[0]) - .38, 0), max(abs(p[1] - q[1]) - .08, 0))


minimum_departure_ideal = math.inf
minimum_outer_ideal = math.inf
for ordinal in roles:
    pose = layout['poses'][ordinal]
    p = pose['center']; x, z = p['x'], p['z']
    assert (z == -3 and ordinal < 11) or (x == 7.5 and ordinal in (21, 32, 42))
    approach = [(x, -4), (9, -4), (9, 3.25)] if ordinal < 11 else [(9, z), (9, 3.25)]
    points = [(x, z)] + approach + [known[0]]
    overlaps = []
    for a, b in zip(points, points[1:]):
        for c in bounds['colliders']:
            lo, hi = c['min'], c['max']
            if c['path'] == p['support'] or hi['y'] <= 0 or lo['y'] >= 2:
                continue
            if (max(min(a[0], b[0]), lo['x'] - .43) <= min(max(a[0], b[0]), hi['x'] + .43)
                    and max(min(a[1], b[1]), lo['z'] - .43) <= min(max(a[1], b[1]), hi['z'] + .43)):
                overlaps.append(c['path'])
    assert not overlaps, overlaps
    for px, pz in points + known:
        max_radius = max(max_radius, math.hypot(px, pz))
    # Проверяем весь departure сегмент для extreme observed anchors в локальном envelope.
    # Движение здесь ideal straight segment; дополнительный lateral drift не объявляется проверенным.
    for dx in (-.38, .38):
        for dz in (-.08, .08):
            a = (x + dx, z + dz)
            b = (a[0], -4) if ordinal < 11 else (9, a[1])
            for t in range(101):
                f = t / 100
                sample = (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
                for other, row in enumerate(layout['poses']):
                    if other == ordinal:
                        continue
                    q = row['center']
                    minimum_departure_ideal = min(minimum_departure_ideal, point_rect_distance(sample, (q['x'], q['z'])))
    # Внешние полосы: собственный arrival tolerance учитывается отдельно, другие50local envelopes.
    outer = [(9, -4), (9, 3.25), known[0]] if ordinal < 11 else [(9, z), (9, 3.25), known[0]]
    if ordinal < 11:
        outer.insert(0, (x, -4))
    for a, b in zip(outer, outer[1:]):
        for t in range(101):
            f = t / 100
            sample = (a[0] + (b[0] - a[0]) * f, a[1] + (b[1] - a[1]) * f)
            for other, row in enumerate(layout['poses']):
                if other == ordinal:
                    continue
                q = row['center']
                minimum_outer_ideal = min(minimum_outer_ideal, point_rect_distance(sample, (q['x'], q['z'])))
    plans.append({'ordinal': ordinal, 'candidate': pose['candidate'], 'center': {'x': x, 'y': p['y'], 'z': z},
        'perimeter': approach, 'known_approach': known, 'new_perimeter_expanded_AABB_overlaps': overlaps,
        'return': 'reverse reached waypoints to captured observed local anchor; ordinary localmove before release'})
assert minimum_departure_ideal > .7
assert minimum_outer_ideal - .08 > .7
assert max_radius + .08 < 10
report = {'status': 'STATIC_ONLY_COORDINATOR_APPROVED_POLICY', 'runtime_verified': False,
    'ground_verified_new_segments': False, 'actual_editor_report_local_sites_only': True,
    'selected_storage_ordinals': roles, 'planned_storage_coverage': {'smoke5': 5, 'population50': 14, 'all50_claimed': False},
    'inputs': {str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in (layout_path, bounds_path)},
    'scene_hashes_equal': True, 'static_colliders_count': len(bounds['colliders']),
    'perimeter_expanded_AABB_overlap_count': 0,
    'motion_model': {'other_local_envelope': {'x': 'center±(.3+.08)', 'z': 'center±.08'},
        'body_diameter': .7, 'minimum_sampled_ideal_departure_center_to_other_envelope': minimum_departure_ideal,
        'ideal_departure_extra_lateral_drift_certified': False,
        'minimum_sampled_outer_center_to_other_envelope': minimum_outer_ideal,
        'outer_margin_after_own_arrival_tolerance': minimum_outer_ideal - .08 - .7,
        'maximum_nominal_cluster_radius': max_radius, 'maximum_with_arrival_tolerance': max_radius + .08,
        'not_physics_or_formal_continuous_path_proof': True},
    'inner_row_gap_problem': {'half_row_spacing': .75, 'minus_two_tolerances': .59, 'body_diameter': .7},
    'limitations': ['Ground height/slope/capsule sweep outside local certified sites not checked in Editor',
        'Actual dynamic bodies/lateral deviation and runtime collision must pass native smoke',
        'Known approach precedent used with new .08 targets; same route/new traffic is not runtime verified',
        'Source bounds cannot prove whole MeshCollider shape or actual crossing'], 'plans': plans}
(HERE / 'traffic-policy.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
print('static perimeter14: AABB overlaps0; departure ideal minimum %.3fm; outer margin %.3fm; no runtime' % (minimum_departure_ideal, minimum_outer_ideal - .08 - .7))
