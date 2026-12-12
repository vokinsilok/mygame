"""Адресный крупный офлайн кадр исправленного source UV-пятна Left; экспорт не меняет."""
import bpy,sys
from pathlib import Path
from mathutils import Vector,Matrix
OUT=Path(__file__).resolve().parent;sys.path.insert(0,str(OUT));import produce_hands as p
bpy.ops.wm.open_mainfile(filepath=str(OUT/'FPHands_Production.blend'))
for ob in bpy.context.scene.objects:
 if ob.type=='MESH':ob.hide_render=True;ob.hide_set(True)
ob=bpy.data.objects['Left_LOD0'];ob.hide_render=False;ob.hide_set(False)
center=Vector((.0256,.0152,.176));c=p.to_blender(center);cam=bpy.context.scene.camera;cam.location=p.to_blender(center+Vector((0,1,.12))*.8)
f=(c-cam.location).normalized();r=f.cross(p.to_blender((0,0,1))).normalized();up=r.cross(f).normalized();cam.rotation_euler=Matrix((r,up,-f)).transposed().to_euler();cam.data.ortho_scale=.075
sc=bpy.context.scene;sc.render.resolution_x=1000;sc.render.resolution_y=1000;sc.render.resolution_percentage=100;sc.cycles.samples=32;sc.render.filepath=str(OUT/'renders/left_finger_patch_closeup.png');bpy.ops.render.render(write_still=True)
