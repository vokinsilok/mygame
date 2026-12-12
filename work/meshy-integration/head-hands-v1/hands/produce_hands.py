"""DevGame FP-hands production. Blender 4.5, no network, immutable source.
Run from repository root:
work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --python work/meshy-integration/head-hands-v1/hands/produce_hands.py
Canonical/export frame: metres, +Y palm normal, +Z wrist->fingers; wrist origin.
"""
import bpy, bmesh, json, hashlib
from pathlib import Path
from mathutils import Vector, Matrix

OUT=Path(__file__).resolve().parent
ROOT=OUT.parents[3]
SOURCE=ROOT/'assets-source/meshy/fp_arms/v1'
RAW=SOURCE/'raw/fp_arms-original.glb'
LOD_TARGETS=(24000,10000,4000)
# Source GLB +Y-up landmarks; visual anatomy reviewed again after first render.
ANATOMY={
 'Left': {'sign':-1,'wrist':(-.774,-.090,.075),'finger_direction':(.28,.20,-.94),'palm_normal':(.98,0,.20),'review':'source raw anatomy'},
 'Right':{'sign': 1,'wrist':( .774,-.090,.075),'finger_direction':(-.28,.20,-.94),'palm_normal':(-.98,0,.20),'review':'source raw anatomy'},
}

def sha(p):
 h=hashlib.sha256()
 with open(p,'rb') as f:
  for q in iter(lambda:f.read(1024*1024),b''):h.update(q)
 return h.hexdigest()

def report(s):print('HANDS: '+s,flush=True)
def select_only(objs):
 bpy.ops.object.select_all(action='DESELECT')
 for o in objs:o.select_set(True)
 if objs:bpy.context.view_layer.objects.active=objs[0]
def to_blender(v):return Vector((v[0],-v[2],v[1]))
def to_canonical(v):return Vector((v.x,v.z,-v.y))
def bounds(obj):
 vs=[to_canonical(v.co) for v in obj.data.vertices]
 return [[min(v[k] for v in vs) for k in range(3)],[max(v[k] for v in vs) for k in range(3)]]
def triangles(obj):obj.data.calc_loop_triangles();return len(obj.data.loop_triangles)
def mesh_stats(obj):
 bm=bmesh.new();bm.from_mesh(obj.data)
 result={'vertices':len(bm.verts),'triangles':triangles(obj),'boundaryEdges':sum(e.is_boundary for e in bm.edges),'nonManifoldEdges':sum(not e.is_manifold for e in bm.edges),'bounds':bounds(obj)}
 bm.free();return result

def material():
 folder=OUT/'textures';folder.mkdir(exist_ok=True)
 mat=bpy.data.materials.new('FPHands_MeshyPremium_PBR');mat.use_nodes=True
 nodes=mat.node_tree.nodes;nodes.clear();links=mat.node_tree.links
 output=nodes.new('ShaderNodeOutputMaterial');output.location=(700,0)
 bs=nodes.new('ShaderNodeBsdfPrincipled');bs.location=(400,0);links.new(bs.outputs['BSDF'],output.inputs['Surface'])
 for label,filename,size,space in [('BaseColor','texture_0_base_color.png',4096,'sRGB'),('Normal','texture_0_normal.png',4096,'Non-Color'),('Roughness','texture_0_roughness.png',2048,'Non-Color'),('Metallic','texture_0_metallic.png',2048,'Non-Color')]:
  img=bpy.data.images.load(str(SOURCE/'previews'/filename),check_existing=False);img.colorspace_settings.name=space
  if img.size[0]!=size or img.size[1]!=size:img.scale(size,size)
  path=folder/('FPHands_'+label+'.png');img.filepath_raw=str(path);img.file_format='PNG';img.save()
  node=nodes.new('ShaderNodeTexImage');node.name=label;node.label=label;node.image=img;node.location=(-450,300-200*len([n for n in nodes if n.type=='TEX_IMAGE']))
  if label=='Normal':
   normal=nodes.new('ShaderNodeNormalMap');normal.location=(100,-180);links.new(node.outputs['Color'],normal.inputs['Color']);links.new(normal.outputs['Normal'],bs.inputs['Normal'])
  else:links.new(node.outputs['Color'],bs.inputs[{'BaseColor':'Base Color','Roughness':'Roughness','Metallic':'Metallic'}[label]])
 return mat

def split_and_normalize(source,side,mat):
 ob=source.copy();ob.data=source.data.copy();bpy.context.collection.objects.link(ob);ob.name=side+'Arm_SOURCE'
 # glTF import rotates +Y-up source to Blender +Z-up. Bake this before anatomical change.
 for v in ob.data.vertices:v.co=ob.matrix_world@v.co
 ob.matrix_world=Matrix.Identity(4)
 bm=bmesh.new();bm.from_mesh(ob.data)
 sign=ANATOMY[side]['sign']
 bmesh.ops.delete(bm,geom=[v for v in bm.verts if v.co.x*sign<0],context='VERTS')
 # Meshy exports UV-patch duplicate vertices; weld only coincident geometric seams.
 bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=0.000006)
 bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=0.0000001)
 bmesh.ops.delete(bm,geom=[e for e in bm.edges if e.is_wire],context='EDGES')
 bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_edges],context='VERTS')
 bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces))
 bm.to_mesh(ob.data);bm.free()
 a=ANATOMY[side];origin=Vector(a['wrist']);z=Vector(a['finger_direction']).normalized();y=Vector(a['palm_normal']);y=(y-z*y.dot(z)).normalized();x=y.cross(z).normalized();y=z.cross(x).normalized()
 # Uniform scale from the distal middle-fingertip cluster, not from bounding-box stretching.
 projected=[]
 for v in ob.data.vertices:
  p=to_canonical(v.co)-origin
  projected.append(Vector((p.dot(x),p.dot(y),p.dot(z))))
 zmax=max(v.z for v in projected)
 tip_vertices=[v for v in projected if v.z>zmax-.01]
 tip=sum(tip_vertices,Vector())/len(tip_vertices)
 scale=.216/tip.length
 for v,local in zip(ob.data.vertices,projected):v.co=to_blender(local*scale)
 ob.data.update();ob.data.materials.clear();ob.data.materials.append(mat)
 # Imported custom split normals refer to the original coordinate frame. Rebuild smooth normals after rotation.
 select_only([ob])
 report(f'{side}: original custom normals={ob.data.has_custom_normals}')
 if ob.data.has_custom_normals:bpy.ops.mesh.customdata_custom_splitnormals_clear()
 for p in ob.data.polygons:p.use_smooth=True
 ob['anatomical_side']=side;ob['units']='metres';ob['canonical_axes']='+Y palm normal; +Z wrist to fingers';ob['source_sha256']=sha(RAW)
 transform={'sourceWrist':list(origin),'sourceBasisColumns':{'x':list(x),'y':list(y),'z':list(z)},'uniformScale':scale,'sourceGLTFToCanonicalFormula':'pLocal=scale*[dot(pSource-wrist,x),dot(pSource-wrist,y),dot(pSource-wrist,z)]'}
 return ob,transform

def repair_left_source_atlas_patch(ob):
 # Small source albedo defect crosses an atlas seam; remap the tiny physical skin patch.
 # Original textures are unchanged. Continuous local projection avoids leaving a UV-seam fragment.
 if ob['anatomical_side']!='Left':return 0
 uv=ob.data.uv_layers.active.data;center=Vector((.0256,.0152,.1760));count=0
 for face in ob.data.polygons:
  co=sum((to_canonical(ob.data.vertices[i].co) for i in face.vertices),Vector())/len(face.vertices)
  if (co-center).length>.007:continue
  for idx,vertex_id in zip(face.loop_indices,face.vertices):
   p=to_canonical(ob.data.vertices[vertex_id].co)
   uv[idx].uv=(.496+(p.x-center.x)*.5,.457+(p.z-center.z)*.5)
  count+=1
 assert count<2000,'Unexpected patch size'
 ob.data.update();report(f'{ob.name}: local source skin patch remapped faces={count}');return count

def make_lod(high,side,lod,target):
 ob=high.copy();ob.data=high.data.copy();bpy.context.collection.objects.link(ob);ob.name=f'{side}_LOD{lod}';ob.data.name=ob.name
 ob.hide_render=False;ob.hide_set(False);select_only([ob]);n=triangles(ob)
 dec=ob.modifiers.new(f'Geometry reduction {target} triangles','DECIMATE');dec.decimate_type='COLLAPSE';dec.ratio=min(1,(target-150)/n);dec.use_collapse_triangulate=True
 bpy.ops.object.modifier_apply(modifier=dec.name)
 # Smooth vertex normals, UV coordinates retained on loops through collapse.
 for p in ob.data.polygons:p.use_smooth=True
 if triangles(ob)>target:
  dec=ob.modifiers.new('Triangle budget correction','DECIMATE');dec.ratio=(target-50)/triangles(ob);dec.use_collapse_triangulate=True;bpy.ops.object.modifier_apply(modifier=dec.name)
 return ob

def anchors(ob,side):
 b=bounds(ob);zmin,zmax=b[0][2],b[1][2]
 # Canonical geometry-derived points are positioning aids for the existing whole-arm motion.
 tip_vertices=[to_canonical(v.co) for v in ob.data.vertices if to_canonical(v.co).z>zmax-.002]
 tip=sum(tip_vertices,Vector())/len(tip_vertices)
 radial=.025 if side=='Left' else -.025
 values={'Wrist':(0,0,0),'PalmCenter':(radial,-.004,.055),'GripCenter':(radial,.065,.087),'MiddleTip':tuple(tip),'ForearmEnd':(0,0,zmin)}
 result=[]
 for label,p in values.items():
  e=bpy.data.objects.new(side+'_'+label,None);bpy.context.collection.objects.link(e);e.empty_display_type='PLAIN_AXES';e.empty_display_size=.018;e.parent=ob;e.location=to_blender(p);result.append(e)
 return result,values

def export_lod(ob,anchor_objs,side,lod):
 folder=OUT/'exports';folder.mkdir(exist_ok=True);select_only([ob]+anchor_objs);prefix=folder/f'FP_{side}Hand_LOD{lod}'
 bpy.ops.export_scene.fbx(filepath=str(prefix)+'.fbx',use_selection=True,object_types={'MESH','EMPTY'},use_mesh_modifiers=True,bake_space_transform=True,axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',mesh_smooth_type='FACE')
 bpy.ops.export_scene.gltf(filepath=str(prefix)+'.glb',export_format='GLB',use_selection=True,export_yup=True,export_apply=True,export_materials='EXPORT',export_image_format='AUTO')

def export_combined(side,lods):
 objects=[ob for s,lod,ob in lods if s==side]
 # One material, three explicitly named MeshFilters; all share the same wrist frame.
 extras=[o for o in bpy.context.scene.objects if o.type=='EMPTY' and o.parent in objects and o.parent.name==side+'_LOD0']
 selected=objects+extras
 states=[(o,o.hide_get(),o.hide_render) for o in selected]
 for o,_,_ in states:o.hide_set(False);o.hide_render=False
 select_only(selected)
 bpy.ops.export_scene.fbx(filepath=str(OUT/'exports'/f'FP_{side}Hand_3LOD.fbx'),use_selection=True,object_types={'MESH','EMPTY'},use_mesh_modifiers=True,bake_space_transform=True,axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',mesh_smooth_type='FACE')
 for o,hidden,render_hidden in states:o.hide_set(hidden);o.hide_render=render_hidden

def setup_render():
 sc=bpy.context.scene;sc.render.engine='CYCLES';sc.cycles.samples=32;sc.cycles.use_denoising=True;sc.render.resolution_x=1000;sc.render.resolution_y=1000;sc.render.resolution_percentage=100
 sc.render.image_settings.file_format='PNG';sc.world.color=(.13,.13,.13)
 sc.view_settings.view_transform='AgX';sc.view_settings.exposure=-1.5
 world=sc.world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.13,.16,.20,1);world.node_tree.nodes['Background'].inputs[1].default_value=.5
 for name,pos,power,size in [('Key',(.45,.6,.35),45,.55),('Fill',(-.35,.3,.1),20,.4),('Rim',(.1,-.45,.35),35,.4)]:
  ld=bpy.data.lights.new(name,'AREA');lo=bpy.data.objects.new(name,ld);bpy.context.collection.objects.link(lo);lo.location=to_blender(pos);ld.energy=power;ld.shape='DISK';ld.size=size;lo.rotation_euler=(-lo.location).to_track_quat('-Z','Y').to_euler()
 cd=bpy.data.cameras.new('ReviewCamera');cam=bpy.data.objects.new('ReviewCamera',cd);bpy.context.collection.objects.link(cam);sc.camera=cam;cd.type='ORTHO';cd.ortho_scale=.47;cd.lens=50
 return cam

def render_hand(ob,side,cam,prefix=None,views=None):
 folder=OUT/'renders';folder.mkdir(exist_ok=True)
 b=bounds(ob);center=Vector((0,0,(b[0][2]+b[1][2])*.5))
 for view,direction in (views or [('palm',(0,1,.12)),('back',(0,-1,.12)),('profile',(1,.12,.05))]):
  c=to_blender(center);cam.location=to_blender(center+Vector(direction)*.8)
  forward=(c-cam.location).normalized();up_reference=to_blender((0,0,1));right=forward.cross(up_reference).normalized();up=right.cross(forward).normalized()
  cam.rotation_euler=Matrix((right,up,-forward)).transposed().to_euler()
  bpy.context.scene.render.filepath=str(folder/f'{prefix or side.lower()}_{view}.png');bpy.ops.render.render(write_still=True)

def main():
 report('start: clear factory scene, import immutable source')
 bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
 bpy.context.scene.unit_settings.system='METRIC';bpy.context.scene.unit_settings.scale_length=1
 bpy.ops.import_scene.gltf(filepath=str(RAW));meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert len(meshes)==1
 raw=meshes[0];mat=material();all_lods=[];entries={}
 for side in ('Left','Right'):
  report('normalize '+side);high,transform=split_and_normalize(raw,side,mat);repaired=repair_left_source_atlas_patch(high);high_stats=mesh_stats(high);high.hide_render=True;high.hide_set(True)
  entry={'anatomicalSide':side,'sourceSkinUvFacesRepaired':repaired,'customNormals':'Rebuilt after anatomical rotation; source tangent-space normal texture retained','transform':transform,'sourceGeometry':high_stats,'lods':{}}
  for lod,target in enumerate(LOD_TARGETS):
   report(f'decimate {side} LOD{lod}');ob=make_lod(high,side,lod,target);repair_left_source_atlas_patch(ob);ao,av=anchors(ob,side)
   if lod==0:entry['anatomicalAnchors']=av
   export_lod(ob,ao,side,lod);entry['lods'][str(lod)]=mesh_stats(ob)
   for a in ao:a.hide_set(True)
   ob.hide_render=True;ob.hide_set(True);all_lods.append((side,lod,ob))
  entries[side]=entry
 raw.hide_render=True;raw.hide_set(True)
 for side in ('Left','Right'):export_combined(side,all_lods)
 cam=setup_render()
 for side,lod,ob in all_lods:
  if lod==0:
   ob.hide_render=False;ob.hide_set(False);report('render '+side);render_hand(ob,side,cam);ob.hide_render=True;ob.hide_set(True)
  else:
   bpy.context.scene.render.resolution_x=700;bpy.context.scene.render.resolution_y=700
   ob.hide_render=False;ob.hide_set(False);render_hand(ob,side,cam,prefix=f'{side.lower()}_lod{lod}',views=[('back',(0,-1,.12)),('profile',(1,.12,.05))]);ob.hide_render=True;ob.hide_set(True)
   bpy.context.scene.render.resolution_x=1000;bpy.context.scene.render.resolution_y=1000
 # Authoring file retains raw/highpoly/LODs; one hand visible to avoid coincident local frames.
 for side,lod,ob in all_lods:
  if lod==0 and side=='Left':ob.hide_render=False;ob.hide_set(False)
 bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'FPHands_Production.blend'))
 manifest={'asset':'S3 FP gloved hands','state':'exported; not Unity verified','units':'metres','canonicalAxes':{'up':'+Y','forward':'+Z wrist->palm->fingers','palmNormal':'+Y','origin':'wrist'},'blenderAxes':'X right, Y=-canonicalZ, Z=canonicalY; glTF export_yup converts back','fbxExportAxes':{'forward':'-Z','up':'Y','scale':1,'bakeSpaceTransform':True,'applyScaleOptions':'FBX_SCALE_UNITS','UnitScaleFactor':100},'source':{'path':str(RAW.relative_to(ROOT)),'sha256':sha(RAW),'unchanged':True,'rig':'none; source skins=0'},'hands':entries,'lodTargetsTriangles':LOD_TARGETS,'textures':{},'license':json.loads((SOURCE/'READY.json').read_text())['license'],'limitations':['No skeleton, finger skinning, or independent finger animation. Existing LeftArm/RightArm transforms animate the entire mesh.','Sleeve and glove remain one skin/material. No modular clothing separation.','Source partial grip is retained. GripCenter is a positioning aid; item contact and occlusion must be checked in Unity.','Anatomical landmarks are approximate production reference points, not motion capture.','LOD silhouette/PBR reviewed offline. Export is not Unity import or in-game verification.']}
 for p in sorted((OUT/'textures').glob('*')):manifest['textures'][p.name]={'bytes':p.stat().st_size,'sha256':sha(p),'dimensions':([4096,4096] if any(s in p.name for s in ['BaseColor','Normal']) else [2048,2048])}
 (OUT/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
 import runpy
 runpy.run_path(str(OUT/'render_patch_closeup.py'),run_name='__main__')
 runpy.run_path(str(OUT/'finalize_handoff.py'),run_name='__main__')
 report('done: '+str(OUT))
if __name__=='__main__':main()
