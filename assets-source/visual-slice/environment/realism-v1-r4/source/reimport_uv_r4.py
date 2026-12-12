"""r4: UV исходного .blend и фактический reimport/normal-bound close."""
import bpy,math,json
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[1];OUT=ROOT.parents[3]/'work/visual-slice-environment/realism-v1-r4'
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001_r3.blend'))
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4

def det(a,b,c):return(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])
source_fixes=[]
for name,material,center,expected in [('Bucket_320mm','Bucket_AgedPaint_r2',(-.99,0,.49),124),('Downpipe_90mm','Oxidized_PaintedSteel',(1.155,0,0),48)]:
 ob=bpy.data.objects[name];uv=ob.data.uv_layers.active;changed=0;faces=0
 for poly in ob.data.polygons:
  if ob.data.materials[poly.material_index].name!=material:continue
  loops=list(poly.loop_indices);values=[tuple(uv.data[i].uv) for i in loops]
  total=sum(abs(det(values[0],values[j],values[j+1])) for j in range(1,len(values)-1))
  if total>=1e-12:continue
  points=[]
  for li in loops:
   p=ob.matrix_world@ob.data.vertices[ob.data.loops[li].vertex_index].co;points.append(Vector((p.x,p.z,-p.y)))
  normal=(points[1]-points[0]).cross(points[2]-points[0]);dominant=max(range(3),key=lambda i:abs(normal[i]));axes=[i for i in range(3) if i!=dominant]
  for li,p in zip(loops,points):uv.data[li].uv=((p[axes[0]]-center[axes[0]])+.5,(p[axes[1]]-center[axes[1]])+.5)
  changed+=len(loops)-2;faces+=1
 assert changed==expected,(name,changed,expected)
 source_fixes.append({'object':name,'source_polygons_changed':faces,'triangle_equivalent_changed':changed})
# Сохраняется только UV-only источник, никаких инспекционных камер/ламп в нём.
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001_r4.blend'))
originals=[o for o in scene.objects if o.type=='MESH']
for ob in originals:ob.hide_render=True
registry=json.loads((ROOT/'materials-r2.json').read_text());added_all=[];imports=[]
for path in sorted((ROOT/'export/r4').glob('*.obj')):
 before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(path),forward_axis='NEGATIVE_Z',up_axis='Y');added=[o for o in bpy.data.objects if o not in before];added_all.extend(added);missing=[];normal_bindings=[]
 for ob in added:
  for slot in ob.material_slots:
   key=slot.material.name.split('.')[0] if slot.material else ''
   if key in registry:slot.material=bpy.data.materials[key]
   else:missing.append(key)
   if key in ['Bucket_AgedPaint_r2','Oxidized_PaintedSteel']:
    mat=bpy.data.materials[key];normal_nodes=[n for n in mat.node_tree.nodes if n.type=='NORMAL_MAP'];normal_bindings.append({'object':ob.name,'material':key,'tangent_normal_nodes':len(normal_nodes),'normal_strength':[n.inputs['Strength'].default_value for n in normal_nodes]})
 imports.append({'file':path.name,'mesh_objects':len(added),'triangles':sum(len(o.data.polygons) for o in added),'uv0':all(o.data.uv_layers.active is not None for o in added),'missing_bindings':missing,'target_normal_bindings':normal_bindings})
cam=scene.camera;scene.render.film_transparent=True;scene.render.image_settings.color_mode='RGBA';scene.cycles.samples=24
scene.render.resolution_x=1500;scene.render.resolution_y=1250
# Сопоставимый r3 ракурс пропса с прежним освещением, чтобы видеть сохранение вида.
cam.location=(-1.6,-1.7,.73);cam.rotation_euler=(Vector((-.95,-.45,.26))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=58
scene.render.filepath=str(OUT/'REALISM-ENV-001_prop_r4.png');bpy.ops.render.render(write_still=True)
# Отдельный технический вид днища: только видимость/камера/инспекционный свет, mesh не перемещается.
for ob in added_all:ob.hide_render=not ob.name.startswith('Bucket_')
bpy.ops.object.light_add(type='AREA',location=(-1.8,-1.2,-.45));inspection=bpy.context.object;inspection.data.energy=40;inspection.data.size=.35;inspection.rotation_euler=(Vector((-.99,-.49,.03))-inspection.location).to_track_quat('-Z','Y').to_euler()
cam.location=(-1.36,-1.04,-.26);cam.rotation_euler=(Vector((-.99,-.49,.08))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=58
scene.render.filepath=str(OUT/'REALISM-ENV-001_bucket-base-uv_r4.png');bpy.ops.render.render(write_still=True)
# Торцевое кольцо трубы с его реальной толщиной1мм и normal binding.
for ob in added_all:ob.hide_render=not ob.name.startswith('Downpipe_90mm')
inspection.location=(1.5,-1.1,.10);inspection.data.energy=20;inspection.data.size=.25;inspection.rotation_euler=(Vector((1.155,-.35,.20))-inspection.location).to_track_quat('-Z','Y').to_euler()
cam.location=(1.25,-.82,.015);cam.rotation_euler=(Vector((1.155,-.35,.20))-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=85
scene.render.filepath=str(OUT/'REALISM-ENV-001_pipe-end-uv_r4.png');bpy.ops.render.render(write_still=True)
(OUT/'blender-reimport-r4.json').write_text(json.dumps({'version':'r4','blender':bpy.app.version_string,'source_uv_fixes':source_fixes,'imports':imports,'views':{'prop':'same camera/HDRI/fill as r3, samples24/resolution1500x1250','bucket_base':'inspection underside, other objects hidden; temporary area lamp, geometry unchanged','pipe_end':'inspection macro, other objects hidden; temporary area lamp, geometry unchanged'},'unity':'not-verified'},indent=2)+'\n')
print('REALISM_ENV_R4_UV_REIMPORT_COMPLETE',flush=True)
