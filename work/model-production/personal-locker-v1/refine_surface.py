import bpy, numpy as np, math, json, time
from pathlib import Path
from mathutils import Vector
P=Path('/Users/vokinsilok/DevGame/assets-source/model-production/personal-locker-v1')
bpy.ops.wm.open_mainfile(filepath=str(P/'source/PersonalLocker_v1.blend'))
rng=np.random.default_rng(913); N=1024; yy,xx=np.mgrid[:N,:N]
def field(size):
 a=rng.random((size,size)); x=xx*size/N; y=yy*size/N; ix=x.astype(int); iy=y.astype(int); fx=x-ix; fy=y-iy; fx=fx*fx*(3-2*fx); fy=fy*fy*(3-2*fy)
 return (a[iy%size,ix%size]*(1-fx)+a[iy%size,(ix+1)%size]*fx)*(1-fy)+(a[(iy+1)%size,ix%size]*(1-fx)+a[(iy+1)%size,(ix+1)%size]*fx)*fy
large=field(7); medium=field(40); small=field(150); grain=rng.random((N,N)); chips=(large*.4+medium*.45+small*.15>.79)
base=np.zeros((N,N,4),np.float32); base[:,:,:3]=np.array([.225,.285,.26])*(1+(large[:,:,None]-.5)*.09+(medium[:,:,None]-.5)*.035); base[:,:,3]=1
base[chips,:3]=[.18,.095,.042]; base[:,:,:3]+=(grain[:,:,None]-.5)*.012
rough=np.clip(.58+(large-.5)*.12+(medium-.5)*.07+chips*.2,0,1)
metal=np.where(chips,.4,0)
h=(small-.5)*.0007+(grain-.5)*.0002; gy,gx=np.gradient(h); normal=np.stack((-gx,-gy,np.ones_like(gx)),axis=-1); normal/=np.linalg.norm(normal,axis=-1)[:,:,None]; normal=normal*.5+.5
for key,arr in [('BaseColor',base),('Roughness',rough),('Metallic',metal),('Normal',normal)]:
 if arr.ndim==2: arr=np.stack((arr,arr,arr,np.ones_like(arr)),axis=-1)
 elif arr.shape[-1]==3: arr=np.concatenate((arr,np.ones((N,N,1))),axis=-1)
 im=bpy.data.images.new('Paint_v2_'+key,N,N); im.colorspace_settings.name='sRGB' if key=='BaseColor' else 'Non-Color'; im.pixels.foreach_set(arr.astype(np.float32).ravel()); im.filepath_raw=str(P/'textures'/('Paint_v2_'+key+'.png')); im.file_format='PNG'; im.save()
 nt=bpy.data.materials['M_PaintedSteel'].node_tree
 for n in nt.nodes:
  if n.type=='TEX_IMAGE' and n.image and n.image.name=='Paint_'+key: n.image=im
# Закрепить сдержанную вариацию UV отдельных деталей, сохраняя texel scale.
for ob in bpy.data.objects:
 if ob.type=='MESH' and ob.data.uv_layers and any(m and m.name=='M_PaintedSteel' for m in ob.data.materials):
  dx,dy=rng.random(2)*5
  for uv in ob.data.uv_layers.active.data: uv.uv.x+=dx; uv.uv.y+=dy
sc=bpy.context.scene; pivot=bpy.data.objects['Door_Pivot']; cam=sc.camera
bpy.ops.object.select_all(action='DESELECT')
for ob in bpy.data.objects:
 if ob.type=='MESH' and ob.name!='Studio_floor' and not ob.name.startswith('COL_'): ob.select_set(True)
pivot.select_set(True)
bpy.ops.export_scene.gltf(filepath=str(P/'export/PersonalLocker_v2.glb'),export_format='GLB',use_selection=True,export_apply=True,export_yup=True)
bpy.ops.wm.save_as_mainfile(filepath=str(P/'source/PersonalLocker_v2.blend'))
for shot,angle,loc,scale in [('closed',0,(2.7,-4.3,2.55),2.52),('open',-105,(2.7,-4.3,2.55),2.75),('detail',0,(1,-3,1.65),.79)]:
 pivot.rotation_euler.z=math.radians(angle); cam.location=loc; cam.data.ortho_scale=scale; target=(.06,-.15,1.14) if shot=='detail' else (0,0,.94); cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler(); sc.render.filepath=str(P/'captures'/('v2_'+shot+'.png')); bpy.ops.render.render(write_still=True)
print('REFINEMENT_COMPLETE')
