"""CC0 M700 + анатомические руки v2; source-only, Blender4.5 CPU2."""
import bpy,math,json,hashlib,sys
from pathlib import Path
from mathutils import Vector,Matrix,Quaternion
from mathutils.bvhtree import BVHTree
OUT=Path(__file__).resolve().parent.parent
REPO=OUT.parents[3];V2=OUT.parent/'first-person-v2';VENDOR=OUT.parent/'vendor/stein-m700/extracted/Assets'
def B(v):return Vector((v[0],v[2],v[1]))
def U(v):return Vector((v[0],v[2],v[1]))
def J(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def bounds(obs):
    p=[U(o.matrix_world@v.co) for o in obs for v in o.data.vertices]
    return {'min':[min(v[i] for v in p) for i in range(3)],'max':[max(v[i] for v in p) for i in range(3)]}
def uv_hash(o):
    return hashlib.sha256(b''.join(float(a).hex().encode() for x in o.data.uv_layers.active.data for a in x.uv)).hexdigest()
bpy.ops.wm.open_mainfile(filepath=str(V2/'source/realism-fp-v2.blend'),use_scripts=False)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene
rig=bpy.data.objects['FP_ArmsRig'];arms=[bpy.data.objects[n] for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']]
uv_before={o.name:uv_hash(o) for o in arms}
# Keep the actual v2 anatomy, textures, UV and influences. Only this derivative's
# bind hold is reposed for a conventional wooden stock, not a pistol grip.
rig.animation_data_clear()
for pb in rig.pose.bones:pb.matrix_basis.identity()
old={b.name:{'head':b.head_local.copy(),'tail':b.tail_local.copy(),'matrix':b.matrix_local.copy()} for b in rig.data.bones}
mapping={n:Matrix.Identity(4) for n in old}
pose_desc={}
def transform_at(head,target,rotation):
    return Matrix.Translation(target)@rotation.to_4x4()@Matrix.Translation(-head)
for side in ['r','l']:
    pre='jnt_'+side+'_';w=old[pre+'hand']['head'];e=old[pre+'fore_arm']['head']
    if side=='r':
        tw=B((.194,-.165,.300));te=B((.42,-.48,.14));rh=Quaternion(Vector((1,0,0)),math.radians(60)).to_matrix()
    else:
        tw=B((.060,-.230,.720));te=B((-.30,-.44,.28));rh=Matrix.Identity(3)
    rf=(w-e).rotation_difference(tw-te).to_matrix()
    # A measured 3D forearm affine maps both endpoints; no scaling of hands.
    src=(w-e).normalized();dst=(tw-te).normalized();scale=(tw-te).length/(w-e).length
    stretch=Matrix.Identity(3)
    for i in range(3):
        for j in range(3):stretch[i][j]+=(scale-1)*src[i]*src[j]
    fore=rf@stretch
    for n in old:
        if n.startswith(pre):mapping[n]=transform_at(e,te,fore) if 'hand' not in n else transform_at(w,tw,rh)
    def articulate(names,directions):
        # Preserve each source anatomical segment length; bend actual skin via
        # its original influences, then store the adjusted hold as bind pose.
        p=mapping[names[0]]@old[names[0]]['head']
        for i,n in enumerate(names):
            segment=(old[names[i+1]]['head']-old[n]['head']) if i+1<len(names) else (old[n]['head']-old[names[i-1]]['head'])
            wanted=Vector(directions[i]).normalized()
            rr=(rh@segment).rotation_difference(wanted).to_matrix()@rh
            mapping[n]=transform_at(old[n]['head'],p,rr)
            p=p+wanted*segment.length
    if side=='r':
        articulate([pre+'hand_index_meta']+[pre+'hand_index_'+str(i).zfill(2) for i in [1,2,3]],[(.0024,.0347,-.0235),(.001,.040,-.005),(-.003,.022,-.003),(-.003,.022,-.003)])
    else:
        articulate([pre+'hand_thumb_'+str(i).zfill(2) for i in [1,2,3]],[(.041,.004,.017),(.004,.022,.023),(.002,.015,.005)])
    pose_desc[side]={'wrist_unity':list(U(tw)),'elbow_unity':list(U(te)),'forearmLengthRatio':scale,'handUniformScale':1,'handRotationBlenderXDegrees':60 if side=='r' else 0}
for ob in arms:
    names={g.index:g.name for g in ob.vertex_groups}
    for v in ob.data.vertices:
        p=Vector();total=0
        for g in v.groups:
            p+=(mapping.get(names[g.group],Matrix.Identity(4))@v.co)*g.weight;total+=g.weight
        v.co=p/total if total else v.co
    ob.data.update()
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True);bpy.context.view_layer.objects.active=rig;bpy.ops.object.mode_set(mode='EDIT')
for n,b in old.items():
    eb=rig.data.edit_bones[n];eb.head=mapping[n]@b['head'];eb.tail=mapping[n]@b['tail']
bpy.ops.object.mode_set(mode='OBJECT')
# Remove UR26 entirely in this in-memory derivative, keep studio/camera/arms.
for ob in list(bpy.data.objects):
    if ob not in arms and ob!=rig and ob.type in ['MESH','EMPTY','ARMATURE']:bpy.data.objects.remove(ob,do_unlink=True)
bpy.ops.import_scene.fbx(filepath=str(VENDOR/'SKM_SniperR700.fbx'),use_anim=False)
weaponrig=bpy.data.objects['Skeleton'];weaponrig.name='M700_WeaponRig';weaponrig.data.name='M700_SourceSkeleton'
gun=[bpy.data.objects[n] for n in ['FRAME_LOD0','FRAME_LOD0.001']]
gun[0].name='M700_ReceiverRail';gun[1].name='M700_Rifle_LOD0'
root=bpy.data.objects.new('WeaponRoot',None);bpy.context.collection.objects.link(root);root.location=B((.16,-.17,.42))
weaponrig.parent=root;weaponrig.location=(0,0,0);weaponrig.rotation_euler=(0,0,math.pi)
bpy.context.view_layer.update()
ma=bpy.data.materials.new('FP_M700');ma.use_nodes=True;nodes=ma.node_tree.nodes;nodes.clear();lk=ma.node_tree.links
sh=nodes.new('ShaderNodeBsdfPrincipled');out=nodes.new('ShaderNodeOutputMaterial');lk.new(sh.outputs[0],out.inputs['Surface'])
images={}
for role,path in {'BaseColor':VENDOR/'T_SniperR700_C.png','Normal':VENDOR/'T_SniperR700_N.png','MetallicSmoothness':OUT/'textures/T_M700_MetallicSmoothness.png','AO':OUT/'textures/T_M700_AO.png'}.items():
    im=bpy.data.images.load(str(path),check_existing=True);im.colorspace_settings.name='sRGB' if role=='BaseColor' else 'Non-Color';images[role]=im
    tx=nodes.new('ShaderNodeTexImage');tx.image=im;tx.label=role;tx.extension='REPEAT'
    if role=='BaseColor':lk.new(tx.outputs['Color'],sh.inputs['Base Color'])
    elif role=='Normal':
        nm=nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=1;lk.new(tx.outputs['Color'],nm.inputs['Color']);lk.new(nm.outputs[0],sh.inputs['Normal']);normaltex=tx
    elif role=='MetallicSmoothness':
        sep=nodes.new('ShaderNodeSeparateColor');lk.new(tx.outputs[0],sep.inputs[0]);lk.new(sep.outputs['Red'],sh.inputs['Metallic']);inv=nodes.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;lk.new(tx.outputs['Alpha'],inv.inputs[1]);lk.new(inv.outputs[0],sh.inputs['Roughness'])
for ob in gun:
    ob.data.materials.clear();ob.data.materials.append(ma)
    for p in ob.data.polygons:p.material_index=0
    ob.data.uv_layers.active_index=0
    ob['source']='Stein Games M700 CC0; source geometry/normals/UV unchanged'
# Contact retouch on this derivative only: preserve anatomy/weights/UV and move
# shallow hand vertices out of the actual wooden/metal surface by 0.8 mm.
bpy.context.view_layer.update()
gp=[];gf=[]
for ob in gun:
    me=ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh();base=len(gp)
    gp.extend([ob.matrix_world@v.co for v in me.vertices]);gf.extend([tuple(base+i for i in p.vertices) for p in me.polygons])
    ob.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh_clear()
surface=BVHTree.FromPolygons(gp,gf,all_triangles=False)
contact_retouch={}
for ob in arms:
    names={g.index:g.name for g in ob.vertex_groups};changed=set();maximum=0
    for _ in range(2):
        for v in ob.data.vertices:
            hand=sum(g.weight for g in v.groups if 'hand' in names[g.group])
            if hand<.8:continue
            wp=ob.matrix_world@v.co;hit,normal,face,distance=surface.find_nearest(wp,.012)
            if hit is not None and (wp-hit).dot(normal)<-.00015:
                shift=(hit+normal*.0008)-wp
                v.co=ob.matrix_world.inverted()@(wp+shift);changed.add(v.index);maximum=max(maximum,shift.length)
    ob.data.update();contact_retouch[ob.name]={'vertices':len(changed),'maximumShiftMetres':maximum,'clearanceMetres':.0008,'scope':'hand vertices with >=.8 hand weight and surface penetration shallower than12mm'}
def socket(name,pos):
    ob=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(ob);ob.parent=root;ob.location=B(pos);ob.empty_display_size=.012;return ob
sockets={'Muzzle':[0,.03057456,.7372992],'Eject':[.012,.02754,.1449125],'ADS':[0,.054016,.143228],'RightHandGrip':[.034,.005,-.120],'LeftHandGrip':[-.100,-.060,.300],'RearIron':[0,.05172,.06214],'FrontIron':[0,.054016,.717086]}
for n,p in sockets.items():socket(n,p)
bp=socket('BoltPivot',[-.0000827,.030479,.141414]);bp['binding']='M700_WeaponRig/BOLT; source bolt actual weighted bone; pivot is lookup only'
scene.render.engine='CYCLES';scene.cycles.samples=40;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2
scene.render.resolution_x=1600;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX'
scene.world.color=(.1,.1,.1)
def cam(name,p,target,lens):
    d=bpy.data.cameras.new(name);ob=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(ob);ob.location=B(p);ob.rotation_euler=(B(target)-ob.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.01;scene.camera=ob;return ob
close=cam('M700_ProductionCloseup',(-.58,.10,.13),(.14,-.22,.48),44)
scene.camera=close;scene.render.filepath=str(OUT/'preview/v3-production-closeup.png');bpy.ops.render.render(write_still=True)
if '--normal-comparison' in sys.argv:
    comparison=OUT/'preview/normal-comparison';comparison.mkdir(exist_ok=True)
    scene.render.filepath=str(comparison/'original.png');bpy.ops.render.render(write_still=True)
    candidate=bpy.data.images.load(str(OUT/'textures/T_M700_Normal_YFlip_Candidate.png'),check_existing=True);candidate.colorspace_settings.name='Non-Color';normaltex.image=candidate
    scene.render.filepath=str(comparison/'green-flipped.png');bpy.ops.render.render(write_still=True)
    normaltex.image=images['Normal']
scene.camera=bpy.data.objects['FP_Camera'];scene.camera.data.clip_start=.025;scene.camera.data.sensor_fit='VERTICAL';scene.camera.data.lens=scene.camera.data.sensor_height/(2*math.tan(math.radians(70)/2));scene.render.filepath=str(OUT/'preview/v3-fp-hold.png');bpy.ops.render.render(write_still=True)
right=cam('M700_RightSideInspection',(.78,.015,.36),(.17,-.24,.56),55);scene.render.filepath=str(OUT/'preview/v3-right-side.png');bpy.ops.render.render(write_still=True)
scene.camera=bpy.data.objects['FP_Camera']
bpy.ops.file.make_paths_relative();bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/realism-fp-v3.blend'))
material_entries=json.loads((V2/'MATERIALS.json').read_text())['materials']
material_entries=[e for e in material_entries if e['materialName'].startswith('MI_')]
material_entries.append({'materialName':'FP_M700','baseColor':[1,1,1,1],'roughness':.5,'metallic':1,'normalStrength':1,'alphaMode':'Opaque','maps':{r:str(Path(im.filepath_from_user()).resolve().relative_to(REPO)) for r,im in images.items()}})
J(OUT/'MATERIALS.json',{'schemaVersion':1,'pathBase':'repo-root','materials':material_entries,'normalConvention':'Original RGB retained after direct original/Gflip render comparison; Gflip produced inconsistent rail/screw bevel shading. No importer green flip. Native tangent verification pending.','notes':['MetallicSmoothness: R=originalMAOR.R,A=originalMAOR.B (already inverted roughness); AO=originalMAOR.G','Author BaseColor and weapon UV preserved. Arm color/normal v1 and metallic correction v2 shared read-only.']})
J(OUT/'CAMERA_AND_SOCKETS.json',{'version':'realism-fp-v3','units':'metres','unity_axes':{'right':'+X','up':'+Y','forward':'+Z'},'camera':{'position':[0,0,0],'vertical_fov_degrees':70,'actual_blender_angle_y_degrees':math.degrees(scene.camera.data.angle_y),'near_clip':.025},'placement_note':'Single import wrapper at camera origin, identity rotation/scale. WeaponRoot inside FBX is already (.16,-.17,.42); do not repeat offset.','WeaponRoot':{'camera_relative_position':[.16,-.17,.42],'euler_degrees':[0,0,0],'bounds_world_unity':bounds(gun)},'sockets_weapon_local':sockets,'moving_pivots_weapon_local':{'BoltPivot':[-.0000827,.030479,.141414]},'bolt_binding':{'rig':'M700_WeaponRig','bone':'BOLT','source_forward':'-Y in source weaponrig before rotation180Z','fixed_magazine':True},'arms':pose_desc,'bounds_all_unity':bounds(gun+arms)})
J(OUT/'source/production-report.json',{'status':'source/initial materials and articulated derivative hold prepared; producer image inspection pending; FBX pending','weapon_meshes':2,'weapon_triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in gun),'weapon_vertices':sum(len(o.data.vertices) for o in gun),'weapon_bones':len(weaponrig.data.bones),'arm_vertices':{o.name:len(o.data.vertices) for o in arms},'arm_bones':len(rig.data.bones),'arm_uv_preserved':{o.name:uv_hash(o)==uv_before[o.name] for o in arms},'arms_hold':pose_desc,'contact_retouch':contact_retouch,'render':'Cycles40 CPU2threads 1600x1000','source_geometry_unchanged':True,'full_hand_reload':False})
print('V3_PRODUCTION_PREVIEWS_READY')
