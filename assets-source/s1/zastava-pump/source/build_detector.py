"""Оригинальный ручной детектор S1, без внешних моделей. Метры.
Blender +Z вверх; лицевая панель +Y. Unity +Y вверх; панель -Z к игроку.
"""
import bpy,json
from pathlib import Path
from mathutils import Vector
SRC=Path(__file__).resolve().parent
ROOT=SRC.parents[3];OUT=ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Content/Models'
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.context.scene.unit_settings.system='METRIC'
mats={}
for n,c in [('Metal',(.20,.25,.22,1)),('Rust',(.36,.16,.075,1)),('Ivory',(.7,.66,.48,1)),('Glow',(.15,.75,.8,1))]:
 m=bpy.data.materials.new(n);m.diffuse_color=c;mats[n]=m
parts=[]
def finish(o,name,mat):o.name=name;o.data.materials.append(mats[mat]);parts.append(o);return o
def box(name,p,s,mat='Metal',bevel=.003):
 bpy.ops.mesh.primitive_cube_add(size=1,location=p);o=bpy.context.object;o.scale=s
 bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 if bevel:
  mod=o.modifiers.new('Кромки','BEVEL');mod.width=bevel;mod.segments=2;bpy.ops.object.modifier_apply(modifier=mod.name)
 return finish(o,name,mat)
def tube(name,a,b,r,mat='Metal',r2=None):
 a,b=Vector(a),Vector(b);v=b-a
 bpy.ops.mesh.primitive_cone_add(vertices=12,radius1=r,radius2=r if r2 is None else r2,depth=v.length,location=(a+b)/2)
 o=bpy.context.object;o.rotation_euler=v.to_track_quat('Z','Y').to_euler();return finish(o,name,mat)
box('Корпус', (0,0,.11),(.126,.055,.208),'Metal',.009)
box('Задняя батарейная крышка',(0,-.030,.09),(.105,.012,.14),'Rust',.004)
box('Окантовка прибора',(0,.031,.152),(.104,.010,.092),'Ivory',.004)
box('Стекло шкалы',(0,.038,.164),(.084,.006,.057),'Metal',.002)
# Three real geometric battery segments, readable from the first-person panel.
for x in [-.025,0,.025]:box('Сегмент батареи',(x,.043,.166),(.018,.003,.015),'Glow',.001)
box('Батарея контакт',(.040,.043,.166),(.005,.003,.007),'Ivory',.0005)
for z in [.10,.091,.082]:box('Прорезь динамика',(0,.033,z),(.065,.007,.003),'Rust',.001)
tube('Кнопка',(.032,.025,.05),(.032,.042,.05),.010,'Rust')
for x in [-.051,.051]:
 for z in [.025,.198]:tube('Винт',(x,.026,z),(x,.030,z),.003,'Ivory')
tube('Основание антенны',(-.038,0,.205),(-.038,0,.238),.009,'Rust')
tube('Антенна',(-.038,0,.237),(-.055,0,.382),.004,'Metal',.0023)
tube('Колпачок антенны',(-.055,0,.38),(-.056,0,.392),.004,'Ivory')
box('Упор ладони',(0,0,.007),(.14,.067,.014),'Rust',.003)
bpy.ops.object.select_all(action='DESELECT')
for o in parts:o.select_set(True)
bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join();obj=bpy.context.object;obj.name='Detector'
bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
bpy.context.scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
bpy.ops.wm.obj_export(filepath=str(OUT/'Detector_LOD0.obj'),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,export_triangulated_mesh=True)
bpy.context.preferences.filepaths.save_version=0;bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'Detector.blend'))
p=OUT.parent/'geometry-manifest.json';data=json.loads(p.read_text());data['assets']=[a for a in data['assets'] if a['id']!='Detector'];data['assets'].append({'id':'Detector','triangles_lod0':sum(len(p.vertices)-2 for p in obj.data.polygons),'lod_note':'single first-person mesh; no distance culling','bounds_unity_metres':[[v[0],v[2],-v[1]] for v in obj.bound_box]});p.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
print('DETECTOR_EXPORTED')
