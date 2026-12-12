import bpy,json
from pathlib import Path
R=Path(__file__).resolve().parents[3];P=Path(__file__).resolve().parent;out={}
for source in [True,False]:
 if source:bpy.ops.wm.open_mainfile(filepath=str(R/'assets-source/s4/actors-and-vehicles/actors/zombified-stalker/zombified-stalker.blend'))
 else:
  bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(R/'assets-source/s4/actors-and-vehicles/actors/zombified-stalker/zombified-stalker.fbx'),use_anim=True)
 rig=next(o for o in bpy.context.scene.objects if o.type=='ARMATURE');act=next(a for a in bpy.data.actions if a.name=='Death' or a.name.endswith('|Death'));rig.animation_data.action=act;rig.animation_data.action_slot=act.slots[0]
 row={'action':act.name,'channels':[],'frames':{}}
 for lay in act.layers:
  for st in lay.strips:
   for bag in st.channelbags:
    for fc in bag.fcurves:
     if 'Pelvis' in fc.data_path and ('location' in fc.data_path or 'rotation' in fc.data_path):row['channels'].append({'path':fc.data_path,'array_index':fc.array_index,'range':[min(k.co.y for k in fc.keyframe_points),max(k.co.y for k in fc.keyframe_points)]})
 for f in [1,24,48]:
  bpy.context.scene.frame_set(f);bpy.context.view_layer.update();pb=rig.pose.bones['Pelvis'];row['frames'][f]={'location':list(pb.location),'head':list(pb.head),'matrix_translation':list(pb.matrix.translation),'rotation':list(pb.rotation_euler),'connected':pb.bone.use_connect,'rig_location':list(rig.location)}
 out['source' if source else 'fbx']=row
(P/'death-channels.json').write_text(json.dumps(out,indent=2)+'\n');print(json.dumps(out))
