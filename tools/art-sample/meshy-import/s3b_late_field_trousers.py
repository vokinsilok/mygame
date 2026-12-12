"""Один поздний static display; старый S3B и gameplay mapping не меняются."""
import argparse
import hashlib
import importlib.util
import json
from pathlib import Path
import sys

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]
OUT = ROOT / 'work/meshy-import/s3b-late-field-trousers'
RAW_SHA = 'ffd0a420641e995d6e41ff1abf324a2ba3d94b9980b196b93828d1bfeb85fa4a'


def load(name):
    spec = importlib.util.spec_from_file_location(name, Path(__file__).with_name(name + '.py'))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def save(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def inputs():
    if OUT.exists():
        raise ValueError('Нужен новый late-field каталог')
    phase = load('s3b_phase_a')
    base = ROOT / 'assets-source/meshy/field_trousers/v1'
    ready = json.loads((base / 'READY.json').read_text())
    refs = {}
    for key, name in [('source', ready['source3D']), ('ready', 'READY.json'),
                      ('passport', ready.get('passport', 'PASSPORT.json')), ('delivery', ready.get('delivery', 'DELIVERY.json'))]:
        path = base / name
        refs[key] = {'path': str(path.relative_to(ROOT)), 'sha256': sha(path)}
    assert refs['source']['sha256'] == RAW_SHA
    glb = phase.stage.Glb(ROOT / refs['source']['path'], base)
    doc = glb.document
    assert len(doc['meshes']) == 1 and len(doc['meshes'][0]['primitives']) == 1
    assert not doc.get('skins') and not doc.get('animations')
    primitive = doc['meshes'][0]['primitives'][0]
    positions = phase.accessor(glb, primitive['attributes']['POSITION'])
    indices = phase.accessor(glb, primitive['indices'])
    topo = phase.topology(indices, positions)
    size = [max(positions[i::3]) - min(positions[i::3]) for i in range(3)]
    transform = {'metersPerSourceUnit': 1, 'sourceAxes': {'up': '+Y', 'forward': '+Z', 'handedness': 'right'},
                 'axisConversion': 'pending-isolated-verification', 'pivot': 'Центр основания static bounds; rig/посадка не произведены.',
                 'evidence': 'Прямое рабочее решение root: длина альтернативных полевых брюк около 0.98 м для static display; не замена Pants5 и не метрическая сертификация.',
                 'targetDimensionAxis': 'Y', 'targetDimensionMeters': .98, 'uniformScaleToTarget': .98 / size[1],
                 'physicalDimensionsVerified': False}
    request = {'schemaVersion': 1, 'assetId': 'field_trousers', 'version': 'v1', **refs, 'itemMapping': [],
               'visualUse': 'alternative-field-trousers-static-display-only', 'transform': transform,
               'provenanceStatus': {'licenseConfirmed': False, 'taskId': ready.get('taskId', 'unknown'), 'taskIdConfirmed': True}}
    save(OUT / 'REQUEST.json', request)
    target = OUT / 'staged'
    target.mkdir()
    save(target / 'REQUEST.json', request)
    phase.stage.Stage(request, target, base).run()
    row = {'assetId': 'field_trousers', 'request': str((OUT / 'REQUEST.json').relative_to(ROOT)),
           'staging': str(target.relative_to(ROOT)), 'source': refs['source'], 'itemMapping': [],
           'nodeTransformsIdentity': all(n.get('matrix', [1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]) == [1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1]
               and n.get('translation', [0,0,0]) == [0,0,0] and n.get('rotation', [0,0,0,1]) == [0,0,0,1]
               and n.get('scale', [1,1,1]) == [1,1,1] for n in doc.get('nodes', [])),
           'skins': 0, 'animations': 0, 'topology': topo, 'boundsSourceXYZ': size, 'scalePlan': transform,
           'futureLodBudgets': [30000, 10000, 3000], 'futureNormalMode': 'smooth',
           'vendorFBXPresent': (base / 'VENDOR-FBX.json').exists(),
           'sourceChoice': 'Известный GLB-only helper + weld; vendor FBX не требует нового сравнения/обработки в этом freeze.'}
    for ref in refs.values():
        assert sha(ROOT / ref['path']) == ref['sha256']
    save(OUT / 'INPUT.json', row)
    print('FIELD_INPUT_STAGED ' + json.dumps({'triangles': topo['triangles'], 'scale': transform['uniformScaleToTarget'], 'mapping': []}), flush=True)


def export():
    batch = load('s3b_prepare_batch')
    batch.NAMES['field_trousers'] = 'FieldTrousers'
    row = json.loads((OUT / 'INPUT.json').read_text())
    result = batch.prepare(row, OUT / 'prepared', 4, True)
    import bpy
    directory = OUT / 'prepared/field_trousers'
    bpy.context.scene.view_layers[0].material_override = None
    bpy.context.scene.render.filepath = str(directory / 'LOD0-back-pbr.png')
    bpy.ops.render.render(write_still=True)
    preview = json.loads((directory / 'PREVIEW.json').read_text())
    preview['images'].append('LOD0-back-pbr.png')
    save(directory / 'PREVIEW.json', preview)
    save(OUT / 'EXPORT-HANDOFF.json', result)


if __name__ == '__main__':
    args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else sys.argv[1:]
    parser = argparse.ArgumentParser()
    parser.add_argument('--export', action='store_true')
    parsed = parser.parse_args(args)
    export() if parsed.export else inputs()
