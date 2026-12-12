import bpy,json
from pathlib import Path
out=Path('/Users/vokinsilok/DevGame/assets-source/art-sample/realism-yard-v1/first-person')
src=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
bpy.ops.wm.open_mainfile(filepath=str(src/'source/VaranBan_KolyaGastroler/KolaGastroler.blend'),use_scripts=False)
rig=next(o for o in bpy.data.objects if o.type=='ARMATURE')
mesh=next(o for o in bpy.data.objects if o.type=='MESH')
data={'rig':rig.name,'mesh':mesh.name,'matrix':list(map(list,mesh.matrix_world)), 'bones':{b.name:{'head':list(b.head_local),'tail':list(b.tail_local),'x':list(b.x_axis),'y':list(b.y_axis),'z':list(b.z_axis)} for b in rig.data.bones if 'hand' in b.name or b.name in ['jnt_r_fore_arm','jnt_l_fore_arm','jnt_r_arm','jnt_l_arm']},'materials':[m.name for m in mesh.data.materials]}
(out/'source/character-anatomy.json').write_text(json.dumps(data,indent=2))
print('Character anatomy written',len(data['bones']))
