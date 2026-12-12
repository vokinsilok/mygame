import bpy,json
from pathlib import Path
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/PersonalLocker_v2.blend'))
for o in list(bpy.data.objects):
 if o.type in {'MESH','EMPTY'} and o.name!='Studio_floor': bpy.data.objects.remove(o,do_unlink=True)
bpy.ops.import_scene.gltf(filepath=str(P/'export/PersonalLocker_v2.glb'))
sc=bpy.context.scene; sc.render.filepath=str(P/'captures/v2_glb_reimport.png'); bpy.ops.render.render(write_still=True)
print('GLB_REIMPORT_RENDER_COMPLETE')
