"""Readonly Meshy get и локальная сверка журнала. Никаких create или скачиваний медиа."""
import argparse
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[3]
WORK = ROOT / 'work/meshy'
CLI = ROOT / 'tools/art-sample/meshy/node_modules/.bin/meshy'
p = argparse.ArgumentParser()
p.add_argument('assets', nargs='+')
a = p.parse_args()
observed = []
for asset in a.assets:
    batch = json.loads((WORK / 'BATCH.json').read_text())
    operation = next(x for x in batch['operations'] if x['assetId'] == asset)
    task_id = operation.get('taskId')
    if not task_id:
        raise SystemExit('Нет известного task ID; повторное создание запрещено')
    run = subprocess.run([str(CLI), '--no-update-check', '--format', 'json',
                          'image-to-3d', 'get', task_id], capture_output=True, text=True)
    envelope = json.loads(run.stdout)
    private = WORK / 'private-task-metadata' / (asset + '-cloud-status.json')
    private.write_text(json.dumps(envelope, indent=2) + '\n')
    private.chmod(0o600)
    task = (envelope.get('result') or {}).get('task') or {}
    if task.get('task_id') != task_id:
        raise SystemExit('Не подтверждён тот же task ID; журнал не изменён')
    lock = WORK / 'batch.lock'
    lock.mkdir()
    try:
        batch = json.loads((WORK / 'BATCH.json').read_text())
        operation = next(x for x in batch['operations'] if x['assetId'] == asset)
        if operation.get('taskId') != task_id:
            raise SystemExit('Task ID изменился; нужна сверка')
        operation['cloudStatus'] = task.get('status')
        operation['cloudProgress'] = task.get('progress')
        if task.get('status') == 'SUCCEEDED' and operation['state'] != 'delivered':
            credits = task.get('consumed_credits')
            if not isinstance(credits, int) or not 0 < credits <= min(40, batch['perAssetCapCredits']):
                raise SystemExit('Нужна сверка расхода; резерв сохранён')
            operation.update(state='cloud_succeeded_pending_download', spentCredits=credits, reservedCredits=0)
        batch['spentCredits'] = sum(x['spentCredits'] for x in batch['operations'])
        batch['reservedCredits'] = sum(x['reservedCredits'] for x in batch['operations'])
        (WORK / 'BATCH.json').write_text(json.dumps(batch, ensure_ascii=False, indent=2) + '\n')
        queue = json.loads((WORK / 'CURRENT-GAME-QUEUE.json').read_text())
        item = next(x for x in queue['items'] if x['assetId'] == asset)
        if operation['state'] == 'cloud_succeeded_pending_download':
            item['state'] = operation['state']
        (WORK / 'CURRENT-GAME-QUEUE.json').write_text(json.dumps(queue, ensure_ascii=False, indent=2) + '\n')
        status_path = WORK / 'STATUS.json'
        status = json.loads(status_path.read_text())
        status.update(spentCredits=batch['spentCredits'], reservedCredits=batch['reservedCredits'])
        if operation['state'] != 'delivered':
            status['assets'][asset] = {'authorized': True, 'createdMeshy': True,
                                       'localDelivered': False, 'unityVerified': False,
                                       'taskId': task_id, 'cloudStatus': task.get('status'),
                                       'stage': operation['state']}
        status_path.write_text(json.dumps(status, ensure_ascii=False, indent=2) + '\n')
    finally:
        lock.rmdir()
    observed.append({'asset': asset, 'taskId': task_id, 'status': task.get('status'),
                     'progress': task.get('progress'), 'credits': task.get('consumed_credits')})
print(json.dumps({'tasks': observed, 'mediaDownloads': 0, 'newPaidCalls': 0}))
