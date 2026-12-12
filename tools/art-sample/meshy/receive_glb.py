"""Локальная поставка скачанного GLB; сетевых запросов/генераций нет."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import struct
from datetime import datetime
from zoneinfo import ZoneInfo

ROOT = Path(__file__).resolve().parents[3]
TODAY_MOSCOW = datetime.now(ZoneInfo('Europe/Moscow')).date().isoformat()
p = argparse.ArgumentParser()
p.add_argument('asset')
p.add_argument('source', type=Path)
p.add_argument('--task', required=True)
p.add_argument('--geometry-task')
p.add_argument('--credits', type=int, required=True)
p.add_argument('--route', choices=['web', 'api'], default='web')
a = p.parse_args()
if not a.asset.replace('_', '').replace('-', '').isalnum():
    raise SystemExit('Недопустимый asset ID')
out = ROOT / 'assets-source/meshy' / a.asset / 'v1'
raw = out / 'raw' / (a.asset + '-original.glb')
raw.parent.mkdir(parents=True, exist_ok=True)
if raw.exists():
    if raw.read_bytes() != a.source.read_bytes():
        raise SystemExit('Исходник уже существует; для новой модели нужна новая версия')
else:
    shutil.copy2(a.source, raw)
b = raw.read_bytes()
magic, ver, length = struct.unpack_from('<4sII', b)
if magic != b'glTF' or ver != 2 or length != len(b):
    raise SystemExit('Повреждён GLB header/length')
chunks = {}
o = 12
while o < len(b):
    n, kind = struct.unpack_from('<II', b, o)
    if o + 8 + n > len(b):
        raise SystemExit('GLB chunk выходит за границы файла')
    chunks[kind] = b[o+8:o+8+n]
    o += 8+n
j = json.loads(chunks[0x4e4f534a])
blob = chunks.get(0x004e4942, b'')
tex = out / 'textures'
tex.mkdir(exist_ok=True)
for ix, im in enumerate(j.get('images', [])):
    if 'bufferView' not in im:
        continue
    view = j['bufferViews'][im['bufferView']]
    assert view.get('buffer', 0) == 0
    start = view.get('byteOffset', 0)
    assert start + view['byteLength'] <= len(blob)
    ext = {'image/png': 'png', 'image/jpeg': 'jpg', 'image/webp': 'webp'}.get(im.get('mimeType'), 'bin')
    dst = tex / ('embedded-%02d.' % ix + ext)
    data = blob[start:start + view['byteLength']]
    if dst.exists() and dst.read_bytes() != data:
        raise SystemExit('Нельзя перезаписать карту другой модели')
    dst.write_bytes(data)

def meta(f):
    return {'path': str(f.relative_to(out)), 'bytes': f.stat().st_size,
            'sha256': hashlib.sha256(f.read_bytes()).hexdigest()}

def save(path, data):
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n')

files = [meta(raw)] + [meta(f) for f in sorted(tex.iterdir()) if f.is_file()]
files += [meta(f) for f in sorted((out / 'previews').glob('*')) if f.is_file()]
queue_path = ROOT / 'work/meshy/CURRENT-GAME-QUEUE.json'
queue_items = json.loads(queue_path.read_text()).get('items', []) if queue_path.exists() else []
queue_item = next((x for x in queue_items if x['assetId'] == a.asset), {})
required_preparation = queue_item.get('requiredPreparation', [])
delivery = {'assetId': a.asset, 'version': 'v1', 'taskId': a.task,
            'geometryTaskId': a.geometry_task, 'dateMoscow': TODAY_MOSCOW,
            'source': ('Meshy web workspace' if a.route == 'web' else 'Официальный Meshy CLI/API') + '; оригинальный экспорт без изменения масштаба',
            'sourceFileName': a.source.name, 'reportedCredits': a.credits,
            'license': {'selectionObservedAtSubmission': 'Private' if a.route == 'web' else None, 'accountTierObserved': 'Premium',
                        'sourceTerms': 'https://www.meshy.ai/terms-of-use',
                        'note': ('Выбор Private и Premium наблюдались в UI; не отдельный юридический сертификат.' if a.route == 'web' else 'Premium подтверждён на аккаунте; частное владение платных результатов по официальной справке, отдельного license-переключателя API нет.'),
                        'ownershipHelp': 'https://help.meshy.ai/en/articles/10137554-what-is-the-ownership-of-the-generated-models'},
            'gltfAsset': j.get('asset'), 'meshes': len(j.get('meshes', [])),
            'materials': j.get('materials', []), 'textures': j.get('textures', []),
            'images': j.get('images', []), 'files': files,
            'validation': {'glbHeaderLengthChunks': True, 'sha256': True, 'unityVerified': False},
            'limitations': ['High-poly источник: требуются масштаб/pivot/LOD/коллизии и игровой просмотр',
                            'Изображения извлечены без перекодирования; связи карт в materials/textures/images',
                            'FBX не поставлен; основной чат может сделать производный импорт из GLB'] + required_preparation}
save(out / 'DELIVERY.json', delivery)
passport_path = out / 'PASSPORT.json'
passport = json.loads(passport_path.read_text()) if passport_path.exists() else {'assetId': a.asset, 'version': 'v1'}
passport.update(status='создано Meshy, локальный источник поставлен', taskIds=[x for x in [a.geometry_task, a.task] if x],
                reportedCreditsOrUnknown={'value': a.credits, 'basis': 'Списания UI и разница баланса'},
                downloadedFileHashes=files, actualDelivery='DELIVERY.json', reservedCredits=0)
passport.setdefault('reviewStatus', {}).update(authorized=True, createdMeshy=True, unityVerified=False)
save(passport_path, passport)
ready = {'assetId': a.asset, 'version': 'v1', 'state': 'source_available_for_import_review',
         'taskId': a.task, 'unityVerified': False, 'source3D': str(raw.relative_to(out)),
         'passport': 'PASSPORT.json', 'delivery': 'DELIVERY.json', 'files': files,
         'license': delivery['license'], 'reportedCredits': a.credits}
if required_preparation:
    ready.update(state='source_requires_component_and_anatomy_review', requiredPreparation=required_preparation)
save(out / 'READY.json', ready)
index_path = ROOT / 'work/meshy/READY-ASSETS.json'
index = json.loads(index_path.read_text()) if index_path.exists() else {'assets': []}
index['dateMoscow'] = TODAY_MOSCOW
index['assets'] = [x for x in index['assets'] if x['assetId'] != a.asset]
index['assets'].append({'assetId': a.asset, 'ready': str((out / 'READY.json').relative_to(ROOT)),
                        'state': ready['state'], 'unityVerified': False})
save(index_path, index)
print(json.dumps({'assetId': a.asset, 'glbBytes': len(b), 'images': len(j.get('images', [])),
                  'sha256': files[0]['sha256'], 'ready': str(out / 'READY.json')}))
