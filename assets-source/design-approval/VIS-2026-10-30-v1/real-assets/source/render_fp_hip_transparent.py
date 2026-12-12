"""One actual 3D design PNG with alpha; read-only v4, no 2D retouch/export."""
import bpy,json,hashlib,math
from pathlib import Path
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3]
source=REPO/'assets-source/art-sample/realism-yard-v1/first-person-v4/source/realism-fp-v4.blend'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
before=sha(source)
bpy.ops.wm.open_mainfile(filepath=str(source),use_scripts=False)
scene=bpy.context.scene;scene.camera=bpy.data.objects['FP_Camera']
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=24;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2
scene.render.resolution_x=1440;scene.render.resolution_y=810;scene.render.resolution_percentage=100
scene.render.film_transparent=True;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.image_settings.color_depth='8'
name='fp_hip_existing_v4_transparent.png';output=OUT/'renders'/name;scene.render.filepath=str(output);bpy.ops.render.render(write_still=True)
p=OUT/'ASSET_FACTS.json';facts=json.loads(p.read_text());facts['renders'][name]={'purpose':'Actual existing v4 FP hip RGBA for DESIGN composition only; no 2D retouch','size':[1440,810],'sha256':sha(output),'provenance':'Same read-only v4 blend, original SUN2/sky/ColorManagement/FOV70/materials/geometry as opaque hip; only film_transparent=True and PNG RGBA output','sourceBlendSHA256':before,'sourceBlendSHAUnchanged':sha(source)==before,'verticalFOVDegrees':math.degrees(scene.camera.data.angle_y),'colorMode':'RGBA8','filmTransparent':True}
facts['review']['renderCount']=len(facts['renders']);facts['review']['transparentHipPurpose']='UI design coordinator may compose this actual 3D pose over a concept world/HUD; resulting composition remains DESIGN, not a game frame.'
p.write_text(json.dumps(facts,ensure_ascii=False,indent=2)+'\n')
print('TRANSPARENT_HIP_DESIGN_PNG_READY')
