import bpy,json,pathlib,math,numpy as np
from mathutils import Vector
base=pathlib.Path(__file__).resolve().parents[1];(base/'exports').mkdir(exist_ok=True)
# Read only author geometry, then remove all unrelated objects from the derivative.
a=bpy.data.objects['fir_sapling_medium_a_LOD1']; b=bpy.data.objects['fir_sapling_medium_a_LOD2']
source=[(a.data.copy(),'Tree_LOD0','fir_sapling_medium_a_LOD1'),(b.data.copy(),'Tree_LOD1','fir_sapling_medium_a_LOD2')]
for o in list(bpy.data.objects):bpy.data.objects.remove(o,do_unlink=True)
for c in list(bpy.data.collections):bpy.data.collections.remove(c)
collection=bpy.data.collections.new('TreePrefab');bpy.context.scene.collection.children.link(collection)
for old in list(bpy.data.materials):bpy.data.materials.remove(old)
# Derivative uses plain UV0 with author per-material scale baked in; no custom attributes are required.
def material(name,tag,cutout):
 m=bpy.data.materials.new(name);m.use_nodes=True;nt=m.node_tree;nt.nodes.clear()
 out=nt.nodes.new('ShaderNodeOutputMaterial');out.location=(600,0)
 bs=nt.nodes.new('ShaderNodeBsdfPrincipled');bs.location=(280,0);nt.links.new(bs.outputs['BSDF'],out.inputs['Surface'])
 bs.inputs['Metallic'].default_value=0;bs.inputs['IOR'].default_value=1.45
 bs.inputs['Specular IOR Level'].default_value=.18
 for suffix,srgb in [('BaseColor',True),('Normal',False),('MetallicSmoothness',False)]:
  n=nt.nodes.new('ShaderNodeTexImage');n.image=bpy.data.images.load(str(base/'textures'/(tag+'_'+suffix+'_2K.png')),check_existing=True);n.image.colorspace_settings.name='sRGB' if srgb else 'Non-Color';n.location=(-600,250-220*['BaseColor','Normal','MetallicSmoothness'].index(suffix));n.label=suffix
  if suffix=='BaseColor':
   nt.links.new(n.outputs['Color'],bs.inputs['Base Color'])
   if cutout:
    cutoff=nt.nodes.new('ShaderNodeMath');cutoff.operation='GREATER_THAN';cutoff.inputs[1].default_value=.38
    nt.links.new(n.outputs['Alpha'],cutoff.inputs[0]);nt.links.new(cutoff.outputs[0],bs.inputs['Alpha'])
  elif suffix=='Normal':
   normal=nt.nodes.new('ShaderNodeNormalMap');normal.inputs['Strength'].default_value=1;nt.links.new(n.outputs['Color'],normal.inputs['Color']);nt.links.new(normal.outputs['Normal'],bs.inputs['Normal'])
  else:
   inv=nt.nodes.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;nt.links.new(n.outputs['Alpha'],inv.inputs[1]);nt.links.new(inv.outputs[0],bs.inputs['Roughness'])
 if cutout:m.surface_render_method='DITHERED'
 m.use_backface_culling=False
 return m
bark=material('TreeV3_Bark','FirBark',False);foliage=material('TreeV3_Foliage','FirFoliage',True)
root=bpy.data.objects.new('TreePrefab',None);collection.objects.link(root)
root['source']='Poly Haven fir_sapling_medium_a';root['license']='CC0-1.0';root['heightMeters']=8.861017
shift=.08824774622917175
meshes=[];stats=[]
for src,name,source_name in source:
 positions=[(float(v.co.x),float(v.co.y),float(v.co.z)+shift) for v in src.vertices]
 attr=src.attributes['UVMap'];faces=[];uvs=[];mi=[];backfaces=0
 for p in src.polygons:
  indices=list(p.vertices);vals=[]
  sx,sy=(1.2,.1) if p.material_index==0 else ((.8,.8) if p.material_index==2 else (1,1))
  for li in p.loop_indices:
   v=attr.data[li].vector;vals.append((float(v.x)*sx,float(v.y)*sy))
  faces.append(indices);uvs.append(vals);mi.append(1 if p.material_index==1 else 0)
  if p.material_index==1:
   # Real back faces allow standard Unity Cutout without modifying its shader/culling.
   start=len(positions);positions.extend(positions[i] for i in reversed(indices))
   faces.append(list(range(start,start+len(indices))));uvs.append(list(reversed(vals)));mi.append(1);backfaces+=1
 mesh=bpy.data.meshes.new(name+'_Mesh');mesh.from_pydata(positions,[],faces);mesh.update()
 mesh.materials.append(bark);mesh.materials.append(foliage)
 layer=mesh.uv_layers.new(name='UVMap');flat=[]
 for vals in uvs:
  for v in vals:flat.extend(v)
 layer.data.foreach_set('uv',flat)
 for poly,matid in zip(mesh.polygons,mi):poly.material_index=matid;poly.use_smooth=matid==0
 mesh.calc_loop_triangles()
 ob=bpy.data.objects.new(name,mesh);collection.objects.link(ob);ob.parent=root;ob.hide_render=name!='Tree_LOD0';ob.hide_set(name!='Tree_LOD0');ob['authorLOD']=source_name;ob['foliageBackfaces']='explicit reverse winding, own vertices/normals'
 meshes.append(ob);stats.append(dict(name=name,source=source_name,vertices=len(mesh.vertices),polygons=len(mesh.polygons),triangles=len(mesh.loop_triangles),leafBackfacesAdded=backfaces,uv0=True))
 for tmp in [src]:bpy.data.meshes.remove(tmp)
# FBX only contains the reusable tree; no preview stage.
scene=bpy.context.scene;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
for ob in meshes:ob.hide_set(False);ob.hide_render=False
for o in bpy.context.selected_objects:o.select_set(False)
for o in [root]+meshes:o.select_set(True)
bpy.context.view_layer.objects.active=meshes[0]
meshes[1].select_set(False)
bpy.ops.export_scene.fbx(filepath=str(base/'exports/TreePrefab.fbx'),use_selection=True,object_types={'MESH','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',bake_space_transform=False,use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=True,path_mode='RELATIVE',embed_textures=False,add_leaf_bones=False,bake_anim=False)
# Optional LOD is exported separately; main FBX never renders two LODs at once.
meshes[0].select_set(False)
meshes[1].select_set(True)
bpy.ops.export_scene.fbx(filepath=str(base/'exports/TreePrefab_LOD1.fbx'),use_selection=True,object_types={'MESH','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',bake_space_transform=False,use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=True,path_mode='RELATIVE',embed_textures=False,add_leaf_bones=False,bake_anim=False)
for ob in meshes:ob.hide_render=ob.name!='Tree_LOD0';ob.hide_set(ob.name!='Tree_LOD0')
# Clean saved source remains editable, focused on one tree.
for image in bpy.data.images:
 if image.source=='FILE' and image.filepath:
  path=pathlib.Path(bpy.path.abspath(image.filepath))
  if path.is_file(): image.filepath='//'+str(path.relative_to(base)) if path.is_relative_to(base) else image.filepath
bpy.ops.wm.save_as_mainfile(filepath=str(base/'editable.blend'),relative_remap=False)
# Preview scene is only in memory; this render is explicitly not a Unity gameplay check.
preview=bpy.data.collections.new('PreviewOnly');scene.collection.children.link(preview)
def preview_object(o):
 for c in list(o.users_collection):c.objects.unlink(o)
 preview.objects.link(o)
# Broad matte ground for scale/contact shadow.
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.002));ground=bpy.context.object;ground.name='Preview_Ground';preview_object(ground)
gm=bpy.data.materials.new('Preview_MatteGround');gm.diffuse_color=(.115,.135,.10,1);gm.use_nodes=True;gbs=next(n for n in gm.node_tree.nodes if n.type=='BSDF_PRINCIPLED');gbs.inputs['Base Color'].default_value=(.115,.135,.10,1);gbs.inputs['Roughness'].default_value=.92;ground.data.materials.append(gm)
world=bpy.data.worlds.new('Preview_Daylight');world.use_nodes=True;next(n for n in world.node_tree.nodes if n.type=='BACKGROUND').inputs['Color'].default_value=(.65,.77,1,1);next(n for n in world.node_tree.nodes if n.type=='BACKGROUND').inputs['Strength'].default_value=.45;scene.world=world
bpy.ops.object.light_add(type='SUN',location=(5,-6,12));sun=bpy.context.object;sun.name='Preview_Sun';preview_object(sun);sun.data.energy=3;sun.data.angle=math.radians(1.2);sun.rotation_euler=(math.radians(24),math.radians(-25),math.radians(-28))
bpy.ops.object.camera_add(location=(10,-16,7));camera=bpy.context.object;camera.name='Preview_Camera';preview_object(camera);camera.rotation_euler=(Vector((0,0,4.4))-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.type='ORTHO';camera.data.ortho_scale=10.5;scene.camera=camera
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=48;scene.cycles.use_denoising=True;scene.render.resolution_x=1250;scene.render.resolution_y=1450;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG';scene.render.filepath=str(base/'production.png');scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.render.film_transparent=False
metadata=dict(schemaVersion=1,prefabName='TreePrefab',sourceAsset='fir_sapling_medium',sourceVariant='a',heightMeters=8.861017,widthMeters=5.062529,depthMeters=5.321973,units='meters',rootAtGround=True,unityAxes=dict(up='+Y',forward='+Z'),exportAxes=dict(up='Y',forward='-Z'),fbx='exports/TreePrefab.fbx',optionalLodFbx='exports/TreePrefab_LOD1.fbx',materials='MATERIALS.json',lods=[dict(**stats[0],fbx='exports/TreePrefab.fbx',screenRelativeTransitionHeight=.20),dict(**stats[1],fbx='exports/TreePrefab_LOD1.fbx',screenRelativeTransitionHeight=.025)],collider=dict(type='Capsule',direction=1,center=[0,2.55,0],radius=.18,height=5.1,isTrigger=False,notes='Trunk only; crown is visual. Collider extends from ground to 5.1m.'),foliage=dict(alphaCutoff=.38,explicitBackfaces=True,materialCull='Back',shadowCasting='On'),preview=dict(file='production.png',engine='Blender Cycles CPU',status='source visual inspection only; Unity runtime unverified'))
(base/'TREE_PREFAB.json').write_text(json.dumps(metadata,indent=2)+'\n')
print('TREE_READY',json.dumps(stats),flush=True)
bpy.ops.render.render(write_still=True)
print('PRODUCTION_PNG_SAVED',flush=True)
