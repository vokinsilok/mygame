"""Производная FPv2: геометрия, UV, физически привязанная фактура; не QA.
Frozen first-person v1 только читается. Blender4.5 -b -t2 --disable-autoexec.
"""
import bpy, math, json, struct, zlib, binascii
import numpy as np
from pathlib import Path
from mathutils import Vector

OUT=Path(__file__).resolve().parent.parent
V1=OUT.parent/'first-person';REPO=OUT.parents[3]
N=2048
def B(v):return Vector((v[0],v[2],v[1]))
def U(v):return Vector((v[0],v[2],v[1]))
def js(p,d):p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
def png(path,a):
    a=np.ascontiguousarray(np.clip(a,0,255).astype('uint8'));h,w,c=a.shape
    raw=b''.join(b'\0'+a[y].tobytes() for y in range(h))
    def chunk(t,b):return struct.pack('>I',len(b))+t+b+struct.pack('>I',binascii.crc32(t+b)&0xffffffff)
    path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('>IIBBBBB',w,h,8,6 if c==4 else 2,0,0,0))+chunk(b'IDAT',zlib.compress(raw,7))+chunk(b'IEND',b''))
def linear_to_srgb(x):return np.where(x<=.0031308,x*12.92,1.055*np.maximum(x,0)**(1/2.4)-.055)
bpy.ops.wm.open_mainfile(filepath=str(V1/'source/realism-fp-v1.blend'),use_scripts=False)
scene=bpy.context.scene;root=bpy.data.objects['WeaponRoot'];rig=bpy.data.objects['FP_ArmsRig']
armobs=[bpy.data.objects[n] for n in ['FP_R_Sleeve_Glove_LOD0','FP_L_Sleeve_Glove_LOD0']]
old_mats=json.loads((V1/'MATERIALS.json').read_text())['materials']
before={'root_matrix':[list(r) for r in root.matrix_world],'arm_vertices':{o.name:len(o.data.vertices) for o in armobs},'rig_bones':len(rig.data.bones),'sockets':{o.name:[list(r) for r in o.matrix_world] for o in bpy.data.objects if o.type=='EMPTY'}}

def mesh(name,verts,faces,mat):
    me=bpy.data.meshes.new(name);me.from_pydata([B(v) for v in verts],[],[tuple(reversed(f)) for f in faces]);me.update()
    ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob);ob.parent=root;me.materials.append(mat);return ob
def apply(ob,mod):
    bpy.context.view_layer.objects.active=ob;bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.ops.object.modifier_apply(modifier=mod.name)
def bevel(ob,w=.0012):
    mo=ob.modifiers.new('Physical edge radius','BEVEL');mo.width=w;mo.segments=4;mo.affect='EDGES';mo.harden_normals=True;apply(ob,mo)
def pocket(ob,center,dims):
    bpy.ops.mesh.primitive_cube_add(size=1,location=(0,0,0));cut=bpy.context.object;cut.name='TemporaryPocketTool';cut.parent=root;cut.location=B(center);cut.scale=B(dims)
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    bevel(cut,.0014);mo=ob.modifiers.new('Machined ejection pocket','BOOLEAN');mo.operation='DIFFERENCE';mo.solver='EXACT';mo.object=cut;apply(ob,mo);bpy.data.objects.remove(cut,do_unlink=True)
def tube(name,pts,r,ma):
    pts=list(map(Vector,pts));vv=[];nn=8
    for j,p in enumerate(pts):
        tang=(pts[min(j+1,len(pts)-1)]-pts[max(0,j-1)]).normalized();a=tang.cross(Vector((1,0,0))).normalized();b=tang.cross(a).normalized()
        vv.extend([p+r*(a*math.cos(i*2*math.pi/nn)+b*math.sin(i*2*math.pi/nn)) for i in range(nn)])
    ff=[(j*nn+i,j*nn+(i+1)%nn,(j+1)*nn+(i+1)%nn,(j+1)*nn+i) for j in range(len(pts)-1) for i in range(nn)]
    ff.extend([tuple(reversed(range(nn))),tuple(range((len(pts)-1)*nn,len(pts)*nn))]);return mesh(name,vv,ff,ma)

# Replace only original receiver source geometry. Rig/pose/socket transforms untouched.
old=bpy.data.objects['UpperReceiver'];anod=old.data.materials[0];bpy.data.objects.remove(old,do_unlink=True)
profile=[(-.024,-.028),(.024,-.028),(.0305,-.014),(.0305,.021),(.023,.039),(-.023,.039),(-.0305,.021),(-.0305,-.014)]
sections=[(.100,.94),(.135,1),(.418,1),(.468,.90)]
vv=[(x*scale,y,z) for z,scale in sections for x,y in profile];ff=[tuple(reversed(range(8))),tuple(range(24,32))]
ff.extend([(j*8+i,j*8+(i+1)%8,(j+1)*8+(i+1)%8,(j+1)*8+i) for j in range(3) for i in range(8)])
receiver=mesh('UpperReceiver',vv,ff,anod);pocket(receiver,(.030,.001,.315),(.018,.024,.089));bevel(receiver,.0012)
for ob in [o for o in bpy.data.objects if o.name=='Bolt' or o.name.startswith('Bolt_Groove')]:ob.location.x-=.007
bpy.data.objects['EjectionPortShadow'].location.x-=.010
poly=bpy.data.materials['FP_OlivePolymer']
tube('GripMouldPartingSeam',[(0,-.078,.137),(0,-.117,.130),(0,-.160,.121),(0,-.210,.111)],.00025,poly)
tube('StockMouldPartingSeam',[(0,.037,-.181),(0,.031,-.160),(0,.031,-.080),(0,.023,.019)],.00022,poly)

gun=[o for o in bpy.data.objects if o.type=='MESH' and o not in armobs]
for ob in gun:
    if ob.name.endswith('Engraving'):continue
    # Continuous radii; angle breaks protect geometric profiles, area weighting keeps planes flat.
    for p in ob.data.polygons:p.use_smooth=True
    ob.data.set_sharp_from_angle(angle=math.radians(42))
    mo=ob.modifiers.new('Production weighted corner normals','WEIGHTED_NORMAL');mo.keep_sharp=True;mo.weight=100;mo.mode='FACE_AREA';apply(ob,mo)

MAT_IDS={'FP_AnodizedGraphite':1,'FP_PhosphateSteel':2,'FP_MachinedSteel':3,'FP_OlivePolymer':4,'FP_Rubber':5}
metal=[o for o in gun if o.data.materials and o.data.materials[0].name in ['FP_AnodizedGraphite','FP_PhosphateSteel','FP_MachinedSteel']]
polyobs=[o for o in gun if o.data.materials and o.data.materials[0].name in ['FP_OlivePolymer','FP_Rubber']]

def uv_pack(obs):
    bpy.ops.object.select_all(action='DESELECT')
    for ob in obs:ob.select_set(True)
    bpy.context.view_layer.objects.active=obs[0];bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(62),island_margin=.0035)
    bpy.ops.uv.select_all(action='SELECT');bpy.ops.uv.average_islands_scale();bpy.ops.uv.pack_islands(rotate=True,margin=.004,scale=True)
    bpy.ops.object.mode_set(mode='OBJECT')
def areas(obs):
    sa=0;ua=0
    for ob in obs:
        me=ob.data;me.calc_loop_triangles();uv=me.uv_layers.active
        for t in me.loop_triangles:
            ps=[me.vertices[i].co for i in t.vertices];vs=[uv.data[i].uv for i in t.loops]
            sa+=(ps[1]-ps[0]).cross(ps[2]-ps[0]).length/2
            a=vs[1]-vs[0];b=vs[2]-vs[0];ua+=abs(a.x*b.y-a.y*b.x)/2
    return sa,ua,N*math.sqrt(ua/sa)
uv_pack(metal);uv_pack(polyobs);densities={'coat-metal':areas(metal),'polymer-rubber':areas(polyobs)}
target=min(d[2] for d in densities.values())
for name,obs in [('coat-metal',metal),('polymer-rubber',polyobs)]:
    factor=target/densities[name][2]
    for ob in obs:
        for v in ob.data.uv_layers.active.data:v.uv=(v.uv-Vector((.5,.5)))*factor+Vector((.5,.5))

def raster(obs):
    pos=np.zeros((N,N,3),np.float32);norm=np.zeros_like(pos);ids=np.zeros((N,N),np.uint8);oid=np.zeros((N,N),np.uint16)
    object_names={};rootinv=root.matrix_world.inverted()
    for oi,ob in enumerate(obs,1):
        object_names[oi]=ob.name;me=ob.data;me.calc_loop_triangles();matrix=rootinv@ob.matrix_world;uv=me.uv_layers.active;mid=MAT_IDS[me.materials[0].name]
        for tri in me.loop_triangles:
            tt=np.array([(uv.data[li].uv.x*N,(1-uv.data[li].uv.y)*N) for li in tri.loops],np.float32)
            lo=np.maximum(np.floor(tt.min(axis=0)).astype(int),0);hi=np.minimum(np.ceil(tt.max(axis=0)).astype(int),N-1)
            if np.any(hi<lo):continue
            xs=np.arange(lo[0],hi[0]+1,dtype=np.float32)+.5;ys=np.arange(lo[1],hi[1]+1,dtype=np.float32)+.5
            xx,yy=np.meshgrid(xs,ys);a,b,c=tt;den=(b[1]-c[1])*(a[0]-c[0])+(c[0]-b[0])*(a[1]-c[1])
            if abs(den)<1e-8:continue
            w0=((b[1]-c[1])*(xx-c[0])+(c[0]-b[0])*(yy-c[1]))/den;w1=((c[1]-a[1])*(xx-c[0])+(a[0]-c[0])*(yy-c[1]))/den;w2=1-w0-w1
            mask=(w0>=-1e-5)&(w1>=-1e-5)&(w2>=-1e-5)
            if not mask.any():continue
            pp=np.array([U(matrix@me.vertices[i].co) for i in tri.vertices],np.float32)
            pps=w0[:,:,None]*pp[0]+w1[:,:,None]*pp[1]+w2[:,:,None]*pp[2]
            n=U(matrix.to_3x3()@tri.normal).normalized()
            sl=(slice(lo[1],hi[1]+1),slice(lo[0],hi[0]+1));pos[sl][mask]=pps[mask];norm[sl][mask]=n;ids[sl][mask]=mid;oid[sl][mask]=oi
    # Four-pixel colour/normal padding carries surface coordinates beyond chart borders.
    for _ in range(5):
        blank=ids==0
        for axis,shift in [(0,1),(0,-1),(1,1),(1,-1)]:
            shifted=np.roll(ids,shift,axis);fill=blank&(shifted>0)
            for ar in [pos,norm,ids,oid]:ar[fill]=np.roll(ar,shift,axis)[fill]
            blank[fill]=False
    return pos,norm,ids,oid,object_names

def bake_atlas(name,obs):
    print('Raster atlas',name,flush=True);P,nrm,ids,oid,names=raster(obs);x=P[:,:,0];y=P[:,:,1];z=P[:,:,2]
    occupied=ids>0;macro=(np.sin(z*23+y*31+x*17)*.50+np.sin(z*61-y*43+x*37)*.28+np.sin(z*137+y*109)*.14)
    fine=np.sin(y*7600+np.sin(z*79)*.45)*.55+np.sin(y*13100+z*270)*.25
    color=np.ones((N,N,3),np.float32)*.025;rough=np.ones((N,N),np.float32)*.6;metallic=np.zeros((N,N),np.float32);height=np.zeros_like(rough)
    parameters={1:((.034,.042,.036),.50,0),2:((.020,.023,.024),.56,0),3:((.48,.50,.51),.32,.96),4:((.085,.104,.064),.63,0),5:((.012,.014,.012),.82,0)}
    for mid,(col,r,m) in parameters.items():
        q=ids==mid;color[q]=np.array(col)*(1+macro[q,None]*.06);rough[q]=r+macro[q]*.035;metallic[q]=m
        height[q]=(fine[q]*(.0000016 if mid in [1,2,3] else .000003))
    # Deliberately sparse contact marks. Periodic sinusoidal "edge wear" produced
    # visible polka dots on flat coated faces and has been removed after review.
    nx=np.abs(nrm[:,:,0]);wear=np.zeros_like(rough)
    # Fine directional handling scuffs on receiver sides; no universal bright rim.
    recv=np.zeros_like(occupied)
    for oi,n in names.items():
        if n in ['UpperReceiver','LowerReceiver']:recv|=oid==oi
    side=nx>.96
    for cz,cy,length,slope in [(.175,-.003,.026,.12),(.192,-.005,.018,-.18),(.372,.007,.021,.10),(.389,.010,.013,-.11)]:
        dist=np.abs(y-(cy+slope*(z-cz)));scratch=np.clip(1-dist/.00030,0,1)*np.clip(1-np.abs(z-cz)/length,0,1)
        wear=np.maximum(wear,scratch*.24*recv*side)
    # Two restrained chips beside the real charging/ejection contact on the right.
    for cz,cy,rz,ry in [(.358,.012,.0028,.0007),(.272,-.010,.0017,.0006)]:
        chip=np.clip(1-((z-cz)/rz)**2-((y-cy)/ry)**2,0,1)
        wear=np.maximum(wear,chip*.56*recv*(x>.023))
    exposed=np.array((.34,.36,.37),np.float32)
    color=color*(1-wear[:,:,None])+exposed*wear[:,:,None];metallic=metallic*(1-wear)+.96*wear;rough=rough*(1-wear)+.35*wear
    # Handling oil is broad/translucent, limited to the controls and charging area.
    oil=(np.exp(-((z-.142)/.045)**2-((y+.040)/.033)**2)+.55*np.exp(-((z-.10)/.025)**2-((y-.005)/.035)**2))*recv
    rough-=.075*oil;color*=1-.09*oil[:,:,None]
    # Machined uncoated steel keeps directional finishing, no random salt texture.
    mach=ids==3;rough[mach]+=fine[mach]*.022;height[mach]+=fine[mach]*.000002
    # Moulded polymer: restrained rounded stipple inside the actual grip panel.
    panel=np.zeros_like(rough)
    for oi,n in names.items():
        if n=='PistolGrip':panel=(oid==oi)*np.clip((nx-.55)*4,0,1)*np.clip((-y-.096)/.006,0,1)*np.clip((y+.204)/.006,0,1)
    row=np.floor(y/.0018);du=(z/.0018+(row%2)*.5)%1-.5;dv=(y/.0018)%1-.5;r2=(du*du+dv*dv)/(.36*.36)
    pebble=np.clip(1-r2,0,1)**2;height+=panel*pebble*.000065;rough+=panel*.035
    # Cheek weld becomes smooth at touch; remaining stock remains injection moulded.
    for oi,n in names.items():
        if n=='CheekWeld':q=oid==oi;rough[q]-=.09;color[q]*=.94
        if n=='Magazine':q=oid==oi;height[q]+=.000005*np.sin(y[q]*8500+z[q]*22)
    rough=np.clip(rough,.18,.94);metallic=np.clip(metallic,0,1)
    gx=np.gradient(height,axis=1)*target;gy=np.gradient(height,axis=0)*target
    nxmap=-gx;nymap=gy;inv=1/np.sqrt(1+nxmap*nxmap+nymap*nymap)
    normal=np.stack((nxmap*inv,nymap*inv,inv),axis=2)*.5+.5
    albedo=np.concatenate((linear_to_srgb(np.clip(color,0,1)),np.ones((N,N,1),np.float32)),axis=2)
    ms=np.stack((metallic,np.zeros_like(metallic),np.zeros_like(metallic),1-rough),axis=2)
    normrgba=np.concatenate((normal,np.ones((N,N,1),np.float32)),axis=2)
    png(OUT/'textures'/(name+'_BaseColor.png'),np.rint(albedo*255));png(OUT/'textures'/(name+'_Normal.png'),np.rint(normrgba*255));png(OUT/'textures'/(name+'_MetallicSmoothness.png'),np.rint(ms*255))
    stats={'size':[N,N],'density_px_m':target,'objects':len(obs),'occupied_fraction':float(occupied.mean()),'mean_metal':float(metallic[occupied].mean()),'roughness_range':[float(rough[occupied].min()),float(rough[occupied].max())],'mean_base_srgb8':np.mean(np.rint(albedo[:,:,:3][occupied]*255),axis=0).tolist(),'wear_texel_fraction':float((wear[occupied]>.1).mean())}
    print('Atlas complete',name,stats,flush=True);return stats
atlas_stats={}
for name,obs in [('FPv2_CoatMetal',metal),('FPv2_PolymerRubber',polyobs)]:atlas_stats[name]=bake_atlas(name,obs)

def make_material(ma,atlas):
    ma.use_nodes=True;ns=ma.node_tree.nodes;ns.clear();lk=ma.node_tree.links;sh=ns.new('ShaderNodeBsdfPrincipled');out=ns.new('ShaderNodeOutputMaterial');lk.new(sh.outputs[0],out.inputs['Surface'])
    for role,cs in [('BaseColor','sRGB'),('Normal','Non-Color'),('MetallicSmoothness','Non-Color')]:
        im=bpy.data.images.load(str(OUT/'textures'/(atlas+'_'+role+'.png')),check_existing=True);im.colorspace_settings.name=cs;tx=ns.new('ShaderNodeTexImage');tx.image=im;tx.extension='REPEAT'
        if role=='BaseColor':lk.new(tx.outputs['Color'],sh.inputs['Base Color'])
        elif role=='Normal':
            nm=ns.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=1;lk.new(tx.outputs[0],nm.inputs['Color']);lk.new(nm.outputs[0],sh.inputs['Normal'])
        else:
            sep=ns.new('ShaderNodeSeparateColor');lk.new(tx.outputs[0],sep.inputs[0]);lk.new(sep.outputs['Red'],sh.inputs['Metallic']);inv=ns.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;lk.new(tx.outputs['Alpha'],inv.inputs[1]);lk.new(inv.outputs[0],sh.inputs['Roughness'])
materials=[]
neutral_ao=OUT/'textures/FPv2_NeutralAO.png'
png(neutral_ao,np.full((4,4,4),255,np.uint8))
for entry in old_mats:
    name=entry['materialName'];entry=dict(entry)
    if name in MAT_IDS:
        atlas='FPv2_PolymerRubber' if MAT_IDS[name]>=4 else 'FPv2_CoatMetal';make_material(bpy.data.materials[name],atlas)
        entry.update(baseColor=[1,1,1,1],metallic=1,roughness=.5,normalStrength=1,maps={r:str((OUT/'textures'/(atlas+'_'+r+'.png')).relative_to(REPO)) for r in ['BaseColor','Normal','MetallicSmoothness']},sourceMaps={'atlas':atlas,'provenance':'Original prepare_v2.py, position-dependent coating/finish/contact masks; no external maps'},mapColorSpaces={'BaseColor':'sRGB, explicit linear→sRGB encoding','Normal':'linear tangent +Y','MetallicSmoothness':'linear Rmetal/A1-roughness'})
    elif name.startswith('MI_'):
        oldms=REPO/entry['maps']['MetallicSmoothness'];unique='FPv2_Fabric' if name in ['MI_tor_ban_01_a_01','MI_thr_01_a'] else 'FPv2_LeatherSkin' if 'han_' in name else 'FPv2_Gloves'
        outms=OUT/'textures'/(unique+'_MetallicSmoothness.png')
        if not outms.exists():
            im=bpy.data.images.load(str(oldms),check_existing=True);im.colorspace_settings.name='Non-Color';w,h=im.size;data=np.empty(w*h*4,np.float32);im.pixels.foreach_get(data);data=data.reshape(h,w,4);data[:,:,:3]=0
            # Blender image pixel rows start at bottom; PNG rows start at top.
            png(outms,np.rint(data[::-1]*255))
        entry['maps']=dict(entry['maps']);entry['maps']['MetallicSmoothness']=str(outms.relative_to(REPO));entry['metallic']=0;entry['channelProvenance']={'source':str(oldms.relative_to(REPO)),'output':'R/G/B=0 (fabric/leather/skin dielectric), A preserved exactly from v1; UV/color/normal unchanged'}
        ma=bpy.data.materials[name];sh=ma.node_tree.nodes.get('Principled BSDF')
        if sh:
            for link in list(sh.inputs['Metallic'].links):ma.node_tree.links.remove(link)
            sh.inputs['Metallic'].default_value=0
    # Runtime contract stays compact; detailed original provenance remains in v1.
    compact={k:entry[k] for k in ['materialName','baseColor','roughness','metallic','normalStrength','alphaMode','maps']}
    compact['maps']=dict(compact['maps'])
    if compact['maps']:compact['maps']['AO']=str(neutral_ao.relative_to(REPO))
    if 'emissionColor' in entry:compact['emissionColor']=entry['emissionColor']
    materials.append(compact)
js(OUT/'MATERIALS.json',{'schemaVersion':1,'pathBase':'repo-root','materials':materials,'wrapMode':'Repeat','sourceContract':'HANDOFF.md','notes':['v1 arm BaseColor/Normal maps referenced directly; not copied.','v2 gun UV charts share measured texel density across two 2K atlases.','MetallicSmoothness linear: Rmetal/A1-roughness. Coating dielectric; local exposed steel encoded in atlas.']})
camera_contract=json.loads((V1/'CAMERA_AND_SOCKETS.json').read_text())
camera_contract['version']='realism-fp-v2'
camera_contract['placement_note']='FBX axis conversion -Z forward/Y up. A single import wrapper stays at camera origin with scale1. FP_ArmsRig vertices are already camera-relative; WeaponRoot inside FBX already has (.19,-.17,.36). Do not apply this offset twice. Native Unity orientation/skinning verification is pending.'
camera_contract['geometry_note']='v2 receiver profile/ejection pocket/bevel normals revised; v1 rig, arm UV, bind hold and socket/pivot transforms preserved. Bounds remain conservative inherited v1 bounds.'
js(OUT/'CAMERA_AND_SOCKETS.json',camera_contract)
js(OUT/'POSES.json',json.loads((V1/'POSES.json').read_text()))

# No source path/bone/pose/root/socket change; remove unused v1 weapon image data.
used_images={n.image for ma in bpy.data.materials if ma.use_nodes for n in ma.node_tree.nodes if n.type=='TEX_IMAGE' and n.image}
for im in list(bpy.data.images):
    if im not in used_images and im.users==0:bpy.data.images.remove(im)
scene.render.engine='CYCLES';scene.cycles.samples=48;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2
scene.render.resolution_x=1600;scene.render.resolution_y=1000;scene.render.resolution_percentage=100;scene.view_settings.view_transform='AgX'
def cam(name,p,target,lens):
    d=bpy.data.cameras.new(name);ob=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(ob);ob.location=B(p);ob.rotation_euler=(B(target)-ob.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.01;scene.camera=ob;return ob
close=cam('V2_ProductionCloseup',(-.58,.10,.17),(.18,-.23,.64),48)
scene.render.filepath=str(OUT/'preview/v2-production-closeup.png')
bpy.ops.file.make_paths_relative();bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/realism-fp-v2.blend'))
bpy.ops.render.render(write_still=True)
scene.camera=bpy.data.objects['FP_Camera'];scene.render.filepath=str(OUT/'preview/v2-fp-hold.png');bpy.ops.render.render(write_still=True)
after={'root_matrix':[list(r) for r in root.matrix_world],'arm_vertices':{o.name:len(o.data.vertices) for o in armobs},'rig_bones':len(rig.data.bones),'sockets':{o.name:[list(r) for r in o.matrix_world] for o in bpy.data.objects if o.type=='EMPTY'}}
js(OUT/'source/production-report.json',{'status':'geometry/maps prepared; preview pending actual visual inspection; FBX deliberately not exported yet','source':'../first-person/source/realism-fp-v1.blend','preserved_contract_equal':before==after,'preserved_contract_before':before,'atlas_pack_initial_density':densities,'shared_density_px_m':target,'atlases':atlas_stats,'weapon_meshes':len(gun),'weapon_triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in gun),'arm_metallic_correction':'R0, original A/UV/colors/normals retained','render':'Cycles48 CPU2threads 1600x1000'})
print('V2_PREVIEW_READY',flush=True)
