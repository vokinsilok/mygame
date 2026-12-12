"""Только локальная подготовка; платных команд здесь нет."""
import hashlib
import json
from pathlib import Path
import subprocess

ROOT = Path(__file__).resolve().parents[3]
CLI = ROOT / 'tools/art-sample/meshy/node_modules/.bin/meshy'
SOURCE = ROOT / 'assets-source/asset-selection/MESHY-2026-11-01/TEST-INPUTS-v1'
WORK = ROOT / 'work/meshy'


def save(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n')


inputs = json.loads((SOURCE / 'PROMPTS.json').read_text())
version = subprocess.check_output([str(CLI), '--no-update-check', '--version'], text=True).strip()
if version != '0.7.3':
    raise SystemExit('Ожидалась версия 0.7.3')
results = []
for item in inputs['items']:
    ref = SOURCE / item['file']
    digest = hashlib.sha256(ref.read_bytes()).hexdigest()
    # make dry-run всегда без сети; это оценка текстурированного default,
    # а НЕ валидация планируемого geometry-only create.
    run = subprocess.run([str(CLI), '--no-update-check', '--format', 'json',
                          'make', str(ref), '--dry-run'], capture_output=True, text=True, check=True)
    plan = json.loads(run.stdout)
    if not plan.get('ok'):
        raise SystemExit('Dry-run не завершён')
    save(WORK / 'dry-run' / (item['id'] + '.json'), plan)
    passport = {
        'assetId': item['id'], 'version': 'v1', 'status': 'подготовлено локально',
        'category': 'prop' if item['id'] == 'crate' else 'equipment',
        'reference': {'path': str(ref.relative_to(ROOT)), 'sha256': digest,
                      'origin': inputs['tool'], 'sourceRecord': str((SOURCE / 'PROMPTS.json').relative_to(ROOT))},
        'prompt': item['meshyPrompt'],
        'promptUse': 'Критерий формы; Image-to-3D не имеет geometry prompt. Для будущего retexture — отдельный texture-prompt.',
        'MeshyModel': 'meshy-7.1',
        'parameters': {'ai_model': 'meshy-7.1', 'model_type': 'standard',
                       'geometry_resolution': 'standard', 'should_texture': False,
                       'image_enhancement': False, 'target_formats': ['glb', 'fbx']},
        'operationIds': ['devgame-test-v1-' + item['id'] + '-geometry-01'],
        'taskIds': [], 'estimatedCredits': None, 'reservedCredits': 0,
        'reportedCreditsOrUnknown': {'value': 0, 'basis': 'Платных запросов не было'},
        'licenseAndGenerationDate': {'generatedAt': None, 'license': 'Не определена до проверки условий аккаунта и генерации'},
        'downloadedFileHashes': [],
        'unitsAxesPivot': {'units': 'метры после подготовки', 'axes': 'проверить при поставке',
                           'pivot': 'crate: основание по центру; backpack: крепление к спине, требует проверки'},
        'meshMaterialRigRequirements': ['Проверить обратную сторону/толщину/раздельность ручек и лямок',
            'Масштаб/UV/LOD/простые коллизии; для рюкзака посадка и веса отдельно',
            'Built-in/Linear; карты через существующий tools/art-sample/prepare.py'],
        'reviewStatus': {'authorized': False, 'createdMeshy': False, 'reworked': False, 'unityVerified': False},
        'knownLimitations': ['Один PNG не подтверждает скрытые поверхности',
                            'make dry-run оценивает иной textured default; geometry-only цена ещё не подтверждена']}
    target = ROOT / 'assets-source/meshy' / item['id'] / 'v1' / 'PASSPORT.json'
    if not target.exists():
        save(target, passport)
    else:
        old = json.loads(target.read_text())
        if old['reference']['sha256'] != digest:
            raise SystemExit('Референс изменился; нужен новый паспорт версии')
    results.append({'assetId': item['id'], 'referenceSHA256': digest, 'dryRun': 'passed'})
save(WORK / 'PREPARE-RESULT.json', {'cliVersion': version, 'paidCalls': 0, 'items': results})
print(json.dumps({'cliVersion': version, 'dryRuns': len(results), 'paidCalls': 0}))
