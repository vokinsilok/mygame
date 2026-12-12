"""Рендер реальных исходников: профиль, задний вид и пробная деформация."""
import bpy,sys,math
from pathlib import Path
from mathutils import Vector
variant=sys.argv[sys.argv.index('--')+1]
p=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/v1')/variant
bpy.ops.wm.open_mainfile(filepath=str(p/(variant+'.blend')))
s=bpy.context.scene;s.cycles.samples=16;s.render.resolution_x=700;s.render.resolution_y=850
cam=s.camera
for label,loc in [('front',(0,-5,1.05)),('side',(5,0,1.05)),('back',(0,5,1.05))]:
    cam.location=loc;cam.rotation_euler=(Vector((0,0,.92 if variant=='male' else .87))-cam.location).to_track_quat('-Z','Y').to_euler()
    s.render.filepath=str(p/(variant+'_'+label+'.png'));bpy.ops.render.render(write_still=True)
cam.location=(2.5,-4.7,2.05);cam.rotation_euler=(Vector((0,0,.92))-cam.location).to_track_quat('-Z','Y').to_euler()
rig=bpy.data.objects['DevGameRig_v1']
for tr in rig.animation_data.nla_tracks:tr.mute=tr.name!='WalkProbe'
s.render.resolution_x=400;s.render.resolution_y=480;s.cycles.samples=8
frames=p/'probe-frames';frames.mkdir(exist_ok=True)
for f in [1,4,7,10,13,16,19,22,25]:
    s.frame_set(f);s.render.filepath=str(frames/(str(f).zfill(3)+'.png'));bpy.ops.render.render(write_still=True)
