"""Bounded read-only frozen-FBX diagnosis; exports only corrected 3 meshes."""
import bpy
import bmesh
import hashlib
import json
import time
from collections import defaultdict
from pathlib import Path
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[5]
OUT = Path(__file__).resolve().parent
FBX = ROOT / 'assets-source/art-sample/realism-yard-v1/environment/export/RealismYard_v1.fbx'
SOURCE = ROOT / 'assets-source/art-sample/realism-yard-v1/environment/source/build_yard.py'
FRAME = ROOT / 'work/art-sample/native-v4-r1/02-workshop.png'
PREFIX = 'GEO_Ground_GravelScatter_'
START = time.time()


def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()


def write(name, data):
    (OUT / name).write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n')


def inspect(ob):
    me = ob.data
    me.calc_loop_triangles()
    world = [ob.matrix_world @ v.co for v in me.vertices]
    parent = list(range(len(me.vertices)))
    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    def join(a,b):
        a,b = find(a),find(b)
        if a != b:
            parent[b] = a
    for p in me.polygons:
        for v in p.vertices[1:]:
            join(p.vertices[0],v)
    members = defaultdict(list)
    for i in range(len(me.vertices)):
        members[find(i)].append(i)
    centres = {key: sum((world[i] for i in ids), Vector())/len(ids)
               for key,ids in members.items()}
    per_stone = {key: {'vertices': len(ids), 'faces': 0, 'triangles': 0,
                       'inwardFaces':0, 'outwardFaces':0, 'inwardTriangles':0,
                       'outwardTriangles':0} for key,ids in members.items()}
    face_dots, tri_dots, stored_dots, corner_dots, up_dots = [],[],[],[],[]
    normal_matrix = ob.matrix_world.to_3x3().inverted().transposed()
    for p in me.polygons:
        key = find(p.vertices[0])
        centre = sum((world[i] for i in p.vertices), Vector())/len(p.vertices)
        # Use polygon's Newell normal, transformed to actual world space.
        n = (normal_matrix @ p.normal).normalized()
        delta = centre-centres[key]
        dot = n.dot(delta)
        face_dots.append(dot)
        stored_dots.append(n.dot(delta.normalized()))
        per_stone[key]['faces'] += 1
        per_stone[key]['inwardFaces' if dot < -1e-9 else 'outwardFaces'] += 1
        if abs(n.z) > .8:
            up_dots.append(n.z)
        for li in p.loop_indices:
            cn = (normal_matrix @ me.corner_normals[li].vector).normalized()
            corner_dots.append(cn.dot(delta.normalized()))
    for t in me.loop_triangles:
        key = find(t.vertices[0])
        a,b,c = [world[i] for i in t.vertices]
        n = (b-a).cross(c-a).normalized()
        dot = n.dot((a+b+c)/3-centres[key])
        tri_dots.append(dot)
        per_stone[key]['triangles'] += 1
        per_stone[key]['inwardTriangles' if dot < -1e-9 else 'outwardTriangles'] += 1
    mats = []
    for m in me.materials:
        bsdf = next((n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED'),None) if m.use_nodes else None
        mats.append({'name':m.name, 'diffuseColor':list(m.diffuse_color),
                     'principledBaseColor':list(bsdf.inputs['Base Color'].default_value) if bsdf else None})
    return {'name':ob.name, 'vertices':len(me.vertices), 'faces':len(me.polygons),
            'triangles':len(me.loop_triangles), 'stones':len(members),
            'everyStoneAllFacesInward':all(v['inwardFaces']==v['faces'] for v in per_stone.values()),
            'everyStoneAllFacesOutward':all(v['outwardFaces']==v['faces'] for v in per_stone.values()),
            'everyStoneAllTrianglesInward':all(v['inwardTriangles']==v['triangles'] for v in per_stone.values()),
            'everyStoneAllTrianglesOutward':all(v['outwardTriangles']==v['triangles'] for v in per_stone.values()),
            'inwardFaces':sum(v['inwardFaces'] for v in per_stone.values()),
            'outwardFaces':sum(v['outwardFaces'] for v in per_stone.values()),
            'inwardTriangles':sum(v['inwardTriangles'] for v in per_stone.values()),
            'outwardTriangles':sum(v['outwardTriangles'] for v in per_stone.values()),
            'faceOutwardDot_m_range':[min(face_dots),max(face_dots)],
            'triangleOutwardDot_m_range':[min(tri_dots),max(tri_dots)],
            'storedPolygonNormalRadialDot_range':[min(stored_dots),max(stored_dots)],
            'importedCornerNormalRadialDot_range':[min(corner_dots),max(corner_dots)],
            'nearHorizontalNormalWorldZ_range':[min(up_dots),max(up_dots)],
            'stoneVertexCounts':sorted(set(v['vertices'] for v in per_stone.values())),
            'stoneFaceCounts':sorted(set(v['faces'] for v in per_stone.values())),
            'hasCustomNormals':me.has_custom_normals,
            'matrixWorld':[list(row) for row in ob.matrix_world],
            'boundsWorldXYZ_m':[[min(v[k] for v in world),max(v[k] for v in world)] for k in range(3)],
            'materials':mats}


bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
bpy.context.scene.render.threads_mode='FIXED'
bpy.context.scene.render.threads=2
before_fbx_sha = sha(FBX)
bpy.ops.import_scene.fbx(filepath=str(FBX), use_image_search=False, use_custom_normals=True)
stones = sorted((ob for ob in bpy.context.scene.objects if ob.type=='MESH' and ob.name.startswith(PREFIX)),key=lambda ob:ob.name)
assert len(stones)==3, [ob.name for ob in stones]
before = [inspect(ob) for ob in stones]
assert all(r['everyStoneAllFacesInward'] and r['everyStoneAllTrianglesInward'] for r in before), before
original_vertices = {ob.name:[tuple(v.co) for v in ob.data.vertices] for ob in stones}
original_uvs = {ob.name:{(p.index,me.loops[li].vertex_index):tuple(me.uv_layers.active.data[li].uv)
                         for p in me.polygons for li in p.loop_indices}
                for ob in stones for me in [ob.data]}
for ob in stones:
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active=ob
    if ob.data.has_custom_normals:
        bpy.ops.mesh.customdata_custom_splitnormals_clear()
    bm=bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.reverse_faces(bm, faces=list(bm.faces))
    bm.to_mesh(ob.data)
    bm.free()
    ob.data.update()
    assert original_vertices[ob.name] == [tuple(v.co) for v in ob.data.vertices], ob.name
    me=ob.data
    new_uvs={(p.index,me.loops[li].vertex_index):tuple(me.uv_layers.active.data[li].uv)
             for p in me.polygons for li in p.loop_indices}
    assert original_uvs[ob.name] == new_uvs, ob.name
after = [inspect(ob) for ob in stones]
assert all(r['everyStoneAllFacesOutward'] and r['everyStoneAllTrianglesOutward'] for r in after), after
bpy.ops.object.select_all(action='DESELECT')
for ob in stones:
    ob.select_set(True)
overlay=OUT/'GravelScatter_OutwardNormals_v1.fbx'
bpy.ops.export_scene.fbx(filepath=str(overlay),use_selection=True,object_types={'MESH'},
    apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',
    bake_space_transform=False,use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=True,
    path_mode='RELATIVE',embed_textures=False,add_leaf_bones=False,bake_anim=False)
# Reimport only the tiny result, never export the full frozen yard.
bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)
bpy.ops.import_scene.fbx(filepath=str(overlay),use_image_search=False,use_custom_normals=True)
roundtrip=[inspect(ob) for ob in sorted((ob for ob in bpy.context.scene.objects
               if ob.type=='MESH' and ob.name.startswith(PREFIX)),key=lambda ob:ob.name)]
assert len(roundtrip)==3
assert all(r['everyStoneAllFacesOutward'] and r['everyStoneAllTrianglesOutward'] for r in roundtrip), roundtrip
assert sha(FBX)==before_fbx_sha, 'Frozen FBX changed'
report={'sourceFBX':str(FBX.relative_to(ROOT)), 'sourceFBX_SHA256':before_fbx_sha,
        'sourceScriptSHA256':sha(SOURCE), 'inspectedNativeFrame':str(FRAME.relative_to(ROOT)),
        'nativeFrameSHA256':sha(FRAME),
        'finding':'All five faces, geometric triangles and imported custom normals of every gravel stone point inward. Source reversed(f), combined with U=(X,-Z,H), reverses an already outward template. Material tint is not the primary cause of the visible dark fragments.',
        'method':'Connected component = one stone; interior reference = mean of its eight vertices. For each face/triangle, dot(normal, faceCenter-stoneCenter)<0 proves inward. Imported corner normals checked independently. Open bottom is intentional ground contact; no bottom added.',
        'before':before,'corrected':after,'exportReimport':roundtrip,
        'overlay':{'file':str(overlay.relative_to(ROOT)), 'bytes':overlay.stat().st_size,
                   'sha256':sha(overlay), 'replaceNodes':[ob['name'] for ob in after],
                   'change':'Reverse winding of existing five faces per stone and clear wrong custom normals; exact vertex positions, UV per vertex/face, transforms and materials preserved. Disable original three nodes when adding this overlay.'},
        'elapsedSeconds':round(time.time()-START,3),
        'checks':'source import diagnosis + tiny corrected overlay roundtrip; no rendering, Unity, gameplay or full tests'}
write('STONE_NORMALS_REPORT.json',report)
print(json.dumps({'stones':sum(r['stones'] for r in before), 'beforeInwardFaces':sum(r['inwardFaces'] for r in before),
                  'correctedOutwardFaces':sum(r['outwardFaces'] for r in roundtrip),
                  'overlayBytes':overlay.stat().st_size, 'elapsedSeconds':report['elapsedSeconds']}))
