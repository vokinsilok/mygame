#!/usr/bin/env python3
"""Последовательная сборка76; каждый фактический результат сохраняется отдельно."""
from pathlib import Path
import hashlib
import json
import os
import subprocess
import time

ROOT = Path('/Users/vokinsilok/DevGame')
OUT = ROOT / 'work/s4-integration/build76-preparation'
UNITY = Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity')
PROJECT = ROOT / 'apps/unity/DevGame'


def run(label, command, timeout):
    console = OUT / (label + '-console.log')
    assert not console.exists()
    started = time.monotonic()
    env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'UNITY_'))}
    with console.open('xb') as stream:
        child = subprocess.Popen(command, cwd=ROOT, env=env, stdout=stream, stderr=subprocess.STDOUT)
        inhibitor = subprocess.Popen(['/usr/bin/caffeinate', '-i', '-w', str(child.pid)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        (OUT / (label + '-owned.json')).write_text(json.dumps({'pid': child.pid, 'args': command, 'deadline_seconds': timeout, 'inhibitor_pid': inhibitor.pid}, indent=2) + '\n')
        print(json.dumps({'stage': label, 'pid': child.pid, 'state': 'RUNNING'}), flush=True)
        timed_out = False
        try:
            code = child.wait(timeout=timeout)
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
    result = {'stage': label, 'exit_code': code, 'timed_out': timed_out, 'elapsed_seconds': round(time.monotonic() - started, 3), 'console_sha256': hashlib.sha256(console.read_bytes()).hexdigest()}
    (OUT / (label + '-result.json')).write_text(json.dumps(result, indent=2) + '\n')
    print(json.dumps(result), flush=True)
    assert code == 0 and not timed_out, 'STAGE_FAILED_' + label


OUT.mkdir(exist_ok=False)
for label, method in [('census', 'DevGame.S4.Editor.S4Builder.PrepareBuildInputs'), ('roots', 'DevGame.S4.Editor.S4BuildReadiness.ExportBuildPackageRoots76')]:
    run(label, [str(UNITY), '-batchmode', '-nographics', '-quit', '-job-worker-count', '2', '-projectPath', str(PROJECT), '-executeMethod', method, '-logFile', str(OUT / (label + '-Editor.log'))], 900)
for phase in ['freeze', 'LinuxARM64r59', 'Mac76', 'Windows52', 'finish']:
    run(phase, ['python3', str(ROOT / 'work/s4-integration/build76.py'), phase], 2600)
