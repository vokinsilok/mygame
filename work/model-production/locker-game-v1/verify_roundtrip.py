"""Проверка экспортного FBX в свежем процессе, включая геометрию и явное PBR-восстановление."""
import bpy, json, math, time, hashlib
from pathlib import Path
from collections import defaultdict
from mathutils import Vector
from mathutils.kdtree import KDTree
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-game-v1')
S=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/PersonalLocker_game_v1.blend'))
sc=bpy.context.scene; sc.render.threads_mode='FIXED'; sc.render.threads=3; sc.cycles.samples=32; sc.cycles.seed=0
binding=json.loads((P/'MATERIAL_BINDING.json').read_text()); counts=json.loads((P/'checks/BUILD_COUNTS.json').read_text())
expected={}; source_pivot=bpy.data.objects['Door_Pivot'].matrix_world.translation.copy()
def capture(o):
 me=o.data; me.calc_loop_triangles(); world=o.matrix_world; normal=world.to_3x3().inverted().transposed()
 corner=defaultdict(list); numeric=[]
 for loop in me.loops:
  pos=world@me.vertices[loop.vertex_index].co; uv=me.uv_layers.active.data[loop.index].uv; key=tuple(round(v,5) for v in (*pos,*uv)); n=(normal@me.corner_normals[loop.index].vector).normalized(); corner[key].append(n); numeric.append((pos.copy(),uv.copy(),n))
 return {'numeric':numeric,'positions':[world@v.co for v in me.vertices],'triangles':len(me.loop_triangles),'corner':corner,'materials':[m.name for m in me.materials],'bounds':[[min((world@v.co)[i] for v in me.vertices),max((world@v.co)[i] for v in me.vertices)] for i in range(3)]}
for name in binding['meshes']: expected[name]=capture(bpy.data.objects[name])
for o in list(bpy.data.objects):
 if o.type in {'MESH','EMPTY'} and o.name!='Studio_floor': bpy.data.objects.remove(o,do_unlink=True)
for m in list(bpy.data.materials):
 if m.name in binding['materials']: bpy.data.materials.remove(m)
bpy.ops.import_scene.fbx(filepath=str(P/'export/PersonalLocker_game_v1.fbx'),use_custom_normals=True)
assert len([o for o in bpy.data.objects if o.type=='MESH' and o.name!='Studio_floor'])==6
actual_pivot=bpy.data.objects['Door_Pivot']; bpy.context.view_layer.update()
assert (actual_pivot.matrix_world.translation-source_pivot).length<1e-6
results={}
for name,expect in expected.items():
 ob=bpy.data.objects[name]; actual=capture(ob); assert actual['triangles']==expect['triangles'],name
 assert actual['materials']==expect['materials'],(name,actual['materials'],expect['materials'])
 tree=KDTree(len(expect['positions']))
 for i,pos in enumerate(expect['positions']): tree.insert(pos,i)
 tree.balance(); maxerror=max(tree.find(pos)[2] for pos in actual['positions']); assert maxerror<1e-5,(name,maxerror)
 # Числовой поиск углов вместо округлённого hash: FBX меняет младшие float-разряды.
 ct=KDTree(len(expect['numeric']))
 for i,(pos,uv,n) in enumerate(expect['numeric']): ct.insert(pos,i)
 ct.balance(); missing=0; normal_min=1.0; max_uv_error=0.0
 for pos,uv,n in actual['numeric']:
  candidates=[expect['numeric'][i] for _,i,_ in ct.find_range(pos,1e-5)]
  candidates=[c for c in candidates if (c[1]-uv).length<1e-5]
  if not candidates: missing+=1; continue
  best=max(candidates,key=lambda c:n.dot(c[2])); normal_min=min(normal_min,n.dot(best[2])); max_uv_error=max(max_uv_error,(best[1]-uv).length)
 assert missing==0,(name,'UV/position corners exceed 1e-5 tolerance',missing)
 assert normal_min>.999,(name,'normal mismatch',normal_min)
 assert ob.parent and ob.parent.name==('Door_Pivot' if 'Door' in name else 'PersonalLocker_Game_v1')
 results[name]={'triangles':actual['triangles'],'materialSlots':len(actual['materials']),'maxWorldVertexErrorM':maxerror,'uvPositionCornerMisses':missing,'maxUVError':max_uv_error,'minimumNormalDot':normal_min,'boundsBlenderMeters':actual['bounds'],'parent':ob.parent.name}
raw_materials={}
for name in binding['materials']:
 m=bpy.data.materials.get(name); raw_materials[name]={'found':m is not None,'imageNodes':[n.image.name for n in m.node_tree.nodes if n.type=='TEX_IMAGE' and n.image] if m and m.use_nodes else []}
# FBX не гарантирует shader-граф. Восстановление осуществляется исключительно по публичной таблице и PNG.
for name,spec in binding['materials'].items():
 m=bpy.data.materials.get(name); m.use_nodes=True; nt=m.node_tree; nt.nodes.clear(); out=nt.nodes.new('ShaderNodeOutputMaterial'); bs=nt.nodes.new('ShaderNodeBsdfPrincipled'); nt.links.new(bs.outputs[0],out.inputs['Surface']); bs.inputs['Base Color'].default_value=spec['baseColorLinear']; bs.inputs['Metallic'].default_value=spec['metallic']; bs.inputs['Roughness'].default_value=spec['roughness']
 for key,info in spec['textures'].items():
  path=P/info['file']; image=bpy.data.images.load(str(path),check_existing=True); image.colorspace_settings.name=info['colorSpace']; t=nt.nodes.new('ShaderNodeTexImage'); t.image=image; t.extension='REPEAT'
  socket={'baseColor':'Base Color','metallic':'Metallic','roughness':'Roughness','normal':'Normal'}[key]
  if key=='normal': n=nt.nodes.new('ShaderNodeNormalMap'); n.inputs['Strength'].default_value=info['normalStrength']; nt.links.new(t.outputs['Color'],n.inputs['Color']); nt.links.new(n.outputs[0],bs.inputs[socket])
  else: nt.links.new(t.outputs[0],bs.inputs[socket])
for name in binding['meshes']:
 o=bpy.data.objects[name]; o.hide_render=not name.endswith('LOD0')
# Шарнир проверяется независимым геометрическим ожиданием: левый край неподвижен, правая кромка идёт вперёд.
closed=bpy.data.objects['Locker_Door_LOD0'].matrix_world.copy(); pivotpos=actual_pivot.matrix_world.translation.copy(); localpoint=closed.inverted()@Vector((.277,-.286,1)); actual_pivot.rotation_euler.z=math.radians(-105); bpy.context.view_layer.update(); opened=bpy.data.objects['Locker_Door_LOD0'].matrix_world@localpoint
assert abs((opened-pivotpos).length-(Vector((.277,-.286,1))-pivotpos).length)<1e-5
assert opened.y < -.8 and -.46 < opened.x < -.39, list(opened)
opening={'closedLatchPoint':[.277,-.286,1],'openLatchPoint':list(opened),'angleDegrees':-105,'axis':'Blender Z','pivotMeters':list(pivotpos)}
# Импорт отдельного файла коллизий; его render-видимость выключается явно.
actual_pivot.rotation_euler.z=0; bpy.context.view_layer.update()
bpy.ops.import_scene.fbx(filepath=str(P/'export/PersonalLocker_collision_v1.fbx'),use_custom_normals=True)
colliders=[o for o in bpy.data.objects if o.name.startswith('COL_')]; assert len(colliders)==13
cdefs=json.loads((P/'COLLISION_PROPOSALS.json').read_text())
for spec in cdefs['volumes']:
 o=bpy.data.objects[spec['name']]; assert (o.matrix_world.translation-Vector(spec['center'])).length<1e-5
 assert max(abs(o.dimensions[i]-spec['size'][i]) for i in range(3))<1e-5
 assert len(o.data.polygons)==6
 o.hide_render=True
# Проверка свободной центральной полости и устойчивого расстояния двери при открывании.
probe=Vector((0,0,1.1))
for o in colliders:
 local=o.matrix_world.inverted()@probe; mins=[min(v.co[i] for v in o.data.vertices) for i in range(3)]; maxs=[max(v.co[i] for v in o.data.vertices) for i in range(3)]; assert not all(mins[i]<=local[i]<=maxs[i] for i in range(3)),o.name
cp=bpy.data.objects['Collision_Door_Pivot']; cp.rotation_euler.z=math.radians(-105); actual_pivot.rotation_euler.z=math.radians(-105); bpy.context.view_layer.update(); assert (cp.matrix_world.translation-actual_pivot.matrix_world.translation).length<1e-5
cp.rotation_euler.z=0; actual_pivot.rotation_euler.z=0; bpy.context.view_layer.update()
assert all(hashlib.sha256((P/'textures'/f.name).read_bytes()).hexdigest()==hashlib.sha256(f.read_bytes()).hexdigest() for f in (S/'textures').glob('Paint_v2*'))
report={'status':'passed','tool':'Blender 4.5.15 fresh FBX import','renderFbxMeshes':results,'pivotOpening':opening,'collisionBoxes':13,'collisionCavityProbe':'passed','texturesByteIdenticalToApproved':True,'rawFbxMaterialImport':raw_materials,'previewMaterials':'Rebuilt from MATERIAL_BINDING.json and external PNG; raw FBX shader was not assumed correct','unity':'not-verified','physicsSweptCollision':'not-verified','independentReview':'pending'}
(P/'checks/ROUNDTRIP.json').write_text(json.dumps(report,indent=2))
cam=sc.camera
for shot,angle in [('fbx_lod0_closed',0),('fbx_lod0_open',-105)]:
 actual_pivot.rotation_euler.z=math.radians(angle); cp.rotation_euler.z=math.radians(angle); cam.data.type='ORTHO'; cam.data.ortho_scale=2.52 if angle==0 else 2.75; cam.location=(2.7,-4.3,2.55); cam.rotation_euler=(Vector((0,0,.94))-cam.location).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=str(P/'captures'/f'{shot}.png'); bpy.ops.render.render(write_still=True)
print('ROUNDTRIP_COMPLETE')
