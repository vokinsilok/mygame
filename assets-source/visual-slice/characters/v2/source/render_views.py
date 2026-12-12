"""Сопоставимые виды реальной модели v2; студия и общая камера совпадают с v1."""
import bpy,sys,json
from pathlib import Path
from mathutils import Vector
variant=sys.argv[sys.argv.index('--')+1]
p=Path.cwd()/'assets-source/visual-slice/characters/v2'/variant
bpy.ops.wm.open_mainfile(filepath=str(p/(variant+'.blend')))
s=bpy.context.scene;s.cycles.samples=24;s.render.resolution_x=700;s.render.resolution_y=850
for label,loc in [('front',(0,-5,1.05)),('side',(5,0,1.05)),('back',(0,5,1.05))]:
    s.camera.location=loc;s.camera.rotation_euler=(Vector((0,0,.92 if variant=='male' else .87))-s.camera.location).to_track_quat('-Z','Y').to_euler()
    s.render.filepath=str(p/(variant+'_'+label+'.png'));bpy.ops.render.render(write_still=True)
s.camera.location=(1.2,-4,1.76);s.camera.rotation_euler=(Vector((0,0,1.67 if variant=='male' else 1.58))-s.camera.location).to_track_quat('-Z','Y').to_euler();s.camera.data.ortho_scale=.42
s.render.resolution_x=900;s.render.resolution_y=900;s.render.filepath=str(p/(variant+'_head_detail.png'));bpy.ops.render.render(write_still=True)
