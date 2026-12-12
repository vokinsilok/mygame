"""Produce a derived static FBX/LOD source; never alter raw or the active Unity project."""
import argparse
import hashlib
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def bounds(obj):
    points = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    return ([min(p[i] for p in points) for i in range(3)],
            [max(p[i] for p in points) for i in range(3)])


def triangles(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--source', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--name', required=True)
    parser.add_argument('--length-meters', type=float, required=True)
    parser.add_argument('--dimension-evidence', required=True)
    parser.add_argument('--lod-triangles', type=int, nargs=3, default=[40000, 12000, 3000])
    parser.add_argument('--allow-raw-seam-decimation', action='store_true',
                        help='Historical reproduction only; UV-split sources need a reviewed weld before production LODs')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    source, output = args.source.resolve(), args.output.resolve()
    if not source.is_relative_to(ROOT / 'assets-source/meshy'):
        raise ValueError('Expected a delivered Meshy source')
    if not output.is_relative_to(ROOT / 'work/meshy-import/prepared') or output.exists():
        raise ValueError('Expected a new derived output directory')
    if not args.name.replace('_', '').isalnum() or not .01 < args.length_meters < 100:
        raise ValueError('Invalid explicit name/length')
    if not (args.lod_triangles[0] > args.lod_triangles[1] > args.lod_triangles[2] > 0):
        raise ValueError('LOD budgets must decrease')
    before = sha(source)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if len(meshes) != 1 or any(o.type == 'ARMATURE' for o in bpy.context.scene.objects):
        raise ValueError('This preparation handles one static mesh, not rigs/assemblies')
    original = meshes[0]
    low, high = bounds(original)
    size = [high[i] - low[i] for i in range(3)]
    length_axis = max(range(3), key=lambda i: size[i])
    scale = args.length_meters / size[length_axis]
    original.scale *= scale
    bpy.context.view_layer.objects.active = original
    bpy.ops.object.select_all(action='DESELECT')
    original.select_set(True)
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    # GLB splits vertices at UV seams. Collapsing those disconnected islands can
    # tear a smooth source into triangles; Medkit exposed this in actual Unity.
    positions = [(round(v.co.x, 7), round(v.co.y, 7), round(v.co.z, 7))
                 for v in original.data.vertices]
    duplicates = len(positions) - len(set(positions))
    if duplicates and not args.allow_raw_seam_decimation:
        raise ValueError(f'UV_SPLIT_SOURCE_REQUIRES_REVIEWED_WELD: {duplicates} coincident vertices; '
                         'use the welded geometry pipeline with UV-preserving normals policy. '
                         '--allow-raw-seam-decimation is only for reproducing old evidence.')
    low, high = bounds(original)
    original.location -= Vector(((low[0] + high[0]) / 2, (low[1] + high[1]) / 2, low[2]))
    bpy.context.view_layer.update()
    for index, material in enumerate(original.data.materials):
        material.name = args.name + '_M' + str(index)
    parent = bpy.data.objects.new(args.name + '_StaticSource', None)
    bpy.context.scene.collection.objects.link(parent)
    rows = []
    initial_triangles = triangles(original)
    for index, budget in enumerate(args.lod_triangles):
        obj = original.copy()
        obj.data = original.data.copy()
        bpy.context.scene.collection.objects.link(obj)
        obj.name = args.name + '_LOD' + str(index)
        obj.parent = parent
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.select_all(action='DESELECT')
        obj.select_set(True)
        if initial_triangles > budget:
            modifier = obj.modifiers.new('DerivedLOD', 'DECIMATE')
            modifier.ratio = budget / initial_triangles
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        lo, hi = bounds(obj)
        rows.append({'name': obj.name, 'triangles': triangles(obj), 'budget': budget,
                     'boundsBlenderZUp': {'min': lo, 'max': hi},
                     'visualQualityVerified': False})
    bpy.data.objects.remove(original, do_unlink=True)
    output.mkdir(parents=True)
    fbx = output / (args.name + '_StaticLODs.fbx')
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.export_scene.fbx(filepath=str(fbx), use_selection=True, object_types={'MESH', 'EMPTY'},
                             axis_forward='-Z', axis_up='Y', global_scale=1,
                             apply_unit_scale=True, bake_anim=False, add_leaf_bones=False,
                             path_mode='STRIP', embed_textures=False)
    for image in bpy.data.images:
        if image.has_data and image.packed_file is None:
            image.pack()
    bpy.ops.wm.save_as_mainfile(filepath=str(output / (args.name + '_StaticLODs.blend')))
    if sha(source) != before:
        raise RuntimeError('Raw source changed')
    report = {'source': str(source.relative_to(ROOT)), 'sourceSHA256': before,
              'rawUnchanged': True, 'initialTriangles': initial_triangles,
              'lengthMeters': args.length_meters, 'dimensionEvidence': args.dimension_evidence,
              'uniformScaleApplied': scale, 'longestBlenderAxis': 'XYZ'[length_axis],
              'pivot': 'bottom centre of imported bounds, not a calibrated weapon grip',
              'lods': rows, 'fbx': fbx.name, 'fbxSHA256': sha(fbx),
              'fbxAxes': {'forward': '-Z', 'up': 'Y'},
              'materialRemap': [{'name': m.name, 'gltfMaterialIndex': i}
                                for i, m in enumerate(bpy.data.materials)],
              'unityVerified': False, 'inGameVerified': False,
              'limitations': ['Static source: moving parts, grips and muzzle are not separated/calibrated.',
                              'Decimation requires visual inspection; triangle count does not prove quality.',
                              'Unity material binding/culling and axis verification are still required.']}
    (output / 'PREPARED.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
    print('MESHY_STATIC_SOURCE_PREPARED ' + json.dumps({'triangles': [r['triangles'] for r in rows],
          'rawUnchanged': True, 'unityVerified': False}))


if __name__ == '__main__':
    main()
