"""REALISM-CHAR-001: MPFB CC0-база, авторские параметры/PBR и реальные исходники/экспорт."""
import bpy,math,json,hashlib,shutil
import numpy as np
from pathlib import Path
from mathutils import Vector
from bl_ext.user_default.mpfb.services.humanservice import HumanService
from bl_ext.user_default.mpfb.services.targetservice import TargetService
REPO=Path.cwd();OUT=REPO/'assets-source/visual-slice/characters/realism-v1';OUT.mkdir(exist_ok=True)
DATA=REPO/'work/tools/human-realism/data';ADDON=REPO/'work/tools/human-realism/profile/extensions/user_default/mpfb'
TEX=OUT/'textures';TEX.mkdir(exist_ok=True)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
macro=TargetService.get_default_macro_info_dict();macro.update({'gender':1.,'age':.55,'muscle':.52,'weight':.49,'height':.52,'proportions':.5});macro['race']={'caucasian':.85,'asian':.1,'african':.05}
human=HumanService.create_human(scale=.1,macro_detail_dict=macro);human.name='RealismMale_Source'
for target,weight in [('head/head-age-incr.target.gz',.08),('chin/chin-bones-incr.target.gz',.08),('chin/chin-width-incr.target.gz',.05)]:
    TargetService.load_target(human,str(ADDON/'data/targets'/target),weight=weight)
HumanService.set_character_skin(str(DATA/'skins/middleage_caucasian_male/middleage_caucasian_male.mhmat'),human,skin_type='MAKESKIN',material_instances=False)
assets=[]
def asset(relative,kind):
    ob=HumanService.add_mhclo_asset(str(DATA/relative),human,asset_type=kind,subdiv_levels=1,material_type='MAKESKIN',set_up_rigging=False)
    assets.append((ob,relative,kind));return ob
eyes=asset('eyes/high-poly/high-poly.mhclo','Eyes')
brows=asset('eyebrows/eyebrow009/eyebrow009.mhclo','Eyebrows')
hair=asset('hair/short01/short01.mhclo','Hair')
clothes=asset('clothes/male_casualsuit05/male_casualsuit05.mhclo','Clothes')
# Измерение выполняется по отображаемой анатомии после morph targets, не по helper bounding box.
bpy.context.view_layer.update();dg=bpy.context.evaluated_depsgraph_get();ev=human.evaluated_get(dg);me=ev.to_mesh();lo=min(v.co.z for v in me.vertices);hi=max(v.co.z for v in me.vertices);ev.to_mesh_clear()
scale=1.8/(hi-lo);root=bpy.data.objects.new('REALISM_CHAR_001_Root',None);bpy.context.collection.objects.link(root)
human.parent=root;root.scale=(scale,)*3;root.location.z=-lo*scale
# Все входные изображения копируются в versioned пакет с собственным manifest.
source_images=[]
for image in list(bpy.data.images):
    if image.source!='FILE' or not image.filepath:continue
    src=Path(bpy.path.abspath(image.filepath))
    if not src.is_file():continue
    dest=TEX/src.name
    if dest.exists() and dest.read_bytes()!=src.read_bytes():dest=TEX/(src.parent.name+'_'+src.name)
    shutil.copyfile(src,dest);source_images.append({'path':str(src.relative_to(DATA)) if src.is_relative_to(DATA) else str(src),'export_texture':str(dest.relative_to(OUT)),'sha256':hashlib.file_digest(src.open('rb'),'sha256').hexdigest()})
    image.filepath=str(dest)
# Экспортируемые карты для кожи: микрорельеф и изменение шероховатости; исходный CC0 diffuse сохранён.
def save_image(name,array,noncolor=True):
    h,w=array.shape[:2];im=bpy.data.images.new(name,width=w,height=h,alpha=True)
    if noncolor:im.colorspace_settings.name='Non-Color'
    im.pixels.foreach_set(array.astype(np.float32).ravel());im.filepath_raw=str(TEX/(name+'.png'));im.file_format='PNG';im.save();return im
size=2048;yy,xx=np.mgrid[0:size,0:size].astype(np.float32)/size;rng=np.random.default_rng(613)
noise=rng.random((size,size),dtype=np.float32)-.5
h=.025*noise+.008*np.sin(2*math.pi*220*xx)*np.sin(2*math.pi*210*yy)
dy,dx=np.gradient(h);normal=np.stack([-dx*.8,-dy*.8,np.ones_like(xx)],axis=-1);normal/=np.linalg.norm(normal,axis=-1,keepdims=True);normal=normal*.5+.5
normal_im=save_image('DevGame_skin_micro_normal',np.concatenate([normal,np.ones((*xx.shape,1))],axis=-1))
rough=np.clip(.53+.035*noise+.025*np.sin(2*math.pi*7*xx)*np.sin(2*math.pi*9*yy),.40,.65)
rough_im=save_image('DevGame_skin_roughness',np.stack([rough,rough,rough,np.ones_like(xx)],axis=-1))
packed_im=save_image('DevGame_skin_metallic_smoothness',np.stack([np.zeros_like(xx),np.zeros_like(xx),np.zeros_like(xx),1-rough],axis=-1))
def principal(mat):
    return next((n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED'),None)
for mat in human.data.materials:
    p=principal(mat)
    if not p:continue
    p.inputs['Subsurface Weight'].default_value=.03;p.inputs['Subsurface Radius'].default_value=(1.,.45,.2);p.inputs['Subsurface Scale'].default_value=.0012
    nt=mat.node_tree;nm=nt.nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.35;n=nt.nodes.new('ShaderNodeTexImage');n.image=normal_im;nt.links.new(n.outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs['Normal'],p.inputs['Normal'])
    r=nt.nodes.new('ShaderNodeTexImage');r.image=rough_im;nt.links.new(r.outputs['Color'],p.inputs['Roughness'])
# Крой CC0 дорабатывается не формованным объёмом: у открытых краёв реальная толщина ткани.
solid=clothes.modifiers.new('FabricEdgeThickness','SOLIDIFY');solid.thickness=.0018;solid.offset=0
# Материалы одежды: сохраняем исходные normal/AO; шероховатость назначается явно и экспортируется.
cloth_rough=np.clip(.73+.045*np.sin(xx*2*math.pi*30)*np.sin(yy*2*math.pi*30)+.025*noise,.58,.88)
cloth_r=save_image('DevGame_jacket_roughness',np.stack([cloth_rough,cloth_rough,cloth_rough,np.ones_like(xx)],axis=-1))
cloth_p=save_image('DevGame_jacket_metallic_smoothness',np.stack([np.zeros_like(xx),np.zeros_like(xx),np.zeros_like(xx),1-cloth_rough],axis=-1))
for mat in clothes.data.materials:
    p=principal(mat)
    if p:
        n=mat.node_tree.nodes.new('ShaderNodeTexImage');n.image=cloth_r;mat.node_tree.links.new(n.outputs['Color'],p.inputs['Roughness'])
# Авторская UV-перекраска только четырёх островов нижней рубашки; крой/UV core сохранены.
original=bpy.data.images.load(str(DATA/'clothes/male_casualsuit05/male_casualsuit05_diffuse.png'),check_existing=True)
ww,hh=original.size;a=np.array(original.pixels[:],dtype=np.float32).reshape(hh,ww,4);rr=np.random.default_rng(981)
for x0,y0,x1,y1 in [(0,.11,.16,.23),(0,.18,.23,.23),(.60,0,.70,.31),(.84,.25,.97,.55),(.60,.56,.81,.64)]:
    xa,xb=int(x0*ww),int(x1*ww);ya,yb=int((1-y1)*hh),int((1-y0)*hh);patch=a[ya:yb,xa:xb,:3]
    visible=np.max(patch,axis=2)>.04
    tint=np.array([.025,.030,.033],dtype=np.float32)[None,None,:]*(.95+.06*rr.random((*patch.shape[:2],1)))
    patch[visible]=tint[visible]
red=(a[:,:,0]>a[:,:,1]*1.3)&(a[:,:,0]>a[:,:,2]*1.3)&(a[:,:,0]>.05)
a[:,:,:3][red]=(.025,.030,.033)
shirt_image=save_image('DevGame_casual05_charcoal_shirt_diffuse',a,noncolor=False)
for mat in clothes.data.materials:
    for node in mat.node_tree.nodes:
        if node.type=='TEX_IMAGE' and node.image and 'male_casualsuit05_diffuse' in node.image.name:node.image=shirt_image
# Авторский оттенок CC0-волос с сохранением исходной alpha/структуры карточек.
hi_original=bpy.data.images.load(str(DATA/'hair/short01/short01_diffuse.png'),check_existing=True)
hw,hh=hi_original.size;hp=np.array(hi_original.pixels[:],dtype=np.float32).reshape(hh,hw,4);hp[:,:,:3]*=np.array([.30,.23,.19],dtype=np.float32)
hair_albedo=save_image('DevGame_short01_darkbrown_albedo',hp,noncolor=False)
for mat in hair.data.materials:
    for node in mat.node_tree.nodes:
        if node.type=='TEX_IMAGE' and node.image and 'short01_diffuse' in node.image.name:node.image=hair_albedo
# Прямой PBR волос: без унаследованного lit-sphere/specular поведения core material.
for mat in hair.data.materials:
    nt=mat.node_tree;nt.nodes.clear();out=nt.nodes.new('ShaderNodeOutputMaterial');p=nt.nodes.new('ShaderNodeBsdfPrincipled')
    p.inputs['Roughness'].default_value=.80;p.inputs['Specular IOR Level'].default_value=.16
    tx=nt.nodes.new('ShaderNodeTexImage');tx.image=hair_albedo;nt.links.new(tx.outputs['Color'],p.inputs['Base Color']);nt.links.new(tx.outputs['Alpha'],p.inputs['Alpha']);nt.links.new(p.outputs[0],out.inputs['Surface'])
# Склера/радужка остаются анатомически посаженной core eye-сеткой; отдельная роговичная/слёзная оболочка.
for mat in eyes.data.materials:
    p=principal(mat)
    if p:p.inputs['Roughness'].default_value=.22
cornea=eyes.copy();cornea.data=eyes.data.copy();cornea.name='RealismMale_Cornea';bpy.context.collection.objects.link(cornea)
cornea.data.materials.clear();cm=bpy.data.materials.new('DevGame_Cornea_TearFilm_Approx');cm.use_nodes=True;nt=cm.node_tree;nt.nodes.clear()
out=nt.nodes.new('ShaderNodeOutputMaterial');trans=nt.nodes.new('ShaderNodeBsdfTransparent');gloss=nt.nodes.new('ShaderNodeBsdfAnisotropic');gloss.inputs['Roughness'].default_value=.035
fresnel=nt.nodes.new('ShaderNodeFresnel');fresnel.inputs['IOR'].default_value=1.376
mix=nt.nodes.new('ShaderNodeMixShader');nt.links.new(fresnel.outputs[0],mix.inputs[0]);nt.links.new(trans.outputs[0],mix.inputs[1]);nt.links.new(gloss.outputs[0],mix.inputs[2]);nt.links.new(mix.outputs[0],out.inputs['Surface'])
cornea.data.materials.append(cm)
# Небольшой offset по нормали, не изменение размеров глаз/черепа.
for v in cornea.data.vertices:v.co+=v.normal*.00012
for ob in [human]+[a[0] for a in assets]+[cornea]:
    for poly in ob.data.polygons:poly.use_smooth=True
body_sub=human.modifiers.new('AnatomySubdivision','SUBSURF');body_sub.levels=1;body_sub.render_levels=2
# Отдельная экспортная коллекция запекает morph/mask/modifiers и world-scale; parametric source сохранён.
bpy.context.view_layer.update();char_objects=[human]+[a[0] for a in assets]+[cornea]
export_collection=bpy.data.collections.new('EXPORT_STATIC');scene.collection.children.link(export_collection);export_objects=[]
dg=bpy.context.evaluated_depsgraph_get()
for ob in char_objects:
    ev=ob.evaluated_get(dg);me=bpy.data.meshes.new_from_object(ev,depsgraph=dg,preserve_all_data_layers=True)
    for v in me.vertices:v.co=ob.matrix_world@v.co
    baked=bpy.data.objects.new(ob.name+'_Export',me);export_collection.objects.link(baked);baked.hide_render=True;export_objects.append(baked)
bpy.ops.object.select_all(action='DESELECT')
for ob in export_objects:ob.select_set(True)
bpy.context.view_layer.objects.active=export_objects[0]
bpy.ops.export_scene.fbx(filepath=str(OUT/'REALISM-CHAR-001-static.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,path_mode='RELATIVE')
for ob in export_objects:ob.hide_set(True)
# Студия: крупный портрет и средний план. Рендер исходной 3D-геометрии, без imagegen.
world=bpy.data.worlds.new('RealismStudio');scene.world=world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.12,.145,.17,1);world.node_tree.nodes['Background'].inputs[1].default_value=.18
center=Vector((0,-.02,1.66))
for name,loc,power,size in [('Key',(-2.2,-3,3.4),250,2.2),('Fill',(2,-2,2.5),55,2),('Rim',(1.7,2,3.0),200,2)]:
    data=bpy.data.lights.new(name,'AREA');data.energy=power;data.size=size;light=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(light);light.location=loc;light.rotation_euler=(center-light.location).to_track_quat('-Z','Y').to_euler()
camdata=bpy.data.cameras.new('Camera');cam=bpy.data.objects.new('Camera',camdata);bpy.context.collection.objects.link(cam);scene.camera=cam;camdata.type='ORTHO'
scene.render.engine='CYCLES';scene.cycles.samples=128;scene.cycles.use_denoising=False;scene.render.resolution_x=1100;scene.render.resolution_y=1300;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG'
# Все paths фиксируются до сохранения, чтобы source открывался независимо от MPFB data path.
for im in bpy.data.images:
    if im.source=='FILE' and Path(bpy.path.abspath(im.filepath)).is_file():im.pack()
report={'task':'REALISM-CHAR-001','macro':macro,'detail_targets':{'head-age-incr':.08,'chin-bones-incr':.08,'chin-width-incr':.05},'base_height_before_scale':hi-lo,'scale_to_1_8m':scale,'source_mesh_vertices':len(human.data.vertices),'source_assets':[{'path':rel,'type':kind,'vertices':len(ob.data.vertices)} for ob,rel,kind in assets],'textures':source_images,'export_meshes':[{'name':o.name,'vertices':len(o.data.vertices),'triangles':sum(len(p.vertices)-2 for p in o.data.polygons)} for o in export_objects],'rig':None,'animation':None,'unity_verified':False,'limitations':['Статичная проверка головы/верхнего тела, не готовая замена игрового персонажа','Нет rig/анимаций/LOD/полного wardrobe QA','Cornea — тонкая Fresnel/tear-film аппроксимация без объёмной рефракции; Standard binding требует Unity проверки','Core одежда/волосы CC0 переиспользованы с документированным происхождением; не собственная исходная сетка этих ассетов']}
(OUT/'author-build.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
views=[('portrait',(0.55,-3,1.70),(0,-.025,1.66),.43),('upperbody',(1.0,-4,1.75),(0,0,1.40),1.02),('profile',(3,0,1.70),(0,0,1.66),.43)]
for label,location,target,ortho in views:
    cam.location=location;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();camdata.ortho_scale=ortho
    scene.render.filepath=str(OUT/(label+'.png'))
    if label=='portrait':bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'REALISM-CHAR-001-source.blend'))
    bpy.ops.render.render(write_still=True)
print('REALISM_BUILD_COMPLETE',json.dumps({'height':1.8,'static_export':True,'views':[v[0] for v in views]}))
