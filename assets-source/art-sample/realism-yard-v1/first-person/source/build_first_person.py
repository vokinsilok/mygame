"""Авторский source-only first-person набор. Вход owner-kolya immutable.
Blender 4.5, -b --disable-autoexec -t 2. Все размерные аргументы — Unity XYZ, метры.
"""
import bpy, bmesh, math, json, shutil
import numpy as np
from mathutils import Vector, Matrix, Quaternion
from pathlib import Path

OUT=Path(__file__).resolve().parent.parent
OWNER=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
G=Vector((.19,-.17,.36))
def B(v): return Vector((v[0],v[2],v[1]))
def U(v): return Vector((v[0],v[2],v[1]))
def J(path,data): path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
bpy.ops.wm.open_mainfile(filepath=str(OWNER/'source/VaranBan_KolyaGastroler/KolaGastroler.blend'),use_scripts=False)
src_rig=next(o for o in bpy.data.objects if o.type=='ARMATURE')
src_mesh=next(o for o in bpy.data.objects if o.type=='MESH')
src_bones={b.name:{'h':b.head_local.copy()*.01,'t':b.tail_local.copy()*.01,'parent':b.parent.name if b.parent else None} for b in src_rig.data.bones}
groups={v.index:v.name for v in src_mesh.vertex_groups}
src_materials=list(src_mesh.data.materials)
binding=json.loads((OWNER/'MATERIAL_BINDING.json').read_text())
materials_meta=[]
bindings=binding.get('materials',binding.get('bindings',[]))
for item in bindings:
    name=item.get('material'); mat=bpy.data.materials.get(name)
    if not mat: continue
    nodes=mat.node_tree.nodes; nodes.clear(); links=mat.node_tree.links
    sh=nodes.new('ShaderNodeBsdfPrincipled'); out=nodes.new('ShaderNodeOutputMaterial'); links.new(sh.outputs['BSDF'],out.inputs['Surface'])
    desc={'name':name,'source':'owner-kolya-v1, права владельца подтверждены 23.10.2026','maps':{}}
    for role in ['base_color','normal','packed']:
        info=item.get(role)
        if not info: continue
        orig=OWNER/info['file']; dest=OUT/'textures'/orig.name
        shutil.copy2(orig,dest)
        im=bpy.data.images.load(str(dest),check_existing=True); im.colorspace_settings.name='sRGB' if role=='base_color' else 'Non-Color'
        tex=nodes.new('ShaderNodeTexImage'); tex.image=im; tex.extension='REPEAT'; tex.label=role
        if role=='base_color': links.new(tex.outputs['Color'],sh.inputs['Base Color'])
        elif role=='normal':
            nm=nodes.new('ShaderNodeNormalMap'); links.new(tex.outputs['Color'],nm.inputs['Color']); links.new(nm.outputs['Normal'],sh.inputs['Normal'])
        else:
            sep=nodes.new('ShaderNodeSeparateColor'); links.new(tex.outputs['Color'],sep.inputs['Color'])
            output={'R':'Red','G':'Green','B':'Blue'}
            links.new(sep.outputs[output[item['roughness_channel']]],sh.inputs['Roughness']); links.new(sep.outputs[output[item['metallic_channel']]],sh.inputs['Metallic'])
        desc['maps'][role]={'path':'textures/'+dest.name,'absolute_path':str(dest),'source_relative_path':str(orig.relative_to(OWNER)),'source_absolute_path':str(orig),'colorspace':'sRGB' if role=='base_color' else 'linear','channels':('RGB color, alpha unused' if role=='base_color' else 'RGB tangent normal, +Y source graph' if role=='normal' else 'R roughness, G metallic, B/A unknown unused; AO=1')}
    materials_meta.append(desc)

def basis_from(f,s):
    f=f.normalized(); s=(s-f*s.dot(f)).normalized(); n=f.cross(s).normalized()
    return Matrix((f,s,n)).transposed(),f,s,n

arm_objects=[]; transform_records={}; bones_to_make={}
for side in ['r','l']:
    prefix='jnt_'+side+'_'; W=src_bones[prefix+'hand']['h']; E=src_bones[prefix+'fore_arm']['h']
    sf=src_bones[prefix+'hand_middle_01']['h']-W; ss=src_bones[prefix+'hand_thumb_01']['h']-W
    source_basis,sf,ss,sn=basis_from(sf,ss)
    if side=='r':
        TW=Vector((.229,-.228,.42)); TE=Vector((.42,-.48,.14))
        target_basis,tf,ts,tn=basis_from(Vector((0,-.95,.31)),Vector((0,.31,.95)))
    else:
        TW=Vector((.150,-.270,.855)); TE=Vector((-.23,-.44,.36))
        target_basis,tf,ts,tn=basis_from(Vector((.94,.03,.34)),Vector((.34,.10,-.94)))
    RH=target_basis@source_basis.transposed()
    # Forearm twist: anatomical wrist direction plus hand transverse basis.
    src_fb,_,_,_=basis_from(W-E,ss)
    dst_fb,_,_,_=basis_from(TW-TE,ts)
    RF=dst_fb@src_fb.transposed()
    mappings={}
    for name,data in src_bones.items():
        if not name.startswith(prefix): continue
        if 'hand' not in name: mappings[name]=(RF,data['h'],TE+RF@(data['h']-E))
    mappings[prefix+'hand']=(RH,W,TW)
    # Each joint actually bends source anatomy before it becomes the rest grip.
    for finger in ['index','middle','ring','pinky','thumb']:
        meta=prefix+'hand_'+finger+'_meta'
        if meta in src_bones:
            h=src_bones[meta]['h']; mappings[meta]=(RH,h,TW+RH@(h-W))
        names=[prefix+'hand_'+finger+'_'+str(i).zfill(2) for i in [1,2,3]]
        names=[n for n in names if n in src_bones]
        Rprev=RH; Hprev=W; Tprev=TW
        for i,name in enumerate(names):
            h=src_bones[name]['h']; th=Tprev+Rprev@(h-Hprev)
            angles=([-38,-65,-42] if side=='r' else [-34,-60,-35])
            if finger=='index' and side=='r': angles=[-15,-34,-20]
            if finger=='thumb': angles=([25,-30,-20] if side=='r' else [-12,-30,-24])
            axis=ss if finger!='thumb' else sn
            Rnew=Rprev@Quaternion(axis,math.radians(angles[i])).to_matrix()
            if i==0 and side=='r' and finger=='index':
                th+=Vector((0,.018,0))
                src_dir=src_bones[names[1]]['h']-h
                Rnew=(RH@src_dir).rotation_difference(Vector((-.12,-.20,.97)).normalized()).to_matrix()@RH
            if i==0 and finger=='thumb':
                src_dir=src_bones[names[1]]['h']-h
                wanted=Vector((-.92,-.18,-.34)) if side=='r' else Vector((.15,.92,-.36))
                Rnew=(RH@src_dir).rotation_difference(wanted.normalized()).to_matrix()@RH
            mappings[name]=(Rnew,h,th); Rprev=Rnew;Hprev=h;Tprev=th
    selected=[]; remap={}; coords=[]; weights=[]
    for v in src_mesh.data.vertices:
        arm_weight=sum(g.weight for g in v.groups if groups[g.group].startswith(prefix) and ('fore_arm' in groups[g.group] or 'hand' in groups[g.group]))
        if arm_weight<.38: continue
        old=v.co*.01; new=Vector(); ws=[]
        for g in v.groups:
            name=groups[g.group]
            if not name.startswith(prefix): continue
            if name not in mappings: mappings[name]=(RF,src_bones.get(name,{'h':E})['h'],TE+RF@(src_bones.get(name,{'h':E})['h']-E))
            R,h,t=mappings[name]; new+=g.weight*(t+R@(old-h));ws.append((name,g.weight))
        total=sum(w for _,w in ws)
        if total==0:continue
        remap[v.index]=len(coords);coords.append(B(new/total)); weights.append([(n,w/total) for n,w in ws])
    faces=[]; mats=[]; oldloops=[]
    for p in src_mesh.data.polygons:
        if all(v in remap for v in p.vertices):
            faces.append([remap[v] for v in reversed(p.vertices)]);mats.append(p.material_index);oldloops.append(list(reversed(p.loop_indices)))
    me=bpy.data.meshes.new('OwnerKolya_'+side+'_FP_Derivative');me.from_pydata(coords,[],faces);me.update()
    ob=bpy.data.objects.new('FP_'+side.upper()+'_Sleeve_Glove_LOD0',me);bpy.context.collection.objects.link(ob)
    for mat in src_materials:me.materials.append(mat)
    uv=me.uv_layers.new(name='UVMap')
    for p,mi,loops in zip(me.polygons,mats,oldloops):
        p.material_index=mi;p.use_smooth=True
        for li,oldli in zip(p.loop_indices,loops):uv.data[li].uv=src_mesh.data.uv_layers.active.data[oldli].uv
    for name in sorted({n for ww in weights for n,w in ww}):ob.vertex_groups.new(name=name)
    for i,ww in enumerate(weights):
        for name,w in ww:ob.vertex_groups[name].add([i],w,'REPLACE')
    for name,(R,h,t) in mappings.items():
        if name in ob.vertex_groups:
            dat=src_bones[name];tail=t+R@(dat['t']-dat['h'])
            bones_to_make[name]={'head':B(t),'tail':B(tail),'parent':dat['parent']}
    arm_objects.append(ob)
    transform_records[side]={'wrist_unity':list(TW),'elbow_unity':list(TE),'source_uv_preserved':True,'source_weight_limit':8,'pose':'Baked articulated source finger joints into holding rest pose; rig retained with same influences'}

# Original objects removed only from this derived in-memory scene.
for ob in list(bpy.data.objects):
    if ob not in arm_objects:bpy.data.objects.remove(ob,do_unlink=True)
rigdata=bpy.data.armatures.new('FP_Anatomical_Hold_Rig');rig=bpy.data.objects.new('FP_ArmsRig',rigdata);bpy.context.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig;rig.select_set(True);bpy.ops.object.mode_set(mode='EDIT')
rootbone=rigdata.edit_bones.new('FP_Root');rootbone.head=(0,0,0);rootbone.tail=(0,0,.05)
for name,d in bones_to_make.items():
    eb=rigdata.edit_bones.new(name);eb.head=d['head'];eb.tail=d['tail']
    if (eb.tail-eb.head).length<.001:eb.tail=eb.head+Vector((0,0,.01))
for name,d in bones_to_make.items():rigdata.edit_bones[name].parent=rigdata.edit_bones.get(d['parent']) or rootbone
bpy.ops.object.mode_set(mode='OBJECT');rig.select_set(False)
for ob in arm_objects:
    ob.parent=rig;mod=ob.modifiers.new('Articulated anatomical rig','ARMATURE');mod.object=rig
    bpy.context.view_layer.objects.active=ob;bpy.ops.object.material_slot_remove_unused()
used_source_materials={ob.data.materials[p.material_index].name for ob in arm_objects for p in ob.data.polygons}
materials_meta=[m for m in materials_meta if m['name'] in used_source_materials]
used_maps={Path(d['absolute_path']).name for m in materials_meta for d in m['maps'].values()}
for png in (OUT/'textures').glob('T_*.png'):
    if png.name not in used_maps:png.unlink()
for ma in list(bpy.data.materials):
    if ma.name not in used_source_materials:bpy.data.materials.remove(ma)
for im in list(bpy.data.images):
    if im.users==0:bpy.data.images.remove(im)
rig['source']='owner-kolya-v1 derivative; no original actions supplied'
rig['pose_type']='joint-deformed source mesh, baked rest hold; original UV and weights'

# Editable gun materials, all authored here; no external weapon mesh or texture.
def image_save(name,array,colorspace):
    h,w=array.shape[:2];im=bpy.data.images.new(name,width=w,height=h,alpha=True)
    im.colorspace_settings.name=colorspace;im.pixels.foreach_set(array.astype(np.float32).ravel());im.filepath_raw=str(OUT/'textures'/name);im.file_format='PNG';im.save();return im
rng=np.random.default_rng(30102026)
def gunmat(name,color,rough,metal):
    n=512;yy,xx=np.mgrid[:n,:n];fine=rng.normal(0,1,(n,n));grain=np.sin(xx*.11+np.sin(yy*.026)*1.8)*.5
    noise=fine*.35+grain*.65; variation=1+noise*.038
    rgba=np.ones((n,n,4));rgba[:,:,:3]=np.clip(np.asarray(color)[None,None,:]*variation[:,:,None],0,1)
    orm=np.ones((n,n,4));orm[:,:,1]=np.clip(rough+noise*.022,.06,1);orm[:,:,2]=metal
    normal=np.ones((n,n,4));normal[:,:,0]=.5+fine*.009;normal[:,:,1]=.5+np.roll(fine,1,0)*.009;normal[:,:,2]=1
    maps={'basecolor':image_save(name+'_basecolor.png',rgba,'sRGB'),'orm':image_save(name+'_orm.png',orm,'Non-Color'),'normal':image_save(name+'_normal.png',normal,'Non-Color')}
    ma=bpy.data.materials.new(name);ma.use_nodes=True;nodes=ma.node_tree.nodes;nodes.clear();lk=ma.node_tree.links
    sh=nodes.new('ShaderNodeBsdfPrincipled');out=nodes.new('ShaderNodeOutputMaterial');lk.new(sh.outputs[0],out.inputs['Surface'])
    for role,im in maps.items():
        tx=nodes.new('ShaderNodeTexImage');tx.image=im;tx.extension='REPEAT'
        if role=='basecolor':lk.new(tx.outputs['Color'],sh.inputs['Base Color'])
        elif role=='orm':
            sep=nodes.new('ShaderNodeSeparateColor');lk.new(tx.outputs['Color'],sep.inputs[0]);lk.new(sep.outputs['Green'],sh.inputs['Roughness']);lk.new(sep.outputs['Blue'],sh.inputs['Metallic'])
        else:
            nm=nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.28;lk.new(tx.outputs['Color'],nm.inputs['Color']);lk.new(nm.outputs[0],sh.inputs['Normal'])
    materials_meta.append({'name':name,'source':'Original algorithm build_first_person.py / deterministic seed30102026','maps':{role:{'path':'textures/'+im.name,'absolute_path':str(OUT/'textures'/im.name),'colorspace':'sRGB' if role=='basecolor' else 'linear','channels':'RGB color, alpha1' if role=='basecolor' else 'R AO=1, G roughness, B metallic, A1' if role=='orm' else 'RGB tangent +Y normal, A1; normal strength .28'} for role,im in maps.items()}})
    return ma
anod=gunmat('FP_AnodizedGraphite',(.078,.091,.085),.39,.82)
steel=gunmat('FP_PhosphateSteel',(.045,.050,.052),.44,.92)
poly=gunmat('FP_OlivePolymer',(.105,.119,.085),.61,.02)
rubber=gunmat('FP_Rubber',(.025,.029,.028),.79,0)
silver=gunmat('FP_MachinedSteel',(.31,.33,.34),.29,.96)
mark=gunmat('FP_Engraving',(.64,.67,.59),.57,.05)
glass=bpy.data.materials.new('FP_OpticGlass');glass.use_nodes=True
gs=glass.node_tree.nodes.get('Principled BSDF');gs.inputs['Base Color'].default_value=(.025,.12,.10,1);gs.inputs['Roughness'].default_value=.08;gs.inputs['Metallic'].default_value=.15;gs.inputs['Transmission Weight'].default_value=.88;gs.inputs['IOR'].default_value=1.45
dot=bpy.data.materials.new('FP_Reticle');dot.use_nodes=True;ds=dot.node_tree.nodes.get('Principled BSDF');ds.inputs['Base Color'].default_value=(1,.012,.003,1);ds.inputs['Emission Color'].default_value=(1,.004,.001,1);ds.inputs['Emission Strength'].default_value=5

root=bpy.data.objects.new('WeaponRoot',None);bpy.context.collection.objects.link(root);root.location=B(G)
parts=[]
def finish(name,verts,faces,mat,bevel=0):
    me=bpy.data.meshes.new(name);me.from_pydata([B(v) for v in verts],[],[tuple(reversed(f)) for f in faces]);me.update()
    ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob);ob.parent=root;me.materials.append(mat);parts.append(ob)
    if bevel:
        mod=ob.modifiers.new('Machined edge radii','BEVEL');mod.width=bevel;mod.segments=3
        mod=ob.modifiers.new('Weighted face normals','WEIGHTED_NORMAL');mod.keep_sharp=True;mod.weight=30
    return ob
def box(name,c,d,mat=anod,bevel=.0015):
    x,y,z=c;dx,dy,dz=[n/2 for n in d];v=[(x+a*dx,y+b*dy,z+cc*dz) for a,b,cc in [(-1,-1,-1),(-1,-1,1),(-1,1,-1),(-1,1,1),(1,-1,-1),(1,-1,1),(1,1,-1),(1,1,1)]]
    return finish(name,v,[(0,4,6,2),(1,3,7,5),(0,1,5,4),(2,6,7,3),(0,2,3,1),(4,5,7,6)],mat,bevel)
def profile(name,points,width,mat=anod,bevel=.0015,cx=0):
    n=len(points);verts=[(cx+x,y,z) for x in [-width/2,width/2] for z,y in points];faces=[]
    faces.extend([tuple(reversed(range(n))),tuple(range(n,2*n))]);faces.extend([(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)])
    return finish(name,verts,faces,mat,bevel)
def cyl(name,c,r,length,mat=steel,axis='z',n=32,inner=0):
    dirs={'z':(Vector((1,0,0)),Vector((0,1,0)),Vector((0,0,1))),'x':(Vector((0,1,0)),Vector((0,0,1)),Vector((1,0,0))),'y':(Vector((1,0,0)),Vector((0,0,1)),Vector((0,1,0)))}
    a,b,ax=dirs[axis];cen=Vector(c);verts=[]
    for rad in ([r,inner] if inner else [r]):
        for h in [-length/2,length/2]:
            verts.extend([cen+ax*h+rad*(a*math.cos(i*2*math.pi/n)+b*math.sin(i*2*math.pi/n)) for i in range(n)])
    faces=[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    if inner:
        faces.extend([(2*n+i,3*n+i,3*n+(i+1)%n,2*n+(i+1)%n) for i in range(n)])
        faces.extend([(i,2*n+i,2*n+(i+1)%n,(i+1)%n) for i in range(n)])
        faces.extend([(n+i,n+(i+1)%n,3*n+(i+1)%n,3*n+i) for i in range(n)])
    else:faces.extend([tuple(reversed(range(n))),tuple(range(n,2*n))])
    ob=finish(name,verts,faces,mat,.0006)
    for p in ob.data.polygons:p.use_smooth=len(p.vertices)==4
    return ob
def tube_path(name,pts,r,mat=steel,n=10):
    pts=list(map(Vector,pts));verts=[]
    for j,p in enumerate(pts):
        tangent=(pts[min(j+1,len(pts)-1)]-pts[max(j-1,0)]).normalized();a=tangent.cross(Vector((1,0,0))).normalized();b=tangent.cross(a).normalized()
        if a.length<.1:a=Vector((0,1,0));b=tangent.cross(a)
        verts.extend([p+r*(a*math.cos(i*2*math.pi/n)+b*math.sin(i*2*math.pi/n)) for i in range(n)])
    faces=[(j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i) for j in range(len(pts)-1) for i in range(n)]
    faces.extend([tuple(reversed(range(n))),tuple(range((len(pts)-1)*n,len(pts)*n))]);return finish(name,verts,faces,mat,0)

# UR-26: original fictional, mechanically readable direct-impingement carbine.
profile('UpperReceiver',[(.10,-.028),(.45,-.028),(.468,-.013),(.468,.025),(.444,.039),(.12,.039),(.10,.021)],.061,anod,.0022)
profile('LowerReceiver',[(.095,-.029),(.39,-.029),(.39,-.067),(.34,-.096),(.25,-.099),(.224,-.067),(.148,-.066),(.126,-.089),(.097,-.069)],.052,anod,.0018)
profile('MagazineWell',[(.255,-.069),(.346,-.071),(.345,-.115),(.269,-.119)],.061,anod,.0018)
# Opening framed by actual separate geometry with an exposed moving bolt.
box('EjectionPortShadow',(.031,-.001,.315),(.001,.022,.087),rubber,.0003)
box('Bolt',(.032,.001,.318),(.004,.015,.076),silver,.0008)
for z in [.293,.307,.321,.335]:box('Bolt_Groove_'+str(z),(.034,.001,z),(.001,.011,.0018),steel,.0002)
box('EjectionPortUpperLip',(.034,.015,.315),(.005,.006,.10),anod,.0005)
box('EjectionPortLowerLip',(.034,-.015,.315),(.005,.005,.10),anod,.0005)
cyl('DustCoverHinge',(.035,-.020,.315),.0035,.10,steel,n=16)
cover=box('DustCoverOpen',(.044,-.028,.315),(.028,.003,.094),anod,.0009)
box('ChargingHandle',(.0,.016,.086),(.090,.009,.018),steel,.0018)
box('ChargingLatch',(-.047,.011,.084),(.015,.015,.024),steel,.001)
for side in [-1,1]:
    cyl('ReceiverPin_'+str(side),(side*.029,-.043,.177),.0048,.004,steel,'x',n=16)
    cyl('ReceiverPinFront_'+str(side),(side*.028,-.040,.388),.0048,.004,steel,'x',n=16)
    cyl('Selector_'+str(side),(side*.030,-.046,.135),.008,.006,steel,'x',n=24)
    box('SelectorLever_'+str(side),(side*.034,-.053,.148),(.007,.008,.027),steel,.0015)
box('MagazineRelease',(.035,-.049,.290),(.011,.012,.027),steel,.001)
box('BoltRelease',(-.033,-.040,.267),(.009,.028,.015),steel,.001)
for i in range(3):box('MagazineReleaseRidge'+str(i),(.041,-.048+i*.003,.290),(.001,.001,.020),silver,.0001)

# Hollow handguard: continuous rails around structural openings, not a solid block.
for side in [-1,1]:
    x=side*.029
    for y in [-.029,.024]:box('HandguardLongeron_'+str((side,y)),(x,y,.566),(.009,.012,.247),anod,.0015)
    for i,z in enumerate([.448,.487,.526,.565,.604,.643,.681]):box('HandguardWeb_'+str((side,i)),(x,-.003,z),(.009,.050,.010),anod,.0012)
    for i,z in enumerate([.469,.508,.547,.586,.625,.664]):
        box('MLOK_RecessTop_'+str((side,i)),(x+side*.001,.014,z),(.010,.004,.027),steel,.001)
        box('MLOK_RecessBottom_'+str((side,i)),(x+side*.001,-.018,z),(.010,.004,.027),steel,.001)
for x in [-.020,.020]:box('HandguardBottomSpar'+str(x),(x,-.037,.568),(.012,.011,.245),anod,.0014)
for z in [.445,.685]:
    box('HandguardEndTop'+str(z),(0,.028,z),(.059,.012,.012),anod,.001)
    box('HandguardEndBottom'+str(z),(0,-.035,z),(.059,.010,.012),anod,.001)
    for side in [-1,1]:cyl('HandguardBolt'+str((z,side)),(side*.035,-.001,z),.0047,.004,steel,'x',n=6)
cyl('Barrel', (0,-.005,.661),.0107,.417,steel,n=48)
cyl('BarrelExtension',(0,-.005,.455),.020,.025,steel,n=32)
cyl('GasBlock',(0,-.004,.715),.018,.026,steel,n=32)
cyl('GasTube',(0,.016,.589),.0032,.26,silver,n=16)
cyl('MuzzleBrake',(0,-.005,.886),.0175,.059,steel,n=48,inner=.0065)
for side in [-1,1]:
    for i,z in enumerate([.870,.885,.900]):box('BrakeSideSlot'+str((side,i)),(side*.0175,-.005,z),(.0015,.014,.006),rubber,.0006)
cyl('MuzzleCrown',(0,-.005,.917),.013,.003,silver,n=48,inner=.0065)
# Rail teeth have individual undercuts, shared continuous base.
box('ContinuousTopRail',(0,.046,.393),(.031,.011,.577),steel,.001)
for i in range(49):
    z=.112+i*.0117
    box('RailTooth_%02d'%i,(0,.054,z),(.043,.007,.0065),steel,.0006)

# Angled ergonomic pistol grip and open trigger guard.
profile('PistolGrip',[(.097,-.067),(.142,-.073),(.114,-.221),(.064,-.216),(.060,-.189)],.037,poly,.003)
for side in [-1,1]:
    for i in range(9):
        y=-.109-i*.0105;z=.111-i*.002
        box('GripTexture_'+str((side,i)),(side*.0195,y,z),(.002,.004,.030),rubber,.0006)
cyl('GripBaseFastener',(0,-.217,.088),.005,.003,steel,'y',n=6)
tube_path('TriggerGuard',[(0,-.067,.147),(0,-.111,.156),(0,-.124,.190),(0,-.116,.228),(0,-.066,.236)],.004,anod,12)
tube_path('Trigger',[(0,-.065,.187),(0,-.079,.183),(0,-.094,.190),(0,-.102,.204)],.003,steel,12)

# Curved detachable box magazine with actual tapered cross sections.
mag_start=len(parts)
levels=[(-.101,.304,.067,.027),(-.145,.300,.070,.027),(-.205,.283,.074,.026),(-.260,.260,.073,.025),(-.306,.239,.067,.024)]
verts=[]
for y,z,dz,dx in levels:
    verts.extend([(x,y,z+dd) for x,dd in [(-dx/2,-dz/2),(-dx/2,dz/2),(dx/2,dz/2),(dx/2,-dz/2)]])
faces=[(3,2,1,0),tuple(range(16,20))]+[(j*4+i,j*4+(i+1)%4,(j+1)*4+(i+1)%4,(j+1)*4+i) for j in range(4) for i in range(4)]
finish('Magazine',verts,faces,poly,.0025)
for side in [-1,1]:
    for i in [-1,0,1]:
        pts=[(side*(dx/2+.001),y,z+i*.018) for y,z,dz,dx in levels[1:]]
        tube_path('MagazineFlute_'+str((side,i)),pts,.0022,anod,8)
profile('MagazineFloorplate',[(.201,-.302),(.274,-.302),(.267,-.316),(.200,-.315)],.031,rubber,.0015)
mag_parts=parts[mag_start:]
# Adjustable stock with tube, buttpad, cheek weld and tension latch.
cyl('BufferTube',(0,.001,-.038),.014,.287,steel,n=40)
cyl('CastleNut',(0,.001,.081),.019,.012,steel,n=24)
profile('Stock',[(.023,.022),(-.184,.036),(-.231,.010),(-.230,-.118),(-.191,-.119),(-.174,-.047),(-.037,-.032)],.043,poly,.003)
box('CheekWeld',(0,.031,-.122),(.046,.014,.173),poly,.003)
profile('ButtPad',[(-.230,.015),(-.247,.014),(-.250,-.120),(-.230,-.120)],.051,rubber,.0025)
for i in range(11):box('ButtpadTread'+str(i),(0,-.112+i*.011,-.250),(.049,.003,.002),steel,.0006)
profile('StockLatch',[(-.031,-.036),(-.047,-.057),(-.143,-.059),(-.147,-.045)],.027,steel,.0015)
box('SlingPlate',(-.032,-.037,-.191),(.017,.026,.010),steel,.0015)
cyl('QD_SlingSocket',(-.042,-.036,-.191),.008,.003,steel,'x',n=24,inner=.0045)

# Low open reflex sight: readable housing, coated glass, mounts, adjustments.
box('OpticMount',(0,.065,.231),(.042,.018,.083),anod,.0015)
for side in [-1,1]:
    box('OpticUpright'+str(side),(side*.025,.096,.249),(.009,.054,.024),steel,.002)
box('OpticTopHood',(0,.125,.249),(.058,.009,.024),steel,.002)
box('OpticBaseHood',(0,.075,.249),(.058,.010,.032),steel,.0015)
box('OpticGlass',(0,.099,.253),(.041,.037,.0017),glass,.0003)
cyl('OpticBatteryCap',(.035,.078,.218),.014,.012,anod,'x',n=40)
cyl('OpticWindage',(-.030,.093,.249),.006,.006,steel,'x',n=24)
cyl('OpticElevation',(0,.131,.249),.006,.004,steel,'y',n=24)
for side in [-1,1]:cyl('OpticClampBolt'+str(side),(side*.025,.066,.213),.005,.006,steel,'x',n=6)
cyl('OpticReticle',(0,.099,.2545),.00065,.0003,dot,n=16)
# Flip-up backup rear aperture and front protected post.
box('RearSightBase',(0,.064,.123),(.038,.012,.031),steel,.001)
for side in [-1,1]:box('RearSightEar'+str(side),(side*.017,.080,.123),(.006,.028,.012),steel,.001)
cyl('RearSightAperture',(0,.086,.123),.008,.006,steel,n=24,inner=.003)
box('FrontSightBase',(0,.064,.662),(.035,.012,.027),steel,.001)
for side in [-1,1]:box('FrontSightEar'+str(side),(side*.016,.080,.662),(.005,.030,.011),steel,.0008)
box('FrontSightPost',(0,.083,.662),(.003,.027,.003),steel,.0004)
# Shallow markings are authored geometry, no trademarks or copied serials.
def label(text,pos,size,name):
    cu=bpy.data.curves.new(name,'FONT');cu.body=text;cu.size=size;cu.extrude=.00006;cu.align_x='CENTER'
    ob=bpy.data.objects.new(name,cu);bpy.context.collection.objects.link(ob);ob.parent=root;ob.location=B(pos)
    # Text local normal +Z faces left (-X); baseline local X toward weapon rear.
    ob.rotation_euler=Matrix(((0,0,-1),(-1,0,0),(0,1,0))).to_euler();cu.materials.append(mark)
    bpy.context.view_layer.objects.active=ob;ob.select_set(True);bpy.ops.object.convert(target='MESH');ob.select_set(False);parts.append(ob)
label('UR-26 / 5.56',(-.031,-.003,.302),.006,'ReceiverEngraving')
label('DEVGAME  0026',(-.027,-.046,.203),.004,'SerialEngraving')

# Apply edge geometry and meaningful UVs, portable to an engine.
for ob in parts:
    bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
    for mod in list(ob.modifiers):bpy.ops.object.modifier_apply(modifier=mod.name)
    bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(angle_limit=math.radians(66),island_margin=.015);bpy.ops.object.mode_set(mode='OBJECT')

def socket(name,pos,parent=root):
    ob=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(ob);ob.parent=parent;ob.location=B(pos);ob.empty_display_size=.025;return ob
sockets={'RightHandGrip':(.039,-.058,.060),'LeftHandGrip':(-.040,-.100,.495),'Muzzle':(0,-.005,.922),'Eject':(.039,.001,.315),'ADS':(0,.099,.251),'RearIron':(0,.086,.123),'FrontIron':(0,.086,.662)}
for name,pos in sockets.items():socket(name,pos)
magpivot=socket('MagazinePivot',(0,-.104,.305))
for ob in mag_parts:
    ob.parent=magpivot;ob.location=-B((0,-.104,.305))
boltpivot=socket('BoltPivot',(.032,.001,.318))
for ob in [o for o in parts if o.name=='Bolt' or o.name.startswith('Bolt_Groove')]:
    ob.parent=boltpivot;ob.location=-B((.032,.001,.318))
socket('TriggerPivot',(0,-.065,.187))

# Lightweight non-gameplay rig flex clip demonstrates genuine joint skinning.
rig.animation_data_create();act=bpy.data.actions.new('FP_Hold_Breath_Source');rig.animation_data.action=act
pb=rig.pose.bones['FP_Root'];pb.rotation_mode='XYZ'
for f,dy in [(1,0),(25,.0018),(49,0)]:pb.location=B((0,dy,0));pb.keyframe_insert(data_path='location',frame=f,group='BreathRoot')
rig.animation_data.action=None
bpy.context.scene.frame_set(1)

all_render=arm_objects+parts
def world_bounds(obs):
    pts=[U(o.matrix_world@Vector(c)) for o in obs for c in o.bound_box]
    return {'min':[min(v[i] for v in pts) for i in range(3)],'max':[max(v[i] for v in pts) for i in range(3)]}
bpy.context.view_layer.update()
contract={'version':'realism-fp-v1','units':'metres','unity_axes':{'right':'+X','up':'+Y','forward':'+Z'},'source_blender_axes':{'right':'+X','up':'+Z','forward':'+Y'},'source_conversion':'B=(Ux,Uz,Uy), reflection with face winding corrected. Camera looks +Y Blender; right-hand weapon appears on screen right.','camera':{'position':[0,0,0],'forward':[0,0,1],'up':[0,1,0],'vertical_fov_degrees':70,'near_clip':.025,'note':'Dedicated FP camera recommended; game world camera near .1 can clip close sleeves.'},'WeaponRoot':{'camera_relative_position':list(G),'euler_degrees':[0,0,0],'bounds_world_unity':world_bounds(parts)},'sockets_weapon_local':{n:list(v) for n,v in sockets.items()},'moving_pivots_weapon_local':{'MagazinePivot':[0,-.104,.305],'BoltPivot':[.032,.001,.318],'TriggerPivot':[0,-.065,.187]},'arms':transform_records,'bounds_all_unity':world_bounds(all_render),'placement_note':'FBX axis conversion -Z forward/Y up; engine handedness/orientation still to verify. OBJ export contains literal Unity XYZ vertices. Arm mesh positions already camera-relative; attach FP_ArmsRig to camera at local zero, WeaponRoot at (.19,-.17,.36), do not apply offset twice.'}
J(OUT/'CAMERA_AND_SOCKETS.json',contract)
J(OUT/'MATERIALS.json',{'schema':'devgame.fp-materials.v1','wrap':'REPEAT','normal_basis':'Tangent, +Y source / Unity normal-import visual verification required','source_uv':'Owner sleeves/gloves original UV unchanged; carbine independent non-overlapping Smart UV islands per part','materials':materials_meta,'procedural_scalar_materials':[{'name':'FP_OpticGlass','base_color_linear':[.025,.12,.10],'roughness':.08,'metallic':.15,'transmission':.88,'ior':1.45},{'name':'FP_Reticle','emission_linear':[1,.004,.001],'emission_strength':5}],'occlusion':'Owner AO neutral1; unknown B/A never guessed. Gun ORM R=1.'})
J(OUT/'POSES.json',{'schema':'devgame.fp-poses.v1','rest':'Joint-articulated anatomical hold is baked into rig bind pose; gloves are actual source mesh. FP_Hold_Breath_Source is root breathing only, not a full hand animation.','durations_seconds':{'Idle':2,'Aim':.2,'Fire':.14,'Reload':2.5},'transforms_unity':{'Idle':{'WeaponRoot':{'position':list(G),'euler':[0,0,0]}},'Aim':{'WeaponRoot':{'position':[0,-.099,.13],'euler':[0,0,0]},'arms_note':'Translate arms with root delta; actual aiming finger/shoulder correction remains engine work.'},'Fire':{'samples':[{'time':0,'root_delta':[0,0,0],'pitch':0,'bolt_z':0},{'time':.035,'root_delta':[0,.004,-.025],'pitch':-2.2,'bolt_z':-.065},{'time':.075,'root_delta':[0,.002,-.012],'pitch':-1,'bolt_z':0},{'time':.14,'root_delta':[0,0,0],'pitch':0,'bolt_z':0}]},'Reload':{'status':'reproducible separate magazine/bolt blocking, not claimed full articulated hand animation','magazine_samples':[{'time':0,'delta':[0,0,0]},{'time':.6,'delta':[0,-.20,-.03]},{'time':1.25,'delta':[-.12,-.25,-.12]},{'time':1.9,'delta':[0,-.15,0]},{'time':2.2,'delta':[0,0,0]}],'bolt_samples':[{'time':2.25,'delta':[0,0,-.065]},{'time':2.5,'delta':[0,0,0]}]}}})

# Export selected production objects. No studio lights/cameras in FBX.
bpy.ops.object.select_all(action='DESELECT')
prod=[rig,root]+arm_objects+parts+[o for o in bpy.data.objects if o.type=='EMPTY']
for ob in prod:ob.select_set(True)
bpy.context.view_layer.objects.active=rig
bpy.ops.export_scene.fbx(filepath=str(OUT/'export/realism-fp-v1.fbx'),use_selection=True,object_types={'MESH','ARMATURE','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',use_mesh_modifiers=True)

# Literal engine-coordinate OBJ, names/pivots are also recorded in JSON.
def write_obj(path,obs,ratio=1):
    lines=['# DevGame original UR-26; literal Unity right+X up+Y forward+Z metres','mtllib carbine.mtl'];vi=1;ti=1;nn=1
    for ob in obs:
        me=ob.data.copy()
        if ratio<1 and len(me.polygons)>20:
            temp=bpy.data.objects.new('__lodtemp',me);bpy.context.collection.objects.link(temp);bpy.context.view_layer.objects.active=temp
            mod=temp.modifiers.new('LOD1','DECIMATE');mod.ratio=ratio;bpy.ops.object.modifier_apply(modifier=mod.name);me=temp.data
        me.calc_loop_triangles();lines.append('o '+ob.name)
        for v in me.vertices:
            p=U(ob.matrix_world@v.co);lines.append('v %.7f %.7f %.7f'%tuple(p))
        for loop in me.loops:
            uv=me.uv_layers.active.data[loop.index].uv if me.uv_layers.active else (0,0);lines.append('vt %.7f %.7f'%tuple(uv))
            n=U(ob.matrix_world.to_3x3()@loop.normal).normalized();lines.append('vn %.7f %.7f %.7f'%tuple(n))
        last=None
        for tri in me.loop_triangles:
            mi=tri.material_index;mat=me.materials[mi].name if len(me.materials)>mi else anod.name
            if mat!=last:lines.append('usemtl '+mat);last=mat
            # Reflection B->Unity reverses triangle winding.
            lines.append('f '+' '.join('%d/%d/%d'%(vi+me.loops[li].vertex_index,ti+li,nn+li) for li in reversed(tri.loops)))
        vi+=len(me.vertices);ti+=len(me.loops);nn+=len(me.loops)
        if ratio<1 and 'temp' in locals():bpy.data.objects.remove(temp,do_unlink=True);del temp
    path.write_text('\n'.join(lines)+'\n')
write_obj(OUT/'export/carbine-lod0.obj',parts)
write_obj(OUT/'export/carbine-lod1.obj',parts,.52)
mtl=[]
for mat in [anod,steel,poly,rubber,silver,mark]:mtl.extend(['newmtl '+mat.name,'Kd 1 1 1','map_Kd ../textures/'+mat.name+'_basecolor.png','map_Bump ../textures/'+mat.name+'_normal.png','Pr .5','Pm .5'])
(OUT/'export/carbine.mtl').write_text('\n'.join(mtl)+'\n')

# Studio production view, not a Unity screenshot.
scene=bpy.context.scene;scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
scene.render.engine='CYCLES';scene.cycles.samples=32;scene.cycles.use_denoising=True;scene.render.threads_mode='FIXED';scene.render.threads=2
scene.render.resolution_x=1440;scene.render.resolution_y=900;scene.render.resolution_percentage=100
scene.world.color=(.10,.10,.10);scene.world.use_nodes=True;scene.world.node_tree.nodes['Background'].inputs[0].default_value=(.11,.13,.15,1);scene.world.node_tree.nodes['Background'].inputs[1].default_value=.5
scene.view_settings.view_transform='AgX'
def camera(name,pos,target,lens=45):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(o);o.location=B(pos);o.rotation_euler=(B(target)-o.location).to_track_quat('-Z','Y').to_euler();d.lens=lens;d.clip_start=.01;scene.camera=o;return o
def area(name,pos,power,size,target):
    d=bpy.data.lights.new(name,'AREA');d.energy=power;d.shape='DISK';d.size=size;o=bpy.data.objects.new(name,d);bpy.context.collection.objects.link(o);o.location=B(pos);o.rotation_euler=(B(target)-o.location).to_track_quat('-Z','Y').to_euler()
area('KeySoftbox',(-.6,.8,.3),140,1.5,(.1,-.2,.5));area('RimSoftbox',(.6,.5,1),110,1,(.1,-.2,.5));area('FillSoftbox',(-.4,-.1,-.7),45,1,(.1,-.2,.5))
cam=camera('FP_Camera',(0,0,0),(0,0,1),26);cam.data.type='PERSP';cam.data.lens_unit='FOV';cam.data.angle=math.radians(70);cam.data.sensor_fit='VERTICAL'
scene.render.filepath=str(OUT/'preview/fp-hold.png')
bpy.ops.file.make_paths_relative()
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source/realism-fp-v1.blend'))
bpy.ops.render.render(write_still=True)
camera('ProductionCloseup',(-.65,.16,-.10),(.11,-.28,.48),45);scene.render.filepath=str(OUT/'preview/production-closeup.png');bpy.ops.render.render(write_still=True)
camera('RightSideInspection',(.90,.09,.37),(.20,-.30,.59),52);scene.render.filepath=str(OUT/'preview/right-side-inspection.png');bpy.ops.render.render(write_still=True)
J(OUT/'source/build-report.json',{'status':'source exported, Blender production previews rendered; not tested in Unity','arm_vertices':{o.name:len(o.data.vertices) for o in arm_objects},'carbine_parts':len(parts),'carbine_triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in parts),'rig_bones':len(rig.data.bones),'source_owner_original_unchanged':True,'render':'Cycles32samples CPU2threads 1440x900','actions':['FP_Hold_Breath_Source'],'full_gameplay_hand_animation':False})
print('FP_SOURCE_COMPLETE',len(parts),'weapon parts')
