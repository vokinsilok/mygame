"""Один фасадный узел r7: редактируемые профили, стальной крепёж и повторный импорт.

Запуск только headless Blender4.5.15. Старые пакеты не меняются.
"""
import bpy, math, json, hashlib, shutil, numpy as np
from pathlib import Path
from mathutils import Vector
BASE=Path('/Users/vokinsilok/DevGame')
OLD=BASE/'assets-source/visual-slice/environment/realism-v1-r5'
ROOT=BASE/'assets-source/visual-slice/environment/realism-v1-r7'
OUT=BASE/'work/visual-slice-environment/realism-v1-r7'
TEX=ROOT/'textures'
bpy.ops.wm.open_mainfile(filepath=str(OLD/'source/REALISM-ENV-001_r5.blend'))
S=bpy.context.scene; S.render.threads_mode='FIXED'; S.render.threads=4
# Зависимости читаются только из frozen r5 и записываются в отдельный реестр.
REG=json.loads((OLD/'materials-r2.json').read_text())
for rec in REG.values():
 for k,v in rec.get('maps',{}).items():rec['maps'][k]='../realism-v1-r5/'+v
for im in bpy.data.images:
 if im.source=='FILE':im.filepath=str(Path(bpy.path.abspath(im.filepath)).resolve())
# Удаляем только копии исходных деталей внутри новой сцены.
keep=('Wall_','Right_WallReturn','Concrete_Plinth','Plinth_UpperDrip','Downpipe_','Pipe_Clamp','Clamp_Anchor','Clamp_Screw')
for o in list(S.objects):
 if o.type=='MESH' and not o.name.startswith(keep):bpy.data.objects.remove(o,do_unlink=True)
F=[o for o in S.objects if o.type=='MESH']

def load(path,noncolor=False):
 im=bpy.data.images.load(str(path),check_existing=True)
 if noncolor:im.colorspace_settings.name='Non-Color'
 return im

def png(name,a,srgb=False):
 a=np.asarray(a,dtype=np.float32)
 if a.ndim==2:a=np.stack((a,a,a,np.ones_like(a)),axis=-1)
 if a.shape[-1]==3:a=np.concatenate((a,np.ones(a.shape[:2]+(1,),np.float32)),axis=-1)
 h,w=a.shape[:2];im=bpy.data.images.new(name,width=w,height=h,alpha=True)
 im.colorspace_settings.name='sRGB' if srgb else 'Non-Color';im.pixels.foreach_set(a.ravel());im.filepath_raw=str(TEX/(name+'.png'));im.file_format='PNG';im.save();return 'textures/'+name+'.png'

def mat(name,color=(.2,.2,.2,1),rough=.65,metal=0,maps=None,normal=.3,glass=False):
 m=bpy.data.materials.new(name);m.use_nodes=True;p=m.node_tree.nodes.get('Principled BSDF');n=m.node_tree.nodes;l=m.node_tree.links
 p.inputs['Base Color'].default_value=color;p.inputs['Roughness'].default_value=rough;p.inputs['Metallic'].default_value=metal
 maps=maps or {}
 for c,slot in [('BaseColor','Base Color'),('Roughness','Roughness')]:
  if c in maps:
   t=n.new('ShaderNodeTexImage');t.image=load(ROOT/maps[c],c!='BaseColor');l.new(t.outputs['Color'],p.inputs[slot])
 if 'Normal' in maps:
  t=n.new('ShaderNodeTexImage');t.image=load(ROOT/maps['Normal'],True);nm=n.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=normal;l.new(t.outputs['Color'],nm.inputs['Color']);l.new(nm.outputs[0],p.inputs['Normal'])
 if glass:p.inputs['Transmission Weight'].default_value=1;p.inputs['IOR'].default_value=1.52
 REG[name]={'shader':'Standard','base_color_tint':([1,1,1,1] if 'BaseColor' in maps else list(color)),'roughness_fallback':rough,'metallic':metal,'normal_strength':normal,'maps':maps,'alpha_mode':'Transparent' if glass else 'Opaque','standard_alpha':0.0 if glass else 1,'srgb':{'BaseColor':True,'Normal':False,'Roughness':False,'MetallicSmoothness':False},'metallic_channel':'R','smoothness_channel':'A'}
 if 'Roughness' in maps:
  im=load(ROOT/maps['Roughness'],True);a=np.empty(len(im.pixels),np.float32);im.pixels.foreach_get(a);a=a.reshape(im.size[1],im.size[0],4);pack=np.zeros_like(a);pack[:,:,0]=metal;pack[:,:,3]=1-a[:,:,0]
 else:pack=np.zeros((16,16,4),np.float32);pack[:,:,0]=metal;pack[:,:,3]=1-rough
 REG[name]['maps']['MetallicSmoothness']=png(name+'_MetallicSmoothness',pack)
 return m
# Срез одной доски исключает фотографические швы/шурупы из нового оконного переплёта.
woodmaps={}
for c in ('BaseColor','Normal','Roughness'):
 im=load(OLD/'textures'/('wood_planks_grey_'+c+'.png'),c!='BaseColor');a=np.empty(len(im.pixels),np.float32);im.pixels.foreach_get(a);a=a.reshape(im.size[1],im.size[0],4)
 crop=a[164:1598,118:374].copy()
 if c=='BaseColor':crop[:,:,:3]=np.clip(crop[:,:,:3]*1.18+np.array([.013,.018,.012]),0,1)
 if c=='Roughness':crop[:,:,:3]=np.clip(crop[:,:,:3]*.32+.55,.60,.88)
 woodmaps[c]=png('WindowTimber_r7_'+c,crop,c=='BaseColor')
wood=mat('WindowTimber_r7',maps=woodmaps,normal=.22)
# Торцевое волокно — отдельная собственная карта, не продольная проекция.
y,x=np.mgrid[0:256,0:256]/256;r=np.sqrt((x+.13)**2+(y-.38)**2);rings=np.sin(r*260+np.sin(y*19)*.5);end=np.stack((.22+rings*.014,.235+rings*.014,.205+rings*.012),axis=-1)
endwood=mat('WindowEndgrain_r7',maps={'BaseColor':png('WindowEndgrain_r7_BaseColor',end,True)},rough=.78)
steel=mat('Hinge_PaintedOxidizedSteel_r7',(.073,.09,.081,1),.59,.35)
bare=mat('Fastener_WornSteel_r7',(.20,.22,.21,1),.38,.9)
putty=mat('GlazingPutty_Lime_r7',(.43,.44,.39,1),.84)
seal=mat('WeatherSeal_r7',(.018,.022,.019,1),.89)
inside=mat('Interior_Limewash_r7',(.15,.16,.145,1),.92)
# Налёт привязан к краям каждого стекла; центр остаётся прозрачным.
y,x=np.mgrid[0:512,0:512]/511;edge=np.minimum.reduce((x,1-x,y,1-y));dust=np.exp(-edge*35)*(.55+.20*np.sin(y*29+x*6))
gr=.045+.19*dust;gc=np.stack((.90-dust*.12,.95-dust*.10,.92-dust*.12),axis=-1)
glass=mat('WindowGlass_3mm_r7',maps={'BaseColor':png('WindowGlass_r7_BaseColor',gc,True),'Roughness':png('WindowGlass_r7_Roughness',gr)},rough=.06,glass=True)
REG[glass.name]['cycles']={'transmission':1,'ior':1.52,'alpha':1,'physical_thickness_m':.003}
REG[wood.name]['crop_recipe']={'source':'../realism-v1-r5/textures/wood_planks_grey_*.png','pixel_crop_bottom_origin':[118,164,374,1598],'physical_extent_m':[.18,1.5],'excludes_photographed_board_seams_and_screws':True}

def uv(o,axis=None):
 me=o.data;layer=me.uv_layers.active or me.uv_layers.new(name='UV0');me.update();world=[o.matrix_world@v.co for v in me.vertices]
 lo=[min(v[i] for v in world) for i in range(3)]
 for p in me.polygons:
  dominant=max(range(3),key=lambda i:abs(p.normal[i]))
  axes=[i for i in range(3) if i!=dominant]
  if axis is not None:
   if dominant==axis:
    p.material_index=1
    for li in p.loop_indices:
     v=world[me.loops[li].vertex_index];layer.data[li].uv=((v[axes[0]]-lo[axes[0]])/.08,(v[axes[1]]-lo[axes[1]])/.08)
    continue
   axes=[next(i for i in axes if i!=axis),axis]
  for li in p.loop_indices:
   v=world[me.loops[li].vertex_index]
   off=(int(hashlib.sha256(o.name.encode()).hexdigest()[:4],16)%37)/53 if axis is not None else 0
   layer.data[li].uv=((v[axes[0]]-lo[axes[0]])/(.18 if axis is not None else 1)+off*.31,(v[axes[1]]-lo[axes[1]])/(1.5 if axis is not None else 1)+off)
 return o

def finish(o,name,m,bev=.0007,axis=None):
 o.name=name;bpy.context.view_layer.objects.active=o;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);o.data.materials.clear();o.data.materials.append(m)
 if axis is not None:o.data.materials.append(endwood)
 if bev:
  b=o.modifiers.new('Реальная фаска','BEVEL');b.width=bev;b.segments=2;b.limit_method='ANGLE';bpy.ops.object.modifier_apply(modifier=b.name)
  b=o.modifiers.new('Нормали профиля','WEIGHTED_NORMAL');b.keep_sharp=True;bpy.ops.object.modifier_apply(modifier=b.name)
 uv(o,axis);F.append(o);return o

def box(name,loc,size,m,bev=.0007,axis=None):
 bpy.ops.mesh.primitive_cube_add(size=1,location=loc);o=bpy.context.object;o.dimensions=size;return finish(o,name,m,bev,axis)

def profile(name,axis,start,length,origin,shape,m=wood):
 # Секционированная экструзия исключает трёхметровые треугольники микрофасок.
 verts=[];faces=[];steps=max(1,math.ceil(length/.14));axes=[i for i in range(3) if i!=axis];N=len(shape)
 for j in range(steps+1):
  for a,b in shape:
   p=list(origin);p[axis]=start+length*j/steps;p[axes[0]]+=a;p[axes[1]]+=b;verts.append(p)
 for j in range(steps):
  for i in range(N):a=j*N+i;b=j*N+(i+1)%N;faces.append((a,b,b+N,a+N))
 faces.extend([tuple(reversed(range(N))),tuple(steps*N+i for i in range(N))]);me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update();o=bpy.data.objects.new(name,me);S.collection.objects.link(o)
 # Направление профиля зависит от выбранной оси.
 if axis==1:
  for p in me.polygons:p.flip()
 return finish(o,name,m,.0006,axis if m==wood else None)

def cyl(name,a,b,r,m,verts=24):
 a,b=Vector(a),Vector(b);d=b-a;bpy.ops.mesh.primitive_cylinder_add(vertices=verts,radius=r,depth=d.length,location=(a+b)/2);o=bpy.context.object;o.rotation_euler=d.to_track_quat('Z','Y').to_euler();bpy.ops.object.transform_apply(location=False,rotation=True,scale=True);return finish(o,name,m,.00025)

def screw(x,y,z):
 o=cyl('CountersunkSlottedScrew_r7',(x,y,z),(x,y-.0022,z),.0031,bare)
 # Углубление шлица действительно вырезано в головке.
 bpy.ops.mesh.primitive_cube_add(size=1,location=(x,y-.00225,z));cut=bpy.context.object;cut.dimensions=(.0044,.0012,.00075);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);bpy.context.view_layer.objects.active=o;mod=o.modifiers.new('Шлиц','BOOLEAN');mod.object=cut;mod.operation='DIFFERENCE';bpy.ops.object.modifier_apply(modifier=mod.name);bpy.data.objects.remove(cut,do_unlink=True);uv(o)
# Фиксированная коробка с четвертью под створки.
for sign in (-1,1):
 shape=[(-.039,.12),(.039,.12),(.039,.22),(-.039,.22),(-.039,.162),(-.020,.162),(-.020,.138),(-.039,.138)]
 if sign<0:shape=[(-a,b) for a,b in reversed(shape)]
 profile('FixedJamb_Rabbet_r7',2,1.01,1.44,(sign*.614,0,0),shape)
for z in (1.052,2.409):
 # Сечения горизонтальных брусьев имеют уступ, а не одинаковый куб.
 profile('FixedHeadSill_Rabbet_r7',0,-.575,1.15,(0,0,z),[(.12,-.035),(.22,-.035),(.22,.035),(.15,.035),(.15,.016),(.12,.016)])
# Наличники с неглубокой выкружкой; горизонталь опирается на торцы стоек.
for sign in (-1,1):
 shape=[(-.040,.002),(.040,.002),(.040,-.030),(.032,-.036),(.020,-.036),(.014,-.030),(-.026,-.030),(-.040,-.022)]
 profile('Casing_ProfileVertical_r7',2,.977,1.56,(sign*.695,0,0),shape)
profile('Casing_ProfileHead_r7',0,-.736,1.472,(0,0,2.575),[(.002,-.038),(.002,.038),(-.030,.038),(-.036,.030),(-.036,.020),(-.030,.014),(-.030,-.024),(-.022,-.038)])
# Две закрытые створки; плечики поперечин и отдельный оконный горбылёк.
for center in (-.291,.291):
 for sign in (-1,1):
  x=center+sign*.269
  shape=[(-.020,.064),(.020,.064),(.020,.132),(.013,.132),(.013,.116),(-.013,.116),(-.013,.132),(-.020,.132)]
  profile('Casement_StileRebate_r7',2,1.072,1.318,(x,0,0),shape)
 for z,w in ((1.10,.055),(1.952,.040),(2.367,.046)):
  profile('Casement_MortisedRail_r7',0,center-.2485,.497,(0,0,z),[(.064,-w/2),(.132,-w/2),(.132,-w/2+.012),(.113,-w/2+.012),(.113,w/2-.012),(.132,w/2-.012),(.132,w/2),(.064,w/2)])
 for low,high in ((1.121,1.931),(1.974,2.342)):
  h=high-low;z=(low+high)/2
  pane=box('Glass_Physical3mm_r7',(center,.1165,z),(.482,.003,h),glass,.00025)
  # UV стекла нормализованы по площади каждой отдельной пластины.
  for p in pane.data.polygons:
   for li in p.loop_indices:
    v=pane.matrix_world@pane.data.vertices[pane.data.loops[li].vertex_index].co;pane.data.uv_layers.active.data[li].uv=((v.x-center)/.482+.5,(v.z-low)/h)
  for sign in (-1,1):
   profile('Putty_BevelVertical_r7',2,low-.004,h+.008,(center+sign*.242,0,0),[(-.006,.113),(.006,.113),(.006,.103),(-.006,.110)],putty)
  for zz in (low-.002,high+.002):profile('Putty_BevelRail_r7',0,center-.247,.494,(0,0,zz),[(.113,-.006),(.113,.006),(.103,.006),(.110,-.006)],putty)
box('CenterMeetingSeal_r7',(0,.117,1.73),(.006,.006,1.28),seal,.0003)
# Петли: две стальные карты1.4мм, чередующиеся кулаки, стальная ось.
for sign in (-1,1):
 x=sign*.588
 for z in (1.255,2.19):
  for side in (-1,1):
   xx=x+side*.0135;box('HingeLeaf_1p4mm_r7',(xx,.059,z),(.021,.0014,.059),steel,.0006)
   for dz in (-.019,.019):screw(xx,.0576,z+dz)
  for i in range(5):
   lo=z-.031+i*.0125;cyl('HingeKnuckle_r7',(x,.054,lo),(x,.054,lo+.0118),.0048,steel)
  cyl('HingeSteelPin_r7',(x,.054,z-.034),(x,.054,z+.034),.0024,bare)
  for dz in (-.033,.033):cyl('HingePinCap_r7',(x,.054,z+dz-.001),(x,.054,z+dz+.001),.0051,bare)
# Функциональная накладка шпингалета/ручка на встречной стойке.
box('LatchBackplate_r7',(-.027,.057,1.74),(.019,.0022,.094),steel,.0014)
for z in (1.705,1.776):screw(-.027,.055,z)
cyl('LatchSpindle_r7',(-.027,.054,1.748),(-.027,.026,1.748),.004,bare)
cyl('LatchGrip_r7',(-.027,.026,1.748),(-.027,.026,1.695),.0045,steel)
# Подоконник: уклон6°, выступы, отдельная кромка с капельником.
verts=[(-.78,.22,.981),(.78,.22,.981),(.78,-.24,.933),(-.78,-.24,.933),(-.78,.22,.941),(.78,.22,.941),(.78,-.24,.893),(-.78,-.24,.893)]
me=bpy.data.meshes.new('SillSlope_r7');me.from_pydata(verts,[],[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]);me.update();o=bpy.data.objects.new('SillSlopedCastStone_r7',me);S.collection.objects.link(o);finish(o,o.name,bpy.data.materials['Concrete_Plinth'],.002)
stone=o
bpy.ops.mesh.primitive_cube_add(size=1,location=(0,-.205,.894));cut=bpy.context.object;cut.dimensions=(1.43,.008,.012);bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);bpy.context.view_layer.objects.active=stone;mod=stone.modifiers.new('Реальный нижний капельник','BOOLEAN');mod.object=cut;mod.operation='DIFFERENCE';bpy.ops.object.modifier_apply(modifier=mod.name);bpy.data.objects.remove(cut,do_unlink=True);uv(stone)
# Реальный небольшой интерьер раскрывается отражением/преломлением; нет фоновой фотографии.
box('InteriorBackWall_r7',(0,1.0,1.73),(1.31,.07,1.51),inside,.001)
for x in (-.65,.65):box('InteriorReveal_r7',(x,.66,1.73),(.026,.75,1.50),bpy.data.materials['Facade_DryPlaster'],.001)
box('InteriorSill_r7',(0,.66,.995),(1.29,.75,.04),inside,.001)
box('InteriorCeiling_r7',(0,.66,2.475),(1.29,.75,.04),inside,.001)
# Водосток: сохранившаяся краска, коррозия только у нижнего стыка/крепления.
yy,xx=np.mgrid[0:1024,0:512]/np.array([1023,511])[:,None,None] if False else np.mgrid[0:1024,0:512]
xx=xx/511;zz=yy/1023*3
wet=np.zeros_like(xx,dtype=float)
for height in (.67,2.18):
 wet+=np.exp(-((zz-(height-.065))/.095)**2)*np.maximum(0,np.cos((xx-.57)*11))**5
wet+=np.exp(-((zz-.24)/.07)**2)*(.4+.15*np.sin(xx*43))
wet=np.clip(wet,0,.8)
pc=np.zeros((1024,512,3),np.float32);pc[:]=(.25,.29,.27);pc=pc*(1-wet[:,:,None]*.47)+wet[:,:,None]*np.array([.095,.053,.022])
pipepaint=mat('Downpipe_DullGalvanizedPaint_r7',(.25,.29,.27,1),.64,.28,maps={'BaseColor':png('Downpipe_r7_BaseColor',pc,True),'Roughness':png('Downpipe_r7_Roughness',.64+wet*.16)})
for o in F:
 if o.name.startswith(('Downpipe_','Pipe_Clamp')):
  o.data.materials.clear();o.data.materials.append(pipepaint)
  for p in o.data.polygons:
   for li in p.loop_indices:
    v=o.matrix_world@o.data.vertices[o.data.loops[li].vertex_index].co;o.data.uv_layers.active.data[li].uv=(math.atan2(v.y+.105,v.x-1.155)/math.tau+.5,v.z/3)
# Умеренные коррозионные следы на отдельных соединительных хомутах, не на всей трубе.
for z in (.67,2.18):
 cyl('DownpipeCollar_r7',(1.155,-.105,z-.015),(1.155,-.105,z+.015),.0468,steel,40)
# Только этот фасад экспортируется; контекст/персонажи/ведро не затрагиваются.
bpy.ops.object.select_all(action='DESELECT')
for o in F:o.select_set(True);o.hide_render=False
bpy.context.view_layer.objects.active=F[0]
path=ROOT/'export/r7/Facade_Window_3m_r7.obj'
bpy.ops.wm.obj_export(filepath=str(path),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
used=sorted({slot.material.name for o in F for slot in o.material_slots if slot.material})
REG={k:v for k,v in REG.items() if k in used}
(ROOT/'materials-r7.json').write_text(json.dumps(REG,ensure_ascii=False,indent=2)+'\n')
# Нейтральный прозрачный фон, HDRI используется только для освещения/отражений.
S.render.engine='CYCLES';S.cycles.samples=24;S.cycles.use_denoising=True;S.render.film_transparent=True;S.render.image_settings.color_mode='RGBA';S.render.resolution_x=1500;S.render.resolution_y=1400;S.render.resolution_percentage=100
S.view_settings.view_transform='AgX';S.view_settings.look='AgX - Medium High Contrast';S.view_settings.exposure=0;S.use_nodes=False
S.camera.data.dof.use_dof=False
# Сохранённый source содержит только авторскую геометрию, до повторного импорта.
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/ENV-FACADE-007_r7.blend'),relative_remap=False)
# Полностью новая сцена импорта: материалы привязываются по registry, а не по MTL fallback.
materials={k:bpy.data.materials[k] for k in used};world=S.world;camera=S.camera;lights=[o.copy() for o in S.objects if o.type=='LIGHT'];render=S.render.copy() if hasattr(S.render,'copy') else None
oldS=S;S=bpy.data.scenes.new('R7_ActualOBJ_Reimport_Proof');bpy.context.window.scene=S;S.world=world
S.render.engine='CYCLES';S.cycles.samples=24;S.cycles.use_denoising=True;S.render.threads_mode='FIXED';S.render.threads=4;S.unit_settings.system='METRIC';S.unit_settings.scale_length=1
S.render.resolution_x=1500;S.render.resolution_y=1400;S.render.resolution_percentage=100;S.render.film_transparent=True;S.render.image_settings.file_format='PNG';S.render.image_settings.color_mode='RGBA';S.view_settings.view_transform='AgX';S.view_settings.look='AgX - Medium High Contrast';S.view_settings.exposure=0
for o in lights:S.collection.objects.link(o)
cam=camera.copy();cam.data=camera.data.copy();S.collection.objects.link(cam);S.camera=cam
before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(path),forward_axis='NEGATIVE_Z',up_axis='Y');added=[o for o in bpy.data.objects if o not in before];missing=[]
for o in added:
 for sl in o.material_slots:
  key=sl.material.name.split('.')[0] if sl.material else ''
  if key in materials:sl.material=materials[key]
  else:missing.append({'object':o.name,'key':key})
assert not missing,missing
validation={'blender':bpy.app.version_string,'actual_import':'export/r7/Facade_Window_3m_r7.obj','fresh_scene':S.name,'parts':len(added),'triangles':sum(len(o.data.polygons) for o in added),'missing_material_bindings':missing,'finite':all(math.isfinite(v) for o in added for ve in o.data.vertices for v in ve.co),'uv0':all(o.data.uv_layers.active is not None for o in added),'source_up':'+Z','export_up':'+Y','unit':'metres','owner_approval':'pending','Unity':'not-verified'}
validation['bounds_m']={ax:[min((o.matrix_world@v.co)[i] for o in added for v in o.data.vertices),max((o.matrix_world@v.co)[i] for o in added for v in o.data.vertices)] for i,ax in enumerate('xyz')}
views=[('front',(0,-3.75,1.89),(0,.10,1.64),57),('three-quarter',(-2.15,-3.65,2.12),(0,.10,1.68),58),('hinge',(-.83,-.72,2.26),(-.588,.060,2.19),72),('neutral-full',(3.6,-5.8,3.0),(0,.22,1.50),53)]
for name,position,target,lens in views:
 cam.location=position;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=lens;S.render.filepath=str(ROOT/'previews'/('ENV-FACADE-007_r7_'+name+'.png'));bpy.ops.render.render(write_still=True)
validation['views']=[{'id':v[0],'camera':v[1],'target':v[2],'lens_mm':v[3],'actual_imported_geometry':True} for v in views]
(ROOT/'evidence/blender-reimport-r7.json').write_text(json.dumps(validation,ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'ENV-FACADE-007_r7_REIMPORT.blend'),relative_remap=False)
print('ENV_FACADE_R7_COMPLETE',flush=True)
