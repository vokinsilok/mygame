"""Bounded source-only FBX export and Blender round-trip; never opens Unity."""
import bpy, json, math, hashlib
from pathlib import Path
from mathutils import Vector
from mathutils.kdtree import KDTree

OUT = Path(__file__).resolve().parent.parent
REPO = OUT.parents[3]
BLEND = OUT / 'source/realism-fp-v4.blend'
FBX = OUT / 'export/realism-fp-v4.fbx'
BASE_MESHES = ['FP_R_Sleeve_Glove_LOD0', 'FP_L_Sleeve_Glove_LOD0', 'M700_Rifle_LOD0', 'M700_ReceiverRail']

def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def write(p, data): p.write_text(json.dumps(data, ensure_ascii=False, indent=2) + '\n')
def unity(v): return [v.x, v.z, v.y]
def points(ob): return [ob.matrix_world @ v.co for v in ob.data.vertices]
def snapshot(ob):
    ob.data.calc_loop_triangles()
    return {'vertices': len(ob.data.vertices), 'triangles': len(ob.data.loop_triangles),
            'uvLayers': [u.name for u in ob.data.uv_layers],
            'materials': sorted({ob.data.materials[p.material_index].name for p in ob.data.polygons}),
            'materialSlots': [m.name if m else None for m in ob.data.materials],
            'maxInfluences': max((len(v.groups) for v in ob.data.vertices), default=0),
            'skinRig': next((m.object.name for m in ob.modifiers if m.type == 'ARMATURE' and m.object), None)}
def vertex_uvs(ob):
    rows = [set() for _ in ob.data.vertices]
    for loop in ob.data.loops:
        uv = ob.data.uv_layers.active.data[loop.index].uv
        rows[loop.vertex_index].add(tuple(round(float(a),6) for a in uv))
    return [sorted(row) for row in rows]
def displacement(mesh, bone):
    group = mesh.vertex_groups['BOLT'].index
    ids = [v.index for v in mesh.data.vertices if any(g.group == group and g.weight > .5 for g in v.groups)]
    def evaluated():
        bpy.context.view_layer.update()
        ev = mesh.evaluated_get(bpy.context.evaluated_depsgraph_get()); data = ev.to_mesh()
        rows = {i: mesh.matrix_world @ data.vertices[i].co for i in ids}; ev.to_mesh_clear()
        return rows
    saved = bone.matrix_basis.copy(); before = evaluated()
    bone.rotation_mode = 'XYZ'; bone.rotation_euler.y = math.radians(65); bone.location.y = .092
    after = evaluated(); bone.matrix_basis = saved; bpy.context.view_layer.update()
    return {'weightedVertices': len(ids), 'maxDisplacementMetres': max((after[i] - before[i]).length for i in ids)}

bpy.ops.wm.open_mainfile(filepath=str(BLEND), use_scripts=False)
bpy.context.preferences.filepaths.save_version = 0
scene = bpy.context.scene
scene.render.threads_mode = 'FIXED'; scene.render.threads = 2
scene.cycles.device = 'CPU'
assert [(o.name, o.data.type, o.data.energy) for o in bpy.data.objects if o.type == 'LIGHT'] == [('V4_DaylightSun', 'SUN', 2.0)], 'Source daylight changed'
assert len(bpy.data.objects['FP_ArmsRig'].data.bones) == 48
assert len(bpy.data.objects['M700_WeaponRig'].data.bones) == 18
root = bpy.data.objects['WeaponRoot']
assert (root.location - Vector((.16, .42, -.17))).length < 1e-6
source_points = {n: points(bpy.data.objects[n]) for n in BASE_MESHES}
source_uvs = {n: vertex_uvs(bpy.data.objects[n]) for n in BASE_MESHES}
source_stats = {n: snapshot(bpy.data.objects[n]) for n in BASE_MESHES}
source_bones = {n: sorted(b.name for b in bpy.data.objects[n].data.bones) for n in ['FP_ArmsRig', 'M700_WeaponRig']}
socket_names = ['WeaponRoot', 'Muzzle', 'Eject', 'ADS', 'RightHandGrip', 'LeftHandGrip', 'RearIron', 'FrontIron', 'BoltPivot']
socket_positions = {n: bpy.data.objects[n].matrix_world.translation.copy() for n in socket_names}
source_motion = displacement(bpy.data.objects['M700_Rifle_LOD0'], bpy.data.objects['M700_WeaponRig'].pose.bones['BOLT'])
assert source_motion['weightedVertices'] > 0 and source_motion['maxDisplacementMetres'] > .09
bpy.ops.object.select_all(action='DESELECT')
for ob in bpy.data.objects:
    if ob.type in {'MESH', 'ARMATURE', 'EMPTY'} and not ob.name.startswith('Optic1x_'):
        ob.select_set(True)
        if ob.type == 'MESH' and not any(m.type == 'TRIANGULATE' for m in ob.modifiers):
            mod = ob.modifiers.new('Export triangulation for tangent basis', 'TRIANGULATE')
            if hasattr(mod, 'keep_custom_normals'): mod.keep_custom_normals = True
bpy.context.view_layer.objects.active = bpy.data.objects['FP_ArmsRig']
FBX.parent.mkdir(exist_ok=True)
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_as_mainfile(filepath=str(BLEND))
bpy.ops.export_scene.fbx(filepath=str(FBX), use_selection=True,
    object_types={'MESH', 'ARMATURE', 'EMPTY'}, apply_unit_scale=True,
    apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y',
    add_leaf_bones=False, bake_anim=False, path_mode='RELATIVE',
    use_mesh_modifiers=True, use_tspace=True, mesh_smooth_type='OFF')
assets = {'source/realism-fp-v4.blend': {'bytes': BLEND.stat().st_size, 'sha256': sha(BLEND)},
          'export/realism-fp-v4.fbx': {'bytes': FBX.stat().st_size, 'sha256': sha(FBX)}}

# Read the real binary export in a clean Blender scene. This proves the export,
# not the Unity importer, rendering, animation adapter or gameplay acceptance.
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(FBX), use_anim=False)
bpy.context.view_layer.update()
roundtrip = {}
for name in BASE_MESHES:
    ob = bpy.data.objects[name]; actual = points(ob)
    tree = KDTree(len(actual))
    for i, p in enumerate(actual): tree.insert(p, i)
    tree.balance()
    error = max(tree.find(p)[2] for p in source_points[name])
    stats = snapshot(ob)
    assert stats['vertices'] == source_stats[name]['vertices'], (name, 'vertex count')
    assert stats['triangles'] == source_stats[name]['triangles'], (name, 'triangle count')
    assert stats['materials'] == source_stats[name]['materials'], (name, 'material slots')
    assert len(stats['uvLayers']) == len(source_stats[name]['uvLayers'])
    assert stats['maxInfluences'] == source_stats[name]['maxInfluences'], (name, 'influences')
    assert error < 2e-5, (name, error)
    indexed_error = max((a-b).length for a,b in zip(actual, source_points[name]))
    assert indexed_error < 2e-5, (name, 'vertex order', indexed_error)
    uv = vertex_uvs(ob)
    assert [len(r) for r in uv] == [len(r) for r in source_uvs[name]], (name, 'uv seams')
    uv_error = max(abs(a-b) for row1,row2 in zip(uv,source_uvs[name]) for uv1,uv2 in zip(row1,row2) for a,b in zip(uv1,uv2))
    assert uv_error < 2e-5, (name, 'UV values', uv_error)
    roundtrip[name] = dict(stats, maxWorldVertexErrorMetres=error, maxIndexedVertexErrorMetres=indexed_error, maxUvError=uv_error)
for name, bones in source_bones.items():
    assert sorted(b.name for b in bpy.data.objects[name].data.bones) == bones, name
socket_error = {n: (bpy.data.objects[n].matrix_world.translation - p).length for n, p in socket_positions.items()}
assert max(socket_error.values()) < 2e-5
motion = displacement(bpy.data.objects['M700_Rifle_LOD0'], bpy.data.objects['M700_WeaponRig'].pose.bones['BOLT'])
assert motion['weightedVertices'] == source_motion['weightedVertices'] and motion['maxDisplacementMetres'] > .09
report_path = OUT / 'source/production-report.json'
report = json.loads(report_path.read_text())
report.update(status='Source/FBX готовы; Blender round-trip пройден; Unity/runtime не проверены',
    exports=assets, sourceMeshStats=source_stats, sourceBoneCounts={n:len(b) for n,b in source_bones.items()},
    boltSourceMotion=source_motion,
    fbxRoundtrip={'application': bpy.app.version_string, 'meshes': roundtrip,
                  'bonesPreserved': True, 'socketPositionErrorsMetres': socket_error,
                  'weightedBoltMotion': motion, 'unityVerified': False},
    actualDaylight={'type':'SUN','energy':2,'reviewAreaOverride':False},
    authoredHandReload=False, authoredAnimationClips=False)
write(report_path, report)
print('V4_BASE_FBX_READY', json.dumps(assets), flush=True)
