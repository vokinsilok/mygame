"""Продолжить известную CLI-задачу, скачать и поставить GLB; create здесь нет."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[3]
WORK = ROOT / 'work/meshy'
p = argparse.ArgumentParser()
p.add_argument('asset')
a = p.parse_args()
queue_path = WORK / 'CURRENT-GAME-QUEUE.json'
queue = json.loads(queue_path.read_text())
item = next(x for x in queue['items'] if x['assetId'] == a.asset)
task_id = item.get('taskId')
if not task_id:
    raise SystemExit('Нет известного task ID; сначала сверка, не create')
dl = WORK / 'downloads' / a.asset
dl.mkdir(parents=True, exist_ok=True)
dl.chmod(0o700)
cli = ROOT / 'tools/art-sample/meshy/node_modules/.bin/meshy'
run = subprocess.run([str(cli), '--no-update-check', '--format', 'json', '--workspace', str(dl),
                      'image-to-3d', 'wait', task_id, '--timeout', '600', '-o', str(dl)],
                     capture_output=True, text=True)
envelope = json.loads(run.stdout)
private = WORK / 'private-task-metadata' / (a.asset + '-download.json')
private.write_text(json.dumps(envelope, indent=2) + '\n')
private.chmod(0o600)
result = envelope.get('result') or {}
task = result.get('task') or {}
downloads = result.get('downloads') or {}
if task.get('status') != 'SUCCEEDED':
    raise SystemExit('Задача не SUCCEEDED; резерв/ID сохранить, create не повторять')
files = downloads.get('files', [])
glb = next((Path(x['path']) for x in files if x.get('status') == 'written' and Path(x['path']).suffix == '.glb'), None)
if glb is None:
    raise SystemExit('Нет скачанного GLB; продолжить get по тому же ID')
credits = task.get('consumed_credits')
if credits is None or not 0 < credits <= 40:
    raise SystemExit('Нужна адресная сверка расхода; не освобождать резерв автоматически')
out = ROOT / 'assets-source/meshy' / a.asset / 'v1'
(out / 'previews').mkdir(parents=True, exist_ok=True)
for row in files:
    f = Path(row['path'])
    if row.get('status') == 'written' and f.suffix.lower() in ['.png', '.jpg', '.jpeg', '.webp']:
        shutil.copy2(f, out / 'previews' / f.name)
passport_path = out / 'PASSPORT.json'
passport = json.loads(passport_path.read_text()) if passport_path.exists() else {'assetId': a.asset, 'version': 'v1'}
submitted = next(x for x in json.loads((WORK / 'BATCH.json').read_text())['operations'] if x['assetId'] == a.asset)
passport.update(reference={'path': item['reference'], 'sha256': item['sha256'],
                          'origin': 'built-in image_gen.imagegen', 'approval': 'Владелец одобрил соответствующий 2D-референс'},
                 actualParameters=submitted['parameters'],
                 serviceTaskSummary={k: task.get(k) for k in ['task_id', 'status', 'created_at', 'finished_at', 'face_count', 'consumed_credits']})
passport_path.write_text(json.dumps(passport, ensure_ascii=False, indent=2) + '\n')
lock = WORK / 'batch.lock'
lock.mkdir()
try:
    subprocess.run(['python3', str(ROOT / 'tools/art-sample/meshy/receive_glb.py'), a.asset, str(glb),
                    '--task', task_id, '--credits', str(credits), '--route', 'api'], check=True)
    batch_path = WORK / 'BATCH.json'
    batch = json.loads(batch_path.read_text())
    operation = next(x for x in batch['operations'] if x['assetId'] == a.asset)
    operation.update(state='delivered', reservedCredits=0, spentCredits=credits,
                     ready=str((out / 'READY.json').relative_to(ROOT)))
    batch['spentCredits'] = sum(x['spentCredits'] for x in batch['operations'])
    batch['reservedCredits'] = sum(x['reservedCredits'] for x in batch['operations'])
    batch_path.write_text(json.dumps(batch, ensure_ascii=False, indent=2) + '\n')
    # Во время ожидания другая задача могла обновить очередь: не сохранять старый снимок.
    queue = json.loads(queue_path.read_text())
    item = next(x for x in queue['items'] if x['assetId'] == a.asset)
    if item.get('taskId') != task_id:
        raise SystemExit('Task ID изменился во время ожидания; нужна сверка')
    item['state'] = 'delivered'
    queue_path.write_text(json.dumps(queue, ensure_ascii=False, indent=2) + '\n')
    status_path = WORK / 'STATUS.json'
    status = json.loads(status_path.read_text())
    status.update(spentCredits=batch['spentCredits'], reservedCredits=batch['reservedCredits'],
                  status='production_cli_initial_generations', nextStep='Продолжить согласованную игровую очередь; backpack web-taskID ещё требует сверки в Chrome.')
    status['assets'][a.asset] = {'authorized': True, 'createdMeshy': True, 'localDelivered': True,
                               'unityVerified': False, 'taskId': task_id,
                               'ready': str((out / 'READY.json').relative_to(ROOT))}
    status_path.write_text(json.dumps(status, ensure_ascii=False, indent=2) + '\n')
finally:
    lock.rmdir()
print(json.dumps({'assetId': a.asset, 'taskId': task_id, 'spentCredits': credits, 'state': 'delivered'}))
