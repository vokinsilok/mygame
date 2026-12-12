import bpy,json
from pathlib import Path
from mathutils import Vector
R=Path(__file__).resolve().parents[3];P=Path(__file__).resolve().parent
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(R/'assets-source/s4/actors-and-vehicles/actors/zombified-stalker/zombified-stalker.fbx'),use_anim=True)
rig=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE');out={'rig':rig.name,'actions':[]}
for a in bpy.data.actions:
 row={'action':a.name,'range':list(a.frame_range),'slots':[]};rig.animation_data.action=a
 for slot in a.slots:
  rig.animation_data.action_slot=slot;bpy.context.scene.frame_set(1);bpy.context.view_layer.update();p1=rig.pose.bones['Pelvis'].matrix.copy();bpy.context.scene.frame_set(48);bpy.context.view_layer.update();p2=rig.pose.bones['Pelvis'].matrix.copy()
  row['slots'].append({'identifier':slot.identifier,'display_name':slot.name_display,'translation_delta':(p1.translation-p2.translation).length,'rotation_delta':p1.to_quaternion().rotation_difference(p2.to_quaternion()).angle})
 out['actions'].append(row)
(P/'animation-slot-inspection.json').write_text(json.dumps(out,indent=2)+'\n');print(json.dumps(out))
