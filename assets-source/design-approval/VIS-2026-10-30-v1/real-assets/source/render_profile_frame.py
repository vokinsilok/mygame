"""Review camera framing correction only; no production/source writes."""
import bpy,math,json,hashlib
from pathlib import Path
from mathutils import Vector
OUT=Path(__file__).resolve().parent.parent;REPO=OUT.parents[3]
def B(v):return Vector((v[0],v[2],v[1]))
bpy.ops.wm.open_mainfile(filepath=str(REPO/'assets-source/art-sample/realism-yard-v1/first-person-v4/source/realism-fp-v4.blend'),use_scripts=False)
scene=bpy.context.scene
# Inherit original v4 daylight. No close high-power studio override.
bpy.data.objects['V4_DaylightSun'].rotation_euler=Vector((-.7,.3,-1.0)).to_track_quat('-Z','Y').to_euler()
for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']:bpy.data.objects[n].hide_render=True
d=bpy.data.cameras.new('ReviewFullRifleProfile');c=bpy.data.objects.new('ReviewFullRifleProfile',d);bpy.context.collection.objects.link(c);c.location=B((1.7,-.215,.629));c.rotation_euler=(B((.17,-.215,.629))-c.location).to_track_quat('-Z','Y').to_euler();d.type='ORTHO';d.ortho_scale=1.25;d.clip_start=.01;scene.camera=c
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=24;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2;scene.render.resolution_x=1440;scene.render.resolution_y=810;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.render.film_transparent=False
scene.render.filepath=str(OUT/'renders/m700_side_existing_asset.png');bpy.ops.render.render(write_still=True)
p=OUT/'ASSET_FACTS.json';data=json.loads(p.read_text());data['renders']['m700_side_existing_asset.png']['orthoScaleMetres']=1.25;data['renders']['m700_side_existing_asset.png']['frame']='Full existing weapon, muzzle and buttstock retained in frame';data.setdefault('renderSHA256',{})['renders/m700_side_existing_asset.png']=hashlib.sha256((OUT/'renders/m700_side_existing_asset.png').read_bytes()).hexdigest();p.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
print('FULL_RIFLE_PROFILE_READY')
