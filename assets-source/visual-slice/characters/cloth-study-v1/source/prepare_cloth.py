"""CLOTH-STUDY-001: анатомический collision guide и низкая quad-база куртки.

MPFB helper CC0 используется как анатомическая заготовка. Складки здесь
не рисуются displacement: будущая форма получается отдельным cloth-run.
"""
from pathlib import Path
import bpy,bmesh,math,json
from mathutils import Vector
from mathutils.bvhtree import BVHTree
ROOT=Path(__file__).resolve().parents[1];REPO=ROOT.parents[3];W=REPO/'work/visual-slice-characters/cloth-study-v1';OLD=REPO/'assets-source/visual-slice/characters/realism-v1-r3'
bpy.ops.wm.open_mainfile(filepath=str(OLD/'REALISM-CHAR-001-r3-source.blend'),load_ui=False,use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1;scene.render.fps=24
original=bpy.data.objects['CONSTRUCTION_MPFB_Body'];original.hide_set(False)
for mod in original.modifiers:mod.show_viewport=False;mod.show_render=False
bpy.context.view_layer.update();dg=bpy.context.evaluated_depsgraph_get();evaluated=bpy.data.meshes.new_from_object(original.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg)
# Shape keys MPFB обязательны: Basis не равен зафиксированной анатомии r3.
assert len(evaluated.vertices)==len(original.data.vertices)
world=[original.matrix_world@v.co for v in evaluated.vertices]
def group_ids(name):
 idx=original.vertex_groups[name].index;return {v.index for v in original.data.vertices if any(g.group==idx and g.weight>.1 for g in v.groups)}
def extract(name,ids,minimum_z=0):
 selected=[p for p in original.data.polygons if all(v in ids for v in p.vertices) and all(world[v].z>minimum_z for v in p.vertices)]
 used=sorted({v for p in selected for v in p.vertices});mapping={old:i for i,old in enumerate(used)};me=bpy.data.meshes.new(name+'_QuadMesh');me.from_pydata([world[v] for v in used],[],[[mapping[v] for v in p.vertices] for p in selected]);me.update();ob=bpy.data.objects.new(name,me);scene.collection.objects.link(ob);return ob
body=extract('GUIDE_AnatomicalCollision_MPFB_CC0',group_ids('body'),1.0)
jacket=extract('SIM_FieldJacket_RestPattern',group_ids('helper-tights'))
# Физические срезы: низ, стойка воротника, укороченные манжеты.
bm=bmesh.new();bm.from_mesh(jacket.data)
for point,normal,outer in [((0,0,1.075),(0,0,1),False),((0,0,1.575),(0,0,1),True),((.455,0,0),(1,0,0),True),((-.455,0,0),(-1,0,0),True)]:
 bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),plane_co=point,plane_no=normal,clear_outer=outer,clear_inner=not outer,dist=.000001)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(jacket.data);bm.free()
bpy.ops.object.select_all(action='DESELECT');jacket.select_set(True);bpy.context.view_layer.objects.active=jacket
base_before={'vertices':len(jacket.data.vertices),'polygons':len(jacket.data.polygons)}
sub=jacket.modifiers.new('QuadDensity_OneSubdivision','SUBSURF');sub.levels=1;sub.render_levels=1;bpy.ops.object.modifier_apply(modifier=sub.name)
# Настоящий передний разрез, а не нарисованная молния.
bm=bmesh.new();bm.from_mesh(jacket.data);bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),plane_co=(0,0,0),plane_no=(1,0,0),dist=.000001)
edges=[e for e in bm.edges if all(abs(v.co.x)<.00001 and v.co.y<-.025 for v in e.verts)]
bmesh.ops.split_edges(bm,edges=edges)
for v in bm.verts:
 if abs(v.co.x)<.00001 and v.co.y<-.025:
  x=sum(other.co.x for e in v.link_edges for other in e.verts if other!=v);v.co.x=(1 if x>=0 else -1)*(.0025+.010*max(0,(v.co.z-1.48)/.095))
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(jacket.data);bm.free();jacket.data.update()
# Свобода облегания — крой/прибавка, без синусоидальных складок.
for v in jacket.data.vertices:
 x,y,z=v.co;arm=max(0,min(1,(abs(x)-.21)/.09));ease=.023*(1-arm)+.015*arm
 fullness=.010*math.exp(-((abs(x)-.35)/.09)**2-((z-1.28)/.13)**2)
 v.co+=v.normal*(ease+fullness)
jacket.data.update()
# Единственная коррекция run1: начальный крой не должен пересекать mannequin.
bpy.context.view_layer.update();tree=BVHTree.FromObject(body,bpy.context.evaluated_depsgraph_get())
for v in jacket.data.vertices:
 hit,n,face,distance=tree.find_nearest(v.co)
 if hit is not None and distance<.05 and (v.co-hit).dot(n)<.006:v.co+=n*(.006-(v.co-hit).dot(n))
jacket.data.update()
# Метрическая предварительная UV: физическая плотность фототкани, не случайный масштаб.
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=math.radians(78),island_margin=.005);bpy.ops.object.mode_set(mode='OBJECT')
uv=jacket.data.uv_layers.active;area3=sum(p.area for p in jacket.data.polygons);area_uv=0
for p in jacket.data.polygons:
 coords=[uv.data[li].uv.copy() for li in p.loop_indices]
 for i in range(1,len(coords)-1):
  a=coords[i]-coords[0];b=coords[i+1]-coords[0];area_uv+=abs(a.x*b.y-a.y*b.x)/2
pro=json.loads((ROOT/'vendor/fabric-provenance.json').read_text());tile=pro['physical_tile_m'];scale=math.sqrt(area3/(area_uv*tile[0]*tile[1]))
for loop in uv.data:loop.uv*=scale
# Анимация только закреплённых манжет: 25/20мм компрессии вдоль рукава создают материальный избыток.
pins=jacket.vertex_groups.new(name='Pin_NeckShoulderPlacketCuffs');reasons={}
for v in jacket.data.vertices:
 x,y,z=v.co;weight=0;reason=None
 if z>1.545 and abs(x)<.14:weight=1;reason='neck'
 elif z>1.49 and .08<abs(x)<.23:weight=1;reason='shoulder_seam'
 if abs(x)>.443:weight=1;reason='cuff'
 if abs(x)<.018 and y<-.065:weight=1;reason='front_placket'
 if z<1.086:weight=1;reason='hem_fixture'
 if weight:pins.add([v.index],weight,'REPLACE');reasons[reason]=reasons.get(reason,0)+1
jacket.shape_key_add(name='Basis');target=jacket.shape_key_add(name='CuffCompression_OfflineOnly')
for v in jacket.data.vertices:
 if abs(v.co.x)>.435:
  s=1 if v.co.x>0 else -1;amount=.015 if s>0 else .012;target.data[v.index].co.x-=s*amount;target.data[v.index].co.z+=amount*.65
  target.data[v.index].co.y-=.002 if s>0 else 0
# Goal закреплённой манжеты также остаётся вне collision guide.
for v in target.data:
 hit,n,face,distance=tree.find_nearest(v.co)
 if hit is not None and distance<.05 and (v.co-hit).dot(n)<.006:v.co+=n*(.006-(v.co-hit).dot(n))
for frame,value in [(1,0),(16,1),(48,1)]:target.value=value;target.keyframe_insert(data_path='value',frame=frame)
cloth=jacket.modifiers.new('Offline_DenseCotton_Cloth','CLOTH');cs=cloth.settings
cs.quality=16;cs.mass=.05;cs.time_scale=.5;cs.tension_stiffness=80;cs.compression_stiffness=60;cs.shear_stiffness=30;cs.bending_stiffness=4
cs.tension_damping=8;cs.compression_damping=8;cs.shear_damping=8;cs.bending_damping=2;cs.air_damping=5;cs.vertex_group_mass=pins.name;cs.pin_stiffness=1
cc=cloth.collision_settings;cc.use_collision=True;cc.distance_min=.004;cc.collision_quality=4;cc.use_self_collision=True;cc.self_distance_min=.0025;cc.self_friction=8
# Близкие стачанные/закреплённые края не раздвигаются самоколлизией.
selfgroup=jacket.vertex_groups.new(name='SelfCollision_InteriorOnly')
fixed={v.index for v in jacket.data.vertices if any(g.group==pins.index for g in v.groups)}
exclude=set(fixed)
for e in jacket.data.edges:
 if any(i in fixed for i in e.vertices):exclude.update(e.vertices)
selfgroup.add([v.index for v in jacket.data.vertices if v.index not in exclude],1,'REPLACE');cc.vertex_group_self_collisions=selfgroup.name
cloth.point_cache.frame_start=1;cloth.point_cache.frame_end=48
body.modifiers.new('Collision_AnatomicalGuide','COLLISION');body.collision.thickness_outer=.003;body.collision.damping=.2;body.collision.cloth_friction=8
keep={body,jacket}
for ob in list(scene.objects):
 if ob not in keep:bpy.data.objects.remove(ob,do_unlink=True)
body.hide_render=True
scene.frame_start=1;scene.frame_end=48;scene.frame_set(1)
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/CLOTH-STUDY-001-pattern.blend'),relative_remap=False)
report={'status':'prepared','simulation_runs':0,'anatomy_source':'immutable character-r3 CONSTRUCTION_MPFB_Body / CC0 helper-tights','low_base_before_subdivision':base_before,'simulation_vertices':len(jacket.data.vertices),'simulation_polygons':len(jacket.data.polygons),'simulation_quads':sum(len(p.vertices)==4 for p in jacket.data.polygons),'pin_vertex_counts':reasons,'cloth_settings':{key:getattr(cs,key) for key in ['quality','mass','tension_stiffness','compression_stiffness','shear_stiffness','bending_stiffness','air_damping','pin_stiffness']},'collision_distance':cc.distance_min,'self_collision_distance':cc.self_distance_min,'frames':[1,48],'fps':24,'tile_m':tile,'initial_surface_area_m2':area3,'UV_scale':scale,'method':'Quad-анатомическая оболочка с прибавками и передним разрезом; закреплённые neck/shoulder/placket/cuffs; сжатие манжет анимацией pin-goals. Складки заранее не смоделированы/не displaced.'}
(W/'prepared-pattern.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print(json.dumps(report,ensure_ascii=False),flush=True)
