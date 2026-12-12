"""Собственная броня S2, без внешней геометрии. Не изменяет SurvivalWorkbench.blend/S1.
Blender Z-up, экспорт Unity Y-up, лицевая сторона -Z, метры, pivot нижний центр оболочки.
"""
import bpy, math, json
from pathlib import Path
SRC=Path(__file__).resolve().parent;ROOT=SRC.parents[3];OUT=ROOT/'apps/unity/DevGame/Assets/DevGame/S2/Content/Models'
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
bpy.context.scene.unit_settings.system='METRIC'
materials={}
for n,c in [('Olive',(.21,.26,.14,1)),('Cloth',(.69,.63,.45,1)),('Dark',(.065,.075,.065,1)),('Steel',(.27,.31,.32,1)),('Edge',(.54,.56,.48,1))]:
 m=bpy.data.materials.new(n);m.diffuse_color=c;materials[n]=m
parts=[];manifest=[]
def mesh(name,verts,faces,mat):
 data=bpy.data.meshes.new(name);data.from_pydata(verts,[],faces);data.materials.append(materials[mat]);data.update()
 o=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(o);parts.append(o);return o
def box(name,p,s,mat='Olive',bevel=.006):
 bpy.ops.mesh.primitive_cube_add(size=1,location=p);o=bpy.context.object;o.name=name;o.scale=s
 bpy.ops.object.transform_apply(location=False,rotation=False,scale=True);o.data.materials.append(materials[mat]);parts.append(o)
 if bevel:
  m=o.modifiers.new('Смягчённые края','BEVEL');m.width=bevel;m.segments=2;bpy.ops.object.modifier_apply(modifier=m.name)
 return o
def export(name):
 global parts
 bpy.ops.object.select_all(action='DESELECT')
 for o in parts:o.select_set(True)
 bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join();o=bpy.context.object;o.name=name
 bpy.ops.object.transform_apply(location=False,rotation=True,scale=True);bpy.context.scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
 levels=[]
 for lod in [0,1]:
  target=o
  if lod:
   target=o.copy();target.data=o.data.copy();bpy.context.collection.objects.link(target);o.select_set(False);target.select_set(True);bpy.context.view_layer.objects.active=target
   mod=target.modifiers.new('LOD','DECIMATE');mod.ratio=.48;bpy.ops.object.modifier_apply(modifier=mod.name)
  levels.append(sum(len(p.vertices)-2 for p in target.data.polygons))
  bpy.ops.wm.obj_export(filepath=str(OUT/f'{name}_LOD{lod}.obj'),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,export_triangulated_mesh=True)
  if lod:bpy.data.objects.remove(target,do_unlink=True)
 manifest.append({'id':name,'triangles_lod0_lod1':levels,'dimensions_unity_xyz_metres':[o.dimensions.x,o.dimensions.z,o.dimensions.y],'axes':'Y up, front -Z','pivot':'base shell centre','collision':'none: visual equipment only'})
 o.select_set(False);parts=[]
# carrier panels, side belt, neck gap and shoulder straps: open human torso cavity
box('Передняя бронепанель',(0,.105,.255),(.39,.045,.43),'Olive',.023)
box('Задняя бронепанель',(0,-.085,.255),(.40,.04,.43),'Olive',.02)
for x in [-.205,.205]:
 box('Боковой пояс',(x,0,.20),(.045,.19,.12),'Dark',.008)
 box('Плечевая стропа',(x*.73,0,.51),(.067,.205,.08),'Cloth',.008)
 box('Пряжка стропы',(x*.73,.116,.45),(.055,.018,.04),'Steel',.003)
for z in [.16,.22,.28,.34]:
 box('Ряд крепления',(0,.133,z),(.34,.012,.017),'Cloth',.002)
 for x in [-.12,-.04,.04,.12]:box('Шов стропы',(x,.141,z),(.005,.004,.018),'Dark',.0007)
for x in [-.105,0,.105]:
 box('Подсумок',(x,.157,.105),(.085,.065,.16),'Olive',.008)
 box('Клапан подсумка',(x,.193,.16),(.08,.012,.035),'Cloth',.003)
box('Верхняя маркировка',(0,.133,.425),(.12,.006,.035),'Dark',.002)
box('Ручка эвакуации',(0,-.112,.45),(.15,.02,.022),'Cloth',.006)
export('ArmorVest')
# double-wall helmet dome: open underside, rear coverage, short front brow, strap and side mounts
segments=32;rows=10;verts=[]
for inner in [False,True]:
 for row in range(rows+1):
  polar=.015+(1.48-.015)*row/rows
  for col in range(segments):
   a=col*2*math.pi/segments;r=.009 if inner else 0
   verts.append(((.134-r)*math.sin(polar)*math.cos(a),(.145-r)*math.sin(polar)*math.sin(a),.017+(.155-r)*math.cos(polar)))
faces=[];layer=(rows+1)*segments
for row in range(rows):
 for col in range(segments):
  a=row*segments+col;b=row*segments+(col+1)%segments;c=a+segments;d=b+segments
  faces.extend([(a,b,d,c),(layer+a,layer+c,layer+d,layer+b)])
for col in range(segments):
 a=rows*segments+col;b=rows*segments+(col+1)%segments;faces.append((a,layer+a,layer+b,b))
mesh('Каска оболочка',verts,faces,'Olive')
box('Лобовой козырёк',(0,.135,.045),(.21,.04,.018),'Dark',.008)
for x in [-.127,.127]:
 box('Боковое крепление',(x,0,.067),(.022,.09,.025),'Steel',.004)
 box('Ремень подбородка',(x*.76,.035,-.014),(.014,.018,.10),'Cloth',.004)
box('Подбородочная лента',(0,.035,-.066),(.196,.018,.016),'Cloth',.004)
box('Крепление фонаря',(0,.139,.095),(.043,.014,.035),'Edge',.003)
export('Helmet')
bpy.context.preferences.filepaths.save_version=0;bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'ArmorEquipment.blend'))
(OUT.parent/'equipment-geometry-manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print('S2_EQUIPMENT_EXPORTED',len(manifest))
