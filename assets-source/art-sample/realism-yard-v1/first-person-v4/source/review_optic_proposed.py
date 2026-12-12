"""Two bounded source checks: sight-window frame and real optic FBX round-trip."""
import bpy,json,hashlib,sys
from pathlib import Path
from mathutils import Vector
from mathutils.kdtree import KDTree
OUT=Path(__file__).resolve().parent.parent
def B(v):return Vector((v[0],v[2],v[1]))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
variant=OUT/'source/realism-fp-v4-optic-proposed.blend';source_sha=sha(variant)
bpy.ops.wm.open_mainfile(filepath=str(variant),use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=2;scene.cycles.device='CPU';scene.cycles.samples=32
scene.camera=bpy.data.objects['FP_Camera'];delta=B((-.16,.087,-.24))
bpy.data.objects['WeaponRoot'].location+=delta;bpy.data.objects['FP_ArmsRig'].location+=delta
bpy.context.view_layer.update();assert bpy.data.objects['ADS_Optic'].matrix_world.translation.x**2+bpy.data.objects['ADS_Optic'].matrix_world.translation.z**2<1e-12
if '--no-render' not in sys.argv:
    scene.render.filepath=str(OUT/'preview/v4-optic-proposed-ads-window.png');bpy.ops.render.render(write_still=True)
# Re-open the unmodified source, measure the evaluated exported meshes locally.
bpy.ops.wm.open_mainfile(filepath=str(variant),use_scripts=False)
inverse=bpy.data.objects['WeaponRoot'].matrix_world.inverted();before={}
for ob in bpy.data.objects:
    if ob.type=='MESH' and ob.name.startswith('Optic1x_'):
        ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get());me=ev.to_mesh();me.calc_loop_triangles()
        material=ob.data.materials[0].name
        row=before.setdefault(material,{'points':[],'triangles':0})
        row['points'].extend([inverse@ob.matrix_world@v.co for v in me.vertices]);row['triangles']+=len(me.loop_triangles);ev.to_mesh_clear()
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(OUT/'export/optic-1x-proposed.fbx'),use_anim=False)
bpy.context.view_layer.update();rows={}
for ob in [o for o in bpy.data.objects if o.type=='MESH']:
    name=ob.name;row=before[ob.data.materials[0].name]
    ob.data.calc_loop_triangles();points=[ob.matrix_world@v.co for v in ob.data.vertices]
    assert len(points)==len(row['points']) and len(ob.data.loop_triangles)==row['triangles'],name
    tree=KDTree(len(points))
    for i,p in enumerate(points):tree.insert(p,i)
    tree.balance();error=max(tree.find(p)[2] for p in row['points']);assert error<2e-5,(name,error)
    rows[name]={'vertices':len(points),'triangles':len(ob.data.loop_triangles),'maxWorldVertexErrorMetres':error}
socket_error=(bpy.data.objects['ADS_Optic'].matrix_world.translation-B((0,.083,.145))).length
assert socket_error<2e-5 and sha(variant)==source_sha
p=OUT/'OPTIC_PROPOSED.json';d=json.loads(p.read_text());d['blenderRoundtrip']={'meshes':rows,'maxAdsSocketErrorMetres':socket_error,'sourceShaUnchanged':True,'unityVerified':False};p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
print('OPTIC_ROUNDTRIP_READY',len(rows),'meshes',flush=True)
