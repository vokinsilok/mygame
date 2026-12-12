#!/usr/bin/env python3
"""Один явный smoke39: штатный load и ограниченное ожидание уже запущенных collectors."""
import hashlib
import json
import os
from pathlib import Path
import signal
import subprocess
import sys
import time

ROOT = Path('/Users/vokinsilok/DevGame')
PRIVATE = ROOT / 'work/s3-t3-stand/stands/t3-load-meshy-smoke1/private'

def need(ok, code):
    if not ok:
        raise ValueError(code)

def sha(path):
    path = Path(path)
    need(path.is_absolute() and not any(p.is_symlink() for p in (path, *path.parents)), 'OWN_EXACT_PATH')
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def read(ref):
    path = Path(ref['path'])
    need(path.stat().st_size <= 1048576 and sha(path) == ref['sha256'], 'PINNED_PHASE_INPUT')
    return json.loads(path.read_bytes())

def save(path, value):
    raw = (json.dumps(value, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()
    need(len(raw) <= 65536, 'PHASE_AUDIT64K')
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)

def main():
    need(len(sys.argv) == 3, 'EXACT_CONFIG_AND_SHA_ARGS')
    config = read({'path': sys.argv[1], 'sha256': sys.argv[2]})
    need(config['purpose'] == 'ROOT39_ONE_ADDRESSED_SMOKE_AND_RESOURCE_FINALS' and config['source_review_accepted'] is True, 'REVIEWED_ONE_PHASE_ONLY')
    outer, manifest, binding = config['outer'], config['manifest'], config['binding']
    read(manifest); read(binding)
    need(sha(outer['path']) == outer['sha256'], 'EXACT_OUTER_SOURCE')
    docker, host = Path(config['docker_output']), Path(config['host_output'])
    need(docker.parent == host.parent == PRIVATE and docker.name.startswith('dockerstats-') and host.name.startswith('host-resource-'), 'OWN_EXISTING_COLLECTOR_OUTPUTS')
    need((docker / 'metrics.jsonl').stat().st_size > 0 and (host / 'host-iostat.jsonl').stat().st_size > 0, 'BOTH_FIRST_ROWS_BEFORE_TRAFFIC')
    need(not (PRIVATE / 'Root39-resource-audit6-tls-retake1-smoke-owned-process.json').exists(), 'ONE_PHASE_PROCESS_RECORD')
    child = inhibitor = None
    started, wall = time.monotonic(), time.time()
    failure = None
    result = 1
    def interrupted(*_):
        raise RuntimeError('OWN_PHASE_INTERRUPTED')
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGINT, interrupted)
    try:
        inhibitor = subprocess.Popen(['/usr/bin/caffeinate', '-i', '-w', str(os.getpid())])
        command = [sys.executable, outer['path'], '--execute-owned-qa', '--manifest', manifest['path'], '--manifest-sha256', manifest['sha256'], '--binding', binding['path'], '--binding-sha256', binding['sha256']]
        child = subprocess.Popen(command)
        save(PRIVATE / 'Root39-resource-audit6-tls-retake1-smoke-owned-process.json', {
            'traffic_driver_pid': child.pid, 'phase_driver_pid': os.getpid(), 'caffeinate_pid': inhibitor.pid,
            'only_idle_inhibition': True, 'caffeinate_target_only_own_phase_driver': True,
            'started_unix_seconds': wall, 'started_monotonic': started,
            'docker_output': str(docker), 'host_output': str(host),
            'config_sha256': sys.argv[2], 'phase_deadline_seconds': 960})
        while child.poll() is None:
            need(time.monotonic() - started < 960, 'OWN_PHASE960_DEADLINE')
            time.sleep(1)
        need(child.returncode == 0, 'TRAFFIC_FAILED_EVIDENCE_RETAINED')
        while not all((p / 'summary.json').exists() for p in (docker, host)):
            need(time.monotonic() - started < 960, 'RESOURCE_FINALS960_DEADLINE')
            time.sleep(1)
        d = json.loads((docker / 'summary.json').read_bytes())
        h = json.loads((host / 'summary.json').read_bytes())
        need(d['status'] == 'COLLECTED' and h['status'] == 'RAW_COLLECTED_REVIEW_REQUIRED', 'RESOURCE_COLLECTION_FAILED')
        for ref in (outer, manifest, binding):
            need(sha(ref['path']) == ref['sha256'], 'PHASE_INPUT_DRIFT')
        result = 0
    except BaseException as error:
        failure = str(error) if isinstance(error, (ValueError, RuntimeError)) else type(error).__name__
    finally:
        if child is not None and child.poll() is None:
            child.terminate()
            try:
                child.wait(timeout=180)
            except subprocess.TimeoutExpired:
                failure = 'OWN_TRAFFIC_CLEANUP_TIMEOUT_REQUIRES_REVIEW'
        if inhibitor is not None and inhibitor.poll() is None:
            inhibitor.terminate()
            inhibitor.wait(timeout=5)
        save(PRIVATE / 'Root39-resource-audit6-tls-retake1-smoke-phase-complete.json', {
            'traffic_exit_code': child.returncode if child is not None else None,
            'phase_exit_code': result, 'failure': failure,
            'elapsed_seconds': time.monotonic() - started, 'ended_unix_seconds': time.time(),
            'resource_profile_verdict_required_separately': True, 'T3_PASS': False})
    return result

if __name__ == '__main__':
    raise SystemExit(main())
