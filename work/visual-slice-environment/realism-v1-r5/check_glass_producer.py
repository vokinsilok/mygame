"""Регрессия реального helper: glass=True → shader/metadata .12, packed .88."""
import bpy,ast,json,math
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame');NEW=ROOT/'assets-source/visual-slice/environment/realism-v1-r5';OLD=ROOT/'assets-source/visual-slice/environment/realism-v1-r4';OUT=ROOT/'work/visual-slice-environment/realism-v1-r5'
(OUT/'glass-consistency-r5.json').unlink(missing_ok=True)

def run_helper(package,label):
 tree=ast.parse((package/'source/create_realism.py').read_text());defs=[node for node in tree.body if isinstance(node,ast.FunctionDef) and node.name in ['material','image','source_path','convert_maps']]
 module=ast.Module(body=defs,type_ignores=[]);ast.fix_missing_locations(module)
 ns={'bpy':bpy,'json':json,'Path':Path,'ROOT':package,'TEX':package/'textures','VENDOR':package/'vendor','MATS':{},'REG':{}}
 exec(compile(module,str(package/'source/create_realism.py'),'exec'),ns)
 mat=ns['material']('GLASS_REGRESSION_'+label,glass=True);effective=mat.node_tree.nodes.get('Principled BSDF').inputs['Roughness'].default_value;declared=ns['REG'][mat.name]['roughness_fallback']
 return {'shader_effective_roughness':effective,'registry_roughness_fallback':declared,'coherent':abs(effective-declared)<1e-6,'expected_smoothness':1-effective,'standard_alpha':ns['REG'][mat.name].get('standard_alpha')}
old=run_helper(OLD,'r4');current=run_helper(NEW,'r5');assert not old['coherent'];assert current['coherent'];assert abs(current['shader_effective_roughness']-.12)<1e-6
assert current['standard_alpha']==0.0
bpy.ops.wm.open_mainfile(filepath=str(NEW/'source/REALISM-ENV-001_r5.blend'));p=bpy.data.materials['Dusty_WindowGlass'].node_tree.nodes.get('Principled BSDF');effective=p.inputs['Roughness'].default_value
reg=json.loads((NEW/'materials-r2.json').read_text())['Dusty_WindowGlass'];assert abs(effective-reg['roughness_fallback'])<1e-6
assert reg['standard_alpha']==0.0 and 'standard_base_alpha' not in reg
physical={'roughness':effective,'transmission':p.inputs['Transmission Weight'].default_value,'ior':p.inputs['IOR'].default_value,'alpha':p.inputs['Alpha'].default_value}
assert physical['transmission']==physical['alpha']==1.0 and abs(physical['ior']-1.52)<1e-6
im=bpy.data.images.load(str(NEW/reg['maps']['MetallicSmoothness']),check_existing=False);im.colorspace_settings.name='Non-Color';pixels=list(im.pixels);samples=[pixels[i:i+4] for i in range(0,len(pixels),4)]
assert all(abs(v[0])<1e-6 and abs(v[1])<1e-6 and abs(v[2])<1e-6 and abs(v[3]-(1-effective))<=1/255 for v in samples)
registry=json.loads((NEW/'materials-r2.json').read_text());source_materials={name:bpy.data.materials[name] for name in registry if name in bpy.data.materials}
for ob in list(bpy.data.objects):bpy.data.objects.remove(ob,do_unlink=True)
imported=[]
for filename,parts,tris in [('Bucket_32cm.obj',7,5484),('Context_Ground.obj',2,8638),('Facade_Window_3m.obj',71,18552)]:
 before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(NEW/'export/r5'/filename));objects=[ob for ob in bpy.data.objects if ob not in before and ob.type=='MESH'];missing=[];bound=0
 for ob in objects:
  for slot in ob.material_slots:
   match=next((name for name in registry if slot.material and (slot.material.name==name or slot.material.name.startswith(name+'.'))),None)
   if match and match in source_materials:slot.material=source_materials[match];bound+=1
   else:missing.append(slot.material.name if slot.material else None)
 triangles=sum(sum(len(poly.vertices)-2 for poly in ob.data.polygons) for ob in objects)
 assert len(objects)==parts and triangles==tris and not missing,(filename,len(objects),triangles,missing)
 imported.append({'path':'export/r5/'+filename,'mesh_parts':len(objects),'triangles':triangles,'material_slots_bound_to_source':bound,'missing_bindings':missing})
report={'status':'passed','baseline_r4_mismatch_reproduced':old,'r5_real_producer':current,'actual_blend_physical_glass':physical,'r5_registry_roughness':reg['roughness_fallback'],'packed_pixels':len(samples),'packed_alpha_range':[min(v[3] for v in samples),max(v[3] for v in samples)],'expected_smoothness':.88,'quantization_tolerance':1/255,'source_blend_changed':False,'glass_standard_alpha':reg['standard_alpha'],'actual_obj_reimport':imported,'limits':['Standard alpha0/Transparent — выбранный куратором renderer fallback; не гарантирует совпадение Cycles transmission/рефракции/окружения.','Unity/GUI/рендер не запускались в этой регрессии; frozen r3/r4 не менялись.','Повторный импорт подтверждает открытие прежней геометрии и material slots; Standard shader в Blender не исполняется.']}
(OUT/'glass-consistency-r5.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print('GLASS_CONSISTENCY_R5_PASS',flush=True)
