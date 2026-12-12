"""Read-only source/export comparison; saves only a concise verification report."""
import bpy,json,math
from pathlib import Path
from mathutils import Matrix,Vector
OUT=Path(__file__).resolve().parent.parent
MESHES=['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0','M700_Rifle_LOD0','M700_ReceiverRail']
def weights(ob):
    names={g.index:g.name for g in ob.vertex_groups}
    return [{names[g.group]:g.weight for g in v.groups if g.weight>1e-7} for v in ob.data.vertices]
def evaluated(ob):
    bpy.context.view_layer.update();ev=ob.evaluated_get(bpy.context.evaluated_depsgraph_get());me=ev.to_mesh()
    p=[ob.matrix_world@v.co for v in me.vertices];ev.to_mesh_clear();return p
def arm_probe():
    rig=bpy.data.objects['FP_ArmsRig'];saved={}
    for name,angle in [('jnt_r_fore_arm',12),('jnt_l_hand',-9)]:
        pb=rig.pose.bones[name];saved[name]=pb.matrix_basis.copy()
        head=rig.matrix_world@pb.head;delta=Matrix.Translation(head)@Matrix.Rotation(math.radians(angle),4,'Z')@Matrix.Translation(-head)
        pb.matrix=rig.matrix_world.inverted()@delta@rig.matrix_world@pb.matrix
        bpy.context.view_layer.update()
    p={n:evaluated(bpy.data.objects[n]) for n in MESHES[:2]}
    for name,matrix in saved.items():rig.pose.bones[name].matrix_basis=matrix
    bpy.context.view_layer.update();return p
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/realism-fp-v4.blend'),use_scripts=False)
before={n:weights(bpy.data.objects[n]) for n in MESHES};probe=arm_probe()
images=[]
for ma in bpy.data.materials:
    if ma.name not in ['FP_M700','MI_tor_ban_01_a_01','MI_thr_01_a','MI_han_01_a_01','MI_glo_gen_01_a_01']:continue
    for node in ma.node_tree.nodes:
        if node.type=='TEX_IMAGE' and node.image:
            p=Path(bpy.path.abspath(node.image.filepath));assert p.is_file(),str(p)
            images.append({'material':ma.name,'path':str(p.relative_to(OUT.parents[3])),'colorSpace':node.image.colorspace_settings.name})
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(OUT/'export/realism-fp-v4.fbx'),use_anim=False)
rows={}
for n in MESHES:
    after=weights(bpy.data.objects[n]);assert len(after)==len(before[n])
    max_error=0
    for a,b in zip(before[n],after):
        assert set(a)==set(b),(n,'weighted bones')
        max_error=max(max_error,max((abs(a[k]-b[k]) for k in a),default=0))
    assert max_error<2e-6,(n,max_error)
    rows[n]={'vertexWeightSetsPreserved':True,'maxWeightError':max_error}
after=arm_probe()
for n in MESHES[:2]:
    error=max((a-b).length for a,b in zip(probe[n],after[n]));assert error<2e-5,(n,'deformed skin',error)
    rows[n]['maxArticulatedProbeErrorMetres']=error
p=OUT/'source/production-report.json';d=json.loads(p.read_text())
d['skinRoundtrip']={'meshes':rows,'probe':'Right forearm +12deg and left hand -9deg about worldZ at actual bind heads; real evaluated vertices compared after equivalent world-space deformation','sourceTextureLinks':images,'unityVerified':False}
p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
print('V4_SKIN_ROUNDTRIP_READY',json.dumps(rows),flush=True)
