"""Author real hand/bolt actions and a bind-calibrated small runtime overlay.
Source only. Uses frozen v4 read-only, never starts Unity or gameplay services.
"""
import bpy,math,json,hashlib
from pathlib import Path
from mathutils import Vector,Matrix,Quaternion

OUT=Path(__file__).resolve().parent.parent;BASE=OUT.parent/'first-person-v4'
def B(v):return Vector((v[0],v[2],v[1]))
def U(v):return [v.x,v.z,v.y]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def J(p,d,compact=False):p.write_text(json.dumps(d,ensure_ascii=False,indent=None if compact else 2,separators=(',',':') if compact else None)+'\n')
def smooth(v):return v*v*(3-2*v)
def mix(a,b,t):return a+(b-a)*t
def frame(t):return 1+round(t*30)
source_sha=sha(BASE/'source/realism-fp-v4.blend');fbx_sha=sha(BASE/'export/realism-fp-v4.fbx')
bpy.ops.wm.open_mainfile(filepath=str(BASE/'source/realism-fp-v4.blend'),use_scripts=False)
bpy.context.preferences.filepaths.save_version=0
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=28
scene.render.threads_mode='FIXED';scene.render.threads=2;scene.render.resolution_x=1440;scene.render.resolution_y=900;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG';scene.render.fps=30
arms=bpy.data.objects['FP_ArmsRig'];weapon=bpy.data.objects['M700_WeaponRig'];root=bpy.data.objects['WeaponRoot'];bolt=weapon.pose.bones['BOLT']
for ob in [arms,weapon]:
    ob.animation_data_clear()
    for pb in ob.pose.bones:pb.matrix_basis.identity();pb.rotation_mode='QUATERNION'
bpy.context.view_layer.update()
rest={b.name:b.matrix_local.copy() for b in arms.data.bones};rw=rest['jnt_r_hand'].translation.copy();re=rest['jnt_r_fore_arm'].translation.copy();rs=rest['jnt_r_arm'].translation.copy()
handmesh=bpy.data.objects['FP_R_Sleeve_Glove_LOD0'];fingers=['index','middle','ring','pinky','thumb'];tip={};lengths={}
for finger in fingers:
    names=['jnt_r_hand_'+finger+'_'+n for n in ['01','02','03']]
    direction=(rest[names[2]].translation-rest[names[1]].translation).normalized();group=handmesh.vertex_groups[names[2]].index
    points=[handmesh.matrix_world@v.co for v in handmesh.data.vertices if any(g.group==group and g.weight>.6 for g in v.groups)]
    scores=sorted(p.dot(direction) for p in points);limit=scores[int(len(scores)*.85)]
    cap=[p for p in points if p.dot(direction)>=limit];tip[finger]=sum(cap,Vector())/len(cap)
    p=[rest[n].translation.copy() for n in names]+[tip[finger]];lengths[finger]=[(b-a).length for a,b in zip(p,p[1:])]

animated=['jnt_r_arm','jnt_r_fore_arm','jnt_r_hand']+['jnt_r_hand_'+f+'_'+n for f in fingers for n in ['01','02','03']]
def reset():
    for pb in arms.pose.bones:pb.matrix_basis.identity()
    for pb in weapon.pose.bones:pb.matrix_basis.identity()
    bpy.context.view_layer.update()
def set_world(pb,matrix):pb.matrix=arms.matrix_world.inverted()@matrix;bpy.context.view_layer.update()
def arm(wrist,rotation):
    # Translate the off-screen shoulder just enough to retain both segment
    # lengths; forearm and phalanges never scale or change rest topology.
    elbow=wrist+(re-wrist).normalized()*(rw-re).length
    shoulder=elbow+(rs-elbow).normalized()*(re-rs).length
    rot=(re-rs).rotation_difference(elbow-shoulder).to_matrix().to_4x4()
    set_world(arms.pose.bones['jnt_r_arm'],Matrix.Translation(shoulder)@rot@Matrix.Translation(-rs)@rest['jnt_r_arm'])
    rot=(rw-re).rotation_difference(wrist-elbow).to_matrix().to_4x4()
    set_world(arms.pose.bones['jnt_r_fore_arm'],Matrix.Translation(elbow)@rot@Matrix.Translation(-re)@rest['jnt_r_fore_arm'])
    set_world(arms.pose.bones['jnt_r_hand'],Matrix.Translation(wrist)@rotation.to_matrix().to_4x4()@Matrix.Translation(-rw)@rest['jnt_r_hand'])

def fabrik(points,target,pole):
    points=[p.copy() for p in points];start=points[0].copy();ls=[(b-a).length for a,b in zip(points,points[1:])]
    axis=target-start
    if axis.length>=sum(ls)-.0001:
        axis.normalize();return [start]+[start+axis*sum(ls[:i]) for i in range(1,len(points))]
    # A real bent chain, seeded toward an authored knuckle arc, avoiding an
    # arbitrary shortest-path flip when the original bind finger is straight.
    direction=axis.normalized();bend=pole-start;perp=(bend-direction*bend.dot(direction)).normalized()
    for i in range(1,len(points)-1):points[i]=start+axis*(i/(len(points)-1))+perp*.038*math.sin(math.pi*i/(len(points)-1))
    for _ in range(70):
        points[-1]=target.copy()
        for i in range(len(points)-2,-1,-1):points[i]=points[i+1]+(points[i]-points[i+1]).normalized()*ls[i]
        points[0]=start.copy()
        for i in range(len(points)-1):points[i+1]=points[i]+(points[i+1]-points[i]).normalized()*ls[i]
        if (points[-1]-target).length<.000002:break
    return points

def solve_finger(finger,wrist,rotation,target=None,straight=False):
    names=['jnt_r_hand_'+finger+'_'+n for n in ['01','02','03']]
    tr=Matrix.Translation(wrist)@rotation.to_matrix().to_4x4()@Matrix.Translation(-rw)
    original=[rest[n].translation.copy() for n in names]+[tip[finger]]
    points=[tr@p for p in original]
    if straight:
        d=(points[1]-points[0]).normalized();points=[points[0]]+[points[0]+d*sum(lengths[finger][:i]) for i in range(1,4)]
    else:
        pole=wrist+B((.055,.035,.135)) if finger!='thumb' else wrist+B((-.085,.025,.080))
        points=fabrik(points,target,pole)
    for i,name in enumerate(names):
        source_direction=rotation@(original[i+1]-original[i]);destination=points[i+1]-points[i]
        q=source_direction.rotation_difference(destination)
        matrix=Matrix.Translation(points[i])@(q@rotation).to_matrix().to_4x4()@rest[name].to_3x3().to_4x4()
        set_world(arms.pose.bones[name],matrix)
    return (points[-1]-target).length if target is not None else 0

grip_rotation=Quaternion(B((0,1,0)),math.radians(20))
grip_wrist=root.matrix_world@B((.045,.015,-.045))
knob=root.matrix_world@B((.03320067,-.00635378,.04578915))
load_rotation=grip_rotation.copy();load_wrist=root.matrix_world@B((.088,.095,.060));load_round=root.matrix_world@B((.045,.065,.120))
styles={};contact_solver={}
styles['bind']={n:Quaternion() for n in animated if '_hand_' in n}
reset();arm(rw,Quaternion())
for f in fingers:solve_finger(f,rw,Quaternion(),straight=True)
styles['open']={n:arms.pose.bones[n].rotation_quaternion.copy() for n in styles['bind']}
reset();arm(grip_wrist,grip_rotation)
offsets={'index':(.001,.004,.006),'middle':(.003,-.001,0),'ring':(.004,-.005,-.007),'pinky':(.006,-.008,-.014),'thumb':(-.004,.004,-.002)}
for f in ['index','thumb']:contact_solver['bolt_'+f]=solve_finger(f,grip_wrist,grip_rotation,knob+B(offsets[f]))
# A small bolt knob is pinched by index/thumb. The other three fingers remain
# loosely curled beside the action instead of crushing five pads into one ball.
styles['bolt']={n:(arms.pose.bones[n].rotation_quaternion.copy() if ('_index_' in n or '_thumb_' in n) else styles['bind'][n].slerp(styles['open'][n],.25)) for n in styles['bind']}
reset();arm(load_wrist,load_rotation)
for f,offset in [('index',(.006,.004,-.010)),('thumb',(-.006,-.001,-.010))]:contact_solver['round_'+f]=solve_finger(f,load_wrist,load_rotation,load_round+B(offset))
styles['pinch']={n:(arms.pose.bones[n].rotation_quaternion.copy() if ('_index_' in n or '_thumb_' in n) else styles['bind'][n].slerp(styles['open'][n],.35)) for n in styles['bind']}
reset()

# Real source mechanism, never a fake whole-weapon animation.
bolt_rest=weapon.matrix_world@weapon.data.bones['BOLT'].matrix_local
def mechanism(lift,slide):
    bolt.location=(0,slide,0);bolt.rotation_quaternion=Quaternion((0,1,0),math.radians(lift));bpy.context.view_layer.update()
    return weapon.matrix_world@bolt.matrix@bolt_rest.inverted()
def pose(wrist,rotation,style,lift=0,slide=0):
    reset();mechanism(lift,slide);arm(wrist,rotation)
    for n,q in style.items():
        pb=arms.pose.bones[n];pb.rotation_quaternion=q;pb.location=(0,0,0);pb.scale=(1,1,1)
    bpy.context.view_layer.update()
def st(a,b,t):return {n:styles[a][n].slerp(styles[b][n],t) for n in styles[a]}
def node(t,w,q,style,lift=0,slide=0):return {'t':t,'w':w.copy(),'q':q.copy(),'style':style,'lift':lift,'slide':slide}
def at(nodes,t):
    for a,b in zip(nodes,nodes[1:]):
        if t<=b['t']+.000001:
            v=smooth(max(0,min(1,(t-a['t'])/(b['t']-a['t']))))
            return {'w':a['w'].lerp(b['w'],v),'q':a['q'].slerp(b['q'],v),'style':{n:a['style'][n].slerp(b['style'][n],v) for n in a['style']},'lift':mix(a['lift'],b['lift'],v),'slide':mix(a['slide'],b['slide'],v)}
    return nodes[-1]
open_delta=mechanism(65,.092);open_wrist=open_delta@grip_wrist;open_rotation=open_delta.to_quaternion()@grip_rotation
lift_delta=mechanism(65,0);lift_wrist=lift_delta@grip_wrist;lift_rotation=lift_delta.to_quaternion()@grip_rotation
away=rw+B((.055,.028,-.012));away_q=Quaternion(B((0,1,0)),math.radians(12))
clips={
 'OpenBolt':{'duration':1.90,'nodes':[
  node(0,rw,Quaternion(),styles['bind']),node(.17,away,away_q,styles['open']),node(.47,grip_wrist,grip_rotation,styles['open']),node(.60,grip_wrist,grip_rotation,styles['bolt']),
  node(.90,lift_wrist,lift_rotation,styles['bolt'],65,0),node(1.23,open_wrist,open_rotation,styles['bolt'],65,.092),node(1.35,open_wrist,open_rotation,styles['bolt'],65,.092),
  node(1.52,open_wrist+B((.045,.020,-.015)),open_rotation,styles['open'],65,.092),node(1.72,away,away_q,styles['open'],65,.092),node(1.90,rw,Quaternion(),styles['bind'],65,.092)],'contactRange':[.60,1.35]},
 'CloseBolt':{'duration':1.80,'nodes':[
  node(0,rw,Quaternion(),styles['bind'],65,.092),node(.17,away,away_q,styles['open'],65,.092),node(.43,open_wrist,open_rotation,styles['open'],65,.092),node(.56,open_wrist,open_rotation,styles['bolt'],65,.092),
  node(.94,lift_wrist,lift_rotation,styles['bolt'],65,0),node(1.19,grip_wrist,grip_rotation,styles['bolt'],0,0),node(1.31,grip_wrist,grip_rotation,styles['bolt']),node(1.48,away,away_q,styles['open']),node(1.80,rw,Quaternion(),styles['bind'])],'contactRange':[.56,1.31]},
 'LoadFixedRound':{'duration':1.90,'nodes':[
  node(0,rw,Quaternion(),styles['bind'],65,.092),node(.18,away,away_q,styles['open'],65,.092),node(.35,B((.36,-.45,.24)),load_rotation,styles['pinch'],65,.092),node(.77,load_wrist,load_rotation,styles['pinch'],65,.092),
  node(.95,load_wrist+B((0,-.040,-.008)),load_rotation,styles['pinch'],65,.092),
  node(1.10,load_wrist+B((-.035,-.040,-.008)),load_rotation,styles['pinch'],65,.092),node(1.20,load_wrist+B((-.041,-.045,-.008)),load_rotation,styles['pinch'],65,.092),
  node(1.37,load_wrist+B((.035,.015,-.025)),load_rotation,styles['open'],65,.092),node(1.63,away,away_q,styles['open'],65,.092),node(1.90,rw,Quaternion(),styles['bind'],65,.092)],'contactRange':[.35,1.20]}}

# A single generic visual round, original project-owned geometry, no physics.
roundroot=bpy.data.objects.new('LoadRoundVisual',None);bpy.context.collection.objects.link(roundroot)
def mat(name,color,metal,rough):
    ma=bpy.data.materials.new(name);ma.diffuse_color=(*color,1);ma.use_nodes=True;sh=ma.node_tree.nodes.get('Principled BSDF');sh.inputs['Base Color'].default_value=(*color,1);sh.inputs['Metallic'].default_value=metal;sh.inputs['Roughness'].default_value=rough;return ma
brass=mat('FP_LoadRound_Brass',(.36,.24,.075),.85,.32);copper=mat('FP_LoadRound_Copper',(.34,.13,.065),.78,.31)
def lathe(name,profile,ma):
    vertices=[];faces=[];n=32
    for z,r in profile:
        for i in range(n):a=2*math.pi*i/n;vertices.append((r*math.cos(a),z,r*math.sin(a)))
    for j in range(len(profile)-1):
        for i in range(n):faces.append((j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i))
    faces.append(tuple(range(n-1,-1,-1)));faces.append(tuple((len(profile)-1)*n+i for i in range(n)))
    me=bpy.data.meshes.new(name);me.from_pydata(vertices,[],faces);me.update();ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob);ob.parent=roundroot;me.materials.append(ma)
    for p in me.polygons:p.use_smooth=len(p.vertices)==4
    bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob;bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.normals_make_consistent(inside=False);bpy.ops.uv.smart_project(island_margin=.02);bpy.ops.object.mode_set(mode='OBJECT')
    return ob
case=lathe('LoadRoundCase',[(-.035,.0054),(-.033,.0058),(-.030,.0054),(.007,.0051),(.012,.0041),(.016,.0041)],brass)
projectile=lathe('LoadRoundProjectile',[(.012,.0039),(.027,.0039),(.032,.0025),(.036,.0003)],copper)
round_relative=load_round-load_wrist
def round_pose(name,t,data):
    visible=name=='LoadFixedRound' and .30<=t<1.20
    roundroot.location=data['w']+round_relative;roundroot.rotation_quaternion=Quaternion();roundroot.rotation_mode='QUATERNION'
    for ob in [case,projectile]:ob.hide_render=not visible
    return {'visible':visible,'position':U(roundroot.location),'rotation':[0,0,0,1]}

def bone_path(ob,name):
    names=[];pb=ob.data.bones[name]
    while pb:names.append(pb.name);pb=pb.parent
    parent=ob;prefix=[]
    while parent:prefix.append(parent.name);parent=parent.parent
    return '/'.join(list(reversed(prefix))+list(reversed(names)))
targets=[(arms,n) for n in animated]+[(weapon,'BOLT')]
bind_world={(ob.name,n):ob.matrix_world@ob.data.bones[n].matrix_local for ob,n in targets}
S=Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))
def pack(matrix):
    m=S@matrix@S;p=m.translation;q=m.to_quaternion();return [round(v,7) for v in [p.x,p.y,p.z,q.x,q.y,q.z,q.w]]
overlay={'schema':'devgame.fp-bind-delta.v1','version':'first-person-animation-v1','units':'metres','fps':30,'space':'camera wrapper local, Unity +Z forward/+Y up; source-v4 closed bind captured before network pose','baseFbxSha256':fbx_sha,'bones':[{'path':bone_path(ob,n),'bindPositionWrapperUnity':U(bind_world[(ob.name,n)].translation)} for ob,n in targets],'application':'desiredWrapperMatrix = sampleDeltaMatrix * capturedBindWrapperMatrix; localMatrix = inverse(actualParentWrapperMatrix) * desiredWrapperMatrix. Apply parent bones before children. Never use these quaternions directly as localRotation.','clips':[]}
actions={};diagnostics={};contact_frames=[]
for name,clip in clips.items():
    reset();actions[name]={}
    for ob,suffix in [(arms,'Hands'),(weapon,'Mechanism')]:
        ob.animation_data_create();action=bpy.data.actions.new('M700_'+name+'_'+suffix);action.use_fake_user=True;ob.animation_data.action=action;actions[name][ob.name]=action.name
    samples=[];max_left_delta=0;max_scale_error=0;contact_error=[]
    for i in range(round(clip['duration']*30)+1):
        t=i/30;data=at(clip['nodes'],t)
        # During actual bolt contact use the mechanism matrix for the whole
        # hand, rather than interpolating its attachment away from the knob.
        if name in ['OpenBolt','CloseBolt'] and clip['contactRange'][0]-1e-6<=t<=clip['contactRange'][1]+1e-6:
            delta=mechanism(data['lift'],data['slide']);data['w']=delta@grip_wrist;data['q']=delta.to_quaternion()@grip_rotation;data['style']=styles['bolt']
        pose(data['w'],data['q'],data['style'],data['lift'],data['slide'])
        fr=frame(t)
        for n in animated:
            pb=arms.pose.bones[n]
            for channel in ['location','rotation_quaternion','scale']:pb.keyframe_insert(channel,frame=fr,group=n)
            max_scale_error=max(max_scale_error,max(abs(s-1) for s in pb.scale))
        for channel in ['location','rotation_quaternion']:bolt.keyframe_insert(channel,frame=fr,group='BOLT')
        for pb in arms.pose.bones:
            if pb.name.startswith('jnt_l_'):max_left_delta=max(max_left_delta,max(abs(v-(1 if a==b else 0)) for a,row in enumerate(pb.matrix_basis) for b,v in enumerate(row)))
        deltas=[{'pq':pack(ob.matrix_world@ob.pose.bones[n].matrix@bind_world[(ob.name,n)].inverted())} for ob,n in targets]
        prop=round_pose(name,t,data)
        roundroot.keyframe_insert('location',frame=fr);roundroot.keyframe_insert('rotation_quaternion',frame=fr)
        for ob in [case,projectile]:ob.keyframe_insert('hide_render',frame=fr)
        samples.append({'t':round(t,6),'delta':deltas,'round':prop})
        if name in ['OpenBolt','CloseBolt'] and clip['contactRange'][0]<=t<=clip['contactRange'][1]:
            # The wrist is attached to the actual moving BOLT, not an empty.
            delta=weapon.matrix_world@bolt.matrix@bolt_rest.inverted();contact_error.append((arms.pose.bones['jnt_r_hand'].matrix.translation-delta@grip_wrist).length)
    for ob in [arms,weapon]:
        for fc in ob.animation_data.action.fcurves:
            for k in fc.keyframe_points:k.interpolation='LINEAR'
    diagnostics[name]={'maxLeftMatrixBasisChange':max_left_delta,'maxAnimatedBoneScaleError':max_scale_error,'maxBoltGripWristAttachmentErrorMetres':max(contact_error,default=0),'sampleCount':len(samples),'duration':clip['duration']}
    overlay['clips'].append({'name':name,'duration':clip['duration'],'loop':False,'contactRange':clip['contactRange'],'samples':samples,'actions':actions[name]})

# Do not confuse the source prop's own editing action with the production hand
# clips. Runtime prop samples above are explicit per clip, including visibility.
roundroot.animation_data_clear()
for ob in [case,projectile]:ob.animation_data_clear();ob.hide_render=True
reset();arms.animation_data.action=bpy.data.actions[actions['OpenBolt'][arms.name]];weapon.animation_data.action=bpy.data.actions[actions['OpenBolt'][weapon.name]];scene.frame_start=1;scene.frame_end=58;scene.frame_set(1)
J(OUT/'export/FP_M700_ACTIONS.json',overlay,compact=True)
J(OUT/'source/animation-report.json',{'status':'Authored source/actions/data overlay; offline poses and contacts pending visual review; Unity unverified','sourceV4Sha256':source_sha,'baseFbxSha256':fbx_sha,'boneCount':len(arms.data.bones),'weaponBoneCount':len(weapon.data.bones),'targetPaths':overlay['bones'],'fingerLengthsMetres':lengths,'fingerTipReferencesBlender':{f:list(p) for f,p in tip.items()},'contactTargetsBlender':{'knob':list(knob),'round':list(load_round)},'fabrikEndpointResidualMetres':contact_solver,'clips':diagnostics,'weaponRootAnimated':False,'leftHandAnimated':False,'roundGameplayAuthority':False})
bpy.ops.file.make_paths_relative();bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/fp-m700-actions-v1.blend'))
# Separate optional prop FBX at its own origin, no viewmodel geometry duplication.
roundroot.location=(0,0,0);bpy.ops.object.select_all(action='DESELECT')
for ob in [roundroot,case,projectile]:ob.select_set(True)
bpy.context.view_layer.objects.active=roundroot
for ob in [case,projectile]:
    mod=ob.modifiers.new('Export triangles','TRIANGULATE');mod.keep_custom_normals=True
bpy.ops.export_scene.fbx(filepath=str(OUT/'export/load-round-visual.fbx'),use_selection=True,object_types={'MESH','EMPTY'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',bake_anim=False,add_leaf_bones=False,use_tspace=True,path_mode='RELATIVE')
J(OUT/'ROUND_PROP.json',{'version':'first-person-animation-v1','source':'source/fp-m700-actions-v1.blend','fbx':'export/load-round-visual.fbx','sha256':sha(OUT/'export/load-round-visual.fbx'),'units':'metres','forwardUnity':'+Z','upUnity':'+Y','overallLengthMetres':.071,'caseLengthMetres':.051,'pivot':'Local0; visual length -.035 through +.036 along UnityZ','meshes':['LoadRoundCase','LoadRoundProjectile'],'materials':[{'materialName':'FP_LoadRound_Brass','baseColor':[.36,.24,.075,1],'metallic':.85,'roughness':.32},{'materialName':'FP_LoadRound_Copper','baseColor':[.34,.13,.065,1],'metallic':.78,'roughness':.31}],'maps':None,'provenance':'Original DevGame visual game prop, authored here; no external source or additional licence','gameplayAuthority':False,'status':'Geometry/material source/export; Unity render unverified'})
assert sha(BASE/'source/realism-fp-v4.blend')==source_sha and sha(BASE/'export/realism-fp-v4.fbx')==fbx_sha
print('FP_ACTIONS_AUTHORED',json.dumps(diagnostics),flush=True)
