"""S3B фаза А: локальный GLB/PBR staging и topology без Blender/Unity/API."""
import array
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import sys

from PIL import Image, ImageDraw, ImageFont

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / 'work/meshy-import/s3b'
SPEC = importlib.util.spec_from_file_location('meshystage', Path(__file__).with_name('stage.py'))
stage = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(stage)

# Размеры отсутствуют в PNG/passport; это явные рабочие метрические цели
# для статического показа взрослого снаряжения, не подтверждённый rig/fit.
CONFIG = {
    'combat_boots': ('Boots', 6, 'Y', .28, [25000, 9000, 2500], 'mixed', 'Высота пары ботинок; размер/длина стопы и пригодность пары требуют fit.'),
    'ratnik_trousers': ('Pants', 5, 'Y', 1.05, [30000, 10000, 3000], 'smooth', 'Полная длина взрослых брюк от пояса до низа; rig/посадка отдельно.'),
    'ratnik_jacket': ('Torso', 4, 'Y', .74, [30000, 10000, 3000], 'smooth', 'Высота взрослой куртки от воротника до подола; рукава и rig/посадка отдельно.'),
    'ratnik_6b45': ('ArmorVest', 28, 'Y', .80, [30000, 10000, 3000], 'mixed', 'Высота собранного бронежилета включая воротник/паховую панель; fit отдельно.'),
    'ratnik_6b47': ('Helmet', 29, 'longest', .30, [18000, 6000, 1800], 'angle60', 'Компактный взрослый шлем; подвес/охват головы и fit отдельно.'),
    'pmk4': (None, None, 'longest', .32, [18000, 6000, 1800], 'mixed', 'Полная маска с боковым фильтром; прозрачность визора и fit отдельно.'),
    'canister': (None, None, 'Y', .47, [12000, 4500, 1200], 'angle60', 'Рабочая высота обычной 20-литровой канистры по типу референса; объём не измерен.'),
    'full_gloves': (None, None, 'Y', .25, [25000, 9000, 2500], 'smooth', 'Длина взрослых перчаток от манжеты до пальцев; парность/rig/fit отдельно.'),
    'wool_hat': (None, None, 'Y', .23, [20000, 7000, 2000], 'smooth', 'Высота взрослой вязаной шапки; размер головы и fit отдельно.')}


def save(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def accessor(glb, index):
    spec = glb.document['accessors'][index]
    view = glb.document['bufferViews'][spec['bufferView']]
    code = {5126: 'f', 5125: 'I', 5123: 'H', 5121: 'B'}[spec['componentType']]
    width = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}[spec['type']]
    result = array.array(code)
    size = result.itemsize * width
    if view.get('byteStride', size) != size or spec.get('normalized') or 'sparse' in spec:
        raise ValueError('Для topology требуется отдельная обработка interleaved/normalized/sparse accessor')
    start = view.get('byteOffset', 0) + spec.get('byteOffset', 0)
    data = glb.buffer(view['buffer'])
    result.frombytes(memoryview(data)[start:start + size * spec['count']])
    return result


def topology(indices, positions):
    vertex_count = len(positions) // 3
    parents = array.array('I', range(vertex_count))
    ranks = bytearray(vertex_count)
    edges = {}
    def find(a):
        while parents[a] != a:
            parents[a] = parents[parents[a]]
            a = parents[a]
        return a
    for offset in range(0, len(indices), 3):
        a, b, c = indices[offset:offset + 3]
        for x, y in ((a, b), (b, c), (c, a)):
            low, high = (x, y) if x < y else (y, x)
            key = (low << 32) | high
            edges[key] = edges.get(key, 0) + 1
            x, y = find(x), find(y)
            if x != y:
                if ranks[x] < ranks[y]:
                    x, y = y, x
                parents[y] = x
                if ranks[x] == ranks[y]:
                    ranks[x] += 1
    components = len({find(i) for i in range(vertex_count)})
    exact_unique = len({struct.pack('<fff', *positions[i:i + 3]) for i in range(0, len(positions), 3)})
    return {'vertices': vertex_count, 'triangles': len(indices) // 3, 'edges': len(edges),
            'connectedComponentsIncludingUVSplits': components,
            'boundaryEdgesIncludingUVSplits': sum(n == 1 for n in edges.values()),
            'nonManifoldEdgesMoreThanTwoFaces': sum(n > 2 for n in edges.values()),
            'exactUniquePositions': exact_unique, 'exactDuplicatePositions': vertex_count - exact_unique,
            'note': 'Это index topology исходного GLB; UV split не равен физической щели. После weld counts проверяются отдельно.'}


def contact_sheet(inventory):
    size, columns = 360, 3
    canvas = Image.new('RGB', (columns * size, ((len(inventory) + columns - 1) // columns) * (size + 38)), (35, 39, 45))
    draw = ImageDraw.Draw(canvas)
    font_path = Path('/System/Library/Fonts/Supplemental/Arial.ttf')
    font = ImageFont.truetype(str(font_path), 19) if font_path.exists() else ImageFont.load_default()
    for index, row in enumerate(inventory):
        path = ROOT / row['thumbnail']['path']
        with Image.open(path) as image:
            image = image.convert('RGBA')
            image.thumbnail((size, size), Image.Resampling.LANCZOS)
            x, y = (index % columns) * size, (index // columns) * (size + 38)
            canvas.paste(image, (x + (size - image.width) // 2, y + (size - image.height) // 2), image)
            draw.text((x + 10, y + size + 5), row['assetId'], font=font, fill=(235, 238, 241))
    target = OUT / 'SOURCE-THUMBNAILS.png'
    canvas.save(target)
    return str(target.relative_to(ROOT))


def main():
    if (OUT / 'PHASE-A.json').exists() or (OUT / 'INVENTORY.json').exists():
        raise ValueError('Фаза А уже зафиксирована; повторный запуск не перезаписывает пакет')
    inventory, pending = [], []
    for key in CONFIG:
        base = ROOT / 'assets-source/meshy' / key / 'v1'
        ready_path = base / 'READY.json'
        if not ready_path.exists():
            pending.append(key)
            continue
        ready = json.loads(ready_path.read_text())
        source = base / ready['source3D']
        expected = next(x['sha256'] for x in ready['files'] if x['path'] == ready['source3D'])
        if sha(source) != expected:
            raise ValueError('Raw SHA не совпадает: ' + key)
        refs = {'source': {'path': str(source.relative_to(ROOT)), 'sha256': expected}}
        for name, filename in [('ready', 'READY.json'), ('passport', ready.get('passport', 'PASSPORT.json')), ('delivery', ready.get('delivery', 'DELIVERY.json'))]:
            path = base / filename
            refs[name] = {'path': str(path.relative_to(ROOT)), 'sha256': sha(path)}
        passport = json.loads((ROOT / refs['passport']['path']).read_text())
        reference = passport['reference']
        if sha(ROOT / reference['path']) != reference['sha256']:
            raise ValueError('Reference SHA не совпадает: ' + key)
        thumbnail = next(x for x in ready['files'] if x['path'].startswith('previews/') and ('thumbnail' in x['path']))
        if sha(base / thumbnail['path']) != thumbnail['sha256']:
            raise ValueError('Thumbnail SHA не совпадает: ' + key)
        inventory.append({'assetId': key, 'refs': refs, 'reference': reference,
                          'thumbnail': {'path': str((base / thumbnail['path']).relative_to(ROOT)), 'sha256': thumbnail['sha256']}})
    save(OUT / 'INVENTORY.json', {'assets': inventory, 'pendingREADY': pending, 'frozenAtPhaseAStart': True})
    sheet = contact_sheet(inventory)
    rows = []
    for row in inventory:
        key, refs = row['assetId'], row['refs']
        source = ROOT / refs['source']['path']
        glb = stage.Glb(source, source.parent.parent)
        doc = glb.document
        if len(doc.get('meshes', [])) != 1 or len(doc['meshes'][0]['primitives']) != 1:
            raise ValueError('Multiple mesh/primitive требует адресного плана: ' + key)
        primitive = doc['meshes'][0]['primitives'][0]
        if primitive.get('mode', 4) != 4:
            raise ValueError('Ожидаются треугольники: ' + key)
        positions = accessor(glb, primitive['attributes']['POSITION'])
        indices = accessor(glb, primitive['indices'])
        observed = topology(indices, positions)
        low = [min(positions[i::3]) for i in range(3)]
        high = [max(positions[i::3]) for i in range(3)]
        size = [high[i] - low[i] for i in range(3)]
        template, template_id, axis, target, budgets, normal_mode, note = CONFIG[key]
        dimension = max(size) if axis == 'longest' else size['XYZ'.index(axis)]
        scale = target / dimension
        identity = all(node.get('matrix', [1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]) == [1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]
                       and node.get('translation', [0,0,0]) == [0,0,0]
                       and node.get('rotation', [0,0,0,1]) == [0,0,0,1]
                       and node.get('scale', [1,1,1]) == [1,1,1] for node in doc.get('nodes', []))
        mapping = [{'itemType': template, 'templateId': template_id}] if template else []
        request = {'schemaVersion': 1, 'assetId': key, 'version': 'v1', **refs,
                   'itemMapping': mapping, 'transform': {'metersPerSourceUnit': 1,
                       'sourceAxes': {'up': '+Y', 'forward': '+Z', 'handedness': 'right'},
                       'axisConversion': 'pending-isolated-verification', 'pivot': 'Исходный origin сохранён; будущий static export — центр основания, wearable sockets отдельно.',
                       'evidence': 'В паспорте/референсе нет числовой метрической калибровки. Рабочая цель статического показа: ' + note,
                       'targetDimensionAxis': axis, 'targetDimensionMeters': target, 'uniformScaleToTarget': scale,
                       'physicalDimensionsVerified': False},
                   'provenanceStatus': {'licenseConfirmed': False, 'taskId': json.loads((ROOT / refs['ready']['path']).read_text()).get('taskId', 'unknown'), 'taskIdConfirmed': True}}
        save(OUT / 'requests' / (key + '-v1.json'), request)
        target_dir = OUT / 'staged' / (key + '-v1')
        if target_dir.exists():
            raise ValueError('Staging уже существует: ' + key)
        target_dir.mkdir(parents=True)
        save(target_dir / 'REQUEST.json', request)
        stage.Stage(request, target_dir, source.parent.parent).run()
        material = json.loads((target_dir / 'MATERIALS.json').read_text())
        texture_info = []
        for image in json.loads((target_dir / 'STAGING.json').read_text())['textureSources']:
            texture_info.append({'size': image['size'], 'sha256': image['sha256']})
        result = {'assetId': key, 'status': 'phase-a-staged-waiting-blender-ack', 'itemMapping': mapping,
                  'request': str((OUT / 'requests' / (key + '-v1.json')).relative_to(ROOT)),
                  'staging': str(target_dir.relative_to(ROOT)), 'source': refs['source'],
                  'meshCount': len(doc['meshes']), 'primitiveCount': 1, 'materialCount': len(doc.get('materials', [])),
                  'skins': len(doc.get('skins', [])), 'animations': len(doc.get('animations', [])),
                  'nodeTransformsIdentity': identity, 'boundsGLTFSource': {'min': low, 'max': high, 'size': size},
                  'topology': observed, 'textureSources': texture_info,
                  'scalePlan': request['transform'], 'scaledSourceXYZMetersIfApplied': [v * scale for v in size],
                  'futureLodBudgets': budgets, 'futureNormalMode': normal_mode,
                  'wearableRigFitVerified': False, 'staticUseOnlyUntilRigFit': key != 'canister',
                  'notInCurrentCatalog': not bool(mapping), 'unityVerified': False, 'inGameVerified': False,
                  'materialDoubleSided': [m['doubleSided'] for m in material['materials']],
                  'limitations': ['Только static icon/held/world подготовка; носимость/скининг/анимация не подтверждены.',
                                  'Точные topology после metric weld и качество LOD проверяются только после отдельного ACK Blender.',
                                  'ПМК-4: прозрачный визор не гарантирован материалом generated opaque.',
                                  'Нет нового ItemTemplate/ID; пустой mapping означает будущую семью/реквизит.']}
        rows.append(result)
        save(OUT / 'assets' / (key + '.json'), result)
        print('S3B_PHASE_A_ASSET ' + json.dumps({'assetId': key, 'triangles': observed['triangles'], 'components': observed['connectedComponentsIncludingUVSplits'], 'targetAxis': axis, 'targetMeters': target}), flush=True)
        del glb, positions, indices
    for row in inventory:
        for name, ref in row['refs'].items():
            if sha(ROOT / ref['path']) != ref['sha256']:
                raise ValueError('Вход изменился во время фазы A: ' + row['assetId'] + '/' + name)
    report = {'schemaVersion': 1, 'status': 'phase-a-complete-waiting-blender-ack', 'assets': rows,
              'sourceThumbnailSheet': sheet, 'pendingREADY': pending, 'rawAndMetadataHashesUnchanged': True,
              'blenderStarted': False, 'unityStarted': False, 'activeProjectChanged': False,
              'rigFitOrWearabilityAccepted': False,
              'next': 'Ждать отдельный ACK root для одного Blender batch, 2 threads; до ACK никаких экспортов/импортов.'}
    save(OUT / 'PHASE-A.json', report)
    save(OUT / 'HANDOFF.json', {'status': report['status'], 'report': str((OUT / 'PHASE-A.json').relative_to(ROOT)),
          'assetCount': len(rows), 'pendingREADY': pending, 'rawHashesUnchanged': True,
          'sourceThumbnails': sheet, 'blenderStarted': False, 'unityStarted': False,
          'next': report['next']})
    print('S3B_PHASE_A_DONE ' + json.dumps({'assets': len(rows), 'pendingREADY': pending, 'blenderStarted': False}), flush=True)


if __name__ == '__main__':
    main()
