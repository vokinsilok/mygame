#!/usr/bin/env python3
"""Фиксация узкой v2 delta; только source/SHA/AST, без C# compile/runtime."""
import ast
import difflib
import hashlib
import json
from pathlib import Path

BASE = Path(__file__).resolve().parent
V1 = BASE.parent
ROOT = BASE.parents[2]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(name, value):
    p = BASE / name
    p.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n'); p.chmod(0o600)


def between(text, start, end):
    return text[text.index(start):text.index(end, text.index(start))]


def release(text):
    result, skip = [], False
    for line in text.splitlines(True):
        if line.strip() == '#if DEVELOPMENT_BUILD || UNITY_EDITOR':
            if skip: raise SystemExit('UNEXPECTED_NESTED_QA_GUARD')
            skip = True
        elif line.strip() == '#endif' and skip:
            skip = False
        elif not skip:
            result.append(line)
    if skip: raise SystemExit('UNTERMINATED_QA_GUARD')
    return ''.join(result)


v1 = json.loads((V1 / 'manifest.json').read_text())
if sha(V1 / 'manifest.json') != '967a899d29d707195d2d5365ab078961170ce91cfbb5a617bb105d760dcd9abf':
    raise SystemExit('FROZEN_V1_MANIFEST_CHANGED')
files, delta, combined, changed = {}, [], [], []
for name, row in v1['files'].items():
    original, before, after = BASE / 'original-before' / name, BASE / 'before' / name, BASE / 'after' / name
    if (sha(original) != row['before_sha256'] or sha(before) != row['after_sha256']
            or sha(V1 / 'before' / name) != row['before_sha256'] or sha(V1 / 'after' / name) != row['after_sha256']):
        raise SystemExit('FROZEN_V1_SOURCE_CHANGED: ' + name)
    files[name] = {'original_before_sha256': sha(original), 'v1_after_sha256': sha(before), 'v2_after_sha256': sha(after)}
    if sha(before) != sha(after): changed.append(name)
    delta.extend(difflib.unified_diff(before.read_text().splitlines(True), after.read_text().splitlines(True), fromfile='a/' + name, tofile='b/' + name))
    combined.extend(difflib.unified_diff(original.read_text().splitlines(True), after.read_text().splitlines(True), fromfile='a/' + name, tofile='b/' + name))
allowed = ['apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs']
if sorted(changed) != sorted(allowed): raise SystemExit('V2_SCOPE_CHANGED')
hud, world = allowed
old_hud, new_hud = (BASE / 'before' / hud).read_text(), (BASE / 'after' / hud).read_text()
old_world, new_world = (BASE / 'before' / world).read_text(), (BASE / 'after' / world).read_text()
checks = {}
for label, old, new, start, end in (
    ('pending_make_wire_unchanged', old_hud, new_hud, '        Pending Make(', '        bool Send('),
    ('run_request_durable_fingerprint_replay_unchanged', old_world, new_world, '        async Task RunS3Request(', '        async Task<S3Work> LockS3Work('),
    ('commit_receipt_body_unchanged', old_world, new_world, '        async Task CommitS3Work(', '        void SendS3('),
):
    a, b = between(old, start, end), between(new, start, end)
    if a != b: raise SystemExit(label + ': source differs')
    checks[label] = {'identical_source': True, 'sha256': hashlib.sha256(a.encode()).hexdigest()}
condition = 'if((string)request["server"]!=serverId||!Guid.TryParse((string)request["operation"],out var operation)||operation==Guid.Empty)'
normalized_release = release(new_world).replace(condition + '{\n                        return;\n                    }', condition + 'return;')
if normalized_release != old_world: raise SystemExit('NON_DEVELOPMENT_WORLD_SOURCE_CHANGED')
checks['release_world_source_identical_after_equivalent_silent_return_braces'] = True
for name in ('freeze.py', 'apply-staged.py'): ast.parse((BASE / name).read_text())
checks.update(frozen_v1_unchanged=True, csharp_compiled=False, runtime_runs=0, database_connections=0, active_writes=0, test_suites=0)
write('source-integrity.json', checks)
for name, lines in [('delta.patch', delta), ('combined.patch', combined)]:
    (BASE / name).write_text(''.join(lines)); (BASE / name).chmod(0o600)
artifacts = ('README.md', 'trace-contract.json', 'source-integrity.json', 'freeze.py', 'apply-staged.py', 'delta.patch', 'combined.patch')
write('manifest.json', {
    'status': 'WRITTEN_STAGED_V2_NOT_COMPILED_NOT_RUNTIME', 'v1_manifest_sha256': sha(V1 / 'manifest.json'),
    'files': files, 'delta_files': changed,
    'artifacts_sha256': {name: sha(BASE / name) for name in artifacts},
    'controller_dependencies_sha256': {name: sha(ROOT / name) for name in ('tools/s3/run-isolated.py', 'tools/s3/isolated-world.py')},
    'controller_startup_opt_in_pending': True, 'qa_sender_collector_pending': True,
    'active_writes': 0, 'csharp_compiled': False, 'runtime_runs': 0, 'database_connections': 0,
    'test_suites': 0, 'own_processes_remaining': 0, 't3_go': False,
})
print(json.dumps({'status': 'V2_SOURCE_INTEGRITY_ONLY', 'delta_files': len(changed), 'all_preimage_files': len(files),
                  'manifest_sha256': sha(BASE / 'manifest.json'), 'delta_patch_sha256': sha(BASE / 'delta.patch'),
                  'active_writes': 0, 'csharp_compiled': False}, ensure_ascii=False))
