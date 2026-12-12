"""Повторное открытие сохранённого .blend и actual OBJ, без рендера/сохранения."""
from pathlib import Path
import bpy,json
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/environment/realism-v1-r6');W=Path('/Users/vokinsilok/DevGame/work/visual-slice-environment/realism-v1-r6')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/REALISM-ENV-001_r6.blend'))
reg=json.loads((P/'materials-r6.json').read_text());used=['Bucket_GalvanizedPaint_r6','Bucket_BareZinc_r6','Weathered_WindowTimber'];records=[];source_mats={name:bpy.data.materials[name] for name in used}
for name in used:
 mat=source_mats[name];maps=[];normals=[]
 for node in mat.node_tree.nodes:
  if node.type=='TEX_IMAGE':
   path=Path(bpy.path.abspath(node.image.filepath)).resolve();assert path.is_file() and path.is_relative_to(P)
   assert node.image.size[0]>0 and len(node.image.pixels)>0
   maps.append({'file':path.relative_to(P).as_posix(),'size':list(node.image.size),'colorspace':node.image.colorspace_settings.name})
  if node.type=='NORMAL_MAP':
   assert node.inputs['Color'].is_linked and node.outputs['Normal'].is_linked
   normals.append({'space':node.space,'strength':node.inputs['Strength'].default_value})
 assert len(maps)>=1
 if name!='Bucket_BareZinc_r6':assert len(normals)==1
 records.append({'material':name,'actual_loaded_images':maps,'normal_binding':normals})
before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(P/'export/r6/Bucket_32cm.obj'),forward_axis='NEGATIVE_Z',up_axis='Y');added=[ob for ob in bpy.data.objects if ob not in before and ob.type=='MESH'];missing=[]
for ob in added:
 for slot in ob.material_slots:
  name=next((name for name in used if slot.material and (slot.material.name==name or slot.material.name.startswith(name+'.'))),None)
  if name:slot.material=source_mats[name]
  else:missing.append(slot.material.name if slot.material else None)
assert len(added)==13 and not missing
physical=bpy.data.materials['Dusty_WindowGlass'].node_tree.nodes.get('Principled BSDF');assert abs(physical.inputs['Roughness'].default_value-.12)<1e-6
assert reg['Dusty_WindowGlass']['standard_alpha']==0.0
report={'status':'passed','saved_source_reopened':True,'obj_reimported':True,'mesh_parts':len(added),'missing_bindings':missing,'bucket_materials':records,'glass_registry_standard_alpha':0.0,'glass_cycles_roughness':physical.inputs['Roughness'].default_value,'source_saved':False,'unity':'not-verified'}
(W/'reopened-bindings-r6.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print('R6_REOPENED_BINDINGS_PASS',flush=True)
