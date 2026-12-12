"""Оригинальный комплект S2. Blender 4.5, метры, Z вверх → Unity Y вверх.
Генератор создаёт только собственный SurvivalWorkbench.blend и S2 OBJ.
"""
import bpy, json, math
from pathlib import Path
from mathutils import Vector
SRC=Path(__file__).resolve().parent
ROOT=SRC.parents[3]; OUT=ROOT/'apps/unity/DevGame/Assets/DevGame/S2/Content/Models'
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
bpy.context.scene.unit_settings.system='METRIC'
colors={'Olive':(.21,.26,.14,1),'Steel':(.27,.31,.32,1),'Edge':(.54,.56,.48,1),'Cloth':(.69,.63,.45,1),'White':(.82,.81,.69,1),'Red':(.62,.11,.055,1),'Wood':(.28,.17,.085,1),'Dark':(.065,.075,.065,1),'Blue':(.14,.32,.38,1)}
mats={}
for n,c in colors.items():
 m=bpy.data.materials.new(n);m.diffuse_color=c;mats[n]=m
parts=[];manifest=[]
def finish(o,n,m):
 o.name=n;o.data.materials.append(mats[m]);parts.append(o);return o
def box(n,p,s,m='Steel',b=.004):
 bpy.ops.mesh.primitive_cube_add(size=1,location=p);o=bpy.context.object;o.scale=s;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 if b:
  mod=o.modifiers.new('Скруглённые края','BEVEL');mod.width=b;mod.segments=2;bpy.ops.object.modifier_apply(modifier=mod.name)
 return finish(o,n,m)
def tube(n,p,r,d,m='Steel',axis='Z'):
 bpy.ops.mesh.primitive_cylinder_add(vertices=16,radius=r,depth=d,location=p);o=bpy.context.object
 if axis=='Y':o.rotation_euler.x=math.pi/2
 if axis=='X':o.rotation_euler.y=math.pi/2
 return finish(o,n,m)
def cross(p,s=.055):
 x,y,z=p;box('Медицинская полоса',(x,y,z),(s,.003,s*.30),'Red',.0005);box('Медицинская полоса',(x,y-.001,z),(s*.30,.003,s),'Red',.0005)
def export(n):
 global parts
 bpy.ops.object.select_all(action='DESELECT')
 for o in parts:o.select_set(True)
 bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join();o=bpy.context.object;o.name=n
 bpy.ops.object.transform_apply(location=False,rotation=True,scale=True);bpy.context.scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
 for lod in [0,1]:
  target=o
  if lod:
   target=o.copy();target.data=o.data.copy();bpy.context.collection.objects.link(target);o.select_set(False);target.select_set(True);bpy.context.view_layer.objects.active=target
   mod=target.modifiers.new('LOD simplification','DECIMATE');mod.ratio=.48;bpy.ops.object.modifier_apply(modifier=mod.name)
  bpy.ops.wm.obj_export(filepath=str(OUT/f'{n}_LOD{lod}.obj'),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,export_triangulated_mesh=True)
  if lod:bpy.data.objects.remove(target,do_unlink=True)
 manifest.append({'id':n,'triangles':sum(len(p.vertices)-2 for p in o.data.polygons),'bounds_metres':[list(o.dimensions)],'origin':'ground/base centre','axes':'Unity Y up, +Z forward; front markings face -Z'})
 o.select_set(False);parts=[]
# sealed food ration tin, pull ring and readable embossed strips
box('Овальная банка',(0,0,.055),(.13,.085,.11),'Olive',.014)
for z in [.009,.101]:box('Завальцовка',(0,0,z),(.135,.09,.009),'Edge',.004)
box('Этикетка',(0,-.044,.055),(.096,.002,.055),'Cloth',.002)
for z in [.044,.057,.070]:box('Полосы рациона',(0,-.047,z),(.066,.002,.003),'Dark',.0004)
tube('Кольцо',(.025,0,.109),.014,.003,'Steel');export('Food')
# steel field canteen with cap/neck, strap
box('Фляга',(0,0,.105),(.125,.075,.205),'Blue',.025)
box('Плечевой ремень',(0,-.04,.1),(.023,.008,.19),'Cloth',.003)
tube('Горло',(0,0,.218),.025,.032);tube('Крышка',(0,0,.242),.030,.022,'Dark')
for x in [-.045,.045]:box('Шов фляги',(x,-.033,.105),(.003,.012,.14),'Edge',.001)
export('Water')
# cloth roll, layered concentric ends and loose tail
for x,r in [(0,.037),(-.046,.038),(.046,.038)]:tube('Рулон ткани',(x,0,.04),r,.009 if x else .085,'White','X')
tube('Сердечник',(.051,0,.04),.011,.003,'Cloth','X')
box('Свободный конец',(.03,-.043,.009),(.09,.045,.006),'White',.002);export('Bandage')
box('Медицинский подсумок',(0,0,.075),(.18,.095,.15),'Olive',.013)
box('Клапан',(0,-.051,.11),(.17,.009,.06),'Cloth',.004);cross((0,-.058,.10),.060)
for x in [-.065,.065]:box('Стропа',(x,-.051,.045),(.016,.009,.065),'Dark',.002)
box('Ручка',(0,0,.163),(.09,.022,.015),'Dark',.004);export('Medkit')
# repair toolkit; open channels, grip, rolled wrench
box('Коробка ремонта',(0,0,.052),(.24,.12,.104),'Steel',.008)
box('Крышка ремонта',(0,0,.11),(.247,.127,.015),'Olive',.005)
for x in [-.085,.085]:box('Замок',(x,-.064,.086),(.018,.012,.035),'Edge',.002)
box('Ручка',(0,0,.135),(.10,.025,.025),'Dark',.006)
box('Ключ',(0,-.074,.045),(.14,.009,.016),'Edge',.002);export('RepairKit')
# world bench: 1.5m width, 0.9 high, individual planks and drawers
for y in [-.25,-.083,.083,.25]:box('Доска столешницы',(0,y,.90),(1.55,.158,.065),'Wood',.008)
for x in [-.67,.67]:
 for y in [-.26,.26]:box('Стальная стойка',(x,y,.43),(.065,.065,.86),'Steel',.003)
 box('Поперечина',(x,0,.14),(.07,.58,.06),'Steel',.003)
for y in [-.26,.26]:box('Связь',(0,y,.74),(1.37,.055,.075),'Steel',.003)
box('Ящик',(0,-.03,.66),(.65,.48,.16),'Wood',.005)
box('Лицевая стенка ящика',(0,-.30,.66),(.69,.045,.19),'Olive',.004)
box('Ручка ящика',(0,-.335,.66),(.17,.025,.025),'Edge',.004)
box('Нижняя полка',(0,0,.23),(1.30,.52,.035),'Wood',.003)
box('Тиски основание',(.50,.12,.96),(.20,.19,.055),'Steel',.003)
for x in [.44,.56]:box('Губки тисков',(x,.12,1.02),(.035,.16,.10),'Dark',.002)
tube('Винт тисков',(.50,.12,1.02),.014,.25,'Edge','X');export('Workbench')
for i in range(9):
 o=box('Обрезок металла',((i%3-1)*.17,(i//3-1)*.12,.035+i*.008),(.24,.08,.025),'Steel' if i%2 else 'Edge',.003);o.rotation_euler.z=i*.7
for i in range(4):
 o=box('Сложенная ткань',(-.20+i*.14,.03,.13+i*.012),(.17,.21,.035),'Cloth',.008);o.rotation_euler.z=i*.5
export('SalvagePile')
# own unrigged articulated sample: sleeves + gloves, palms forward, child parts animate in Unity
for side,x in [('Left',-.15),('Right',.15)]:
 box('Рукав',(x,0,.13),(.082,.09,.26),'Olive',.012)
 box('Манжета',(x,0,.265),(.088,.095,.035),'Dark',.005)
 box('Перчатка',(x,0,.32),(.079,.062,.09),'Cloth',.012)
 for j in range(4):box('Пальцы',(x-.027+j*.018,-.006,.38),(.015,.046,.055),'Cloth',.006)
 box('Большой палец',(x+(.048 if x<0 else -.048),-.012,.325),(.035,.043,.055),'Cloth',.01)
 export(side+'Arm')
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'SurvivalWorkbench.blend'))
(OUT.parent/'geometry-manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print('S2_CONTENT_EXPORTED',len(manifest))
