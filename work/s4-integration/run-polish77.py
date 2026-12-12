#!/usr/bin/env python3
"""Один явный Editor-шаг77 с отдельным create-only результатом и deadline."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import subprocess
import time

ROOT = Path('/Users/vokinsilok/DevGame')
PROJECT = ROOT / 'apps/unity/DevGame'
UNITY = '/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity'
parser = argparse.ArgumentParser()
parser.add_argument('phase', choices=['compile', 'apply', 'physics-capability'])
parser.add_argument("--attempt", type=int, default=1)
args = parser.parse_args()
assert 1 <= args.attempt <= 9
OUT = ROOT / ('work/s4-integration/polish77-' + args.phase + (('-r' + str(args.attempt)) if args.attempt > 1 else ''))
OUT.mkdir(exist_ok=False)
author = PROJECT / 'Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity'
scene = PROJECT / 'Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity'
sha = lambda path: hashlib.sha256(path.read_bytes()).hexdigest()
before = {'author': sha(author), 'own_scene': sha(scene)}
assert before['author'] == 'f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4'
processes = subprocess.run(['ps', '-axo', 'comm='], capture_output=True, text=True, check=True).stdout.splitlines()
assert not any(p.endswith(('/Unity.app/Contents/MacOS/Unity', '/MacOS/DevGameS4', '/DevGameS4Server')) for p in processes)
command = [UNITY, '-batchmode', '-nographics', '-quit', '-job-worker-count', '2', '-projectPath', str(PROJECT), '-logFile', str(OUT / 'Editor.log')]
if args.phase == 'apply':
    command += ['-executeMethod', 'DevGame.S4.Editor.S4WorldPolishRepair77.Apply']
elif args.phase == 'physics-capability':
    command += ['-executeMethod', 'DevGame.S4.Editor.S4EditorPhysicsCapability77.Probe']
env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'UNITY_'))}
started = time.monotonic()
with (OUT / 'console.log').open('xb') as stream:
    child = subprocess.Popen(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT)
    inhibitor = subprocess.Popen(['/usr/bin/caffeinate', '-i', '-w', str(child.pid)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    (OUT / 'OWNED.json').write_text(json.dumps({'pid': child.pid, 'args': command, 'inhibitor_pid': inhibitor.pid, 'deadline_seconds': 900}, indent=2) + '\n')
    print(json.dumps({'phase': args.phase, 'pid': child.pid, 'status': 'RUNNING'}), flush=True)
    timed_out = False
    try:
        code = child.wait(timeout=900)
    except subprocess.TimeoutExpired:
        timed_out = True
        child.terminate()
        try:
            code = child.wait(timeout=20)
        except subprocess.TimeoutExpired:
            child.kill()
            code = child.wait()
    try:
        inhibitor.wait(timeout=5)
    except subprocess.TimeoutExpired:
        inhibitor.terminate()
        inhibitor.wait(timeout=5)
after = {'author': sha(author), 'own_scene': sha(scene)}
result = {'phase': args.phase, 'exit_code': code, 'timed_out': timed_out, 'elapsed_seconds': round(time.monotonic() - started, 3), 'before': before, 'after': after, 'author_unchanged': after['author'] == before['author'], 'scene_unchanged': after['own_scene'] == before['own_scene'], 'game_pass': False}
(OUT / 'RESULT.json').write_text(json.dumps(result, indent=2) + '\n')
print(json.dumps(result), flush=True)
assert code == 0 and not timed_out and result['author_unchanged']
if args.phase == 'compile':
    assert result['scene_unchanged']
