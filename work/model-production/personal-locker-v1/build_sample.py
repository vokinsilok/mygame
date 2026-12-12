import bpy, math, random, json, time
from pathlib import Path
from mathutils import Vector
import numpy as np
start=time.time()
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
sc=bpy.context.scene; sc.unit_settings.system='METRIC'; sc.render.engine='CYCLES'; sc.cycles.samples=32; sc.cycles.use_denoising=True
sc.render.threads_mode='FIXED'; sc.render.threads=4
sc.render.resolution_x=1100; sc.render.resolution_y=1100; sc.render.resolution_percentage=100
sc.world.color=(.16,.16,.16)
random.seed(821)
# Собственные бесшовные карты краски: многомасштабная неоднородность и небольшие повреждения.
N=1024; rng=np.random.default_rng(821); yy,xx=np.mgrid[:N,:N]; noise=np.zeros((N,N))
for freq,amp in [(3,.3),(11,.2),(37,.09),(103,.04)]:
 for j in range(4):
  a,b=rng.integers(1,freq+1,2); noise+=amp/4*np.sin(2*np.pi*(a*xx+b*yy)/N+rng.random()*6.28)
fine=rng.random((N,N)); chips=(noise>.22)&(fine>.33)
base=np.zeros((N,N,4),dtype=np.float32); base[:,:,:3]=np.array([.22,.28,.255])[None,None,:]*(1+noise[:,:,None]*.5); base[:,:,3]=1
base[chips,:3]=np.array([.20,.115,.058]); base[:,:,:3]+=((fine-.5)*.023)[:,:,None]
rough=np.clip(.56+noise*.3+chips*.22+(fine-.5)*.06,0,1)
metal=np.where(chips,.32,.0)
height=noise*.03+fine*.009-chips*.01
gy,gx=np.gradient(height); normal=np.stack((-gx*2,-gy*2,np.ones_like(gx)),axis=-1); normal/=np.linalg.norm(normal,axis=-1)[:,:,None]; normal=normal*.5+.5
for name,arr,srgb in [('Paint_BaseColor',base,True),('Paint_Roughness',rough,False),('Paint_Metallic',metal,False),('Paint_Normal',normal,False)]:
 if arr.ndim==2: arr=np.stack((arr,arr,arr,np.ones_like(arr)),axis=-1)
 elif arr.shape[-1]==3: arr=np.concatenate((arr,np.ones((N,N,1))),axis=-1)
 im=bpy.data.images.new(name,N,N); im.colorspace_settings.name='sRGB' if srgb else 'Non-Color'; im.pixels.foreach_set(arr.astype(np.float32).ravel()); im.filepath_raw=str(P/'textures'/f'{name}.png'); im.file_format='PNG'; im.save()
def mat(name,col,metallic,roughness):
 m=bpy.data.materials.new(name); m.diffuse_color=(*col,1); m.use_nodes=True; p=m.node_tree.nodes.get('Principled BSDF'); p.inputs['Base Color'].default_value=(*col,1); p.inputs['Metallic'].default_value=metallic; p.inputs['Roughness'].default_value=roughness; return m
paint=mat('M_PaintedSteel',(.22,.28,.255),0,.6)
nt=paint.node_tree; bs=nt.nodes.get('Principled BSDF')
for key,socket in [('BaseColor','Base Color'),('Roughness','Roughness'),('Metallic','Metallic'),('Normal','Normal')]:
 t=nt.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images['Paint_'+key]
 if key=='Normal':
  n=nt.nodes.new('ShaderNodeNormalMap'); nt.links.new(t.outputs['Color'],n.inputs['Color']); nt.links.new(n.outputs[0],bs.inputs[socket])
 else: nt.links.new(t.outputs['Color'],bs.inputs[socket])
steel=mat('M_ExposedSteel',(.27,.285,.29),.88,.38)
dark=mat('M_OxidizedSteel',(.065,.048,.033),.65,.72)
rubber=mat('M_Rubber',(.018,.021,.019),0,.86)
label=mat('M_AgedEnamel',(.64,.61,.49),0,.68)
objects=[]
def box(name,loc,dim,m=paint,bevel=.002,parent=None):
 bpy.ops.mesh.primitive_cube_add(size=1,location=loc); o=bpy.context.object; o.name=name; o.dimensions=dim; bpy.ops.object.transform_apply(location=False,rotation=False,scale=True); o.data.materials.append(m)
 if bevel:
  b=o.modifiers.new('Радиус гиба','BEVEL'); b.width=bevel; b.segments=3
  o.modifiers.new('Нормали плоскостей','WEIGHTED_NORMAL')
 bpy.ops.object.mode_set(mode='EDIT'); bpy.ops.mesh.select_all(action='SELECT'); bpy.ops.uv.cube_project(cube_size=.6); bpy.ops.object.mode_set(mode='OBJECT')
 if parent: o.parent=parent; o.matrix_parent_inverse=parent.matrix_world.inverted()
 objects.append(o); return o
def cyl(name,loc,r,depth,m=steel,axis='Z',parent=None,verts=20):
 bpy.ops.mesh.primitive_cylinder_add(vertices=verts,radius=r,depth=depth,location=loc); o=bpy.context.object; o.name=name
 if axis=='Y': o.rotation_euler.x=math.pi/2
 if axis=='X': o.rotation_euler.y=math.pi/2
 o.data.materials.append(m); b=o.modifiers.new('Фаска','BEVEL'); b.width=.0008; b.segments=2; o.modifiers.new('Нормали','WEIGHTED_NORMAL')
 if parent: o.parent=parent; o.matrix_parent_inverse=parent.matrix_world.inverted()
 objects.append(o); return o
# X ширина, Y глубина (фасад -Y), Z вверх; геометрическая толщина 1.5–2 мм.
box('Back_skin',(0,.267,1.0),(.592,.002,1.70))
for x in [-.299,.299]:
 box('Side_folded_sheet',(x,0,1.0),(.002,.54,1.70))
 box('Front_return',(x*.95,-.268,1.0),(.034,.002,1.70))
 box('Rear_corner_fold',(x*.95,.252,1.0),(.028,.03,1.70))
for z in [.151,1.849]:
 box('Top_bottom_skin',(0,0,z),(.60,.54,.002))
 box('Fascia_fold',(0,-.267,z+(.018 if z<1 else -.018)),(.60,.003,.036))
for x in [-.26,.26]:
 for y in [-.22,.22]:
  box('Foot_channel',(x,y,.078),(.052,.062,.145),dark,.003)
  box('Foot_pad',(x,y,.007),(.056,.066,.014),rubber)
for z in [.36,.85,1.35]:
 box('Shelf',(0,.008,z),(.555,.465,.002))
 box('Shelf_front_fold',(0,-.224,z-.009),(.555,.002,.019))
 for x in [-.275,.275]: box('Shelf_bracket',(x,.025,z-.012),(.013,.43,.021),steel)
# Дверь с настоящими вентиляционными отверстиями через Boolean.
bpy.ops.object.empty_add(type='PLAIN_AXES',location=(-.278,-.286,1.0)); pivot=bpy.context.object; pivot.name='Door_Pivot'; pivot.empty_display_size=.12
panel=box('Door_skin',(0,-.286,1.0),(.554,.002,1.61),paint,.002,pivot)
for z0 in [1.56,.44]:
 for i in range(5):
  z=z0+i*.023
  cutter=box('temporary_slot',(0,-.287,z),(.32,.025,.007),dark,.003)
  bpy.context.view_layer.objects.active=panel
  mod=panel.modifiers.new('Вентиляционная прорезь','BOOLEAN'); mod.object=cutter; bpy.ops.object.modifier_apply(modifier=mod.name)
  objects.remove(cutter); bpy.data.objects.remove(cutter,do_unlink=True)
  flap=box('Vent_pressed_lip',(0,-.290,z+.004),(.324,.012,.002),paint,.001,pivot); flap.rotation_euler.x=math.radians(-22)
for x in [-.271,.271]: box('Door_side_hem',(x,-.274,1),(.012,.023,1.60),paint,.001,pivot)
for z in [.199,1.801]: box('Door_top_bottom_hem',(0,-.274,z),(.542,.024,.012),paint,.001,pivot)
for z in [.51,1,1.49]:
 box('Hinge_body_leaf',(-.285,-.279,z),(.032,.004,.062),steel)
 box('Hinge_door_leaf',(-.261,-.291,z),(.025,.004,.062),steel,.001,pivot)
 for k in [-1,0,1]: cyl('Hinge_knuckle',(-.279,-.298,z+k*.02),.007,.019,steel,parent=pivot if k==0 else None)
 for x in [-.295,-.251]:
  for dz in [-.020,.020]:
   cyl('Rivet',(x,-.296,z+dz),.0035,.003,steel,'Y',pivot if x>-.27 else None,12)
box('Lock_reinforcement',(.198,-.291,1.04),(.074,.004,.20),steel,.005,pivot)
cyl('Lock_barrel',(.198,-.301,1.08),.016,.014,steel,'Y',pivot)
box('Keyway',(.198,-.309,1.079),(.003,.001,.012),dark,.0003,pivot)
for z in [.972,1.038]: cyl('Handle_mount',(.198,-.308,z),.009,.025,steel,'Y',pivot)
box('Pull_handle',(.198,-.330,1.005),(.012,.016,.076),steel,.006,pivot)
box('Label_frame',(.03,-.292,1.34),(.14,.005,.064),steel,.002,pivot)
box('Label_enamel',(.03,-.296,1.34),(.125,.002,.048),label,.001,pivot)
# Надпись геометрией, без внешнего шрифта/изображения.
bpy.ops.object.text_add(location=(-.009,-.298,1.323),rotation=(math.pi/2,0,0)); t=bpy.context.object; t.name='Plate_017'; t.data.body='017'; t.data.size=.040; t.data.extrude=.0001; t.data.materials.append(dark); t.parent=pivot; t.matrix_parent_inverse=pivot.matrix_world.inverted(); bpy.ops.object.convert(target='MESH'); objects.append(bpy.context.object)
# Небольшие направленные царапины вокруг ручки и на нижней кромке.
for i in range(48):
 x=random.uniform(-.25,.25); z=random.uniform(.22,.29) if i<30 else random.uniform(.95,1.13); x=x if i<30 else random.uniform(.155,.24)
 o=box('Paint_scuff',(x,-.2875,z),(random.uniform(.003,.018),.0003,random.uniform(.0005,.0013)),steel,.0001,pivot); o.rotation_euler.y=random.uniform(-.5,.5)
# Отдельная коллекция физики: только предложения примитивов, скрыта на рендере.
col=bpy.data.collections.new('Collision_proposals'); sc.collection.children.link(col)
for name,loc,dim in [('COL_Back',(0,.26,1),(.6,.02,1.7)),('COL_Left',(-.29,0,1),(.02,.54,1.7)),('COL_Right',(.29,0,1),(.02,.54,1.7)),('COL_Door',(0,-.28,1),(.55,.02,1.61))]:
 o=box(name,loc,dim,dark,0,pivot if name=='COL_Door' else None)
 for c in list(o.users_collection): c.objects.unlink(o)
 col.objects.link(o); o.hide_render=True; o.hide_set(True); objects.remove(o)
# Съёмочный стенд не входит в экспорт.
box('Studio_floor',(0,0,-.025),(200,200,.04),mat('Studio',(.12,.135,.14),0,.8),0); objects.pop()
def aim(o,p): o.rotation_euler=(Vector(p)-o.location).to_track_quat('-Z','Y').to_euler()
for name,loc,energy,size in [('Key',(-3,-4,5),650,3),('Fill',(3,-2,3),380,2),('Rim',(1,2,4),800,2)]:
 bpy.ops.object.light_add(type='AREA',location=loc); l=bpy.context.object; l.name=name; l.data.energy=energy; l.data.shape='DISK'; l.data.size=size; aim(l,(0,0,1))
bpy.ops.object.camera_add(location=(2.7,-4.3,2.55)); cam=bpy.context.object; aim(cam,(0,0,.93)); cam.data.type='ORTHO'; cam.data.ortho_scale=2.52; sc.camera=cam
sc.view_settings.view_transform='AgX'
# Экспорт закрытого ассета, только объектные данные; pivot остаётся отдельным узлом.
bpy.ops.object.select_all(action='DESELECT')
for o in objects: o.select_set(True)
pivot.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(P/'export'/'PersonalLocker_v1.glb'),export_format='GLB',use_selection=True,export_apply=True,export_yup=True)
bpy.ops.wm.save_as_mainfile(filepath=str(P/'source'/'PersonalLocker_v1.blend'))
for shot,angle,loc,scale in [('closed',0,(2.7,-4.3,2.55),2.52),('open',-105,(2.7,-4.3,2.55),2.75),('detail',0,(1.0,-3,1.65),.79)]:
 pivot.rotation_euler.z=math.radians(angle); cam.location=loc; cam.data.ortho_scale=scale; aim(cam,(.06,-.15,1.14) if shot=='detail' else (0,0,.94)); sc.render.filepath=str(P/'captures'/f'{shot}.png'); bpy.ops.render.render(write_still=True)
pivot.rotation_euler.z=0
stats={'mesh_objects':len(objects),'triangles_evaluated':sum(len(o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh().loop_triangles) for o in []),'elapsed_seconds':time.time()-start,'version':'sample-v1','render':'Cycles CPU 4 threads / 32 samples / AgX / 1100px'}
tri=0
for o in objects:
 me=o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh(); me.calc_loop_triangles(); tri+=len(me.loop_triangles)
stats['triangles_evaluated']=tri
(P/'CHECKS.json').write_text(json.dumps(stats,indent=2))
print('SAMPLE_COMPLETE',stats)
