"""Направленные alpha-карточки и отдельные волоски бровей для статичного бюста."""
import bpy,math
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from geometry import make_mesh,material,curve_mesh

def save_image(name,pixels,path,noncolor=False):
    h,w=pixels.shape[:2];im=bpy.data.images.new(name,width=w,height=h,alpha=True)
    if noncolor:im.colorspace_settings.name='Non-Color'
    im.pixels.foreach_set(pixels.astype(np.float32).ravel());im.filepath_raw=str(path);im.file_format='PNG';im.save();return im

def triangles(ob):
    ob.data.calc_loop_triangles();ts=list(ob.data.loop_triangles)
    areas=np.array([t.area for t in ts]);return ts,areas/areas.sum()

def groom(head,scalp,brow,texture_dir):
    rng=np.random.default_rng(30403);bpy.context.view_layer.update();tree=BVHTree.FromObject(head,bpy.context.evaluated_depsgraph_get())
    size=1024;yy,xx=np.mgrid[0:size,0:size].astype(np.float32)/size;tiles=16;u=(xx*tiles)%1;tile=(xx*tiles).astype(int)
    alpha=np.zeros((size,size),dtype=np.float32)
    # В атласе действительно раздельные волокна, корни/концы плавно теряют плотность.
    for j in range(8):
        center=(j+.5)/8+.018*np.sin(yy*(8+j)+tile*.7+j)
        width=.018+.005*np.sin(tile+j*3)
        strand=np.exp(-((u-center)/width)**2)
        alpha=np.maximum(alpha,strand)
    alpha*=np.clip(yy/.13,0,1)*np.clip((1-yy)/.20,0,1)
    brightness=.8+.15*np.sin(xx*120+yy*17)+.05*np.sin(yy*250)
    rgb=np.stack([.035*brightness,.023*brightness,.016*brightness],axis=-1)
    atlas=save_image('R3_HairStrands_AlbedoAlpha',np.concatenate([rgb,alpha[:,:,None]],axis=-1),texture_dir/'R3_HairStrands_AlbedoAlpha.png')
    hm=material('R3_HairFibers',(.035,.023,.016),.69)
    p=hm.node_tree.nodes.get('Principled BSDF');p.inputs['Specular IOR Level'].default_value=.18;tx=hm.node_tree.nodes.new('ShaderNodeTexImage');tx.image=atlas
    hm.node_tree.links.new(tx.outputs['Color'],p.inputs['Base Color']);hm.node_tree.links.new(tx.outputs['Alpha'],p.inputs['Alpha']);hm.use_backface_culling=True
    ts,prob=triangles(scalp);verts=[];faces=[];uvs=[];accepted=0
    for index in range(11000):
        tri=ts[int(rng.choice(len(ts),p=prob))];bary=rng.dirichlet([1,1,1]);point=sum((scalp.data.vertices[v].co*w for v,w in zip(tri.vertices,bary)),Vector())
        hit=tree.find_nearest(point)
        if hit[0] is None:continue
        root,n=hit[0],hit[1]
        front=max(0,min(1,(-root.y-.015)/.065))
        boundary=1.64+.11*front-.075*max(0,min(1,(abs(root.x)-.055)/.025))*front
        density=max(0,min(1,(root.z-boundary)/.009))*max(0,min(1,(.084-abs(root.x))/.006))
        if rng.random()>density:continue
        # Направление роста следует поверхности головы: назад/вбок сверху, вниз у виска.
        side=max(0,min(1,(abs(root.x)-.035)/.05));target=Vector((.25,.85,-.75*side))
        direction=target-n*target.dot(n)
        if direction.length<.01:direction=n.cross(Vector((1,0,0)))
        direction.normalize();width_axis=n.cross(direction).normalized()
        length=float(rng.uniform(.006,.010)*(1-.6*side));width=float(rng.uniform(.0020,.0030));lift=.0018*(1-.6*side)
        root+=n*.00025;tile_index=int(rng.integers(0,tiles))
        for orientation in [0,.9]:
            lateral=(width_axis*math.cos(orientation)+n*math.sin(orientation)).normalized()
            local=[]
            for k,t in enumerate([0,.38,.72,1]):
                center=root+direction*length*t+n*lift*math.sin(math.pi*t)
                for sign in [-1,1]:local.append(center+lateral*sign*width*.5*(1-.35*t))
            for back in [False,True]:
                start=len(verts);verts.extend(local)
                for k in range(3):
                    f=(start+2*k,start+2*k+1,start+2*k+3,start+2*k+2)
                    uv=[(tile_index/tiles,k/3),((tile_index+1)/tiles,k/3),((tile_index+1)/tiles,(k+1)/3),(tile_index/tiles,(k+1)/3)]
                    if back:f=tuple(reversed(f));uv=list(reversed(uv))
                    faces.append(f);uvs.append(uv)
        accepted+=1
    hair=make_mesh('R3_DirectedHairCards',verts,faces,hm,uvs)
    # Брови больше не alpha-плоскости: отдельные тонкие геометрические волоски.
    bm=material('R3_BrowFibers',(.022,.015,.011),.72)
    source=brow.data.materials[0];image=next(n.image for n in source.node_tree.nodes if n.type=='TEX_IMAGE' and n.image)
    w,h=image.size;pixels=np.array(image.pixels[:],dtype=np.float32).reshape(h,w,4)
    bts,bprob=triangles(brow);bparts=[];tries=0
    while len(bparts)<450 and tries<12000:
        tries+=1;tri=bts[int(rng.choice(len(bts),p=bprob))];bary=rng.dirichlet([1,1,1]);uv=sum((brow.data.uv_layers.active.data[li].uv*weight for li,weight in zip(tri.loops,bary)),Vector((0,0)))
        px=min(w-1,max(0,int(uv.x*w)));py=min(h-1,max(0,int(uv.y*h)))
        if pixels[py,px,3]<.4:continue
        point=sum((brow.data.vertices[v].co*weight for v,weight in zip(tri.vertices,bary)),Vector());point.z=1.701+.60*(point.z-1.701)
        hit=tree.find_nearest(point)
        if hit[0] is None:continue
        point,n=hit[0],hit[1];sign=1 if point.x>0 else -1
        d=Vector((sign*.8,0,.35-.5*min(1,abs(point.x)/.065)));d-=n*d.dot(n);d.normalize()
        length=float(rng.uniform(.003,.0048));points=[point+n*.00015+d*length*t+n*.00025*math.sin(math.pi*t) for t in [0,.35,.7,1]]
        bparts.append(curve_mesh('R3_BrowStrand',points,float(rng.uniform(.000075,.00011)),bm,3))
    bpy.ops.object.select_all(action='DESELECT')
    for ob in bparts:ob.select_set(True)
    bpy.context.view_layer.objects.active=bparts[0];bpy.ops.object.join();brows=bpy.context.object;brows.name='R3_GeometricBrows';brows.select_set(False)
    scalp.hide_render=True;brow.hide_render=True;scalp.hide_set(True);brow.hide_set(True)
    return hair,brows,{'hair_tufts':accepted,'hair_cards_per_tuft':2,'hair_card_faces_double_sided':True,'brow_strands':len(bparts),'old_solid_cap_exported':False,'old_brow_plate_exported':False}
