#!/usr/bin/env python3
"""Фиксация source-only пакета; C# не компилируется и не исполняется."""
import ast
import difflib
import hashlib
import json
from pathlib import Path

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[1]


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(name, value):
    path = BASE / name
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')
    path.chmod(0o600)


def between(text, start, end):
    return text[text.index(start):text.index(end, text.index(start))]


files, patch = {}, []
for name, expected in json.loads((BASE / 'before-sha256.json').read_text()).items():
    before, after, active = BASE / 'before' / name, BASE / 'after' / name, ROOT / name
    if sha(before) != expected or sha(active) != expected:
        raise SystemExit('PREIMAGE_CHANGED: ' + name)
    files[name] = {'before_sha256': expected, 'after_sha256': sha(after)}
    patch.extend(difflib.unified_diff(before.read_text().splitlines(True), after.read_text().splitlines(True),
                                    fromfile='a/' + name, tofile='b/' + name))

hud = 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs'
world = 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs'
old_hud, new_hud = (BASE / 'before' / hud).read_text(), (BASE / 'after' / hud).read_text()
old_world, new_world = (BASE / 'before' / world).read_text(), (BASE / 'after' / world).read_text()
checks = {}
for label, old, new, start, end in (
    ('normal_make_wire_unchanged', old_hud, new_hud, '        Pending Make(', '        bool Send('),
    ('durable_commit_receipt_unchanged', old_world, new_world, '        async Task CommitS3Work(', '        void SendS3('),
    ('durable_prior_receipt_replay_unchanged', old_world, new_world, '                var previous=await store.LoadWorldOperationAsync(', '                var resolved=await ResolveS3Request('),
):
    a, b = between(old, start, end), between(new, start, end)
    if label == 'durable_prior_receipt_replay_unchanged':
        b = b.replace('                if(action=="show-documents"){ShowS3OwnDocuments(actor,operation,request,intent);return;}\n', '')
    if a != b:
        raise SystemExit(label + ': source differs')
    checks[label] = {'identical_source': True, 'sha256': hashlib.sha256(a.encode()).hexdigest()}
line = '                string intent=S3Hash(request.ToString(Formatting.None));'
if old_world.count(line) != 1 or new_world.count(line) != 1:
    raise SystemExit('DURABLE_FINGERPRINT_CHANGED')
checks['durable_fingerprint_line_unchanged'] = True
for name in ('freeze.py', 'apply-staged.py'):
    ast.parse((BASE / name).read_text())
checks['packet_python_ast'] = 'parsed only'
checks['csharp_compiled'] = False
checks['runtime_verified'] = False
checks['database_connections'] = 0
checks['active_writes'] = 0
checks['test_suites'] = 0
write('source-integrity.json', checks)
(BASE / 'changes.patch').write_text(''.join(patch))
(BASE / 'changes.patch').chmod(0o600)

dependencies = (
    'agents/game/AGENTS.md', 'docs/spec/11-communication-navigation.md',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Society.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Identity.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs',
    'apps/unity/DevGame/Assets/DevGame/S2/Communication/S2Communication.cs',
    'work/s3-t3-comms-isolation/staged/after/apps/unity/DevGame/Assets/DevGame/S2/Communication/S2Communication.cs',
)
readback = ROOT / 'work/s3-t3-economy/provenance-readback/build-manifest.json'
pins = json.loads(readback.read_text())['sources']
artifacts = ('README.md', 'freeze.py', 'apply-staged.py', 'before-sha256.json', 'source-integrity.json', 'changes.patch')
write('manifest.json', {
    'status': 'WRITTEN_STAGED_NOT_COMPILED_NOT_RUNTIME', 'requirements': ['COM-003', 'NAV-002'],
    'files': files,
    'artifacts_sha256': {name: sha(BASE / name) for name in artifacts},
    'dependencies_sha256': {name: sha(ROOT / name) for name in dependencies},
    'readback_source_pins_requiring_reviewed_rebuild_after_apply': sorted(set(files) & set(pins)),
    's2_communication_modified': False, 'normal_durable_intent_changed': False,
    'csharp_compiled': False, 'runtime_runs': 0, 'database_connections': 0,
    'active_writes': 0, 'own_processes_remaining': 0, 't3_go': False,
})
print(json.dumps({'status': 'STAGED_SOURCE_INTEGRITY_ONLY', 'files': len(files),
                  'manifest_sha256': sha(BASE / 'manifest.json'), 'patch_sha256': sha(BASE / 'changes.patch'),
                  'active_writes': 0, 'csharp_compiled': False}, ensure_ascii=False))
