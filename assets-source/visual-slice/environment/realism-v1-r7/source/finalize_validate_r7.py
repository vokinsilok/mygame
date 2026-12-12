"""Техническая коррекция r7 после двух художественных проходов.

Убирает схлопнувшиеся грани фаски накладки и нулевые UV торцов.
Новый экспорт и все proof PNG повторяются по исправленной геометрии.
"""
import bpy,bmesh,math,json,shutil
from pathlib import Path
from mathutils import Vector
BASE=Path('/Users/vokinsilok/DevGame');ROOT=BASE/'assets-source/visual-slice/environment/realism-v1-r7';OUT=BASE/'work/visual-slice-environment/realism-v1-r7'
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'source/ENV-FACADE-007_r7.blend'))
S=bpy.context.scene;F=[o for o in S.objects if o.type=='MESH'];REG=json.loads((ROOT/'materials-r7.json').read_text());used=sorted(REG);path=ROOT/'export/r7/Facade_Window_3m_r7.obj'
hist=OUT/'history-attempt2-validation';hist.mkdir(exist_ok=True)
for name in ['export-validation-r7.json']:
 if (ROOT/'evidence'/name).exists():shutil.copy2(ROOT/'evidence'/name,hist/name)
if not (hist/'ENV-FACADE-007_r7_before-technical-fix.blend').exists():shutil.copy2(ROOT/'source/ENV-FACADE-007_r7.blend',hist/'ENV-FACADE-007_r7_before-technical-fix.blend')
changes=[]
for o in F:
 if o.name=='LatchBackplate_r7':
  bm=bmesh.new();bm.from_mesh(o.data);before=(len(bm.verts),len(bm.faces));bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=1e-7);bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=1e-8);bm.to_mesh(o.data);bm.free();o.data.update();changes.append({'object':o.name,'before_vertices_faces':before,'after_vertices_faces':[len(o.data.vertices),len(o.data.polygons)],'reason':'Схлопнутая фаска тонкой накладки; удалены совпадающие вершины/нулевые грани без изменения силуэта.'})
 me=o.data;uv=me.uv_layers.active;fixed=0
 for p in me.polygons:
  ids=list(p.loop_indices);values=[uv.data[i].uv.copy() for i in ids]
  area=sum(abs((values[j].x-values[0].x)*(values[j+1].y-values[0].y)-(values[j].y-values[0].y)*(values[j+1].x-values[0].x)) for j in range(1,len(values)-1))
  dets=[abs((values[j].x-values[0].x)*(values[j+1].y-values[0].y)-(values[j].y-values[0].y)*(values[j+1].x-values[0].x)) for j in range(1,len(values)-1)]
  if min(dets,default=0)>1e-13:continue
  points=[o.matrix_world@me.vertices[me.loops[i].vertex_index].co for i in ids];norm=(o.matrix_world.to_3x3().inverted().transposed()@p.normal);dominant=max(range(3),key=lambda i:abs(norm[i]));axes=[i for i in range(3) if i!=dominant]
  for li,v in zip(ids,points):uv.data[li].uv=(v[axes[0]],v[axes[1]])
  fixed+=1
 if fixed:changes.append({'object':o.name,'planar_endcap_uv_faces':fixed})
bpy.ops.object.select_all(action='DESELECT')
for o in F:o.select_set(True)
bpy.context.view_layer.objects.active=F[0]
bpy.ops.wm.obj_export(filepath=str(path),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
lines=[]
for line in path.read_text().splitlines():
 if line.startswith('vn '):
  n=list(map(float,line.split()[1:]));length=math.sqrt(sum(v*v for v in n));line='vn '+' '.join(f'{v/length:.8f}' for v in n)
 lines.append(line)
path.write_text('\n'.join(lines)+'\n')
(ROOT/'evidence/technical-corrections-r7.json').write_text(json.dumps({'changes':changes,'normal_serialization':'Нормали OBJ нормализованы после штатного округления exporter и записаны с8знаками.','reason':'Техническое исправление после двух художественных проходов; PNG пересчитаны по final OBJ.'},ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/ENV-FACADE-007_r7.blend'),relative_remap=False)
# Повторяется штатный reimport proof, без исполнения заново авторской генерации.
recipe=(BASE/'tools/v01/environment-facade-r7/build_facade_r7.py').read_text();tail=recipe.split('# Полностью новая сцена импорта:',1)[1];exec('# Полностью новая сцена импорта:'+tail)
