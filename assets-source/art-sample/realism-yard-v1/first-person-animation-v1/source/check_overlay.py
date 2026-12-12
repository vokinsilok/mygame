"""Offline production check of real actions vs exported overlay and v4 input.
No Unity process, gameplay, networking, tests or saved-data writes.
"""
import bpy,json,hashlib,math
from pathlib import Path
from mathutils import Matrix,Vector,Quaternion
OUT=Path(__file__).resolve().parent.parent;BASE=OUT.parent/'first-person-v4'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def points(ob):
    ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get());me=ev.to_mesh();p=[ob.matrix_world@v.co for v in me.vertices];ev.to_mesh_clear();return p
def weights(ob):return [[(ob.vertex_groups[g.group].name,round(g.weight,8)) for g in v.groups] for v in ob.data.vertices]
def uv(ob):return [[[round(float(v),7) for v in q.uv] for q in u.data] for u in ob.data.uv_layers]
meshes=['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0','M700_Rifle_LOD0','M700_ReceiverRail']
bpy.ops.wm.open_mainfile(filepath=str(BASE/'source/realism-fp-v4.blend'),use_scripts=False)
original={n:{'weights':weights(bpy.data.objects[n]),'uv':uv(bpy.data.objects[n]),'vertices':[list(v.co) for v in bpy.data.objects[n].data.vertices]} for n in meshes}
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/fp-m700-actions-v1.blend'),use_scripts=False)
for n in meshes:
    ob=bpy.data.objects[n];assert weights(ob)==original[n]['weights'];assert uv(ob)==original[n]['uv'];assert [list(v.co) for v in ob.data.vertices]==original[n]['vertices']
data=json.loads((OUT/'export/FP_M700_ACTIONS.json').read_text());report=json.loads((OUT/'source/animation-report.json').read_text());clips={c['name']:c for c in data['clips']}
objects={'FP_ArmsRig':bpy.data.objects['FP_ArmsRig'],'M700_WeaponRig':bpy.data.objects['M700_WeaponRig']}
targets=[]
for row in data['bones']:
    name=row['path'].split('/')[-1];ob=objects['M700_WeaponRig' if name=='BOLT' else 'FP_ArmsRig'];targets.append((ob,name,ob.matrix_world@ob.data.bones[name].matrix_local))
S=Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))
rows=[]
for name,time in [('OpenBolt',.6),('OpenBolt',1.233333),('CloseBolt',.933333),('LoadFixedRound',.766667),('LoadFixedRound',1.10)]:
    clip=clips[name]
    for obname,action in clip['actions'].items():objects[obname].animation_data.action=bpy.data.actions[action]
    bpy.context.scene.frame_set(1+round(time*30));bpy.context.view_layer.update()
    original_points={n:points(bpy.data.objects[n]) for n in meshes}
    sample=min(clip['samples'],key=lambda s:abs(s['t']-time))
    for ob in objects.values():
        ob.animation_data.action=None
        for pb in ob.pose.bones:pb.matrix_basis.identity()
    bpy.context.view_layer.update()
    for (ob,bone,rest),delta in zip(targets,sample['delta']):
        p=delta['pq'];matrix=Matrix.Translation(Vector(p[:3]))@Quaternion((p[6],p[3],p[4],p[5])).to_matrix().to_4x4();world=S@matrix@(S@rest@S)@S
        ob.pose.bones[bone].matrix=ob.matrix_world.inverted()@world;bpy.context.view_layer.update()
    errors={n:max((a-b).length for a,b in zip(original_points[n],points(bpy.data.objects[n]))) for n in meshes}
    assert max(errors.values())<.00003,(name,time,errors)
    rows.append({'clip':name,'time':sample['t'],'maxEvaluatedMeshErrorMetres':errors})
report['offlineOverlayReconstruction']={'frames':rows,'vertexToleranceMetres':.00003,'passed':True,'uvWeightsRestVerticesUnchanged':True,'runtimeUnityVerified':False}
# Prop export is checked at real metre scale in a clean FBX import.
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(OUT/'export/load-round-visual.fbx'),use_anim=False)
propmeshes=[o for o in bpy.data.objects if o.type=='MESH'];p=[o.matrix_world@v.co for o in propmeshes for v in o.data.vertices];length=max(v.y for v in p)-min(v.y for v in p)
assert len(propmeshes)==2 and abs(length-.071)<.000001
report['roundPropFbx']={'meshCount':2,'actualOverallLengthMetres':length,'materials':sorted(m.name for o in propmeshes for m in o.data.materials),'gameplayAuthority':False}
report['sourceV4StillUnchanged']=sha(BASE/'source/realism-fp-v4.blend')==report['sourceV4Sha256']
assert report['sourceV4StillUnchanged']
(OUT/'source/animation-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('OVERLAY_RECONSTRUCTION_AND_PROP_CHECK_READY',flush=True)
