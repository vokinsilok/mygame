"""Адресный repair только производного PMK4 LOD0, с явным ROI control."""
import argparse
from array import array
import hashlib
import importlib.util
import json
from pathlib import Path
import sys
import time

import bmesh
import bpy
from mathutils import Vector

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]
SCOPE = ROOT / 'work/meshy-import/s3b'
spec = importlib.util.spec_from_file_location('s3b_batch_functions', Path(__file__).with_name('s3b_prepare_batch.py'))
batch = importlib.util.module_from_spec(spec)
spec.loader.exec_module(batch)


def save(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def boundary_groups(bm, obj):
    edges = {e for e in bm.edges if e.is_boundary}
    groups = []
    while edges:
        start = edges.pop()
        found, pending, vertices = [start], list(start.verts), set(start.verts)
        while pending:
            vert = pending.pop()
            for edge in vert.link_edges:
                if edge in edges:
                    edges.remove(edge)
                    found.append(edge)
                    other = edge.other_vert(vert)
                    if other not in vertices:
                        vertices.add(other)
                        pending.append(other)
        points = [obj.matrix_world @ v.co for v in vertices]
        low = [min(p[i] for p in points) for i in range(3)]
        high = [max(p[i] for p in points) for i in range(3)]
        groups.append({'id': len(groups), 'edgeIndices': [e.index for e in found],
                       'edges': len(found), 'vertices': len(vertices),
                       'closedSimpleLoop': all(sum(e in found for e in v.link_edges) == 2 for v in vertices),
                       'boundsBlenderZUp': {'min': low, 'max': high, 'size': [high[i] - low[i] for i in range(3)]},
                       'perimeterMeters': sum(e.calc_length() for e in found)})
    return groups


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    output = args.output.resolve()
    if output != SCOPE / 'prepared/pmk4-repaired-v2' or (output.exists() and any(p.name not in {'ATTEMPT-1.json', 'ATTEMPT-1-BLOCKER.json'} for p in output.iterdir())):
        raise ValueError('Нужен новый назначенный v2 каталог')
    source = SCOPE / 'prepared/pmk4/PMK4_StaticLODs.blend'
    source_hash = batch.sha(source)
    output.mkdir(parents=True, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False)
    original = bpy.data.objects['PMK4_LOD0']
    for obj in list(bpy.context.scene.objects):
        if obj.type == 'MESH' and obj != original:
            bpy.data.objects.remove(obj, do_unlink=True)
    batch.active(original)
    bm = bmesh.new()
    bm.from_mesh(original.data)
    bm.faces.ensure_lookup_table()
    bm.edges.ensure_lookup_table()
    bm.verts.ensure_lookup_table()
    before = batch.bm_counts(bm, False)
    groups = boundary_groups(bm, original)
    uv_layer = bm.loops.layers.uv.active
    material = original.data.materials[0]
    shader = next(n for n in material.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    image = shader.inputs['Base Color'].links[0].from_node.image
    width, height = image.size
    if width * height > 4096 * 4096:
        raise RuntimeError('ROI sampler requires bounded image <=4K; no large allocation')
    pixels = array('f', [0.0]) * len(image.pixels)
    image.pixels.foreach_get(pixels)
    faces = []
    for face in bm.faces:
        center = original.matrix_world @ face.calc_center_median()
        normal = original.matrix_world.to_3x3() @ face.normal
        uv = sum((loop[uv_layer].uv for loop in face.loops), Vector((0, 0))) / len(face.loops)
        x, y = min(width - 1, max(0, int(uv.x * width))), min(height - 1, max(0, int(uv.y * height)))
        pixel = 4 * (y * width + x)
        rgb = [pixels[pixel + k] for k in range(3)]
        # Сохраняется вся геометрия анализа, без автоматического semantic repair.
        faces.append({'id': face.index, 'center': list(center), 'normal': list(normal),
                      'uv': list(uv), 'rgb': rgb, 'luma': sum(rgb) / 3})
    del pixels
    save(output / 'ROI-ANALYSIS.json', {'source': str(source.relative_to(ROOT)), 'sourceSHA256': source_hash,
          'bounds': batch.bounds(original), 'topologyBefore': before, 'boundaryGroups': groups,
          'faces': faces, 'units': 'meters Blender Z up', 'activeMesh': original.name})
    print('PMK4_ROI_ANALYSIS_READY', flush=True)
    control_path = output / 'ROI-CONTROL.json'
    deadline = time.monotonic() + 300
    while not control_path.exists() and time.monotonic() < deadline:
        time.sleep(.5)
    if not control_path.exists():
        raise RuntimeError('Нет надёжного ROI control за 300с; repair не выполнялся')
    control = json.loads(control_path.read_text())
    if control.get('status') != 'apply-reviewed-roi' or not control.get('lensFaceIndices'):
        save(output / 'BLOCKER.json', control)
        bm.free()
        print('PMK4_SEMANTIC_ROI_BLOCKER', flush=True)
        return
    chosen = set(control['lensFaceIndices'])
    fill_groups = [groups[i] for i in control['fillBoundaryGroupIds']]
    if not fill_groups or any(not g['closedSimpleLoop'] or g['perimeterMeters'] > .12 or max(g['boundsBlenderZUp']['size']) > .05 for g in fill_groups):
        raise ValueError('Нельзя закрыть неподтверждённую/большую aperture')
    # Только отдельный материал линзы; остальные faces остаются корпусом.
    rubber = material.copy()
    rubber.name = 'PMK4_Rubber_M0'
    original.data.materials[0] = rubber
    rubber_shader = next(n for n in rubber.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
    for link in list(rubber_shader.inputs['Metallic'].links):
        rubber.node_tree.links.remove(link)
    rubber_shader.inputs['Metallic'].default_value = 0
    glass = bpy.data.materials.new('PMK4_Visor_M1')
    glass.use_nodes = True
    glass_shader = glass.node_tree.nodes.get('Principled BSDF')
    glass_shader.inputs['Base Color'].default_value = (.80, .90, .95, 1)
    glass_shader.inputs['Metallic'].default_value = 0
    glass_shader.inputs['Roughness'].default_value = .06
    glass_shader.inputs['Transmission Weight'].default_value = 1
    glass_shader.inputs['IOR'].default_value = 1.47
    original.data.materials.append(glass)
    for face in bm.faces:
        face.material_index = 1 if face.index in chosen else 0
    new_faces = []
    for group in fill_groups:
        bm.edges.ensure_lookup_table()
        edges = [bm.edges[i] for i in group['edgeIndices']]
        edge_uv = {}
        for edge in edges:
            for vert in edge.verts:
                loops = [loop for face in vert.link_faces for loop in face.loops if loop.vert == vert]
                edge_uv[vert] = sum((loop[uv_layer].uv.copy() for loop in loops), Vector((0, 0))) / len(loops)
        made = bmesh.ops.holes_fill(bm, edges=edges, sides=len(edges))['faces']
        for face in made:
            face.material_index = 1
            face.smooth = True
            for loop in face.loops:
                loop[uv_layer].uv = edge_uv[loop.vert]
        new_faces.extend(made)
    bmesh.ops.triangulate(bm, faces=new_faces)
    batch.set_normals(bm, 'smooth')
    after = batch.bm_counts(bm, False)
    bm.to_mesh(original.data)
    bm.free()
    original.data.update()
    # Сохраняются исходные UV существующих faces; UV новых patch faces
    # интерполированы только из граничных loops, без re-unwrap.
    lods, rows = [], []
    previous = original
    for index, budget in enumerate((18000, 6000, 1800)):
        lod = previous if index == 0 else previous.copy()
        if index:
            lod.data = previous.data.copy()
            bpy.context.scene.collection.objects.link(lod)
        lod.name = 'PMK4_LOD' + str(index)
        batch.active(lod)
        lod.data.calc_loop_triangles()
        initial = len(lod.data.loop_triangles)
        if index and initial > budget:
            modifier = lod.modifiers.new('RepairedLOD', 'DECIMATE')
            modifier.ratio = budget / initial
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
        stats = batch.finish_lod(lod, 'smooth')
        rows.append({'name': lod.name, 'budget': budget, 'topology': stats, 'bounds': batch.bounds(lod)})
        lods.append(lod)
        previous = lod
    bpy.ops.object.select_all(action='SELECT')
    fbx = output / 'PMK4_RepairedLODs.fbx'
    bpy.ops.export_scene.fbx(filepath=str(fbx), use_selection=True, object_types={'MESH', 'EMPTY'},
          axis_forward='-Z', axis_up='Y', global_scale=1, apply_unit_scale=True, bake_anim=False,
          add_leaf_bones=False, path_mode='STRIP', embed_textures=False, mesh_smooth_type='FACE')
    blend = output / 'PMK4_RepairedLODs.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(blend))
    save(output / 'REPAIR.json', {'status': 'derived-repair-awaiting-preview-review',
          'source': str(source.relative_to(ROOT)), 'sourceSHA256': source_hash, 'topologyBefore': before,
          'topologyAfterPatchBeforeLod': after, 'filledBoundaryGroupIds': control['fillBoundaryGroupIds'],
          'lensOriginalFaces': len(chosen), 'newPatchFacesBeforeTriangulation': len(new_faces),
          'roi': control['roi'], 'uvReunwrap': False, 'newFaceUV': 'boundary-loop interpolation',
          'lods': rows, 'fbx': fbx.name, 'fbxSHA256': batch.sha(fbx), 'blend': blend.name,
          'blendSHA256': batch.sha(blend), 'materials': ['PMK4_Rubber_M0', 'PMK4_Visor_M1'],
          'sourceV1Unchanged': batch.sha(source) == source_hash, 'unityVerified': False})
    preview = batch.previews(output, lods)
    bpy.context.scene.view_layers[0].material_override = None
    bpy.context.scene.render.filepath = str(output / 'LOD0-back-pbr.png')
    bpy.ops.render.render(write_still=True)
    preview['images'].append('LOD0-back-pbr.png')
    save(output / 'PREVIEW.json', preview)
    print('PMK4_REPAIR_PREPARED ' + json.dumps({'triangles': [r['topology']['triangles'] for r in rows],
          'boundaryBefore': before['boundaryEdges'], 'boundaryAfter': after['boundaryEdges'],
          'sourceV1Unchanged': batch.sha(source) == source_hash}), flush=True)


if __name__ == '__main__':
    main()
