"""Фактическое повторное открытие .blend, карт и линейных packed-каналов."""
import bpy,json,math,numpy as np,hashlib
from pathlib import Path
BASE=Path('/Users/vokinsilok/DevGame');ROOT=BASE/'assets-source/visual-slice/environment/realism-v1-r7'
bpy.ops.wm.open_mainfile(filepath=str(ROOT/'source/ENV-FACADE-007_r7.blend'))
R=json.loads((ROOT/'materials-r7.json').read_text());errors=[];images=[];packed=[];bindings=[];external={}
for key,rec in R.items():
 mat=bpy.data.materials.get(key)
 if mat is None:errors.append('missing_material:'+key);continue
 p=mat.node_tree.nodes.get('Principled BSDF');actual=[]
 for n in mat.node_tree.nodes:
  if n.type=='TEX_IMAGE' and n.image:
   path=Path(bpy.path.abspath(n.image.filepath)).resolve()
   if not path.is_file():errors.append('missing_bound_image:'+str(path));continue
   # filepath_raw был установлен до сохранения .blend; чтение pixels подтверждает decode.
   n.image.reload();n.image.pixels[0];actual.append({'path':str(path.relative_to(BASE)),'size':list(n.image.size),'colorspace':n.image.colorspace_settings.name,'sha256':hashlib.sha256(path.read_bytes()).hexdigest()})
 bindings.append({'material':key,'bound_images':actual,'roughness_scalar':p.inputs['Roughness'].default_value,'transmission':p.inputs['Transmission Weight'].default_value,'ior':p.inputs['IOR'].default_value,'alpha':p.inputs['Alpha'].default_value})
 if key.endswith('_r7') and rec['maps'].get('MetallicSmoothness'):
  path=(ROOT/rec['maps']['MetallicSmoothness']).resolve();im=bpy.data.images.load(str(path),check_existing=False);im.colorspace_settings.name='Non-Color';a=np.empty(len(im.pixels),np.float32);im.pixels.foreach_get(a);a=a.reshape(im.size[1],im.size[0],4)
  if rec['maps'].get('Roughness'):
   rough=bpy.data.images.load(str((ROOT/rec['maps']['Roughness']).resolve()),check_existing=False);rough.colorspace_settings.name='Non-Color';v=np.empty(len(rough.pixels),np.float32);rough.pixels.foreach_get(v);v=v.reshape(rough.size[1],rough.size[0],4)[:,:,0]
  else:v=np.full(a.shape[:2],rec['roughness_fallback'])
  adiff=float(np.max(np.abs(a[:,:,3]-(1-v))));mdiff=float(np.max(np.abs(a[:,:,0]-rec['metallic'])));gb=float(np.max(a[:,:,1:3]));ok=adiff<=1/255+1e-6 and mdiff<=1/255+1e-6 and gb<=1/255+1e-6
  if not ok:errors.append('packed_channels:'+key)
  packed.append({'material':key,'pixels':int(a.shape[0]*a.shape[1]),'max_abs_A_minus_1_roughness':adiff,'max_abs_R_minus_metallic':mdiff,'max_GB':gb,'passed':ok})
# Замороженные vendor/provenance/license и карты зависимостей описываются точными хешами.
for path in [BASE/'assets-source/visual-slice/environment/realism-v1-r5/vendor/resource-provenance.json',BASE/'assets-source/visual-slice/environment/realism-v1-r5/vendor/licenses/PolyHaven-license-2026-10-22.html']:
 external[str(path.relative_to(BASE))]=hashlib.sha256(path.read_bytes()).hexdigest()
res={'status':'passed' if not errors else 'failed','blender':bpy.app.version_string,'source_reopened':True,'materials':bindings,'packed':packed,'external_provenance':external,'errors':errors,'limit':'Это проверка Blender/PNG; Unity Standard не исполнялся.'}
(ROOT/'evidence/reopened-materials-r7.json').write_text(json.dumps(res,ensure_ascii=False,indent=2)+'\n');print('SAVED_R7_MATERIALS',res['status'],errors)
