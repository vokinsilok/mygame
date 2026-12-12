"""Собственная геометрия DevGame S1, метры. Blender 4.5; seed 281026.
Экспорт axis_forward=-Z, axis_up=Y. Не читает/не меняет чужие сцены.
"""
import bpy, math, random, json
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[4]
OUT=ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Content/Models'
SRC=Path(__file__).parent
random.seed(281026)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
bpy.context.scene.unit_settings.system='METRIC'
colors={'Concrete':(.43,.42,.36,1),'Metal':(.20,.25,.22,1),'Rust':(.36,.16,.075,1),'Wood':(.22,.15,.085,1),'Earth':(.16,.19,.115,1),'Path':(.30,.25,.17,1),'Skin':(.24,.16,.13,1),'Ivory':(.7,.66,.48,1),'Glow':(.15,.75,.8,1)}
mats={}
for n,c in colors.items():
 m=bpy.data.materials.new(n); m.diffuse_color=c; mats[n]=m
parts=[]
def finish(o,n,mat):
 o.name=n; o.data.materials.append(mats[mat]); parts.append(o); return o
def box(n,p,s,mat='Concrete',bevel=.025):
 bpy.ops.mesh.primitive_cube_add(size=1,location=p); o=bpy.context.object; o.scale=s
 bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
 if bevel:
  mod=o.modifiers.new('Сбитые кромки','BEVEL'); mod.width=bevel; mod.segments=2
  bpy.context.view_layer.objects.active=o; bpy.ops.object.modifier_apply(modifier=mod.name)
 return finish(o,n,mat)
def cyl(n,a,b,r,mat='Metal',vertices=16,r2=None):
 a,b=Vector(a),Vector(b); d=b-a
 bpy.ops.mesh.primitive_cone_add(vertices=vertices,radius1=r,radius2=r if r2 is None else r2,depth=d.length,location=(a+b)/2)
 o=bpy.context.object; o.rotation_euler=d.to_track_quat('Z','Y').to_euler(); return finish(o,n,mat)
def ell(n,p,s,mat='Skin',sub=2):
 bpy.ops.mesh.primitive_ico_sphere_add(subdivisions=sub,radius=1,location=p); o=bpy.context.object; o.scale=s; bpy.ops.object.transform_apply(location=False,rotation=False,scale=True); return finish(o,n,mat)
def mesh(n,vs,fs,mat):
 m=bpy.data.meshes.new(n); m.from_pydata(vs,[],fs); m.update(); uv=m.uv_layers.new(name='UVMap')
 for face in m.polygons:
  for li in face.loop_indices:
   v=m.vertices[m.loops[li].vertex_index].co; uv.data[li].uv=(v.x/4,v.y/4)
 o=bpy.data.objects.new(n,m); bpy.context.collection.objects.link(o); return finish(o,n,mat)
manifest=[]
def export(name):
 global parts
 bpy.ops.object.select_all(action='DESELECT')
 for o in parts: o.select_set(True)
 bpy.context.view_layer.objects.active=parts[0]; bpy.ops.object.join(); o=bpy.context.object; o.name=name
 bpy.ops.object.transform_apply(location=False,rotation=True,scale=True)
 # Keep object origins at ground-level, all mesh data authored in world metres.
 bpy.context.scene.cursor.location=(0,0,0); bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
 bpy.ops.wm.obj_export(filepath=str(OUT/(name+'_LOD0.obj')),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,export_triangulated_mesh=True)
 tris=sum(len(p.vertices)-2 for p in o.data.polygons)
 lo=o.copy(); lo.data=o.data.copy(); bpy.context.collection.objects.link(lo); o.select_set(False); lo.select_set(True); bpy.context.view_layer.objects.active=lo
 mod=lo.modifiers.new('LOD1','DECIMATE'); mod.ratio=.42; bpy.ops.object.modifier_apply(modifier=mod.name)
 bpy.ops.wm.obj_export(filepath=str(OUT/(name+'_LOD1.obj')),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,export_triangulated_mesh=True)
 manifest.append({'id':name,'triangles_lod0':tris,'triangles_lod1':sum(len(p.vertices)-2 for p in lo.data.polygons),'bounds_unity_metres':[[v[0],v[2],-v[1]] for v in o.bound_box]})
 bpy.data.objects.remove(lo,do_unlink=True); parts=[]
# A compact utilitarian pump-house. Door and window openings are actual geometry.
box('Плита',(0,0,.12),(10,7,.24))
box('Задняя стена',(0,3.35,1.65),(10,.3,3.1))
for x in [-4.85,4.85]: box('Боковая стена',(x,0,1.65),(.3,6.7,3.1))
for x,w in [(-3.5,3), (3.5,3)]: box('Простенок',(x,-3.35,1.65),(w,.3,3.1))
box('Перемычка',(0,-3.35,2.88),(4,.3,.64))
# Two door jambs leaving a 2m clear opening, open for traversal.
for x in [-1.5,1.5]: box('Проём',(x,-3.35,1.38),(1,.3,2.3))
vs=[(-5.2,-3.7,3.2),(5.2,-3.7,3.2),(-5.2,0,4.25),(5.2,0,4.25),(-5.2,3.7,3.2),(5.2,3.7,3.2)]
# Closed 0.10m roof shell: both exterior and interior have real geometry/normals.
roofvs=vs+[(x,y,z-.10) for x,y,z in vs]
mesh('Крыша',roofvs,[(0,1,3,2),(2,3,5,4),(8,9,7,6),(10,11,9,8),
 (0,6,7,1),(4,5,11,10),(0,2,8,6),(2,4,10,8),(1,7,9,3),(3,9,11,5)],'Metal')
for x in [i*.3-5.1 for i in range(35)]:
 cyl('Гофр кровли',(x,-3.7,3.22),(x,0,4.27),.027,'Rust',8); cyl('Гофр кровли',(x,0,4.27),(x,3.7,3.22),.027,'Rust',8)
for x in [-2.7,2.7]:
 cyl('Насос',(x,.8,.3),(x,.8,1.5),.48); cyl('Мотор',(x,.8,1.5),(x,.8,1.85),.62,'Rust')
 cyl('Напорная труба',(x,.8,1.15),(x,2.7,1.15),.18)
 for y in [.3,1.6]: cyl('Фланец',(x,y-.06,1.15),(x,y+.06,1.15),.26,'Rust')
cyl('Труба дымовая',(3,1,3.5),(3,1,5.1),.18,'Rust')
box('Ступень',(0,-3.8,.08),(2.3,.6,.16))
export('PumpHouse')
# Safe checkpoint: timber posts, sheet-metal canopy, service counter.
for x in [-2.4,2.4]:
 for y in [-1.8,1.8]: cyl('Стойка',(x,y,0),(x,y,2.9),.10,'Wood',8)
roof=box('Навес',(0,0,3),(5.5,4.4,.12),'Metal'); roof.rotation_euler.y=.06
box('Прилавок',(0,.6,1.05),(3.8,.75,.14),'Wood')
for x in [-1.5,1.5]: box('Тумба',(x,.6,.5),(.45,.65,1),'Wood')
for y in [1.7]:
 for z in [.5,1.2,1.9]: box('Задняя обшивка',(0,y,z),(5,.12,.56),'Wood')
for x in [-1.7,0,1.7]:
 cyl('Бочка',(x,-.3,0),(x,-.3,.9),.32,'Metal')
 for z in [.12,.75]: cyl('Обруч',(x,-.3,z),(x,-.3,z+.045),.335,'Rust')
export('TraderShelter')
# Tank and exposed line, visibly industrial, no imported game assets.
cyl('Резервуар',(0,0,.2),(0,0,3.6),1.5,'Rust',32)
cyl('Крышка',(0,0,3.6),(0,0,3.95),1.5,'Metal',32,r2=.25)
for z in [.5,2,3.4]: cyl('Пояс',(0,0,z),(0,0,z+.12),1.54,'Metal',32)
for z in [i*.3+.3 for i in range(12)]: cyl('Ступень лестницы',(1.55,-.3,z),(1.55,.3,z),.025,'Metal',8)
for y in [-.35,.35]: cyl('Лестница',(1.55,y,.15),(1.55,y,4.1),.035,'Metal',8)
cyl('Выход',(0,0,.5),(0,-2,.5),.20,'Metal'); cyl('Вентиль',(-.4,-1.7,.6),(.4,-1.7,.6),.04,'Rust')
export('PressureTank')
# Original stocky burrowing mutant with readable jaws, dorsal spines, four legs.
ell('Корпус',(0,0,.72),(.47,.85,.48)); ell('Загривок',(0,-.53,.91),(.5,.48,.47))
ell('Голова',(0,-.94,.65),(.36,.42,.33)); ell('Пятачок',(0,-1.22,.57),(.27,.19,.16),'Rust')
for x in [-.32,.32]:
 for y in [-.52,.5]:
  ell('Бедро',(x,y,.48),(.18,.23,.31)); cyl('Лапа',(x,y,.08),(x,y,.43),.11,'Skin',10); ell('Копыто',(x,y-.04,.08),(.14,.19,.09),'Metal',1)
for x in [-.27,.27]:
 cyl('Клык',(x,-1.13,.43),(x*1.3,-1.27,.78),.07,'Ivory',10,r2=.008)
 ell('Глаз',(x,-1.12,.79),(.055,.04,.045),'Glow',1)
 cyl('Ухо',(x,-.68,1.1),(x*1.5,-.6,1.42),.12,'Skin',8,r2=.01)
for y in [-.55,-.25,.05,.35,.65]: cyl('Спинной шип',(0,y,1.1),(0,y+.12,1.5),.085,'Ivory',8,r2=.005)
export('Burrower')
# Fictional K-1 visual for BAL-031 5.45x39; facing local -Y (Unity +Z).
box('Ствольная коробка',(0,-.05,.02),(.1,.4,.13),'Metal',.014)
box('Цевьё',(0,-.36,.01),(.11,.27,.10),'Wood',.02)
cyl('Ствол',(0,-.42,.045),(0,-.83,.045),.022,'Metal',16)
cyl('Дульный срез',(0,-.82,.045),(0,-.87,.045),.029,'Metal',16)
stock=box('Приклад',(0,.32,-.015),(.09,.33,.15),'Wood',.035); stock.rotation_euler.x=-.15
p=box('Рукоять',(0,.075,-.12),(.075,.09,.20),'Wood',.015); p.rotation_euler.x=-.25
p=box('Магазин',(0,-.10,-.17),(.06,.15,.24),'Metal',.015); p.rotation_euler.x=.18
for y in [-.68,.05]: box('Прицел',(0,y,.14),(.024,.027,.09),'Metal',.003)
export('Carbine')
# Physical stash, weatherproof chest and exposed straps.
box('Корпус',(0,0,.26),(.85,.55,.5),'Metal',.04)
box('Крышка',(0,0,.54),(.9,.6,.09),'Rust',.04)
for x in [-.30,.30]: box('Обвязка',(x,0,.59),(.055,.6,.018),'Metal',.004)
box('Защёлка',(0,-.29,.42),(.10,.04,.18),'Ivory',.008)
export('StashChest')
# Sharp mineral cluster on scorched ring; no gameplay collision in this mesh.
for i in range(7):
 a=i*math.tau/7; x,y=math.cos(a)*.25,math.sin(a)*.25
 cyl('Кристалл',(x,y,.05),(x*.7,y*.7,.45+random.random()*.35),.12,'Glow',5,r2=0)
export('ArtifactCluster')
# Deformed rock clusters, reused around perimeter and anomaly.
for i in range(6): ell('Камень',(random.uniform(-1,1),random.uniform(-.7,.7),random.uniform(.1,.3)),(random.uniform(.3,.65),random.uniform(.2,.5),random.uniform(.3,.65)),'Concrete',2)
export('Rocks')
# Flat playable centre, gentle rising outer banks. Actual mesh and continuous collidable floor.
vs=[]; fs=[]; n=48
for j in range(n+1):
 for i in range(n+1):
  x=-48+i*2; y=-22+j*2; edge=max(abs(x)-29,abs(y-25)-33,0); z=(math.sin(x*.23)*.2+math.cos(y*.19)*.16)*min(edge*.1,1)+edge*.09
  vs.append((x,y,z))
for j in range(n):
 for i in range(n):
  a=j*(n+1)+i; fs.append((a,a+1,a+n+2,a+n+1))
o=mesh('Земля',vs,fs,'Earth'); o.data.materials.append(mats['Path'])
for f in o.data.polygons:
 c=f.center # centres update below
 idx=f.index; j=idx//n; i=idx%n; x=-47+i*2; y=-21+j*2
 pathx=3*math.sin(y*.065)
 if abs(x-pathx)<2.7 or (y<-6 and abs(x)<11): f.material_index=1
export('Ground')
# Move saved source objects apart only in the editable workshop, after exports.
for i,o in enumerate([o for o in bpy.context.scene.objects if o.type=='MESH']): o.location.x+=i*14
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(SRC/'ZastavaPump.blend'))
(OUT.parent/'geometry-manifest.json').write_text(json.dumps({'version':'s1-content-1','units':'metres','up':'Y','assets':manifest},ensure_ascii=False,indent=2))
print('S1 exported',len(manifest),'assets')
