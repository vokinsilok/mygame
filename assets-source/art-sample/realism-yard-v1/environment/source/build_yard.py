"""Realism Yard v1. Own geometry; frozen photo-PBR inputs remain read-only.
Run from repository root with Blender 4.5 LTS, background, CPU, two threads.
All coordinates in the authoring functions are Unity metres (X, Z, height).
"""
import bpy, math, random, json, os, sys, gc, hashlib
from pathlib import Path
from mathutils import Vector, Matrix
import numpy as np

ROOT = Path(__file__).resolve().parents[5]
OUT = Path(__file__).resolve().parents[1]
if (OUT/'FREEZE.json').exists():
    raise RuntimeError('Frozen yard source exists. Make an explicit new revision; do not overwrite authored work.')
SRC5 = ROOT/'assets-source/visual-slice/environment/realism-v1-r5'
SRC7 = ROOT/'assets-source/visual-slice/environment/realism-v1-r7'
SRC8 = ROOT/'assets-source/visual-slice/environment/realism-v1-r8'
LOCKER = ROOT/'assets-source/model-production/personal-locker-game-v1'
VENDOR = OUT/'vendor'
for d in ['textures','export','previews','evidence']: (OUT/d).mkdir(exist_ok=True, parents=True)
random.seed(1739)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
for x in list(bpy.data.materials): bpy.data.materials.remove(x)
scene = bpy.context.scene
scene.unit_settings.system='METRIC'; scene.unit_settings.scale_length=1
scene.render.engine='CYCLES'; scene.cycles.device='CPU'; scene.cycles.samples=24
scene.cycles.use_denoising=True; scene.render.threads_mode='FIXED'; scene.render.threads=2
scene.cycles.max_bounces=6; scene.cycles.diffuse_bounces=3; scene.cycles.glossy_bounces=3
scene.view_settings.view_transform='AgX'; scene.view_settings.exposure=0.1
scene.render.image_settings.file_format='PNG'
REG={}; COLL=[]; MODELS=[]

def relative(p): return str(Path(p).resolve().relative_to(ROOT))
def U(p): return Vector((p[0],-p[1],p[2]))
def write_json(p, d): Path(p).write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def arr(path, n=1024):
    im=bpy.data.images.load(str(path),check_existing=True)
    if tuple(im.size)!=(n,n):
        im=im.copy(); im.scale(n,n)
    a=np.empty(n*n*4,dtype=np.float32); im.pixels.foreach_get(a)
    a=a.reshape(n,n,4).copy()
    # Blender image pixels expose decoded values; saved source is sRGB.
    return a
def save_tex(name, a, color=False):
    h,w=a.shape[:2]
    if a.shape[2]==3: a=np.concatenate([a,np.ones((h,w,1),np.float32)],2)
    im=bpy.data.images.new(name,width=w,height=h,alpha=True)
    im.colorspace_settings.name='sRGB' if color else 'Non-Color'
    im.pixels.foreach_set(np.ascontiguousarray(a,dtype=np.float32).ravel())
    im.filepath_raw=str(OUT/'textures'/f'{name}.png'); im.file_format='PNG'; im.save()
    path=Path(im.filepath_raw); bpy.data.images.remove(im)
    return path
def smoothnoise(n, cells, seed):
    rng=np.random.default_rng(seed)
    a=rng.random((cells+1,cells+1)).astype(np.float32)
    q=np.linspace(0,cells,n,endpoint=False); k=q.astype(int); f=q-k; f=f*f*(3-2*f)
    r=(a[k[:,None],k[None,:]]*(1-f[:,None])*(1-f[None,:])+
       a[k[:,None]+1,k[None,:]]*f[:,None]*(1-f[None,:])+
       a[k[:,None],k[None,:]+1]*(1-f[:,None])*f[None,:]+
       a[k[:,None]+1,k[None,:]+1]*f[:,None]*f[None,:])
    return r.astype(np.float32)

# Own paint textures preserve photographic scratches/oxide. No baked illumination.
rust=arr(VENDOR/'rusty_painted_metal/rusty_painted_metal_diff_2k.jpg',1024)
rough=arr(VENDOR/'rusty_painted_metal/rusty_painted_metal_rough_2k.jpg',1024)
n=smoothnoise(1024,53,44); fine=smoothnoise(1024,181,45)
wear=np.clip((n*.85+fine*.15-.64)*6,0,1)[...,None]
paintpaths={}
for name,col in [('TealPaint',(0.105,0.20,0.18)),('OchrePaint',(.34,.29,.16)),('RoofZinc',(.30,.32,.31))]:
    base=np.ones_like(rust); base[:,:,:3]=np.array(col)[None,None,:]*(.85+fine[...,None]*.3)
    lum=np.mean(rust[:,:,:3],axis=2,keepdims=True)
    base[:,:,:3]*=(.82+lum*.7)
    base[:,:,:3]=base[:,:,:3]*(1-wear)+rust[:,:,:3]*wear*.72
    rr=np.ones_like(rust); rr[:,:,:3]=.57+wear*.19+fine[...,None]*.08
    metal=np.zeros_like(rust); metal[:,:,0]=.12+(1-wear[:,:,0])*.42; metal[:,:,3]=1-rr[:,:,0]
    paintpaths[name]={'BaseColor':save_tex(name+'_BaseColor',base,True),'Roughness':save_tex(name+'_Roughness',rr),'MetallicSmoothness':save_tex(name+'_MetallicSmoothness',metal)}
del base,rr,metal,rust,rough,n,fine,wear; gc.collect()

# Ground atlas, 32m square, photographic leaf mud / concrete aggregate blended
# in metre space, with broad wet patches and two wheel tracks. Normal map uses
# the same mixing mask. The surrounding 80m ground keeps tiled photo-PBR.
N=4096; S=512
mud={k:arr(SRC5/'textures'/f'brown_mud_leaves_01_{k}.png',S) for k in ['BaseColor','Normal','Roughness','AO']}
vendor_maps={'BaseColor':'diff_2k.jpg','Normal':'nor_gl_2k.png','Roughness':'rough_2k.jpg','AO':'ao_2k.jpg'}
stone={k:arr(VENDOR/'gravel_floor'/f'gravel_floor_{vendor_maps[k]}',S) for k in ['BaseColor','Normal','Roughness','AO']}
q=np.linspace(-16,16,N,endpoint=False,dtype=np.float32)
X=q[None,:]; Z=q[:,None]
noise=smoothnoise(N,13,101); micro=smoothnoise(N,139,102)
edge=np.maximum(np.abs(X+2)/15,np.abs(Z+1)/14)
gravel=np.clip((1-edge)*3+(noise-.5)*1.4,0,1)
track=np.exp(-((X-7.1)/.52)**2)+np.exp(-((X-9.0)/.52)**2)
track=track*np.clip((4-Z)/3,0,1)*np.clip((Z+16)/3,0,1)
gravel*=1-np.clip(track*.60,0,.9)
damp=np.clip(smoothnoise(N,8,104)*1.5-.35+track*.3,0,.82)
idx=np.mod(np.arange(N)*2,S).astype(int) # 2m physical tile (512px)
gm=gravel[...,None]; wet=damp[...,None]
groundpaths={}
for k in ['BaseColor','Normal','Roughness','AO']:
    a=mud[k][idx[:,None],idx[None,:]]; b=stone[k][idx[:,None],idx[None,:]].copy()
    if k=='BaseColor':
        b[:,:,:3]*=np.array([.82,.85,.79])[None,None,:]
        out=a*(1-gm)+b*gm; out[:,:,:3]*=(1-wet*.31)*(.87+micro[...,None]*.26)
    elif k=='Normal':
        out=a*(1-gm)+b*gm; out[:,:,:2]=.5+(out[:,:,:2]-.5)*.72
    elif k=='Roughness':
        out=a*(1-gm)+b*gm; out[:,:,:3]=np.clip(out[:,:,:3]-.30*wet,.25,.93)
    else: out=a*(1-gm)+b*gm
    groundpaths[k]=save_tex('YardGround_'+k,out,k=='BaseColor')
    if k=='Roughness':
        pack=np.zeros_like(out); pack[:,:,3]=1-out[:,:,0]; groundpaths['MetallicSmoothness']=save_tex('YardGround_MetallicSmoothness',pack)
    del a,b,out; gc.collect()
del mud,stone,noise,micro,edge,gravel,gm,wet,damp,track; gc.collect()

# Asphalt is an authored adaptation of photographic aggregate, not a photo
# backdrop. Sparse worn cracks are part of the maps, larger edge damage is 3D.
N=2048
con=arr(VENDOR/'asphalt_03/asphalt_03_diff_2k.jpg',N)
noise=smoothnoise(N,62,120)
asphalt=con.copy(); asphalt[:,:,:3]=con[:,:,:3]*.85
arough=arr(VENDOR/'asphalt_03/asphalt_03_rough_2k.jpg',N)
apack=np.zeros_like(con); apack[:,:,3]=1-arough[:,:,0]
asphaltpaths={'BaseColor':save_tex('RoadAsphalt_BaseColor',asphalt,True),'Roughness':VENDOR/'asphalt_03/asphalt_03_rough_2k.jpg','MetallicSmoothness':save_tex('RoadAsphalt_MetallicSmoothness',apack),'Normal':VENDOR/'asphalt_03/asphalt_03_nor_gl_2k.png','AO':VENDOR/'asphalt_03/asphalt_03_ao_2k.jpg'}
del con,noise,asphalt,arough,apack; gc.collect()

def material(name, color=(1,1,1,1), rough=.7, metal=0, maps=None, normal=.6, alpha='Opaque'):
    m=bpy.data.materials.new(name); m.use_nodes=True
    bs=m.node_tree.nodes.get('Principled BSDF'); bs.inputs['Base Color'].default_value=color
    bs.inputs['Roughness'].default_value=rough; bs.inputs['Metallic'].default_value=metal
    m.diffuse_color=color
    paths={}
    for key,path in (maps or {}).items():
        paths[key]=relative(path)
        if key=='MetallicSmoothness': continue
        t=m.node_tree.nodes.new('ShaderNodeTexImage'); t.image=bpy.data.images.load(str(path),check_existing=True)
        if key!='BaseColor': t.image.colorspace_settings.name='Non-Color'
        t.label=key
        if key=='BaseColor':
            if color[:3]!=(1,1,1):
                mix=m.node_tree.nodes.new('ShaderNodeMixRGB'); mix.blend_type='MULTIPLY'; mix.inputs[0].default_value=1; mix.inputs[2].default_value=color
                m.node_tree.links.new(t.outputs['Color'],mix.inputs[1]); m.node_tree.links.new(mix.outputs[0],bs.inputs['Base Color'])
            else:m.node_tree.links.new(t.outputs['Color'],bs.inputs['Base Color'])
            if alpha=='Transparent':m.node_tree.links.new(t.outputs['Alpha'],bs.inputs['Alpha'])
        if key=='Roughness':m.node_tree.links.new(t.outputs['Color'],bs.inputs['Roughness'])
        if key=='Normal':
            nm=m.node_tree.nodes.new('ShaderNodeNormalMap'); nm.inputs['Strength'].default_value=normal
            m.node_tree.links.new(t.outputs['Color'],nm.inputs['Color']); m.node_tree.links.new(nm.outputs['Normal'],bs.inputs['Normal'])
    REG[name]={'materialName':name,'shader':'Standard','baseColor':list(color),'metallic':metal,'roughness':rough,'normalStrength':normal,'alphaMode':alpha,'maps':paths,'srgb':{k:k=='BaseColor' for k in paths},'normalConvention':'OpenGL +Y','metallicChannel':'R','smoothnessChannel':'A'}
    return m
def photo(name,stem,color=(1,1,1,1),rough=.75,normal=.7,metal=0):
    maps={k:SRC5/'textures'/f'{stem}_{k}.png' for k in ['BaseColor','Normal','Roughness','AO']}
    return material(name,color,rough,metal,maps,normal)

mat_ground=material('Yard_GravelWet',maps=groundpaths,normal=.9)
mat_mud=photo('Forest_DampLeafLitter','brown_mud_leaves_01',(.67,.72,.57,1),.84,.8)
mat_asphalt=material('Road_WeatheredAsphalt',maps=asphaltpaths,normal=.55)
mat_plaster=photo('Building_WeatheredPlaster','plastered_wall_02',(.78,.76,.64,1),.86,.65)
mat_concrete=photo('Building_Concrete','concrete_wall_004',(.61,.62,.57,1),.82,.85)
mat_brick=photo('Building_ExposedBrick','concrete_wall_004',(.37,.20,.12,1),.86,.6)
mat_wood=photo('Prop_WeatheredTimber','wood_planks_grey',(.64,.60,.45,1),.84,.65)
mat_steel=photo('Prop_OxidizedSteel','rusty_metal_02',(.75,.72,.65,1),.78,.7,.35)
mat_teal=material('Prop_FadedTealPaint',metal=.3,maps={**paintpaths['TealPaint'],'Normal':VENDOR/'rusty_painted_metal/rusty_painted_metal_nor_gl_2k.png'},normal=.22)
mat_ochre=material('Prop_FadedOchrePaint',metal=.15,maps={**paintpaths['OchrePaint'],'Normal':VENDOR/'rusty_painted_metal/rusty_painted_metal_nor_gl_2k.png'},normal=.22)
mat_roof=material('Building_RustedGalvanizedRoof',metal=.6,maps={**paintpaths['RoofZinc'],'Normal':SRC5/'textures/rusty_metal_02_Normal.png'},normal=.35)
mat_bolt=material('Prop_BareSteel',(.24,.27,.26,1),.39,.85)
mat_rubber=material('Prop_AgedRubber',(.026,.029,.025,1),.88)
mat_dark=material('Interior_ShadowedPaint',(.10,.125,.11,1),.83)
mat_light=material('Interior_Enamel',(.48,.46,.34,1),.65)
N=512
q=np.linspace(-1,1,N,dtype=np.float32);rad=np.sqrt(q[:,None]**2+q[None,:]**2)
wat=np.ones((N,N,4),np.float32);wat[:,:,:3]=np.array([.08,.10,.085])[None,None,:];wat[:,:,3]=np.clip((1-rad)*7,0,.66)
wrough=np.ones_like(wat);wrough[:,:,:3]=(.13+np.clip((rad-.7)*3,0,.65))[...,None]
wpack=np.zeros_like(wat);wpack[:,:,0]=.025;wpack[:,:,3]=1-wrough[:,:,0]
watermaps={'BaseColor':save_tex('Puddle_BaseColor',wat,True),'Roughness':save_tex('Puddle_Roughness',wrough),'MetallicSmoothness':save_tex('Puddle_MetallicSmoothness',wpack)}
mat_water=material('Ground_ShallowRainwater',(1,1,1,1),.13,.025,watermaps,alpha='Transparent')
mat_water.node_tree.nodes.get('Principled BSDF').inputs['Coat Weight'].default_value=.55
mat_moss=material('Ground_WallMoss',(.052,.078,.025,1),.95)
mat_grass=[material('Vegetation_Grass_'+str(i),c,.85) for i,c in enumerate([(.105,.135,.035,1),(.16,.17,.065,1),(.22,.20,.095,1),(.072,.11,.028,1)])]
mat_leaf=[material('Vegetation_Leaf_'+str(i),c,.79) for i,c in enumerate([(.12,.17,.045,1),(.17,.20,.065,1),(.22,.21,.077,1),(.09,.145,.032,1)])]
mat_bark=photo('Vegetation_Bark','wood_planks_grey',(.31,.29,.21,1),.92,.7)
mat_birch=photo('Vegetation_BirchBark','concrete_wall_004',(.82,.78,.65,1),.91,.65)
mat_litter=material('Ground_FallenLeaves',(.16,.105,.037,1),.93)
mat_stone=[material('Ground_Pebble_'+str(i),c,.84) for i,c in enumerate([(.13,.14,.12,1),(.20,.205,.18,1),(.29,.27,.22,1)])]

def mesh(name, verts, faces, mat, tile=1, uv=None, smooth=False):
    me=bpy.data.meshes.new(name); me.from_pydata([U(v) for v in verts],[],faces); me.update()
    ob=bpy.data.objects.new(name,me); scene.collection.objects.link(ob)
    if isinstance(mat,list):
        for m in mat:me.materials.append(m)
    else:me.materials.append(mat)
    layer=me.uv_layers.new(name='UVMap')
    for p in me.polygons:
        p.use_smooth=smooth
        normal=p.normal; ax=max(range(3),key=lambda i:abs(normal[i]))
        for li in p.loop_indices:
            vi=me.loops[li].vertex_index
            if uv is not None: layer.data[li].uv=uv[vi]
            else:
                v=me.vertices[vi].co
                layer.data[li].uv=(v[(ax+1)%3]/tile,v[(ax+2)%3]/tile)
    return ob
def bevel(ob,width=.015,segments=2):
    b=ob.modifiers.new('Real edge radius','BEVEL'); b.width=width; b.segments=segments
    b.limit_method='ANGLE'; b.angle_limit=.5
    bpy.context.view_layer.objects.active=ob; ob.select_set(True)
    bpy.ops.object.modifier_apply(modifier=b.name); ob.select_set(False)
    return ob
def box(name,c,s,mat,bevelw=.012,tile=2,coll=False):
    x,z,h=c; sx,sz,sh=[i*.5 for i in s]
    vv=[(x+a*sx,z+b*sz,h+d*sh) for a,b,d in [(-1,-1,-1),(-1,1,-1),(1,1,-1),(1,-1,-1),(-1,-1,1),(-1,1,1),(1,1,1),(1,-1,1)]]
    # U conversion reverses handedness relative to (X,Z,H), use outward winding.
    ff=[(3,2,1,0),(5,6,7,4),(1,5,4,0),(2,6,5,1),(3,7,6,2),(0,4,7,3)]
    o=mesh(name,vv,ff,mat,tile)
    if bevelw: bevel(o,bevelw)
    if coll:COLL.append({'node':name,'type':'Box','center':list(c),'size':[s[0],s[2],s[1]],'centerUnity':[c[0],c[2],c[1]],'rotationEuler':[0,0,0]})
    return o
def tube(name, points, radii, mat, sides=12, caps=True, tile=1):
    pp=[U(p) for p in points]; vv=[]; uv=[]
    dist=0
    for j,p in enumerate(pp):
        if j:dist+=(p-pp[j-1]).length
        tangent=(pp[min(j+1,len(pp)-1)]-pp[max(j-1,0)]).normalized()
        other=Vector((0,0,1)) if abs(tangent.z)<.9 else Vector((1,0,0))
        a=tangent.cross(other).normalized(); b=tangent.cross(a).normalized()
        r=radii[j] if isinstance(radii,list) else radii
        for k in range(sides):
            v=p+r*(a*math.cos(k*2*math.pi/sides)+b*math.sin(k*2*math.pi/sides)); vv.append((v.x,-v.y,v.z)); uv.append((k/sides,dist/tile))
    ff=[]
    for j in range(len(pp)-1):
        for k in range(sides): ff.append((j*sides+k,j*sides+(k+1)%sides,(j+1)*sides+(k+1)%sides,(j+1)*sides+k))
    if caps:ff.extend([tuple(reversed(range(sides))),tuple((len(pp)-1)*sides+k for k in range(sides))])
    return mesh(name,vv,ff,mat,tile,uv,smooth=True)
def beam(name,a,b,w,d,mat):
    o=box(name,(0,0,0),(w,d,(U(b)-U(a)).length),mat,.008,1)
    o.location=(U(a)+U(b))*.5; o.rotation_euler=(U(b)-U(a)).to_track_quat('Z','Y').to_euler()
    return o
def join(obs,name):
    obs=[o for o in obs if o and o.name in bpy.data.objects]
    if not obs:return None
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs:o.select_set(True)
    bpy.context.view_layer.objects.active=obs[0]; bpy.ops.object.join()
    o=obs[0];o.name=name; bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);o.select_set(False)
    return o
def rotate_u(ob, center, yaw):
    m=Matrix.Translation(U(center))@Matrix.Rotation(-math.radians(yaw),4,'Z')@Matrix.Translation(-U(center))
    ob.matrix_world=m@ob.matrix_world
def surface(name,x0,x1,z0,z1,n,mat,func,atlas=False):
    vv=[]; uv=[]; ff=[]
    for j in range(n+1):
        z=z0+(z1-z0)*j/n
        for i in range(n+1):
            x=x0+(x1-x0)*i/n; vv.append((x,z,func(x,z)));uv.append(((x+16)/32,(z+16)/32) if atlas else (x/2,z/2))
    for j in range(n):
        for i in range(n):
            a=j*(n+1)+i;ff.append((a,a+n+1,a+n+2,a+1))
    return mesh(name,vv,ff,mat,uv=uv,smooth=True)
def terrain_h(x,z):
    # Main circulation/door thresholds remain flat; natural edge rolls gently.
    e=max(0,min(1,(max(abs(x),abs(z))-16)/16))
    return e*(.25*math.sin(x*.21)*math.cos(z*.16)+.12*math.sin(z*.57))-.045

# Eight metre terrain chunks: collision stays separate from vegetation/props.
for j in range(10):
    for i in range(10):
        x=-40+i*8; z=-40+j*8
        o=surface(f'GEO_Ground_Forest_{i:02}_{j:02}',x,x+8,z,z+8,8,mat_mud,terrain_h)
        COLL.append({'node':o.name,'type':'Mesh','convex':False,'walkable':True})
o=surface('GEO_Ground_HeroYard',-16,16,-16,16,96,mat_ground,lambda x,z:terrain_h(x,z)+.009,True)
COLL.append({'node':o.name,'type':'Mesh','convex':False,'walkable':True})

# Battered asphalt road with broken shoulders, not a sharp rectangle.
vv=[];uv=[]
for i in range(161):
    x=-40+i*.5
    for side in [-1,1]:
        z=-21+side*(3.3+.13*math.sin(x*1.7)+.06*math.cos(x*7.3))
        vv.append((x,z,-.013));uv.append((x/3,z/3))
ff=[(2*i,2*i+1,2*i+3,2*i+2) for i in range(160)]
o=mesh('GEO_Ground_Road',vv,ff,mat_asphalt,uv=uv)
COLL.append({'node':o.name,'type':'Mesh','convex':False,'walkable':True})
# Shallow transition entry from road through the gate.
o=surface('GEO_Ground_GateApproach',5.6,13.4,-18,-11.7,24,mat_ground,lambda x,z:-.02,True)
COLL.append({'node':o.name,'type':'Mesh','convex':False,'walkable':True})

# Foundation, full slab, load-bearing walls around actual clear openings.
box('GEO_Building_Foundation',(-3.5,9,.065),(13.3,10.3,.31),mat_concrete,.035,2,True)
box('GEO_Building_Floor',(-3.5,9,.23),(12.75,9.8,.12),mat_concrete,.02,2,True)
box('GEO_Building_BackWall',(-3.5,13.84,2.06),(13,.32,3.64),mat_plaster,.018,2,True)
box('GEO_Building_LeftWall',(-9.84,9,2.06),(.32,9.7,3.64),mat_plaster,.018,2,True)
box('GEO_Building_RightWall',(2.84,9,2.06),(.32,9.7,3.64),mat_plaster,.018,2,True)
# Photograph-based accepted r8 window bay; source file stays unchanged.
with bpy.data.libraries.load(str(SRC8/'source/ENV-FACADE-009_r8.blend'),link=False) as (a,b):
    b.objects=[n for n in a.objects if not n.startswith(('Camera','Area','Sun','World','Interior','Right_WallReturn','Downpipe','Pipe_','Clamp_'))]
app=[]
for o in b.objects:
    if not o or o.type!='MESH':continue
    scene.collection.objects.link(o)
    app.append(o)
bpy.context.view_layer.update()
for o in app:o.matrix_world=Matrix.Translation(U((-8.4,4,.25)))@Matrix.Rotation(math.pi,4,'Z')@o.matrix_world
window=join(app,'GEO_Building_R8WindowBay')
# Preserve inherited exact material settings / source path references.
registry8=json.loads((SRC8/'materials-r8.json').read_text())
for m in window.data.materials:
    orig=m.name.split('.00')[0]; r=registry8.get(orig)
    if r:
        paths={k:relative((SRC8/v).resolve()) for k,v in r.get('maps',{}).items() if k!='Height'}
        REG[m.name]={'materialName':m.name,'shader':'Standard','baseColor':r.get('base_color_tint',[1,1,1,1]),'metallic':r.get('metallic',0),'roughness':r.get('roughness_fallback',.75),'normalStrength':r.get('normal_strength',.6),'alphaMode':r.get('alpha_mode','Opaque'),'maps':paths,'srgb':{k:k=='BaseColor' for k in paths},'normalConvention':'OpenGL +Y','metallicChannel':'R','smoothnessChannel':'A'}
        if r.get('alpha_mode')=='Transparent':REG[m.name]['baseColor'][3]=r.get('standard_alpha',1)
    # Make image nodes survive library relative path context after appending.
    for n in m.node_tree.nodes:
        if n.type=='TEX_IMAGE' and n.image:
            fn=Path(bpy.path.abspath(n.image.filepath))
            if not fn.exists():
                matches=list(SRC5.glob('textures/'+fn.name))+list(SRC7.glob('textures/'+fn.name))
                if matches:n.image.filepath=str(matches[0])
            if Path(bpy.path.abspath(n.image.filepath)).exists():n.image.reload()
# Window bay collision as four boxes preserves the glazing opening.
for name,c,s in [('Left',(-9.48,4.16,1.83),(.83,.32,2.9)),('Right',(-7.32,4.16,1.83),(.83,.32,2.9)),('Lower',(-8.4,4.16,.71),(1.34,.32,.91)),('Upper',(-8.4,4.16,3.0),(1.34,.32,.5))]:
    COLL.append({'node':window.name,'type':'Box','id':'WindowBay'+name,'centerUnity':[c[0],c[2],c[1]],'size':[s[0],s[2],s[1]],'rotationEuler':[0,0,0]})
for a,b in [(-10,-9.9),(-6.9,-6.35),(-5.25,-2.1),(1.3,3)]:
    box('GEO_Building_FrontPier',((a+b)/2,4.16,2.04),(b-a,.32,3.58),mat_plaster,.015,2,True)
box('GEO_Building_FrontUpperBand',(-3.5,4.16,3.56),(13,.32,.61),mat_plaster,.015,2,True)
box('GEO_Building_DoorLintel',(-5.8,4.16,3.0),(1.1,.32,1.12),mat_plaster,.015,2,True)
box('GEO_Building_GarageLintel',(-.4,4.16,3.35),(3.4,.32,.99),mat_plaster,.015,2,True)
for z in [4,14]:
    # Concrete ring beam under the roof, a logical seam at weathering change.
    box('GEO_Building_RingBeam',(-3.5,z,3.89),(13.2,.43,.19),mat_concrete,.012,2)
# Two gables with real interior volume.
for x in [-10,3]:
    g=mesh('GEO_Building_Gable',[(x,3.8,3.9),(x,14.2,3.9),(x,9,5.45)],[(0,2,1)],mat_plaster,2)
    # explicit two-sided geometry, no culling workaround material
    sol=g.modifiers.new('Wall thickness','SOLIDIFY');sol.thickness=.21; bpy.context.view_layer.objects.active=g;g.select_set(True);bpy.ops.object.modifier_apply(modifier=sol.name);g.select_set(False)
for x in [-9.8,-6.8,-3.8,-.8,2.8]:
    beam('GEO_Building_RoofTie',(x,4.05,3.79),(x,13.95,3.79),.13,.18,mat_wood)
    beam('GEO_Building_Rafter',(x,3.6,3.94),(x,9,5.46),.12,.16,mat_wood)
    beam('GEO_Building_Rafter',(x,9,5.46),(x,14.4,3.94),.12,.16,mat_wood)
    beam('GEO_Building_TrussStrut',(x,6.7,3.82),(x,9,5.4),.10,.12,mat_wood)
    beam('GEO_Building_TrussStrut',(x,11.3,3.82),(x,9,5.4),.10,.12,mat_wood)
# Corrugated roof geometry, sinusoidal profile gives a proper grazing silhouette.
for side in [-1,1]:
    vv=[];uv=[];ff=[]; nx=260
    for iz in range(2):
        z=9+side*5.55*iz; h=5.52-1.56*iz
        for ix in range(nx+1):
            x=-10.55+14.1*ix/nx
            ripple=.026*math.sin((x+10.55)*2*math.pi/.18)
            vv.append((x,z,h+ripple));uv.append((x/2,z/2))
    for ix in range(nx):ff.append((ix,nx+1+ix,nx+2+ix,ix+1) if side==1 else (ix,ix+1,nx+2+ix,nx+1+ix))
    roof=mesh('GEO_Building_CorrugatedRoof_'+str(side),vv,ff,mat_roof,uv=uv,smooth=True)
    sol=roof.modifiers.new('Sheet gauge','SOLIDIFY');sol.thickness=.012
    bpy.context.view_layer.objects.active=roof;roof.select_set(True);bpy.ops.object.modifier_apply(modifier=sol.name);roof.select_set(False)
    for ix in range(15):
        x=-10.5+ix*.995
        beam('GEO_Building_RoofStandingLap',(x,9,5.55),(x,9+side*5.55,3.99),.018,.025,mat_roof)
beam('GEO_Building_RidgeCap',(-10.6,9,5.59),(3.6,9,5.59),.22,.06,mat_roof)
for x in [-10.52,3.52]:
    beam('GEO_Building_Bargeboard',(x,3.45,3.93),(x,9,5.55),.075,.18,mat_wood)
    beam('GEO_Building_Bargeboard',(x,9,5.55),(x,14.55,3.93),.075,.18,mat_wood)

# Service door stands inward on hinges; garage folding shutters stand against
# the piers. Clear opening and ramp are not blocked by a collider bounding box.
door=box('GEO_Building_ServiceDoor',(-6.30,4.70,1.42),(.085,1.03,2.29),mat_teal,.018,1,True)
for h in [.45,2.15]:tube('GEO_Building_DoorHinge',[(-6.34,4.22,h),(-6.34,4.22,h+.13)],.018,mat_bolt)
tube('GEO_Building_DoorHandle',[(-6.24,5.1,1.25),(-6.17,5.1,1.25),(-6.17,4.96,1.25)],.014,mat_bolt)
for a,b in [(-6.45,-6.32),(-5.28,-5.15)]:box('GEO_Building_DoorJamb',((a+b)/2,3.97,1.48),(b-a,.13,2.5),mat_steel,.012,1)
box('GEO_Building_DoorHead',(-5.8,3.97,2.7),(1.3,.13,.12),mat_steel,.01,1)
for i in range(3):box('GEO_Building_ServiceStep',(-5.8,3.2+i*.26,.05+i*.05),(1.45,1.0-i*.25,.1+i*.1),mat_concrete,.018,2,True)
for x in [-2.16,1.36]:
    box('GEO_Building_GarageSteelJamb',(x,4.02,1.64),(.10,.13,2.81),mat_steel,.01,1)
box('GEO_Building_GarageSteelHead',(-.4,4.02,3.06),(3.62,.15,.14),mat_steel,.01,1)
for side,x in [(-1,-3.0),(1,2.0)]:
    panel=box('GEO_Building_GarageFoldedLeaf',(x,3.90,1.63),(1.55,.10,2.72),mat_teal,.02,1)
    rotate_u(panel,(x,3.9,0),side*8)
    # Welded stiffeners and small creased sheet profile.
    for h in [.35,1.6,2.92]:box('GEO_Building_GarageCrossbar',(x,3.82,h),(1.5,.055,.065),mat_steel,.006,1)
    beam('GEO_Building_GarageBrace',(x-.65,3.82,.4),(x+.65,3.82,2.86),.05,.04,mat_steel)
# Sloping garage threshold.
ramp=mesh('GEO_Building_GarageRamp',[(-2.17,2.15,-.005),(1.37,2.15,-.005),(1.37,4.25,.30),(-2.17,4.25,.30)],[(0,3,2,1)],mat_concrete,2)
COLL.append({'node':ramp.name,'type':'Mesh','convex':False,'walkable':True})

# Lean-to awning, actual braced posts, corrugation and collected rain gutter.
for x in [-9.65,-4.35]:
    box('GEO_Building_AwningFoot',(x,1.8,.08),(.4,.4,.23),mat_concrete,.025,2,True)
    box('GEO_Building_AwningPost',(x,1.8,1.65),(.115,.115,3.1),mat_wood,.01,1,True)
    beam('GEO_Building_AwningKnee',(x,1.8,2.35),(x,2.5,3.13),.085,.085,mat_wood)
beam('GEO_Building_AwningEave',(-10,1.65,3.08),(-4.05,1.65,3.08),.14,.16,mat_wood)
for x in [-9.7,-8.4,-7.1,-5.8,-4.4]:beam('GEO_Building_AwningRafter',(x,1.5,3.1),(x,4.02,3.52),.075,.13,mat_wood)
vv=[];ff=[]
for iz,z in enumerate([1.4,4.1]):
    for i in range(121):
        x=-10.05+i*.05;vv.append((x,z,3.1+(z-1.4)*.155+.018*math.sin(i*math.pi*.55)))
for i in range(120):ff.append((i,121+i,122+i,1+i))
awning=mesh('GEO_Building_AwningRoof',vv,ff,mat_roof,2)
sol=awning.modifiers.new('Sheet gauge','SOLIDIFY');sol.thickness=.009
bpy.context.view_layer.objects.active=awning;awning.select_set(True);bpy.ops.object.modifier_apply(modifier=sol.name);awning.select_set(False)
# Open half-round gutter trough with brackets.
for z,h,x0,x1 in [(3.42,3.92,-10.6,3.6),(1.35,3.06,-10.1,-4.0)]:
    vv=[];ff=[]
    for x in [x0,x1]:
        for j in range(13):
            a=math.pi*j/12;vv.append((x,z+.075*math.cos(a),h-.075*math.sin(a)))
    for j in range(12):ff.append((j,j+1,14+j,13+j))
    mesh('GEO_Building_Gutter',vv,ff,mat_roof,2,smooth=True)
    for i in range(int((x1-x0)/.7)):
        x=x0+i*.7;tube('GEO_Building_GutterBracket',[(x,z-.08,h+.01),(x,z-.085,h-.08),(x,z+.08,h-.08),(x,z+.08,h+.01)],.008,mat_bolt,6)
tube('GEO_Building_Downpipe',[(2.55,3.42,3.91),(2.55,3.42,3.65),(2.55,3.72,3.42),(2.55,3.72,.38),(2.55,3.46,.13),(2.55,3.25,.13)],.052,mat_roof,20)
for h in [.75,2.4,3.25]:
    tube('GEO_Building_DownpipeCollar',[(2.55,3.72,h),(2.55,3.72,h+.045)],.059,mat_bolt,20)
    box('GEO_Building_DownpipeMount',(2.55,3.91,h+.02),(.12,.20,.045),mat_bolt,.004,1)
# Lower wall construction scars: several exposed brick courses / chipped render.
for i in range(9):
    x=-5.1+i*.31; h=.43+(i%3)*.075
    box('GEO_Building_ExposedBrick',(x,3.985,h),(.28,.035,.13),mat_brick,.008,.5)

# Workshop interior: workbench, shelf contents, fluorescent fittings and source
# locker. Useful source geometry is reused rather than remodelled as a cube.
bench=[]
bench.append(box('BenchTop',(-2.4,11.6,1.0),(4.2,.82,.095),mat_wood,.018,1))
for x in [-4.2,-.6]:
    for z in [11.35,11.85]:bench.append(box('BenchLeg',(x,z,.55),(.065,.065,.9),mat_steel,.005,1))
bench.append(box('BenchShelf',(-2.4,11.6,.35),(4.1,.75,.045),mat_wood,.008,1))
benchobj=join(bench,'GEO_Prop_Workbench');benchobj.location.y+=1.6
COLL.append({'node':benchobj.name,'type':'Box','centerUnity':[-2.4,.55,10.0],'size':[4.2,1.05,.82],'rotationEuler':[0,0,0]})
for i in range(7):box('GEO_Prop_BenchBoard',(-4+i*.53,9.6,1.065),(.50,.12,.06),mat_wood,.008,1)
# Bench vise with jaws, guide, screw and handle, readable from the doorway.
box('GEO_Prop_ViseBase',(-1.05,9.75,1.105),(.30,.24,.08),mat_teal,.018,.3)
box('GEO_Prop_ViseFixedJaw',(-1.05,9.66,1.25),(.30,.085,.22),mat_teal,.02,.3)
box('GEO_Prop_ViseMovingJaw',(-1.05,9.42,1.25),(.30,.08,.22),mat_teal,.02,.3)
for z in [9.615,9.465]:box('GEO_Prop_ViseJawSteel',(-1.05,z,1.345),(.30,.02,.06),mat_bolt,.006,.3)
tube('GEO_Prop_ViseScrew',[(-1.05,9.77,1.18),(-1.05,9.22,1.18)],.024,mat_bolt,16)
tube('GEO_Prop_ViseHandle',[(-1.19,9.22,1.18),(-.91,9.22,1.18)],.009,mat_bolt,12)
# Electric motor shell / shaft with cooling fins, no gameplay meaning.
tube('GEO_Prop_BenchMotor',[(-3.65,9.9,1.27),(-3.05,9.9,1.27)],.18,mat_teal,24)
for i in range(9):tube('GEO_Prop_MotorFin',[(-3.64+i*.065,9.9,1.27),(-3.62+i*.065,9.9,1.27)],.20,mat_dark,24)
tube('GEO_Prop_MotorShaft',[(-3.05,9.9,1.27),(-2.88,9.9,1.27)],.028,mat_bolt,16)
box('GEO_Prop_MotorFoot',(-3.35,9.9,1.08),(.55,.4,.06),mat_teal,.015,.5)
# Wall tool rack and four bent tools with actual silhouettes.
box('GEO_Prop_ToolBackboard',(-2.6,13.58,1.95),(2.8,.055,1.1),mat_wood,.012,1)
for i in range(6):
    x=-3.7+i*.43
    tube('GEO_Prop_HangingTool',[(x,13.49,1.65),(x,13.49,2.15),(x+.07,13.49,2.21),(x+.14,13.49,2.15)],.015,mat_bolt,8)
for z in [7.2,10.3]:
    for h in [.4,1.1,1.8,2.5]:box('GEO_Prop_SteelShelf',(2.3,z,h),(.60,2.3,.045),mat_roof,.006,1)
    for dz in [-1.1,1.1]:
        for x in [2.0,2.6]:box('GEO_Prop_ShelfUpright',(x,z+dz,1.5),(.035,.035,2.6),mat_steel,.004,1)
with bpy.data.libraries.load(str(LOCKER/'source/PersonalLocker_game_v1.blend'),link=False) as (a,b):
    b.objects=[n for n in a.objects if n in ['Locker_Body_LOD0','Locker_Door_LOD0']]
lo=[]
for o in b.objects:
    if not o:continue
    scene.collection.objects.link(o);lo.append(o)
bpy.context.view_layer.update()
locker_original={o.name:o.matrix_world.copy() for o in lo}
for o in lo:
    o.parent=None
    o.matrix_world=Matrix.Translation(U((-8.75,11.8,.29)))@locker_original[o.name]
    for m in o.data.materials:
        for n in m.node_tree.nodes:
            if n.type=='TEX_IMAGE' and n.image:
                fn=Path(bpy.path.abspath(n.image.filepath));candidate=LOCKER/'textures'/fn.name
                if candidate.exists():n.image.filepath=str(candidate)
locker=join(lo,'GEO_Prop_PersonalLocker_SourceLOD0')
bind=json.loads((LOCKER/'MATERIAL_BINDING.json').read_text())['materials']
for m in locker.data.materials:
    key=m.name.split('.00')[0]; r=bind.get(key,{})
    mp={}
    for k,v in r.get('textures',{}).items():mp[{'baseColor':'BaseColor','normal':'Normal','roughness':'Roughness','metallic':'Metallic'}[k]]=relative(LOCKER/v['file'])
    REG[m.name]={'materialName':m.name,'shader':'Standard','baseColor':r.get('baseColorLinear',[1,1,1,1]),'metallic':r.get('metallic',0),'roughness':r.get('roughness',.8),'normalStrength':1,'alphaMode':'Opaque','maps':mp,'srgb':{k:k=='BaseColor' for k in mp},'normalConvention':'OpenGL +Y'}
COLL.append({'node':locker.name,'type':'Box','centerUnity':[-8.75,1.22,11.8],'size':[.60,1.85,.54],'rotationEuler':[0,0,0]})
for x in [-6,-1]:
    box('GEO_Building_FluorescentHousing',(x,9,3.68),(1.3,.16,.09),mat_light,.018,1)
    for dz in [-.04,.04]:tube('GEO_Building_FluorescentTube',[(x-.56,9+dz,3.61),(x+.56,9+dz,3.61)],.018,mat_light,12)
# Conduit follows the interior wall and enters a junction box.
tube('GEO_Building_ElectricalConduit',[(-9.62,6,.5),(-9.62,6,3.35),(-9.62,12.9,3.35),(1.9,12.9,3.35)],.016,mat_bolt,10)
box('GEO_Building_JunctionBox',(-9.61,6,1.5),(.12,.24,.28),mat_teal,.014,1)

# Yard props have construction: lathed drums, caps, ribs, pallet boards, nails.
def barrel(name,x,z,h=.0,mat=mat_teal):
    prof=[(0,.265),(.035,.28),(.065,.28),(.09,.267),(.22,.27),(.245,.282),(.27,.282),(.30,.272),(.60,.272),(.625,.284),(.65,.284),(.68,.269),(.85,.265),(.875,.28),(.905,.28)]
    vv=[];uv=[];ff=[];ns=40
    for j,(y,r) in enumerate(prof):
        for i in range(ns):
            a=i*2*math.pi/ns; dent=1-.025*math.exp(-((a-1.2)/.4)**2)*math.sin(y*3)
            vv.append((x+r*math.cos(a)*dent,z+r*math.sin(a),h+y));uv.append((i/ns,y))
    for j in range(len(prof)-1):
        for i in range(ns):ff.append((j*ns+i,j*ns+(i+1)%ns,(j+1)*ns+(i+1)%ns,(j+1)*ns+i))
    ff += [tuple(reversed(range(ns))),tuple((len(prof)-1)*ns+i for i in range(ns))]
    ff=[tuple(reversed(f)) for f in ff]
    o=mesh(name,vv,ff,mat,uv=uv,smooth=True)
    tube(name+'_Cap',[(x+.13,z,.0+h+.907),(x+.13,z,.0+h+.925)],.033,mat_bolt,12)
    COLL.append({'node':name,'type':'Capsule','centerUnity':[x,h+.45,z],'radius':.29,'height':.91,'direction':1})
    return o
barrel('GEO_Prop_DrumTeal',3.9,4.9,0,mat_teal)
barrel('GEO_Prop_DrumOchre',4.5,5.5,0,mat_ochre)
barrel('GEO_Prop_DrumRust',3.8,5.9,0,mat_steel)
def pallet(name,x,z,rot=0):
    a=[]
    for xx in [-.48,0,.48]:a.append(box('PalletRunner',(x+xx,z,.065),(.09,.8,.12),mat_wood,.006,.6))
    for j in range(7):a.append(box('PalletDeck',(x,z-.36+j*.12,.15),(1.2,.095,.043),mat_wood,.006,.65))
    for zz in [-.34,.34]:a.append(box('PalletLower',(x,z+zz,.015),(1.2,.12,.032),mat_wood,.005,.65))
    o=join(a,name);rotate_u(o,(x,z,0),rot)
    COLL.append({'node':name,'type':'Box','centerUnity':[x,.09,z],'size':[1.2,.18,.8],'rotationEuler':[0,rot,0]})
    return o
pallet('GEO_Prop_PalletLoaded',6.0,4.3,12)
pallet('GEO_Prop_PalletSpare',6.2,5.5,-8)
def crate(name,x,z,h,w=.8,d=.65,t=.72):
    a=[]
    for j in range(6):
        y=h+.05+j*(t-.1)/5
        for zz in [-d/2,d/2]:a.append(box('CratePlank',(x,z+zz,y),(w,.035,.1),mat_wood,.005,.6))
        for xx in [-w/2,w/2]:a.append(box('CrateSide',(x+xx,z,y),(.035,d,.1),mat_wood,.005,.6))
    for i in range(5):a.append(box('CrateLid',(x-w*.4+i*w*.2,z,h+t),(.145,d,.035),mat_wood,.005,.6))
    for xx in [-w*.39,w*.39]:
        for zz in [-d/2-.025,d/2+.025]:a.append(box('CrateStrap',(x+xx,z+zz,h+t/2),(.07,.025,t+.04),mat_wood,.005,.6))
    o=join(a,name)
    COLL.append({'node':name,'type':'Box','centerUnity':[x,h+t/2,z],'size':[w+.06,t+.06,d+.08],'rotationEuler':[0,0,0]})
    return o
crate('GEO_Prop_PlankCrate_A',6,4.3,.18)
crate('GEO_Prop_PlankCrate_B',6.6,4.4,.18,.65,.65,.55)
crate('GEO_Prop_InteriorCrate',1.9,8.1,.43,.52,.55,.48)
for i in range(6):
    z=8.0+(i%2)*.16;h=.10+(i//2)*.15
    tube('GEO_Prop_StackedSteelPipe',[(3.7,z,h),(7.1,z,h)],.069,mat_steel,16,caps=False)
for x in [4.0,6.8]:box('GEO_Prop_PipeRack',(x,8.1,.035),(.12,.8,.11),mat_wood,.008,1)
# Old wheel/tyre, toroidal profile via ring lathe.
def tire(name,x,z,h):
    vv=[];ff=[];aN=48;bN=10
    for i in range(aN):
        a=i*2*math.pi/aN
        for j in range(bN):
            b=j*2*math.pi/bN;r=.25+.105*math.cos(b)
            vv.append((x+r*math.cos(a),z+r*math.sin(a),h+.105*math.sin(b)))
    for i in range(aN):
        for j in range(bN):ff.append((i*bN+j,((i+1)%aN)*bN+j,((i+1)%aN)*bN+(j+1)%bN,i*bN+(j+1)%bN))
    return mesh(name,vv,[tuple(reversed(f)) for f in ff],mat_rubber,1,smooth=True)
tire('GEO_Prop_OldTyre',4.4,7,.11)
tire('GEO_Prop_OldTyreStack',4.42,7,.31)

# Fence built in 2m bays; posts, lower clearance and braced open gate.
def fence_bay(name,a,b,wood=True):
    a=Vector(a);b=Vector(b);v=b-a; length=v.length;v.normalize();perp=Vector((-v.y,v.x))
    obs=[]
    for p in [a,b]:obs.append(box('FencePost',(p.x,p.y,.92),(.10,.10,1.88),mat_steel,.009,1))
    for h in [.42,1.38]:obs.append(beam('FenceRail',(a.x,a.y,h),(b.x,b.y,h),.065,.075,mat_wood if wood else mat_steel))
    count=int(length/.17)
    for i in range(count):
        p=a+v*((i+.5)*length/count);hh=1.63+random.uniform(-.055,.055)
        ob=box('FencePaling',(p.x,p.y,hh/2+.1),(.15,.028,hh),mat_wood if wood else mat_teal,.005,.8)
        # local x lies along fence tangent
        rotate_u(ob,(p.x,p.y,0),math.degrees(math.atan2(v.y,v.x)));obs.append(ob)
    o=join(obs,name)
    COLL.append({'node':name,'type':'Mesh','convex':False,'walkable':False})
for i in range(16):fence_bay(f'GEO_Fence_Left_{i:02}',(-16,-12+i*2),(-16,-10+i*2))
for i in range(16):fence_bay(f'GEO_Fence_Back_{i:02}',(-16+i*2,20),(-14+i*2,20))
for i in range(16):fence_bay(f'GEO_Fence_Right_{i:02}',(16,-12+i*2),(16,-10+i*2),False)
for i in range(11):fence_bay(f'GEO_Fence_Front_{i:02}',(-16+i*2,-12),(-14+i*2,-12))
fence_bay('GEO_Fence_FrontShort',(12,-12),(16,-12))
def gate_leaf(name,pivot,width,yaw):
    x,z=pivot;obs=[]
    for h in [.15,1.72]:obs.append(beam('GateRail',(x,z,h),(x+width,z,h),.07,.07,mat_steel))
    for xx in [x,x+width]:obs.append(box('GateStile',(xx,z,.94),(.075,.075,1.63),mat_steel,.007,1))
    obs.append(beam('GateDiagonal',(x,z,.2),(x+width,z,1.67),.045,.055,mat_steel))
    for i in range(34):
        xx=x+(i+.5)*width/34
        obs.append(box('GateSheetFold',(xx,z+.01+.012*math.cos(i*math.pi),.95),(abs(width)/34+.003,.025,1.49),mat_teal,.002,.9))
    o=join(obs,name);rotate_u(o,(x,z,0),yaw)
    COLL.append({'node':name,'type':'Mesh','convex':False,'walkable':False})
gate_leaf('GEO_Fence_OpenGateLeft',(6,-12),2.7,-105)
gate_leaf('GEO_Fence_OpenGateRight',(12,-12),-2.7,105)
for x in [6,12]:
    box('GEO_Fence_GatePost',(x,-12,1.03),(.16,.16,2.08),mat_steel,.012,1,True)
    for h in [.35,1.55]:tube('GEO_Fence_GateHinge',[(x,-12,h),(x,-12,h+.13)],.026,mat_bolt,12)

# Water surfaces are thin, irregular 3D patches, with muddy bevel shoulders.
def puddle(name,x,z,rx,rz,seed):
    rng=random.Random(seed);vv=[(x,z,-.0345)];uv=[(.5,.5)];ff=[]
    for i in range(49):
        a=i*2*math.pi/48; r=1+.045*math.sin(a*5)+.025*math.sin(a*3)
        vv.append((x+rx*r*math.cos(a),z+rz*r*math.sin(a),-.0345));uv.append((.5+.5*math.cos(a),.5+.5*math.sin(a)))
    for i in range(48):ff.append((0,2+i,1+i))
    return mesh(name,vv,ff,mat_water,uv=uv)
puddle('GEO_Ground_Puddle_Main',5.0,-3.3,2.4,.75,1)
puddle('GEO_Ground_Puddle_WheelTrack',8.7,-7.3,.48,2.3,2)
puddle('GEO_Ground_Puddle_Downpipe',2.7,2.7,.68,.36,3)
puddle('GEO_Ground_Puddle_Fence',-13,-5.5,.6,1.4,4)

# Gravel stones: irregular low-poly volume at contact with ground, batched by
# material. A few larger battered concrete fragments break the road shoulders.
groups=[([],[]) for _ in mat_stone]
for i in range(900):
    x=random.uniform(-15,15);z=random.uniform(-15,15)
    if -10.2<x<3.3 and 3.8<z<14.3:continue
    if any(((x-a)/r)**2+((z-b)/s)**2<1.1 for a,b,r,s in [(5,-3.3,2.4,.75),(8.7,-7.3,.48,2.3),(2.7,2.7,.68,.36)]):continue
    size=random.uniform(.018,.075);g=groups[i%3];vv,ff=g;off=len(vv)
    for a,b,c in [(-1,-.5,0),(1,-.6,0),(1,.7,0),(-.7,1,0),(-.45,-.3,.8),(.5,-.2,1),(.4,.5,.7),(-.4,.5,.8)]:vv.append((x+a*size,z+b*size,-.035+c*size*.7))
    ff.extend(tuple(off+j for j in reversed(f)) for f in [(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0),(4,7,6,5)])
for i,(vv,ff) in enumerate(groups):mesh('GEO_Ground_GravelScatter_'+str(i),vv,ff,mat_stone[i])
for i in range(18):
    x=random.uniform(-35,35);z=-17.5+random.uniform(-.2,.35)
    ob=box('GEO_Ground_RoadSpall',(x,z,-.003),(random.uniform(.1,.35),random.uniform(.1,.25),random.uniform(.035,.07)),mat_asphalt,.025,2)
    rotate_u(ob,(x,z,0),random.uniform(0,180))

# Grass is folded 3D blade ribbon geometry, no alpha texture, no collider.
# Short stems around fence/building and tufts at the forest edge; wheel ruts
# and the doorway remain clear. Four batched material meshes per spatial chunk.
grass={}
for i in range(3400):
    x=random.uniform(-38,38);z=random.uniform(-35,38)
    edge=max(abs(x),abs(z))>16
    border=min(abs(x+16),abs(x-16),abs(z-20),abs(z+12))<1.0
    wall=(abs(z-4)<.6 and (-10<x<-3 or 1.7<x<3.5)) or (abs(x-3)<.6 and 4<z<14)
    if not(edge or border or wall):continue
    if -24.6<z<-17.2 or (-10<x<3 and 4<z<14):continue
    key=(int((x+40)//16),int((z+40)//16),i%4)
    vv,ff=grass.setdefault(key,([],[]))
    for k in range(random.randint(4,8)):
        h=random.uniform(.13,.46)*(1.3 if edge else 1);w=random.uniform(.012,.027);a=random.random()*math.tau;lean=random.uniform(.025,.14)
        px=x+random.uniform(-.1,.1);pz=z+random.uniform(-.1,.1);y=terrain_h(px,pz)+.01
        dx=math.cos(a);dz=math.sin(a);off=len(vv)
        vv.extend([(px-w*dz,pz+w*dx,y),(px+w*dz,pz-w*dx,y),(px+dx*lean-w*.5*dz,pz+dz*lean+w*.5*dx,y+h*.6),(px+dx*lean+w*.5*dz,pz+dz*lean-w*.5*dx,y+h*.6),(px+dx*lean*1.5,pz+dz*lean*1.5,y+h)])
        ff.extend([(off,off+2,off+3,off+1),(off+2,off+4,off+3),(off+1,off+3,off+2,off),(off+3,off+4,off+2)])
for (ix,iz,mi),(vv,ff) in grass.items():mesh(f'VEG_Grass_{ix}_{iz}_{mi}',vv,ff,mat_grass[mi])

# Trees: tapered winding trunk, radiating branch skeleton, then many folded
# individual leaf blades distributed through ellipsoidal crowns. No faceted
# conical canopy or giant crossed billboard. Prototype is duplicated at LOD0
# and lighter LOD1 for the forest ring; LOD1 hidden until Unity LODGroup binds.
def tree_prototype(name,birch=False,leafcount=950):
    obs=[]; H=9 if birch else 7.2
    points=[(0,0,0),(.06,.015,H*.28),(-.06,.05,H*.57),(.13,.12,H*.80),(.18,.14,H)]
    obs.append(tube('TreeTrunk',points,[.16,.13,.09,.05,.012],mat_birch if birch else mat_bark,12))
    crowns=[]
    for j in range(13):
        a=j*2.39996;h=H*(.42+j*.034);r=(1-((h/H-.6)*1.5)**2)*random.uniform(1.4,2.3)
        ex=math.cos(a)*r;ez=math.sin(a)*r
        obs.append(tube('TreeBranch',[(.03,.03,h),(ex*.55,ez*.55,h+.4),(ex,ez,h+.8)],[.045,.022,.004],mat_bark,7))
        crowns.append((ex,ez,h+.9,random.uniform(.65,1.0),random.uniform(.6,1.0),random.uniform(.75,1.2)))
    vv=[];ff=[];mid=[]
    for i in range(leafcount):
        cx,cz,ch,rx,rz,rh=crowns[i%len(crowns)]
        a=random.random()*math.tau; u=random.uniform(-1,1);rr=random.random()**(1/3)
        px=cx+math.sqrt(1-u*u)*math.cos(a)*rx*rr;pz=cz+math.sqrt(1-u*u)*math.sin(a)*rz*rr;ph=ch+u*rh*rr
        length=random.uniform(.27,.43);width=length*.61;ang=random.random()*math.tau;dx=math.cos(ang);dz=math.sin(ang);tilt=random.uniform(-.35,.35)
        off=len(vv)
        vv.extend([(px-dx*length*.5,pz-dz*length*.5,ph-tilt*length*.5),(px-dz*width*.5,pz+dx*width*.5,ph-.01),(px,pz,ph+.018),(px+dz*width*.5,pz-dx*width*.5,ph-.01),(px+dx*length*.5,pz+dz*length*.5,ph+tilt*length*.5)])
        fs=[(off,off+1,off+2),(off+1,off+4,off+2),(off+4,off+3,off+2),(off+3,off,off+2)]
        ff.extend(fs+[tuple(reversed(f)) for f in fs]);mid.extend([i%4]*8)
    o=mesh('Leaves',vv,ff,mat_leaf)
    for p,mi in zip(o.data.polygons,mid):p.material_index=mi
    obs.append(o);return join(obs,name)
tree=tree_prototype('VEG_TreePrototype_Alder',False,2400)
birch=tree_prototype('VEG_TreePrototype_Birch',True,2500)
tree_positions=[(-22,8),(-21,18),(-24,-1),(-28,13),(-30,23),(-20,28),(-12,28),(-5,31),(3,29),(11,28),(19,26),(24,19),(25,10),(27,1),(23,-6),(29,-11),(-27,-9),(-33,4),(-33,31),(-25,35),(-15,36),(-2,37),(12,36),(23,34),(33,29),(34,18),(34,5),(33,-8)]
for i,(x,z) in enumerate(tree_positions):
    src=birch if i%3==0 else tree
    ob=src.copy();ob.data=src.data;scene.collection.objects.link(ob);ob.name=f'VEG_Tree_{i:02}_LOD0';ob.location=U((x,z,terrain_h(x,z)));s=random.uniform(.75,1.2);ob.scale=(s,s,s);ob.rotation_euler.z=random.uniform(-3.14,3.14)
    COLL.append({'node':ob.name,'type':'Capsule','centerUnity':[x,s*3.3,z],'radius':.17*s,'height':6.6*s,'direction':1})
    # Geometric LOD1 for trees, branches retained; decimation is explicit.
    lod=ob.copy();lod.data=ob.data.copy();scene.collection.objects.link(lod);lod.name=f'VEG_Tree_{i:02}_LOD1'
    mod=lod.modifiers.new('Forest LOD1','DECIMATE');mod.ratio=.42
    bpy.context.view_layer.objects.active=lod;lod.select_set(True);bpy.ops.object.modifier_apply(modifier=mod.name);lod.select_set(False)
    lod.hide_render=True;lod.hide_set(True);lod['lod_hidden']=True
    MODELS.append({'lod0':ob.name,'lod1':lod.name,'screenRelativeTransitionHeight':[.12,.025],'collider':'trunk only','note':'LOD1 hidden in source; Unity LODGroup must choose exactly one.'})
bpy.data.objects.remove(tree,do_unlink=True);bpy.data.objects.remove(birch,do_unlink=True)

# Sparse young bushes use branch/leaf volume instead of triangular clumps.
for i,(x,z) in enumerate([(-14,1),(-14,17),(14,16),(13,-10),(19,6),(-18,-8),(6,19)]):
    src=next(o for o in scene.objects if o.name=='VEG_Tree_01_LOD0')
    ob=src.copy();ob.data=src.data;scene.collection.objects.link(ob);ob.name=f'VEG_Sapling_{i:02}';ob.location=U((x,z,0));s=random.uniform(.18,.27);ob.scale=(s*1.4,s*1.4,s)

# Fallen leaves concentrate below trees, around walls and fence feet.
vv=[];ff=[]
for i in range(620):
    x=random.uniform(-16,16);z=random.uniform(-13,20)
    if -10<x<3 and 4<z<14:continue
    if abs(z-4)>1.5 and min(abs(x-16),abs(x+16),abs(z-20))>2.2 and random.random()<.75:continue
    a=random.random()*math.tau;l=random.uniform(.035,.09);w=l*.45;off=len(vv)
    vv.extend([(x-l*math.cos(a),z-l*math.sin(a),-.015),(x-w*math.sin(a),z+w*math.cos(a),-.012),(x+l*math.cos(a),z+l*math.sin(a),-.015),(x+w*math.sin(a),z-w*math.cos(a),-.012)])
    ff.append((off,off+1,off+2,off+3))
mesh('GEO_Ground_FallenLeaves',vv,ff,mat_litter,.2)

# Gravel drainage strip and inspection grille beside the ramp.
box('GEO_Building_DrainRecess',(.1,2.15,-.014),(2.6,.24,.035),mat_dark,.004,1)
for i in range(35):box('GEO_Building_DrainGrille',(-1.14+i*.073,2.15,.008),(.026,.24,.035),mat_bolt,.003,1)

# Material maps are already Standard-compatible. Pack scalar metallic into R
# and inverse roughness into A for every photo material, retaining their source.
for name,r in REG.items():
    mp=r['maps']
    if 'MetallicSmoothness' not in mp and 'Roughness' in mp:
        rr=arr(ROOT/mp['Roughness'],1024);p=np.zeros_like(rr)
        if 'Metallic' in mp:p[:,:,0]=arr(ROOT/mp['Metallic'],1024)[:,:,0]
        else:p[:,:,0]=r.get('metallic',0)
        p[:,:,3]=1-rr[:,:,0];mp['MetallicSmoothness']=relative(save_tex(name+'_MetallicSmoothness',p));r['srgb']['MetallicSmoothness']=False

# Dedicated collision mesh nodes, render-disabled. Box/Capsule proposals live
# in the placement contract; never create mesh colliders on grass/leaves.
for c in COLL:
    c['coordinateSpace']='Unity world metres'

# Freeze render geometry, triangulate through exporter, preserve child names.
renderobs=[o for o in scene.objects if o.type=='MESH' and not o.get('lod_hidden')]
for o in renderobs:
    o['role']='vegetation' if o.name.startswith('VEG_') else 'environment'
    o['static']=True
    if o.name.startswith('VEG_Grass'):o['collider']='none'
scene.world=bpy.data.worlds.new('Yard_Daylight');scene.world.use_nodes=True
worldnodes=scene.world.node_tree.nodes;bg=worldnodes.get('Background')
hdr=SRC5/'vendor/kloofendal_48d_partly_cloudy/kloofendal_48d_partly_cloudy_2k.hdr'
env=worldnodes.new('ShaderNodeTexEnvironment');env.image=bpy.data.images.load(str(hdr))
scene.world.node_tree.links.new(env.outputs['Color'],bg.inputs['Color']);bg.inputs['Strength'].default_value=.42
sun=bpy.data.lights.new('Sun_SouthWest','SUN');sun.energy=2.3;sun.angle=math.radians(8)
so=bpy.data.objects.new('Sun_SouthWest',sun);scene.collection.objects.link(so);so.rotation_euler=(-U((-15,-22,25))).to_track_quat('-Z','Y').to_euler()
def area(name,pos,target,power,size,color):
    l=bpy.data.lights.new(name,'AREA');l.energy=power;l.shape='DISK';l.size=size;l.color=color
    o=bpy.data.objects.new(name,l);scene.collection.objects.link(o);o.location=U(pos);o.rotation_euler=(U(target)-o.location).to_track_quat('-Z','Y').to_euler()
area('Interior_BounceOnly',(-3.5,8,3.3),(-3.5,8,.4),230,4.0,(.83,.89,1))
area('Interior_OpenDoorFill',(-.4,4.8,2.9),(-2.5,10,1.3),380,3.0,(.86,.92,1))
def camera(name,pos,target,lens=28):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);scene.collection.objects.link(o);o.location=U(pos);o.rotation_euler=(U(target)-o.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.08;d.clip_end=180;return o
cam=camera('Camera_FP_Yard',(9,-9,1.72),(-3.0,5.8,1.65),28)
camera('Camera_FP_Workshop',(2.0,-1.2,1.72),(-3.2,5.0,1.55),25)
camera('Camera_Overview',(21,-28,18),(-1,5,1.2),40)
scene.camera=cam
for name,pos in [('Marker_Origin',(0,0,0)),('Marker_PositiveX',(3,0,0)),('Marker_PositiveZ',(0,3,0))]:
    marker=bpy.data.objects.new(name,None);scene.collection.objects.link(marker);marker.location=U(pos);marker.empty_display_size=.2
scene.render.resolution_x=1440;scene.render.resolution_y=900;scene.render.resolution_percentage=100
for im in bpy.data.images:
    if im.filepath and not im.packed_file:im.filepath=bpy.path.relpath(bpy.path.abspath(im.filepath),start=str(OUT/'source'))

write_json(OUT/'MATERIALS.json',{'schemaVersion':1,'pathBase':'repo-root','target':'Unity Built-in Standard / Linear','assignment':'Exact imported material name = materialName. Ignore FBX shader graphs.','materials':list(REG.values()),'notes':['Normal maps import as tangent normal, OpenGL +Y.','BaseColor sRGB; scalar/normal/AO/packed linear.','Packed MetallicSmoothness R=metal, A=1-roughness. SmoothnessTextureChannel=MetallicAlpha.','Vegetation is opaque folded double-sided geometry; no alpha test, no collider on blades/leaves.','Rainwater is opaque Standard with low roughness; planar reflection is not supplied.']})
placement={'schemaVersion':1,'units':'metres','axes':{'up':'+Y','forward':'+Z'},'rootTransform':{'position':[0,0,0],'rotationEuler':[0,0,0],'scale':[1,1,1]},'model':'environment/export/RealismYard_v1.fbx','fallbackModel':'environment/export/RealismYard_v1.obj','boundsXZ':[-40,40,-40,40],'heroBoundsXZ':[-16,16,-16,16],'spawn':{'position':[9,1.72,-9],'lookAt':[-3,1.65,5.8],'eyeHeight':1.72,'bodyRadius':.28},'routes':[{'name':'Ворота → двор → гараж','waypoints':[[9,0,-17],[9,0,-10],[5,0,-2],[0,0,1],[-.4,.3,5],[-3,.3,9]]},{'name':'Дверь под навесом','waypoints':[[1,0,-2],[-4,0,1.3],[-5.8,.25,4.8]]}],'openings':[{'name':'Garage','x':[-2.1,1.3],'z':4.16,'height':[.3,3.1],'clearWidth':3.4},{'name':'ServiceDoor','x':[-6.35,-5.25],'z':4.16,'height':[.3,2.6],'clearWidth':1.1},{'name':'Gate','x':[6.15,11.85],'z':-12,'height':[0,2]}],'colliders':COLL,'lodGroups':MODELS,'sun':{'name':'Sun_SouthWest','unityEuler':[40,-42,0],'color':[1,.94,.84],'intensity':1.2,'shadowType':'Soft','note':'HDRI only in Blender preview, matching Unity lighting belongs to integrator.'},'nodes':[{'name':o.name,'category':'vegetation' if o.name.startswith('VEG_') else 'ground' if 'Ground' in o.name else 'building' if 'Building' in o.name else 'props','collider':not o.name.startswith('VEG_Grass')} for o in renderobs]}
write_json(OUT/'PLACEMENT.json',placement)
for n in placement['nodes']:n['collider']=any(c['node']==n['name'] for c in COLL)
placement['axisMarkers']={'Marker_Origin':[0,0,0],'Marker_PositiveX':[3,0,0],'Marker_PositiveZ':[0,0,3]}
placement['colliderAuthoring']='All collider values are Unity world metres. Create collider volumes under identity root, or transform world center/size into node-local space. colliders[] is authoritative; do not infer a leaf MeshCollider from render bounds.'
write_json(OUT/'PLACEMENT.json',placement)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/RealismYard_v1.blend'))

# FBX includes hidden LOD1 objects, preserving named children. Source LOD flags
# do not port reliably: the importer must bind LODGroups before display.
bpy.ops.object.select_all(action='DESELECT')
exportobs=[o for o in scene.objects if o.type=='MESH' or o.name.startswith('Marker_')]
for o in exportobs:
    if o.type=='MESH' and any(len(p.vertices)>4 for p in o.data.polygons):o.modifiers.new('Export ngon triangulation','TRIANGULATE')
for o in exportobs:o.hide_set(False);o.select_set(True)
bpy.ops.export_scene.fbx(filepath=str(OUT/'export/RealismYard_v1.fbx'),use_selection=True,object_types={'MESH','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',bake_space_transform=False,use_mesh_modifiers=True,mesh_smooth_type='FACE',use_tspace=True,path_mode='RELATIVE',embed_textures=False,add_leaf_bones=False,bake_anim=False)

# Deterministic exact-axis OBJ fallback. Position/normal (x,z,-y) and local UV
# preserve metres; one named o per actual mesh, LOD1 excluded from fallback.
with (OUT/'export/RealismYard_v1.obj').open('w') as f:
    f.write('# Realism Yard v1, metres, Unity +Y/+Z, exact world transforms\nmtllib RealismYard_v1.mtl\n')
    vi=1;ti=1;ni=1
    deps=bpy.context.evaluated_depsgraph_get()
    for o in renderobs:
        eo=o.evaluated_get(deps);me=eo.to_mesh();me.calc_loop_triangles();m=o.matrix_world;nm=m.to_3x3().inverted().transposed()
        f.write('o '+o.name+'\n')
        for v in me.vertices:
            p=m@v.co;f.write(f'v {p.x:.7f} {p.z:.7f} {-p.y:.7f}\n')
        uv=me.uv_layers.active
        for i,l in enumerate(me.loops):
            p=uv.data[i].uv if uv else (0,0);f.write(f'vt {p[0]:.7f} {p[1]:.7f}\n')
            n=(nm@me.corner_normals[i].vector).normalized();f.write(f'vn {n.x:.7f} {n.z:.7f} {-n.y:.7f}\n')
        last=None
        for t in me.loop_triangles:
            mn=me.materials[t.material_index].name if len(me.materials)>t.material_index else 'Building_Concrete'
            if mn!=last:f.write('usemtl '+mn+'\n');last=mn
            f.write('f '+' '.join(f'{vi+me.loops[l].vertex_index}/{ti+l}/{ni+l}' for l in t.loops)+'\n')
        vi+=len(me.vertices);ti+=len(me.loops);ni+=len(me.loops);eo.to_mesh_clear()
with (OUT/'export/RealismYard_v1.mtl').open('w') as f:
    for name,r in REG.items():
        f.write(f'newmtl {name}\nKd '+ ' '.join(str(c) for c in r['baseColor'][:3])+f'\nNs {max(1,(1-r["roughness"])*80):.3f}\n')
        if 'BaseColor' in r['maps']:f.write('map_Kd '+os.path.relpath(ROOT/r['maps']['BaseColor'],OUT/'export')+'\n')

for o in scene.objects:
    if o.get('lod_hidden'):o.hide_render=True;o.hide_set(True)
scene.camera=cam
scene.render.filepath=str(OUT/'previews/yard-eye-level.png');bpy.ops.render.render(write_still=True)
scene.camera=bpy.data.objects['Camera_FP_Workshop'];scene.render.filepath=str(OUT/'previews/workshop-eye-level.png');bpy.ops.render.render(write_still=True)
scene.camera=bpy.data.objects['Camera_Overview'];scene.render.resolution_x=1280;scene.render.resolution_y=900;scene.render.filepath=str(OUT/'previews/yard-overview.png');bpy.ops.render.render(write_still=True)
scene.camera=cam
counts={'renderObjects':len(renderobs),'allMeshesIncludingLOD1':sum(o.type=='MESH' for o in exportobs),'axisMarkerEmpties':3,'materials':len(REG),'renderTriangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in renderobs),'colliderProposals':len(COLL),'treeLODGroups':len(MODELS),'previewEngine':'Blender Cycles CPU 24 samples, two threads, AgX','UnityVerified':False}
write_json(OUT/'evidence/BUILD_COUNTS.json',counts)
print('YARD_DONE',json.dumps(counts))
