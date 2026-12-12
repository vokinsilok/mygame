"""Five bounded contact frames from the authored Blender action clips."""
import bpy,json,sys
from pathlib import Path
from mathutils import Vector
OUT=Path(__file__).resolve().parent.parent
def B(v):return Vector((v[0],v[2],v[1]))
data=json.loads((OUT/'export/FP_M700_ACTIONS.json').read_text());clips={c['name']:c for c in data['clips']}
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/fp-m700-actions-v1.blend'),use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=2;scene.cycles.device='CPU';scene.cycles.samples=28
d=bpy.data.cameras.new('AnimationContactCamera');cam=bpy.data.objects.new('AnimationContactCamera',d);bpy.context.collection.objects.link(cam)
cam.location=B((.63,.12,.26));cam.rotation_euler=(B((.19,-.13,.45))-cam.location).to_track_quat('-Z','Y').to_euler();d.lens=53;d.clip_start=.01;scene.camera=cam
views=[('OpenBolt',.60,'01-open-grasp.png'),('OpenBolt',1.233333,'02-open-pulled.png'),('CloseBolt',.933333,'03-close-pushing.png'),('LoadFixedRound',.766667,'04-loading-present.png'),('LoadFixedRound',1.10,'05-loading-press.png')]
if '--loading-only' in sys.argv:views=[v for v in views if v[0]=='LoadFixedRound']
for name,t,filename in views:
    if name=='LoadFixedRound':
        cam.location=B((-.30,.18,.31));cam.rotation_euler=(B((.20,-.11,.50))-cam.location).to_track_quat('-Z','Y').to_euler();d.lens=58
    clip=clips[name]
    for obname,action in clip['actions'].items():bpy.data.objects[obname].animation_data.action=bpy.data.actions[action]
    scene.frame_set(1+round(t*30));sample=min(clip['samples'],key=lambda s:abs(s['t']-t))
    prop=bpy.data.objects['LoadRoundVisual'];prop.location=B(sample['round']['position'])
    for obname in ['LoadRoundCase','LoadRoundProjectile']:bpy.data.objects[obname].hide_render=not sample['round']['visible']
    scene.render.filepath=str(OUT/'preview'/filename);bpy.ops.render.render(write_still=True)
print('FIVE_CONTACT_FRAMES_READY',flush=True)
