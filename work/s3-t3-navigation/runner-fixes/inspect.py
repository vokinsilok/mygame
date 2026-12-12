#!/usr/bin/env python3
"""Локальная AST/diff-проверка двух QA-маршрутов; runner'ы не импортируются."""
import ast
import difflib
import hashlib
import json
from pathlib import Path
import shutil

ROOT = Path(__file__).resolve().parents[3]
BASE = Path(__file__).resolve().parent
FILES = ('tools/s3/economic-route.py', 'tools/s3/provenance-route.py')


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')
    path.chmod(0o600)


def call_name(node):
    if isinstance(node.func, ast.Name):
        return node.func.id
    return node.func.attr if isinstance(node.func, ast.Attribute) else ''


def calls(tree, names):
    result = []
    class Visitor(ast.NodeVisitor):
        def visit_Call(self, node):
            if call_name(node) in names:
                result.append(ast.dump(node, include_attributes=False))
            self.generic_visit(node)
    Visitor().visit(tree)
    return result


def digest_nodes(nodes):
    return hashlib.sha256(json.dumps(nodes, separators=(',', ':')).encode()).hexdigest()


def constant(tree, name):
    return ast.literal_eval(next(n.value for n in tree.body if isinstance(n, ast.Assign)
                               and any(isinstance(t, ast.Name) and t.id == name for t in n.targets)))


results, changes = {}, []
for relative in FILES:
    before, after = BASE / 'before' / relative, ROOT / relative
    old, new = ast.parse(before.read_text()), ast.parse(after.read_text())
    item = {'ast_parse': 'PASS', 'before_sha256': sha(before), 'after_sha256': sha(after)}
    for label, names in (('assertions', {'require', 'check'}),
                         ('business_calls', {'request', 'paid', 'operation', 'intent', 'admin_change'})):
        a, b = calls(old, names), calls(new, names)
        if a != b:
            raise SystemExit(relative + ': ' + label + ' changed')
        item[label] = {'ordered_ast_equal': True, 'count': len(a), 'ast_sha256': digest_nodes(a)}
    a = [ast.dump(n, include_attributes=False) for n in ast.walk(old) if isinstance(n, ast.Assert)]
    b = [ast.dump(n, include_attributes=False) for n in ast.walk(new) if isinstance(n, ast.Assert)]
    if a != b:
        raise SystemExit(relative + ': Python assert changed')
    item['python_asserts_equal'] = True
    # Network gameplay commands keep identical payload/label/operation trees. Only move may differ.
    def gameplay_commands(tree):
        result = []
        for n in ast.walk(tree):
            if not isinstance(n, ast.Call) or call_name(n) != 'command' or not n.args:
                continue
            payload = n.args[0]
            if not isinstance(payload, ast.Dict):
                continue
            kind = next((v.value for k, v in zip(payload.keys, payload.values)
                         if isinstance(k, ast.Constant) and k.value == 'kind' and isinstance(v, ast.Constant)), None)
            if kind not in ('move', 'menu'):
                result.append(ast.dump(n, include_attributes=False))
        return sorted(result)
    a, b = gameplay_commands(old), gameplay_commands(new)
    if a != b:
        raise SystemExit(relative + ': non-navigation network command changed')
    item['non_navigation_network_commands'] = {'ast_equal': True, 'count': len(a), 'ast_sha256': digest_nodes(a)}
    # The CLI/budgets and stable operation namespace must remain byte-for-byte the same AST.
    for name in ('main', 'operation'):
        def methods(tree):
            return [ast.dump(n, include_attributes=False) for n in ast.walk(tree)
                    if isinstance(n, (ast.FunctionDef, ast.AsyncFunctionDef)) and n.name == name]
        if methods(old) != methods(new):
            raise SystemExit(relative + ': ' + name + ' changed')
    item['cli_budgets_and_operation_namespace_equal'] = True
    target = BASE / 'after' / relative
    target.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    shutil.copyfile(after, target)
    target.chmod(0o600)
    changes.extend(difflib.unified_diff(before.read_text().splitlines(True), after.read_text().splitlines(True),
                                       fromfile='before/' + relative, tofile='after/' + relative))
    results[relative] = item

economic = ast.parse((ROOT / FILES[0]).read_text())
expected_endpoints = {
    'SURFACE_FRONT_TRADER': ((.5, 3.25), (-1.5, 6)),
    'SURFACE_FRONT_REGISTRAR': ((.5, 3.25), (7.5, 9)),
    'SURFACE_REGISTRAR_STORAGE': ((7.5, 9), (6, 6)),
    'SURFACE_STORAGE_FRONT': ((6, 6), (.5, 3.25)),
    'SURFACE_BENCH_FRONT': ((-2.5, 6.5), (.5, 3.25)),
    'SURFACE_TRADER_BENCH': ((-1.5, 6), (-2.5, 6.5)),
    'SURFACE_SHARED_BENCH': ((-5.5, 5.5), (-2.5, 6.5)),
    'SURFACE_FRONT_AUCTION': ((.5, 3.25), (8.5, 9)),
    'SURFACE_AUCTION_GUIDE': ((11.5, 9), (8, 4)),
}
routes = {}
for name, endpoints in expected_endpoints.items():
    points = constant(economic, name)
    if (points[0], points[-1]) != endpoints:
        raise SystemExit(name + ': endpoint mismatch')
    routes[name] = {'points': len(points), 'start': points[0], 'end': points[-1]}
move = next(n for n in ast.walk(economic) if isinstance(n, ast.AsyncFunctionDef) and n.name == 'move')
if ast.literal_eval(move.args.kw_defaults[0]) != .15:
    raise SystemExit('Surface precision mismatch')

readback = ROOT / 'work/s3-t3-economy/provenance-readback'
pin_checks = []
for manifest in [readback / 'build-manifest.json', *sorted(readback.glob('before-*/source-build-manifest.json'))]:
    data = json.loads(manifest.read_text())
    overlap = sorted(set(data['sources']) & set(FILES))
    if overlap:
        raise SystemExit('Readback pins changed QA source: ' + ', '.join(overlap))
    pin_checks.append({'manifest': str(manifest.relative_to(ROOT)), 'sha256': sha(manifest),
                       'source_count': len(data['sources']), 'changed_qa_source_overlap': overlap})

scene_shas = {
    'Assets/DevGame/S2/Scenes/ZastavaSurvival.unity': '75257f5c3748f0e65d5def9be809868f886a774d3b480af787e5ebde87bec7a0',
    'Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity': '0d2eaf00cf3451bf08b81b353257f4e99d7dd9f84b798c9b1cebf586be3c7cbe',
    'Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity': '68cef0668429bd41ff4fd651ffb4347bef9ca89be71b8d69becbe32290c1ea52',
}
for relative, expected in scene_shas.items():
    if sha(ROOT / 'apps/unity/DevGame' / relative) != expected:
        raise SystemExit('Scene changed: ' + relative)

patch = BASE / 'runner.patch'
patch.write_text(''.join(changes)); patch.chmod(0o600)
output = {'status': 'PASS_STATIC_INSPECTION', 'files': results, 'route_endpoints': routes,
          'surface_tolerance': .15, 'virtual_room_tolerance': .45, 'readback_pins': pin_checks,
          'scene_sha256_unchanged': scene_shas, 'runner_imported': False, 'runtime_runs': 0,
          'db_connections': 0, 'test_suites': 0, 't3_go': False}
write(BASE / 'static-checks.json', output)
nav = ROOT / 'work/s3-t3-navigation'
dependencies = [nav / 'scene-colliders.json', nav / 'route-v3.json', nav / 'route-v4.json',
                *sorted((nav / 'plans').glob('*.json')),
                readback / 'build-manifest.json']
artifacts = [BASE / 'inspect.py', BASE / 'README.md', BASE / 'before-sha256.json',
             BASE / 'static-checks.json', patch,
             *(BASE / 'before' / name for name in FILES), *(BASE / 'after' / name for name in FILES)]
write(BASE / 'manifest.json', {
    'scope': list(FILES), 'status': 'SOURCE_READY_STATIC_ONLY',
    'active_after_sha256': {name: row['after_sha256'] for name, row in results.items()},
    'artifacts_sha256': {str(p.relative_to(ROOT)): sha(p) for p in artifacts},
    'dependencies_sha256': {str(p.relative_to(ROOT)): sha(p) for p in dependencies},
    'runtime_runs': 0, 'db_connections': 0, 'test_suites': 0,
    'product_changes': 0, 'own_processes_remaining': 0, 't3_go': False,
})
print(json.dumps({'status': output['status'], 'files': {name: row['after_sha256'] for name, row in results.items()},
                  'readback_manifests': len(pin_checks), 'runtime_runs': 0}, ensure_ascii=False))
