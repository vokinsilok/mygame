"""Авторские параметрические персонажи VIS-002: сетки, UV, материалы и общий rig."""
import bpy, bmesh, math, json, sys
import numpy as np
from pathlib import Path
from mathutils import Vector
from math import sin, cos, pi
ROOT=Path.cwd()/'assets-source/visual-slice/characters'
variant=sys.argv[sys.argv.index('--')+1] if '--' in sys.argv else 'male'
female=variant=='female'
OUT=ROOT/'v2'/variant
OUT.mkdir(parents=True,exist_ok=True)
bpy.ops.object.select_all(action='SELECT'); bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene; scene.unit_settings.system='METRIC'; scene.unit_settings.scale_length=1
parts=[]; bones={}; height=1.70 if female else 1.80; S=height/1.8

def material(name,color,rough=.7):
    m=bpy.data.materials.new(name); m.diffuse_color=(*color,1); m.use_nodes=True
    nodes=m.node_tree.nodes; links=m.node_tree.links; p=nodes.get('Principled BSDF')
    p.inputs['Roughness'].default_value=rough
    size=1024 if name in ['skin','slate_canvas','olive_twill','brown_leather','dark_hair'] else 256
    yy,xx=np.mgrid[0:size,0:size].astype(np.float32)/size
    rng=np.random.default_rng(42)
    noise=rng.random((size,size),dtype=np.float32)-.5
    coarse=(np.sin(2*pi*(3*xx+2*yy))+.4*np.sin(2*pi*(11*xx-7*yy)))/1.4
    cloth=name in ['slate_canvas','olive_twill','stitch']
    if cloth:
        weave=np.sin(2*pi*220*xx)*np.sin(2*pi*220*yy)
        twill=np.sin(2*pi*(75*xx+75*yy))
        h=.32*weave+.15*twill+.055*noise
        variation=.022*weave+.015*twill+.035*coarse+.018*noise
        roughmap=np.clip(rough+.05*weave+.035*coarse,0,1)
    elif name=='brown_leather':
        h=.2*np.sin(2*pi*65*xx+3*np.sin(2*pi*17*yy))*.5+.14*noise+.06*coarse
        variation=.1*coarse+.12*noise+.04*np.sin(2*pi*7*yy)
        roughmap=np.clip(rough+.14*coarse+.08*noise,0,1)
    elif name=='skin':
        h=.08*noise+.025*np.sin(2*pi*80*xx)*np.sin(2*pi*80*yy)
        variation=.025*noise+.025*coarse
        roughmap=np.clip(rough+.04*noise+.035*coarse,0,1)
    elif name=='dark_hair':
        h=.3*np.sin(2*pi*(100*xx+2*np.sin(2*pi*yy)))+.05*noise
        variation=.15*np.sin(2*pi*100*xx)+.1*coarse
        roughmap=np.clip(rough+.1*coarse,0,1)
    else:
        h=.04*noise;variation=.025*noise;roughmap=np.full_like(xx,rough)
    col=np.clip(np.array(color,dtype=np.float32)[None,None,:]*(1+variation[:,:,None]),0,1)
    # Экспортируемые tangent-space normals, roughness и Standard metallic/smoothness.
    dy,dx=np.gradient(h); normal=np.stack([-dx*.45,-dy*.45,np.ones_like(xx)],axis=-1)
    normal/=np.linalg.norm(normal,axis=-1,keepdims=True);normal=normal*.5+.5
    metallic=1.0 if name=='hardware' else 0.0
    maps={'albedo':np.concatenate([col,np.ones((*xx.shape,1))],axis=-1),
          'normal':np.concatenate([normal,np.ones((*xx.shape,1))],axis=-1),
          'roughness':np.stack([roughmap,roughmap,roughmap,np.ones_like(xx)],axis=-1),
          'metallic_smoothness':np.stack([np.full_like(xx,metallic),np.zeros_like(xx),np.zeros_like(xx),1-roughmap],axis=-1)}
    texnodes={}
    for kind,pixels in maps.items():
        tex=bpy.data.images.new(name+'_'+kind,width=size,height=size,alpha=True)
        if kind!='albedo':tex.colorspace_settings.name='Non-Color'
        tex.pixels.foreach_set(pixels.astype(np.float32).ravel());tex.filepath_raw=str(OUT/(name+'_'+kind+'.png'));tex.file_format='PNG';tex.save()
        tn=nodes.new('ShaderNodeTexImage');tn.image=tex;texnodes[kind]=tn
    links.new(texnodes['albedo'].outputs['Color'],p.inputs['Base Color'])
    links.new(texnodes['roughness'].outputs['Color'],p.inputs['Roughness'])
    nm=nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.7
    links.new(texnodes['normal'].outputs['Color'],nm.inputs['Color']);links.new(nm.outputs['Normal'],p.inputs['Normal'])
    p.inputs['Metallic'].default_value=metallic
    return m
skin=material('skin',(.56,.39,.29),.58); jacket=material('slate_canvas',(.145,.165,.18)); trouser=material('olive_twill',(.19,.205,.135))
leather=material('brown_leather',(.18,.105,.058),.56); sole=material('rubber',(.035,.039,.035)); hair=material('dark_hair',(.045,.028,.019)); seam=material('stitch',(.29,.28,.23)); metal=material('hardware',(.18,.19,.19),.32); white=material('eye_white',(.63,.61,.55),.42); iris=material('iris',(.075,.055,.036),.35)

def mesh(name,verts,faces,mat,weights):
    me=bpy.data.meshes.new(name); me.from_pydata([(x*S,y*S,z*S) for x,y,z in verts],[],faces); me.update()
    bm=bmesh.new(); bm.from_mesh(me); bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces)); bm.to_mesh(me); bm.free()
    ob=bpy.data.objects.new(name,me); bpy.context.collection.objects.link(ob); ob.data.materials.append(mat)
    for p in me.polygons:p.use_smooth=True
    uv=me.uv_layers.new(name='UVMap')
    # Развёртка кольцевых поверхностей; для деталей используется проекция.
    for poly in me.polygons:
        for li in poly.loop_indices:
            v=me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv=((math.atan2(v.y,v.x)/(2*pi))%1,v.z/height)
    for i,v in enumerate(verts):
        w=weights(v) if callable(weights) else {weights:1}
        for bn,weight in w.items():
            g=ob.vertex_groups.get(bn) or ob.vertex_groups.new(name=bn); g.add([i],weight,'REPLACE')
    parts.append(ob); return ob

def rings(name,rows,mat,bone,n=32):
    vs=[]
    for k,(x,y,z,rx,ry) in enumerate(rows):
        for j in range(n):
            a=2*pi*j/n; ripple=1
            vs.append((x+rx*cos(a)*ripple,y+ry*sin(a)*ripple,z))
    fs=[]
    for k in range(len(rows)-1):
        for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
    fs.extend([tuple(reversed(range(n))),tuple((len(rows)-1)*n+j for j in range(n))])
    ob=mesh(name,vs,fs,mat,bone)
    for poly in ob.data.polygons:
        js=[ob.data.loops[li].vertex_index%n for li in poly.loop_indices]
        seam_cross=0 in js and n-1 in js
        for li in poly.loop_indices:
            idx=ob.data.loops[li].vertex_index;u=(idx%n)/n
            if seam_cross and idx%n==0:u=1
            ob.data.uv_layers.active.data[li].uv=(u,(idx//n)/(len(rows)-1))
    return ob

def ellipsoid(name,c,r,mat,bone,n=24,m=12):
    rows=[]
    for i in range(m+1):
        a=-pi/2+pi*i/m; rr=max(.001,cos(a)); rows.append((c[0],c[1],c[2]+r[2]*sin(a),r[0]*rr,r[1]*rr))
    return rings(name,rows,mat,bone,n)

def tube(name,points,r,mat,bone,n=8):
    vs=[]
    for k,p in enumerate(points):
        d=Vector(points[min(k+1,len(points)-1)])-Vector(points[max(0,k-1)])
        d.normalize(); u=d.cross(Vector((0,1,0)))
        if u.length<.01:u=d.cross(Vector((1,0,0)))
        u.normalize(); v=d.cross(u).normalized()
        for j in range(n):
            q=Vector(p)+r*(cos(j*2*pi/n)*u+sin(j*2*pi/n)*v); vs.append(tuple(q))
    fs=[]
    for k in range(len(points)-1):
        for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
    return mesh(name,vs,fs,mat,bone)

def torso_weights(v):
    z=v[2]
    if z<1.04:return {'Hips':1}
    t=max(0,min(1,(z-1.04)/.32));return {'Spine':1-t,'Chest':t}
waist=.162 if female else .183
# Профили куртки: прямой низ и плечевой скат вместо расширенной юбки.
jacket_rows=[(0,.008,.90,.203,.137),(0,.008,.915,.205,.139),(0,.006,.96,.202,.138),
 (0,.004,1.02,.192,.132),(0,.004,1.10,waist,.126),(0,.004,1.18,.181 if female else .198,.13),
 (0,.006,1.27,.195 if female else .218,.135),(0,.008,1.35,.205 if female else .228,.132),
 (0,.008,1.40,.197 if female else .221,.118),(0,.008,1.435,.16,.10),(0,.012,1.47,.075,.065)]
# Катмулл–Ром сохраняет связный силуэт, складки добавляются у сгибов/краёв.
def dense_rows(rows,steps=4):
    result=[]
    for k in range(len(rows)-1):
        p0=np.array(rows[max(0,k-1)]);p1=np.array(rows[k]);p2=np.array(rows[k+1]);p3=np.array(rows[min(len(rows)-1,k+2)])
        for j in range(steps):
            t=j/steps;v=.5*((2*p1)+(-p0+p2)*t+(2*p0-5*p1+4*p2-p3)*t*t+(-p0+3*p1-3*p2+p3)*t*t*t)
            result.append(tuple(float(c) for c in v))
    return result+[rows[-1]]
jacket_ob=rings('Jacket_shell',dense_rows(jacket_rows),jacket,torso_weights,64)
for v in jacket_ob.data.vertices:
    x,y,z=v.co/S
    fold=.0017*sin(z*100+x*32)*math.exp(-((z-.98)/.11)**2)+.0012*sin(z*90-x*25)*math.exp(-((z-1.23)/.12)**2)
    v.co.y+=fold*S
rings('Neck',dense_rows([(0,.017,1.45,.058 if female else .064,.052),(0,.015,1.51,.047 if female else .055,.046),(0,.012,1.575,.042 if female else .047,.044)]),skin,'Neck',48)
# Стоячий открытый воротник с реальными внутренним и внешним краями.
collar_ob=rings('Collar',[(0,.012,1.465,.073,.066),(0,.012,1.505,.065,.060),(0,.012,1.505,.061,.056),(0,.012,1.465,.069,.062)],jacket,'Neck',48)
bm=bmesh.new();bm.from_mesh(collar_ob.data)
remove=[f for f in bm.faces if abs(f.calc_center_median().x)<.023*S and f.calc_center_median().y<-.03*S]
bmesh.ops.delete(bm,geom=remove,context='FACES');bm.to_mesh(collar_ob.data);bm.free()
rings('InnerShirt',[(0,.012,1.44,.072,.062),(0,.012,1.482,.056,.052)],sole,'Chest',48)
for side,sg in [('L',1),('R',-1)]:
    hip=(.09*sg,0,.94); knee=(.09*sg,-.008,.53); ankle=(.09*sg,0,.12)
    def legw(v,side=side):
        z=v[2]
        if z>.80:
            t=max(0,min(1,(z-.80)/.09));return {'Hips':t,side+'_Thigh':1-t}
        t=max(0,min(1,(z-.45)/.15));return {side+'_Thigh':t,side+'_Shin':1-t}
    rings(side+'_Trousers',[(hip[0],0,.91,.084,.095),(.095*sg,0,.88,.087,.098),(.095*sg,0,.76,.092,.10),(.095*sg,-.005,.61,.077,.084),(.095*sg,-.009,.54,.072,.079),(.095*sg,0,.50,.073,.08),(.095*sg,-.008,.47,.07,.073),(.095*sg,0,.445,.073,.076),(.095*sg,0,.34,.066,.07),(.095*sg,0,.27,.063,.066),(.095*sg,.003,.25,.067,.068),(.095*sg,0,.23,.061,.064),(.095*sg,0,.18,.06,.065)],trouser,legw)
    # Обувь построена профилем подошвы/носка/пятки, а не сферой.
    rings(side+'_Boot',[(.095*sg,-.047,.035,.062,.132),(.095*sg,-.047,.065,.063,.132),(.095*sg,-.042,.10,.062,.127),(.095*sg,-.013,.145,.056,.084),(.095*sg,.0,.20,.052,.060),(.095*sg,0,.23,.054,.060)],leather,side+'_Foot')
    rings(side+'_Sole',[(.095*sg,-.05,0,.064,.134),(.095*sg,-.05,.027,.065,.135),(.095*sg,-.05,.041,.064,.133)],sole,side+'_Foot')
    for j in range(5):tube(side+'_Lace_'+str(j),[(.095*sg-.033,-.09+j*.014,.125+j*.012),(.095*sg+.033,-.09+j*.014,.13+j*.012)],.002,seam,side+'_Foot')
    tube(side+'_PantSeam',[(.095*sg+sg*.083,.018,.86),(.095*sg+sg*.073,.018,.58),(.095*sg+sg*.06,.018,.25)],.0015,seam,legw)
    for j in range(5):
        for sign in [-1,1]:ellipsoid(side+'_Eyelet',(.095*sg+sign*.032,-.09+j*.014,.13+j*.012),(.003,.002,.003),metal,side+'_Foot',10,6)
    # Накладные карманы с клапаном; реальная геометрия, привязана к бедру.
    rings(side+'_CargoPocket',[(.095*sg,-.099,.67,.057,.012),(.095*sg,-.101,.78,.057,.012),(.095*sg,-.100,.80,.055,.011)],trouser,side+'_Thigh',16)
    shoulder=.195 if female else .216
    # Рукав построен сечениями поперёк оси руки; исчезает ступенька старых горизонтальных колец.
    sleeve_path=[(sg*(shoulder-.065),.008,1.385,.065,.078),(sg*(shoulder+.02),.005,1.315,.065,.073),
        (sg*(shoulder+.07),0,1.255,.060,.067),(sg*(shoulder+.11),-.005,1.20,.061,.065),
        (sg*(shoulder+.15),-.012,1.12,.056,.059),(sg*(shoulder+.19),-.018,1.03,.048,.049),
        (sg*(shoulder+.20),-.020,.995,.044,.045)]
    def armw(v,side=side):
        t=max(0,min(1,(v[2]-1.14)/.15));return {side+'_UpperArm':t,side+'_Forearm':1-t}
    def swept_sleeve(name,path):
        rows=dense_rows(path,5);vs=[];n=48
        for k,row in enumerate(rows):
            x,y,z,rx,ry=row
            prev=Vector(rows[max(0,k-1)][:3]);nxt=Vector(rows[min(len(rows)-1,k+1)][:3]);axis=(nxt-prev).normalized()
            u=Vector((abs(axis.z),0,sg*abs(axis.x))).normalized();vv=Vector((0,1,0))
            for j in range(n):
                a=2*pi*j/n
                folds=.0018*sin(k*1.9+j*.45)*math.exp(-((z-1.18)/.13)**2)+.0012*sin(k*2.1-j*.3)*math.exp(-((z-1.04)/.07)**2)
                pos=Vector((x,y,z))+(rx+folds)*cos(a)*u+(ry+folds)*sin(a)*vv;vs.append(tuple(pos))
        fs=[]
        for k in range(len(rows)-1):
            for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
        # Открытый манжет получает внутреннее сечение толщиной 2 мм.
        end=rows[-1]
        for j in range(n):
            a=2*pi*j/n;pos=Vector(end[:3])+(end[3]-.002)*cos(a)*u+(end[4]-.002)*sin(a)*vv;vs.append(tuple(pos))
        k=len(rows)-1
        for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
        fs.append(tuple(reversed(range(n))));fs.append(tuple(len(vs)-n+j for j in range(n)))
        ob=mesh(name,vs,fs,jacket,armw)
        for poly in ob.data.polygons:
            for li in poly.loop_indices:
                idx=ob.data.loops[li].vertex_index;ob.data.uv_layers.active.data[li].uv=((idx%n)/n,(idx//n)/len(rows))
        return ob
    swept_sleeve(side+'_Sleeve',sleeve_path)
    wristx=sg*(shoulder+.20)
    ellipsoid(side+'_Palm',(wristx,-.020,.947),(.034,.021,.051),skin,side+'_Hand',32,16)
    for f in range(4):
        xx=wristx+(f-1.5)*.017;length=[.066,.078,.073,.057][f]
        tube(side+'_Finger_'+str(f),[(xx,-.022,.922),(xx,-.028,.895),(xx,-.031,.922-length)],.0075,skin,side+'_Hand',12)
        ellipsoid(side+'_Fingertip_'+str(f),(xx,-.031,.922-length),(.0075,.0075,.008),skin,side+'_Hand',12,8)
        ellipsoid(side+'_Knuckle_'+str(f),(xx,-.037,.920),(.008,.004,.009),skin,side+'_Hand',12,8)
    tube(side+'_Thumb',[(wristx-sg*.026,-.02,.968),(wristx-sg*.044,-.038,.941),(wristx-sg*.048,-.044,.922)],.010,skin,side+'_Hand',12)
    # Локальная строчка вдоль рукава, не декоративная линия поверх пустоты.
    tube(side+'_SleeveSeam',[(sg*(shoulder+.025),-.072,1.365),(sg*(shoulder+.10),-.068,1.22),(sg*(shoulder+.192),-.063,1.02)],.001,seam,armw)
    def patch(name,x0,z0,w,h,y,mat,bone,depth=.004):
        vs=[(x0-w/2,y,z0-h/2),(x0+w/2,y,z0-h/2),(x0+w/2,y,z0+h/2),(x0-w/2,y,z0+h/2),
            (x0-w/2,y+depth,z0-h/2),(x0+w/2,y+depth,z0-h/2),(x0+w/2,y+depth,z0+h/2),(x0-w/2,y+depth,z0+h/2)]
        return mesh(name,vs,[(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3),(3,7,4,0)],mat,bone)
    x=sg*.098
    patch(side+'_ChestPocket',x,1.275,.09,.10,-.131,jacket,'Chest')
    patch(side+'_PocketFlap',x,1.318,.096,.027,-.138,jacket,'Chest',.003)
    ellipsoid(side+'_PocketSnap',(x,-.142,1.313),(.004,.002,.004),metal,'Chest',12,6)
    for z in [1.23,1.325]:tube(side+'_PocketStitch',[(x-.040,-.138,z),(x+.040,-.138,z)],.0008,seam,'Chest')
    patch(side+'_HipPocket',sg*.12,1.005,.095,.09,-.127,jacket,torso_weights)
    tube(side+'_BootWelt',[(.095*sg+.064*cos(a),-.042+.132*sin(a),.04) for a in [i*2*pi/48 for i in range(49)]],.0015,seam,side+'_Foot')
# Центральная планка, молния и нижний шов.
tube('Zipper',[(0,-.135,.95),(0,-.128,1.1),(0,-.13,1.33),(0,-.095,1.46)],.004,metal,torso_weights)
for z in [.96+i*.016 for i in range(30)]:tube('Zipper_tooth', [(-.005,-.14,z),(.005,-.14,z)],.0015,metal,torso_weights,4)
tube('Hem',[(.204*cos(a),.008+.139*sin(a),.915) for a in [i*2*pi/64 for i in range(65)]],.002,seam,'Hips')
# Голова и лицо строятся непрерывной поверхностью, не наложенными шариками.
head_rows=[(0,.006,1.57,.036 if female else .043,.035),(0,.007,1.582,.049 if female else .058,.050),
 (0,.012,1.605,.063 if female else .073,.065),(0,.014,1.635,.072 if female else .079,.076),
 (0,.015,1.663,.074 if female else .080,.079),(0,.016,1.695,.071 if female else .077,.083),
 (0,.018,1.728,.072 if female else .078,.085),(0,.021,1.759,.069 if female else .074,.079),
 (0,.023,1.784,.050,.057),(0,.024,1.798,.006,.008)]
rows=dense_rows(head_rows,6);n=96;vs=[]
def gauss(x,z,cx,cz,sx,sz):return math.exp(-((x-cx)/sx)**2-((z-cz)/sz)**2)
for row in rows:
    cx,cy,z,rx,ry=row
    for j in range(n):
        a=j*2*pi/n;x=rx*cos(a);y=cy+ry*sin(a)
        front=max(0,-sin(a))**5
        # Щёки, подбородок, орбиты, надбровье и нос соединены одной сеткой.
        delta=-.014*gauss(x,z,0,1.592,.028,.015)
        delta-=.009*(gauss(x,z,.043,1.651,.023,.019)+gauss(x,z,-.043,1.651,.023,.019))
        delta+=.007*(gauss(x,z,.031,1.686,.017,.011)+gauss(x,z,-.031,1.686,.017,.011))
        delta-=.008*(gauss(x,z,.029,1.705,.022,.009)+gauss(x,z,-.029,1.705,.022,.009))
        delta-=.012*gauss(x,z,0,1.679,.011,.026)+.020*gauss(x,z,0,1.653,.015,.014)
        delta-=.008*(gauss(x,z,.012,1.647,.008,.007)+gauss(x,z,-.012,1.647,.008,.007))
        delta-=.006*gauss(x,z,0,1.622,.022,.009)
        y+=front*delta;vs.append((x,y,z))
fs=[]
for k in range(len(rows)-1):
    for j in range(n):fs.append((k*n+j,k*n+(j+1)%n,(k+1)*n+(j+1)%n,(k+1)*n+j))
fs.extend([tuple(reversed(range(n))),tuple((len(rows)-1)*n+j for j in range(n))])
head=mesh('AnatomicalHead',vs,fs,skin,'Head')
for poly in head.data.polygons:
    for li in poly.loop_indices:
        idx=head.data.loops[li].vertex_index;head.data.uv_layers.active.data[li].uv=((idx%n)/n,(idx//n)/(len(rows)-1))
for sg in [-1,1]:
    # Глаз маленький и утоплен в орбиту; веки — кожная рамка вокруг щели.
    ex=sg*.031;ez=1.686
    ellipsoid('Eye',(ex,-.056,ez),(.012,.004,.0045),white,'Head',32,16)
    ellipsoid('Iris',(ex,-.0602,ez),(.0046,.0006,.0043),iris,'Head',24,12)
    lidvs=[]
    for outer in [False,True]:
        for j in range(48):
            a=j*2*pi/48;rx=.017 if outer else .012;rz=.009 if outer else .0039
            lidvs.append((ex+rx*cos(a),-.057 if outer else -.0607,ez+rz*sin(a)))
    lidfs=[(j,(j+1)%48,48+(j+1)%48,48+j) for j in range(48)]
    mesh('Eyelids',lidvs,lidfs,skin,'Head')
    tube('Eyebrow',[(sg*.014,-.064,1.706),(sg*.030,-.068,1.709),(sg*.047,-.060,1.707)],.0008,hair,'Head',8)
    # Ушная раковина с завитком и внутренней складкой, меньший вылет.
    earx=sg*(.074 if female else .080)
    ellipsoid('EarBase',(earx,.012,1.663),(.008,.015,.027),skin,'Head',24,16)
    tube('EarHelix',[(earx+sg*.006,.012+.014*cos(a),1.663+.026*sin(a)) for a in [i*2*pi/40 for i in range(41)]],.003,skin,'Head',8)
    tube('EarAntihelix',[(earx+sg*.009,.012+.007*cos(a),1.664+.016*sin(a)) for a in [-1.7+i*3.7/20 for i in range(21)]],.0018,skin,'Head',8)
    ellipsoid('Nostril',(sg*.011,-.085,1.645),(.002,.001,.0013),leather,'Head',12,8)
lip=material('lips',(.53,.32 if female else .35,.27),.60)
# Края губ утоплены в лицевую поверхность; красная кайма — плоская ткань, не трубка.
lvs=[]
for row in range(3):
    for i in range(33):
        x=-.022+.044*i/32;t=abs(x)/.022
        middle=1.620+.0008*cos(x/.022*pi)
        z=middle+([.0024,0,-.003][row])*(1-t*t)
        y=-.071+.010*t**1.8+([.0015,0,.001][row])
        lvs.append((x,y,z))
lfs=[]
for row in range(2):
    for i in range(32):lfs.append((row*33+i,row*33+i+1,(row+1)*33+i+1,(row+1)*33+i))
mesh('LipsSurface',lvs,lfs,lip,'Head')
# Шапка волос следует поверхности черепа, линия роста имеет виски и затылок.
hvs=[];hn=96;hm=24
for k in range(hm+1):
    t=k/hm
    for j in range(hn):
        a=2*pi*j/hn;front=max(0,-sin(a));end=2.18-.92*front-.35*abs(cos(a))+.035*sin(3*a)
        ph=.02+(end-.02)*t
        x=(.082 if female else .088)*sin(ph)*cos(a);y=.023+.100*sin(ph)*sin(a);z=1.704+.107*cos(ph)
        z+=.0012*sin(j*1.8+k*.9);hvs.append((x,y,z))
hfs=[]
for k in range(hm):
    for j in range(hn):hfs.append((k*hn+j,k*hn+(j+1)%hn,(k+1)*hn+(j+1)%hn,(k+1)*hn+j))
ho=mesh('HairScalp',hvs,hfs,hair,'Head')
for poly in ho.data.polygons:
    for li in poly.loop_indices:
        idx=ho.data.loops[li].vertex_index;ho.data.uv_layers.active.data[li].uv=((idx%hn)/hn,(idx//hn)/hm)
for j in range(75):
    a=j*2*pi/75;points=[]
    for i in range(16):
        ph=.20+i*.065;aa=a+.15*sin(ph)
        points.append(((.083 if female else .089)*sin(ph)*cos(aa),.023+.101*sin(ph)*sin(aa),1.704+.108*cos(ph)))
    tube('HairLocks',points,.0003,hair,'Head',6)
if female:
    ellipsoid('HairTie',(0,.101,1.70),(.018,.018,.019),hair,'Head',24,12)
    tube('Ponytail',[(0,.103,1.70),(.004,.134,1.675),(.008,.146,1.635),(.005,.137,1.59)],.019,hair,'Head',24)
# Объединение внешней ткани устраняет открытые плечевые кольца.
cloth_parts=[o for o in parts if o.name=='Jacket_shell' or o.name.endswith('_Sleeve')]
bpy.ops.object.select_all(action='DESELECT')
for o in cloth_parts:o.select_set(True)
bpy.context.view_layer.objects.active=cloth_parts[0];bpy.ops.object.join();cloth=bpy.context.object
for o in cloth_parts:
    if o in parts:parts.remove(o)
rem=cloth.modifiers.new('ContinuousShoulders','REMESH');rem.mode='VOXEL';rem.voxel_size=.0035*S;rem.use_smooth_shade=True
bpy.ops.object.modifier_apply(modifier=rem.name)
sm=cloth.modifiers.new('RelaxCloth','SMOOTH');sm.factor=.6;sm.iterations=3;bpy.ops.object.modifier_apply(modifier=sm.name)
dec=cloth.modifiers.new('SurfaceBudget','DECIMATE');dec.ratio=.18;bpy.ops.object.modifier_apply(modifier=dec.name)
cloth.vertex_groups.clear()
for v in cloth.data.vertices:
    co=v.co/S;x=abs(co.x);z=co.z;side='L' if co.x>0 else 'R'
    w=torso_weights(co)
    if x>.18 and z>1.0:
        armblend=max(0,min(1,(x-.18)/.08));t=max(0,min(1,(z-1.14)/.15))
        w={k:val*(1-armblend) for k,val in w.items()};w[side+'_UpperArm']=armblend*t;w[side+'_Forearm']=armblend*(1-t)
    for bn,value in w.items():
        if value>0:(cloth.vertex_groups.get(bn) or cloth.vertex_groups.new(name=bn)).add([v.index],value,'REPLACE')
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.uv.smart_project(island_margin=.015);bpy.ops.object.mode_set(mode='OBJECT')
parts.append(cloth)
# Общий иерархический deform rig, одна схема имён для обоих тел.
arm=bpy.data.armatures.new('DevGameRig_v1'); rig=bpy.data.objects.new('DevGameRig_v1',arm); bpy.context.collection.objects.link(rig)
bpy.context.view_layer.objects.active=rig; rig.select_set(True); bpy.ops.object.mode_set(mode='EDIT')
def bone(name,h,t,parent=None):
    b=arm.edit_bones.new(name); b.head=Vector(h)*S;b.tail=Vector(t)*S
    if parent:b.parent=arm.edit_bones[parent]
    bones[name]=(h,t,parent)
bone('Root',(0,0,0),(0,0,.15));bone('Hips',(0,0,.91),(0,0,1.04),'Root');bone('Spine',(0,0,1.04),(0,0,1.25),'Hips');bone('Chest',(0,0,1.25),(0,0,1.45),'Spine');bone('Neck',(0,0,1.45),(0,0,1.55),'Chest');bone('Head',(0,0,1.55),(0,0,1.78),'Neck')
for side,sg in [('L',1),('R',-1)]:
    shoulder=.195 if female else .216
    bone(side+'_Clavicle',(sg*.06,0,1.42),(sg*shoulder,0,1.408),'Chest')
    bone(side+'_UpperArm',(sg*shoulder,0,1.408),(sg*(shoulder+.11),-.005,1.20),side+'_Clavicle')
    bone(side+'_Forearm',(sg*(shoulder+.11),-.005,1.20),(sg*(shoulder+.20),-.020,.995),side+'_UpperArm')
    bone(side+'_Hand',(sg*(shoulder+.20),-.020,.995),(sg*(shoulder+.20),-.02,.88),side+'_Forearm')
    bone(side+'_Thigh',(sg*.095,0,.94),(sg*.095,-.008,.53),'Hips');bone(side+'_Shin',(sg*.095,-.008,.53),(sg*.095,0,.12),side+'_Thigh');bone(side+'_Foot',(sg*.095,0,.12),(sg*.095,-.15,.07),side+'_Shin');bone(side+'_Toe',(sg*.095,-.15,.07),(sg*.095,-.19,.05),side+'_Foot')
bpy.ops.object.mode_set(mode='OBJECT')
for ob in parts:
    mod=ob.modifiers.new('Deform','ARMATURE');mod.object=rig;ob.parent=rig
bpy.ops.object.select_all(action='DESELECT')
for ob in parts:ob.select_set(True)
bpy.context.view_layer.objects.active=parts[0];bpy.ops.object.join()
joined=bpy.context.object;joined.name=variant+'_ClothedBody';parts=[joined]
# Короткие пробные клипы: in-place, не модель игровой скорости/контакта стоп.
rig.animation_data_create()
for action_name,frames in [('Idle',48),('WalkProbe',24)]:
    action=bpy.data.actions.new(action_name); rig.animation_data.action=action
    for f in range(1,frames+2):
        phase=2*pi*(f-1)/frames
        for p in rig.pose.bones:p.rotation_mode='XYZ';p.rotation_euler=(0,0,0)
        if action_name=='Idle':rig.pose.bones['Chest'].rotation_euler.x=.012*sin(phase)
        else:
            for side,sign in [('L',1),('R',-1)]:
                rig.pose.bones[side+'_Thigh'].rotation_euler.x=.30*sin(phase)*sign
                rig.pose.bones[side+'_Shin'].rotation_euler.x=max(0,-sin(phase)*sign)*.40
                rig.pose.bones[side+'_UpperArm'].rotation_euler.x=-.18*sin(phase)*sign
        for p in rig.pose.bones:p.keyframe_insert('rotation_euler',frame=f,group=p.name)
    track=rig.animation_data.nla_tracks.new();track.name=action_name;track.strips.new(action_name,1,action)
rig.animation_data.action=None
for tr in rig.animation_data.nla_tracks:tr.mute=True
scene.frame_set(1)
# FBX содержит только персонажа/rig; студия не экспортируется.
bpy.ops.object.select_all(action='DESELECT');rig.select_set(True)
for ob in parts:ob.select_set(True)
bpy.context.view_layer.objects.active=rig
for tr in rig.animation_data.nla_tracks:tr.mute=False
bpy.ops.export_scene.fbx(filepath=str(OUT/(variant+'.fbx')),use_selection=True,object_types={'ARMATURE','MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,add_leaf_bones=False,bake_anim=True,bake_anim_use_nla_strips=True,bake_anim_use_all_actions=False,path_mode='RELATIVE')
for tr in rig.animation_data.nla_tracks:tr.mute=True
scene.frame_set(1)
# Студийный рендер реальной геометрии.
groundmat=material('studio_ground',(.16,.18,.19))
bpy.ops.mesh.primitive_plane_add(size=200);ground=bpy.context.object;ground.name='StudioOnly';ground.data.materials.append(groundmat)
world=scene.world or bpy.data.worlds.new('Studio');scene.world=world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs[0].default_value=(.18,.20,.23,1);world.node_tree.nodes['Background'].inputs[1].default_value=.4
for name,loc,power,size in [('Key',(-3,-4,5),500,4),('Fill',(3,-2,3),220,3),('Rim',(1,3,4),500,3)]:
    data=bpy.data.lights.new(name,'AREA');data.energy=power;data.shape='DISK';data.size=size;ob=bpy.data.objects.new(name,data);bpy.context.collection.objects.link(ob);ob.location=loc;ob.rotation_euler=(Vector((0,0,1))-ob.location).to_track_quat('-Z','Y').to_euler()
data=bpy.data.cameras.new('Camera');camera=bpy.data.objects.new('Camera',data);bpy.context.collection.objects.link(camera);scene.camera=camera
camera.location=(2.5,-4.7,2.05);camera.rotation_euler=(Vector((0,0,.92*S))-camera.location).to_track_quat('-Z','Y').to_euler();data.type='ORTHO';data.ortho_scale=2.13
scene.render.engine='CYCLES';scene.cycles.samples=24;scene.cycles.use_denoising=True;scene.render.resolution_x=1000;scene.render.resolution_y=1100;scene.render.resolution_percentage=100
scene.render.image_settings.file_format='PNG';scene.render.filepath=str(OUT/(variant+'_render.png'))
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/(variant+'.blend')))
bpy.ops.render.render(write_still=True)
report={'variant':variant,'height_m':height,'bounds_note':'Точный размер с волосами — в verification.json','mesh_objects':len(parts),'vertices':sum(len(o.data.vertices) for o in parts),'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in parts),'bones':len(bones),'uv_missing':[o.name for o in parts if not o.data.uv_layers],'unweighted_vertices':sum(sum(not v.groups for v in o.data.vertices) for o in parts),'clips':['Idle','WalkProbe'],'limitations':['WalkProbe — диагностический тест, не готовая игровая ходьба','Пальцы привязаны к Hand, отдельных цепочек нет','LOD не созданы','Unity import и независимый QA не выполнены','Лицо, волосы, крой и полный PBR требуют дальнейшей художественной проверки']}
(OUT/'author-check.json').write_text(json.dumps(report,indent=2))
print('CHARACTER_RESULT',json.dumps(report))
