"""Подготавливает отдельный авторский исходник v2, не меняя frozen v1."""
from pathlib import Path
p=Path('work/visual-slice-characters/v2/build_characters.py');s=p.read_text().replace("OUT=ROOT/'v1'/variant","OUT=ROOT/'v2'/variant")
s=s.replace('import bpy, bmesh, math, json, sys','import bpy, bmesh, math, json, sys\nimport numpy as np')
a=s.index('def material(');b=s.index("skin=material",a)
s=s[:a]+'''def material(name,color,rough=.7):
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
        weave=np.sin(2*pi*110*xx)*np.sin(2*pi*110*yy)
        twill=np.sin(2*pi*(75*xx+75*yy))
        h=.32*weave+.15*twill+.055*noise
        variation=.08*weave+.045*twill+.045*coarse+.025*noise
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
    dy,dx=np.gradient(h); normal=np.stack([-dx*9,-dy*9,np.ones_like(xx)],axis=-1)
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
''' + s[b:]
s=s.replace("(.49,.30,.21),.56","(.56,.39,.29),.58").replace("(.12,.145,.16)","(.145,.165,.18)").replace("(.15,.085,.045),.58","(.18,.105,.058),.56")
# Удаляем универсальный ripple и делаем UV локально относительно каждого кольца.
s=s.replace('ripple=1+.013*sin(j*5+k*1.8)','ripple=1')
s=s.replace('return mesh(name,vs,fs,mat,bone)\n\ndef ellipsoid', '''ob=mesh(name,vs,fs,mat,bone)
    for poly in ob.data.polygons:
        js=[ob.data.loops[li].vertex_index%n for li in poly.loop_indices]
        seam_cross=0 in js and n-1 in js
        for li in poly.loop_indices:
            idx=ob.data.loops[li].vertex_index;u=(idx%n)/n
            if seam_cross and idx%n==0:u=1
            ob.data.uv_layers.active.data[li].uv=(u,(idx//n)/(len(rows)-1))
    return ob

def ellipsoid''')
a=s.index("waist=.145");b=s.index("for side,sg",a)
s=s[:a]+'''waist=.162 if female else .183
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
            result.append(tuple(v))
    return result+[rows[-1]]
jacket_ob=rings('Jacket_shell',dense_rows(jacket_rows),jacket,torso_weights,64)
for v in jacket_ob.data.vertices:
    x,y,z=v.co/S
    fold=.0017*sin(z*100+x*32)*math.exp(-((z-.98)/.11)**2)+.0012*sin(z*90-x*25)*math.exp(-((z-1.23)/.12)**2)
    v.co.y+=fold*S
rings('Neck',dense_rows([(0,.017,1.45,.049 if female else .054,.048),(0,.015,1.52,.046 if female else .052,.047),(0,.012,1.58,.048 if female else .054,.05)]),skin,'Neck',48)
# Стоячий открытый воротник с реальными внутренним и внешним краями.
rings('Collar',[(0,.012,1.465,.073,.066),(0,.012,1.505,.065,.060),(0,.012,1.505,.061,.056),(0,.012,1.465,.069,.062)],jacket,'Neck',48)
''' +s[b:]
# Уменьшаем верх брюк: не приходится расширять куртку ради пересечения.
s=s.replace("hip[0],0,.91,.098,.112","hip[0],0,.91,.084,.095").replace(".095*sg,0,.88,.105,.11",".095*sg,0,.88,.087,.098")
a=s.index('    shoulder=.212');b=s.index('    # Нагрудные карманы',a)
s=s[:a]+'''    shoulder=.195 if female else .216
    # Рукав построен сечениями поперёк оси руки; исчезает ступенька старых горизонтальных колец.
    sleeve_path=[(sg*(shoulder-.035),.008,1.414,.073,.083),(sg*(shoulder+.02),.005,1.37,.072,.078),
        (sg*(shoulder+.07),0,1.28,.063,.070),(sg*(shoulder+.11),-.005,1.20,.061,.065),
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
''' +s[b:]
# Убираем пухлые карманы; используем плоские коробчатые тканевые панели с клапаном.
a=s.index('    # Нагрудные карманы');b=s.index('# Центральная планка',a)
s=s[:a]+'''    def patch(name,x0,z0,w,h,y,mat,bone,depth=.004):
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
''' +s[b:]
s=s.replace(".078,.145", ".062,.132").replace(".079,.145", ".063,.132").replace(".076,.137", ".062,.127").replace(".065,.087", ".056,.084").replace(".062,.066", ".052,.060").replace(".064,.066", ".054,.060")
s=s.replace(".08,.148", ".064,.134").replace(".082,.149", ".065,.135").replace(".08,.146", ".064,.133")
s=s.replace(".20*cos(a),.128*sin(a),.92", ".204*cos(a),.008+.139*sin(a),.915")
# Новый лицевой профиль — единая поверхность с переносицей/скулами/челюстью.
a=s.index('# Голова:');b=s.index('# Общий иерархический',a)
s=s[:a]+'''# Голова и лицо строятся непрерывной поверхностью, не наложенными шариками.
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
        delta-=.018*gauss(x,z,0,1.679,.010,.026)+.035*gauss(x,z,0,1.653,.013,.011)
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
    ellipsoid('Eye',(ex,-.065,ez),(.0135,.007,.0065),white,'Head',32,16)
    ellipsoid('Iris',(ex,-.0719,ez),(.0054,.001,.0054),iris,'Head',24,12)
    lidvs=[]
    for outer in [False,True]:
        for j in range(48):
            a=j*2*pi/48;rx=.018 if outer else .0135;rz=.010 if outer else .0058
            lidvs.append((ex+rx*cos(a),-.066 if outer else -.0725,ez+rz*sin(a)))
    lidfs=[(j,(j+1)%48,48+(j+1)%48,48+j) for j in range(48)]
    mesh('Eyelids',lidvs,lidfs,skin,'Head')
    tube('Eyebrow',[(sg*.014,-.069,1.706),(sg*.030,-.074,1.711),(sg*.047,-.064,1.708)],.0016,hair,'Head',8)
    # Ушная раковина с завитком и внутренней складкой, меньший вылет.
    earx=sg*(.074 if female else .080)
    ellipsoid('EarBase',(earx,.012,1.663),(.008,.015,.027),skin,'Head',24,16)
    tube('EarHelix',[(earx+sg*.006,.012+.014*cos(a),1.663+.026*sin(a)) for a in [i*2*pi/40 for i in range(41)]],.003,skin,'Head',8)
    tube('EarAntihelix',[(earx+sg*.009,.012+.007*cos(a),1.664+.016*sin(a)) for a in [-1.7+i*3.7/20 for i in range(21)]],.0018,skin,'Head',8)
    ellipsoid('Nostril',(sg*.011,-.085,1.645),(.0035,.002,.002),iris,'Head',12,8)
lip=material('lips',(.49,.285,.23),.58)
# Тонкие губы с мягкой линией рта без выпирающей трубки.
tube('UpperLip',[(-.022,-.065,1.621),(-.010,-.071,1.623),(0,-.073,1.622),(.010,-.071,1.623),(.022,-.065,1.621)],.0017,lip,'Head',8)
tube('LowerLip',[(-.020,-.066,1.618),(0,-.073,1.616),(.020,-.066,1.618)],.0020,lip,'Head',8)
# Шапка волос следует поверхности черепа, линия роста имеет виски и затылок.
hvs=[];hn=96;hm=24
for k in range(hm+1):
    t=k/hm
    for j in range(hn):
        a=2*pi*j/hn;front=max(0,-sin(a));end=1.57-.52*front+.10*abs(cos(a))
        ph=.02+(end-.02)*t
        x=(.077 if female else .083)*sin(ph)*cos(a);y=.023+.087*sin(ph)*sin(a);z=1.704+.102*cos(ph)
        z+=.0012*sin(j*1.8+k*.9);hvs.append((x,y,z))
hfs=[]
for k in range(hm):
    for j in range(hn):hfs.append((k*hn+j,k*hn+(j+1)%hn,(k+1)*hn+(j+1)%hn,(k+1)*hn+j))
ho=mesh('HairScalp',hvs,hfs,hair,'Head')
for poly in ho.data.polygons:
    for li in poly.loop_indices:
        idx=ho.data.loops[li].vertex_index;ho.data.uv_layers.active.data[li].uv=((idx%hn)/hn,(idx//hn)/hm)
for j in range(30):
    a=j*2*pi/30;points=[]
    for i in range(16):
        ph=.20+i*.065;aa=a+.15*sin(ph)
        points.append(((.078 if female else .084)*sin(ph)*cos(aa),.023+.088*sin(ph)*sin(aa),1.704+.103*cos(ph)))
    tube('HairLocks',points,.0009,hair,'Head',6)
if female:
    ellipsoid('HairTie',(0,.101,1.70),(.018,.018,.019),hair,'Head',24,12)
    tube('Ponytail',[(0,.103,1.70),(.004,.134,1.675),(.008,.146,1.635),(.005,.137,1.59)],.019,hair,'Head',24)
''' +s[b:]
# Rig v2 сохраняет имена/иерархию, rest arm lengths согласованы с новой геометрией.
s=s.replace('shoulder=.212 if female else .238','shoulder=.195 if female else .216')
s=s.replace("shoulder+.14","shoulder+.11").replace("shoulder+.25","shoulder+.20").replace("shoulder+.26","shoulder+.20")
s=s.replace("(sg*(shoulder+.11),0,1.20)","(sg*(shoulder+.11),-.005,1.20)")
s=s.replace("(sg*(shoulder+.20),-.012,.99)","(sg*(shoulder+.20),-.020,.995)")
# Исходник больше не приписывает прототипу качество готовой модели.
s=s.replace("'Procedural first model; facial likeness and tailoring require further refinement'","'Лицо, волосы, крой и полный PBR требуют дальнейшей художественной проверки'")
p.write_text(s)
