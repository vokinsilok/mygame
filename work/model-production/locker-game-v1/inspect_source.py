import bpy,json
from pathlib import Path
p=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1/source/PersonalLocker_v2.blend')
bpy.ops.wm.open_mainfile(filepath=str(p))
print('SOURCE_OBJECTS',json.dumps([{'name':o.name,'parent':o.parent.name if o.parent else None,'type':o.type,'mods':[(m.type,getattr(m,'segments',None)) for m in o.modifiers]} for o in bpy.data.objects if o.type=='MESH' and o.name!='Studio_floor' and not o.name.startswith('COL_')]))
print('RENDER',bpy.context.scene.render.resolution_x,bpy.context.scene.render.resolution_y)
