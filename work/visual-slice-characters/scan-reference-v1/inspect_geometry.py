"""Изолированный осмотр геометрии скана; внешний код не загружается."""
import bpy,json,math
from pathlib import Path
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/scan-reference-v1')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(P/'upstream/Head.fbx'),use_anim=False)
r=[]
for o in bpy.context.scene.objects:
 if o.type!='MESH':continue
 pts=[o.matrix_world@v.co for v in o.data.vertices]
 r.append({'name':o.name,'vertices':len(pts),'triangles':sum(len(p.vertices)-2 for p in o.data.polygons),'dimensions':list(o.dimensions),'matrix':list(map(list,o.matrix_world)),'bounds':[[min(v[i] for v in pts) for i in range(3)],[max(v[i] for v in pts) for i in range(3)]],'materials':[m.name for m in o.data.materials],'uv_layers':[u.name for u in o.data.uv_layers]})
(P/'raw-import-report.json').write_text(json.dumps(r,indent=2))
# Контрольные силуэты показывают реальную ориентацию исходного файла.
from mathutils import Vector
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];pts=[o.matrix_world@v.co for o in meshes for v in o.data.vertices];low=Vector([min(v[i] for v in pts) for i in range(3)]);high=Vector([max(v[i] for v in pts) for i in range(3)]);center=(low+high)*.5;size=max(high-low)
world=bpy.data.worlds.new('Inspection');world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.15,.15,.15,1);bpy.context.scene.world=world
for loc in [(2,-3,3),(-2,-1,1)]:
 bpy.ops.object.light_add(type='AREA',location=center+Vector(loc)*size);bpy.context.object.data.energy=300*size*size;bpy.context.object.data.size=size*2;bpy.context.object.rotation_euler=(center-bpy.context.object.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=center+Vector((0,-4,0))*size);c=bpy.context.object;c.rotation_euler=(center-c.location).to_track_quat('-Z','Y').to_euler();c.data.clip_start=size*.001;c.data.clip_end=size*100;c.data.type='ORTHO';c.data.ortho_scale=size*1.2
s=bpy.context.scene;s.camera=c;s.render.engine='CYCLES';s.cycles.device='CPU';s.cycles.samples=16;s.render.threads_mode='FIXED';s.render.threads=4;s.render.resolution_x=700;s.render.resolution_y=700;s.render.resolution_percentage=100;s.render.filepath=str(P/'raw-orientation.png');bpy.ops.render.render(write_still=True)
print(json.dumps(r))
