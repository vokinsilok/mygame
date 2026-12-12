"""Source-only v4: реальные длины предплечий/матовые материалы; frozen v3 read-only."""
import bpy,math,json,hashlib
from pathlib import Path
from mathutils import Vector,Matrix
from mathutils.bvhtree import BVHTree
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3];V3=OUT.parent/'first-person-v3'
def B(v):return Vector((v[0],v[2],v[1]))
def U(v):return Vector((v[0],v[2],v[1]))
def J(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def uv_hash(o):return hashlib.sha256(b''.join(float(a).hex().encode() for x in o.data.uv_layers.active.data for a in x.uv)).hexdigest()
def weights_hash(o):return hashlib.sha256(repr([[(g.group,round(g.weight,9)) for g in v.groups] for v in o.data.vertices]).encode()).hexdigest()
def bounds(obs):
    p=[U(o.matrix_world@v.co) for o in obs for v in o.data.vertices]
    return {'min':[min(v[i] for v in p) for i in range(3)],'max':[max(v[i] for v in p) for i in range(3)]}
def weapon_signature():
    rows=[]
    for o in bpy.data.objects:
        if o.name in ['M700_Rifle_LOD0','M700_ReceiverRail']:
            rows.append([o.name,[list(v.co) for v in o.data.vertices],uv_hash(o),[list(r) for r in o.matrix_world]])
        if o.name=='M700_WeaponRig':rows.append([o.name,[(b.name,list(b.head_local),list(b.tail_local)) for b in o.data.bones],[list(r) for r in o.matrix_world]])
        if o.name in ['WeaponRoot','Muzzle','BOLT','BoltPivot','Eject','ADS']:rows.append([o.name,[list(r) for r in o.matrix_world]])
    return hashlib.sha256(repr(rows).encode()).hexdigest()
bpy.ops.wm.open_mainfile(filepath=str(V3/'source/realism-fp-v3.blend'),use_scripts=False);bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene;rig=bpy.data.objects['FP_ArmsRig'];arms=[bpy.data.objects[n] for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']];gun=[bpy.data.objects[n] for n in ['M700_Rifle_LOD0','M700_ReceiverRail']]
uv_before={o.name:uv_hash(o) for o in arms};weights_before={o.name:weights_hash(o) for o in arms}
rig.animation_data_clear()
for pb in rig.pose.bones:pb.matrix_basis.identity()
bpy.context.view_layer.update();weapon_before=weapon_signature()
# Similar to the native outdoor hold: real verticalFOV70, 16:9, daylight with
# broad sky fill. Neutral empty background is a producer setup, not a game frame.
for o in list(bpy.data.objects):
    if o.type=='LIGHT':bpy.data.objects.remove(o,do_unlink=True)
world=bpy.data.worlds.new('V4_Daylight_SkyFill');scene.world=world;world.use_nodes=True
bg=world.node_tree.nodes.get('Background');bg.inputs['Color'].default_value=(.32,.42,.58,1);bg.inputs['Strength'].default_value=.65
ld=bpy.data.lights.new('V4_DaylightSun','SUN');lo=bpy.data.objects.new('V4_DaylightSun',ld);bpy.context.collection.objects.link(lo);ld.energy=2.0;ld.angle=math.radians(1.5)
lo.rotation_euler=Vector((.3,1.0,-1.5)).to_track_quat('-Z','Y').to_euler()
scene.render.engine='CYCLES';scene.cycles.samples=40;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2
scene.render.resolution_x=1600;scene.render.resolution_y=900;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast'
camera=bpy.data.objects['FP_Camera'];scene.camera=camera;camera.location=(0,0,0);camera.data.clip_start=.025;camera.data.sensor_fit='VERTICAL';camera.data.lens=camera.data.sensor_height/(2*math.tan(math.radians(70)/2))
scene.render.filepath=str(OUT/'preview/v3-baseline-daylight.png');bpy.ops.render.render(write_still=True)
old={b.name:{'head':b.head_local.copy(),'tail':b.tail_local.copy()} for b in rig.data.bones};mapping={n:Matrix.Identity(4) for n in old};pose={}
for side in ['r','l']:
    pre='jnt_'+side+'_';w=old[pre+'hand']['head'];e=old[pre+'fore_arm']['head']
    tw=w.copy() if side=='r' else w+B((0,0,-.105))
    te=B((.34,-.41,.19)) if side=='r' else B((-.08,-.43,.41))
    source=(w-e).normalized();rotation=(w-e).rotation_difference(tw-te).to_matrix();ratio=(tw-te).length/(w-e).length
    stretch=Matrix.Identity(3)
    for i in range(3):
        for j in range(3):stretch[i][j]+=(ratio-1)*source[i]*source[j]
    fore=Matrix.Translation(te)@(rotation@stretch).to_4x4()@Matrix.Translation(-e);hand=Matrix.Translation(tw-w)
    for n in old:
        if n.startswith(pre):mapping[n]=hand if 'hand' in n else fore
    pose[side]={'wrist_unity':list(U(tw)),'elbow_unity':list(U(te)),'oldWristElbowDistanceMetres':(w-e).length,'wristElbowDistanceMetres':(tw-te).length,'handScale':1,'handRotationChanged':False,'supportGripMovedBackMetres':.105 if side=='l' else 0,'method':'correct forearm longitudinal stretch; preserve radial section and existing anatomical hand'}
for ob in arms:
    names={g.index:g.name for g in ob.vertex_groups}
    for v in ob.data.vertices:
        p=Vector();total=0
        for g in v.groups:p+=(mapping.get(names[g.group],Matrix.Identity(4))@v.co)*g.weight;total+=g.weight
        if total:v.co=p/total
    ob.data.update()
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);bpy.context.view_layer.objects.active=rig;bpy.ops.object.mode_set(mode='EDIT')
for n,b in old.items():rig.data.edit_bones[n].head=mapping[n]@b['head'];rig.data.edit_bones[n].tail=mapping[n]@b['tail']
bpy.ops.object.mode_set(mode='OBJECT')
# Left hand remains the same articulated clamp, positioned farther back on the
# actual wooden fore-end. Correct only shallow contact after this translation.
bpy.context.view_layer.update();points=[];faces=[]
for ob in gun:
    base=len(points);points.extend([ob.matrix_world@v.co for v in ob.data.vertices]);faces.extend([tuple(base+i for i in p.vertices) for p in ob.data.polygons])
surface=BVHTree.FromPolygons(points,faces,all_triangles=False);retouch={}
for ob in arms:
    if ob.name!='FP_L_Sleeve_Glove_LOD0':continue
    names={g.index:g.name for g in ob.vertex_groups};changed=set();maximum=0
    for _ in range(2):
        for v in ob.data.vertices:
            if sum(g.weight for g in v.groups if 'hand' in names[g.group])<.8:continue
            wp=ob.matrix_world@v.co;hit,normal,face,distance=surface.find_nearest(wp,.008)
            if hit is not None and (wp-hit).dot(normal)<-.00015:
                shift=hit+normal*.0008-wp;v.co=ob.matrix_world.inverted()@(wp+shift);changed.add(v.index);maximum=max(maximum,shift.length)
    ob.data.update();retouch[ob.name]={'vertices':len(changed),'maximumShiftMetres':maximum,'clearanceMetres':.0008}
entries=json.loads((OUT/'MATERIALS.json').read_text())['materials']
for e in entries:
    if not e['materialName'].startswith('MI_'):continue
    ma=bpy.data.materials[e['materialName']];ma.use_nodes=True;ns=ma.node_tree.nodes;ns.clear();lk=ma.node_tree.links;sh=ns.new('ShaderNodeBsdfPrincipled');op=ns.new('ShaderNodeOutputMaterial');lk.new(sh.outputs[0],op.inputs['Surface']);sh.inputs['Metallic'].default_value=0
    for role in ['BaseColor','Normal','MetallicSmoothness']:
        im=bpy.data.images.load(str(REPO/e['maps'][role]),check_existing=True);im.colorspace_settings.name='sRGB' if role=='BaseColor' else 'Non-Color';tx=ns.new('ShaderNodeTexImage');tx.image=im
        if role=='BaseColor':lk.new(tx.outputs[0],sh.inputs['Base Color'])
        elif role=='Normal':
            nm=ns.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=e['normalStrength'];lk.new(tx.outputs[0],nm.inputs['Color']);lk.new(nm.outputs[0],sh.inputs['Normal'])
        else:
            inv=ns.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;lk.new(tx.outputs['Alpha'],inv.inputs[1]);lk.new(inv.outputs[0],sh.inputs['Roughness'])
grip=bpy.data.objects['LeftHandGrip'];grip.location.z-=0 # explicit source Blender forward is Y
grip.location.y-=.105
scene.camera=camera;scene.render.filepath=str(OUT/'preview/v4-fp-daylight.png');bpy.ops.render.render(write_still=True)
d=bpy.data.cameras.new('V4_GripInspection');c=bpy.data.objects.new('V4_GripInspection',d);bpy.context.collection.objects.link(c);c.location=B((-.48,.04,.13));c.rotation_euler=(B((.13,-.24,.47))-c.location).to_track_quat('-Z','Y').to_euler();d.lens=44;d.clip_start=.01
scene.camera=c;scene.render.filepath=str(OUT/'preview/v4-grip-inspection.png');bpy.ops.render.render(write_still=True)
scene.camera=camera;bpy.ops.file.make_paths_relative();bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/realism-fp-v4.blend'))
contract=json.loads((V3/'CAMERA_AND_SOCKETS.json').read_text());contract['version']='realism-fp-v4';contract['camera']['actual_blender_angle_y_degrees']=math.degrees(camera.data.angle_y);contract['camera']['production_resolution']=[1600,900];contract['arms']=pose;contract['sockets_weapon_local']['LeftHandGrip'][2]-=.105;contract['bounds_all_unity']=bounds(gun+arms);contract['source_change']='v3 forearm overstretch corrected; hand scale/weapon geometry/weapon skeleton/BOLT/Muzzle/root unchanged'
J(OUT/'CAMERA_AND_SOCKETS.json',contract)
poses=json.loads((V3/'POSES.json').read_text());poses['version']='realism-fp-v4';poses['rest']='v4: локти подведены под естественную длину предплечий, опорная кисть на10.5см ближе к коробке; исходный артикулированный bind хват/rig сохранён.';J(OUT/'POSES.json',poses)
J(OUT/'source/production-report.json',{'status':'source/материалы/поза подготовлены; actual image inspection и FBX pending','baselineNative':'work/art-sample/native-r4/02-workshop.png','diagnosis':'v3 wrist-elbow lengths ~.606/.422m produced overstretched flat forearm stripe; source glossy cloth channels also require material correction','pose':pose,'contactRetouch':retouch,'weaponSignaturePreserved':weapon_before==weapon_signature(),'armUvPreserved':{o.name:uv_hash(o)==uv_before[o.name] for o in arms},'armWeightsPreserved':{o.name:weights_hash(o)==weights_before[o.name] for o in arms},'armBones':len(rig.data.bones),'armVertices':{o.name:len(o.data.vertices) for o in arms},'render':'Cycles40 CPU2threads 1600x900; matched daylight setup before/after; actual vertical angle_y70','fullHandReload':False,'weaponScaleChanged':False})
print('V4_PREVIEWS_READY')
