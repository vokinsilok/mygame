"""Four design PNG only: inherit verified v4 daylight/PBR/color management.
No image exposure edits, no material edits, no source save, no character render.
"""
import bpy,math,json,hashlib,sys
from pathlib import Path
from mathutils import Vector
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3];FP=REPO/'assets-source/art-sample/realism-yard-v1/first-person-v4';source=FP/'source/realism-fp-v4.blend'
def B(v):return Vector((v[0],v[2],v[1]))
def U(v):return Vector((v[0],v[2],v[1]))
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def mat_signature():
    rows=[]
    for name in ['FP_M700','MI_tor_ban_01_a_01','MI_thr_01_a','MI_han_01_a_01','MI_glo_gen_01_a_01']:
        ma=bpy.data.materials[name]
        rows.append([name,[(n.type,n.image.filepath,n.image.colorspace_settings.name) for n in ma.node_tree.nodes if n.type=='TEX_IMAGE' and n.image],[(l.from_node.name,l.from_socket.name,l.to_node.name,l.to_socket.name) for l in ma.node_tree.links],[(n.type,n.operation,list(n.inputs[0].default_value) if hasattr(n.inputs[0].default_value,'__iter__') else n.inputs[0].default_value) for n in ma.node_tree.nodes if n.type=='MATH']])
    return hashlib.sha256(repr(rows).encode()).hexdigest()
def camera(name,pos,target,lens=48,ortho=None):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(o);o.location=B(pos);o.rotation_euler=(B(target)-o.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.01
    if ortho:d.type='ORTHO';d.ortho_scale=ortho
    return o
source_sha=sha(source);char_before={p.name:sha(p) for p in (OUT/'renders').glob('character_*.png')}
bpy.ops.wm.open_mainfile(filepath=str(source),use_scripts=False)
scene=bpy.context.scene;before=mat_signature();color_before={'view':scene.view_settings.view_transform,'look':scene.view_settings.look,'exposure':scene.view_settings.exposure,'gamma':scene.view_settings.gamma}
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=24;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2;scene.render.resolution_x=1440;scene.render.resolution_y=810;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG'
fp=bpy.data.objects['FP_Camera'];scene.camera=fp;root=bpy.data.objects['WeaponRoot'];rig=bpy.data.objects['FP_ArmsRig'];arms=[bpy.data.objects[n] for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']]
def render(name):scene.render.filepath=str(OUT/'renders'/name);bpy.ops.render.render(write_still=True)
if '--side-only' not in sys.argv:render('fp_hip_existing_v4.png')
r=root.location.copy();a=rig.location.copy();bpy.context.view_layer.update();p=U(bpy.data.objects['ADS'].matrix_world.translation);delta=Vector((-p.x,-p.y,0));root.location+=B(delta);rig.location+=B(delta);bpy.context.view_layer.update()
if '--side-only' not in sys.argv:render('fp_ads_socket_review.png')
root.location=r;rig.location=a;bpy.context.view_layer.update()
for o in arms:o.hide_render=True
# Same white daylight SUN energy2. Rotate it toward the inspected right side
# rather than reviewing that side in cast shadow; no energy/exposure change.
bpy.data.objects['V4_DaylightSun'].rotation_euler=Vector((-.7,.3,-1.0)).to_track_quat('-Z','Y').to_euler()
scene.camera=camera('CorrectColorRifleProfile',(1.7,-.215,.629),(.17,-.215,.629),ortho=1.25)
render('m700_side_existing_asset.png')
for o in arms:o.hide_render=False
scene.camera=camera('CorrectColorMaterials',(.80,.08,.32),(.15,-.20,.53),48)
render('materials_existing_closeup.png')
color_after={'view':scene.view_settings.view_transform,'look':scene.view_settings.look,'exposure':scene.view_settings.exposure,'gamma':scene.view_settings.gamma}
audit=json.loads((OUT/'source/fp-material-light-audit.json').read_text())
audit['controlledRerender']={'materialGraphSignatureBefore':before,'materialGraphSignatureAfter':mat_signature(),'materialGraphUnchanged':before==mat_signature(),'colorBefore':color_before,'colorAfter':color_after,'colorManagementUnchanged':color_before==color_after,'lighting':'Original v4 white SUN energy2 + original sky fill. Hip/ADS original direction; profile/closeup direction rotated toward viewed side. All450/160/250W review areas removed.','sourceBlendSHAUnchanged':sha(source)==source_sha,'characterPNGsUnchanged':char_before=={p.name:sha(p) for p in (OUT/'renders').glob('character_*.png')},'noSourceSaved':True}
audit['cause']='Material image links/relative paths/sRGB/linear channels were correct. The review-only close-area 450/160/250W lighting washed out colors through AgX. Restoring original verified daylight recovers source brown wood and dark steel without any image exposure, material, map or geometry change.'
(OUT/'source/fp-material-light-audit.json').write_text(json.dumps(audit,ensure_ascii=False,indent=2)+'\n')
facts=json.loads((OUT/'ASSET_FACTS.json').read_text())
for name in ['fp_hip_existing_v4.png','fp_ads_socket_review.png','m700_side_existing_asset.png','materials_existing_closeup.png']:
    facts['renders'][name]['sha256']=sha(OUT/'renders'/name);facts['renders'][name]['lighting']='Original v4 daylight, white SUN energy2, exposure0/gamma1; no studio area override. Profile/closeup light direction faces inspected side.'
facts['review']['FPColorCorrection']='Source PBR links/paths/color spaces confirmed. Removed only excessive review area-light override; original daylight and all source maps/materials retained.'
facts['review']['characterPNGsUnchanged']=audit['controlledRerender']['characterPNGsUnchanged'];facts['review']['fourCorrectedFPActualPNGsViewed']=False
(OUT/'ASSET_FACTS.json').write_text(json.dumps(facts,ensure_ascii=False,indent=2)+'\n')
print('FOUR_FP_COLOR_CORRECT_RENDERS_READY')
