#!/usr/bin/env python3
"""Read-only artifact gate. Prints client path, or world-log path with --runtime. Never starts services."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import sys
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
PHASES = {'t3-load-meshy-smoke1', 't3-load-meshy-r1', 't3-soak-meshy-r1'}
PINS = {
    'tools/s3/load-clients.py': '281e6a43f574f86c1858b0d34aa244953df403d71f17b140a7d5926076851592',
    'tools/s3/isolated-world.py': '308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3',
    'tools/s3/run-isolated.py': 'e1842fac5c35bab34439642e16c885adedc6d6b6137fa74ad0cfa37b76508b8b',
    'tools/s3/load-metrics.py': '8183b81d9d292894eeead9702c1dbc00eca2c15e1c556119580b3c2701ed8271',
    'apps/unity/DevGame/Assets/DevGame/S1/Server/S2RuntimeMetricsServer.cs': '3f646ac56e18b23921e56a86207c4b037089cab95d0795d1455267e822af5283',
    'work/s3-t3-load/load-sites-s3b-r1.json': 'cbac2c1debabfa27c87c72cb8f687f463111e75f8f9766f9f8acce4b8bd59cf4',
    'work/s3-t3-navigation/scene-colliders-south.json': 'ee664241e5bd225bbfcf7e3c01de3409dbcb2356f428758326d428371f7feed9',
    'work/s3-t3-metrics-prep/dockerstats-observer-controllerfix.py': 'cf919d8bb604c21f2d0af94467c558e3cb8d662c57e4f5036b87f26c8c4a6ba1',
}


def need(ok, code):
    if not ok: raise ValueError(code)


def digest(path):
    path = Path(path).absolute()
    need(not any(p.is_symlink() for p in (path, *path.parents)), 'SYMLINK')
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def read_ref(ref):
    path = Path(ref['path'])
    need(path.is_absolute() and re.fullmatch(r'[0-9a-f]{64}', ref['sha256']) and digest(path) == ref['sha256'], 'EXPLICIT_ARTIFACT_PIN')
    return json.loads(path.read_text())


def inventory(build, path=None):
    tree = Path(build['path']) if path is None else path
    need(tree.is_absolute() and type(build['files']) is dict and len(build['files']) == build['full_file_count'], 'FULL_BUILD_SCHEMA')
    actual = {str(p.relative_to(tree)): digest(p) for p in tree.rglob('*') if p.is_file()}
    need(actual == build['files'], 'FULL_INVENTORY_DRIFT')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('binding', type=Path); p.add_argument('sha256'); p.add_argument('phase', choices=sorted(PHASES))
    p.add_argument('--runtime', type=Path); p.add_argument('--runtime-sha256')
    a = p.parse_args(); b = read_ref({'path': str(a.binding.absolute()), 'sha256': a.sha256})
    need(b.get('execution_ready') is True and b.get('final_candidate_accepted') is True
         and b.get('client_server_pair_reviewed') is True and b.get('guard_sha256') == digest(__file__), 'FINAL_PINS_PENDING')
    need(all(digest(ROOT / name) == sha for name, sha in PINS.items()), 'TOOL_LAYOUT_OBSERVER_DRIFT')
    sources = read_ref(b['source_manifest'])
    need(type(sources) is dict and sources and all(not Path(k).is_absolute() and '..' not in Path(k).parts for k in sources), 'FLAT_SOURCE_MAP')
    need(all(digest(ROOT / name) == sha for name, sha in sources.items()), 'FULL_SOURCE_DRIFT')
    cm, sm = read_ref(b['client_manifest']), read_ref(b['server_manifest'])
    need(all(m['profile'] == 's3.0.0-dev' and m['ngo'] == 204 and m['character_format'] == 6 and m['corpse_format'] == 3 for m in (cm, sm)), 'PROFILE')
    need(cm['source_flat_pins_sha256'] == sm['source_flat_pins_sha256'] == b['source_manifest']['sha256'] and b['client_build_key'] in ('Mac29', 'Mac30')
         and b['server_build_key'] in ('LinuxARM64r14', 'LinuxARM64r15'), 'EXPLICIT_FINAL_BUILD_SELECTION')
    layout = json.loads((ROOT / 'work/s3-t3-load/load-sites-s3b-r1.json').read_text())
    scene = 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'
    names = ('Assets/DevGame/S2/Scenes/ZastavaSurvival.unity', 'Assets/DevGame/S3/Scenes/ZastavaRoleplay.unity',
             'Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity', scene)
    current = {name: digest(ROOT / 'apps/unity/DevGame' / name) for name in names}
    need(layout['scene'] == scene and layout['runtime_verified'] is False
         and layout['author_sha_before'] == layout['author_sha_after'] == current
         and sources['apps/unity/DevGame/' + scene] == current[scene], 'CURRENT_S3B_EDITOR_LAYOUT_REQUIRED')
    client, server = cm['builds'][b['client_build_key']], sm['builds'][b['server_build_key']]
    inventory(client); inventory(server); inventory(server, ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64')
    exe = Path(client['path']) / client['executable']
    need(digest(exe) == client['executable_sha256'] and client['marker']['role'] == 'client'
         and client['marker']['target'] == 'StandaloneOSX' and digest(Path(client['path']).parent / 's3-build.json') == client['marker_sha256'], 'CLIENT_MARKER_EXE')
    need(server['game_assembly_sha256'] == b['game_assembly_sha256']
         and digest(ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64' / server['game_assembly']) == b['game_assembly_sha256'], 'SERVER_ASSEMBLY')
    if a.runtime is None:
        print(exe); return
    need(a.runtime_sha256 is not None, 'EXPLICIT_RUNTIME_SHA')
    r = read_ref({'path': str(a.runtime.absolute()), 'sha256': a.runtime_sha256})
    info = a.runtime.stat()
    need(stat.S_IMODE(info.st_mode) == 0o600 and info.st_uid == os.getuid() and info.st_nlink == 1, 'PRIVATE_RUNTIME')
    need(a.runtime.absolute().parent == ROOT / 'work/s3-t3-stand/stands' / a.phase and r['run'] == a.phase
         and re.fullmatch(r'[0-9a-f]{32}', r['run_id']) and str(uuid.UUID(r['server_id'])) == r['server_id'], 'EXACT_PHASE_RUNTIME_NOT_CLINICAL')
    need(r['profile'] == 's3.0.0-dev' and r['protocol_revision'] == 204 and not any(k.startswith('qa_') and v for k, v in r.items()), 'DEFAULT_RUNTIME_ONLY')
    log = Path(r['world_log']); need(log.parent == ROOT / 'work/s3-t3-stand/stands' / a.phase / 'logs' and log.is_file(), 'OWNED_PHASE_WORLD_LOG')
    need(not any(p.is_symlink() for p in (log, *log.parents)) and stat.S_IMODE(log.stat().st_mode) == 0o600
         and log.stat().st_uid == os.getuid() and log.stat().st_nlink == 1, 'PRIVATE_WORLD_LOG')
    print(log)


if __name__ == '__main__':
    try: main()
    except Exception as error:
        print('LOAD_HANDOFF_REFUSED_' + (str(error) if isinstance(error, ValueError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
