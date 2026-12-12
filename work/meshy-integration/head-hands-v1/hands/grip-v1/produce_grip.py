"""Один последовательный Blender 4.5 batch: baked Right grip/3LOD/2 обзора.
Рабочая область записи только grip-v1; исходный .blend/экспорты не меняются.
"""
import bpy,bmesh,sys,json,math,hashlib,shutil,array,importlib.util
from pathlib import Path
from mathutils import Vector,Matrix
sys.dont_write_bytecode=True
OUT=Path(__file__).resolve().parent;BASE=OUT.parent
sys.path.insert(0,str(OUT));import grip_deform as g
INPUT=BASE/'FPHands_Production.blend'

def sha(path):
 h=hashlib.sha256()
 with path.open('rb') as f:
  for block in iter(lambda:f.read(1048576),b''):h.update(block)
 return h.hexdigest()
def log(s):print('GRIP: '+s,flush=True)
def canonical(v):return (v[0],v[2],-v[1])
def blender(v):return (v[0],-v[2],v[1])
def select(objs):
 bpy.ops.object.select_all(action='DESELECT')
 for o in objs:o.hide_set(False);o.select_set(True)
 if objs:bpy.context.view_layer.objects.active=objs[0]
def stats(ob):
 bm=bmesh.new();bm.from_mesh(ob.data);vs=[canonical(v.co) for v in ob.data.vertices];ob.data.calc_loop_triangles()
 out={'vertices':len(vs),'triangles':len(ob.data.loop_triangles),'boundaryEdges':sum(e.is_boundary for e in bm.edges),'nonManifoldEdges':sum(not e.is_manifold for e in bm.edges),'bounds':[[f(p[k] for p in vs) for k in range(3)] for f in [min,max]]};bm.free();return out
def normals(ob):
 select([ob])
 if ob.data.has_custom_normals:bpy.ops.mesh.customdata_custom_splitnormals_clear()
 for p in ob.data.polygons:p.use_smooth=True
 ob.data.update()
def contact(ob,clearance):
 affected=0;maximum=0
 for v in ob.data.vertices:
  p=canonical(v.co);q,d=g.contact_surface(p,clearance)
  if d>.00005:affected+=1;maximum=max(maximum,d);v.co=blender(q)
 ob.data.update();return {'affectedVertices':affected,'maximumDisplacementMetres':maximum,'clearanceMetres':clearance}
def penetration(ob):
 values=[]
 for v in ob.data.vertices:
  p=canonical(v.co)
  if g.CENTER[0]-.07<p[0]<g.CENTER[0]+.07:values.append(max(0,g.CYLINDER_RADIUS-math.hypot(p[1]-g.CENTER[1],p[2]-g.CENTER[2])))
 return {'insideCylinderVertices':sum(d>.00001 for d in values),'maximumVertexPenetrationMetres':max(values,default=0)}
def look(cam,center,offset):
 c=Vector(blender(center));cam.location=c+Vector(blender(offset));f=(c-cam.location).normalized();r=f.cross(Vector(blender((0,0,1)))).normalized();up=r.cross(f).normalized();cam.rotation_euler=Matrix((r,up,-f)).transposed().to_euler()

def main():
 OUT.mkdir(exist_ok=True);(OUT/'exports').mkdir(exist_ok=True);(OUT/'renders').mkdir(exist_ok=True);(OUT/'textures').mkdir(exist_ok=True)
 old_sha=sha(INPUT);old_manifest_sha=sha(BASE/'manifest.json');old_export_sha=sha(BASE/'exports/FP_RightHand_3LOD.fbx')
 log('Чтение готового Right source; старые файлы immutable')
 bpy.ops.wm.open_mainfile(filepath=str(INPUT));high=bpy.data.objects['RightArm_SOURCE'];high.hide_set(False);high.hide_render=False
 config=json.loads((OUT/'pose_parameters.json').read_text())
 original=[canonical(v.co) for v in high.data.vertices]
 posed=[g.deform_point(p,config) for p in original]
 unchanged_wrist=max((g.length(g.sub(a,b)) for a,b in zip(original,posed) if a[2]<.025 and a[1]<.04),default=0)
 for v,p in zip(high.data.vertices,posed):v.co=blender(p)
 high.name='Right_Grip_SOURCE';high.data.name='Right_Grip_SOURCE';high['pose']='Baked C grip; palm +Y; no mirror';high['anatomical_side']='Right'
 for ob in list(bpy.context.scene.objects):
  if ob!=high:bpy.data.objects.remove(ob,do_unlink=True)
 # Перенос только производных текстур внутрь нового пакета.
 mat=high.data.materials[0];mat.name='FPHands_Grip_MeshyPremium_PBR'
 for node in mat.node_tree.nodes:
  if node.type=='TEX_IMAGE' and node.image:
   name={'BaseColor':'FPHands_BaseColor.png','Normal':'FPHands_Normal.png','Roughness':'FPHands_Roughness.png','Metallic':'FPHands_Metallic.png'}[node.name]
   dst=OUT/'textures'/name;shutil.copy2(BASE/'textures'/name,dst);node.image.filepath=str(dst)
 bpy.data.orphans_purge(do_recursive=True)
 contact_high=contact(high,.0009);normals(high);high_stats=stats(high);high.hide_render=True;high.hide_set(True)
 lods=[];entries={}
 for lod,target in enumerate([24000,10000,4000]):
  log('LOD'+str(lod));ob=high.copy();ob.data=high.data.copy();bpy.context.collection.objects.link(ob);ob.name=f'Right_Grip_LOD{lod}';ob.data.name=ob.name;ob.hide_set(False);ob.hide_render=False;select([ob]);ob.data.calc_loop_triangles();count=len(ob.data.loop_triangles)
  dec=ob.modifiers.new('Grip reduction','DECIMATE');dec.ratio=(target-150)/count;dec.use_collapse_triangulate=True;bpy.ops.object.modifier_apply(modifier=dec.name)
  contact_stats=contact(ob,[.0009,.0012,.0018][lod]);normals(ob);entries[str(lod)]=stats(ob);entries[str(lod)]['contactCorrection']=contact_stats;entries[str(lod)]['cylinderVertexCheck']=penetration(ob);lods.append(ob);ob.hide_render=True;ob.hide_set(True)
 anchors=[]
 for name,p in [('Right_Grip_Wrist',(0,0,0)),('Right_Grip_Center',g.CENTER),('Right_Grip_Distal',(0,0,.05)),('Right_Grip_Palm',(0,.05,0))]:
  ob=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(ob);ob.location=blender(p);ob.empty_display_type='PLAIN_AXES';ob.empty_display_size=.015;anchors.append(ob)
 select(lods+anchors)
 fbx=OUT/'exports/FP_RightGrip_3LOD.fbx'
 bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'MESH','EMPTY'},use_mesh_modifiers=True,bake_space_transform=True,axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',mesh_smooth_type='FACE')
 for ob in lods+anchors:ob.hide_set(True);ob.hide_render=True
 # Цилиндр исключительно для просмотра; экспорт уже завершён и выбирал только три LOD/опоры.
 bpy.ops.mesh.primitive_cylinder_add(vertices=128,radius=g.CYLINDER_RADIUS,depth=.14,location=blender(g.CENTER),rotation=(0,math.pi/2,0));cyl=bpy.context.object;cyl.name='PREVIEW_ONLY_Cylinder_D65mm';cyl['excludeFromExport']=True
 cmat=bpy.data.materials.new('PREVIEW_ONLY_Cylinder');cmat.diffuse_color=(.12,.22,.26,1);cmat.use_nodes=True;bs=cmat.node_tree.nodes.get('Principled BSDF');bs.inputs['Base Color'].default_value=(.12,.22,.26,1);bs.inputs['Roughness'].default_value=.6;cyl.data.materials.append(cmat)
 for p in cyl.data.polygons:p.use_smooth=True
 sc=bpy.context.scene;sc.render.engine='CYCLES';sc.render.threads_mode='FIXED';sc.render.threads=2;sc.cycles.samples=32;sc.cycles.use_denoising=True;sc.render.resolution_x=1200;sc.render.resolution_y=1200;sc.render.resolution_percentage=100;sc.render.image_settings.file_format='PNG';sc.view_settings.view_transform='AgX';sc.view_settings.exposure=-1.5
 sc.world.use_nodes=True;sc.world.node_tree.nodes['Background'].inputs[0].default_value=(.13,.16,.20,1);sc.world.node_tree.nodes['Background'].inputs[1].default_value=.5
 for name,pos,power,size in [('Key',(.35,.6,.4),45,.55),('Fill',(-.4,.35,.2),25,.4),('Rim',(.2,-.45,.3),35,.4)]:
  ld=bpy.data.lights.new(name,'AREA');lo=bpy.data.objects.new(name,ld);bpy.context.collection.objects.link(lo);lo.location=blender(pos);ld.energy=power;ld.shape='DISK';ld.size=size;lo.rotation_euler=(Vector(blender((-.025,.04,.07)))-lo.location).to_track_quat('-Z','Y').to_euler()
 cd=bpy.data.cameras.new('GripReviewCamera');cam=bpy.data.objects.new('GripReviewCamera',cd);bpy.context.collection.objects.link(cam);sc.camera=cam;cd.type='ORTHO';cd.ortho_scale=.275
 lods[0].hide_set(False);lods[0].hide_render=False
 views={}
 for name,offset in [('right_grip_palm',(0,.8,.144)),('right_grip_quarter',(.60,.8,.32))]:
  center=(-.025,.035,.065);look(cam,center,offset);views[name]={'canonicalCameraPosition':list(g.add(center,offset)),'canonicalTarget':list(center),'orthoScale':.275};sc.render.filepath=str(OUT/'renders'/f'{name}.png');log('Рендер '+name);bpy.ops.render.render(write_still=True)
 select([lods[0]])
 bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'RightGrip_Production.blend'))
 spec=importlib.util.spec_from_file_location('fbx_readback_grip',BASE/'inspect_fbx.py');reader=importlib.util.module_from_spec(spec);spec.loader.exec_module(reader);readback=reader.inspect(fbx)
 (OUT/'fbx_readback.json').write_text(json.dumps(readback,ensure_ascii=False,indent=2)+'\n')
 manifest={'asset':'Right baked C grip v1','state':'Произведено; ожидает адресного офлайн просмотра; Unity/игра не проверены','units':'metres','axes':{'palm':'+Y','dorsum':'-Y','distal':'+Z','wristOrigin':[0,0,0],'sourceHandedness':'Исходная RH canonical геометрия сохранена; дополнительных mirror/rename нет','unityImport':'Main сохраняет обычную FBX-конверсию RH→LH; этот пакет не компенсирует её вторым mirrorX'},'grip':{'center':g.CENTER,'cylinderAxis':'+X','cylinderDiameter':.065,'cylinderLength':.14,'previewCylinderExported':False,'sourceFingerGuides':g.FINGERS,'calibration':config,'thumbFlexDegrees':20,'sourceWristUnchangedMaxDelta':unchanged_wrist,'contactCorrectionHigh':contact_high},'source':{'blend':'../FPHands_Production.blend','blendSHA256':old_sha,'manifestSHA256':old_manifest_sha,'right3LodFBXSHA256':old_export_sha,'rawSHA256':json.loads((BASE/'manifest.json').read_text())['source']['sha256'],'immutable':True},'highGeometry':high_stats,'lods':entries,'fbx':{'path':'exports/FP_RightGrip_3LOD.fbx','meshNames':[ob.name for ob in lods],'bakeSpaceTransform':True,'scaleOptions':'FBX_SCALE_UNITS','unitScaleFactor':100,'previewExcluded':True,'readback':'fbx_readback.json'},'material':{'name':mat.name,'uv':'Сохранена исходная UV-развёртка; нормали пересчитаны после деформации, tangent normal texture сохранена','textures':{}},'semanticEvidence':{'path':'finger_surface_semantics.png','method':'Unlit albedo по raw UV четырёх пальцев с +Y/−Y: +Y подушечки/сгибательные складки; −Y dorsal/nail caps. Thumb opposition делает его ноготь видимым с +Y.','oldRightPalmCamera':[0,.8,.1241334]},'reviewViews':views,'license':json.loads((BASE/'manifest.json').read_text())['license'],'limitations':['Это одна baked-поза без runtime finger rig.','Контакт спроектирован под цилиндрØ65мм с осьюX; банку/бутылку/пакет нужно посадить по center/axis в Unity.','Два production кадра и vertex-cylinder inspection не доказывают отсутствие любых самопересечений во всех предметных позах.','Unity/игра/анимационные переходы не запускались.']}
 for p in sorted((OUT/'textures').glob('*')):manifest['material']['textures'][p.name]={'sha256':sha(p),'bytes':p.stat().st_size,'sameAsOpenPackage':sha(p)==sha(BASE/'textures'/p.name)}
 assert sha(INPUT)==old_sha and sha(BASE/'manifest.json')==old_manifest_sha and sha(BASE/'exports/FP_RightHand_3LOD.fbx')==old_export_sha,'Old package changed'
 assert len(readback['geometry'])==3 and all('Right_Grip_LOD' in geo['name'] for geo in readback['geometry']),'Preview cylinder leaked into FBX'
 manifest['files']=[{'path':str(p.relative_to(OUT)),'sha256':sha(p),'bytes':p.stat().st_size} for p in [fbx,OUT/'RightGrip_Production.blend']+sorted((OUT/'renders').glob('*.png'))]
 (OUT/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');log('Готово; Blender завершает процесс')
if __name__=='__main__':main()
