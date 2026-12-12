"""Авторские параметрические персонажи VIS-002: сетки, UV, материалы и общий rig."""
import bpy, bmesh, math, json, sys
from pathlib import Path
from mathutils import Vector
from math import sin, cos, pi
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters')
variant=sys.argv[sys.argv.index('--')+1] if '--' in sys.argv else 'male'
female=variant=='female'
OUT=ROOT/'v1'/variant
OUT.mkdir(parents=True,exist_ok=True)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene; scene.unit_settings.system='METRIC'; scene.unit_settings.scale_length=1
parts=[]; bones={}; height=1.70 if female else 1.80; S=height/1.8

def material(name,color,rough=.7):
    m=bpy.data.materials.new(name); m.diffuse_color=(*color,1); m.use_nodes=True
    n=m.node_tree.nodes; p=n.get('Principled BSDF'); p.inputs['Base Color'].default_value=(*color,1); p.inputs['Roughness'].default_value=rough
    noise=n.new('ShaderNodeTexNoise'); noise.inputs['Scale'].default_value=170
    bump=n.new('ShaderNodeBump'); bump.inputs['Strength'].default_value=.12; bump.inputs['Distance'].default_value=.0007
    m.node_tree.links.new(noise.outputs['Fac'],bump.inputs['Height']); m.node_tree.links.new(bump.outputs['Normal'],p.inputs['Normal'])
    # Собственная небольшая бесшовная цветовая текстура; без заимствованных фотографий.
    tex=bpy.data.images.new(name+'_albedo',width=128,height=128)
    pixels=[]
    for y in range(128):
        for x in range(128):
            t=.96+.025*sin(x*pi)+.018*sin(y*pi/2)+.02*sin(x*.71+y*.91)
            pixels.extend([min(1,c*t) for c in color]+[1])
    tex.pixels=pixels; tex.filepath_raw=str(OUT/(name+'_albedo.png')); tex.file_format='PNG'; tex.save()
    tn=n.new('ShaderNodeTexImage'); tn.image=tex; m.node_tree.links.new(tn.outputs['Color'],p.inputs['Base Color'])
    return m
skin=material('skin',(.49,.30,.21),.56); jacket=material('slate_canvas',(.12,.145,.16)); trouser=material('olive_twill',(.19,.205,.135))
leather=material('brown_leather',(.15,.085,.045),.58); sole=material('rubber',(.035,.039,.035)); hair=material('dark_hair',(.045,.028,.019)); seam=material('stitch',(.29,.28,.23)); metal=material('hardware',(.18,.19,.19),.32); white=material('eye_white',(.63,.61,.55),.42); iris=material('iris',(.075,.055,.036),.35)

def mesh(name,verts,faces,mat,weights):
    me=bpy.data.meshes.new(name); me.from_pydata([(x*S,y*S,z*S) for x,y,z in verts],[],faces); me.update()
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces)); bm.to_mesh(me); bm.free()
    ob=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(ob); ob.data.materials.append(mat)
    for p in me.polygons:p.use_smooth=True
    uv=me.uv_layers.new(name='UVMap')
    # Развёртка кольцевых поверхностей; для деталей используется проекция.
    for poly in me.polygons:
        for li in poly.loop_indices:
            v=me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv=((math.atan2(v.y,v.x)/(2*pi))%1,v.z/height)
    for i,v in enumerate(verts):
        w=weights(v) if callable(weights) else {weights:1}
        for bn,weight in w.items():
            g=ob.vertex_groups.get(bn) or ob.vertex_groups.new(name=bn); g.add([i],weight,'REPLACE')
    parts.append(ob); return ob

def rings(name,rows,mat,bone,n=32):
    vs=[]
    for k,(x,y,z,rx,ry) in enumerate(rows):
        for j in range(n):
            a=2*pi*j/n; ripple=1+.013*sin(j*5+k*1.8)
            vs.append((x+rx*cos(a)*ripple,y+ry*sin(a)*ripple,z))
    fs=[]
    for k in range(len(rows)-1):
        for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
    fs.extend([tuple(reversed(range(n))),tuple((len(rows)-1)*n+j for j in range(n))])
    return mesh(name,vs,fs,mat,bone)

def ellipsoid(name,c,r,mat,bone,n=24,m=12):
    rows=[]
    for i in range(m+1):
        a=-pi/2+pi*i/m; rr=max(.001,cos(a)); rows.append((c[0],c[1],c[2]+r[2]*sin(a),r[0]*rr,r[1]*rr))
    return rings(name,rows,mat,bone,n)

def tube(name,points,r,mat,bone,n=8):
    vs=[]
    for k,p in enumerate(points):
        d=Vector(points[min(k+1,len(points)-1)])-Vector(points[max(0,k-1)])
        d.normalize(); u=d.cross(Vector((0,1,0)))
        if u.length<.01:u=d.cross(Vector((1,0,0)))
        u.normalize(); v=d.cross(u).normalized()
        for j in range(n):
            q=Vector(p)+r*(cos(j*2*pi/n)*u+sin(j*2*pi/n)*v); vs.append(tuple(q))
    fs=[]
    for k in range(len(points)-1):
        for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
    return mesh(name,vs,fs,mat,bone)

def torso_weights(v):
    z=v[2]
    if z<1.04:return {'Hips':1}
    t=max(0,min(1,(z-1.04)/.32));return {'Spine':1-t,'Chest':t}
waist=.145 if female else .172
rings('Jacket_shell',[(0,0,.90,.225,.16),(0,0,.915,.225,.16),(0,0,.94,.22,.15),(0,0,1.0,.195,.125),(0,0,1.10,waist,.12),(0,0,1.22,.185 if female else .205,.125),(0,0,1.34,.213 if female else .235,.128),(0,0,1.41,.213 if female else .24,.12),(0,0,1.46,.15,.095),(0,0,1.49,.075,.065)],jacket,torso_weights,40)
rings('Neck',[(0,0,1.44,.068,.059),(0,0,1.53,.065,.062),(0,0,1.57,.075,.068)],skin,'Neck')
# Отдельный воротник с внутренним краем создаёт читаемую толщину ткани.
rings('Collar',[(0,0,1.46,.087,.076),(0,0,1.51,.083,.073),(0,0,1.512,.077,.067),(0,0,1.462,.081,.07)],jacket,'Neck')
for side,sg in [('L',1),('R',-1)]:
    hip=(.09*sg,0,.94); knee=(.09*sg,-.008,.53); ankle=(.09*sg,0,.12)
    def legw(v,side=side):
        z=v[2]
        if z>.80:
            t=max(0,min(1,(z-.80)/.09));return {'Hips':t,side+'_Thigh':1-t}
        t=max(0,min(1,(z-.45)/.15));return {side+'_Thigh':t,side+'_Shin':1-t}
    rings(side+'_Trousers',[(hip[0],0,.91,.098,.112),(.095*sg,0,.88,.105,.11),(.095*sg,0,.76,.092,.10),(.095*sg,-.005,.61,.077,.084),(.095*sg,-.009,.54,.072,.079),(.095*sg,0,.50,.073,.08),(.095*sg,-.008,.47,.07,.073),(.095*sg,0,.445,.073,.076),(.095*sg,0,.34,.066,.07),(.095*sg,0,.27,.063,.066),(.095*sg,.003,.25,.067,.068),(.095*sg,0,.23,.061,.064),(.095*sg,0,.18,.06,.065)],trouser,legw)
    # Обувь построена профилем подошвы/носка/пятки, а не сферой.
    rings(side+'_Boot',[(.095*sg,-.047,.035,.078,.145),(.095*sg,-.047,.065,.079,.145),(.095*sg,-.042,.10,.076,.137),(.095*sg,-.013,.145,.065,.087),(.095*sg,.0,.20,.062,.066),(.095*sg,0,.23,.064,.066)],leather,side+'_Foot')
    rings(side+'_Sole',[(.095*sg,-.05,0,.08,.148),(.095*sg,-.05,.027,.082,.149),(.095*sg,-.05,.041,.08,.146)],sole,side+'_Foot')
    for j in range(5):tube(side+'_Lace_'+str(j),[(.095*sg-.033,-.09+j*.014,.125+j*.012),(.095*sg+.033,-.09+j*.014,.13+j*.012)],.002,seam,side+'_Foot')
    tube(side+'_PantSeam',[(.095*sg+sg*.083,.018,.86),(.095*sg+sg*.073,.018,.58),(.095*sg+sg*.06,.018,.25)],.0015,seam,legw)
    # Накладные карманы с клапаном; реальная геометрия, привязана к бедру.
    rings(side+'_CargoPocket',[(.095*sg,-.099,.67,.057,.012),(.095*sg,-.101,.78,.057,.012),(.095*sg,-.100,.80,.055,.011)],trouser,side+'_Thigh',16)
    shoulder=.212 if female else .238
    rows=[(sg*(shoulder-.045),0,1.408,.085,.09),(sg*(shoulder+.065),0,1.34,.076,.08),(sg*(shoulder+.12),0,1.25,.064,.072),(sg*(shoulder+.17),-.005,1.15,.06,.063),(sg*(shoulder+.22),-.01,1.05,.053,.054),(sg*(shoulder+.25),-.012,.99,.046,.046)]
    def armw(v,side=side):
        t=max(0,min(1,(v[2]-1.13)/.16));return {side+'_UpperArm':t,side+'_Forearm':1-t}
    rings(side+'_Sleeve',rows,jacket,armw)
    wristx=sg*(shoulder+.26)
    ellipsoid(side+'_Palm',(wristx,-.014,.94),(.045,.027,.065),skin,side+'_Hand')
    for f in range(4):
        xx=wristx+(f-1.5)*.020; length=[.057,.071,.067,.05][f]
        tube(side+'_Finger_'+str(f),[(xx,-.018,.922),(xx,-.024,.89),(xx,-.027,.922-length)],.009,skin,side+'_Hand',10)
        ellipsoid(side+'_Fingertip_'+str(f),(xx,-.027,.922-length),(.009,.009,.010),skin,side+'_Hand',12,6)
    tube(side+'_Thumb',[(wristx-sg*.031,-.022,.96),(wristx-sg*.052,-.039,.93),(wristx-sg*.057,-.041,.91)],.013,skin,side+'_Hand',12)
    tube(side+'_SleeveSeam',[(sg*(shoulder+.01),-.078,1.39),(sg*(shoulder+.12),-.068,1.25),(sg*(shoulder+.24),-.056,1.01)],.0015,seam,armw)
    # Нагрудные карманы и фурнитура.
    x=sg*.102
    rings(side+'_ChestPocket',[(x,-.128,1.20,.06,.012),(x,-.130,1.30,.06,.012),(x,-.128,1.32,.062,.012)],jacket,'Chest',16)
    ellipsoid(side+'_PocketSnap',(x,-.144,1.30),(.006,.003,.006),metal,'Chest',12,6)
    for z in [1.215,1.31]:
        tube(side+'_PocketStitch',[(x-.05,-.143,z),(x+.05,-.143,z)],.0015,seam,'Chest')
    tube(side+'_BootWelt',[(.095*sg+.08*cos(a),-.05+.147*sin(a),.04) for a in [i*2*pi/48 for i in range(49)]],.002,seam,side+'_Foot')
# Центральная планка, молния и нижний шов.
tube('Zipper',[(0,-.135,.95),(0,-.128,1.1),(0,-.13,1.33),(0,-.095,1.46)],.004,metal,torso_weights)
for z in [.96+i*.016 for i in range(30)]:tube('Zipper_tooth', [(-.005,-.14,z),(.005,-.14,z)],.0015,metal,torso_weights,4)
tube('Hem',[(.20*cos(a),.128*sin(a),.92) for a in [i*2*pi/64 for i in range(65)]],.002,seam,'Hips')
# Голова: профиль челюсти, скул, лба и черепа; лицо направлено по -Y.
rings('Head',[(0,-.022,1.555,.043 if female else .050,.048),(0,-.015,1.575,.058 if female else .068,.063),(0,-.006,1.61,.076,.077),(0,-.005,1.64,.083 if female else .088,.08),(0,.003,1.69,.079 if female else .084,.082),(0,.005,1.74,.075,.08),(0,.008,1.78,.056,.061),(0,.008,1.80,.007,.01)],skin,'Head',40)
# Нос с переносицей и крыльями, губы/подбородок; скулы встроены в профиль головы.
ellipsoid('NoseBridge',(0,-.079,1.665),(.014,.018,.037),skin,'Head')
ellipsoid('NoseTip',(0,-.094,1.639),(.020,.025,.016),skin,'Head')
for sg in [-1,1]:
    ellipsoid('NostrilWing',(sg*.017,-.088,1.633),(.012,.012,.009),skin,'Head',16,8)
    ellipsoid('Ear',(sg*.086,.003,1.654),(.016,.023,.035),skin,'Head',20,10)
    ellipsoid('EarInner',(sg*.097,-.006,1.654),(.004,.012,.021),skin,'Head',16,8)
    ellipsoid('Eye',(sg*.034,-.077,1.677),(.019,.005,.006),white,'Head',24,10)
    ellipsoid('Iris',(sg*.034,-.0825,1.677),(.005,.001,.005),iris,'Head',16,8)
    tube('UpperEyelid',[(sg*.034+.020*cos(a),-.082,1.677+.006*sin(a)) for a in [i*pi/12 for i in range(13)]],.0027,skin,'Head')
    tube('LowerEyelid',[(sg*.034+.020*cos(a),-.082,1.677-.006*sin(a)) for a in [i*pi/12 for i in range(13)]],.002,skin,'Head')
    tube('Eyebrow',[(sg*.012,-.079,1.702),(sg*.032,-.083,1.708),(sg*.058,-.073,1.702)],.0025,hair,'Head')
lip=material('lips',(.43,.25,.185),.65)
tube('UpperLip',[(-.029,-.075,1.615),(-.012,-.085,1.618),(0,-.087,1.616),(.012,-.085,1.618),(.029,-.075,1.615)],.0025,lip,'Head')
tube('LowerLip',[(-.026,-.076,1.612),(0,-.088,1.609),(.026,-.076,1.612)],.0028,lip,'Head')
# Скульптурная шапка волос и пряди; женский хвост имеет собственную геометрию.
rings('HairCap',[(0,.024,1.69,.081,.067),(0,.021,1.73,.086,.078),(0,.017,1.77,.075,.075),(0,.015,1.797,.05,.05),(0,.015,1.813,.005,.008)],hair,'Head',40)
for j in range(22):
    a=2*pi*j/22
    tube('HairStrand',[(.078*cos(a),.017+.074*sin(a),1.733),(.067*cos(a+.12),.017+.065*sin(a+.12),1.78),(.026*cos(a+.3),.016+.028*sin(a+.3),1.808)],.0025,hair,'Head',6)
if female:
    ellipsoid('HairTie',(0,.092,1.70),(.028,.025,.026),hair,'Head')
    tube('Ponytail',[(0,.095,1.70),(0,.13,1.67),(0,.14,1.61),(0,.13,1.55)],.026,hair,'Head',16)
# Общий иерархический deform rig, одна схема имён для обоих тел.
arm=bpy.data.armatures.new('DevGameRig_v1'); rig=bpy.data.objects.new('DevGameRig_v1',arm); bpy.context.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig; rig.select_set(True); bpy.ops.object.mode_set(mode='EDIT')
def bone(name,h,t,parent=None):
    b=arm.edit_bones.new(name); b.head=Vector(h)*S;b.tail=Vector(t)*S
    if parent:b.parent=arm.edit_bones[parent]
    bones[name]=(h,t,parent)
bone('Root',(0,0,0),(0,0,.15));bone('Hips',(0,0,.91),(0,0,1.04),'Root');bone('Spine',(0,0,1.04),(0,0,1.25),'Hips');bone('Chest',(0,0,1.25),(0,0,1.45),'Spine');bone('Neck',(0,0,1.45),(0,0,1.55),'Chest');bone('Head',(0,0,1.55),(0,0,1.78),'Neck')
for side,sg in [('L',1),('R',-1)]:
    shoulder=.212 if female else .238
    bone(side+'_Clavicle',(sg*.06,0,1.42),(sg*shoulder,0,1.408),'Chest')
    bone(side+'_UpperArm',(sg*shoulder,0,1.408),(sg*(shoulder+.14),0,1.20),side+'_Clavicle')
    bone(side+'_Forearm',(sg*(shoulder+.14),0,1.20),(sg*(shoulder+.25),-.012,.99),side+'_UpperArm')
    bone(side+'_Hand',(sg*(shoulder+.25),-.012,.99),(sg*(shoulder+.26),-.02,.88),side+'_Forearm')
    bone(side+'_Thigh',(sg*.095,0,.94),(sg*.095,-.008,.53),'Hips');bone(side+'_Shin',(sg*.095,-.008,.53),(sg*.095,0,.12),side+'_Thigh');bone(side+'_Foot',(sg*.095,0,.12),(sg*.095,-.15,.07),side+'_Shin');bone(side+'_Toe',(sg*.095,-.15,.07),(sg*.095,-.19,.05),side+'_Foot')
bpy.ops.object.mode_set(mode='OBJECT')
for ob in parts:
    mod=ob.modifiers.new('Deform','ARMATURE');mod.object=rig;ob.parent=rig
bpy.ops.object.select_all(action='DESELECT')
for ob in parts:ob.select_set(True)
bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join()
joined=bpy.context.object;joined.name=variant+'_ClothedBody';parts=[joined]
# Короткие пробные клипы: in-place, не модель игровой скорости/контакта стоп.
rig.animation_data_create()
for action_name,frames in [('Idle',48),('WalkProbe',24)]:
    action=bpy.data.actions.new(action_name); rig.animation_data.action=action
    for f in range(1,frames+2):
        phase=2*pi*(f-1)/frames
        for p in rig.pose.bones:p.rotation_mode='XYZ';p.rotation_euler=(0,0,0)
        if action_name=='Idle':rig.pose.bones['Chest'].rotation_euler.x=.012*sin(phase)
        else:
            for side,sign in [('L',1),('R',-1)]:
                rig.pose.bones[side+'_Thigh'].rotation_euler.x=.30*sin(phase)*sign
                rig.pose.bones[side+'_Shin'].rotation_euler.x=max(0,-sin(phase)*sign)*.40
                rig.pose.bones[side+'_UpperArm'].rotation_euler.x=-.18*sin(phase)*sign
        for p in rig.pose.bones:p.keyframe_insert('rotation_euler',frame=f,group=p.name)
    track=rig.animation_data.nla_tracks.new();track.name=action_name;track.strips.new(action_name,1,action)
rig.animation_data.action=None
for tr in rig.animation_data.nla_tracks:tr.mute=True
scene.frame_set(1)
# FBX содержит только персонажа/rig; студия не экспортируется.
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True)
for ob in parts:ob.select_set(True)
bpy.context.view_layer.objects.active=rig
for tr in rig.animation_data.nla_tracks:tr.mute=False
bpy.ops.export_scene.fbx(filepath=str(OUT/(variant+'.fbx')),use_selection=True,object_types={'ARMATURE','MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,add_leaf_bones=False,bake_anim=True,bake_anim_use_nla_strips=True,bake_anim_use_all_actions=False,path_mode='RELATIVE')
for tr in rig.animation_data.nla_tracks:tr.mute=True
scene.frame_set(1)
# Студийный рендер реальной геометрии.
groundmat=material('studio_ground',(.16,.18,.19))
bpy.ops.mesh.primitive_plane_add(size=200);ground=bpy.context.object;ground.name='StudioOnly';ground.data.materials.append(groundmat)
world=scene.world or bpy.data.worlds.new('Studio');scene.world=world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.18,.20,.23,1);world.node_tree.nodes['Background'].inputs[1].default_value=.4
for name,loc,power,size in [('Key',(-3,-4,5),500,4),('Fill',(3,-2,3),220,3),('Rim',(1,3,4),500,3)]:
    data=bpy.data.lights.new(name,'AREA');data.energy=power;data.shape='DISK';data.size=size;ob=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(ob);ob.location=loc;ob.rotation_euler=(Vector((0,0,1))-ob.location).to_track_quat('-Z','Y').to_euler()
data=bpy.data.cameras.new('Camera');camera=bpy.data.objects.new('Camera',data);bpy.context.collection.objects.link(camera);scene.camera=camera
camera.location=(2.5,-4.7,2.05);camera.rotation_euler=(Vector((0,0,.92*S))-camera.location).to_track_quat('-Z','Y').to_euler();data.type='ORTHO';data.ortho_scale=2.13
scene.render.engine='CYCLES';scene.cycles.samples=24;scene.cycles.use_denoising=True;scene.render.resolution_x=1000;scene.render.resolution_y=1100;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.filepath=str(OUT/(variant+'_render.png'))
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(variant+'.blend')))
bpy.ops.render.render(write_still=True)
report={'variant':variant,'height_m':height,'bounds_note':'Hair extends about 13 mm above nominal body height','mesh_objects':len(parts),'vertices':sum(len(o.data.vertices) for o in parts),'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in parts),'bones':len(bones),'uv_missing':[o.name for o in parts if not o.data.uv_layers],'unweighted_vertices':sum(sum(not v.groups for v in o.data.vertices) for o in parts),'clips':['Idle','WalkProbe'],'limitations':['WalkProbe is deformation test without foot IK/contact; not locomotion ready','Finger chains not articulated; hand rigid weighting','No LOD yet','Not Unity imported or QA verified','Procedural first model; facial likeness and tailoring require further refinement']}
(OUT/'author-check.json').write_text(json.dumps(report,indent=2))
print('CHARACTER_RESULT',json.dumps(report))
