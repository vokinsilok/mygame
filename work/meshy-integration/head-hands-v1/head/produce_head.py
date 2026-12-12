"""Head-only Meshy derivative. Run with portable Blender, --threads 2.

Writes only a new directory below this script. The delivered raw is read-only.
Blender coordinates: +Z up, -Y face. Export GLB coordinates: +Y up, +Z face.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import resource
import shutil
import sys

import bmesh
import bpy
from mathutils import Vector
from mathutils.kdtree import KDTree

ROOT = Path(__file__).resolve().parents[4]
SCOPE = Path(__file__).resolve().parent
SOURCE = ROOT / 'assets-source/meshy/base_male/v1'
RAW = SOURCE / 'raw/base_male-original.glb'
RAW_SHA = 'f55ae73a30bcae39797c4326d9b8d1f0d1d38fa95fcf2378d41b718cc221ff97'


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def active(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.hide_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def triangles(obj):
    obj.data.calc_loop_triangles()
    return len(obj.data.loop_triangles)


def measure(obj):
    coords = [obj.matrix_world @ v.co for v in obj.data.vertices]
    # Blender -> canonical glTF, x,y,z -> x,z,-y.
    canonical = [Vector((v.x, v.z, -v.y)) for v in coords]
    low = [min(v[i] for v in canonical) for i in range(3)]
    high = [max(v[i] for v in canonical) for i in range(3)]
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    topology = {'boundaryEdges': sum(e.is_boundary for e in bm.edges),
                'nonManifoldEdges': sum(not e.is_manifold for e in bm.edges)}
    bm.free()
    return {'vertices': len(obj.data.vertices), 'triangles': triangles(obj),
            'boundsCanonicalMeters': {'min': low, 'max': high,
                                     'size': [high[i] - low[i] for i in range(3)]},
            **topology}


def material(output):
    textures = output / 'textures'
    textures.mkdir()
    mat = bpy.data.materials.new('DG_HumanHead_SkinHair_PBR')
    mat.use_nodes = True
    mat.use_backface_culling = True
    nodes = mat.node_tree.nodes
    nodes.clear()
    surface = nodes.new('ShaderNodeBsdfPrincipled')
    surface.inputs['Metallic'].default_value = 0
    surface.inputs['Roughness'].default_value = .65
    surface.inputs['Subsurface Weight'].default_value = .06
    surface.inputs['Subsurface Radius'].default_value = (1, .45, .25)
    output_node = nodes.new('ShaderNodeOutputMaterial')
    mat.node_tree.links.new(surface.outputs['BSDF'], output_node.inputs['Surface'])
    normal_node = nodes.new('ShaderNodeNormalMap')
    normal_node.inputs['Strength'].default_value = 1
    mat.node_tree.links.new(normal_node.outputs['Normal'], surface.inputs['Normal'])
    rows = []
    for role, filename, color, destination in [
        ('albedo', 'texture_0_base_color.png', 'sRGB', surface.inputs['Base Color']),
        ('normal', 'texture_0_normal.png', 'Non-Color', normal_node.inputs['Color']),
        ('roughness', 'texture_0_roughness.png', 'Non-Color', surface.inputs['Roughness'])]:
        path = textures / ('HumanHead_' + role + '.png')
        shutil.copyfile(SOURCE / 'previews' / filename, path)
        image = bpy.data.images.load(str(path), check_existing=False)
        image.colorspace_settings.name = color
        node = nodes.new('ShaderNodeTexImage')
        node.name = 'Head_' + role
        node.image = image
        mat.node_tree.links.new(node.outputs['Color'], destination)
        rows.append({'role': role, 'path': str(path.relative_to(output)),
                     'size': list(image.size), 'sha256': sha(path),
                     'source': str((SOURCE / 'previews' / filename).relative_to(ROOT)),
                     'uv': 'Source UV0, unchanged on surviving faces'})
    cap = bpy.data.materials.new('DG_HumanHead_NeckCut')
    cap.diffuse_color = (.26, .145, .10, 1)
    cap.use_nodes = True
    cap.node_tree.nodes.get('Principled BSDF').inputs['Base Color'].default_value = (.26, .145, .10, 1)
    cap.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value = .9
    cap.use_backface_culling = True
    return mat, cap, rows


def head_extract(obj, cut_y, pivot_y, scale, skin, cap):
    active(obj)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    # Keep imported split normals on surviving geometry. Only the thin new neck
    # ring uses the nearest original normal, and the closed cap uses -Z.
    source_normals = [None] * len(obj.data.vertices)
    for loop, normal in zip(obj.data.loops, obj.data.corner_normals):
        if source_normals[loop.vertex_index] is None:
            source_normals[loop.vertex_index] = normal.vector.copy()
    source_points = [(v.co.copy(), source_normals[v.index] or v.normal.copy())
                     for v in obj.data.vertices if v.co.z >= cut_y - .01]
    normal_tree = KDTree(len(source_points))
    for index, (point, normal) in enumerate(source_points):
        normal_tree.insert(point, index)
    normal_tree.balance()
    obj.data.materials.clear()
    obj.data.materials.append(skin)
    obj.data.materials.append(cap)
    # The importer maps source +Y to Blender +Z. Source +Z maps to Blender -Y.
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    # Weld only coincident geometric vertices; loop UVs remain separate.
    bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=.0000005)
    cut = bmesh.ops.bisect_plane(bm,
        geom=list(bm.verts) + list(bm.edges) + list(bm.faces),
        dist=.0000001, plane_co=(0, 0, cut_y), plane_no=(0, 0, 1),
        clear_inner=True, clear_outer=False)
    # Only the intentional neck plane is capped. Other source boundaries are reported.
    ring = [e for e in bm.edges if e.is_boundary and
            all(abs(v.co.z - cut_y) < .00001 for v in e.verts)]
    if not ring:
        raise RuntimeError('Не найден нижний срез шеи')
    filled = bmesh.ops.holes_fill(bm, edges=ring, sides=0)['faces']
    for face in filled:
        face.material_index = 1
        face.smooth = False
    bmesh.ops.triangulate(bm, faces=list(filled))
    bmesh.ops.recalc_face_normals(bm, faces=list(bm.faces))
    for face in bm.faces:
        if face.material_index == 0:
            face.smooth = True
    for v in bm.verts:
        v.co = (v.co - Vector((0, 0, pivot_y))) * scale
    bm.to_mesh(obj.data)
    bm.free()
    obj.data.update()
    loop_normals = []
    for polygon in obj.data.polygons:
        for loop_index in polygon.loop_indices:
            if polygon.material_index == 1:
                loop_normals.append((0, 0, -1))
            else:
                vertex = obj.data.vertices[obj.data.loops[loop_index].vertex_index]
                source_point = vertex.co / scale + Vector((0, 0, pivot_y))
                _, normal_index, _ = normal_tree.find(source_point)
                loop_normals.append(source_points[normal_index][1])
    obj.data.normals_split_custom_set(loop_normals)
    # Discard unused imported textures; explicit PBR above is canonical.
    obj.name = 'HumanHead_EditableSource'
    return {'neckCutSourceY': cut_y, 'pivotSourceY': pivot_y,
            'uniformScale': scale, 'neckCapSourceEdges': len(ring),
            'sourceSplitNormals': 'retained by original surface position; nearest at new cut vertices',
            'capMethod': 'planar triangulated fill, separate nonmetal skin material'}


def create_lod(source, index, budget):
    obj = source.copy()
    obj.data = source.data.copy()
    bpy.context.scene.collection.objects.link(obj)
    obj.name = 'HumanHead_LOD' + str(index)
    active(obj)
    initial = triangles(obj)
    if initial > budget:
        # Decimation must not blend zero-valued new cap UVs into the neck skin.
        # Weights mark the reducible area, not the area to preserve.
        reducible = obj.vertex_groups.new(name='ReducibleHead_ExcludeNeckSeam')
        reducible.add([v.index for v in obj.data.vertices if v.co.z > -.0199], 1, 'REPLACE')
        modifier = obj.modifiers.new('Head_LOD_Collapse', 'DECIMATE')
        modifier.ratio = (budget - 30) / initial
        modifier.use_collapse_triangulate = True
        modifier.vertex_group = reducible.name
        modifier.vertex_group_factor = 1
        bpy.ops.object.modifier_apply(modifier=modifier.name)
        if triangles(obj) > budget:
            modifier = obj.modifiers.new('Head_LOD_FinalBudget', 'DECIMATE')
            modifier.ratio = (budget - 10) / triangles(obj)
            modifier.use_collapse_triangulate = True
            bpy.ops.object.modifier_apply(modifier=modifier.name)
    # Transfer only original skin/hair normals. A nearest-polygon transfer at
    # the new bottom ring can choose the down-facing cap and create black teeth
    # on a perfectly flat neck seam. Material-aware lookup avoids that ambiguity.
    normal_by_vertex = {}
    for polygon in source.data.polygons:
        if polygon.material_index != 0:
            continue
        for loop_index in polygon.loop_indices:
            vertex_index = source.data.loops[loop_index].vertex_index
            normal_by_vertex.setdefault(vertex_index, source.data.corner_normals[loop_index].vector.copy())
    points = [(source.data.vertices[i].co.copy(), n) for i, n in normal_by_vertex.items()]
    tree = KDTree(len(points))
    for i, (point, normal) in enumerate(points):
        tree.insert(point, i)
    tree.balance()
    normals = []
    for polygon in obj.data.polygons:
        for loop_index in polygon.loop_indices:
            if polygon.material_index == 1:
                normals.append((0, 0, -1))
            else:
                point = obj.data.vertices[obj.data.loops[loop_index].vertex_index].co
                _, i, _ = tree.find(point)
                normals.append(points[i][1])
    obj.data.normals_split_custom_set(normals)
    obj['lodIndex'] = index
    obj['attachment'] = 'rigid child of existing jnt_head; no new rig'
    return obj


def smoothstep(low, high, value):
    t = max(0., min(1., (value - low) / (high - low)))
    return t * t * (3 - 2 * t)


def hair_mask(obj):
    """Conservative geometry-only mask; no lower hairline/face reconstruction.

    The full source surface is continuous. Its baked illumination makes an RGB
    threshold unreliable, so the mask deliberately stops above brows/ears.
    """
    layer = obj.data.color_attributes.new(name='HairScalpMask', type='FLOAT_COLOR', domain='POINT')
    weights = []
    for v in obj.data.vertices:
        x, y, z = v.co.x / .86, v.co.z / .86 + .69133, -v.co.y / .86
        # Front scalp starts well above brows; back scalp starts above nape.
        frontness = smoothstep(-.04, .085, z)
        low = .805 + .068 * frontness
        high = .83 + .070 * frontness
        weight = smoothstep(low, high, y)
        # Upper ears and sideburn skin are deliberately outside this mask.
        ear_risk = smoothstep(.074, .09, abs(x)) * (1 - smoothstep(.835, .868, y))
        weight *= 1 - ear_risk
        weights.append(round(weight, 6))
        layer.data[v.index].color = (weight, 0, 0, 1)
    obj.data.color_attributes.active_color = layer
    return {'object': obj.name, 'domain': 'Blender POINT / pre-FBX control points',
            'vertexCount': len(weights), 'weightsR': weights,
            'positionsCanonicalMeters': [[round(v.co.x, 7), round(v.co.z, 7), round(-v.co.y, 7)]
                                         for v in obj.data.vertices],
            'positiveVertices': sum(w > 0 for w in weights),
            'fullWeightVertices': sum(w == 1 for w in weights)}


def aim(obj, target):
    obj.rotation_euler = (target - obj.location).to_track_quat('-Z', 'Y').to_euler()


def render_views(output, lods, source):
    source.hide_render = True
    for obj in lods:
        obj.hide_render = obj is not lods[0]
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 24
    scene.cycles.use_denoising = True
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 2
    scene.render.resolution_x = 900
    scene.render.resolution_y = 1000
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'AgX'
    scene.world = bpy.data.worlds.new('HeadReview_NeutralWorld')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (.045, .055, .07, 1)
    scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .45
    target = Vector((0, -.006, .105))
    bpy.ops.object.camera_add(location=(0, -.8, .12))
    camera = bpy.context.object
    camera.name = 'ReviewCamera'
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = .31
    scene.camera = camera
    for position, power, size in [((-.32, -.42, .45), 16, .35),
                                  ((.32, -.12, .2), 7, .3),
                                  ((0, .3, .35), 10, .25)]:
        bpy.ops.object.light_add(type='AREA', location=position)
        light = bpy.context.object
        light.data.energy = power
        light.data.size = size
        aim(light, target)
    paths = []
    for view, position in [('front', (0, -.8, .11)), ('side', (.8, 0, .11)),
                           ('back', (0, .8, .11)), ('threequarter', (.45, -.75, .13))]:
        camera.location = position
        aim(camera, target)
        path = output / ('head-' + view + '.png')
        scene.render.filepath = str(path)
        bpy.ops.render.render(write_still=True)
        paths.append(path.name)
    return {'renderer': 'Cycles CPU', 'threads': 2, 'samples': 24,
            'images': paths, 'visualReviewCompleted': False, 'unityScreenshot': False}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--output', default='production-v1')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    output = (SCOPE / args.output).resolve()
    if not output.is_relative_to(SCOPE) or output == SCOPE or output.exists():
        raise ValueError('Только новый output внутри head/')
    if sha(RAW) != RAW_SHA:
        raise ValueError('Изменился исходный GLB')
    output.mkdir(parents=True)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1
    bpy.ops.import_scene.gltf(filepath=str(RAW))
    meshes = [o for o in scene.objects if o.type == 'MESH']
    if len(meshes) != 1 or any(o.type == 'ARMATURE' for o in scene.objects):
        raise ValueError('Ожидалась одна static source mesh без rig')
    source = meshes[0]
    original = measure(source)
    skin, cap, textures = material(output)
    crop = head_extract(source, .66, .69133, .86, skin, cap)
    extracted = measure(source)
    lods = [create_lod(source, i, budget) for i, budget in enumerate([18000, 8000, 3000])]
    # Drop the importer's now-unused body material and packed full-body images.
    # Geometry is already head-only; external derivative PBR is retained.
    bpy.data.orphans_purge(do_recursive=True)
    masks = [hair_mask(obj) for obj in lods]
    save(output / 'HAIR_SCALP_MASK.json', {'attribute': 'HairScalpMask',
        'fbx': 'Vertex color R; shader must ignore RGB as diffuse color',
        'glb': 'PBR export intentionally omits COLOR_0 to keep standard glTF appearance; use position-keyed sidecar',
        'purpose': 'Small upper hair deformations / two hair albedo colors; never delete scalp',
        'exclusions': 'Face, brows, eyes, beard, ears, lower sideburn and nape transition',
        'lods': masks})
    lod_rows = [{'name': o.name, **measure(o)} for o in lods]
    # Export every LOD individually, so runtime can address exactly one mesh.
    exports = []
    for obj in lods:
        active(obj)
        obj.hide_render = False
        fbx = output / (obj.name + '.fbx')
        bpy.ops.export_scene.fbx(filepath=str(fbx), use_selection=True,
            object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
            global_scale=1, apply_unit_scale=True, bake_space_transform=True,
            bake_anim=False, add_leaf_bones=False, path_mode='RELATIVE',
            embed_textures=False, mesh_smooth_type='FACE', colors_type='LINEAR',
            prioritize_active_color=True)
        exports.append({'path': fbx.name, 'sha256': sha(fbx), 'bytes': fbx.stat().st_size})
    bpy.ops.object.select_all(action='DESELECT')
    for obj in lods:
        obj.select_set(True)
    glb = output / 'HumanHead_LODs.glb'
    bpy.ops.export_scene.gltf(filepath=str(glb), export_format='GLB',
        use_selection=True, export_yup=True, export_apply=True,
        export_texcoords=True, export_normals=True, export_tangents=True,
        export_materials='EXPORT', export_animations=False,
        export_image_format='AUTO', export_vertex_color='NONE')
    exports.append({'path': glb.name, 'sha256': sha(glb), 'bytes': glb.stat().st_size})
    # Retain a recoverable editable head before the bounded CPU previews.
    bpy.ops.wm.save_as_mainfile(filepath=str(output / 'HumanHead_Editable.blend'))
    previews = render_views(output, lods, source)
    for obj in lods:
        obj.hide_set(obj is not lods[0])
    source.hide_set(True)
    # External editable textures are included in the derivative directory.
    for image in bpy.data.images:
        if image.filepath and str(output) in image.filepath:
            image.filepath = bpy.path.relpath(image.filepath, start=str(output))
    blend = output / 'HumanHead_Editable.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(blend))
    ready = json.loads((SOURCE / 'READY.json').read_text())
    report = {'schemaVersion': 1, 'assetId': 'base_male_head',
        'status': 'produced-awaiting-visual-and-Unity-review',
        'source': {'path': str(RAW.relative_to(ROOT)), 'sha256': RAW_SHA,
                   'readySHA256': sha(SOURCE / 'READY.json'),
                   'passportSHA256': sha(SOURCE / 'PASSPORT.json'),
                   'taskId': ready['taskId']},
        'license': ready['license'], 'sourceUnchanged': sha(RAW) == RAW_SHA,
        'blenderVersion': bpy.app.version_string, 'units': 'meters',
        'canonicalAxes': {'up': '+Y', 'faceForward': '+Z', 'right': '+X'},
        'blenderAxes': {'up': '+Z', 'faceForward': '-Y'},
        'fbxExportAxes': {'up': '+Y', 'forwardSetting': '-Z',
                          'bakedSpaceTransform': True,
                          'UnityAxesVerified': False},
        'pivot': 'Neck / lower head attachment; rigid child of existing jnt_head',
        'crop': crop, 'original': original, 'editableHead': extracted,
        'lods': lod_rows, 'textures': textures, 'exports': exports,
        'editableBlend': {'path': blend.name, 'sha256': sha(blend)},
        'preview': previews,
        'uv': {'rewrapped': False, 'crop': False,
               'reason': 'Head UVs span almost entire source atlas; simple crop would lose islands.'},
        'hair': {'separate': False, 'sourceConnectedComponents': 1,
                 'reason': 'Meshy delivers skin/hair as one continuous mesh and atlas. No invented hair boundary.',
                 'mask': 'HAIR_SCALP_MASK.json', 'fbxVertexColor': 'HairScalpMask.R',
                 'maskPurpose': 'Conservative upper scalp deformations and hair recolor; never hide/remove geometry',
                 'maskLowerBoundary': 'Front sourceY .873..900, back .805..830, upper-ear exclusion; lower sideburns deliberately zero'},
        'rig': False, 'colliders': False, 'bodyOrHandsIncluded': False,
        'unityVerified': False, 'inGameVerified': False, 'ownerAccepted': False,
        'peakProcessGiB': resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1024**3,
        'limitations': ['Source proportions preserved by uniform scaling; fit must be checked on the existing jnt_head.',
                       'Hair is fused and cannot be deleted under a helmet; conservative upper-scalp mask is included.',
                       'Texture atlas retains unused original body islands.',
                       'FBX importer axis/material mapping still requires isolated Unity verification.']}
    save(output / 'MANIFEST.json', report)
    print('HEAD_PRODUCED ' + json.dumps({'lodTriangles': [r['triangles'] for r in lod_rows],
          'bounds': lod_rows[0]['boundsCanonicalMeters'],
          'sourceUnchanged': report['sourceUnchanged'], 'output': str(output)}), flush=True)


if __name__ == '__main__':
    main()
