"""Материальный diff r5: неизменность геометрии/прочих ресурсов и точный scope."""
import json,hashlib,difflib
from pathlib import Path
from PIL import Image
REPO=Path('/Users/vokinsilok/DevGame');OLD=REPO/'assets-source/visual-slice/environment/realism-v1-r4';NEW=REPO/'assets-source/visual-slice/environment/realism-v1-r5';OUT=REPO/'work/visual-slice-environment/realism-v1-r5'
expected={'source/create_realism.py','source/finalize_realism_r2.py','source/STANDARD_BINDING.md','materials.json','materials-r2.json','textures/Dusty_WindowGlass_MetallicSmoothness.png'}
oldmanifest=json.loads((OLD/'manifest-sha256.json').read_text());changes=[p for p in oldmanifest['files'] if p not in {'HANDOFF.json','PASSPORT.md'} and (OLD/p).read_bytes()!=(NEW/p).read_bytes()]
assert set(changes)==expected,changes
fields={};absent='<absent>'
for filename in ['materials.json','materials-r2.json']:
 a=json.loads((OLD/filename).read_text());b=json.loads((NEW/filename).read_text());diff=[];assert a.keys()==b.keys()
 for key in a:
  for prop in sorted(a[key].keys()|b[key].keys()):
   before=a[key].get(prop,absent);after=b[key].get(prop,absent)
   if before!=after:diff.append({'material':key,'field':prop,'before':before,'after':after})
 target=[{'material':'Dusty_WindowGlass','field':'roughness_fallback','before':.75,'after':.12},{'material':'Dusty_WindowGlass','field':'standard_alpha','before':absent,'after':0.0}]
 if filename=='materials-r2.json':target.append({'material':'Dusty_WindowGlass','field':'standard_base_alpha','before':.24,'after':absent})
 assert diff==target,diff;fields[filename]=diff
export_diffs=[]
for oldpath in sorted((OLD/'export/r4').glob('*')):
 newpath=NEW/'export/r5'/oldpath.name;a=oldpath.read_bytes();b=newpath.read_bytes()
 if oldpath.name=='Facade_Window_3m.mtl':
  assert b==a.replace(b'newmtl Dusty_WindowGlass\nKd 0.86 0.92 0.88\nd 0.24\n',b'newmtl Dusty_WindowGlass\nKd 0.86 0.92 0.88\nd 0.0\n') and a!=b
  export_diffs.append({'file':newpath.relative_to(NEW).as_posix(),'field':'Dusty_WindowGlass/d','before':.24,'after':0.0})
 else:assert a==b,oldpath
assert(OLD/'source/REALISM-ENV-001_r4.blend').read_bytes()==(NEW/'source/REALISM-ENV-001_r5.blend').read_bytes()
oldim=Image.open(OLD/'textures/Dusty_WindowGlass_MetallicSmoothness.png');newim=Image.open(NEW/'textures/Dusty_WindowGlass_MetallicSmoothness.png');oldpixels=list(oldim.get_flattened_data());newpixels=list(newim.get_flattened_data());assert oldim.size==newim.size==(16,16) and len(oldpixels)==len(newpixels)==256
assert all(p[:3]==q[:3]==(0,0,0) and p[3]==64 and q[3]==224 for p,q in zip(oldpixels,newpixels))
frozen={}
for base in [REPO/'assets-source/visual-slice/environment/realism-v1',OLD]:
 m=json.loads((base/'manifest-sha256.json').read_text());bad=[p for p,sha in m['files'].items() if hashlib.sha256((base/p).read_bytes()).hexdigest()!=sha];assert not bad;frozen[base.name]={'files':len(m['files']),'changed':bad,'manifest_sha256':hashlib.sha256((base/'manifest-sha256.json').read_bytes()).hexdigest()}
source_diffs={p:list(difflib.unified_diff((OLD/p).read_text().splitlines(),(NEW/p).read_text().splitlines(),fromfile='r4/'+p,tofile='r5/'+p,lineterm='')) for p in ['source/create_realism.py','source/finalize_realism_r2.py']}
report={'status':'passed','changed_inherited_producer_material_files':sorted(changes),'registry_field_diffs':fields,'active_export_material_diff':export_diffs,'mesh_uv_normal_bytes_identical':True,'active_obj_exports_identical':sorted(p.name for p in (NEW/'export/r5').glob('*.obj')),'other_two_active_mtl_identical':True,'source_blend_bytes_identical':True,'other_48_texture_png_identical':True,'glass_packed':{'pixels':len(newpixels),'RGB_unchanged':[0,0,0],'old_A_byte':64,'new_A_byte':224,'target_smoothness':.88,'quantized_smoothness':224/255},'standard_alpha_is_separate_from_packed_A':True,'frozen_baselines':frozen,'tangent_geometry_uv_unchanged':True,'source_diffs':source_diffs,'scope_explanation':'Помимо перечисленных материальных изменений, в r5 добавлены именованные копии активных export/source/geometry, доказательства и новый handoff/паспорт/manifest; исторические копии внутри пакета остаются прежними.'}
(OUT/'material-only-diff-r5.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print(json.dumps({k:report[k] for k in ['status','changed_inherited_producer_material_files','active_export_material_diff','mesh_uv_normal_bytes_identical','source_blend_bytes_identical','frozen_baselines']},ensure_ascii=False))
