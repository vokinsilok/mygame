import bpy,json,hashlib
from pathlib import Path
from mathutils import Vector
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/s9-102/icons';D.mkdir(exist_ok=False)
source=R/'assets-source/s5/compact-smg-s9-v1/S9.blend';bpy.ops.wm.open_mainfile(filepath=str(source),load_ui=False,use_scripts=False)
for o in bpy.context.scene.objects:
    if o.type=='MESH':o.hide_render=o.name.endswith('LOD1')
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=32;scene.render.resolution_x=512;scene.render.resolution_y=512;scene.render.resolution_percentage=100;scene.render.film_transparent=True
scene.world=bpy.data.worlds.new('S9 icon studio');scene.world.use_nodes=True;back=next(n for n in scene.world.node_tree.nodes if n.type=='BACKGROUND');back.inputs['Color'].default_value=(.24,.27,.31,1);back.inputs['Strength'].default_value=.5
def aim(o,target):o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
for loc,power,size in [((.65,-.5,.7),40,.6),((-.5,-.1,.4),20,.5),((.1,.6,.6),50,.45)]:
    bpy.ops.object.light_add(type='AREA',location=loc);o=bpy.context.object;o.data.energy=power;o.data.shape='DISK';o.data.size=size;aim(o,(0,0,-.025))
bpy.ops.object.camera_add(location=(.65,-.75,.39));cam=bpy.context.object;cam.data.type='ORTHO';cam.data.ortho_scale=.82;aim(cam,(0,.015,-.03));scene.camera=cam;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.filepath=str(D/'S9.png');bpy.ops.render.render(write_still=True)
for o in scene.objects:
    if o.type=='MESH':o.hide_render=not(o.name.startswith('S9_Magazine')and o.name.endswith('LOD0'))
cam.data.ortho_scale=.225;cam.location=(.22,-.34,.04);aim(cam,(0,-.078,-.110));scene.render.filepath=str(D/'S9Magazine.png');bpy.ops.render.render(write_still=True)
(D.parent/'ICONS-SOURCE.json').write_text(json.dumps({'status':'TWO_ICONS_FROM_ORIGINAL_S9_MODEL_RENDERED_NOT_IMPORTED','sourceSha256':hashlib.sha256(source.read_bytes()).hexdigest(),'images':{p.name:hashlib.sha256(p.read_bytes()).hexdigest()for p in D.glob('*.png')},'oldAmmo9IconChanged':False},indent=2)+'\n')
