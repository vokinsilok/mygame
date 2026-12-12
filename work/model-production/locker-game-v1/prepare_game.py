"""Отдельная игровая производная принятого sample-v2; исходник не изменяется."""
import bpy, json, math, time, shutil, hashlib
from pathlib import Path
from mathutils import Vector, Matrix
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-game-v1')
S=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
T=time.time()
assert hashlib.sha256((S/'MANIFEST_v2.json').read_bytes()).hexdigest()=='1627e21893b7dc8cba1b50a2a0540a09522ee54e66bf314b43d4417ac998813a'
bpy.ops.wm.open_mainfile(filepath=str(S/'source/PersonalLocker_v2.blend'))
sc=bpy.context.scene; sc.render.threads_mode='FIXED'; sc.render.threads=3
sc.cycles.samples=32; sc.cycles.seed=0
# Карты копируются побайтно; UV и оттенки принятого образца остаются прежними.
for src in (S/'textures').glob('Paint_v2_*.png'): shutil.copy2(src,P/'textures'/src.name)
for im in bpy.data.images:
 if im.name.startswith('Paint_v2_'):
  im.filepath=str(P/'textures'/Path(im.filepath).name); im.reload()
original=[o for o in bpy.data.objects if o.type=='MESH' and o.name!='Studio_floor' and not o.name.startswith('COL_')]
oldpivot=bpy.data.objects['Door_Pivot']; oldpivot.name='EDIT_Door_Pivot'; oldpivot.rotation_euler=(0,0,0)
edit=bpy.data.collections.new('EDITABLE_ApprovedParts'); sc.collection.children.link(edit)
for o in original+[oldpivot]:
 for c in list(o.users_collection): c.objects.unlink(o)
 edit.objects.link(o)
for o in list(bpy.data.objects):
 if o.name.startswith('COL_'): bpy.data.objects.remove(o,do_unlink=True)
root=bpy.data.objects.new('PersonalLocker_Game_v1',None); sc.collection.objects.link(root)
pivot=bpy.data.objects.new('Door_Pivot',None); sc.collection.objects.link(pivot); pivot.location=(-.278,-.286,1); pivot.parent=root; pivot.empty_display_size=.15
# Храним редактируемую сборку; экспортные LOD состоят ровно из двух render mesh.
levels=[]; stats=[]; groups={}; meshes=[]
def deselect(): bpy.ops.object.select_all(action='DESELECT')
def group_mesh(parts,level,door,collection):
 clones=[]
 for src in parts:
  if level>=1 and (src.name.startswith('Paint_scuff') or src.name.startswith('Rivet')): continue
  if level>=2 and src.name.startswith('Shelf_bracket'): continue
  ob=src.copy(); ob.data=src.data.copy(); collection.objects.link(ob); ob.parent=None; ob.matrix_world=src.matrix_world.copy()
  for m in list(ob.modifiers):
   if m.type=='BEVEL':
    if level==1: m.segments=1
    elif level>=2: ob.modifiers.remove(m)
  deselect(); ob.select_set(True); bpy.context.view_layer.objects.active=ob
  bpy.ops.object.convert(target='MESH'); clones.append(bpy.context.object)
 deselect()
 for ob in clones: ob.select_set(True)
 bpy.context.view_layer.objects.active=clones[0]; bpy.ops.object.join(); out=bpy.context.object
 out.name=('Locker_Door_' if door else 'Locker_Body_')+f'LOD{level}'
 # Нулевая локальная матрица render mesh, вершины в пространстве корпуса либо петли.
 world=out.matrix_world.copy(); origin=pivot.matrix_world.copy() if door else root.matrix_world.copy()
 out.data.transform(origin.inverted()@world); out.matrix_world=origin; out.parent=pivot if door else root; out.matrix_parent_inverse=Matrix.Identity(4); out.matrix_basis=Matrix.Identity(4)
 # Триангуляция до экспорта даёт воспроизводимые индексы и normals на обратном импорте.
 deselect(); out.select_set(True); bpy.context.view_layer.objects.active=out
 tr=out.modifiers.new('Export_Triangulation','TRIANGULATE'); tr.keep_custom_normals=True; bpy.ops.object.modifier_apply(modifier=tr.name)
 out.data.calc_loop_triangles()
 assert len(out.data.uv_layers)>0
 return out
bpy.context.view_layer.update()
for level in range(3):
 col=bpy.data.collections.new(f'RENDER_LOD{level}'); sc.collection.children.link(col); levels.append(col)
 for door in [False,True]:
  parts=[o for o in original if (o.parent==oldpivot)==door]
  ob=group_mesh(parts,level,door,col); meshes.append(ob)
  stats.append({'name':ob.name,'lod':level,'parent':ob.parent.name,'vertices':len(ob.data.vertices),'triangles':len(ob.data.loop_triangles),'material_slots':len(ob.data.materials),'materials':[m.name for m in ob.data.materials],'uv_layers':[x.name for x in ob.data.uv_layers]})
# Простые отдельные box volumes; полость шкафа не заполняется общей коробкой.
collision=bpy.data.collections.new('COLLISION_Proposals'); sc.collection.children.link(collision)
colliders=[]
collider_root=bpy.data.objects.new('PersonalLocker_Collision_v1',None); collision.objects.link(collider_root)
cp=bpy.data.objects.new('Collision_Door_Pivot',None); collision.objects.link(cp); cp.location=pivot.location.copy(); cp.parent=collider_root
specs=[('Back',(0,.267,1),(.6,.012,1.70),False),('Left',(-.299,0,1),(.012,.54,1.70),False),('Right',(.299,0,1),(.012,.54,1.70),False),('Bottom',(0,0,.151),(.60,.54,.012),False),('Top',(0,0,1.849),(.60,.54,.012),False)]
for i,z in enumerate([.36,.85,1.35]): specs.append((f'Shelf{i}',(0,.008,z),(.555,.465,.012),False))
for i,(x,y) in enumerate([(-.26,-.22),(-.26,.22),(.26,-.22),(.26,.22)]): specs.append((f'Foot{i}',(x,y,.078),(.056,.066,.156),False))
specs.append(('Door',(0,-.279,1),(.554,.027,1.61),True))
for name,loc,dim,door in specs:
 bpy.ops.mesh.primitive_cube_add(size=1,location=loc); ob=bpy.context.object; ob.name='COL_'+name; ob.dimensions=dim; bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 for c in list(ob.users_collection): c.objects.unlink(ob)
 collision.objects.link(ob); world=ob.matrix_world.copy(); ob.parent=cp if door else collider_root; ob.matrix_world=world; ob.display_type='WIRE'; colliders.append(ob)
# Экспорт render и physics-предложений отдельными FBX, без студии и editable-копии.
def export_fbx(path,objects):
 deselect()
 for o in objects: o.hide_set(False); o.select_set(True)
 bpy.context.view_layer.objects.active=objects[0]
 bpy.ops.export_scene.fbx(filepath=str(path),use_selection=True,object_types={'EMPTY','MESH'},use_mesh_modifiers=True,mesh_smooth_type='OFF',use_tspace=True,add_leaf_bones=False,bake_anim=False,global_scale=1.0,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',path_mode='RELATIVE',embed_textures=False,use_custom_props=True)
export_fbx(P/'export/PersonalLocker_game_v1.fbx',[root,pivot]+meshes)
export_fbx(P/'export/PersonalLocker_collision_v1.fbx',[collider_root,cp]+colliders)
# Фиксируем все параметры материалов и назначение каждому LOD.
materials={}
for ob in meshes:
 for m in ob.data.materials:
  if m.name in materials: continue
  bs=m.node_tree.nodes.get('Principled BSDF'); item={'baseColorLinear':list(bs.inputs['Base Color'].default_value),'metallic':bs.inputs['Metallic'].default_value,'roughness':bs.inputs['Roughness'].default_value,'opaque':True,'textures':{}}
  for key,socket in [('baseColor','Base Color'),('metallic','Metallic'),('roughness','Roughness'),('normal','Normal')]:
   if not bs.inputs[socket].is_linked: continue
   node=bs.inputs[socket].links[0].from_node
   strength=None
   if node.type=='NORMAL_MAP': strength=node.inputs['Strength'].default_value; node=node.inputs['Color'].links[0].from_node
   if node.type=='TEX_IMAGE': item['textures'][key]={'file':'textures/'+Path(node.image.filepath).name,'colorSpace':node.image.colorspace_settings.name,'uv':'UVMap','wrap':'REPEAT','normalConvention':'OpenGL +Y' if key=='normal' else None,'normalStrength':strength}
  materials[m.name]=item
binding={'asset':'PersonalLocker_Game_v1','sourceApproval':'sample-v2','materials':materials,'meshes':{o.name:[m.name for m in o.data.materials] for o in meshes},'axes':{'Blender':'X right, -Y front, Z up','FBX':'-Z forward, Y up, meters'},'unityNote':'Воссоздать материалы по этой таблице. Не полагаться на FBX для переноса PBR. Roughness инвертировать для smoothness; normal import проверить.'}
(P/'MATERIAL_BINDING.json').write_text(json.dumps(binding,ensure_ascii=False,indent=2))
(P/'COLLISION_PROPOSALS.json').write_text(json.dumps({'unit':'meter','blenderAxes':'X right -Y front Z up','doorPivot':list(pivot.location),'volumes':[{'name':'COL_'+name,'center':loc,'size':dim,'movingWithDoor':door} for name,loc,dim,door in specs],'status':'proposal-not-unity-verified'},indent=2))
(P/'checks/BUILD_COUNTS.json').write_text(json.dumps({'meshes':stats,'lodTotals':{f'LOD{i}':{'meshes':2,'triangles':sum(s['triangles'] for s in stats if s['lod']==i),'materialDrawsUpperBound':sum(s['material_slots'] for s in stats if s['lod']==i)} for i in range(3)},'colliderBoxes':len(colliders),'buildSeconds':time.time()-T},indent=2))
# Сохраняем редактируемую сцену отдельно, показываем только LOD0.
def visibility(level):
 for o in original: o.hide_render=True; o.hide_set(True)
 oldpivot.hide_set(True)
 for c in levels:
  for o in c.objects: o.hide_render=(c!=levels[level]); o.hide_set(c!=levels[level])
 for o in collision.objects: o.hide_render=True; o.hide_set(True)
visibility(0); deselect()
for im in bpy.data.images:
 if im.name.startswith('Paint_v2_'): im.pack()
bpy.ops.wm.save_as_mainfile(filepath=str(P/'source/PersonalLocker_game_v1.blend'))
# Неподвижный стенд, как у принятого sample; затем камеры на реальных дистанциях.
cam=sc.camera
def aim(target): cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler()
for shot,level,angle in [('lod0_closed',0,0),('lod0_open',0,-105)]:
 visibility(level); pivot.rotation_euler.z=math.radians(angle); cam.location=(2.7,-4.3,2.55); cam.data.type='ORTHO'; cam.data.ortho_scale=2.52 if angle==0 else 2.75; aim((0,0,.94)); sc.render.filepath=str(P/'captures'/f'{shot}.png'); bpy.ops.render.render(write_still=True)
pivot.rotation_euler.z=0; cam.data.type='PERSP'; cam.data.lens=50; cam.data.sensor_width=36
for level,distance in [(0,3),(1,8),(2,20)]:
 visibility(level); target=Vector((0,0,.94)); direction=Vector((2.7,-4.3,1.61)).normalized(); cam.location=target+direction*distance; aim(target); sc.render.filepath=str(P/'captures'/f'lod{level}_distance_{distance}m.png'); bpy.ops.render.render(write_still=True)
 # На той же дистанции рендер LOD0 — контроль потерь у LOD1/2.
 if level>0:
  visibility(0); sc.render.filepath=str(P/'captures'/f'lod0_reference_at_{distance}m.png'); bpy.ops.render.render(write_still=True)
print('GAME_PREP_COMPLETE',json.dumps({'seconds':time.time()-T,'lods':stats}))
