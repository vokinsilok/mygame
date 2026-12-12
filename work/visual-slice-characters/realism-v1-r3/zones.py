"""Карты тональных/roughness-зон по действительным world/UV координатам головы."""
import bpy,math
import numpy as np
from mathutils.bvhtree import BVHTree
from groom import save_image

def skin_zones(head,scalp,texture_dir,original_image):
    w,h=original_image.size;original=np.array(original_image.pixels[:],dtype=np.float32).reshape(h,w,4)
    color=original.copy();rough=np.full((h,w),.59,dtype=np.float32);coverage=np.zeros((h,w),dtype=bool)
    # Маска scalp определяется расстоянием к настоящему hair scaffold, без прямой линии paint-cap.
    bpy.context.view_layer.update();tree=BVHTree.FromObject(scalp,bpy.context.evaluated_depsgraph_get())
    stubble=[]
    for v in head.data.vertices:
        hit=tree.find_nearest(v.co);dist=hit[3] if hit else 1
        stubble.append(max(0,min(1,(.010-dist)/.007)))
    head.data.calc_loop_triangles();uv=head.data.uv_layers.active.data
    for tri in head.data.loop_triangles:
        xy=np.array([(uv[li].uv.x*w,uv[li].uv.y*h) for li in tri.loops]);lo=np.maximum(0,np.floor(xy.min(axis=0)).astype(int));hi=np.minimum([w-1,h-1],np.ceil(xy.max(axis=0)).astype(int))
        if np.any(hi<lo):continue
        xx,yy=np.meshgrid(np.arange(lo[0],hi[0]+1)+.5,np.arange(lo[1],hi[1]+1)+.5);a,b,c=xy
        den=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
        if abs(den)<1e-8:continue
        u=((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/den;v=((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/den;q=1-u-v;mask=(u>=0)&(v>=0)&(q>=0)
        coords=np.array([head.data.vertices[i].co[:] for i in tri.vertices]);pos=u[:,:,None]*coords[0]+v[:,:,None]*coords[1]+q[:,:,None]*coords[2];x,y,z=pos[:,:,0],pos[:,:,1],pos[:,:,2]
        gauss=lambda cx,cz,sx,sz:np.exp(-((x-cx)/sx)**2-((z-cz)/sz)**2)
        front=np.clip((-y-.04)/.07,0,1);nose=gauss(0,1.663,.020,.033)*front;forehead=np.exp(-((z-1.745)/.040)**2)*front
        cheek=(gauss(.045,1.652,.026,.035)+gauss(-.045,1.652,.026,.035))*front;ear=np.exp(-((np.abs(x)-.079)/.018)**2-((z-1.67)/.045)**2)
        jaw=np.exp(-((z-1.602)/.022)**2)*front
        tint=np.zeros((*x.shape,3),dtype=np.float32)+[.94,.98,1.015]
        tint+=cheek[:,:,None]*[.022,-.006,-.010]+ear[:,:,None]*[.03,-.01,-.013]+jaw[:,:,None]*[-.012,-.004,.005]
        stub=u*stubble[tri.vertices[0]]+v*stubble[tri.vertices[1]]+q*stubble[tri.vertices[2]]
        hf=np.clip((-y-.015)/.065,0,1)
        boundary=1.64+.11*hf-.075*np.clip((np.abs(x)-.055)/.025,0,1)*hf
        under=np.clip((z-boundary+.002)/.013,0,1)
        under=under*under*(3-2*under)*np.clip((.084-np.abs(x))/.006,0,1)
        tint*=1-under[:,:,None]*.91
        region=color[lo[1]:hi[1]+1,lo[0]:hi[0]+1,:3];region[mask]=(original[lo[1]:hi[1]+1,lo[0]:hi[0]+1,:3]*tint)[mask]
        r=.60-.085*nose-.055*forehead+.018*cheek+.015*ear-.02*jaw
        rr=rough[lo[1]:hi[1]+1,lo[0]:hi[0]+1];rr[mask]=r[mask];coverage[lo[1]:hi[1]+1,lo[0]:hi[0]+1]|=mask
    albedo=save_image('R3_SkinZonalAlbedo',color,texture_dir/'R3_SkinZonalAlbedo.png')
    rough_im=save_image('R3_SkinZonalRoughness',np.stack([rough,rough,rough,np.ones_like(rough)],axis=-1),texture_dir/'R3_SkinZonalRoughness.png',True)
    packed=save_image('R3_SkinMetallicSmoothness',np.stack([np.zeros_like(rough),np.zeros_like(rough),np.zeros_like(rough),1-rough],axis=-1),texture_dir/'R3_SkinMetallicSmoothness.png',True)
    return albedo,rough_im,packed,{'uv_zone_pixels':int(coverage.sum()),'roughness_min':float(rough[coverage].min()),'roughness_max':float(rough[coverage].max()),'skin_tones':'cool-neutral base, subtle cheek/ear/jaw zones, scalp density transition'}

def cloth_maps(material,texture_dir):
    n=1024;y,x=np.mgrid[0:n,0:n].astype(np.float32)/n
    weave=np.sin(2*math.pi*220*x)*np.sin(2*math.pi*220*y);twill=np.sin(2*math.pi*130*(x+y));low=np.sin(2*math.pi*3*x+np.sin(2*math.pi*2*y))
    c=np.array([.105,.124,.14])[None,None,:]*(1+.018*weave[:,:,None]+.012*twill[:,:,None]+.025*low[:,:,None])
    h=.10*weave+.03*twill;dy,dx=np.gradient(h);normal=np.stack([-dx*.5,-dy*.5,np.ones_like(x)],axis=-1);normal/=np.linalg.norm(normal,axis=-1,keepdims=True)
    r=.79+.025*weave+.015*low
    maps={'albedo':save_image('R3_CanvasAlbedo',np.concatenate([c,np.ones((*x.shape,1))],axis=-1),texture_dir/'R3_CanvasAlbedo.png'),
        'normal':save_image('R3_CanvasNormal',np.concatenate([normal*.5+.5,np.ones((*x.shape,1))],axis=-1),texture_dir/'R3_CanvasNormal.png',True),
        'roughness':save_image('R3_CanvasRoughness',np.stack([r,r,r,np.ones_like(r)],axis=-1),texture_dir/'R3_CanvasRoughness.png',True),
        'packed':save_image('R3_CanvasMetallicSmoothness',np.stack([np.zeros_like(r),np.zeros_like(r),np.zeros_like(r),1-r],axis=-1),texture_dir/'R3_CanvasMetallicSmoothness.png',True)}
    nt=material.node_tree;p=nt.nodes.get('Principled BSDF')
    for kind,socket in [('albedo','Base Color'),('roughness','Roughness')]:
        node=nt.nodes.new('ShaderNodeTexImage');node.image=maps[kind];nt.links.new(node.outputs['Color'],p.inputs[socket])
    tx=nt.nodes.new('ShaderNodeTexImage');tx.image=maps['normal'];nm=nt.nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.35;nt.links.new(tx.outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs['Normal'],p.inputs['Normal'])
    return maps
