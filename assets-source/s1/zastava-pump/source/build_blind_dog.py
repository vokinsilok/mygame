"""ZON-001: оригинальный слепой пёс S1. Метры, Blender +Z вверх/-Y морда.
Экспорт Unity +Y вверх/+Z морда. Никаких импортированных игровых моделей.
"""
import bpy, json
from pathlib import Path
from mathutils import Vector
SRC=Path(__file__).resolve().parent
ROOT=SRC.parents[3]
OUT=ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Content/Models'
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
bpy.context.scene.unit_settings.system='METRIC'
materials={}
for name,color in [('Skin',(.24,.16,.13,1)),('Metal',(.20,.25,.22,1)),('Ivory',(.7,.66,.48,1))]:
 m=bpy.data.materials.new(name);m.diffuse_color=color;materials[name]=m
parts=[]
def add(obj,name,mat):
 obj.name=name;obj.data.materials.append(materials[mat]);parts.append(obj);return obj
def body(name,p,s,mat='Skin',sub=2):
 bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub,radius=1,location=p)
 o=bpy.context.object;o.scale=s;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 return add(o,name,mat)
def bone(name,a,b,r1,r2,mat='Skin',n=10):
 a,b=Vector(a),Vector(b);d=b-a
 bpy.ops.mesh.primitive_cone_add(vertices=n,radius1=r1,radius2=r2,depth=d.length,location=(a+b)/2)
 o=bpy.context.object;o.rotation_euler=d.to_track_quat('Z','Y').to_euler();return add(o,name,mat)
def ear(name,vs):
 mesh=bpy.data.meshes.new(name);mesh.from_pydata(vs,[],[(0,1,2),(2,1,0)]);mesh.update()
 o=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(o);return add(o,name,'Skin')
# Narrow abdominal tuck, deep front chest, and visible shoulder/hip anatomy.
body('Грудная клетка',(0,-.23,.72),(.205,.40,.285))
body('Подтянутый живот',(0,.25,.74),(.13,.30,.16))
body('Круп',(0,.54,.76),(.18,.22,.20))
for x in [-.14,.14]:
 body('Лопатка',(x,-.41,.82),(.11,.18,.20))
 body('Бедро',(x,.49,.64),(.12,.19,.23))
 # Front: elbow and wrist are distinct rather than cylinders attached to a barrel.
 bone('Плечо',(x,-.4,.74),(x,-.34,.39),.08,.055)
 body('Локоть',(x,-.34,.39),(.06,.07,.075),sub=1)
 bone('Передняя голень',(x,-.34,.39),(x,-.46,.095),.044,.031)
 body('Передняя лапа',(x,-.50,.055),(.064,.105,.052),'Metal')
 bone('Заднее бедро',(x,.49,.69),(x,.33,.40),.09,.055)
 bone('Задняя голень',(x,.33,.40),(x,.64,.23),.051,.033)
 bone('Скакательный сустав',(x,.64,.23),(x,.61,.08),.033,.025)
 body('Задняя лапа',(x,.57,.05),(.057,.092,.045),'Metal')
 for toe in [-.033,0,.033]:
  bone('Короткий коготь',(x+toe,-.56,.055),(x+toe,-.60,.035),.009,.002,'Ivory',6)
# Strong neck leads to a recognisably canine wedge and long narrow muzzle.
body('Шея',(0,-.55,.89),(.17,.22,.25))
body('Череп',(0,-.75,.99),(.16,.23,.19))
body('Длинная морда',(0,-1.00,.935),(.105,.24,.09))
body('Нос',(0,-1.20,.94),(.09,.055,.065),'Metal')
body('Нижняя челюсть',(0,-1.00,.858),(.088,.19,.031),'Metal')
# No glowing sighted eyes: small sealed pale scars and skin folds cover the sockets.
for x in [-.146,.146]:
 body('Редуцированная глазница',(x,-.82,1.012),(.014,.044,.021),'Ivory')
 body('Слепое сросшееся веко',(x*1.035,-.825,1.02),(.011,.044,.012),'Skin')
 side=1 if x>0 else -1
 ear('Рваное ухо',[(x,-.66,1.10),(x+side*.10,-.58,1.28),(x+side*.075,-.79,1.13)])
# Ribs remain subtle surface ridges, not dorsal horns or boar spines.
for y in [-.30,-.16,-.02,.10]:
 for side in [-1,1]: body('Ребро',(side*.173,y,.75),(.035,.025,.13),'Skin',1)
bone('Хвост основание',(0,.65,.80),(0,.93,.64),.045,.025)
bone('Хвост кончик',(0,.93,.64),(.03,1.12,.44),.025,.008)
bpy.ops.object.select_all(action='DESELECT')
for o in parts:o.select_set(True)
bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join();obj=bpy.context.object;obj.name='BlindDog'
bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
bpy.context.scene.cursor.location=(0,0,0);bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
kwargs=dict(export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,export_triangulated_mesh=True)
bpy.ops.wm.obj_export(filepath=str(OUT/'BlindDog_LOD0.obj'),**kwargs)
tri0=sum(len(p.vertices)-2 for p in obj.data.polygons)
low=obj.copy();low.data=obj.data.copy();bpy.context.collection.objects.link(low);obj.select_set(False);low.select_set(True);bpy.context.view_layer.objects.active=low
mod=low.modifiers.new('LOD1','DECIMATE');mod.ratio=.46;bpy.ops.object.modifier_apply(modifier=mod.name)
bpy.ops.wm.obj_export(filepath=str(OUT/'BlindDog_LOD1.obj'),**kwargs)
tri1=sum(len(p.vertices)-2 for p in low.data.polygons)
bpy.data.objects.remove(low,do_unlink=True)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'BlindDog.blend'))
p=OUT.parent/'geometry-manifest.json';data=json.loads(p.read_text());data['assets']=[a for a in data['assets'] if a['id']!='BlindDog']
data['assets'].append({'id':'BlindDog','triangles_lod0':tri0,'triangles_lod1':tri1,'bounds_unity_metres':[[v[0],v[2],-v[1]] for v in obj.bound_box]})
p.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
print('BLIND_DOG_EXPORTED',tri0,tri1)
