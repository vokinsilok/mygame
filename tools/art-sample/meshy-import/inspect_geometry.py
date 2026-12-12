"""Read-only Blender inspection of one delivered model. Outputs only under work/."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--source', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    source = args.source.resolve()
    output = args.output.resolve()
    if not source.is_relative_to(ROOT / 'assets-source/meshy'):
        raise ValueError('Source must be a delivered Meshy model')
    if not output.is_relative_to(ROOT / 'work/meshy-import/geometry') or output.exists():
        raise ValueError('Output must be a new geometry inspection directory')
    before = hashlib.file_digest(source.open('rb'), 'sha256').hexdigest()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if source.suffix.lower() == '.glb':
        bpy.ops.import_scene.gltf(filepath=str(source))
    elif source.suffix.lower() == '.fbx':
        bpy.ops.import_scene.fbx(filepath=str(source), use_anim=False)
    else:
        raise ValueError('Expected GLB or FBX')
    rows = []
    for obj in bpy.context.scene.objects:
        if obj.type != 'MESH':
            continue
        corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
        low = [min(v[i] for v in corners) for i in range(3)]
        high = [max(v[i] for v in corners) for i in range(3)]
        obj.data.calc_loop_triangles()
        rows.append({'name': obj.name, 'vertices': len(obj.data.vertices),
                     'triangles': len(obj.data.loop_triangles),
                     'boundsBlenderZUp': {'min': low, 'max': high,
                                         'size': [high[i] - low[i] for i in range(3)]},
                     'uvLayers': list(obj.data.uv_layers.keys()),
                     'materialNames': [m.name if m else None for m in obj.data.materials],
                     'hasArmatureModifier': any(m.type == 'ARMATURE' for m in obj.modifiers)})
    after = hashlib.file_digest(source.open('rb'), 'sha256').hexdigest()
    if before != after:
        raise RuntimeError('Raw source changed during inspection')
    report = {'source': str(source.relative_to(ROOT)), 'sha256': before,
              'blenderVersion': bpy.app.version_string, 'rawUnchanged': True,
              'meshObjects': rows,
              'armatures': sum(o.type == 'ARMATURE' for o in bpy.context.scene.objects),
              'images': [{'name': im.name, 'size': list(im.size), 'source': im.source}
                         for im in bpy.data.images],
              'unityVerified': False, 'rendered': False,
              'physicalDimensionsVerified': False,
              'notes': ['Imported dimensions are observations, not confirmed real-world dimensions.',
                        'Blender uses Z up; source conventions are preserved in the raw delivery.']}
    output.mkdir(parents=True)
    (output / 'GEOMETRY.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
    print('MESHY_GEOMETRY_INSPECTED ' + json.dumps({'objects': len(rows),
          'triangles': sum(r['triangles'] for r in rows), 'rawUnchanged': True,
          'unityVerified': False}))


if __name__ == '__main__':
    main()
