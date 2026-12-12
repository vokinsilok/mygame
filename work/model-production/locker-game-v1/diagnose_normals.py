import bpy,json
from mathutils import Vector
P='/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-game-v1/'
bpy.ops.wm.open_mainfile(filepath=P+'source/PersonalLocker_game_v1.blend')
for name in ['Locker_Body_LOD0','Locker_Door_LOD0','Locker_Body_LOD1','Locker_Door_LOD1','Locker_Body_LOD2','Locker_Door_LOD2']:
 o=bpy.data.objects[name]; me=o.data
 print('SOURCE_NORMAL',name,'custom',me.has_custom_normals,'zero',sum(n.vector.length<.5 for n in me.corner_normals),'smoothfaces',sum(p.use_smooth for p in me.polygons),'loops',len(me.loops),'zeroarea',sum(p.area<1e-14 for p in me.polygons))
for o in list(bpy.data.objects): bpy.data.objects.remove(o,do_unlink=True)
bpy.ops.import_scene.fbx(filepath=P+'export/PersonalLocker_game_v1.fbx',use_custom_normals=True)
for o in bpy.data.objects:
 if o.type!='MESH': continue
 me=o.data
 print('IMPORT_NORMAL',o.name,'custom',me.has_custom_normals,'zero',sum(n.vector.length<.5 for n in me.corner_normals),'smoothfaces',sum(p.use_smooth for p in me.polygons),'loops',len(me.loops),'zeroarea',sum(p.area<1e-14 for p in me.polygons))
