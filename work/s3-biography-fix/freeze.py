#!/usr/bin/env python3
"""R8 source/SHA/AST packet; ни C#, ни UI/server асинхронность здесь не исполняются."""
import ast
import difflib
import hashlib
import json
from pathlib import Path

BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[1]
DOCS = ROOT / 'work/s3-documents-nav-fix/v2'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(name, value):
    p = BASE / name
    p.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n'); p.chmod(0o600)


def between(text, start, end):
    return text[text.index(start):text.index(end, text.index(start))]


if sha(DOCS / 'manifest.json') != 'd7d4f83d121d94eaa23f6a7882b1aa44eb7cd93ee817b16882390dc5e687d1bc':
    raise SystemExit('FROZEN_DOCSNAV_V2_CHANGED')
parent = json.loads((DOCS / 'manifest.json').read_text())
files, patch = {}, []
for name, record in json.loads((BASE / 'before-sha256.json').read_text()).items():
    before, after = BASE / 'before' / name, BASE / 'after' / name
    if sha(before) != record['before_sha256'] or sha(ROOT / name) != record['before_sha256']:
        raise SystemExit('R8_PREIMAGE_CHANGED: ' + name)
    if name in parent['files'] and sha(before) != parent['files'][name]['v2_after_sha256']:
        raise SystemExit('R8_DOCSNAV_PREIMAGE_MISMATCH: ' + name)
    files[name] = {'before_source': record['source'], 'before_sha256': sha(before), 'after_sha256': sha(after)}
    patch.extend(difflib.unified_diff(before.read_text().splitlines(True), after.read_text().splitlines(True), fromfile='a/' + name, tofile='b/' + name))

hud = 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs'
projection = 'apps/unity/DevGame/Assets/DevGame/S1/Server/S3ProjectionServer.cs'
s2 = 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Hud.cs'
old_hud, new_hud = (BASE / 'before' / hud).read_text(), (BASE / 'after' / hud).read_text()
checks = {}
for label, start, end in (
    ('all_request_args_and_client_context_placement_unchanged', '        public void Request(', '        Pending Make('),
    ('pending_make_wire_unchanged', '        Pending Make(', '        bool Send('),
    ('network_send_unchanged', '        bool Send(', '        public void Receive('),
):
    a, b = between(old_hud, start, end), between(new_hud, start, end)
    if a != b: raise SystemExit(label + ': source changed')
    checks[label] = {'identical_source': True, 'sha256': hashlib.sha256(a.encode()).hexdigest()}
old_projection, new_projection = (BASE / 'before' / projection).read_text(), (BASE / 'after' / projection).read_text()
added = between(new_projection, '                string profileContext=S3ClientProjectionContext(actor);', '                reply["group"]=')
if new_projection.replace(added, '', 1) != old_projection:
    raise SystemExit('PROJECTION_CHANGED_OUTSIDE_OWN_SELF_PROFILE')
checks['map_roster_nearby_contacts_and_other_projection_paths_identical'] = True
old_s2, new_s2 = (BASE / 'before' / s2).read_text(), (BASE / 'after' / s2).read_text()
call = 'p.RequestProfile(callsign,biography,appearance,skin,hair);'
if old_s2.count(call) != 1 or new_s2.count(call) != 1:
    raise SystemExit('PROFILE_RPC_CALLSITE_CHANGED')
checks['existing_profile_rpc_callsite_and_arguments_unchanged'] = True
checks['normal_durable_commit_rpc_identity_rules_and_codecs_modified'] = False
for name in ('freeze.py', 'apply-staged.py'): ast.parse((BASE / name).read_text())
checks.update(csharp_compiled=False, runtime_runs=0, database_connections=0, active_writes=0, test_suites=0)
write('source-integrity.json', checks)
(BASE / 'changes.patch').write_text(''.join(patch)); (BASE / 'changes.patch').chmod(0o600)
required = {name: row['v2_after_sha256'] for name, row in parent['files'].items() if name not in files}
for name, value in required.items():
    if sha(ROOT / name) != value: raise SystemExit('ACTIVE_DOCSNAV_DEPENDENCY_CHANGED: ' + name)
deps = ('agents/game/AGENTS.md', 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs',
        'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs', 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S2Identity.cs',
        'apps/unity/DevGame/Assets/DevGame/S1/Server/S2PersistenceServer.cs')
artifacts = ('README.md', 'before-sha256.json', 'freeze.py', 'apply-staged.py', 'source-integrity.json', 'changes.patch')
write('manifest.json', {
    'status': 'R8_WRITTEN_STAGED_NOT_COMPILED_NOT_RUNTIME', 'defect': 'R8/P1 biography overwrite before authoritative hydration',
    'docsnav_v2_manifest_sha256': sha(DOCS / 'manifest.json'), 'files': files,
    'required_docsnav_v2_runtime_sha256': required,
    'unchanged_dependency_sha256': {name: sha(ROOT / name) for name in deps},
    'artifacts_sha256': {name: sha(BASE / name) for name in artifacts},
    'nv_protocol_save_format_changed': False, 'active_writes': 0, 'csharp_compiled': False, 'runtime_runs': 0,
    'database_connections': 0, 'test_suites': 0, 'own_processes_remaining': 0, 't3_go': False,
})
print(json.dumps({'status': 'R8_SOURCE_INTEGRITY_ONLY', 'files': len(files), 'manifest_sha256': sha(BASE / 'manifest.json'),
                  'patch_sha256': sha(BASE / 'changes.patch'), 'active_writes': 0, 'csharp_compiled': False}, ensure_ascii=False))
