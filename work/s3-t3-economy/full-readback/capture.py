"""Capture production typed SELECT-only evidence immediately after the full native ECON route."""
from pathlib import Path
import datetime
import hashlib
import importlib.util
import json
import os
import subprocess

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('iso', ROOT / 'tools/s3/isolated-world.py')
iso = importlib.util.module_from_spec(spec)
spec.loader.exec_module(iso)
values = iso.load('t3-r1')
evidence = ROOT / 'work/s3-t3-economy/t3-r1-economic-native-r2-eae5eb86c03d'
summary = iso.read_json(evidence / 'summary.json', private=True)
assert summary['failure'] is None and summary['supported_prefix_complete'] and summary['source_snapshot_unchanged']
assert summary['run_id'] == values['run_id'] and summary['server_id'] == values['server']
assert all(a['leases_cleaned'] for a in summary['actors']) and not summary['cleanup_errors']
population = iso.read_json(iso.run_path('t3-r1') / 'private/population.json', private=True)
assert population['run_id'] == values['run_id'] and population['server_id'] == values['server'] and population['seeded']
rows = {r['ordinal']: r for r in population['accounts']}
out = Path(__file__).parent / ('capture-' + datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%S'))
out.mkdir(mode=0o700, exist_ok=False)
env = iso.child_environment(values)
for key in ('DEVGAME_PLATFORM_DB', 'DEVGAME_WORLD_DATABASE'):
    env[key] += ';Options=-c default_transaction_read_only=on -c statement_timeout=15000 -c lock_timeout=2000;Pooling=false'

def write(name, data):
    raw = (json.dumps(data, ensure_ascii=False, indent=2) + '\n').encode()
    fd = os.open(out / name, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)
    return hashlib.sha256(raw).hexdigest()

def inspect(args):
    result = subprocess.run(['/Users/vokinsilok/.dotnet/dotnet', str(iso.FIXTURE), *args],
                            env=env, capture_output=True, text=True, timeout=60)
    if result.returncode or len(result.stdout) > 4 * 1024 * 1024:
        raise RuntimeError('READ_ONLY_PRODUCTION_INSPECTION_FAILED')
    data = json.loads(result.stdout)
    assert data['run_id'] == values['run_id'] and data['server_id'] == values['server']
    return data

steps = iso.read_json(evidence / 'private-steps.json', private=True)
hashes = {}
for ordinal in (0, 1, 2, 3):
    actual = inspect(['inspect', '--account-id', rows[ordinal]['account_id']])
    assert actual['result']['readonly_inspection'] is True
    hashes[f'actor-{ordinal}.json'] = write(f'actor-{ordinal}.json', actual)
    final = [r for r in steps if r['ordinal'] == ordinal and r['label'].startswith('final-readback-view-')]
    assert len(final) == 1
    native = iso.read_json(Path(final[0]['evidence']), private=True)
    assert native['status'] == 'response_received' and native['response']['server'] == values['server']
    hashes[f'native-final-{ordinal}.json'] = write(f'native-final-{ordinal}.json', native)
hashes['world.json'] = write('world.json', inspect(['inspect-world']))
report = {'state': 'PRODUCTION_TYPED_READ_ONLY_CAPTURED; OFFLINE_EXACT_COMPARISON_PENDING',
          'captured_utc': datetime.datetime.now(datetime.timezone.utc).isoformat(),
          'source_native_summary_sha256': hashlib.sha256((evidence / 'summary.json').read_bytes()).hexdigest(),
          'fixture_binary_sha256': hashlib.sha256(iso.FIXTURE.read_bytes()).hexdigest(),
          'readonly_startup_for_all_connections': True, 'files': hashes,
          'gameplay_writes': False, 'reset_seed': False, 't3_go': False}
write('summary.json', report)
print(json.dumps({'state': report['state'], 'directory': str(out), 'captured_files': len(hashes)}))
