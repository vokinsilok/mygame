"""Повторный съёмочный проход после удаления нулевых граней, без пересоздания ассета."""
import bpy,math,json,time
import numpy as np
from pathlib import Path
from mathutils import Vector
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-game-v1')
S=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/PersonalLocker_game_v1.blend'))
sc=bpy.context.scene; sc.render.threads_mode='FIXED'; sc.render.threads=3; sc.cycles.samples=32; sc.cycles.seed=0
cam=sc.camera; pivot=bpy.data.objects['Door_Pivot']; began=time.time(); shotdefs=[]
def vis(level):
 for o in bpy.data.objects:
  if o.type=='MESH' and o.name.startswith('Locker_'): o.hide_render=not o.name.endswith('LOD'+str(level))
def render(name,level,angle,distance=None):
 vis(level); pivot.rotation_euler.z=math.radians(angle); target=Vector((0,0,.94))
 if distance:
  cam.data.type='PERSP'; cam.data.lens=50; cam.data.sensor_width=36; cam.location=target+Vector((2.7,-4.3,1.61)).normalized()*distance
 else: cam.data.type='ORTHO'; cam.data.ortho_scale=2.52 if angle==0 else 2.75; cam.location=(2.7,-4.3,2.55)
 cam.rotation_euler=(target-cam.location).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=str(P/'captures'/f'{name}.png'); bpy.ops.render.render(write_still=True)
 shotdefs.append({'file':f'captures/{name}.png','lod':level,'doorDegrees':angle,'distanceMeters':distance,'cameraLocation':list(cam.location),'cameraTarget':list(target),'projection':cam.data.type,'lensMM':cam.data.lens if distance else None,'orthoScale':None if distance else cam.data.ortho_scale})
render('lod0_closed',0,0); render('lod0_open',0,-105)
for level,d in [(0,3),(1,8),(2,20)]:
 render(f'lod{level}_distance_{d}m',level,0,d)
 if level: render(f'lod0_reference_at_{d}m',0,0,d)
# Количественная справка к визуальным сравнениям, не критерий автоматической художественной приёмки.
def diff(a,b):
 ia=bpy.data.images.load(str(a),check_existing=False); ib=bpy.data.images.load(str(b),check_existing=False); assert ia.size[:]==ib.size[:]
 aa=np.empty(len(ia.pixels),np.float32); bb=np.empty(len(ib.pixels),np.float32); ia.pixels.foreach_get(aa); ib.pixels.foreach_get(bb); aa=aa.reshape(-1,4)[:,:3]; bb=bb.reshape(-1,4)[:,:3]; dv=np.abs(aa-bb); return {'meanAbsoluteLoadedRGB':float(dv.mean()),'maxAbsoluteLoadedRGB':float(dv.max()),'fractionPixelsAnyChannelOver001':float((dv.max(axis=1)>.01).mean())}
comparisons={
 'approvedVsLOD0Closed':diff(S/'captures/v2_closed.png',P/'captures/lod0_closed.png'),
 'LOD1VsLOD0At8m':diff(P/'captures/lod1_distance_8m.png',P/'captures/lod0_reference_at_8m.png'),
 'LOD2VsLOD0At20m':diff(P/'captures/lod2_distance_20m.png',P/'captures/lod0_reference_at_20m.png')}
(P/'checks/CAPTURES.json').write_text(json.dumps({'settings':{'engine':'Cycles CPU','threads':3,'samples':32,'seed':0,'colorTransform':'AgX','resolution':[1100,1100]},'shots':shotdefs,'comparisons':comparisons,'captureSeconds':time.time()-began,'note':'Числа приведены для воспроизводимости, не являются owner/QA acceptance.'},indent=2))
print('FINAL_CAPTURE_COMPLETE')
