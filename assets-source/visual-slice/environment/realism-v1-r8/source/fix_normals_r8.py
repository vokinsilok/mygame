"""ENV-FACADE-NORMALS-009: только winding/normals10замкнутых деталей.

Форма/координаты/UV/materials остаются r7. Canonical OBJ патч сохраняет
каждую исходную тройку corner и её UV, включая диагонали триангуляции.
"""
import bpy,math,json,hashlib,shutil
from pathlib import Path
from mathutils import Vector
BASE=Path('/Users/vokinsilok/DevGame');OLD=BASE/'assets-source/visual-slice/environment/realism-v1-r7';ROOT=BASE/'assets-source/visual-slice/environment/realism-v1-r8';OUT=BASE/'work/visual-slice-environment/realism-v1-r8'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def target(n):return n.startswith(('Casing_ProfileVertical_r7','Putty_BevelVertical_r7'))
# Готовый пакет неизменяем: повторный запуск требует нового назначения/версии.
if (ROOT/'source/ENV-FACADE-009_r8.blend').exists():
 raise RuntimeError('R8_OUTPUT_EXISTS: существующий editable source не перезаписывается')
for directory in ['source','export/r8','evidence','previews']:
 (ROOT/directory).mkdir(parents=True,exist_ok=True)
OUT.mkdir(parents=True,exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(OLD/'source/ENV-FACADE-007_r7.blend'));S=bpy.context.scene
originals=[o for o in S.objects if o.type=='MESH'];selected=[o for o in originals if target(o.name)];assert len(originals)==118 and len(selected)==10

def snapshot(o):
 me=o.data;me.update();return {'vertices':[list(v.co) for v in me.vertices],'matrix':[list(row) for row in o.matrix_world],'faces':[[me.loops[i].vertex_index for i in p.loop_indices] for p in me.polygons],'uv':[[list(layer.data[i].uv) for i in range(len(me.loops))] for layer in me.uv_layers],'slots':[s.material.name if s.material else None for s in o.material_slots],'face_slots':[p.material_index for p in me.polygons],'corner_normals':[list(n.vector) for n in me.corner_normals]}
before={o.name:snapshot(o) for o in originals};operations=[]
# Blender кодирует custom split normals с конечной точностью. Для editable
# источника допускается 0.001 по длине вектора (<0.058°); canonical OBJ точен.
normal_tolerance=0.001
for o in selected:
 me=o.data;me.update();normals=[n.vector.copy() for n in me.corner_normals];corners=[]
 for p in me.polygons:
  corners.append({me.loops[i].vertex_index:([layer.data[i].uv.copy() for layer in me.uv_layers],normals[i]) for i in p.loop_indices})
 for p in me.polygons:p.flip()
 me.update()
 fixednorm=[];normal_errors=[]
 for p,old in zip(me.polygons,corners):
  for li in p.loop_indices:
   values,norm=old[me.loops[li].vertex_index]
   for layer,value in zip(me.uv_layers,values):layer.data[li].uv=value
   fixednorm.append(-norm)
 me.normals_split_custom_set(fixednorm);me.update();after=snapshot(o);assert before[o.name]['vertices']==after['vertices'];assert before[o.name]['matrix']==after['matrix'];assert before[o.name]['slots']==after['slots'];assert before[o.name]['face_slots']==after['face_slots']
 for pi,p in enumerate(me.polygons):
  old=corners[pi]
  for li in p.loop_indices:
   vals,n=old[me.loops[li].vertex_index]
   for layer,value in zip(me.uv_layers,vals):assert (layer.data[li].uv-value).length<1e-8
   normal_errors.append((me.corner_normals[li].vector+n).length)
   assert normal_errors[-1]<normal_tolerance,(o.name,pi,li,normal_errors[-1])
 operations.append({'object':o.name,'polygons_flipped':len(me.polygons),'vertices_unchanged':True,'corner_uv_unchanged':True,'normals_negated_within_vector_tolerance':normal_tolerance,'normal_vector_max_error':max(normal_errors)})
for o in originals:
 if not target(o.name):assert before[o.name]==snapshot(o),o.name
(ROOT/'evidence/editable-source-diff-r8.json').write_text(json.dumps({'status':'passed','target_parts':operations,'untouched_parts':108,'untouched_source_mesh_geometry_uv_slots_normals':'exact','source_blend_r7_sha256':sha(OLD/'source/ENV-FACADE-007_r7.blend')},ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/ENV-FACADE-009_r8.blend'),relative_remap=False)
# Штатный native export сохранён как дополнительное доказательство producer.
bpy.ops.object.select_all(action='DESELECT')
for o in originals:o.select_set(True)
bpy.context.view_layer.objects.active=originals[0]
bpy.ops.wm.obj_export(filepath=str(OUT/'native-export-r8.obj'),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
# Canonical экспорт сохраняет r7 tessellation/indices и каждый UV-corner точно.
oldobj=OLD/'export/r7/Facade_Window_3m_r7.obj';lines=oldobj.read_text().splitlines();name='';affected=set();other=set()
for line in lines:
 if line.startswith('o '):name=line[2:]
 if line.startswith('f '):
  for c in line.split()[1:]:(affected if target(name) else other).add(int(c.split('/')[2]))
assert not affected.intersection(other)
new=[];ni=0;name='';facecount=0
for line in lines:
 if line.startswith('mtllib '):line='mtllib Facade_Window_3m_r8.mtl'
 elif line.startswith('o '):name=line[2:]
 elif line.startswith('vn '):
  ni+=1
  if ni in affected:line='vn '+' '.join(f'{-float(v):.8f}' for v in line.split()[1:])
 elif line.startswith('f ') and target(name):
  a,b,c=line.split()[1:];line='f '+a+' '+c+' '+b;facecount+=1
 new.append(line)
path=ROOT/'export/r8/Facade_Window_3m_r8.obj';path.write_text('\n'.join(new)+'\n')
mtl=(OLD/'export/r7/Facade_Window_3m_r7.mtl').read_text().replace('../../textures/','../../../realism-v1-r7/textures/');path.with_suffix('.mtl').write_text(mtl)
registry=json.loads((OLD/'materials-r7.json').read_text())
for rec in registry.values():
 for c,p in rec.get('maps',{}).items():
  if p.startswith('textures/'):rec['maps'][c]='../realism-v1-r7/'+p
(ROOT/'materials-r8.json').write_text(json.dumps(registry,ensure_ascii=False,indent=2)+'\n')
# Новая сцена: штатный импорт исправленного active OBJ и явный неизменный PBR binding.
world=S.world;camera=S.camera;lights=[o.copy() for o in S.objects if o.type=='LIGHT'];materials={n:bpy.data.materials[n] for n in registry}
S=bpy.data.scenes.new('R8_ActualOBJ_Reimport');bpy.context.window.scene=S;S.world=world
for o in lights:S.collection.objects.link(o)
cam=camera.copy();cam.data=camera.data.copy();S.collection.objects.link(cam);S.camera=cam
beforeobjs=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(path),forward_axis='NEGATIVE_Z',up_axis='Y');added=[o for o in bpy.data.objects if o not in beforeobjs];missing=[]
for o in added:
 for slot in o.material_slots:
  key=slot.material.name.split('.')[0] if slot.material else ''
  if key in materials:slot.material=materials[key]
  else:missing.append(key)
assert len(added)==118 and not missing
S.render.engine='CYCLES';S.cycles.samples=24;S.cycles.use_denoising=True;S.render.threads_mode='FIXED';S.render.threads=4;S.render.resolution_x=1500;S.render.resolution_y=1400;S.render.resolution_percentage=100;S.render.film_transparent=True;S.render.image_settings.file_format='PNG';S.render.image_settings.color_mode='RGBA';S.view_settings.view_transform='AgX';S.view_settings.look='AgX - Medium High Contrast';S.view_settings.exposure=0;cam.data.dof.use_dof=False
views=[('front',(0,-3.75,1.89),(0,.10,1.64),57),('three-quarter',(-2.15,-3.65,2.12),(0,.10,1.68),58)]
for n,pos,aim,lens in views:
 cam.location=pos;cam.rotation_euler=(Vector(aim)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=lens;S.render.filepath=str(ROOT/'previews'/('ENV-FACADE-009_r8_'+n+'.png'));bpy.ops.render.render(write_still=True)
(ROOT/'evidence/blender-reimport-r8.json').write_text(json.dumps({'status':'passed','blender':bpy.app.version_string,'fresh_scene':S.name,'actual_obj':str(path.relative_to(ROOT)),'obj_sha256':sha(path),'parts':len(added),'triangles':sum(len(o.data.polygons) for o in added),'missing_material_bindings':missing,'target_triangles_flipped':facecount,'same_PBR_world_as_r7':True,'camera_parameters_explicit_in_script':True,'views':[v[0] for v in views],'Unity':'not-verified'},ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'ENV-FACADE-009_r8_REIMPORT.blend'),relative_remap=False)
print('ENV_FACADE_R8_COMPLETE',flush=True)
