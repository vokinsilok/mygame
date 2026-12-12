"""Скачать дополнительные файлы существующей API-задачи. Новые jobs не создаёт."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[3]
p = argparse.ArgumentParser()
p.add_argument('asset')
a = p.parse_args()
if not a.asset.replace('_', '').replace('-', '').isalnum():
    raise SystemExit('Недопустимый asset ID')
out = ROOT / 'assets-source/meshy' / a.asset / 'v1'
ready_path = out / 'READY.json'
ready = json.loads(ready_path.read_text())
cli = ROOT / 'tools/art-sample/meshy/node_modules/.bin/meshy'
run = subprocess.run([str(cli), '--no-update-check', '--format', 'json',
                      'image-to-3d', 'get', ready['taskId']], capture_output=True, text=True)
envelope = json.loads(run.stdout)
private = ROOT / 'work/meshy/private-task-metadata' / (a.asset + '-vendor-get.json')
private.write_text(json.dumps(envelope, indent=2) + '\n')
private.chmod(0o600)
task = (envelope.get('result') or {}).get('task') or {}
if task.get('status') != 'SUCCEEDED' or task.get('task_id') != ready['taskId']:
    raise SystemExit('Нет подтверждённой готовой задачи; повторное создание запрещено')
fbx_url = (task.get('model_urls') or {}).get('fbx')
if not fbx_url:
    print(json.dumps({'assetId': a.asset, 'vendorFbxAvailable': False, 'newPaidCalls': 0}))
    raise SystemExit(0)
vendor = out / 'vendor-fbx'
vendor.mkdir(exist_ok=True)
download_metadata = ROOT / 'work/meshy/private-task-metadata' / (a.asset + '-download.json')
cached_files = []
if download_metadata.exists():
    cached_result = json.loads(download_metadata.read_text()).get('result') or {}
    if (cached_result.get('task') or {}).get('task_id') == ready['taskId']:
        cached_files = (cached_result.get('downloads') or {}).get('files', [])
cache_hits = 0


def download(url, stem, cache_key, fbx=False):
    global cache_hits
    if not isinstance(url, str) or not url.startswith('https://'):
        raise SystemExit('Ожидалась HTTPS-ссылка из ответа готовой задачи')
    temp = vendor / (stem + '.part')
    cached = next((x for x in cached_files if x.get('key') == cache_key and x.get('status') == 'written'), None)
    cached_path = Path(cached['path']).resolve() if cached else None
    cache_root = (ROOT / 'work/meshy/downloads' / a.asset).resolve()
    use_cache = (cached_path is not None and cached_path.is_relative_to(cache_root)
                 and cached_path.is_file()
                 and hashlib.sha256(cached_path.read_bytes()).hexdigest() == cached.get('sha256'))
    # URL и сетевые ошибки с временными ссылками в пользовательский вывод не попадают.
    # Системный curl использует актуальное хранилище сертификатов macOS.
    # Проверка TLS сохраняется; Python в этой среде не доверяет цепочке vendor CDN.
    if use_cache:
        shutil.copyfile(cached_path, temp)
        cache_hits += 1
    else:
        result = subprocess.run(['curl', '--fail', '--silent', '--location',
                                 '--proto', '=https', '--proto-redir', '=https',
                                 '--connect-timeout', '20', '--max-time', '180',
                                 '--output', str(temp), url], capture_output=True)
        if result.returncode:
            raise SystemExit('Не удалось скачать vendor-файл; продолжить get той же задачи')
    with temp.open('rb') as src:
        head = src.read(128)
    if fbx:
        ext = '.zip' if head.startswith(b'PK\x03\x04') else '.fbx'
        if ext == '.fbx' and not (head.startswith(b'Kaydara FBX Binary') or b'FBX' in head):
            raise SystemExit('Не распознан FBX/ZIP; исходный ответ оставлен для сверки')
    else:
        ext = '.png' if head.startswith(b'\x89PNG\r\n\x1a\n') else '.jpg' if head.startswith(b'\xff\xd8\xff') else None
        if ext is None:
            raise SystemExit('Не распознана vendor PBR-карта')
    target = vendor / (stem + ext)
    if target.exists():
        if hashlib.sha256(target.read_bytes()).digest() != hashlib.sha256(temp.read_bytes()).digest():
            raise SystemExit('Vendor-файл уже существует с другим содержимым; не перезаписывать')
        temp.unlink()
    else:
        temp.rename(target)
    return {'path': str(target.relative_to(out)), 'bytes': target.stat().st_size,
            'sha256': hashlib.sha256(target.read_bytes()).hexdigest()}


files = [download(fbx_url, a.asset + '-vendor', 'model.fbx', fbx=True)]
for ix, maps in enumerate(task.get('texture_urls') or []):
    for role, url in maps.items():
        if role in {'base_color', 'metallic', 'roughness', 'normal', 'emissive'} and url:
            files.append(download(url, f'texture-{ix:02d}-{role}', f'texture.{ix}.{role}'))
record = {'assetId': a.asset, 'taskId': ready['taskId'],
          'source': 'Дополнительные URL существующей SUCCEEDED API-задачи; без convert/remesh/create',
          'files': files, 'newPaidCalls': 0, 'unityVerified': False,
          'note': 'Оригинальный vendor-экспорт сохранён без перекодирования; ZIP при наличии не распакован.'}
(out / 'VENDOR-FBX.json').write_text(json.dumps(record, ensure_ascii=False, indent=2) + '\n')
for name in ('DELIVERY.json', 'PASSPORT.json'):
    path = out / name
    metadata = json.loads(path.read_text())
    metadata['additionalVendorExport'] = 'VENDOR-FBX.json'
    if name == 'DELIVERY.json':
        metadata['limitations'] = [x for x in metadata['limitations'] if not x.startswith('FBX не поставлен;')]
        metadata['limitations'].append('Дополнительный vendor-экспорт в VENDOR-FBX.json; соответствие геометрии с GLB и импорт в игру требуют проверки.')
    path.write_text(json.dumps(metadata, ensure_ascii=False, indent=2) + '\n')
ready = json.loads(ready_path.read_text())
ready['additionalVendorExport'] = 'VENDOR-FBX.json'
ready_path.write_text(json.dumps(ready, ensure_ascii=False, indent=2) + '\n')
print(json.dumps({'assetId': a.asset, 'vendorFbxAvailable': True, 'files': len(files), 'verifiedCacheHits': cache_hits, 'newPaidCalls': 0}))
