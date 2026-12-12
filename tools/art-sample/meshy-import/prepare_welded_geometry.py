"""Отдельная сваренная производная Medkit: raw/PBR и старый экспорт не меняются."""
import argparse
from collections import Counter
from array import array
import hashlib
import json
from pathlib import Path
import struct
import sys

import bmesh
import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def save_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def active(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def bounds(obj):
    points = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    low = [min(p[i] for p in points) for i in range(3)]
    high = [max(p[i] for p in points) for i in range(3)]
    return {'min': low, 'max': high, 'size': [high[i] - low[i] for i in range(3)]}


def attributes(mesh):
    return [{'name': a.name, 'type': a.data_type, 'domain': a.domain} for a in mesh.attributes]


def uv_snapshot(mesh):
    result = {}
    for layer in mesh.uv_layers:
        values = array('f', [0.0]) * (len(layer.data) * 2)
        layer.data.foreach_get('uv', values)
        pairs = Counter(struct.pack('<ff', values[i], values[i + 1]) for i in range(0, len(values), 2))
        result[layer.name] = pairs
    return result


def uv_summary(value):
    result = {}
    for name, pairs in value.items():
        digest = hashlib.sha256()
        for key, count in sorted(pairs.items()):
            digest.update(key)
            digest.update(struct.pack('<Q', count))
        result[name] = {'loopCount': sum(pairs.values()), 'uniquePairs': len(pairs), 'multisetSHA256': digest.hexdigest()}
    return result


def topology(mesh, distance):
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.verts.ensure_lookup_table()
    seen = set()
    sizes = []
    for start in bm.verts:
        if start.index in seen:
            continue
        pending = [start]
        seen.add(start.index)
        count = 0
        while pending:
            current = pending.pop()
            count += 1
            for edge in current.link_edges:
                other = edge.other_vert(current)
                if other.index not in seen:
                    seen.add(other.index)
                    pending.append(other)
        sizes.append(count)
    unique_positions = set(tuple(v.co) for v in bm.verts)
    close = bmesh.ops.find_doubles(bm, verts=list(bm.verts), dist=distance)['targetmap']
    mesh.calc_loop_triangles()
    result = {'vertices': len(bm.verts), 'edges': len(bm.edges), 'faces': len(bm.faces),
              'triangles': len(mesh.loop_triangles), 'connectedComponents': len(sizes),
              'largestComponentVertices': sorted(sizes, reverse=True)[:10],
              'boundaryEdges': sum(e.is_boundary for e in bm.edges),
              'wireEdges': sum(e.is_wire for e in bm.edges),
              'nonManifoldEdgesIncludingBoundary': sum(not e.is_manifold for e in bm.edges),
              'exactDuplicatePositions': len(bm.verts) - len(unique_positions),
              'mergeCandidatesAtDistance': len(close), 'distanceMeters': distance,
              'hasCustomNormals': mesh.has_custom_normals,
              'smoothFaces': sum(p.use_smooth for p in mesh.polygons)}
    bm.free()
    return result


def clear_custom_normals(obj):
    active(obj)
    before = {'hasCustomNormals': obj.data.has_custom_normals, 'attributes': attributes(obj.data)}
    if obj.data.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    if obj.data.has_custom_normals:
        raise RuntimeError('Custom split normals остались; decimate остановлен')
    return {'before': before, 'after': {'hasCustomNormals': obj.data.has_custom_normals, 'attributes': attributes(obj.data)}}


def recalc_smooth(obj):
    clear_custom_normals(obj)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()
    for polygon in obj.data.polygons:
        polygon.use_smooth = True
    obj.data.update()
    if obj.data.has_custom_normals:
        raise RuntimeError('Старые custom normals не должны пережить пересчёт')


def aim(obj, target):
    obj.rotation_euler = (target - obj.location).to_track_quat('-Z', 'Y').to_euler()


def setup_preview(scene, extent, target):
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 2
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 768
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new('NeutralGeometryReview')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (.035, .045, .06, 1)
    scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .35
    scene.view_settings.view_transform = 'AgX'
    bpy.ops.object.camera_add(location=target + Vector((.4, -1.8, .48)) * extent)
    camera = bpy.context.object
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = extent * 1.18
    scene.camera = camera
    aim(camera, target)
    for name, delta, power in [('Key', (-.6, -.9, 1.5), 22), ('Fill', (1.0, -.1, .7), 8)]:
        bpy.ops.object.light_add(type='AREA', location=target + Vector(delta) * extent)
        light = bpy.context.object
        light.name = name
        light.data.energy = power
        light.data.size = extent * 1.1
        aim(light, target)
    material = bpy.data.materials.new('NeutralSingleSidedGeometryReview')
    material.use_nodes = True
    nodes = material.node_tree.nodes
    nodes.clear()
    geometry = nodes.new('ShaderNodeNewGeometry')
    surface = nodes.new('ShaderNodeBsdfPrincipled')
    surface.inputs['Base Color'].default_value = (.38, .43, .48, 1)
    surface.inputs['Roughness'].default_value = .75
    transparent = nodes.new('ShaderNodeBsdfTransparent')
    mix = nodes.new('ShaderNodeMixShader')
    output = nodes.new('ShaderNodeOutputMaterial')
    links = material.node_tree.links
    links.new(geometry.outputs['Backfacing'], mix.inputs[0])
    links.new(surface.outputs[0], mix.inputs[1])
    links.new(transparent.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], output.inputs['Surface'])
    scene.view_layers[0].material_override = material
    return camera


def render_review(output, good, old_blend):
    scene = bpy.context.scene
    with bpy.data.libraries.load(str(old_blend), link=False) as (available, selected):
        selected.objects = [name for name in available.objects if name == 'Medkit_LOD0']
    baseline = selected.objects[0]
    if baseline is None:
        raise RuntimeError('Не найден прежний LOD0 для честного сравнения')
    scene.collection.objects.link(baseline)
    baseline.parent = None
    baseline.name = 'OldBad8k_LOD0_ComparisonOnly'
    for obj in scene.objects:
        if obj.type == 'MESH':
            obj.hide_render = obj not in (good, baseline)
    measured = bounds(good)
    low, high = Vector(measured['min']), Vector(measured['max'])
    target, extent = (low + high) * .5, max(high - low)
    camera = setup_preview(scene, extent, target)
    images = []
    for view, delta in [('front', (.4, -1.8, .48)), ('back', (-.4, 1.8, .48))]:
        camera.location = target + Vector(delta) * extent
        aim(camera, target)
        for label, visible in [('old-bad-8k', baseline), ('welded-20k', good)]:
            good.hide_render = visible is not good
            baseline.hide_render = visible is not baseline
            name = f'{label}-{view}-neutral.png'
            scene.render.filepath = str(output / name)
            bpy.ops.render.render(write_still=True)
            images.append({'file': name, 'model': visible.name, 'view': view})
    good.hide_render = False
    bpy.data.objects.remove(baseline, do_unlink=True)
    return {'renderer': 'Blender Cycles CPU', 'threads': 2, 'samples': 16,
            'singleSidedNeutralOverride': True, 'sameCameraLightsPerView': True,
            'images': images, 'unityScreenshot': False, 'humanVisualReviewCompleted': False}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--source', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--baseline-blend', type=Path, required=True)
    parser.add_argument('--name', default='Medkit')
    parser.add_argument('--length-meters', type=float, default=.22)
    parser.add_argument('--weld-distance', type=float, default=.00002)
    parser.add_argument('--lod-triangles', type=int, nargs=3, default=[20000, 6000, 1500])
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    source, output, old = args.source.resolve(), args.output.resolve(), args.baseline_blend.resolve()
    if not source.is_relative_to(ROOT / 'assets-source/meshy') or not old.is_relative_to(ROOT / 'work/meshy-import/prepared'):
        raise ValueError('Ожидаются поставка Meshy и прежняя производная')
    if output != ROOT / 'work/meshy-import/prepared/medical_pouch-welded-v1' or output.exists():
        raise ValueError('Нужен новый назначенный welded-каталог')
    if not .00001 <= args.weld_distance <= .00003:
        raise ValueError('Допустимы только 10–30 микрон')
    source_hash, old_hash = sha(source), sha(old)
    if source_hash != 'a74cfe85bf7dff7a7a839fb336344cfed6c34380b2d5962c44a8d798f95cb55a':
        raise ValueError('Raw SHA отличается от зафиксированной поставки')
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    meshes = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    if len(meshes) != 1 or any(o.type == 'ARMATURE' for o in bpy.context.scene.objects):
        raise ValueError('Поддерживается только одна статическая mesh')
    obj = meshes[0]
    initial = bounds(obj)
    scale = args.length_meters / max(initial['size'])
    active(obj)
    obj.scale *= scale
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    measured = bounds(obj)
    obj.location -= Vector(((measured['min'][0] + measured['max'][0]) / 2,
                            (measured['min'][1] + measured['max'][1]) / 2, measured['min'][2]))
    bpy.context.view_layer.update()
    before = topology(obj.data, args.weld_distance)
    before_uv = uv_snapshot(obj.data)
    normal_clear = clear_custom_normals(obj)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=args.weld_distance)
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    bm.normal_update()
    bm.to_mesh(obj.data)
    bm.free()
    recalc_smooth(obj)
    after = topology(obj.data, args.weld_distance)
    after_uv = uv_snapshot(obj.data)
    preserved = set(before_uv) == set(after_uv) and all(
        all(count <= before_uv[name].get(pair, 0) for pair, count in pairs.items())
        for name, pairs in after_uv.items())
    if not preserved:
        raise RuntimeError('После weld появились новые UV loop значения; нужен разбор')
    output.mkdir(parents=True)
    weld_report = {'blenderVersion': bpy.app.version_string, 'distanceMeters': args.weld_distance,
                   'before': before, 'after': after, 'customNormals': normal_clear,
                   'uvBefore': uv_summary(before_uv), 'uvAfter': uv_summary(after_uv),
                   'uvSurvivingLoopValuesPreserved': preserved, 'uvReunwrap': False}
    save_json(output / 'WELD.json', weld_report)
    print('WELD_TOPOLOGY ' + json.dumps({'before': before, 'after': after, 'uvPreserved': preserved}), flush=True)
    del before_uv, after_uv
    for index, material in enumerate(obj.data.materials):
        material.name = args.name + '_M' + str(index)
    parent = bpy.data.objects.new(args.name + '_WeldedSource', None)
    bpy.context.scene.collection.objects.link(parent)
    lods, instances = [], []
    source_triangles = after['triangles']
    for index, budget in enumerate(args.lod_triangles):
        lod = obj.copy()
        lod.data = obj.data.copy()
        bpy.context.scene.collection.objects.link(lod)
        lod.name = args.name + '_LOD' + str(index)
        lod.parent = parent
        active(lod)
        if source_triangles > budget:
            modifier = lod.modifiers.new('WeldedLOD', 'DECIMATE')
            modifier.ratio = budget / source_triangles
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        recalc_smooth(lod)
        lods.append({'name': lod.name, 'budget': budget, 'topology': topology(lod.data, args.weld_distance),
                     'boundsBlenderZUpMeters': bounds(lod), 'visualQualityVerified': False})
        instances.append(lod)
    bpy.data.objects.remove(obj, do_unlink=True)
    bpy.ops.object.select_all(action='SELECT')
    fbx = output / (args.name + '_WeldedLODs.fbx')
    bpy.ops.export_scene.fbx(filepath=str(fbx), use_selection=True, object_types={'MESH', 'EMPTY'},
                             axis_forward='-Z', axis_up='Y', global_scale=1, apply_unit_scale=True,
                             bake_anim=False, add_leaf_bones=False, path_mode='STRIP', embed_textures=False,
                             mesh_smooth_type='FACE')
    for image in bpy.data.images:
        if image.has_data and image.packed_file is None:
            image.pack()
    blend = output / (args.name + '_WeldedLODs.blend')
    bpy.ops.wm.save_as_mainfile(filepath=str(blend))
    report = {'source': str(source.relative_to(ROOT)), 'sourceSHA256': source_hash,
              'rawUnchanged': sha(source) == source_hash, 'oldBadBlend': str(old.relative_to(ROOT)),
              'oldBadBlendSHA256': old_hash, 'oldBadUnchanged': sha(old) == old_hash,
              'lengthMeters': args.length_meters, 'dimensionEvidence': 'Утверждённый references-v2: 22×15×8 см; longest 0.22 м.',
              'uniformScaleApplied': scale, 'weld': 'WELD.json', 'lods': lods,
              'fbx': fbx.name, 'fbxSHA256': sha(fbx), 'blend': blend.name, 'blendSHA256': sha(blend),
              'fbxAxes': {'forward': '-Z', 'up': 'Y'},
              'materialRemap': [{'name': m.name, 'gltfMaterialIndex': i} for i, m in enumerate(instances[0].data.materials)],
              'unityVerified': False, 'inGameVerified': False, 'ownerAccepted': False,
              'limitations': ['Single-sided neutral preview изолирует геометрию; это не проверка PBR/Unity.',
                              'LOD и culling требуют игрового просмотра; manifold counts не доказывают качество.',
                              'Normals пересчитаны снаружи; UV loops сохранены без re-unwrap.']}
    save_json(output / 'PREPARED.json', report)
    preview = render_review(output, instances[0], old)
    save_json(output / 'PREVIEW.json', preview)
    if sha(source) != source_hash or sha(old) != old_hash:
        raise RuntimeError('Raw либо прежний bad blend изменились')
    print('MESHY_WELDED_PREPARED ' + json.dumps({'lodTriangles': [x['topology']['triangles'] for x in lods],
                                              'rawUnchanged': True, 'oldBadUnchanged': True}), flush=True)


if __name__ == '__main__':
    main()
