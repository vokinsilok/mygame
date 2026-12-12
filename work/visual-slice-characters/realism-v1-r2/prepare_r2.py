"""Адресная r2: прямой eye alpha, экспортные defaults и локальный CC0 short04."""
import bpy,json,shutil,hashlib,sys
import numpy as np
from pathlib import Path
from bl_ext.user_default.mpfb.services.humanservice import HumanService
ROOT=Path.cwd();OLD=ROOT/'assets-source/visual-slice/characters/realism-v1';OUT=ROOT/'assets-source/visual-slice/characters/realism-v1-r2';DATA=ROOT/'work/tools/human-realism/data';WORK=ROOT/'work/visual-slice-characters/realism-v1-r2'
shutil.copytree(OLD/'textures',OUT/'textures',dirs_exist_ok=True)
style=sys.argv[sys.argv.index('--')+1] if '--' in sys.argv else 'short04'
bpy.ops.wm.open_mainfile(filepath=str(OLD/'REALISM-CHAR-001-source.blend'),load_ui=False,use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4;scene.cycles.device='CPU'
# Ни один образ r1 не сохраняется обратно; все изображения и имена версии перенаправлены.
for image in bpy.data.images:
 if image.filepath:
  path=Path(bpy.path.abspath(image.filepath))
  if path.is_file() and path.suffix.lower() in ['.png','.jpg','.jpeg']:
   dest=OUT/'textures'/path.name
   if not dest.exists():shutil.copyfile(path,dest)
   image.filepath=str(dest)
for collection in list(bpy.data.collections):
 if collection.name=='EXPORT_STATIC':
  for ob in list(collection.objects):bpy.data.objects.remove(ob,do_unlink=True)
  bpy.data.collections.remove(collection)
human=bpy.data.objects['RealismMale_Source']
oldhair=bpy.data.objects.get('RealismMale_Source.short01')
if oldhair:bpy.data.objects.remove(oldhair,do_unlink=True)
hair=HumanService.add_mhclo_asset(str(DATA/f'hair/{style}/{style}.mhclo'),human,asset_type='Hair',subdiv_levels=0,material_type='MAKESKIN',set_up_rigging=False)
# Ограниченная авторская посадка короткого crop по настоящей поверхности головы.
crop='--crop' in sys.argv
if crop:
    from mathutils.bvhtree import BVHTree
    bpy.context.view_layer.update();tree=BVHTree.FromObject(human,bpy.context.evaluated_depsgraph_get())
    offset=.0025/bpy.data.objects['REALISM_CHAR_001_Root'].scale.x
    for vertex in hair.data.vertices:
        hit=tree.find_nearest(vertex.co)
        if hit and hit[0] is not None:vertex.co=hit[0]+hit[1]*offset
    hair.data.update()
# Цвет/alpha исходного CC0 hair атласа сохраняются; умеренный нейтральный brown tint.
texture=next(n.image for m in hair.data.materials for n in m.node_tree.nodes if n.type=='TEX_IMAGE' and n.image)
w,h=texture.size;pixels=np.array(texture.pixels[:],dtype=np.float32).reshape(h,w,4);pixels[:,:,:3]*=np.array([.45,.37,.31],dtype=np.float32)
tex=bpy.data.images.new('DevGame_'+style+'_brown_albedo',width=w,height=h,alpha=True);tex.pixels.foreach_set(pixels.ravel());tex.filepath_raw=str(OUT/'textures'/(tex.name+'.png'));tex.file_format='PNG';tex.save()
def principled(name,albedo=None,roughness=.7,alpha_from_texture=False,alpha=1):
 mat=bpy.data.materials.get(name) or bpy.data.materials.new(name);mat.use_nodes=True;nt=mat.node_tree;nt.nodes.clear();p=nt.nodes.new('ShaderNodeBsdfPrincipled');out=nt.nodes.new('ShaderNodeOutputMaterial');nt.links.new(p.outputs['BSDF'],out.inputs['Surface']);p.inputs['Roughness'].default_value=roughness;p.inputs['Alpha'].default_value=alpha;p.inputs['Specular IOR Level'].default_value=.2
 mat.diffuse_color=(1,1,1,alpha);mat.use_backface_culling=False;mat.surface_render_method='DITHERED'
 if albedo:
  t=nt.nodes.new('ShaderNodeTexImage');t.image=albedo;nt.links.new(t.outputs['Color'],p.inputs['Base Color'])
  if alpha_from_texture:nt.links.new(t.outputs['Alpha'],p.inputs['Alpha'])
 return mat
hairmat=principled('RealismMale_Source.'+style,tex,.84,True);hair.data.materials.clear();hair.data.materials.append(hairmat)
# Авторитетная коррекция: RGB и A из одного brown_eye, без Opaque-подмены.
eyes=bpy.data.objects['RealismMale_Source.high-poly'];eyeimg=bpy.data.images.load(str(OUT/'textures/brown_eye.png'),check_existing=True);eyeimg.colorspace_settings.name='sRGB'
eyemat=principled('RealismMale_Source.high-poly',eyeimg,.22,True);eyes.data.materials.clear();eyes.data.materials.append(eyemat)
cornea=bpy.data.objects['RealismMale_Cornea'];cm=principled('DevGame_Cornea_TearFilm_Approx',None,.035,False,.025);cp=next(n for n in cm.node_tree.nodes if n.type=='BSDF_PRINCIPLED');cp.inputs['Base Color'].default_value=(1,1,1,1);cp.inputs['Specular IOR Level'].default_value=.025;cornea.data.materials.clear();cornea.data.materials.append(cm)
# Те же исходная анатомия/одежда/рост и export subdivision r1.
char_objects=[human,eyes,bpy.data.objects['RealismMale_Source.eyebrow009'],hair,bpy.data.objects['RealismMale_Source.male_casualsuit05'],cornea]
bpy.context.view_layer.update();collection=bpy.data.collections.new('EXPORT_STATIC');scene.collection.children.link(collection);exports=[];dg=bpy.context.evaluated_depsgraph_get()
for ob in char_objects:
 ev=ob.evaluated_get(dg);me=bpy.data.meshes.new_from_object(ev,depsgraph=dg,preserve_all_data_layers=True)
 for v in me.vertices:v.co=ob.matrix_world@v.co
 baked=bpy.data.objects.new(ob.name+'_Export',me);collection.objects.link(baked);baked.hide_render=True;exports.append(baked)
bpy.ops.object.select_all(action='DESELECT')
for ob in exports:ob.select_set(True)
bpy.context.view_layer.objects.active=exports[0]
fbx=OUT/('REALISM-CHAR-001-r2-'+style+'.fbx');bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,path_mode='RELATIVE')
for ob in exports:ob.hide_set(True)
for im in bpy.data.images:
 if im.filepath and Path(bpy.path.abspath(im.filepath)).is_file():im.pack()
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/('REALISM-CHAR-001-r2-'+style+'-source.blend')))
report={'crop_to_scalp_mm':2.5 if crop else None,'hair':style,'hair_source':f'hair/{style}/{style}.mhclo','hair_vertices':len(hair.data.vertices),'hair_triangles':sum(len(p.vertices)-2 for p in hair.data.polygons),'eye_alpha_from_texture':True,'cornea_alpha':.025,'threads':4,'source':str(OUT/('REALISM-CHAR-001-r2-'+style+'-source.blend')),'fbx':str(fbx)}
(WORK/('prepare-'+style+'.json')).write_text(json.dumps(report,ensure_ascii=False,indent=2));print('R2_PREPARED',json.dumps(report))
