"""Read-only authoring QA: reopen source, then reimport actual FBX exports.
No Unity process, gameplay test or data service is used.
"""
import bpy,json,hashlib,math
from pathlib import Path
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[3];BASE=ROOT/'assets-source/s4/actors-and-vehicles';OUT=Path(__file__).resolve().parent
manifest=json.loads((BASE/'MANIFEST.json').read_text());report={'method':'Blender source reopen and FBX roundtrip inspection; no Unity/game claim','assets':[]}
def bounds(obs):
 pts=[o.matrix_world@v.co for o in obs for v in o.data.vertices]
 a=[[p.x,p.z,-p.y] for p in pts]
 return [max(p[i] for p in a)-min(p[i] for p in a) for i in range(3)]
for entry in manifest['assets']:
 key=entry.get('profile_key',entry.get('model_id'));row={'key':key,'kind':entry['kind']}
 bpy.ops.wm.open_mainfile(filepath=str(BASE/entry['files']['blend']));root=bpy.data.objects.get(key)
 meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];objects=list(bpy.context.scene.objects)
 row['source_meshes']=len(meshes);row['source_meshes_without_parent']=[o.name for o in meshes if o.parent is None]
 row['root_identity']=root is not None and root.location.length<1e-6 and root.rotation_euler.to_matrix().is_identity and all(abs(k-1)<1e-6 for k in root.scale)
 row['foreign_asset_roots']=[o.name for o in objects if o.parent is None and o!=root]
 row['all_meshes_uv']=all(bool(o.data.uv_layers) for o in meshes)
 row['missing_textures']=[im.filepath for im in bpy.data.images if im.source=='FILE' and im.filepath and not Path(bpy.path.abspath(im.filepath)).exists()]
 row['material_bindings']={}
 for material in {m for o in meshes for m in o.data.materials if m}:
  bs=material.node_tree.nodes.get('Principled BSDF') if material.use_nodes else None
  data={'base_colour_rgba':list(bs.inputs['Base Color'].default_value) if bs else list(material.diffuse_color),'roughness':bs.inputs['Roughness'].default_value if bs else None,'metallic':bs.inputs['Metallic'].default_value if bs else None,'alpha':bs.inputs['Alpha'].default_value if bs else None,'textures':{}}
  if material.use_nodes:
   for node in material.node_tree.nodes:
    if node.type=='TEX_IMAGE' and node.image:
     p=Path(bpy.path.abspath(node.image.filepath));data['textures'][node.label or p.stem]=str(p.relative_to(BASE)) if p.is_relative_to(BASE) else str(p)
  row['material_bindings'][material.name]=data
 if entry['kind']=='actor':
  rig=bpy.data.objects.get('Armature');body=bpy.data.objects['Body_LOD0'];weights=[sum(g.weight for g in v.groups) for v in body.data.vertices]
  row['source_bones']=len(rig.data.bones);row['source_actions']=[a.name for a in bpy.data.actions];row['unweighted_vertices']=sum(w<1e-5 for w in weights);row['weight_sum_range']=[min(weights),max(weights)];row['max_influences_lod0']=max(len(v.groups) for v in body.data.vertices)
  row['aim_pivot']=bpy.data.objects.get('AimPivot') is not None
  ap=bpy.data.objects.get('AimPivot');co=ap.matrix_world.translation;row['aim_pivot_parent_type']=ap.parent_type;row['aim_pivot_parent_bone']=ap.parent_bone;row['aim_pivot_rest_world_unity_m']=[co.x,co.z,-co.y]
  if key=='zombified-stalker':
   idle=ap.matrix_world.translation.copy();rig.animation_data.action=bpy.data.actions['Death'];rig.animation_data.action_slot=bpy.data.actions['Death'].slots[0];bpy.context.scene.frame_set(48);bpy.context.view_layer.update();row['weapon_pivot_death_displacement_m']=(ap.matrix_world.translation-idle).length
   rig.animation_data.action=None
 else:
  row['seat_anchors']=len([o for o in objects if o.name.startswith('Seat_')]);row['eyes_nested']=all(bpy.data.objects.get(f'Eye_{i:02d}') is not None and bpy.data.objects[f'Eye_{i:02d}'].parent==bpy.data.objects.get(f'Seat_{i:02d}') for i in range(entry['seats']))
 # Inspect the shipped interchange file itself, not merely the scene used for export.
 bpy.ops.wm.read_factory_settings(use_empty=True)
 bpy.ops.import_scene.fbx(filepath=str(BASE/entry['files']['fbx']),use_anim=True,automatic_bone_orientation=False)
 imported=list(bpy.context.scene.objects);im=[o for o in imported if o.type=='MESH'];ar=[o for o in imported if o.type=='ARMATURE']
 row['fbx_meshes']=len(im);row['fbx_armatures']=len(ar);row['fbx_actions']=[a.name for a in bpy.data.actions];row['fbx_all_uv']=all(bool(o.data.uv_layers) for o in im)
 if entry['kind']=='actor':
  # FBX has node transforms, not Blender's edit-bone connections. The importer
  # infers connected=True for single-child chains, which then ignores valid
  # imported LclTranslation curves. Disable only that display inference in this
  # temporary roundtrip scene; no FBX/BLEND file is rewritten.
  rig=ar[0];row['importer_connected_bones_before']=sum(b.use_connect for b in rig.data.bones)
  bpy.context.view_layer.objects.active=rig;bpy.ops.object.mode_set(mode='EDIT')
  for bone in rig.data.edit_bones:bone.use_connect=False
  bpy.ops.object.mode_set(mode='OBJECT');row['roundtrip_display_connections_disabled']=True
 rr=bpy.data.objects.get(key);row['fbx_root_present']=rr is not None
 row['fbx_root_identity']=rr is not None and rr.location.length<1e-5 and rr.rotation_euler.to_quaternion().angle<1e-5 and all(abs(v-1)<1e-5 for v in rr.scale)
 if entry['kind']=='vehicle':
  row['fbx_seat_anchors']=len([o for o in imported if o.name.startswith('Seat_')]);row['fbx_eyes_nested']=all(bpy.data.objects.get(f'Eye_{i:02d}') is not None and bpy.data.objects[f'Eye_{i:02d}'].parent==bpy.data.objects.get(f'Seat_{i:02d}') for i in range(entry['seats']))
 lod0names=set(entry['lods'][0]['meshes']);lod0=[o for o in im if o.name in lod0names];row['fbx_lod0_dimensions_m']=bounds(lod0) if lod0 else None
 expected=entry['lods'][0]['bounds_unity_m']['size'];row['roundtrip_dimension_delta_m']=[abs(a-b) for a,b in zip(row['fbx_lod0_dimensions_m'] or [],expected)]
 if entry['kind']=='actor':
  rig=ar[0];pb=rig.pose.bones['Pelvis'];before=(rig.matrix_world@pb.bone.head_local).z
  action=next(a for a in bpy.data.actions if a.name=='Death' or a.name.endswith('|Death'));rig.animation_data.action=action;rig.animation_data.action_slot=action.slots[0];bpy.context.scene.frame_set(1);bpy.context.scene.frame_set(48);bpy.context.view_layer.update()
  delta=rig.matrix_world@pb.matrix@pb.bone.matrix_local.inverted()@rig.matrix_world.inverted();up=(delta.to_3x3()@Vector((0,0,1))).normalized()
  row['fbx_death_world_up_dot']=abs(up.z);row['fbx_death_vertical_displacement_m']=before-(rig.matrix_world@pb.head).z
 row['source_sha_matches']=hashlib.sha256((BASE/entry['files']['blend']).read_bytes()).hexdigest()==entry['files']['blend_sha256'];row['fbx_sha_matches']=hashlib.sha256((BASE/entry['files']['fbx']).read_bytes()).hexdigest()==entry['files']['fbx_sha256']
 report['assets'].append(row);print('INSPECTED',key,'meshes',len(im),'actions',len(row['fbx_actions']),flush=True)
 (OUT/'export-inspection.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('INSPECTION_FINISHED',len(report['assets']))
