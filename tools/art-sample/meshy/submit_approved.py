"""Один первоначальный create через официальный CLI, с локальным резервом.
Повторы create намеренно запрещены: продолжение только по task ID/journal.
"""
import argparse
from pathlib import Path
import json
import subprocess

ROOT = Path(__file__).resolve().parents[3]
WORK = ROOT / 'work/meshy'
CLI = ROOT / 'tools/art-sample/meshy/node_modules/.bin/meshy'
p = argparse.ArgumentParser()
p.add_argument('asset')
a = p.parse_args()
status = json.loads((WORK / 'STATUS.json').read_text())
policy = status.get('generationPolicy', {})
if policy.get('webOnly'):
    raise SystemExit('WEB_ONLY: новые задачи разрешены только через официальный Meshy Workspace в Chrome; CLI create остановлен до любых резервов/сетевых вызовов')
if not policy.get('apiCreationAllowed'):
    raise SystemExit('API_CREATE_NOT_AUTHORIZED: требуется действующее разрешение владельца')
if not status.get('referenceApprovals', {}).get(a.asset) or a.asset == 'ratnik_assembled':
    raise SystemExit('Нет согласования отдельного предмета для Image-to-3D')
if (ROOT / 'assets-source/meshy' / a.asset / 'v1/READY.json').exists():
    raise SystemExit('Источник уже поставлен; повторное первоначальное создание запрещено')
queue_path = WORK / 'CURRENT-GAME-QUEUE.json'
queue = json.loads(queue_path.read_text())
item = next((x for x in queue['items'] if x['assetId'] == a.asset), None)
if item is None or item['state'] != 'approved_queued_not_submitted':
    raise SystemExit('Нет нового согласованного предмета в очереди')
if item.get('capCredits', 0) < 35:
    raise SystemExit('Лимит предмета ниже стоимости запроса')
pose_mode = item.get('poseMode', 'auto')
if pose_mode not in ('auto', 'a-pose', 't-pose'):
    raise SystemExit('Неизвестная поза модели')
import hashlib
ref = ROOT / item['reference']
if hashlib.sha256(ref.read_bytes()).hexdigest() != item['sha256']:
    raise SystemExit('Изменился согласованный PNG')
lock = WORK / 'batch.lock'
lock.mkdir()  # Если другой писатель/неопределённый запуск — остановиться.
try:
    path = WORK / 'BATCH.json'
    batch = json.loads(path.read_text())
    if not batch.get('authorization') or batch.get('perAssetCapCredits', 0) < 35:
        raise SystemExit('Нет лимита на 35 кредитов')
    if any(x['assetId'] == a.asset for x in batch['operations']):
        raise SystemExit('Операция предмета уже есть; сначала сверка ID, новый create запрещён')
    active_states = {'reserved_before_submit', 'accepted', 'submission_unknown', 'submission_requires_reconcile'}
    if sum(x['state'] in active_states for x in batch['operations']) >= batch.get('maxConcurrentOperations', 4):
        raise SystemExit('Достигнут предел одновременных cloud-задач; сначала readonly-сверка существующих ID')
    reserve = 35
    if batch['spentCredits'] + batch['reservedCredits'] + reserve > batch['batchCapCredits']:
        raise SystemExit('Недостаточный остаток лимита1000')
    operation = {'assetId': a.asset, 'operationId': 'api-' + a.asset + '-v1-initial-01', 'dateMoscow': status['dateMoscow'],
                 'state': 'reserved_before_submit', 'reservedCredits': reserve,
                 'spentCredits': 0, 'taskId': None, 'route': 'official-cli-api',
                 'priceSource': 'https://docs.meshy.ai/en/api/pricing',
                 'parameters': {'ai_model': 'meshy-7.1', 'geometry_resolution': '2k',
                                'should_texture': True, 'enable_pbr': True,
                                'texture_resolution': '4k', 'image_enhancement': False,
                                'target_formats': ['glb', 'fbx'], 'pose_mode': pose_mode},
                 'freeRetryAvailableViaAPI': False}
    batch['operations'].append(operation)
    batch['reservedCredits'] += reserve
    def save(p, d):
        p.write_text(json.dumps(d, ensure_ascii=False, indent=2) + '\n')
    save(path, batch)
    item['state'] = 'submission_started'
    save(queue_path, queue)
    args = [str(CLI), '--no-update-check', '--format', 'json', 'image-to-3d', 'create',
            '--image-url', str(ref), '--model-type', 'standard', '--data', '{"ai_model":"meshy-7.1"}',
            '--geometry-resolution', '2k', '--should-texture', 'true', '--enable-pbr', 'true',
            '--texture-resolution', '4k', '--image-enhancement', 'false', '--target-formats', 'glb,fbx',
            '--pose-mode', pose_mode, '--operation-id', operation['operationId'], '--async']
    run = subprocess.run(args, capture_output=True, text=True)
    private = WORK / 'private-task-metadata'
    private.mkdir(exist_ok=True, mode=0o700)
    response_path = private / (a.asset + '-create.json')
    response_path.write_text(run.stdout)
    response_path.chmod(0o600)
    try:
        envelope = json.loads(run.stdout)
    except ValueError:
        operation['state'] = 'submission_unknown'
        save(path, batch)
        raise SystemExit('Ответ не распознан; резерв удержан, повтор запрещён')
    result = envelope.get('result') or {}
    task = result.get('task') or {}
    task_id = task.get('task_id') or result.get('task_id')
    operation['taskId'] = task_id
    operation['state'] = 'accepted' if task_id else 'submission_requires_reconcile'
    operation['cliExit'] = run.returncode
    operation['errorCode'] = (envelope.get('error') or {}).get('code')
    item.update(state=operation['state'], taskId=task_id)
    save(path, batch)
    save(queue_path, queue)
    print(json.dumps({'assetId': a.asset, 'taskId': task_id, 'state': operation['state'],
                      'reservedCredits': reserve, 'exit': run.returncode,
                      'errorCode': operation['errorCode']}))
finally:
    lock.rmdir()
