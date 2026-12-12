#!/usr/bin/env python3
"""Тройка64: адресное исправление границ текста после реального GUI63."""
from pathlib import Path
import hashlib
import json
import os
import plistlib
import shutil
import socket
import struct
import subprocess
import time

R = Path('/Users/vokinsilok/DevGame')
C = R/'work/s3-t3-integration/candidate-65-ui-focus-reflow'
B = R/'work/s3-t3-integration/candidate-64-ui-text-bounds'
D = Path(__file__).resolve().parent
P = R/'apps/unity/DevGame'
UNITY = Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity')
SOURCE = '672b501f32f6d147688a331c053a043b69f9ef6f8652e8f183598d0c29503322'

def sha(p):
    with p.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def write(name, value):
    with (D/name).open('x') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write('\n')

def inventory(root):
    assert root.is_dir() and not root.is_symlink()
    paths = sorted(root.rglob('*'))
    assert not any(p.is_symlink() for p in paths), 'BUNDLE_SYMLINK'
    return {str(p.relative_to(root)): sha(p) for p in paths if p.is_file()}

def compiler_path(path):
    return any('BackUpThisFolder_ButDontShipItWithYourGame' in part or
               part.endswith('_BurstDebugInformation_DoNotShip') for part in path.parts)

pins = json.loads((C/'source-pins.json').read_text())
assert sha(C/'source-pins.json') == SOURCE and len(pins) == 621
assert (R/'work/maintenance/CLEANUP-20261121.json').is_file()
dependencies = json.loads((C/'offline-dependency-pins-after.json').read_text())
def verify_sources():
    drift = [p for p, h in {**pins, **dependencies}.items() if not (R/p).is_file() or sha(R/p) != h]
    assert not drift, ('SOURCE_OR_DEPENDENCY_DRIFT', drift)

assert not (D/'FROZEN_BUILD_HASHES.json').exists(), 'ALREADY_COMPLETED'
processes = subprocess.run(['ps', '-axo', 'comm='], capture_output=True, text=True, check=True).stdout.splitlines()
assert not any(p.rstrip().endswith(('/Unity.app/Contents/MacOS/Unity', '/MacOS/DevGameS3', '/DevGameS1Server')) for p in processes), 'OTHER_GAME_OR_EDITOR'
verify_sources()
review = json.loads((C/'source-review-accepted.json').read_text())
assert review['source_review_accepted'] is True and review['promotion_sha256'] == sha(C/'promotion-source-only.json')
old = json.loads((B/'FROZEN_BUILD_HASHES.json').read_text())
old_witness = json.loads((B/'compile-witness.json').read_text())
assert old_witness['build_exit_code'] == old_witness['windows_build_exit_code'] == old_witness['linux_build_exit_code'] == 0
retained_inspection = {}
for key in ('Windows42', 'LinuxARM64r49'):
    before = old['builds'][key]['files']
    actual = inventory(Path(old['builds'][key]['path']))
    assert not (set(actual)-set(before)), 'UNEXPECTED_RETAINED_FILES '+key
    assert all(before[p] == h for p, h in actual.items()), 'RETAINED_CONTENT_DRIFT '+key
    retained_inspection[key] = {'present_files': len(actual), 'missing': sorted(set(before)-set(actual)), 'present_bytes_exact': True}
write('retained-before-recovery.json', retained_inspection)
prune = ['python3', str(R/'tools/maintenance/prune-builds.py'), '--keep-candidate', '64', '--keep-candidate', '65', '--execute']
subprocess.run(prune, check=True)
write('prune-before.json', json.loads((R/'work/maintenance/last-build-prune.json').read_text()))
(C/'FrozenBuilds').mkdir()
def preserve_metadata_and_remove(path, label):
    assert path.is_dir() and not path.is_symlink()
    assert path.resolve().is_relative_to(R)
    for item in path.rglob('*'):
        assert not item.is_symlink()
        if item.is_file() and item.suffix.lower() in ('.json', '.meta'):
            target = D/'retired-metadata'/label/item.relative_to(path)
            target.parent.mkdir(parents=True, exist_ok=True)
            assert not target.exists()
            target.write_bytes(item.read_bytes())
            assert sha(target) == sha(item)
    shutil.rmtree(path)

removed = []
def trim_compiler(root, label):
    for child in list(root.iterdir()):
        if child.is_dir() and compiler_path(Path(child.name)):
            preserve_metadata_and_remove(child, label+'-'+child.name)
            removed.append(str(child.relative_to(R)))

builds = {}
stages = []
targets = [
    ('Mac65', 'osxuniversal', 'BuildMacClient', 'macOS', 'DevGameS1.app', 'Contents/MacOS/DevGameS3', 'StandaloneOSX', 'client'),
    ('Windows43', 'win64', 'BuildWindowsClient', 'windows', '', 'DevGameS1.exe', 'StandaloneWindows64', 'client'),
    ('LinuxARM64r50', 'Linux64', 'BuildLinuxArm64Server', 'linux-arm64', '', 'DevGameS1Server', 'StandaloneLinux64', 'server')]
for key, target, method, folder, app_name, entry, marker_target, role in targets:
    verify_sources()
    log = D/(key+'-Editor.log')
    assert not log.exists()
    with socket.socket() as probe:
        probe.settimeout(1)
        assert probe.connect_ex(('127.0.0.1', 9)) == 61, 'EXPECTED_LOCAL_CONNECTION_REFUSED'
    env = os.environ.copy()
    for env_key in ('HTTP_PROXY', 'HTTPS_PROXY', 'http_proxy', 'https_proxy'):
        env[env_key] = 'http://127.0.0.1:9'
    for env_key in ('NO_PROXY', 'no_proxy'):
        env[env_key] = '127.0.0.1,localhost,::1'
    args = [str(UNITY), '-batchmode', '-nographics', '-quit', '-job-worker-count', '2',
            '-projectPath', str(P), '-buildTarget', target]
    if role == 'server':
        args += ['-standaloneBuildSubtarget', 'Server']
    args += ['-executeMethod', 'DevGame.S1.Editor.S3Builder.'+method, '-logFile', str(log)]
    began = time.monotonic()
    result = subprocess.run(args, timeout=900, capture_output=True, env=env)
    verify_sources()
    stage = {'build': key, 'exit_code': result.returncode, 'elapsed_seconds': time.monotonic()-began,
             'source_files': len(pins), 'sources_unchanged': True, 'log_sha256': sha(log), 'direct_Build_no_Prepare': True}
    write('build-'+key+'.json', stage)
    print(json.dumps(stage), flush=True)
    assert result.returncode == 0, 'BUILD_FAILED '+key
    stages.append(stage)
    active = P/'Builds/S1'/folder
    trim_compiler(active, 'active-'+key)
    marker = json.loads((active/'s3-build.json').read_text())
    src = active/app_name if app_name else active
    assert marker['network_protocol'] == 204 and marker['profile_revision'] == 's3.0.0-dev'
    assert marker['target'] == marker_target and marker['role'] == role and marker['entrypoint_sha256'] == sha(src/entry)
    dest = C/'FrozenBuilds'/key
    assert dest.parent == C/'FrozenBuilds' and not dest.is_symlink()
    if dest.exists():
        preserve_metadata_and_remove(dest, 'previous-'+key)
    if app_name:
        dest.mkdir()
        subprocess.run(['/bin/cp', '-cR', str(src), str(dest/app_name)], check=True)
        shutil.copyfile(active/'s3-build.json', dest/'s3-build.json')
        bundle = dest/app_name
    else:
        subprocess.run(['/bin/cp', '-cR', str(src), str(dest)], check=True)
        bundle = dest
    files = inventory(bundle)
    assert files == inventory(src)
    assert not any(compiler_path(Path(p)) for p in files)
    row = {'path': str(bundle), 'files': files, 'full_file_count': len(files), 'executable': entry,
           'executable_sha256': sha(bundle/entry), 'marker': marker, 'marker_sha256': sha(dest/'s3-build.json')}
    if app_name:
        with (bundle/'Contents/Info.plist').open('rb') as stream:
            info = plistlib.load(stream)
        assert info['CFBundleIdentifier'] == 'com.devgame.s3' and info['CFBundleShortVersionString'] == '3.0.0'
        header = (bundle/entry).read_bytes()[:4096]
        assert header[:4] == bytes.fromhex('cafebabe')
        count = struct.unpack_from('>I', header, 4)[0]
        assert {struct.unpack_from('>I', header, 8+i*20)[0] for i in range(count)} == {0x01000007, 0x0100000c}
        row['architectures'] = ['x86_64', 'arm64']
    if role == 'server':
        header = (bundle/entry).read_bytes()[:20]
        assert header[:4] == b'\x7fELF' and header[18:20] == bytes([183, 0])
        row.update(game_assembly='GameAssembly.so', game_assembly_sha256=sha(bundle/'GameAssembly.so'))
    builds[key] = row
    print(json.dumps({'frozen': key, 'runtime_files': len(files)}), flush=True)
verify_sources()
for name in ('source-pins.json', 'source-delta.json', 'applied.json'):
    (D/name).write_bytes((C/name).read_bytes())
write('FROZEN_BUILD_HASHES.json', {**old, 'builds': builds, 'runtime_only': True, 'source_flat_pins_sha256': SOURCE,
    'previous_compile_manifest': {'path': str(B/'FROZEN_BUILD_HASHES.json'), 'sha256': sha(B/'FROZEN_BUILD_HASHES.json')}})
write('compile-witness.json', {**{k:v for k,v in old_witness.items() if k!='all_three_recompiled_from_same_619_sources'}, 'full_bundle_files': len(builds['Mac65']['files']),
    'build_manifest_sha256': sha(D/'FROZEN_BUILD_HASHES.json'), 'recovery_stages': stages,
    'source_flat_pins_sha256': SOURCE, 'mac_build': 'Mac65', 'server_build': 'LinuxARM64r50', 'source_files': 621,
    'all_three_recompiled_from_same_621_sources': True,
    'compiler_output_directories_removed': removed, 'native_runtime_verified': False})
subprocess.run(['python3', str(R/'tools/maintenance/prune-builds.py'), '--keep-candidate', '65', '--execute'], check=True)
write('prune-after.json', json.loads((R/'work/maintenance/last-build-prune.json').read_text()))
print(json.dumps({'status': 'ALL_THREE_65_UI_FOCUS_REFLOW_RUNTIME_ONLY_FROZEN',
    'source': SOURCE, 'freeze': sha(D/'FROZEN_BUILD_HASHES.json'),
    'witness': sha(D/'compile-witness.json'), 'counts': {k: len(v['files']) for k, v in builds.items()}}, ensure_ascii=False), flush=True)
