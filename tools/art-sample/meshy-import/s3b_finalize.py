"""Упаковка фактического S3B результата и контактлистов; Blender не запускает."""
import hashlib
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / 'work/meshy-import/s3b'


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def save(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def sheets(rows):
    font_path = Path('/System/Library/Fonts/Supplemental/Arial.ttf')
    font = ImageFont.truetype(str(font_path), 18) if font_path.exists() else ImageFont.load_default()
    outputs = {}
    for suffix in ('front-neutral', 'back-neutral', 'front-pbr'):
        width, cell_height, columns = 400, 440, 3
        canvas = Image.new('RGB', (width * columns, cell_height * ((len(rows) + 2) // 3)), (31, 36, 42))
        draw = ImageDraw.Draw(canvas)
        for index, row in enumerate(rows):
            with Image.open(ROOT / row['directory'] / ('LOD0-' + suffix + '.png')) as image:
                image = image.convert('RGB')
                image.thumbnail((width, width), Image.Resampling.LANCZOS)
                x, y = (index % columns) * width, (index // columns) * cell_height
                canvas.paste(image, (x + (width - image.width) // 2, y + (width - image.height) // 2))
                draw.text((x + 8, y + width + 4), row['assetId'] + ' · ' + str(row['lodTriangles'][0]), font=font, fill=(236, 239, 241))
        path = OUT / ('LOD0-CONTACT-' + suffix + '.png')
        canvas.save(path)
        outputs[suffix] = str(path.relative_to(ROOT))
    return outputs


def main():
    process = json.loads((OUT / 'BLENDER-PROCESS.json').read_text())
    if process.get('processActive', True) or process['status'] != 'exited' or process['exitCode'] != 0:
        raise ValueError('Batch ещё идёт либо завершился ошибкой/guard')
    phase = json.loads((OUT / 'PHASE-A.json').read_text())
    batch = json.loads((OUT / 'prepared/BATCH-HANDOFF.json').read_text())
    if len(batch['assets']) != len(phase['assets']):
        raise ValueError('Не все assets имеют batch handoff; это не complete пакет')
    rows = []
    for before in phase['assets']:
        key = before['assetId']
        directory = OUT / 'prepared' / key
        prepared = json.loads((directory / 'PREPARED.json').read_text())
        source = ROOT / prepared['source']['path']
        if sha(source) != before['source']['sha256']:
            raise ValueError('Raw изменился: ' + key)
        fbx, blend = directory / prepared['fbx'], directory / prepared['blend']
        if sha(fbx) != prepared['fbxSHA256'] or sha(blend) != prepared['blendSHA256']:
            raise ValueError('Производный файл SHA: ' + key)
        stage_dir = ROOT / before['staging']
        for entry in json.loads((stage_dir / 'FILES.json').read_text())['files']:
            if sha(stage_dir / entry['path']) != entry['sha256']:
                raise ValueError('PBR/source staging изменился: ' + key + '/' + entry['path'])
        remap = []
        for material in prepared['materialRemap']:
            pbr = material['pbrSource']
            remap.append({**material, 'maps': {role: str((stage_dir / path).relative_to(ROOT)) for role, path in pbr['maps'].items()}})
        lods = []
        for item in prepared['lods']:
            size = item['boundsBlenderZUpMeters']['size']
            lods.append({**item, 'expectedDimensionsUnityYUpMeters': [size[0], size[2], size[1]], 'unityAxisMappingVerified': False})
        max_below = max(max(0, -r['boundsBlenderZUpMeters']['min'][2]) for r in lods)
        manifest = {'schemaVersion': 1, 'status': 'static-derived-awaiting-addressed-visual-and-unity-review',
                    'assetId': key, 'source': prepared['source'], 'itemMapping': prepared['itemMapping'],
                    'fbx': str(fbx.relative_to(ROOT)), 'fbxSHA256': prepared['fbxSHA256'],
                    'authoringBlend': str(blend.relative_to(ROOT)), 'blendSHA256': prepared['blendSHA256'],
                    'fbxExportAxes': prepared['fbxAxes'], 'scalePlan': prepared['scalePlan'],
                    'uniformScaleApplied': prepared['uniformScaleApplied'], 'pivot': 'Центр основания bounds до LOD; фактический min каждого LOD указан отдельно.',
                    'maxLodBelowAuthoredBottomMeters': max_below, 'lods': lods, 'materialRemap': remap,
                    'modelImporterSettingsSuggested': {'globalScale': 1, 'useFileScale': True, 'importAnimation': False, 'addCollider': False},
                    'rawAndPbrHashesUnchanged': True, 'wearableRigFitVerified': False, 'unityVerified': False,
                    'inGameVerified': False, 'ownerAccepted': False,
                    'limitations': prepared['limitations'] + ['Размеры рабочие; точной метрической калибровки/fit в исходном reference не было.',
                    'Double-sided/alpha/normal/occlusion policy в PBR source требует точной настройки Unity материала.']}
        if key == 'pmk4':
            manifest['limitations'].append('Визор source opaque: прозрачность не произведена этой подготовкой.')
        save(directory / 'UNITY-IMPORT-READY.json', manifest)
        files = [{'path': str(p.relative_to(directory)), 'bytes': p.stat().st_size, 'sha256': sha(p)}
                 for p in sorted(directory.iterdir()) if p.is_file() and p.name != 'FILES.json']
        save(directory / 'FILES.json', {'files': files})
        rows.append({'assetId': key, 'directory': str(directory.relative_to(ROOT)), 'itemMapping': prepared['itemMapping'],
                     'sourceSHA256': before['source']['sha256'], 'fbxSHA256': prepared['fbxSHA256'],
                     'unityImportReady': str((directory / 'UNITY-IMPORT-READY.json').relative_to(ROOT)),
                     'lodTriangles': [r['topology']['triangles'] for r in lods],
                     'lod0DimensionsUnityYUpExpectedMeters': lods[0]['expectedDimensionsUnityYUpMeters'],
                     'lod0Components': lods[0]['topology']['connectedComponents'],
                     'lod0BoundaryEdges': lods[0]['topology']['boundaryEdges'],
                     'weldedBeforeLod': prepared['weldedBeforeLOD'], 'maxLodBelowAuthoredBottomMeters': max_below,
                     'normalMode': prepared['normalMode'], 'largeUVSummary': prepared['uvBefore'],
                     'rawPbrHashesUnchanged': True, 'visualReview': 'pending-contact-sheet-review',
                     'wearableRigFitVerified': False, 'unityVerified': False})
    contacts = sheets(rows)
    result = {'schemaVersion': 1, 'status': 'derived-static-batch-exported-awaiting-addressed-visual-review',
              'assets': rows, 'contactSheets': contacts, 'sourceThumbnailSheet': phase['sourceThumbnailSheet'],
              'blenderProcess': {k: process[k] for k in ('pid', 'exitCode', 'peakObservedGiB', 'elapsedSeconds', 'processActive')},
              'peakReportedGiB': batch['peakGiB'], 'threads': 2, 'rssGuardGiB': 14, 'rawAndPbrHashesUnchanged': True,
              'blenderProcessActive': False, 'activeProjectChanged': False, 'unityStarted': False,
              'wearableRigFitVerified': False, 'inGameVerified': False, 'ownerAccepted': False}
    save(OUT / 'PACKAGE.json', result)
    handoff = {'schemaVersion': 1, 'status': result['status'], 'assetCount': len(rows),
               'package': str((OUT / 'PACKAGE.json').relative_to(ROOT)), 'contacts': contacts,
               'assets': [{'assetId': r['assetId'], 'manifest': r['unityImportReady'], 'fbxSHA256': r['fbxSHA256'],
                           'lodTriangles': r['lodTriangles']} for r in rows],
               'rawAndPbrHashesUnchanged': True, 'threads': 2, 'rssGuardGiB': 14,
               'peakObservedGiB': process['peakObservedGiB'], 'peakReportedGiB': batch['peakGiB'],
               'processActive': False, 'wearableRigFitVerified': False, 'unityVerified': False,
               'next': 'Просмотреть нейтральные LOD0 front/back и PBR контакты; root затем импортирует только стабильный presentation-only пакет в отдельное окно.'}
    save(OUT / 'HANDOFF.json', handoff)
    print(json.dumps({'status': result['status'], 'assetCount': len(rows), 'contacts': contacts,
                      'peakObservedGiB': process['peakObservedGiB'], 'processActive': False}, ensure_ascii=False))


if __name__ == '__main__':
    main()
