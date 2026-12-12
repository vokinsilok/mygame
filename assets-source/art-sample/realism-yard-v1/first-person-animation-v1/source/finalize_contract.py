"""Add exact stable rest states and authoring sockets; freeze input v4 remains read-only."""
import bpy,json,math
from pathlib import Path
from mathutils import Vector,Matrix,Quaternion
OUT=Path(__file__).resolve().parent.parent
def B(v):return Vector((v[0],v[2],v[1]))
def J(p,d,compact=False):p.write_text(json.dumps(d,ensure_ascii=False,indent=None if compact else 2,separators=(',',':') if compact else None)+'\n')
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/fp-m700-actions-v1.blend'),use_scripts=False)
bpy.context.preferences.filepaths.save_version=0
arms=bpy.data.objects['FP_ArmsRig'];weapon=bpy.data.objects['M700_WeaponRig'];root=bpy.data.objects['WeaponRoot'];bolt=weapon.pose.bones['BOLT'];scene=bpy.context.scene
data=json.loads((OUT/'export/FP_M700_ACTIONS.json').read_text())
identity=[0,0,0,0,0,0,1];closed=[{'pq':identity.copy()} for _ in data['bones']];opened=[{'pq':identity.copy()} for _ in data['bones']]
S=Matrix(((1,0,0,0),(0,0,1,0),(0,1,0,0),(0,0,0,1)))
rest_names={}
for state,is_open in [('Closed',False),('Open',True)]:
    rest_names[state]={}
    for ob in [arms,weapon]:
        ob.animation_data.action=None
        for pb in ob.pose.bones:pb.matrix_basis.identity();pb.rotation_mode='QUATERNION'
        act=bpy.data.actions.new('M700_Rest'+state+('_Hands' if ob==arms else '_Mechanism'));act.use_fake_user=True;ob.animation_data.action=act;rest_names[state][ob.name]=act.name
    if is_open:bolt.rotation_quaternion=Quaternion((0,1,0),math.radians(65));bolt.location=(0,.092,0)
    bpy.context.view_layer.update()
    if is_open:
        delta=weapon.matrix_world@bolt.matrix@(weapon.matrix_world@weapon.data.bones['BOLT'].matrix_local).inverted();delta=S@delta@S;p=delta.translation;q=delta.to_quaternion()
        opened[-1]={'pq':[round(v,7) for v in [p.x,p.y,p.z,q.x,q.y,q.z,q.w]]}
    for fr in [1,2]:
        for row in data['bones']:
            name=row['path'].split('/')[-1];ob=weapon if name=='BOLT' else arms;pb=ob.pose.bones[name]
            for channel in ['location','rotation_quaternion']:pb.keyframe_insert(channel,frame=fr,group=name)
    for ob in [arms,weapon]:
        for fc in ob.animation_data.action.fcurves:
            for key in fc.keyframe_points:key.interpolation='CONSTANT'
round_off={'visible':False,'position':[0,0,0],'rotation':[0,0,0,1]}
data['closedRest']={'t':0,'delta':closed,'round':round_off};data['openRest']={'t':0,'delta':opened,'round':round_off};data['restActions']=rest_names
J(OUT/'export/FP_M700_ACTIONS.json',data,True)
sockets={'Animation_BoltKnobContactClosed':[.03320067,-.00635378,.04578915],'Animation_RoundPresentation':[.045,.065,.120],'Animation_RoundPreInsert':[.045,.025,.112],'Animation_LoadingPort':[.010,.025,.112],'Animation_RoundSeat':[.004,.020,.112]}
for name,pos in sockets.items():
    ob=bpy.data.objects.get(name) or bpy.data.objects.new(name,None)
    if not ob.users_collection:bpy.context.collection.objects.link(ob)
    ob.parent=root;ob.matrix_parent_inverse=Matrix.Identity(4);ob.location=B(pos);ob.empty_display_size=.008
    ob['role']='Authoring reference in weapon-local metres. Knob marker is closed-reference only; dynamic grip follows actual weighted BOLT.'
for obname,action in rest_names['Closed'].items():bpy.data.objects[obname].animation_data.action=bpy.data.actions[action]
scene.frame_start=1;scene.frame_end=58;scene.frame_set(1)
for name in ['LoadRoundCase','LoadRoundProjectile']:bpy.data.objects[name].hide_render=True
bpy.ops.file.make_paths_relative();bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/fp-m700-actions-v1.blend'))
contract={'version':'first-person-animation-v1','sourceOnly':True,'api':['SampleNormalized(string clipName, float normalizedTime)','SetRest(bool boltOpen)','StopBlendBack(bool boltOpen, float seconds=.16)','TickBlendBack(float deltaSeconds)'],'authorshipDurationsSeconds':{'OpenBolt':1.9,'CloseBolt':1.8,'LoadFixedRound':1.9},'serverStart':'Only after authoritative replicated WeaponAction plus its ActionEnds/action interval identify an accepted started action. Local key input does not play an accepted clip or alter ammo. Integrator computes normalized server progress and calls SampleNormalized.','finish':'Match LastWeaponOperation to the operationId and require LastWeaponResult==1 plus the authoritative bolt/ammo state. Result2/rejection/cancel/reconnect -> StopBlendBack or SetRest using the actual authoritative bolt state. Never replay duplicate operation IDs.','ownership':'Asset has no RPC, account, permission, ammo or inventory logic; server durations and authoritative transitions remain integrator-owned. Natural authored durations are not silently compressed to .6/.8 seconds.','rest':'Closed: all19 deltas identity. Open: all18 hand deltas identity, only weighted BOLT rotation65deg localY and slide+.092m localY. Explicit rest fields and Blender rest actions; no frozen intermediate grip.','normalization':'Dense30Hz samples in data; interpolation of rigid deltas, convert to each actual imported local transform via captured closed bind. C# helper contains no ACK/timeline authority.','bindCapture':'Capture v4 closed bind with camera wrapper identity scale1 and WeaponRoot(.16,-.17,.42), before animation/network pose. Common wrapper movement is allowed; competing inner rig/root animation must not write the same bones.','sourceRigPaths':'FP_ArmsRig/FP_Root/... and WeaponRoot/M700_WeaponRig/WPN_308SNIPER/ANCHOR/BOLT; full19 paths in overlay.bones','socketsWeaponLocal':sockets,'loadRoute':'Presentation outside right rail at x.045/y.065, lower outside rail to x.045/y.025, side-push into open loading port x.010/y.025, seat x.004/y.020. One visual prop; no invented removable magazine.','propVisibilitySeconds':[.30,1.20],'propVisualOnly':True,'nativeUnityVerified':False}
J(OUT/'ACTION_CONTRACT.json',contract)
print('EXACT_RESTS_AND_CONTRACT_READY',flush=True)
