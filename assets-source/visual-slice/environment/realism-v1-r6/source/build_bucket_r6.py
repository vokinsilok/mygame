"""ART-003-05: одно стальное ведро с конструктивной геометрией и локальным износом.

Запускать только для новой незамороженной r6. Исходные r3/r4/r5 только читаются.
Фотооснова поверхности — неизменённые CC0 Poly Haven; маски/геометрия DevGame.
"""
from pathlib import Path
import bpy, math, json, hashlib, bmesh
import numpy as np
from mathutils import Vector
ROOT=Path(__file__).resolve().parents[1]
REPO=ROOT.parents[3];OUT=REPO/'work/visual-slice-environment/realism-v1-r6';TEX=ROOT/'textures';EX=ROOT/'export/r6'
OUT.mkdir(parents=True,exist_ok=True)
OLD=REPO/'assets-source/visual-slice/environment/realism-v1-r5'
BX,BY=-.99,-.49;SEAM=-2.40;N=64;TAU=math.tau
bpy.ops.wm.open_mainfile(filepath=str(OLD/'source/REALISM-ENV-001_r5.blend'))
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4
scene.cycles.samples=32;scene.render.film_transparent=True;scene.render.resolution_x=1600;scene.render.resolution_y=1400
scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA'
REG=json.loads((OLD/'materials-r2.json').read_text());made=[]

def geometry_signature(objects):
    records=[]
    for ob in sorted(objects,key=lambda o:o.name):
        if ob.type!='MESH':continue
        records.append((ob.name,[tuple(v.co) for v in ob.data.vertices],[tuple(p.vertices) for p in ob.data.polygons],list(tuple(loop.uv) for loop in ob.data.uv_layers.active.data) if ob.data.uv_layers.active else [],[m.name for m in ob.data.materials]))
    return hashlib.sha256(repr(records).encode()).hexdigest()
unchanged=[ob for ob in scene.objects if ob.type=='MESH' and not ob.name.startswith('Bucket_')]
unchanged_before=geometry_signature(unchanged)
for ob in list(scene.objects):
    if ob.name.startswith('Bucket_'):bpy.data.objects.remove(ob,do_unlink=True)
# Все прежние карты указывают на свои побайтные копии новой версии.
for im in bpy.data.images:
    if not im.filepath:continue
    resolved=Path(bpy.path.abspath(im.filepath))
    try:relative=resolved.relative_to(OLD)
    except ValueError:continue
    if (ROOT/relative).is_file():im.filepath=str(ROOT/relative)


def image_array(path):
    im=bpy.data.images.load(str(path),check_existing=False);im.colorspace_settings.name='Non-Color'
    a=np.empty(len(im.pixels),np.float32);im.pixels.foreach_get(a);a=a.reshape(im.size[1],im.size[0],4)
    bpy.data.images.remove(im);return a

def save_map(name,a,color=False):
    if a.ndim==2:a=np.repeat(a[:,:,None],3,axis=2)
    if a.shape[2]==3:a=np.concatenate([a,np.ones((*a.shape[:2],1),np.float32)],axis=2)
    assert np.isfinite(a).all(),name
    a=np.clip(np.rint(a*255)/255,0,1).astype(np.float32)
    im=bpy.data.images.new(name,width=a.shape[1],height=a.shape[0],alpha=True)
    # RGB здесь уже закодирован sRGB; raw save не применяет AgX/экспозицию.
    im.colorspace_settings.name='Non-Color';im.pixels.foreach_set(a.ravel());im.file_format='PNG';im.filepath_raw=str(TEX/(name+'.png'));im.save()
    im.colorspace_settings.name='sRGB' if color else 'Non-Color'
    return im

S=2048
u,v=np.meshgrid(np.arange(S,dtype=np.float32)/(S-1),np.arange(S,dtype=np.float32)/(S-1))
theta=SEAM+u*TAU
photo=image_array(TEX/'rusty_metal_02_BaseColor.png');normal=image_array(TEX/'rusty_metal_02_Normal.png')
# Фотоусловия остаются микрофактурой; распределение износа привязано к конструкции.
ix=(u*(photo.shape[1]-1)).astype(np.int32);iy=((v*.38+.17)*(photo.shape[0]-1)).astype(np.int32)
p=photo[iy,ix,:3];pn=normal[iy,ix,:3]*2-1;lum=p[:,:,0]*.2126+p[:,:,1]*.7152+p[:,:,2]*.0722
rng=np.random.default_rng(6005)
def noise(grid):
    nodes=rng.random((grid+1,grid+1),dtype=np.float32)
    xx=u*grid;yy=v*grid;x=np.minimum(xx.astype(int),grid-1);y=np.minimum(yy.astype(int),grid-1);fx=xx-x;fy=yy-y;fx=fx*fx*(3-2*fx);fy=fy*fy*(3-2*fy)
    return (nodes[y,x]*(1-fx)+nodes[y,x+1]*fx)*(1-fy)+(nodes[y+1,x]*(1-fx)+nodes[y+1,x+1]*fx)*fy
coarse=noise(16);fine=noise(128)
z=np.clip((v-.53)/.45,0,1)*.296+.02025
exterior=v>=.53;inside=(v>=.27)&(v<.49)
z=np.where(inside,(v-.27)/.21*.296+.02025,z)
def angular(a,b):return np.arctan2(np.sin(a-b),np.cos(a-b))
foot=np.exp(-((z-.025)/.017)**2)
seam=np.exp(-(angular(theta,SEAM)/.035)**2)*(z<.308)
lugs=(np.exp(-(angular(theta,0)/.12)**2)+np.exp(-(angular(theta,math.pi)/.12)**2))*np.exp(-((z-.274)/.028)**2)
streak=(np.exp(-(angular(theta,0)/.025)**2)+np.exp(-(angular(theta,math.pi)/.035)**2))*np.exp(-((z-.205)/.065)**2)*.42
rim=np.exp(-((z-.313)/.005)**2)*.2
risk=foot*.9+seam*.7+lugs*.8+streak+rim
water=np.exp(-((z-(.076+.0025*np.sin(theta*3)))/.0032)**2)*.32
risk=np.where(inside,foot*.5+water,risk)
rust=np.clip((risk*(.56+.8*coarse)-.22)*1.9,0,1)
# Границы оставшейся краски рваные по фотоскану и местному контакту;
# плавные крупные value-noise островки не используются как «горошины» износа.
upper=.321-.035*(.65*coarse+.35*fine)
lower=.019+.022*(.6*coarse+.4*fine)
photo_chip=np.clip(((p[:,:,0]-p[:,:,2])-.065)*8,0,.92)
paint=exterior.astype(np.float32)*np.clip((upper-z)/.006,0,1)*np.clip((z-lower)/.007,0,1)
paint*=1-photo_chip
scratches=np.exp(-((angular(theta,-1.05)+.4*(z-.15))/.007)**2)*np.exp(-((z-.15)/.05)**2)
paint*=1-np.clip(rust*1.4+scratches*.65,0,1)
# Отдельные плоские детали/днище — два planаr charts в нижней четверти атласа.
rho=np.sqrt(((u-.13)/.105)**2+((v-.13)/.105)**2)
cap=(rho<1)&(v<.25);caprust=np.clip((rho-.78)*2.4,0,.45)*(.5+.5*coarse)
rust=np.where(cap,caprust,rust);paint=np.where(v<.53,0,paint)
# Незаполненная часть атласа — открытый оцинкованный металл, а не грязная заливка.
rust=np.where((v<.27)&~cap,0,rust)
metal_rgb=np.stack([.54+.035*(coarse-.5),.565+.03*(coarse-.5),.55+.03*(coarse-.5)],axis=2)
metal_rgb+=(lum[:,:,None]-.45)*.07
paint_rgb=np.array([.325,.38,.35],np.float32)+(lum[:,:,None]-.45)*.14+(fine[:,:,None]-.5)*.018
rust_rgb=np.clip(np.array([.285,.165,.082],np.float32)*(.72+.65*lum[:,:,None])+p*.035,.025,.40)
base=metal_rgb*(1-paint[:,:,None])+paint_rgb*paint[:,:,None]
base=base*(1-rust[:,:,None])+rust_rgb*rust[:,:,None]
# След воды меняет вещество/roughness, не изображает запечённую тень.
wetstain=np.where(inside,water*.3,0);base*=1-wetstain[:,:,None]
rough=np.clip(.39+.065*(lum-.45)+paint*(.18+.06*(fine-.5))+rust*.40+wetstain*.35,.30,.92)
metal=np.clip(.84*(1-paint)*(1-rust),0,.84)
normal_vec=pn.copy();amplitude=.07+rust*.55+paint*.22
normal_vec[:,:,:2]*=amplitude[:,:,None];normal_vec[:,:,2]=np.sqrt(np.maximum(1-np.sum(normal_vec[:,:,:2]**2,axis=2),.001));normal_vec/=np.linalg.norm(normal_vec,axis=2)[:,:,None]
rough=np.rint(rough*255)/255;metal=np.rint(metal*255)/255
packed=np.zeros((S,S,4),np.float32);packed[:,:,0]=metal;packed[:,:,3]=1-rough
maps={}
for channel,data,col in [('BaseColor',base,True),('Normal',normal_vec*.5+.5,False),('Roughness',rough,False),('AO',np.ones_like(rough),False),('MetallicSmoothness',packed,False)]:
    name='Bucket_Construction_r6_'+channel;save_map(name,data,col);maps[channel]='textures/'+name+'.png'
mask_report={'exterior_paint_fraction':float(paint[exterior].mean()),'exterior_rust_average':float(rust[exterior].mean()),'interior_rust_average':float(rust[inside].mean()),'texture_size':[S,S],'atlas_chart_layout':{'outer':'U0..1, V0.53..0.98','inner':'U0..1, V0.27..0.48','floor':'centre(0.13,0.13), radius0.105','hardware_edges':'V0.25..0.26'},'description':'Риск коррозии: нижний фальц, нахлёстный шов, заклёпки/потёки и внутренняя линия воды. Фото используется для мелкой структуры; равномерный коричневый noise не назначен всему корпусу.'}
(OUT/'material-mask-statistics.json').write_text(json.dumps(mask_report,indent=2,ensure_ascii=False)+'\n')
# Освободить рабочие массивы до трассировки.
del photo,normal,p,pn,normal_vec,packed,base,metal_rgb,paint_rgb,rust_rgb,coarse,fine,lum,u,v,ix,iy,paint,rust,metal,rough


def bind_material(name,record):
    mat=bpy.data.materials.new(name);mat.use_nodes=True;n=mat.node_tree.nodes;l=mat.node_tree.links;bs=n.get('Principled BSDF')
    bs.inputs['Base Color'].default_value=record.get('base_color_tint',[1,1,1,1]);bs.inputs['Roughness'].default_value=record.get('roughness_fallback',.5);bs.inputs['Metallic'].default_value=record.get('metallic',0)
    for channel in ['BaseColor','Roughness','Normal','MetallicSmoothness']:
        if channel not in record.get('maps',{}):continue
        tex=n.new('ShaderNodeTexImage');tex.image=bpy.data.images.load(str(ROOT/record['maps'][channel]),check_existing=True);tex.image.colorspace_settings.name='sRGB' if channel=='BaseColor' else 'Non-Color'
        if channel in ['BaseColor','Roughness']:l.new(tex.outputs['Color'],bs.inputs['Base Color' if channel=='BaseColor' else 'Roughness'])
        elif channel=='Normal':nm=n.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=record['normal_strength'];l.new(tex.outputs['Color'],nm.inputs['Color']);l.new(nm.outputs['Normal'],bs.inputs['Normal'])
        else:split=n.new('ShaderNodeSeparateColor');l.new(tex.outputs['Color'],split.inputs['Color']);l.new(split.outputs['Red'],bs.inputs['Metallic'])
    return mat
name='Bucket_GalvanizedPaint_r6';REG[name]={'shader':'Standard','asset_source':'rusty_metal_02','base_color_tint':[1,1,1,1],'metallic':.84,'roughness_fallback':.5,'normal_strength':.6,'tile_m':1,'maps':maps,'alpha_mode':'Opaque','metallic_channel':'R','smoothness_channel':'A','srgb':{'BaseColor':True,'Normal':False,'AO':False,'MetallicSmoothness':False},'adaptation':'Фото-микрофактура CC0 rusty_metal_02; новая оцинкованная основа/выцветшая краска и локальные маски коррозии по конструкции. Развёртка атласная, дополнительный tiling не применять.'}
main=bind_material(name,REG[name])
name='Bucket_BareZinc_r6';REG[name]={'shader':'Standard','asset_source':None,'base_color_tint':[.40,.435,.42,1],'metallic':.82,'roughness_fallback':.36,'normal_strength':0,'tile_m':1,'maps':{},'alpha_mode':'Opaque','metallic_channel':'R','smoothness_channel':'A','srgb':{'BaseColor':True,'MetallicSmoothness':False}}
a=np.zeros((16,16,4),np.float32);a[:,:,0]=.82;a[:,:,3]=.64;save_map(name+'_MetallicSmoothness',a);REG[name]['maps']['MetallicSmoothness']='textures/'+name+'_MetallicSmoothness.png';hardware=bind_material(name,REG[name])
wood=bpy.data.materials['Weathered_WindowTimber']


def make_mesh(name,verts,faces,uvs,mat,smooth=True):
    mesh=bpy.data.meshes.new(name+'_EditableMesh');mesh.from_pydata(verts,[],faces);mesh.update();uv=mesh.uv_layers.new(name='UV0')
    for poly,coords in zip(mesh.polygons,uvs):
        poly.use_smooth=smooth
        for li,xy in zip(poly.loop_indices,coords):uv.data[li].uv=xy
    bm=bmesh.new();bm.from_mesh(mesh);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(mesh);bm.free();mesh.update()
    ob=bpy.data.objects.new(name,mesh);bpy.context.collection.objects.link(ob);mesh.materials.append(mat);made.append(ob);return ob

def radius(z,a):
    r=.123+.037*(z-.02025)/.296
    r+=.0017*math.exp(-((z-.082)/.0045)**2)+.0015*math.exp(-((z-.231)/.0045)**2)
    r-=.0048*math.exp(-(math.atan2(math.sin(a+1.18),math.cos(a+1.18))/.23)**2)*math.exp(-((z-.145)/.065)**2)
    r-=.0022*math.exp(-(math.atan2(math.sin(a-2.1),math.cos(a-2.1))/.30)**2)*math.exp(-((z-.05)/.035)**2)
    return r

def xyz(r,z,a):return (BX+r*math.cos(a),BY+r*math.sin(a),z)

def wall_uv(i,z,inside=False):return (i/N,.27+.21*(z-.02025)/.296) if inside else (i/N,.53+.45*(z-.02025)/.296)
zs=[.02025,.024,.04,.060,.075,.079,.082,.085,.089,.105,.145,.185,.223,.228,.231,.234,.239,.265,.295,.311,.31625]
profiles=[(z,0) for z in zs]+[(z,1) for z in reversed(zs)]
verts=[xyz(radius(z,SEAM+TAU*i/N)-inside*.00075,z,SEAM+TAU*i/N) for z,inside in profiles for i in range(N)]
faces=[];uvs=[]
for j,(z,ins) in enumerate(profiles):
    k=(j+1)%len(profiles);zz,iins=profiles[k]
    for i in range(N):
        ii=(i+1)%N;faces.append((j*N+i,j*N+ii,k*N+ii,k*N+i))
        if ins==iins:uvs.append([wall_uv(i,z,ins),wall_uv(i+1,z,ins),wall_uv(i+1,zz,ins),wall_uv(i,zz,ins)])
        else:
            a=.985 if z>.3 else .250;uvs.append([(i/N,a),((i+1)/N,a),((i+1)/N,a+.006),(i/N,a+.006)])
body=make_mesh('Bucket_320mm_r6_Sheet075mm',verts,faces,uvs,main)
for j,poly in enumerate(body.data.polygons):
    if j//N in [len(zs)-1,len(profiles)-1]:poly.use_smooth=False


def torus(name,major,minor,z,cross,band):
    vv=[];ff=[];uu=[]
    for j in range(cross):
        b=TAU*j/cross
        for i in range(N):
            a=SEAM+TAU*i/N;r=major+minor*math.cos(b)
            vv.append(xyz(r,z+minor*math.sin(b),a))
    for j in range(cross):
        jj=(j+1)%cross
        for i in range(N):
            ii=(i+1)%N;ff.append((j*N+i,j*N+ii,jj*N+ii,jj*N+i));uu.append([(i/N,band[0]+band[1]*j/cross),((i+1)/N,band[0]+band[1]*j/cross),((i+1)/N,band[0]+band[1]*(j+1)/cross),(i/N,band[0]+band[1]*(j+1)/cross)])
    return make_mesh(name,vv,ff,uu,main)
torus('Bucket_RolledWiredRim_7mm',.1597,.0035,.3177,12,(.973,.025))
torus('Bucket_DoubleFoldBaseChime',.1238,.0021,.0141,8,(.530,.018))
# Отдельная завальцованная донная пластина; верх/низ имеют planar UV, без осевого коллапса.
verts=[]
for z in [.02025,.021]:
    verts += [xyz(.1228,z,SEAM+TAU*i/N) for i in range(N)]
verts += [(BX,BY,.02025),(BX,BY,.021)]
faces=[];uvs=[]
for i in range(N):
    ii=(i+1)%N;a=SEAM+TAU*i/N;b=SEAM+TAU*(i+1)/N
    faces += [(i,ii,N+ii,N+i),(2*N,i,ii),(2*N+1,N+ii,N+i)]
    uvs += [[(i/N,.251),((i+1)/N,.251),((i+1)/N,.255),(i/N,.255)],[(.40,.13),(.40+.10*math.cos(a),.13+.10*math.sin(a)),(.40+.10*math.cos(b),.13+.10*math.sin(b))],[(.13,.13),(.13+.10*math.cos(b),.13+.10*math.sin(b)),(.13+.10*math.cos(a),.13+.10*math.sin(a))]]
floor=make_mesh('Bucket_SeamedBottomPlate075mm',verts,faces,uvs,main,False)
# Фальц нахлёста: геометрический профиль шириной4мм, не нарисованная полоса.
section=[(-.002,0),(-.0012,.0009),(.0009,.0011),(.002,0),(.0013,-.0004),(-.0013,-.0004)]
levels=[.025,.052,.082,.145,.231,.29,.308];verts=[]
for z in levels:
    for w,offset in section:verts.append(xyz(radius(z,SEAM)+offset,z,SEAM+w/.15))
faces=[];uvs=[];K=len(section)
for j,z in enumerate(levels[:-1]):
    for k in range(K):
        kk=(k+1)%K;faces.append((j*K+k,j*K+kk,(j+1)*K+kk,(j+1)*K+k));uvs.append([(k/K*.006,.53+.45*(z-.02025)/.296),((k+1)/K*.006,.53+.45*(z-.02025)/.296),((k+1)/K*.006,.53+.45*(levels[j+1]-.02025)/.296),(k/K*.006,.53+.45*(levels[j+1]-.02025)/.296)])
for j in [0,len(levels)-1]:
    faces.append(tuple(j*K+k for k in range(K)));uvs.append([(.64+w*12,.12+off*30) for w,off in section])
make_mesh('Bucket_LappedLockSeam_4mm',verts,faces,uvs,main,False)


def ear(sign):
    ang=0 if sign>0 else math.pi;C=24;vv=[];loops=[]
    # Штампованная пластина1.3мм: скруглённый контур, поднятое ухо и реальное отверстие6.6мм.
    for back in [0,1]:
        for hole in [0,1]:
            for i in range(C):
                a=TAU*i/C
                if hole:s=.0033*math.cos(a);t=.006+.0033*math.sin(a)
                else:s=.013*math.copysign(abs(math.cos(a))**.5,math.cos(a));t=.020*math.copysign(abs(math.sin(a))**.5,math.sin(a))
                z=.278+t;aa=ang+s/.155;offset=.0015+.005*max(0,min(1,(t+.002)/.018))
                vv.append(xyz(radius(z,aa)+offset-back*.0013,z,aa));loops.append((s,t))
    ff=[];uu=[]
    for back in [0,1]:
        start=back*2*C
        for i in range(C):
            ii=(i+1)%C;ids=(start+i,start+ii,start+C+ii,start+C+i);ff.append(ids)
            uu.append([(((ang+loops[k][0]/.155-SEAM)%TAU)/TAU,.53+.45*(.278+loops[k][1]-.02025)/.296) for k in ids])
    for hole in [0,1]:
        for i in range(C):
            ii=(i+1)%C;a=hole*C+i;b=hole*C+ii;ff.append((a,b,2*C+b,2*C+a));uu.append([(i/C,.252),((i+1)/C,.252),((i+1)/C,.258),(i/C,.258)])
    make_mesh('Bucket_StampedEar_'+str(sign),vv,ff,uu,main,False)
    return ang
for sign in [-1,1]:ear(sign)


def tube(name,points,radii,mat,segments=10,wood_uv=False):
    vv=[];ff=[];uu=[];lengths=[0.0]
    for i in range(1,len(points)):lengths.append(lengths[-1]+(Vector(points[i])-Vector(points[i-1])).length)
    for i,p in enumerate(points):
        tangent=(Vector(points[min(i+1,len(points)-1)])-Vector(points[max(i-1,0)])).normalized();n=Vector((0,1,0));b=tangent.cross(n).normalized()
        for j in range(segments):vv.append(tuple(Vector(p)+radii[i]*(math.cos(TAU*j/segments)*n+math.sin(TAU*j/segments)*b)))
    for i in range(len(points)-1):
        for j in range(segments):
            jj=(j+1)%segments;ff.append((i*segments+j,i*segments+jj,(i+1)*segments+jj,(i+1)*segments+j))
            if wood_uv:uu.append([(.105+j/segments*.04,.16+lengths[i]*2),(.105+(j+1)/segments*.04,.16+lengths[i]*2),(.105+(j+1)/segments*.04,.16+lengths[i+1]*2),(.105+j/segments*.04,.16+lengths[i+1]*2)])
            else:uu.append([(j/segments,lengths[i]),((j+1)/segments,lengths[i]),((j+1)/segments,lengths[i+1]),(j/segments,lengths[i+1])])
    for i in [0,len(points)-1]:
        centre=len(vv);vv.append(points[i])
        for j in range(segments):
            jj=(j+1)%segments;ff.append((centre,i*segments+jj,i*segments+j));c=(.125,.25) if wood_uv else (.5,.5);r=.006 if wood_uv else .25
            uu.append([c,(c[0]+r*math.cos(TAU*(j+1)/segments),c[1]+r*math.sin(TAU*(j+1)/segments)),(c[0]+r*math.cos(TAU*j/segments),c[1]+r*math.sin(TAU*j/segments))])
    ob=make_mesh(name,vv,ff,uu,mat)
    for poly in list(ob.data.polygons)[-(segments*2):]:poly.use_smooth=False
    return ob
# Две реальные заклёпки каждого уха, полусферические осаженные головки вместо болтов-блоков.
for sign in [-1,1]:
    ang=0 if sign>0 else math.pi
    for s in [-.0065,.0065]:
        aa=ang+s/.155;z=.267;r=radius(z,aa)
        points=[xyz(r+o,z,aa) for o in [.0005,.001,.0022,.0034,.0040]]
        # Радиальный заклёпочный стержень имеет осьX/Z, отдельный frame не вырождается.
        tube('Bucket_DomedRivet_'+str(sign)+'_'+str(s),points,[.0015,.0030,.0031,.0023,.0009],hardware,12)
# Проволока4.5мм проходит через отверстия и загибается крюком; центральный изгиб немного асимметричен.
points=[(BX+.151,BY,.295),(BX+.151,BY,.290),(BX+.155,BY,.284),(BX+.166,BY,.284)]
for i in range(65):
    t=math.pi*i/64;points.append((BX+.170*math.cos(t),BY-.0025*math.sin(t),.287+.269*math.sin(t)+.0015*math.sin(3*t)))
points += [(BX-.166,BY,.284),(BX-.155,BY,.284),(BX-.151,BY,.290),(BX-.151,BY,.295)]
tube('Bucket_WireBail_45mm_HookedEnds',points,[.00225]*len(points),hardware,10)
points=[];radii=[]
for i in range(13):
    t=math.pi/2-.285+.57*i/12;points.append((BX+.170*math.cos(t),BY-.0025*math.sin(t),.287+.269*math.sin(t)+.0015*math.sin(3*t)))
    radii.append(.0058+.0021*math.sin(math.pi*i/12)**.4)
tube('Bucket_TurnedTimberGrip',points,radii,wood,24,True)

# Реестр r5 остаётся точным для фасада/окна/контекста; добавлены лишь два bucket slots.
assert REG['Dusty_WindowGlass']['standard_alpha']==0 and REG['Dusty_WindowGlass']['roughness_fallback']==.12
(ROOT/'materials-r6.json').write_text(json.dumps(REG,indent=2,ensure_ascii=False)+'\n')
assert geometry_signature(unchanged)==unchanged_before
for im in bpy.data.images:
    if im.filepath and Path(bpy.path.abspath(im.filepath)).is_relative_to(ROOT):im.filepath=bpy.path.relpath(bpy.path.abspath(im.filepath),start=str(ROOT/'source'))
# Source сохраняется до любых временных импортов/inspection камер.
scene.camera.location=(-1.6,-1.7,.73);scene.camera.rotation_euler=(Vector((-.95,-.45,.26))-scene.camera.location).to_track_quat('-Z','Y').to_euler();scene.camera.data.lens=58
bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001_r6.blend'),relative_remap=False)
paths=[]
for im in bpy.data.images:
    if im.source=='FILE' and im.filepath:
        resolved=Path(bpy.path.abspath(im.filepath));assert resolved.is_file(),str(resolved);paths.append(str(resolved.relative_to(ROOT)) if resolved.is_relative_to(ROOT) else str(resolved))
(OUT/'resolved-source-images.json').write_text(json.dumps({'status':'passed','images':paths},indent=2,ensure_ascii=False)+'\n')
bpy.ops.object.select_all(action='DESELECT')
for ob in made:ob.select_set(True)
bpy.context.view_layer.objects.active=made[0]
path=EX/'Bucket_32cm.obj';bpy.ops.wm.obj_export(filepath=str(path),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
lines=[]
for line in path.read_text().splitlines():
    if line.startswith('vn '):
        n=list(map(float,line.split()[1:]));ln=math.sqrt(sum(x*x for x in n));line='vn '+' '.join(f'{x/ln:.8f}' for x in n)
    lines.append(line)
path.write_text('\n'.join(lines)+'\n')
materials=sorted(set(m.name for ob in made for m in ob.data.materials));lines=['# DevGame REALISM-ENV-001-r6 bucket; CC0 source attribution in PASSPORT/vendor']
for name in materials:
    reg=REG[name];lines += ['newmtl '+name,'Kd '+' '.join(str(x) for x in reg.get('base_color_tint',[1,1,1,1])[:3]),'d '+str(reg.get('standard_alpha',1)),'illum 2']
    for channel,prefix in [('BaseColor','map_Kd'),('Normal','map_Bump'),('Roughness','map_Pr'),('MetallicSmoothness','# Standard_MetallicSmoothness_RA'),('AO','# Standard_Occlusion')]:
        if channel in reg.get('maps',{}):lines.append(prefix+' ../../'+reg['maps'][channel])
    lines.append('')
path.with_suffix('.mtl').write_text('\n'.join(lines)+'\n')
for ob in made:ob.hide_render=True
before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(path),forward_axis='NEGATIVE_Z',up_axis='Y');added=[ob for ob in bpy.data.objects if ob not in before and ob.type=='MESH'];missing=[]
for ob in added:
    for slot in ob.material_slots:
        key=next((key for key in materials if slot.material and (slot.material.name==key or slot.material.name.startswith(key+'.'))),None)
        if key:slot.material=bpy.data.materials[key]
        else:missing.append(slot.material.name if slot.material else None)
assert not missing,missing
# Реальные close/side/top по экспортированному OBJ при прежних HDRI/fill/exposure.
views=[('close',(-1.6,-1.7,.73),(-.95,-.45,.26),58),('side',(-2.20,-.70,.58),(-.99,-.49,.285),58),('top',(-1.34,-1.15,1.10),(-.99,-.49,.23),60)]
for name,position,target,lens in views:
    cam=scene.camera;cam.location=position;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.lens=lens;scene.render.filepath=str(OUT/('REALISM-ENV-001_bucket_r6_'+name+'.png'));bpy.ops.render.render(write_still=True)
report={'status':'passed','version':'r6','blender':bpy.app.version_string,'source':'source/REALISM-ENV-001_r6.blend','export':'export/r6/Bucket_32cm.obj','source_bucket_parts':len(made),'actual_import_parts':len(added),'actual_import_triangles':sum(len(p.vertices)-2 for ob in added for p in ob.data.polygons),'missing_material_bindings':missing,'materials':materials,'facade_context_source_signature_before':unchanged_before,'facade_context_source_signature_after':geometry_signature(unchanged),'rendered_exported_mesh':True,'render_views':[view[0] for view in views],'light':'Прежние HDRI/fill/AgX/exposure0, без DOF/тумана/compositor; фон HDRI скрыт, отражения сохранены.','units':'metres','assembly_origin':[0,0,0],'bucket_base_centre_export':[-.99,.012,.49],'construction_dimensions_m':{'wall_gauge':.00075,'floor_gauge':.00075,'rim_rolled_diameter':.007,'base_fold_diameter':.0042,'wire_diameter':.0045,'ear_gauge':.0013,'ear_hole_diameter':.0066,'body_height_approx':.31},'unity':'not-verified'}
(OUT/'blender-reimport-r6.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print('R6_BUCKET_COMPLETE',flush=True)
