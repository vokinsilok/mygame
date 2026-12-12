"""Короткое read-only наблюдение общих счётчиков AGX; не per-process GPU time."""
from pathlib import Path
import argparse, hashlib, json, os, plistlib, subprocess, time, uuid

H = Path(__file__).resolve().parent
R = Path('/Users/vokinsilok/DevGame')
CLIENT = R/'work/s3-t3-integration/candidate-33-remote-equipment/FrozenBuilds/Mac33/DevGameS1.app/Contents/MacOS/DevGameS3'
KEYS = ('Device Utilization %', 'Renderer Utilization %', 'Tiler Utilization %', 'Alloc system memory', 'In use system memory', 'recoveryCount')

def sha(p): return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def save(p, v):
    fd = os.open(p, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(fd, 'w') as f: json.dump(v, f, ensure_ascii=False, allow_nan=False); f.write('\n')
def command(args, cap):
    p = subprocess.run(args, capture_output=True, timeout=3)
    assert p.returncode == 0 and len(p.stdout) <= cap
    return p.stdout
def sample():
    raw = command(['/usr/sbin/ioreg', '-a', '-r', '-c', 'AGXAccelerator'], 8388608)
    data = plistlib.loads(raw); stats = []
    def visit(v):
        if isinstance(v, dict):
            if isinstance(v.get('PerformanceStatistics'), dict):
                s = v['PerformanceStatistics']; stats.append({k: s[k] for k in KEYS if type(s.get(k)) in (int, float)})
            visit(v.get('IORegistryEntryChildren', []))
        elif isinstance(v, list):
            for x in v: visit(x)
    visit(data)
    rows = command(['ps', '-axo', 'pid=,pcpu=,rss=,comm='], 4194304).decode().splitlines()
    clients = []
    for line in rows:
        fields = line.strip().split(None, 3)
        if len(fields) == 4 and fields[3] == str(CLIENT):
            pid = int(fields[0]); start = command(['ps', '-p', str(pid), '-o', 'lstart='], 1024).decode().strip()
            clients.append({'pid': pid, 'process_start': start, 'cpu_percent': float(fields[1]), 'rss_KiB': int(fields[2])})
    return {'unix_seconds': time.time(), 'monotonic': time.monotonic(), 'global_host_AGX': stats, 'exact_client_processes': clients}

def main():
    p = argparse.ArgumentParser(); p.add_argument('--phase', choices=('idle', 'rendered')); p.add_argument('--seconds', type=int, required=True); p.add_argument('--runtime', type=Path, required=True); a = p.parse_args()
    assert 10 <= a.seconds <= 60 and a.phase
    sources = R/'work/s3-t3-integration/candidate-33-remote-equipment/source-pins.json'; pins = json.loads(sources.read_text())
    assert len(pins) == 459 and all(sha(R/k) == v for k,v in pins.items())
    parent = H/'private'; parent.mkdir(mode=0o700, exist_ok=True); out = parent/(a.phase+'-'+uuid.uuid4().hex); out.mkdir(mode=0o700)
    save(out/'binding.json', {'scope': 'global host AGX while exact canonical Mac33 process is observed; other desktop apps may contribute', 'phase': a.phase, 'runtime_path': str(a.runtime), 'runtime_sha256': sha(a.runtime), 'client': str(CLIENT), 'client_sha256': sha(CLIENT), 'source_sha256': sha(sources), 'observer_sha256': sha(__file__), 'seconds': a.seconds, 'per_process_GPU_time_claimed': False, 'GPU_frame_time_observed': False})
    print(json.dumps({'output': str(out), 'phase': a.phase}), flush=True)
    start = time.monotonic(); rows = []
    while time.monotonic()-start < a.seconds:
        row = sample(); rows.append(row)
        if a.phase == 'idle': assert not row['exact_client_processes']
        time.sleep(min(2, max(0, a.seconds-(time.monotonic()-start))))
    assert all(sha(R/k) == v for k,v in pins.items()) and len(rows) <= 31
    save(out/'samples.json', rows)
    save(out/'summary.json', {'status': 'OBSERVED_GLOBAL_HOST_AGX', 'phase': a.phase, 'sample_count': len(rows), 'first_unix_seconds': rows[0]['unix_seconds'], 'last_unix_seconds': rows[-1]['unix_seconds'], 'rows_with_exact_client': sum(bool(x['exact_client_processes']) for x in rows), 'readable_numeric_counter_rows': sum(bool(x['global_host_AGX']) for x in rows), 'elapsed_seconds': time.monotonic()-start, 'not_per_process_GPU_time': True, 'gate_PASS_claimed': False})
    print(json.dumps({'summary': str(out/'summary.json'), 'samples': len(rows)}), flush=True)

if __name__ == '__main__': main()
