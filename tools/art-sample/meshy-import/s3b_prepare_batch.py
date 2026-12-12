"""S3B: запускать только после отдельного ACK окна Blender; одна mesh за раз."""
import argparse
from array import array
import hashlib
import json
import math
from pathlib import Path
import resource
import sys

import bmesh
import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]
SCOPE = ROOT / 'work/meshy-import/s3b'
NAMES = {'combat_boots': 'Boots', 'ratnik_trousers': 'Pants', 'ratnik_jacket': 'Torso',
         'ratnik_6b45': 'ArmorVest', 'ratnik_6b47': 'Helmet', 'pmk4': 'PMK4',
         'canister': 'Canister', 'full_gloves': 'FullGloves', 'wool_hat': 'WoolHat'}


def save(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def sha(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def peak_gib():
    rss = resource.getrusage(resource.RUSAGE_SELF).ru_maxrss
    return rss / (1024 ** 3 if sys.platform == 'darwin' else 1024 ** 2)


def active(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def bounds(obj):
    corners = [obj.matrix_world @ Vector(c) for c in obj.bound_box]
    low = [min(c[i] for c in corners) for i in range(3)]
    high = [max(c[i] for c in corners) for i in range(3)]
    return {'min': low, 'max': high, 'size': [high[i] - low[i] for i in range(3)]}


def clear_custom_normals(obj):
    active(obj)
    had = obj.data.has_custom_normals
    if had:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    if obj.data.has_custom_normals:
        raise RuntimeError('Custom normals не очищены')
    return had


def uv_summary(mesh):
    """Без Counter/set UV. Большие mesh: только ограниченная выборка, честно."""
    result = {}
    for layer in mesh.uv_layers:
        count = len(layer.data)
        sampled = count > 5_000_000
        if sampled:
            selected = sorted({round(i * (count - 1) / 4095) for i in range(min(4096, count))})
            values = array('f', (v for index in selected for v in layer.data[index].uv))
        else:
            values = array('f', [0.0]) * (count * 2)
            layer.data.foreach_get('uv', values)
        result[layer.name] = {'loopCount': count, 'summaryMode': 'sample4096' if sampled else 'ordered-stream-hash',
                             'valuesRead': len(values), 'orderedOrSampleSHA256': hashlib.sha256(memoryview(values)).hexdigest(),
                             'allReadValuesFinite': all(math.isfinite(v) for v in values),
                             'fullUVMultisetCompared': False}
        del values
    return result


def set_normals(bm, mode):
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    for face in bm.faces:
        face.smooth = True
    angle = math.radians(60)
    for edge in bm.edges:
        edge.smooth = True if mode == 'smooth' else edge.is_manifold and edge.calc_face_angle(0) <= angle
    bm.normal_update()


def bm_counts(bm, large):
    result = {'vertices': len(bm.verts), 'edges': len(bm.edges), 'faces': len(bm.faces),
              'boundaryEdges': sum(e.is_boundary for e in bm.edges),
              'nonManifoldEdgesIncludingBoundary': sum(not e.is_manifold for e in bm.edges),
              'sharpEdges': sum(not e.smooth for e in bm.edges)}
    # Для hat не создавать дополнительную Python topology/UV структуру.
    if large:
        result.update({'connectedComponents': None, 'componentCountScope': 'not-counted-large-source'})
    else:
        for vert in bm.verts:
            vert.tag = False
        components = 0
        for start in bm.verts:
            if start.tag:
                continue
            components += 1
            start.tag = True
            pending = [start]
            while pending:
                current = pending.pop()
                for edge in current.link_edges:
                    other = edge.other_vert(current)
                    if not other.tag:
                        other.tag = True
                        pending.append(other)
        result['connectedComponents'] = components
    return result


def finish_lod(obj, normal_mode):
    clear_custom_normals(obj)
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    set_normals(bm, normal_mode)
    stats = bm_counts(bm, False)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    obj.data.calc_loop_triangles()
    stats.update({'triangles': len(obj.data.loop_triangles), 'hasCustomNormals': obj.data.has_custom_normals})
    return stats


def aim(obj, target):
    obj.rotation_euler = (target - obj.location).to_track_quat('-Z', 'Y').to_euler()


def previews(output, lods):
    scene = bpy.context.scene
    for obj in lods:
        obj.hide_render = obj is not lods[0]
    measured = bounds(lods[0])
    target = (Vector(measured['min']) + Vector(measured['max'])) * .5
    extent = max(measured['size'])
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 2
    scene.render.resolution_x = 768
    scene.render.resolution_y = 768
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.world = bpy.data.worlds.new('S3B_NeutralWorld')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (.045, .055, .07, 1)
    scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .5
    scene.view_settings.view_transform = 'AgX'
    bpy.ops.object.camera_add()
    camera = bpy.context.object
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = extent * 1.22
    scene.camera = camera
    for delta, power in [((-.6, -.9, 1.5), 180), ((1, -.1, .7), 60)]:
        bpy.ops.object.light_add(type='AREA', location=target + Vector(delta) * extent)
        light = bpy.context.object
        light.data.energy = power * extent * extent
        light.data.size = extent * 1.1
        aim(light, target)
    clay = bpy.data.materials.new('S3B_SingleSidedClay')
    clay.use_nodes = True
    nodes = clay.node_tree.nodes
    nodes.clear()
    geometry = nodes.new('ShaderNodeNewGeometry')
    surface = nodes.new('ShaderNodeBsdfPrincipled')
    surface.inputs['Base Color'].default_value = (.22, .25, .28, 1)
    surface.inputs['Roughness'].default_value = .8
    transparent = nodes.new('ShaderNodeBsdfTransparent')
    mix = nodes.new('ShaderNodeMixShader')
    result = nodes.new('ShaderNodeOutputMaterial')
    links = clay.node_tree.links
    links.new(geometry.outputs['Backfacing'], mix.inputs[0])
    links.new(surface.outputs[0], mix.inputs[1])
    links.new(transparent.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], result.inputs['Surface'])
    images = []
    for view, delta in [('front', (.35, -1.8, .45)), ('back', (-.35, 1.8, .45))]:
        camera.location = target + Vector(delta) * extent
        aim(camera, target)
        for material in (['neutral', 'pbr'] if view == 'front' else ['neutral']):
            scene.view_layers[0].material_override = clay if material == 'neutral' else None
            path = output / f'LOD0-{view}-{material}.png'
            scene.render.filepath = str(path)
            bpy.ops.render.render(write_still=True)
            images.append(path.name)
    return {'images': images, 'renderer': 'Cycles CPU', 'samples': 16, 'threads': 2,
            'neutralIsSingleSided': True, 'agentVisualReviewCompleted': False, 'unityScreenshot': False}


def prepare(row, root, memory_limit, render):
    key = row['assetId']
    name = NAMES[key]
    request = json.loads((ROOT / row['request']).read_text())
    source = ROOT / request['source']['path']
    output = root / key
    if output.exists():
        raise ValueError('Готовый/частичный asset не перезаписывается: ' + key)
    if sha(source) != request['source']['sha256'] or not source.resolve().is_relative_to(ROOT / 'assets-source/meshy'):
        raise ValueError('Исходник изменился или не принадлежит Meshy: ' + key)
    if not row['nodeTransformsIdentity'] or row['skins'] or row['animations']:
        raise ValueError('Нужен адресный transform/rig план: ' + key)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(source))
    meshes = [obj for obj in bpy.context.scene.objects if obj.type == 'MESH']
    if len(meshes) != 1 or any(o.type == 'ARMATURE' for o in bpy.context.scene.objects):
        raise ValueError('Только одна static mesh: ' + key)
    obj = meshes[0]
    active(obj)
    source_size = bounds(obj)['size']
    axis = row['scalePlan']['targetDimensionAxis']
    observed = max(source_size) if axis == 'longest' else source_size[{'X': 0, 'Y': 2, 'Z': 1}[axis]]
    scale = row['scalePlan']['targetDimensionMeters'] / observed
    if abs(scale - row['scalePlan']['uniformScaleToTarget']) > .00001:
        raise ValueError('Blender/glTF metric basis расходится: ' + key)
    obj.scale *= scale
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    measured = bounds(obj)
    obj.location -= Vector(((measured['min'][0] + measured['max'][0]) / 2,
                            (measured['min'][1] + measured['max'][1]) / 2, measured['min'][2]))
    bpy.context.view_layer.update()
    custom_removed = clear_custom_normals(obj)
    uv_before = uv_summary(obj.data)
    normal_mode = 'smooth' if row['futureNormalMode'] == 'smooth' else 'angle60'
    large = row['topology']['triangles'] > 2_000_000
    # Единственная большая BMesh. Никаких topology-copy/set/UV Counter.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.00002)
    set_normals(bm, normal_mode)
    welded = bm_counts(bm, large)
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    uv_after = uv_summary(obj.data)
    if set(uv_before) != set(uv_after) or any(not x['allReadValuesFinite'] for x in uv_after.values()):
        raise RuntimeError('UV layers/finite summary не сохранены: ' + key)
    if peak_gib() > memory_limit:
        raise RuntimeError('Memory guard после weld: ' + key)
    output.mkdir(parents=True)
    for index, material in enumerate(obj.data.materials):
        material.name = name + '_M' + str(index)
    parent = bpy.data.objects.new(name + '_StaticSource', None)
    bpy.context.scene.collection.objects.link(parent)
    obj.parent = parent
    lods, lod_rows = [], []
    previous = obj
    for index, budget in enumerate(row['futureLodBudgets']):
        # LOD0 использует welded object на месте. Дальнейшие копии уже малы.
        lod = previous if index == 0 else previous.copy()
        if index:
            lod.data = previous.data.copy()
            bpy.context.scene.collection.objects.link(lod)
        lod.name = name + '_LOD' + str(index)
        active(lod)
        lod.data.calc_loop_triangles()
        initial = len(lod.data.loop_triangles)
        if initial > budget:
            modifier = lod.modifiers.new('S3B_WeldedLOD', 'DECIMATE')
            modifier.ratio = budget / initial
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        stats = finish_lod(lod, normal_mode)
        lod_rows.append({'name': lod.name, 'budget': budget, 'topology': stats,
                         'boundsBlenderZUpMeters': bounds(lod), 'visualQualityVerified': False})
        lods.append(lod)
        previous = lod
    if peak_gib() > memory_limit:
        raise RuntimeError('Memory guard после LOD: ' + key)
    bpy.ops.object.select_all(action='SELECT')
    fbx = output / (name + '_StaticLODs.fbx')
    bpy.ops.export_scene.fbx(filepath=str(fbx), use_selection=True, object_types={'MESH', 'EMPTY'},
                             axis_forward='-Z', axis_up='Y', global_scale=1, apply_unit_scale=True,
                             bake_anim=False, add_leaf_bones=False, path_mode='STRIP', embed_textures=False,
                             mesh_smooth_type='FACE')
    for image in bpy.data.images:
        if image.has_data and image.packed_file is None:
            image.pack()
    blend = output / (name + '_StaticLODs.blend')
    bpy.ops.wm.save_as_mainfile(filepath=str(blend))
    material_rows = json.loads((ROOT / row['staging'] / 'MATERIALS.json').read_text())['materials']
    remap = [{'fbxMaterialName': m.name, 'gltfMaterialIndex': i, 'pbrSource': material_rows[i]}
             for i, m in enumerate(lods[0].data.materials)]
    report = {'assetId': key, 'status': 'derived-static-awaiting-visual-review', 'source': request['source'],
              'itemMapping': row['itemMapping'], 'fbx': fbx.name, 'fbxSHA256': sha(fbx),
              'blend': blend.name, 'blendSHA256': sha(blend), 'scalePlan': row['scalePlan'],
              'uniformScaleApplied': scale, 'normalMode': normal_mode, 'sharpAngleDegrees': 60 if normal_mode != 'smooth' else None,
              'weldDistanceMeters': .00002, 'topologyBefore': row['topology'], 'weldedBeforeLOD': welded,
              'customNormalsRemovedBeforeWeld': custom_removed, 'uvBefore': uv_before, 'uvAfterWeld': uv_after,
              'uvReunwrap': False, 'fullUVMultisetCompared': False, 'lods': lod_rows,
              'materialRemap': remap, 'pbrManifest': str((ROOT / row['staging'] / 'MATERIALS.json').relative_to(ROOT)),
              'fbxAxes': {'forward': '-Z', 'up': 'Y'}, 'rawUnchanged': sha(source) == request['source']['sha256'],
              'peakProcessGiB': peak_gib(), 'wearableRigFitVerified': False, 'unityVerified': False,
              'inGameVerified': False, 'ownerAccepted': False,
              'limitations': ['Только static icon/held/world; rig/носимость не произведены.',
                              'UV сохранены оператором BMesh; для large source лишь ограниченная summary, не full multiset proof.',
                              'Mixed source пока использует общий angle60, не семантическое разделение материалов/панелей.',
                              'LOD0 из welded source, LOD1/2 последовательно из предыдущего LOD для ограничения RAM.']}
    save(output / 'PREPARED.json', report)
    if render:
        save(output / 'PREVIEW.json', previews(output, lods))
    if sha(source) != request['source']['sha256']:
        raise RuntimeError('Raw изменился: ' + key)
    print('S3B_PREPARED ' + json.dumps({'assetId': key, 'triangles': [r['topology']['triangles'] for r in lod_rows], 'peakGiB': peak_gib(), 'unityVerified': False}), flush=True)
    return {'assetId': key, 'prepared': str((output / 'PREPARED.json').relative_to(ROOT)),
            'preview': str((output / 'PREVIEW.json').relative_to(ROOT)) if render else None,
            'fbxSHA256': report['fbxSHA256'], 'rawUnchanged': report['rawUnchanged']}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--phase-a', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    parser.add_argument('--ack-blender-window', action='store_true')
    parser.add_argument('--memory-limit-gib', type=float, default=14)
    parser.add_argument('--skip-render', action='store_true')
    parser.add_argument('--only', nargs='*', choices=list(NAMES))
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    if not args.ack_blender_window:
        raise ValueError('Нужен отдельный явный ACK root на Blender окно')
    manifest, output = args.phase_a.resolve(), args.output.resolve()
    if not manifest.is_relative_to(SCOPE) or not output.is_relative_to(SCOPE) or output.exists():
        raise ValueError('Только новый output внутри work/meshy-import/s3b')
    batch = json.loads(manifest.read_text())
    output.mkdir(parents=True)
    rows = []
    for row in batch['assets']:
        if args.only and row['assetId'] not in args.only:
            continue
        try:
            rows.append(prepare(row, output, args.memory_limit_gib, not args.skip_render))
        except Exception as error:
            save(output / 'BATCH-FAILED.json', {'assetId': row['assetId'], 'error': str(error), 'completed': rows,
                                              'peakGiB': peak_gib(), 'unityVerified': False})
            raise
    save(output / 'BATCH-HANDOFF.json', {'status': 'derived-batch-awaiting-visual-and-unity-review',
          'assets': rows, 'threads': 2, 'peakGiB': peak_gib(), 'unityVerified': False, 'wearableRigFitVerified': False})


if __name__ == '__main__':
    main()
