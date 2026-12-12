#!/usr/bin/env python3
"""Только offline план по статическим Bounds; проходимость доказывает native run."""
import argparse
import heapq
import json
import math
from pathlib import Path


def coordinate(text):
    values = tuple(float(v) for v in text.split(','))
    if len(values) != 2 or not all(math.isfinite(v) for v in values):
        raise argparse.ArgumentTypeError('Ожидается x,z')
    return values


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dump', type=Path, required=True)
    parser.add_argument('--start', type=coordinate, required=True)
    parser.add_argument('--goal', type=coordinate, required=True)
    parser.add_argument('--radius', type=float, default=.65)
    parser.add_argument('--min-z', type=float, default=-5, help='Нижняя граница внутри actual dump; south uses -20')
    parser.add_argument('--out', type=Path, required=True)
    args = parser.parse_args()
    assert .35 <= args.radius <= 1 and -20 <= args.min_z <= -5 and not args.out.exists()
    data = json.loads(args.dump.read_text())
    assert data['selection']['min_z'] <= args.min_z and data['selection']['max_z'] >= 22
    blocks, ignored = [], []
    for c in data['colliders']:
        lo, hi = c['min'], c['max']
        # Плоский пол/ступени и крыши не являются стенами на уровне тела.
        reason = ('below_body' if hi['y'] <= .35 else 'above_body' if lo['y'] >= 2.2 else
                  'ground_surface_not_a_wall' if c['type'] == 'TerrainCollider' or
                  hi['x']-lo['x'] > 25 and hi['z']-lo['z'] > 25 else None)
        if reason:
            ignored.append({'path': c['path'], 'reason': reason})
        else:
            blocks.append((lo['x']-args.radius, hi['x']+args.radius,
                           lo['z']-args.radius, hi['z']+args.radius, c['path']))
    step = .25
    def grid(p): return (round(p[0]/step), round(p[1]/step))
    def world(p): return (round(p[0]*step, 3), round(p[1]*step, 3))
    def blockers(p):
        x, z = world(p)
        return [name for a,b,c,d,name in blocks if a <= x <= b and c <= z <= d]
    def free(p):
        x, z = world(p)
        return -18 <= x <= 18 and args.min_z <= z <= 22 and not blockers(p)
    start, goal = grid(args.start), grid(args.goal)
    report = {'kind': 'static_bounds_planning_only', 'native_verified': False,
              'start': args.start, 'goal': args.goal, 'grid_metres': step,
              'expanded_radius_metres': args.radius, 'standing_body_top_metres': 2.2, 'blockers': len(blocks),
              'minimum_z': args.min_z, 'ignored_below_metres': .35,
              'ignored': ignored, 'start_blocked_by': blockers(start),
              'goal_blocked_by': blockers(goal), 'waypoints': []}
    if not free(start) or not free(goal):
        report['status'] = 'endpoint_blocked'
    else:
        queue = [(0, start)]; cost = {start: 0}; previous = {}
        while queue:
            _, current = heapq.heappop(queue)
            if current == goal: break
            for dx, dz in ((1,0),(-1,0),(0,1),(0,-1),(1,1),(1,-1),(-1,1),(-1,-1)):
                nxt = current[0]+dx, current[1]+dz
                if not free(nxt) or dx and dz and (not free((current[0]+dx,current[1])) or not free((current[0],current[1]+dz))):
                    continue
                value = cost[current] + math.hypot(dx,dz)
                if value < cost.get(nxt, math.inf):
                    cost[nxt] = value; previous[nxt] = current
                    heapq.heappush(queue, (value+math.dist(nxt,goal), nxt))
        if goal not in cost:
            report['status'] = 'no_static_path'
        else:
            path = [goal]
            while path[-1] != start: path.append(previous[path[-1]])
            path.reverse()
            # Сохраняются реальные углы grid path; углы нельзя срезать через bounds.
            corners = [path[0]]
            for i in range(1,len(path)-1):
                a,b,c = path[i-1:i+2]
                if (b[0]-a[0],b[1]-a[1]) != (c[0]-b[0],c[1]-b[1]): corners.append(b)
            corners.append(path[-1])
            report.update(status='planned_only', waypoints=[world(p) for p in corners],
                          path_metres=round(cost[goal]*step,3))
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
    print(json.dumps({k:report[k] for k in ('status','start_blocked_by','goal_blocked_by','waypoints')}, ensure_ascii=False))


if __name__ == '__main__': main()
