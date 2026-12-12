#!/usr/bin/env python3
"""Только guarded запуск прежнего S3Bootstrap30; мир/сервисы/установка здесь не реализованы."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import sys

sys.dont_write_bytecode = True
ROOT = Path('/Users/vokinsilok/DevGame')
HERE = ROOT / 'work/s3-final-show-44-staged'
LAUNCHER = ROOT / 'apps/launcher/Builds/S3Bootstrap30/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher'
FROZEN = ROOT / 'work/s3-t3-integration/candidate-44-inventory-preview/FROZEN_BUILD_HASHES.json'
FROZEN_SHA = 'f913e4f6a23b5fe84a35cab83364ad7c48674cda84daedcd18ef435ffca35194'
EXECUTABLE_SHA = '636c59d233fbaced9520ca2b698dba52c2eda84697712836c08e34245d90c5b1'
MARKER_SHA = 'bf048af865f9a90317c0cc47adb445cfb9d163f5e55a55bd345518c45b013b32'
SERVER_SHA = '5c86f2fd8126291ff10bd8efe108de1647578cc2a833996100f75a12e807a1a7'
RELEASE = 's3.0.0-dev-qa-macos-r11'
STAND = 't3-visual-corpse-s3b-r1'


def need(ok, code):
    if not ok:
        raise ValueError(code)


def guard(path):
    path = Path(path)
    need(path.is_absolute() and '..' not in path.parts and not any(p.is_symlink() for p in (path, *path.parents)), 'PATH_REJECTED')
    return path


def sha(path):
    with guard(path).open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()


def load(path):
    path = guard(path)
    need(path.stat().st_size <= 4 * 1024 * 1024, 'JSON_BOUND')
    return json.loads(path.read_bytes())


def checked(ref, expected_path=None):
    need(isinstance(ref, dict) and isinstance(ref.get('path'), str) and isinstance(ref.get('sha256'), str), 'ROOT_REF_PENDING')
    p = guard(ref['path'])
    need((expected_path is None or p == expected_path) and re.fullmatch('[0-9a-f]{64}', ref['sha256']) and sha(p) == ref['sha256'], 'ROOT_REF_MISMATCH')
    return p


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--mode', choices=['install', 'play'], required=True)
    parser.add_argument('--binding', type=Path, required=True)
    parser.add_argument('--binding-sha256', required=True)
    args = parser.parse_args()
    need(args.binding.is_absolute() and args.binding.parent == HERE, 'LOCAL_ROOT_BINDING_REQUIRED')
    b = load(checked({'path': str(args.binding), 'sha256': args.binding_sha256}))
    need(b['purpose'] == 's3-owner-show-mac44-qa11' and b['execution_ready'] is True and b['Root_window_approved'] is True and b['resource_hold_released'] is True and b['phase_ready'][args.mode] is True and b['runtime_processes_currently_confirmed_by_Root'] is True, 'ROOT_WINDOW_PENDING')
    need(b['route_recipe_sha256'] == sha(Path(__file__)) and b['release_id'] == RELEASE and b['sequence'] == 11 and b['stand'] == STAND and b['actor_ordinal'] == 4, 'FIXED_ROUTE_SCOPE')
    need(b['mac_build'] == 'Mac44' and b['server_build'] == 'LinuxARM64r29' and b['server_executable_sha256'] == SERVER_SHA and b['candidate_manifest'] == {'path': str(FROZEN), 'sha256': FROZEN_SHA}, 'BUILD_SCOPE_MISMATCH')
    checked(b['candidate_manifest'], FROZEN)
    runtime = checked(b['runtime'])
    need(runtime.is_relative_to(ROOT / 'work/s3-t3-stand/stands' / STAND), 'STAND_RUNTIME_MISMATCH')
    summary = load(checked(b['package_summary'], HERE / 'prepared/package-summary.json'))
    need(summary['release_id'] == RELEASE and summary['sequence'] == 11 and summary['channel'] == 'TEST_ONLY' and summary['candidate_manifest'] == b['candidate_manifest'], 'RELEASE44_MISMATCH')
    selected_path = Path('/Users/vokinsilok/DevGame-local-s3-qa/releases/selected.json')
    selected = load(selected_path)
    need(sha(selected_path) == summary['selected_body_sha256'] and selected['release_id'] == RELEASE and selected['sequence'] == 11 and selected['payload_sha256'] == summary['payload_sha256'], 'SELECTED11_MISMATCH')
    config = HERE / 'prepared/config'
    need(sha(config / 'launcher-environment.json') == summary['environment_sha256'] and sha(config / 'dev-trust.json') == summary['trust_sha256'], 'PUBLIC_CONFIG_MISMATCH')
    expected_env = {'DEVGAME_COMMON_URL': 'http://127.0.0.1:5280', 'DEVGAME_RELEASE_TRUST': str(config / 'dev-trust.json'), 'DEVGAME_LAUNCHER_DATA_ROOT': str(HERE / 'fresh-launcher-data'), 'DOTNET_ROOT': '/Users/vokinsilok/.dotnet'}
    need(load(config / 'launcher-environment.json') == expected_env, 'FIXED_ENV_MISMATCH')
    if args.mode == 'play':
        proof = load(checked(b['installed_proof'], HERE / 'installed-proof.json'))
        need(proof['status'] == 'NORMAL_UI_INSTALL_FULL_CANDIDATE_CHILD_HASH_VERIFIED' and proof['release_id'] == RELEASE and proof['sequence'] == 11 and proof['executable_sha256'] == EXECUTABLE_SHA and proof['marker_sha256'] == MARKER_SHA and proof['installed_tree_files'] == 312 and proof['committed_ready_equal'] is True and proof['signature_public_verified'] is True and proof['full_files_modes_no_symlinks'] is True, 'INSTALLED44_PROOF_MISMATCH')
        store = HERE / 'fresh-launcher-data/installed-client'
        states = [load(store / n) for n in ('state.json', 'committed.json', 'ready.json')]
        state = states[0]
        need(states[0] == states[1] == states[2] and state['ReleaseId'] == RELEASE and state['Sequence'] == 11 and state['PayloadSha256'] == summary['payload_sha256'] and state['ArtifactSha256'] == summary['archive_sha256'] and state['ManifestSha256'] == summary['manifest_sha256'], 'COMMITTED11_MISMATCH')
        need(re.fullmatch('v-' + summary['payload_sha256'] + '-[0-9a-f]{32}', state['Version']) and not (store / 'pending.json').exists() and (store / 'initialized').read_bytes() == b'\x01', 'NORMAL_INSTALL_INCOMPLETE')
        app = guard(store / 'versions' / state['Version'] / 'tree/DevGameS1.app')
        need(proof['installed_app'] == str(app) and proof['installed_executable'] == str(app / 'Contents/MacOS/DevGameS3') and sha(app / 'Contents/MacOS/DevGameS3') == EXECUTABLE_SHA and sha(app.parent / 's3-build.json') == MARKER_SHA, 'INSTALLED44_ENTRYPOINT_MISMATCH')
    need(guard(LAUNCHER).is_file() and os.access(LAUNCHER, os.X_OK), 'EXISTING_LAUNCHER_UNAVAILABLE')
    # Credentials не читаются; launcher получает только прежние четыре публичных параметра.
    env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'UNITY_'))}
    env.update(expected_env)
    os.execve(str(LAUNCHER), [str(LAUNCHER)], env)


if __name__ == '__main__':
    try:
        main()
    except Exception as e:
        code = str(e) if isinstance(e, ValueError) and re.fullmatch('[A-Z0-9_]+', str(e)) else type(e).__name__
        print('QA11_ROUTE_REFUSED_' + code, file=sys.stderr)
        raise SystemExit(1)
