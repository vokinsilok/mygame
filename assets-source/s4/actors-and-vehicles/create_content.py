"""Editable original S4 models. Blender 4.5 LTS; metres, -Y forward / Z up.

Generates actual connected skinned anatomy, actions and detailed separate vehicle
parts. This is an authoring source, never an active Unity scene generator.
Run only from the isolated source directory with Blender --background --threads 2.
"""
import bpy, math, json, hashlib, random, sys, os, time
from mathutils import Vector,Quaternion
from pathlib import Path
from mathutils.noise import noise_vector

BASE=Path(__file__).resolve().parent
WORK=BASE.parents[2]/'work/s4-integration/content-production'
WORK.mkdir(parents=True,exist_ok=True)
for sub in ['actors','vehicles','materials','previews']:(BASE/sub).mkdir(exist_ok=True)
random.seed(21112026)
START=time.monotonic()
CAT=[]

def P(p): return Vector((p[0],-p[2],p[1])) # logical Unity x/y/z -> author x/-y/z
def V(p): return [round(p.x,5),round(p.z,5),round(-p.y,5)]
def clear():
    # Hidden LOD objects must also be removed. select_all omits hidden objects.
    for ob in list(bpy.data.objects):bpy.data.objects.remove(ob,do_unlink=True)
    for d in list(bpy.data.actions):bpy.data.actions.remove(d)
    for d in list(bpy.data.meshes):
        if d.users==0:bpy.data.meshes.remove(d)
    bpy.context.scene.unit_settings.system='METRIC';bpy.context.scene.unit_settings.scale_length=1
    bpy.context.scene.render.fps=24
def empty(name,loc=(0,0,0),parent=None):
    o=bpy.data.objects.new(name,None);bpy.context.collection.objects.link(o);o.location=P(loc);o.parent=parent
    o.empty_display_size=.12;return o

def texture(name,c,kind):
    path=BASE/'materials'/f'{name}_BaseColor.png'
    if path.exists():return bpy.data.images.load(str(path),check_existing=True)
    n=256;im=bpy.data.images.new(name,n,n,alpha=False);pixels=[]
    for y in range(n):
        for x in range(n):
            u=x/n;v=y/n
            a=noise_vector(Vector((u*9,v*9,3.2))).x
            b=noise_vector(Vector((u*70,v*70,1.2))).y
            grain=.90+.12*a+.035*b
            if kind=='hide':grain+=.035*math.sin(u*145+v*18+a*4)
            if kind=='paint' and a>.22:
                t=min(1,(a-.22)*3);rgb=[c[i]*(1-t)+(.26,.12,.055)[i]*t for i in range(3)]
            else:rgb=c
            if kind=='cloth':grain+=.025*((x%4<2)+(y%4<2)-1)
            pixels.extend([max(0,min(1,k*grain)) for k in rgb]+[1])
    im.pixels.foreach_set(pixels);im.filepath_raw=str(path);im.file_format='PNG';im.save();bpy.data.images.remove(im)
    return bpy.data.images.load(str(path),check_existing=True)
def mat(name,color,kind='plain',rough=.7,metal=0,alpha=1):
    m=bpy.data.materials.get(name)
    if m:return m
    m=bpy.data.materials.new(name);m.use_nodes=True;m.diffuse_color=(*color,alpha)
    bs=m.node_tree.nodes.get('Principled BSDF');bs.inputs['Base Color'].default_value=(*color,alpha)
    bs.inputs['Roughness'].default_value=rough;bs.inputs['Metallic'].default_value=metal;bs.inputs['Alpha'].default_value=alpha
    if kind!='plain':
        tex=m.node_tree.nodes.new('ShaderNodeTexImage');tex.image=texture(name,color,kind)
        m.node_tree.links.new(tex.outputs['Color'],bs.inputs['Base Color'])
        bump=m.node_tree.nodes.new('ShaderNodeBump');bump.inputs['Strength'].default_value=.14;bump.inputs['Distance'].default_value=.025
        m.node_tree.links.new(tex.outputs['Color'],bump.inputs['Height']);m.node_tree.links.new(bump.outputs['Normal'],bs.inputs['Normal'])
    if alpha<1:
        m.surface_render_method='DITHERED';bs.inputs['Transmission Weight'].default_value=.18
    return m

M={
 'hide':mat('Hide_Ashen',(.26,.23,.19),'hide'),
 'brown':mat('Hide_Umber',(.26,.15,.095),'hide'),
 'pale':mat('Hide_Pallid',(.45,.37,.30),'hide'),
 'dark':mat('Hide_Charcoal',(.095,.11,.11),'hide'),
 'red':mat('Tissue_Marrow',(.26,.065,.055),'hide'),
 'bone':mat('Keratin_Bone',(.57,.49,.32),'hide'),
 'claw':mat('Keratin_Dark',(.085,.065,.045),'plain',.4),
 'eye':mat('Eye_Amber',(.62,.28,.035),'plain',.18),
 'psy':mat('Mineral_Psi',(.13,.33,.33),'plain',.28,.3),
 'cloth':mat('Cloth_Olive',(.16,.18,.115),'cloth'),
 'coat':mat('Cloth_WornGrey',(.15,.16,.15),'cloth'),
 'rubber':mat('Rubber',(.028,.033,.032),'hide',.9),
 'steel':mat('Steel_Dark',(.13,.16,.17),'paint',.37,.65),
 'bright':mat('Steel_Edge',(.35,.38,.37),'plain',.3,.75),
 'paint':mat('Paint_BoneWhite',(.55,.53,.44),'paint',.58,.2),
 'olive':mat('Paint_ServiceOlive',(.20,.24,.16),'paint',.62,.2),
 'blue':mat('Paint_RiverBlue',(.10,.27,.29),'paint',.6,.2),
 'glass':mat('Glass_Smoke',(.13,.24,.25),'plain',.13,.1,.24),
 'lamp':mat('Lamp_Warm',(.77,.63,.33),'plain',.15),
 'stop':mat('Lamp_Red',(.45,.045,.025),'plain',.25),
}

def pbr(name,setname,rough=.7,metal=0):
    m=bpy.data.materials.new(name);m.use_nodes=True;bs=m.node_tree.nodes.get('Principled BSDF')
    bs.inputs['Roughness'].default_value=rough;bs.inputs['Metallic'].default_value=metal
    for kind,socket in [('BaseColor','Base Color'),('Roughness','Roughness'),('Metallic','Metallic'),('NormalGL',None)]:
        path=BASE/'materials'/'pbr'/f'{setname}_{kind}.png'
        node=m.node_tree.nodes.new('ShaderNodeTexImage');node.image=bpy.data.images.load(str(path),check_existing=True);node.label=kind
        if kind!='BaseColor':node.image.colorspace_settings.name='Non-Color'
        if socket:m.node_tree.links.new(node.outputs['Color'],bs.inputs[socket])
        else:
            normal=m.node_tree.nodes.new('ShaderNodeNormalMap');normal.inputs['Strength'].default_value=.65
            m.node_tree.links.new(node.outputs['Color'],normal.inputs['Color']);m.node_tree.links.new(normal.outputs['Normal'],bs.inputs['Normal'])
    return m
M['dogfur']=pbr('DogFur_PBR','DogFur');M['dogskin']=pbr('DogSkin_PBR','DogSkin')
M['paint']=pbr('BodyPaint_PBR','CarPaint',.43,.18);M['rubber']=pbr('TyreRubber_PBR','RubberTyre',.88)
M['pale']=pbr('PallidSkin_PBR','MutantPallid');M['hide']=pbr('AshenSkin_PBR','MutantAsh');M['brown']=pbr('UmberCoat_PBR','FeralUmber')

def uv_project(ob,scale=1.4,fur=False):
    uv=ob.data.uv_layers.active or ob.data.uv_layers.new(name='UVMap')
    for poly in ob.data.polygons:
        n=poly.normal;ax=max(range(3),key=lambda i:abs(n[i]))
        for li in poly.loop_indices:
            p=ob.data.vertices[ob.data.loops[li].vertex_index].co
            if fur:uv.data[li].uv=(-p.y*scale,p.z*scale+p.x*.4)
            else:
                a,b=(p.y,p.z) if ax==0 else (p.x,p.z) if ax==1 else (p.x,p.y)
                uv.data[li].uv=(a*scale,b*scale)

def mesh(name,verts,faces,material,parent=None):
    me=bpy.data.meshes.new(name);me.from_pydata([P(v) for v in verts],[],faces);me.update()
    ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob);ob.parent=parent
    if material:me.materials.append(material)
    uv=me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        poly.use_smooth=True
        for li in poly.loop_indices:
            p=me.vertices[me.loops[li].vertex_index].co
            uv.data[li].uv=((p.x*.7-p.y*.21)%1,(p.z*.7-p.y*.39)%1)
    return ob
def box(name,loc,size,material,parent=None,bevel=.015):
    x,y,z=loc;a,b,c=[k*.5 for k in size]
    verts=[(x+i*a,y+j*b,z+k*c) for i,j,k in [(-1,-1,-1),(-1,-1,1),(-1,1,1),(-1,1,-1),(1,-1,-1),(1,-1,1),(1,1,1),(1,1,-1)]]
    ob=mesh(name,verts,[(0,1,2,3),(4,7,6,5),(0,4,5,1),(3,2,6,7),(0,3,7,4),(1,5,6,2)],material,parent)
    if bevel:
        m=ob.modifiers.new('ManufacturedEdge','BEVEL');m.width=bevel;m.segments=3;m.harden_normals=True
        bpy.context.view_layer.objects.active=ob;ob.select_set(True);bpy.ops.object.modifier_apply(modifier=m.name);ob.select_set(False)
        norm=ob.modifiers.new('PanelNormals','WEIGHTED_NORMAL');norm.keep_sharp=True;norm.weight=50
        bpy.context.view_layer.objects.active=ob;bpy.ops.object.modifier_apply(modifier=norm.name)
    return ob
def tube(name,points,radii,material,parent=None,sides=10,ellipse=None,rough=0):
    verts=[];faces=[]
    for k,q in enumerate(points):
        p=Vector(q);t=Vector(points[min(k+1,len(points)-1)])-Vector(points[max(0,k-1)])
        t.normalize();ref=Vector((0,1,0)) if abs(t.y)<.85 else Vector((0,0,1));u=t.cross(ref).normalized();v=t.cross(u).normalized()
        rr=radii[k];rx,ry=(rr,rr) if isinstance(rr,(float,int)) else rr
        for j in range(sides):
            a=j*math.tau/sides;w=1+rough*math.sin(j*7.8+k*1.7)
            verts.append(tuple(p+u*math.cos(a)*rx*w+v*math.sin(a)*ry*w))
    for k in range(len(points)-1):
        for j in range(sides):a=k*sides+j;b=k*sides+(j+1)%sides;faces.append((a,b,b+sides,a+sides))
    faces.extend([tuple(range(sides-1,-1,-1)),tuple((len(points)-1)*sides+j for j in range(sides))])
    return mesh(name,verts,faces,material,parent)
def loft(name,sections,material,parent=None,sides=16):
    # sections: longitudinal z, centre height y, width radius x, height radius y.
    vv=[];ff=[]
    for k,(z,y,rx,ry) in enumerate(sections):
        for j in range(sides):
            a=j*math.tau/sides
            vv.append((rx*math.cos(a),y+ry*math.sin(a),z))
    for k in range(len(sections)-1):
        for j in range(sides):a=k*sides+j;b=k*sides+(j+1)%sides;ff.append((a,b,b+sides,a+sides))
    ff.extend([tuple(range(sides-1,-1,-1)),tuple((len(sections)-1)*sides+j for j in range(sides))])
    return mesh(name,vv,ff,material,parent)
def shifted(ob,offset):
    ob.location+=P(offset);return ob
def join(obs,name):
    bpy.ops.object.select_all(action='DESELECT')
    for o in obs:o.select_set(True)
    bpy.context.view_layer.objects.active=obs[0];bpy.ops.object.join();o=obs[0];o.name=name
    bpy.ops.object.transform_apply(location=True,rotation=True,scale=True);return o
def remesh(ob,voxel):
    bpy.context.view_layer.objects.active=ob
    mo=ob.modifiers.new('ConnectedAnatomy','REMESH');mo.mode='VOXEL';mo.voxel_size=voxel;mo.use_smooth_shade=True
    bpy.ops.object.modifier_apply(modifier=mo.name)
    sm=ob.modifiers.new('SurfaceRelax','SMOOTH');sm.factor=.55;sm.iterations=3;bpy.ops.object.modifier_apply(modifier=sm.name)
    # Cylindrical UV; editable and supplied textures import without procedural nodes.
    uv=ob.data.uv_layers.new(name='UVMap')
    for p in ob.data.polygons:
        p.use_smooth=True
        for li in p.loop_indices:
            v=ob.data.vertices[ob.data.loops[li].vertex_index].co
            uv.data[li].uv=((math.atan2(v.x,v.z)+math.pi)/math.tau,(v.z*.73-v.y*.31)%1)
    return ob
def rig_create(name,bones,parent):
    ar=bpy.data.armatures.new('Skeleton');rig=bpy.data.objects.new('Armature',ar);bpy.context.collection.objects.link(rig);rig.parent=parent
    bpy.context.view_layer.objects.active=rig;rig.select_set(True);bpy.ops.object.mode_set(mode='EDIT')
    for key,a,b,par in bones:
        bone=ar.edit_bones.new(key);bone.head=P(a);bone.tail=P(b)
        if (bone.head-bone.tail).length<.001:bone.tail.z+=.05
        if par:bone.parent=ar.edit_bones[par]
    bpy.ops.object.mode_set(mode='OBJECT');rig.select_set(False);return rig
def skin(ob,rig,bones,only=None):
    ob.parent=rig
    if only:
        vg=ob.vertex_groups.new(name=only);vg.add(list(range(len(ob.data.vertices))),1,'REPLACE')
    else:
        deform=[b for b in bones if b[0] not in ['Root','AimPivot']]
        for b in deform:ob.vertex_groups.new(name=b[0])
        for v in ob.data.vertices:
            p=ob.matrix_world@v.co;d=[]
            for key,a,b,pa in deform:
                a=P(a);b=P(b);ab=b-a;t=max(0,min(1,(p-a).dot(ab)/max(.00001,ab.length_squared)))
                dist=(p-(a+ab*t)).length;d.append((dist,key))
            d.sort();d=d[:3];ws=[1/max(.035,x[0])**4 for x in d];s=sum(ws)
            for (_,key),w in zip(d,ws):ob.vertex_groups[key].add([v.index],w/s,'REPLACE')
    mod=ob.modifiers.new('Skin','ARMATURE');mod.object=rig;return ob

ACTORS=[
 ('blind-dog','Слепой пёс','quad',.9,1.45,.27,'brown'),
 ('flesh','Плоть','quad',1.1,1.65,.53,'pale'),
 ('boar','Кабан','quad',1.2,1.9,.46,'brown'),
 ('tushkano','Тушкан','quad',.3,.43,.11,'hide'),
 ('rat','Крыса','quad',.2,.43,.09,'dark'),
 ('snork','Снорк','crouch',1.1,1.1,.32,'hide'),
 ('bloodsucker','Кровосос','human',1.9,.6,.32,'pale'),
 ('psy-dog','Пси-пёс','quad',1.1,1.65,.34,'dark'),
 ('bayun','Кот-баюн','quad',.8,1.25,.23,'dark'),
 ('horned-elk','Рогатый мутант-лось','quad',2.5,2.7,.49,'brown'),
 ('zombified-stalker','Зомбированный сталкер','human',1.8,.5,.29,'pale'),
 ('burer','Бюрер','human',1.3,.6,.40,'pale'),
 ('controller','Контроллер','human',1.9,.6,.32,'pale'),
 ('poltergeist','Полтергейст','hover',1.2,1.0,.43,'psy'),
 ('chimera','Химера','quad',1.7,2.65,.54,'hide'),
 ('pseudogiant','Псевдогигант','human',3.0,1.5,.95,'hide')]

def actor_build(spec):
    key,label,kind,h,length,w,mt=spec;clear();root=empty(key);root['profile_key']=key
    bones=[('Root',(0,0,0),(0,.1,0),None)];parts=[];details=[];H=h
    if key=='blind-dog':mt='dogfur'
    def bn(n,a,b,p):bones.append((n,a,b,p))
    def bodytube(n,ps,rs,s=12):
        ob=tube(n,ps,rs,M[mt],sides=s,rough=.035);parts.append(ob);return ob
    def det(n,ps,rs,ma,bone='Head',sides=8):
        if key=='blind-dog' and ma in ['hide','brown']:ma='dogskin'
        ob=tube(n,ps,rs,M[ma],sides=sides);details.append((ob,bone));return ob
    def tooth(loc,scale=.07,bone='Head'):
        x,y,z=loc;det('Fang',[(x,y,z),(x,y-scale,z+.025)],[scale*.32,.002],'bone',bone,6)
    if kind=='quad':
        tall=key=='horned-elk';low=key in ['flesh','boar'];cat=key=='bayun';rodent=key in ['rat','tushkano']
        yc=h*(.58 if low else .52 if rodent else .64);yr=h*(.31 if low else .20)
        z0=-length*.32;z1=length*.25
        sections=[(-length*.46,yc,w*.48,yr*.65),(-length*.33,yc,w*.95,yr),(-length*.1,yc,w,yr*.95),(length*.16,yc+.03*h,w*1.05,yr*1.12),(length*.31,yc+.05*h,w*.70,yr*.83)]
        if key=='blind-dog':sections=[(-length*.46,h*.69,w*.56,h*.12),(-length*.32,h*.69,w*.86,h*.17),(-length*.11,h*.72,w*.60,h*.11),(length*.12,h*.64,w*.93,h*.25),(length*.30,h*.66,w*.79,h*.22)]
        if key=='chimera':sections=[(z,y+(z/length)*.28*h,rx,ry*1.22) for z,y,rx,ry in sections]
        parts.append(loft('Torso',sections,M[mt]))
        neckbase=(0,yc+.04*h,length*.20);head=(0,h*(.79 if not tall else .83),length*.43)
        necktop=(0,head[1],head[2]-.08*length)
        bodytube('Neck',[neckbase,necktop],[w*.68,w*.49])
        headscale=.14*h if key=='blind-dog' else .25*h if not rodent else .19*h
        muzzle=.49 if cat else .68 if rodent else .63 if key=='flesh' else .94 if key=='boar' else 1
        skull=[(0,0,w*.60,headscale*.75),(.16*length*muzzle,.02*h,w*(.66 if cat or key=='flesh' else .60),headscale),(.28*length*muzzle,-.055*h,w*(.42 if low else .35),headscale*.50),(.34*length*muzzle,-.07*h,w*(.40 if low else .24),headscale*.30)]
        parts.append(shifted(loft('Skull',skull,M[mt]),(0,head[1],head[2]-.10*length)))
        bn('Pelvis',(0,yc,z0),(0,yc,-.02*length),'Root');bn('Spine',(0,yc,-.02*length),(0,yc+.03*h,z1),'Pelvis');bn('Neck',neckbase,necktop,'Spine');bn('Head',necktop,(0,head[1],head[2]+.24*length),'Neck')
        headtip=head[2]+(.34*muzzle-.10)*length
        for side,sgn in [('L',-1),('R',1)]:
            for where,z,parent in [('Front',length*.20,'Spine'),('Hind',-length*.31,'Pelvis')]:
                x=sgn*w*.68;hip=(x,yc*.92,z)
                hopping=key=='tushkano'
                knee=(x*1.08,h*(.43 if hopping and where=='Hind' else .30),z+(-.23 if hopping and where=='Hind' else -.11 if where=='Hind' else .02)*length)
                ankle=(x*1.04,h*(.28 if hopping and where=='Front' else .095),z+(.02 if where=='Hind' else -.04)*length)
                paw=(x*1.04,h*(.26 if hopping and where=='Front' else .06),z+(.24 if hopping and where=='Hind' else .07)*length)
                rad=w*(.51 if hopping and where=='Hind' else .24 if hopping else .39 if low else .27 if not tall else .24)
                if key=='blind-dog':
                    hip=(x,h*.69,z);knee=(x*1.08,h*.36,z+(.12 if where=='Hind' else -.07)*length)
                    ankle=(x*1.04,h*.105,z+(-.11 if where=='Hind' else .02)*length);paw=(x*1.04,h*.055,z+(-.045 if where=='Hind' else .07)*length)
                    bodytube(where+side,[hip,(hip[0],h*.54,z+(.08 if where=='Hind' else -.03)*length),knee,ankle,paw],[rad*1.38,rad*1.2,rad*.80,rad*.40,rad*.65])
                    for digit in [-1.5,-.5,.5,1.5]:
                        tx=paw[0]+digit*.027*h
                        bodytube('Toe',[(tx,paw[1],paw[2]-.015*length),(tx,h*.04,paw[2]+.060*length)],[.026*h,.020*h],10)
                else:bodytube(where+side,[hip,knee,ankle,paw],[rad,rad*.72,rad*.42,rad*.65])
                bn(f'{where}Upper.{side}',hip,knee,parent);bn(f'{where}Lower.{side}',knee,ankle,f'{where}Upper.{side}');bn(f'{where}Foot.{side}',ankle,(paw[0],paw[1],paw[2]+.08*length),f'{where}Lower.{side}')
                for toe in [-1,0,1]:
                    tx=paw[0]+toe*rad*.46
                    det('Claw',[(tx,paw[1],paw[2]+.02*length),(tx,paw[1]*.6,paw[2]+.09*length)],[rad*.18,.002],'claw',f'{where}Foot.{side}',6)
            eye=(sgn*w*.49,head[1]+headscale*.22,head[2]+.11*length*muzzle)
            det('OrbitalRidge',[(eye[0]*1.05,eye[1]+.035*h,eye[2]-.06*length),(eye[0],eye[1]+.04*h,eye[2]+.045*length)],[.035*h,.022*h],'hide')
            det('Eye',[(eye[0],eye[1],eye[2]),(eye[0]*1.02,eye[1],eye[2]+.024*h)],[.028*h,.023*h], 'claw' if key=='blind-dog' else 'psy' if key=='psy-dog' else 'eye',sides=10)
            earH=h*(.31 if key=='tushkano' else .22 if cat else .11)
            e=(sgn*w*.5,head[1]+headscale*.68,head[2]-.025*length)
            ear=mesh('Pinna',[(e[0]-.055*h,e[1],e[2]),(e[0]+.055*h,e[1],e[2]),(e[0]+sgn*.04*h,e[1]+earH,e[2]-.04*h),(e[0],e[1]+.05*h,e[2]-.025*h)],[(0,1,2),(2,1,3),(0,2,3),(1,0,3)],M[mt]);details.append((ear,'Head'))
            if key in ['boar','flesh']:
                det('LowerTusk',[(sgn*w*.38,head[1]-.10*h,headtip-.04*length),(sgn*w*.62,head[1]-.08*h,headtip+.04*length),(sgn*w*.59,head[1]+.07*h,headtip+.02*length)],[.048*h,.029*h,.002],'bone')
            if key=='horned-elk':
                base=(sgn*w*.45,head[1]+.15*h,head[2]);fork=(sgn*.40*h,head[1]+.42*h,head[2]-.10*h)
                det('AntlerBeam',[base,(sgn*.27*h,head[1]+.33*h,head[2]-.07*h),fork],[.045*h,.027*h,.008*h],'bone')
                for j in range(4):
                    a=(sgn*(.19+.07*j)*h,head[1]+(.28+.045*j)*h,head[2]-.07*h)
                    det('AntlerTine',[a,(a[0]+sgn*.05*h,a[1]+(.12+.018*j)*h,a[2]+.06*h)],[.023*h,.002],'bone')
            for t in range(3):tooth((sgn*w*.25,head[1]-.05*h,headtip-.10*length+t*.05*length),.045*h)
        det('Nose',[(0,head[1]-.045*h,headtip-.005*length),(0,head[1]-.05*h,headtip+.025*length)],[(w*.27,.035*h),(w*.24,.03*h)],'claw',sides=10)
        if key=='blind-dog':
            # Continuous lower jaw and a dark recessed mouth with two real rows of teeth.
            det('LowerJaw',[(0,head[1]-.17*h,head[2]+.045*length),(0,head[1]-.19*h,headtip-.045*length),(0,head[1]-.16*h,headtip+.005*length)],[(w*.40,.035*h),(w*.29,.025*h),(w*.21,.02*h)],'dogskin')
            for sg in [-1,1]:
                det('MouthRecess',[(sg*w*.33,head[1]-.125*h,head[2]+.07*length),(sg*w*.29,head[1]-.14*h,headtip)],[.020*h,.012*h],'claw')
                det('Nostril',[(sg*w*.15,head[1]-.045*h,headtip+.025*length),(sg*w*.20,head[1]-.04*h,headtip+.032*length)],[.013*h,.011*h],'claw')
                for j in range(6):
                    z=headtip-.02*length-j*.025*length;tooth((sg*w*.28,head[1]-.11*h,z),(.05 if j==3 else .026)*h)
                for j in range(4):
                    # Subtle oblique rib ridges and shoulder muscles, not dorsal spikes.
                    z=-.02*length+j*.043*length
                    bodytube('RibRidge',[(sg*w*.68,h*.63,z),(sg*w*.75,h*.77,z-.01*length)],[.017*h,.012*h],10)
                bodytube('Scapula',[(sg*w*.62,h*.60,length*.15),(sg*w*.72,h*.77,length*.21),(sg*w*.55,h*.85,length*.15)],[.075*h,.073*h,.045*h],12)
            # Small short fur tufts around withers / rump break the silhouette.
            for j in range(46):
                z=-.35*length+j*.014*length;sg=-1 if j%2 else 1;x=sg*w*(.35+.15*math.sin(j*2.4))
                a,b=next((a,b) for a,b in zip(sections,sections[1:]) if a[0]<=z<=b[0]);t=(z-a[0])/(b[0]-a[0]);yc0=a[1]*(1-t)+b[1]*t;rx=a[2]*(1-t)+b[2]*t;ry=a[3]*(1-t)+b[3]*t
                y=yc0+ry*math.sqrt(max(0,1-(x/rx)**2))-.008*h
                tuft=mesh('CoatTuft',[(x,y,z),(x+sg*.012*h,y+.013*h,z-.02*h),(x,y+.004*h,z-.033*h)],[(0,1,2)],M['dogfur']);details.append((tuft,'Spine'))
        tailps=[(0,yc,-length*.41),(0,yc-.08*h,-length*.63),(.08*h,yc-.18*h,-length*(1.04 if rodent or cat else .77))]
        bodytube('Tail',tailps,[w*.22,w*.13,.008*h]);bn('Tail',tailps[0],tailps[-1],'Pelvis')
        if key=='flesh':
            for j in range(5):
                x=(-.35+j*.175)*w;det('DermalNodule',[(x,yc+yr*.82,-length*.1),(x,yc+yr+.05*h,-length*.1)],[.07*h,.03*h],'red','Spine')
        if key in ['psy-dog','boar','chimera']:
            for j in range(9):
                z=-.33*length+j*.066*length
                det('DorsalSpine',[(0,yc+yr*.9,z),(0,yc+yr+(.14 if key=='psy-dog' else .075)*h,z-.065*length)],[.035*h,.001],'psy' if key=='psy-dog' else 'bone','Spine',6)
        if cat:
            for sgn in [-1,1]:
                for j in range(3):det('Whisker',[(sgn*w*.20,head[1]-.04*h,headtip-.04*length),(sgn*(w*.7+j*.025*h),head[1]+(.02-j*.04)*h,headtip+.02*length)],[.005*h,.001],'bone')
        if key=='chimera':
            # Secondary lateral cranium, not another scaled full animal.
            ps=[(-.30,h*.90,length*.28),(-.41,h*1.01,length*.40),(-.45,h*.92,length*.63)]
            bodytube('LateralCranium',ps,[.26,.24,.09]);bn('HeadSecond',ps[0],ps[-1],'Neck')
            for sign in [-1,1]:
                det('SecondEye',[(-.45+sign*.12,h*.99,length*.48),(-.45+sign*.13,h*.99,length*.50)],[.045,.025],'eye','HeadSecond')
    elif kind in ['human','crouch']:
        crouch=kind=='crouch';giant=key=='pseudogiant';burer=key=='burer'
        pelvis=(0,h*(.44 if crouch else .47),-.13*h if crouch else 0)
        chest=(0,h*(.64 if crouch else .73),.16*h if crouch else .015*h)
        neck=(0,h*.82,.25*h if crouch else .02*h)
        head=(0,h*.90,.31*h if crouch else .04*h)
        if giant:pelvis=(0,h*.36,-.10);chest=(0,h*.67,.18);neck=(0,h*.80,.30);head=(0,h*.87,.50)
        bodytube('Trunk',[(0,pelvis[1]-.10*h,pelvis[2]),pelvis,(0,(pelvis[1]+chest[1])*.5,(pelvis[2]+chest[2])*.5),chest,neck],[(w*.75,.13*h),(w*.85,.13*h),(w*.75,.105*h),(w,.15*h),(w*.4,.065*h)],16)
        bodytube('Skull',[(head[0],head[1]-.10*h,head[2]),head,(0,head[1]+.085*h,head[2]-.015*h)],[w*.32,w*(.73 if key=='controller' else .43),w*.26],20)
        bn('Pelvis',pelvis,(0,pelvis[1]+.10*h,pelvis[2]),'Root');bn('Spine',pelvis,chest,'Pelvis');bn('Neck',chest,neck,'Spine');bn('Head',neck,(0,head[1]+.08*h,head[2]),'Neck')
        for side,sgn in [('L',-1),('R',1)]:
            hip=(sgn*w*.57,pelvis[1],pelvis[2]);knee=(sgn*w*.70,h*.28,.24*h if crouch else .06*h)
            ankle=(sgn*w*.72,.09*h,-.05*h if crouch else 0);toe=(sgn*w*.72,.05*h,.13*h)
            bodytube('Leg'+side,[hip,knee,ankle,toe],[w*.49,w*.36,w*.22,w*.31]);bn('Thigh.'+side,hip,knee,'Pelvis');bn('Shin.'+side,knee,ankle,'Thigh.'+side);bn('Foot.'+side,ankle,toe,'Shin.'+side)
            shoulder=(sgn*w*.82,chest[1]-.015*h,chest[2]);elbow=(sgn*w*(1.22 if giant else 1.30),h*(.35 if crouch else .52),.34*h if crouch else .04*h)
            wrist=(sgn*w*(1.45 if giant else 1.22),h*(.13 if crouch else .31 if giant else .34),.49*h if crouch else .10*h)
            palm=(wrist[0],wrist[1]-.055*h,wrist[2]+.045*h)
            bodytube('Arm'+side,[shoulder,elbow,wrist,palm],[w*(.47 if giant else .33),w*.27,w*.17,w*.25]);bn('UpperArm.'+side,shoulder,elbow,'Spine');bn('Forearm.'+side,elbow,wrist,'UpperArm.'+side);bn('Hand.'+side,wrist,palm,'Forearm.'+side)
            for f in range(4):
                x=palm[0]+sgn*(f-1.5)*w*.12
                tip=(x,palm[1]-.08*h,palm[2]+.035*h)
                det('Finger'+side,[(x,palm[1],palm[2]),(x,palm[1]-.05*h,palm[2]+.035*h),tip],[w*.071,w*.059,w*.025],mt,'Hand.'+side,10)
                det('FingerClaw',[tip,(tip[0],tip[1]-.025*h,tip[2]+.045*h)],[w*.045,.001],'claw','Hand.'+side,6)
            det('Thumb'+side,[(palm[0]-sgn*w*.19,palm[1]+.03*h,palm[2]),(palm[0]-sgn*w*.34,palm[1]-.015*h,palm[2]+.03*h),(palm[0]-sgn*w*.32,palm[1]-.04*h,palm[2]+.06*h)],[w*.09,w*.07,w*.04],mt,'Hand.'+side,10)
            eye=(sgn*w*.22,head[1]+.008*h,head[2]+w*.46)
            det('EyeSocket',[(eye[0],eye[1],eye[2]-.015*h),(eye[0],eye[1],eye[2])],[.017*h,.014*h],'claw')
            det('Eye',[(eye[0],eye[1],eye[2]),(eye[0],eye[1],eye[2]+.008*h)],[.009*h,.008*h],'psy' if key in ['controller','burer'] else 'eye')
            det('Pupil',[(eye[0],eye[1],eye[2]+.008*h),(eye[0],eye[1],eye[2]+.009*h)],[.004*h,.003*h],'claw')
            det('Brow',[(eye[0]-sgn*.024*h,eye[1]+.019*h,eye[2]-.008*h),(eye[0]+sgn*.023*h,eye[1]+.017*h,eye[2]-.014*h)],[.012*h,.010*h],mt)
        det('NasalBridge',[(0,head[1]+.015*h,head[2]+w*.41),(0,head[1]-.035*h,head[2]+w*.50)],[.012*h,.015*h],mt)
        det('JawMouth',[(-w*.18,head[1]-.060*h,head[2]+w*.39),(w*.18,head[1]-.060*h,head[2]+w*.39)],[.005*h,.005*h],'red')
        if key=='bloodsucker':
            for j in range(6):
                a=j*math.tau/6;x=math.cos(a)*w*.23;y=head[1]-.045*h+math.sin(a)*.04*h;z=head[2]+w*.49
                ps=[(x,y,z),(x*1.8,y-.05*h,z+.10*h),(x*1.7,y-.13*h,z+.13*h),(x*.7,y-.16*h,z+.17*h)]
                det('OralTendril',ps,[.022*h,.019*h,.013*h,.001],'red')
            for side in [-1,1]:det('ShoulderBlade',[(side*w*.75,chest[1]+.02*h,-.02*h),(side*w*1.08,chest[1]+.13*h,-.07*h)],[.09*h,.002],'bone','Spine')
        if key in ['zombified-stalker','controller','burer','snork']:
            coatmat=M['coat' if key in ['controller','burer'] else 'cloth']
            coat=loft('OuterGarment',[(-.16*h,chest[1]-.27*h,w*.88,.10*h),(0,chest[1]-.27*h,w*.91,.12*h),(.16*h,chest[1]-.24*h,w*.81,.11*h)],coatmat)
            # Proper torso-shaped open skirt/rag silhouette, raised around the back.
            bpy.data.objects.remove(coat,do_unlink=True)
            coat=bodytube('GarmentShell',[(0,pelvis[1]-.08*h,pelvis[2]),(0,chest[1]-.08*h,chest[2]),(0,chest[1]+.025*h,chest[2])],[(w*.91,.145*h),(w*1.025,.16*h),(w*.76,.12*h)])
            coat.data.materials.clear();coat.data.materials.append(coatmat)
            parts.remove(coat);details.append((coat,'Spine'))
            for side,sgn in [('L',-1),('R',1)]:
                boot=shifted(loft('Boot'+side,[(-.085*h,.055*h,w*.27,.045*h),(-.035*h,.065*h,w*.29,.060*h),(.10*h,.055*h,w*.31,.047*h),(.18*h,.045*h,w*.23,.032*h)],M['rubber'],sides=14),(sgn*w*.72,0,0));details.append((boot,'Foot.'+side))
                det('BootUpper'+side,[(sgn*w*.72,.07*h,-.02*h),(sgn*w*.72,.17*h,-.02*h)],[w*.28,w*.26],'rubber','Shin.'+side,14)
            if key in ['controller','burer']:
                hood=bodytube('Hood',[(0,head[1]-.065*h,head[2]-.045*h),(0,head[1]+.015*h,head[2]-.055*h),(0,head[1]+.095*h,head[2]-.035*h)],[w*.64,w*.69,w*.40]);hood.data.materials.clear();hood.data.materials.append(coatmat);parts.remove(hood);details.append((hood,'Head'))
            if key=='zombified-stalker':
                vest=box('ChestRig',(0,chest[1]-.06*h,chest[2]+.16*h),(w*1.5,.21*h,.06*h),M['olive']);details.append((vest,'Spine'))
                for i in [-1,0,1]:
                    pouch=box('MagazinePouch',(i*.115,chest[1]-.1*h,chest[2]+.20*h),(.09,.16,.055),M['cloth']);details.append((pouch,'Spine'))
                # Original unbranded service carbine. AimPivot owns the weapon and its forward muzzle.
                for n,loc,sz in [('Receiver',(.21,.99,.30),(.075,.10,.40)),('Stock',(.21,1.01,.08),(.08,.12,.25)),('Magazine',(.21,.88,.34),(.055,.19,.075)),('Grip',(.21,.91,.20),(.06,.13,.06))]:details.append((box(n,loc,sz,M['steel']),'AimPivot'))
                det('Barrel',[(.21,1.01,.47),(.21,1.01,.81)],[.019,.012],'steel','AimPivot',10)
                det('FrontSight',[(.21,1.02,.72),(.21,1.08,.72)],[.012,.008],'steel','AimPivot',6)
            if key=='snork':
                det('Respirator',[(0,head[1]-.045*h,head[2]+.12*h),(0,head[1]-.015*h,head[2]+.22*h)],[.10*h,.074*h],'rubber','Head',16)
                for side in [-1,1]:det('FilterCan',[(side*.12*h,head[1]-.025*h,head[2]+.17*h),(side*.19*h,head[1]-.045*h,head[2]+.20*h)],[.055*h,.05*h],'steel')
                det('BreatherHose',[(0,head[1]-.05*h,head[2]+.16*h),(.1*h,head[1]-.20*h,head[2]+.20*h),(.20*h,chest[1]-.10*h,chest[2])],[.035*h,.035*h,.035*h],'rubber','Spine')
        if giant:
            for j in range(7):det('ShoulderOsteoderm',[((j-3)*.17,chest[1]+.10,0),((j-3)*.19,chest[1]+.32,-.04)],[.16,.015],'bone','Spine')
    else:
        # A visible telekinetic biological/mineral core, shell arcs and flexible tendrils.
        yc=.8;bodytube('Core',[(0,.5,0),(0,.75,.04),(0,1.03,0)],[.23,.34,.17],16)
        bn('Pelvis',(0,.5,0),(0,.7,0),'Root');bn('Spine',(0,.7,0),(0,1,0),'Pelvis');bn('Head',(0,1,0),(0,1.18,0),'Spine')
        for j in range(7):
            a=j*math.tau/7;ps=[(math.cos(a)*.13,1.03,math.sin(a)*.13),(math.cos(a)*.43,.91,math.sin(a)*.43),(math.cos(a)*.49,.55,math.sin(a)*.49),(math.cos(a)*.28,.39,math.sin(a)*.28)]
            det('FloatingShell',ps,[.07,.105,.08,.01],'bone','Spine')
            tip=(ps[-1][0]*1.2,.18,ps[-1][2]*1.3);bn('Tendril'+str(j),ps[-1],tip,'Pelvis');det('Tendril', [ps[-1],tip,(tip[0]*1.2,.10,tip[2]*1.2)],[.035,.021,.002],'red','Tendril'+str(j))
        for j in range(3):det('CoreFissure',[(-.18,.63+j*.105,.24),(.18,.66+j*.105,.24)],[.025,.018],'psy','Spine')
    # A stable independently rotatable child for shooting/psi in every actor.
    aim=(.21,1.01,.28) if key=='zombified-stalker' else (0,h*.80,length*.25 if kind=='quad' else .10*h)
    if key=='controller':aim=(0,head[1],head[2]+w*.43)
    bn('AimPivot',aim,(aim[0],aim[1],aim[2]+.16),'Spine')
    if key!='poltergeist':
        for part in parts:
            bpy.context.view_layer.objects.active=part
            sub=part.modifiers.new('AnatomicalCurvature','SUBSURF');sub.levels=2 if key=='blind-dog' else 1;sub.render_levels=sub.levels
            bpy.ops.object.modifier_apply(modifier=sub.name)
    body=join(parts,'Body_LOD0');remesh(body,max(.007,h/115) if key=='blind-dog' else max(.012,h/75))
    if key=='blind-dog':
        body.data.materials.append(M['dogskin']);idx=len(body.data.materials)-1
        for poly in body.data.polygons:
            co=sum((body.data.vertices[i].co for i in poly.vertices),Vector())/len(poly.vertices)
            if co.z<h*.16 or (-co.y>headtip-.19*length and co.z<head[1]+.01*h):poly.material_index=idx
        uv_project(body,3.2,True)
    elif kind in ['human','crouch']:
        body.data.materials.append(M['cloth'] if key in ['zombified-stalker','snork'] else M['coat']);ci=len(body.data.materials)-1
        for poly in body.data.polygons:
            co=sum((body.data.vertices[i].co for i in poly.vertices),Vector())/len(poly.vertices)
            clothing=(.18*h<co.z<.80*h and not(abs(co.x)>w*1.03 and co.z<.40*h)) if key in ['zombified-stalker','burer','controller'] else (.13*h<co.z<.48*h and abs(co.x)<w*.95) if key=='snork' else False
            if clothing:poly.material_index=ci
        uv_project(body,2.3,True)
    else:uv_project(body,2.3,True)
    rig=rig_create(key,bones,root);skin(body,rig,bones)
    weapon=[o for o,b in details if b=='AimPivot']
    for ob,bone in details:
        if bone!='AimPivot':skin(ob,rig,bones,bone)
    # Merge material subsets into the skinned body; details remain in editable source as groups/materials.
    allmesh=[body]+[o for o,b in details if b!='AimPivot']
    combined=join(allmesh,'Body_LOD0');combined.parent=rig
    for poly in combined.data.polygons:poly.use_smooth=True
    if key=='blind-dog':uv_project(combined,3.2,True)
    combined.modifiers.clear();mod=combined.modifiers.new('Skin','ARMATURE');mod.object=rig
    lods=[combined]
    for level,ratio in [(1,.50),(2,.22)]:
        ob=combined.copy();ob.data=combined.data.copy();bpy.context.collection.objects.link(ob);ob.name='Body_LOD'+str(level)
        ob.modifiers.clear();dec=ob.modifiers.new('LODTopology','DECIMATE');dec.ratio=ratio;bpy.context.view_layer.objects.active=ob;bpy.ops.object.modifier_apply(modifier=dec.name)
        mod=ob.modifiers.new('Skin','ARMATURE');mod.object=rig;ob.hide_render=True;ob.hide_viewport=True;lods.append(ob)
    # The control pivot has identity rotation and exported +Z forward. A separate
    # rigid weapon renderer belongs to it, so LookRotation really aims the muzzle.
    ap=empty('AimPivot',aim,root);ap['forward']='+Z in Unity'
    # Follow the real animated anatomy, including Death; preserve bind-world axes.
    # Replica may still set this child's world LookRotation during a committed aim.
    bpy.context.view_layer.update();world=ap.matrix_world.copy();ap.parent=rig;ap.parent_type='BONE';ap.parent_bone='Spine' if key=='zombified-stalker' else 'Head';ap.matrix_world=world
    rig.data.bones['AimPivot'].name='WeaponRecoilBone'
    extra=[]
    if weapon:
        we=join(weapon,'Weapon_LOD0');origin=P(aim);we.data.transform(__import__('mathutils').Matrix.Translation(-origin));we.parent=ap;we.location=(0,0,0)
        extra.append(we)
    if extra:
        groups=[[lods[i]] for i in range(3)]
        groups[0]+=extra
        for level in [1,2]:
            for src in extra:
                ob=src.copy();ob.data=src.data.copy();bpy.context.collection.objects.link(ob);ob.name='Weapon_LOD'+str(level);ob.hide_render=True;groups[level].append(ob)
        lods=groups
    clips=animate(rig,bones,spec)
    meta={'kind':'actor','profile_key':key,'label_ru':label,'anatomy':kind,'rig':{'object':'Armature','bones':[b.name for b in rig.data.bones],'weights':'normalized nearest anatomical segments, max 3 influences; detail groups rigid to anatomical bone','root_motion':False,'aim_pivot':'AimPivot','aim_pivot_identity_forward':'+Z in world at bind pose; animated bone child, world LookRotation supported; weapon rigid meshes parented here','aim_parent_bone':ap.parent_bone,'recoil_bone':'WeaponRecoilBone'},'clips':clips,'collision_recommendation':{'type':'capsule_or_compound_convex','radius_m':round(w,3),'height_m':h,'physics':'kinematic query on server, trigger carcass on client; no NetworkTransform'},'source_method':'original lofted continuous torso, articulated limb chains, voxel welded anatomy, authored profile-specific details; no external meshes','integration_status':'Blender exported; Unity import/game not checked'}
    finish(key,'actors',root,lods,meta,rig=rig)
    return meta

def animate(rig,bones,spec):
    key,label,kind,h,length,w,mt=spec;clips=[]
    def vertical(b,distance):b.location=b.bone.matrix_local.to_3x3().inverted()@Vector((0,0,distance))
    for name,frames in [('Idle',72),('Walk',32),('Run',20),('Attack',36),('Death',48)]:
        act=bpy.data.actions.new(name);act.use_fake_user=True;rig.animation_data_create();rig.animation_data.action=act
        for b in rig.pose.bones:b.rotation_mode='XYZ';b.rotation_euler=(0,0,0);b.location=(0,0,0);b.scale=(1,1,1)
        for f in range(1,frames+1,2):
            phase=(f-1)/(frames-1);p=phase*math.tau
            for b in rig.pose.bones:b.rotation_euler=(0,0,0);b.location=(0,0,0);b.scale=(1,1,1)
            pelvis=rig.pose.bones['Pelvis'];spine=rig.pose.bones['Spine'];head=rig.pose.bones.get('Head')
            if name=='Idle':
                spine.rotation_euler.x=.022*math.sin(p);spine.scale=(1,1+math.sin(p)*.012,1)
                if head:head.rotation_euler.z=.035*math.sin(p)
                if kind=='hover':vertical(pelvis,.045*math.sin(p))
            elif name in ['Walk','Run']:
                amp=.45 if name=='Walk' else .78
                if kind=='quad':
                    for side,offset in [('L',0),('R',math.pi)]:
                        for where,of in [('Front',0),('Hind',math.pi if name=='Walk' else .5)]:
                            q=math.sin(p+offset+of);rig.pose.bones[f'{where}Upper.{side}'].rotation_euler.x=amp*q
                            rig.pose.bones[f'{where}Lower.{side}'].rotation_euler.x=-max(0,-q)*amp*.8
                    spine.rotation_euler.x=.05*math.sin(p*2);vertical(pelvis,.025*h*abs(math.sin(p*2)))
                elif kind!='hover':
                    for side,of in [('L',0),('R',math.pi)]:
                        q=math.sin(p+of);rig.pose.bones['Thigh.'+side].rotation_euler.x=amp*q;rig.pose.bones['Shin.'+side].rotation_euler.x=max(0,-q)*amp
                        rig.pose.bones['UpperArm.'+side].rotation_euler.x=-amp*q*.7;rig.pose.bones['Forearm.'+side].rotation_euler.x=-.13-abs(q)*.15
                    spine.rotation_euler.y=.06*math.sin(p);vertical(pelvis,.018*h*abs(math.sin(p*2)))
                else:vertical(pelvis,.07*math.sin(p));spine.rotation_euler.y=.16*math.sin(p)
            elif name=='Attack':
                wind=math.sin(min(1,phase/.48)*math.pi*.5);hit=math.sin(max(0,min(1,(phase-.48)/.24))*math.pi)
                spine.rotation_euler.x=-.16*wind+.52*hit
                if kind=='quad':
                    if head:head.rotation_euler.x=-.18*wind+.38*hit
                    for side in ['L','R']:rig.pose.bones['FrontUpper.'+side].rotation_euler.x=-.30*wind+.55*hit
                    if key in ['bayun','chimera']:vertical(pelvis,.10*h*hit)
                elif kind!='hover':
                    for side in ['L','R']:
                        rig.pose.bones['UpperArm.'+side].rotation_euler.x=-1.0*wind+.8*hit
                        rig.pose.bones['Forearm.'+side].rotation_euler.x=-.4*wind
                    if key=='pseudogiant':vertical(pelvis,.11*h*wind-.15*h*hit)
                    if key=='zombified-stalker':
                        rig.pose.bones['UpperArm.L'].rotation_euler.x=-1.4;rig.pose.bones['UpperArm.R'].rotation_euler.x=-1.2
                        rig.pose.bones['WeaponRecoilBone'].rotation_euler.x=-.04*hit
                else:spine.rotation_euler.z=.55*hit;vertical(pelvis,.10*wind)
                if phase>.75:
                    fade=(1-phase)/.25
                    for b in rig.pose.bones:b.rotation_euler=tuple(a*max(0,fade) for a in b.rotation_euler)
            else:
                t=min(1,phase/.68);ease=t*t*(3-2*t)
                vertical(pelvis,-max(.12*h,pelvis.bone.head_local.z-.16*h)*ease)
                axis=pelvis.bone.matrix_local.to_3x3().inverted()@Vector((0,1,0));pelvis.rotation_euler=Quaternion(axis,-1.52*ease).to_euler('XYZ');spine.rotation_euler.x=.22*ease
                if head:head.rotation_euler.z=-.32*ease
            if 'Tail' in rig.pose.bones:rig.pose.bones['Tail'].rotation_euler.z=.17*math.sin(p)
            for b in rig.pose.bones:
                b.keyframe_insert(data_path='rotation_euler',frame=f,group=b.name);b.keyframe_insert(data_path='location',frame=f,group=b.name);b.keyframe_insert(data_path='scale',frame=f,group=b.name)
        # Include exact endpoint, avoid exporter adding a two-frame gap at the loop.
        for b in rig.pose.bones:
            b.keyframe_insert(data_path='rotation_euler',frame=frames,group=b.name);b.keyframe_insert(data_path='location',frame=frames,group=b.name)
        clips.append({'name':name,'frames':[1,frames],'fps':24,'seconds':round((frames-1)/24,3),'loop':name in ['Idle','Walk','Run'],'root_motion':False})
    rig.animation_data.action=None
    for b in rig.pose.bones:b.rotation_euler=(0,0,0);b.location=(0,0,0);b.scale=(1,1,1)
    return clips

def bounds(obs):
    pts=[o.matrix_world@v.co for o in obs for v in o.data.vertices]
    lo=Vector([min(p[i] for p in pts) for i in range(3)]);hi=Vector([max(p[i] for p in pts) for i in range(3)])
    logical=[V(p) for p in pts]
    return {'min':[round(min(p[i] for p in logical),5) for i in range(3)],'max':[round(max(p[i] for p in logical),5) for i in range(3)],'size':[round(max(p[i] for p in logical)-min(p[i] for p in logical),5) for i in range(3)]}
def metric(obs):return {'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in obs),'vertices':sum(len(o.data.vertices) for o in obs),'bounds_unity_m':bounds(obs),'meshes':[o.name for o in obs]}
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def finish(key,folder,root,lods,meta,rig=None):
    path=BASE/folder/key;path.mkdir(exist_ok=True)
    bpy.context.view_layer.update()
    groups=lods if isinstance(lods[0],list) else [[o] for o in lods]
    meta['lods']=[{'level':i,'screen_relative_transition_height':[.45,.16,.045][i],**metric(obs)} for i,obs in enumerate(groups)]
    meta['export']={'unit':'metre','scale':1,'authoring':'Blender X right / -Y forward / Z up','fbx_axis_forward':'-Z','fbx_axis_up':'Y','apply_unit_scale':True,'apply_scale_options':'FBX_SCALE_UNITS','add_leaf_bones':False,'root_identity':True,'unity_expected':'Y up / +Z forward; verify imported dimensions against bounds_unity_m'}
    meta['license']='../../LICENSE.txt';meta['provenance']='DevGame original mesh/rig/keyframes/texture pixels, 2026-11-21; no external assets'
    meta['art_status']='lead_refinement_pending_review' if key in ['blind-dog','car'] else 'integration_prototype_requires_art_refinement'
    meta['generator_source_sha256']=sha(Path(__file__))
    meta['materials']=sorted({m.name for g in groups for o in g for m in o.data.materials if m})
    # Hide higher LOD only for previews; expose during FBX export.
    bpy.context.view_layer.update();bpy.ops.object.select_all(action='DESELECT')
    export_objects=[o for o in bpy.context.scene.objects if o==root or o.parent is not None]
    for o in export_objects:o.hide_set(False);o.hide_viewport=False;o.select_set(True)
    for i,g in enumerate(groups):
        for o in g:o.hide_render=i>0
    bpy.context.view_layer.objects.active=root
    blend=path/(key+'.blend');fbx=path/(key+'.fbx')
    bpy.ops.export_scene.fbx(filepath=str(fbx),use_selection=True,object_types={'EMPTY','ARMATURE','MESH'},axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',use_space_transform=True,bake_space_transform=False,mesh_smooth_type='FACE',use_mesh_modifiers=True,add_leaf_bones=False,bake_anim=rig is not None,bake_anim_use_all_actions=True,bake_anim_use_nla_strips=False,bake_anim_step=1,bake_anim_simplify_factor=0,path_mode='RELATIVE',embed_textures=False)
    for g in groups[1:]:
        for ob in g:ob.hide_viewport=True
    bpy.ops.wm.save_as_mainfile(filepath=str(blend),check_existing=False,compress=True)
    meta['files']={'blend':str(blend.relative_to(BASE)),'fbx':str(fbx.relative_to(BASE)),'blend_sha256':sha(blend),'fbx_sha256':sha(fbx)}
    render_preview(key,groups[0],root,meta)
    if rig:render_pose_samples(key,rig)
    (path/'asset.json').write_text(json.dumps(meta,ensure_ascii=False,indent=2)+'\n')
    CAT.append(meta);(WORK/'progress.json').write_text(json.dumps({'completed':[c.get('profile_key',c.get('model_id')) for c in CAT],'elapsed_s':round(time.monotonic()-START,1)},indent=2))
    print('CONTENT_DONE',key,meta['lods'][0]['triangles'],round(time.monotonic()-START,1),flush=True)

def render_preview(key,obs,root,meta):
    scene=bpy.context.scene;b=meta['lods'][0]['bounds_unity_m'];siz=b['size'];center=P(tuple((a+c)*.5 for a,c in zip(b['min'],b['max'])));extent=max(siz)
    floor=box('PreviewFloor',(0,-.10,0),(extent*4,.10,extent*4),M['coat'],bevel=0)
    # Isometric front-quarter camera shows silhouette and cockpit.
    camdata=bpy.data.cameras.new('ReviewCamera');cam=bpy.data.objects.new('ReviewCamera',camdata);scene.collection.objects.link(cam)
    cam.location=center+Vector((extent*1.4,-extent*1.7,extent*.90));cam.rotation_euler=(center-cam.location).to_track_quat('-Z','Y').to_euler();camdata.type='ORTHO';camdata.ortho_scale=extent*1.36;scene.camera=cam
    for name,off,power,size in [('Key',(1,-2,3),550,extent*2),('Fill',(-2,-1,1.5),240,extent*2),('Rim',(0,2,2),600,extent)]:
        ld=bpy.data.lights.new(name,'AREA');lo=bpy.data.objects.new(name,ld);scene.collection.objects.link(lo);lo.location=center+Vector(off)*extent;lo.rotation_euler=(center-lo.location).to_track_quat('-Z','Y').to_euler();ld.energy=power*max(1,extent*extent);ld.shape='DISK';ld.size=size
    scene.world.color=(.17,.17,.17);scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=12;scene.cycles.use_denoising=True
    scene.render.threads_mode='FIXED';scene.render.threads=2;scene.render.resolution_x=720 if key in ['blind-dog','car'] else 420;scene.render.resolution_y=scene.render.resolution_x;scene.render.resolution_percentage=100
    scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.view_settings.exposure=-.45;scene.render.image_settings.file_format='PNG';scene.render.filepath=str(BASE/'previews'/f'{key}.png');scene.render.film_transparent=False
    bpy.ops.render.render(write_still=True);meta['preview']=str(Path(scene.render.filepath).relative_to(BASE))
    if key=='car':
        # Neutral studio road belongs only to this preview. It is never exported.
        road=box('ReviewRoad',(0,-.005,12),(4,.03,26),M['rubber'],bevel=0)
        for z in [3,6,9,12,15,18,21]:box('ReviewRoadMark',(0,.015,z),(.08,.008,1.1),M['paint'],bevel=0)
        for sg in [-1,1]:
            for z in [3,7,11,15,19]:box('ReviewRoadPost',(sg*2.05,.42,z),(.07,.84,.07),M['paint'],bevel=.005)
        scene.world.use_nodes=True;scene.world.node_tree.nodes.get('Background').inputs['Color'].default_value=(.15,.18,.20,1)
        scene.world.node_tree.nodes.get('Background').inputs['Strength'].default_value=.6
        camdata.type='PERSP';camdata.lens=20;camdata.clip_start=.03
        bpy.context.view_layer.update();cam.location=bpy.data.objects['Eye_00'].matrix_world.translation
        cam.rotation_euler=(P((0,-.18,1))).to_track_quat('-Z','Y').to_euler()
        scene.render.resolution_x=720;scene.render.resolution_y=405;scene.cycles.samples=24;scene.render.filepath=str(BASE/'previews'/'car-driver.png');bpy.ops.render.render(write_still=True);meta['driver_preview']='previews/car-driver.png'

def render_pose_samples(key,rig):
    scene=bpy.context.scene;scene.render.resolution_x=180;scene.render.resolution_y=180;scene.cycles.samples=8
    path=BASE/'previews'/'poses';path.mkdir(exist_ok=True)
    for name,frame in [('Idle',1),('Walk',9),('Run',6),('Attack',19),('Death',48)]:
        rig.animation_data.action=bpy.data.actions[name];scene.frame_set(frame)
        scene.render.filepath=str(path/(key+'_'+name+'.png'));bpy.ops.render.render(write_still=True)
    rig.animation_data.action=None

# ------------------------- Civilian vehicle family -------------------------
VEHICLES=[('car','Легковой автомобиль',4,1050),('offroad','Внедорожник',5,1650),('truck','Грузовик',3,3750),('bus','Автобус',24,7400),('motorcycle','Мотоцикл',2,165),('quad','Квадроцикл',2,295),('bicycle','Велосипед',1,16),('boat','Лодка',4,420),('helicopter','Вертолёт',6,1230)]

def vehicle_build(spec):
    key,label,seats,mass=spec;clear();root=empty(key);root['model_id']=key;pieces=[];wheelinfo=[];anchorlist=[];partsinfo=[]
    def add(o):
        if o.parent is None:o.parent=root
        pieces.append(o);return o
    def bx(n,p,s,m='steel',bev=.015,parent=root):return add(box(n,p,s,M[m],parent,bev))
    def tb(n,ps,rs,m='steel',sides=12,parent=root):return add(tube(n,ps,rs,M[m],parent,sides))
    def panel(n,verts,ma='paint'):return add(mesh(n,verts,[(0,1,2,3)],M[ma],root))
    def anchor(n,p,parent=root):
        o=empty(n,p,parent);anchorlist.append({'name':n,'parent':parent.name if parent else None,'local_position_unity_m':list(p),'local_rotation_unity_deg':[0,0,0]});return o
    def seat(i,p,eye=.69,side=-1):
        s=anchor(f'Seat_{i:02d}',p);anchor(f'Eye_{i:02d}',(0,eye,.02),s);anchor(f'Exit_{i:02d}',(side*(1.35 if key not in ['bus','truck'] else 1.70),.12,p[2]))
        x,y,z=p;bx(f'SeatCushion_{i:02d}',(x,y-.045,z),(.43,.12,.43),'rubber');bx(f'SeatBack_{i:02d}',(x,y+.23,z-.19),(.43,.48,.10),'coat');bx(f'Headrest_{i:02d}',(x,y+.53,z-.19),(.28,.15,.09),'rubber')
    def steer(p,r=.17):
        first=len(pieces)
        ob=ring('SteeringWheel',p,r,.018,'rubber',axis='z');add(ob);anchor('SteeringPivot',p)
        for a in [0,math.tau/3,math.tau*2/3]:tb('SteeringSpoke',[p,(p[0]+math.cos(a)*r,p[1]+math.sin(a)*r,p[2])],[.012,.012],'steel',8)
        whole=join(pieces[first:],'SteeringWheel');whole.parent=root;del pieces[first:];pieces.append(whole)
        tb('SteeringColumn',[(p[0],p[1]-.20,p[2]+.20),p],[.025,.025],'steel',10)
    def wheel(index,p,r,width,front=True):
        first=len(pieces)
        x,y,z=p;wob=ring(f'Wheel_{index:02d}',p,r,width*.5,'rubber',axis='x',radial=24,tube_segs=8,ratio=.78);add(wob)
        hub=tb(f'Hub_{index:02d}',[(x-width*.53,y,z),(x+width*.53,y,z)],[r*.43,r*.43],'bright',16)
        # Radial spoke/tread meshes stay separate in authoring and baked into wheel LOD group.
        if key in ['car','offroad','truck','bus']:
            tb('PressedRim',[(x-width*.48,y,z),(x+width*.48,y,z)],[r*.73,r*.73],'bright',24)
            for a in range(8):
                t=a*math.tau/8
                for sg in [-1,1]:tb('WheelVent',[(x+sg*width*.50,y+math.cos(t)*r*.55,z+math.sin(t)*r*.55),(x+sg*width*.52,y+math.cos(t)*r*.55,z+math.sin(t)*r*.55)],[r*.08,r*.08],'rubber',8)
            for a in range(4):
                t=a*math.tau/4
                for sg in [-1,1]:tb('WheelLug',[(x+sg*width*.51,y+math.cos(t)*r*.25,z+math.sin(t)*r*.25),(x+sg*width*.57,y+math.cos(t)*r*.25,z+math.sin(t)*r*.25)],[r*.035,r*.035],'steel',6)
        else:
            for a in range(8):
                t=a*math.tau/8;tb('RimSpoke',[(x+width*.55,y,z),(x+width*.55,y+math.cos(t)*r*.65,z+math.sin(t)*r*.65)],[r*.065,r*.04],'steel',6)
        for j in range(24):
            t=j*math.tau/24;pos=(x,y+math.cos(t)*r,z+math.sin(t)*r)
            ob=bx('Tread',pos,(width*.88,r*.09,r*.15),'rubber',.005);origin=P(pos)
            ob.data.transform(__import__('mathutils').Matrix.Translation(-origin));ob.location=origin;ob.rotation_euler.x=t
        whole=join(pieces[first:],f'Wheel_{index:02d}');whole.parent=root
        del pieces[first:];pieces.append(whole)
        anchor(f'WheelAnchor_{index:02d}',p);wheelinfo.append({'index':index,'mesh':whole.name,'pivot':f'WheelAnchor_{index:02d}','position_unity_m':list(p),'radius_m':r,'width_m':width,'steering':front,'rotation_axis_unity':'+X','part_slot':f'wheel-{index}'})
    def dashboard(xw,y,z,driverx):
        bx('Dashboard',(0,y,z),(xw,.20,.30),'rubber');steer((driverx,y+.03,z-.28),.17 if key!='bus' else .22)
        for j in [-1,0,1]:
            ob=ring('InstrumentBezel',(driverx+j*.105,y+.02,z-.165),.042,.009,'bright',axis='z',radial=16,tube_segs=6);add(ob)
            bx('InstrumentDial',(driverx+j*.105,y+.02,z-.17),(.065,.065,.005),'rubber',0)
            tb('GaugeNeedle',[(driverx+j*.105,y+.02,z-.176),(driverx+j*.105+.022,y+.037,z-.177)],[.002,.002],'lamp',6)
        for i in range(4):bx('DashVent',(xw*.32+i*.035,y+.02,z-.16),(.020,.06,.008),'steel',0)
        bx('PedalBrake',(driverx-.07,y-.56,z-.02),(.08,.04,.12),'rubber');bx('PedalThrottle',(driverx+.07,y-.56,z-.01),(.06,.03,.14),'rubber')
        tb('ShiftLever',[(.05,y-.38,z-.22),(.05,y-.12,z-.30)],[.014,.014],'steel',8);bx('ShiftKnob',(.05,y-.10,z-.30),(.055,.05,.055),'rubber')
    def car_cabin(width,zrear,zfront,floor,roof,ma):
        bx('CabinFloor',(0,floor,(zrear+zfront)*.5),(width,.12,zfront-zrear),ma)
        # Open window apertures: no opaque cabin box.
        bx('Roof',(0,roof,(zrear+zfront)*.5),(width*.91,.09,(zfront-zrear)*.88),ma)
        if key!='car':
            bx('DoorL',(width*.49,floor+.28,(zrear+zfront)*.5),(.075,.55,zfront-zrear),ma)
            bx('DoorR',(-width*.49,floor+.28,(zrear+zfront)*.5),(.075,.55,zfront-zrear),ma)
        for sg in [-1,1]:
            for z in [zrear+.05,zfront-.05,(zrear+zfront)*.5]:tb('WindowPillar',[(sg*width*.48,floor+.50,z),(sg*width*.43,roof,z*.94)],[.045,.04],ma,8)
            panel('SideGlass',[(sg*width*.485,floor+.56,zrear+.09),(sg*width*.43,roof-.07,zrear+.12),(sg*width*.43,roof-.07,zfront-.10),(sg*width*.485,floor+.56,zfront-.06)],'glass')
            bx('DoorHandle',(sg*width*.535,floor+.50,zrear+.25),(.035,.035,.18),'steel',.005)
            tb('MirrorArm',[(sg*width*.48,floor+.62,zfront-.04),(sg*width*.63,floor+.72,zfront-.10)],[.023,.021],'steel',8)
            bx('SideMirror',(sg*width*.64,floor+.73,zfront-.10),(.18,.14,.08),'rubber');bx('MirrorFace',(sg*width*.64,floor+.73,zfront-.145),(.15,.11,.008),'bright',.002)
        panel('Windscreen',[(-width*.48,floor+.54,zfront),(width*.48,floor+.54,zfront),(width*.43,roof-.06,zfront-.10),(-width*.43,roof-.06,zfront-.10)],'glass')
        panel('RearGlass',[(-width*.48,floor+.54,zrear),(-width*.43,roof-.06,zrear+.08),(width*.43,roof-.06,zrear+.08),(width*.48,floor+.54,zrear)],'glass')
        for sg in [-1,1]:tb('Wiper',[(sg*width*.20,floor+.56,zfront+.005),(sg*width*.29,floor+.89,zfront-.03)],[.010,.009],'rubber',6)
    if key in ['car','offroad','truck','bus']:
        W,L,R=(1.72,4.10,.31) if key=='car' else (1.88,4.25,.40) if key=='offroad' else (2.20,6.80,.48) if key=='truck' else (2.45,9.35,.49)
        floor=.40 if key=='car' else .62 if key=='offroad' else .98 if key=='truck' else .95
        roof=1.50 if key=='car' else 1.95 if key=='offroad' else 2.43 if key=='truck' else 3.08
        ma='paint' if key in ['car','truck'] else 'olive' if key=='offroad' else 'blue'
        bx('Chassis',(0,R+.06,0),(W*.78,.22,L*.91),'steel')
        wheelz=[L*.31,-L*.30] if key in ['car','offroad'] else [L*.34,-L*.23,-L*.37]
        idx=0
        for z in wheelz:
            for sg in [-1,1]:wheel(idx,(sg*(W*.48),R,z),R,.21 if key=='car' else .30,front=z>0);idx+=1
        # Raised curved wheel arch panels, dark recesses and a continuous sill.
        for z in wheelz:
            for sg in [-1,1]:
                ps=[(sg*W*.525,R+math.sin(j*math.pi/12)*R*1.17,z+math.cos(j*math.pi/12)*R*1.17) for j in range(13)]
                tb('WheelArch',ps,[.055]*13,ma,8)
        for sg in [-1,1]:bx('Sill',(sg*W*.48,floor+.035,0),(.11,.12,L*.73),ma)
        if key in ['car','offroad']:
            cr=-L*.27;cf=L*.19;car_cabin(W,cr,cf,floor,roof,ma)
            if key=='car':
                # Wedge bonnet, recessed radiator and continuous side sheets cut to
                # actual arch curves. No rectangular block intersecting the tyre.
                vv=[(-W*.47,.78,.76),(W*.47,.78,.76),(-W*.44,.66,1.95),(W*.44,.66,1.95),(-W*.48,.56,.76),(W*.48,.56,.76),(-W*.46,.51,1.95),(W*.46,.51,1.95)]
                add(mesh('Bonnet',vv,[(0,2,3,1),(0,4,6,2),(1,3,7,5),(2,6,7,3)],M[ma],root))
                bx('BootLid',(0,.82,-1.55),(W*.94,.11,.89),ma,.065)
                for sg in [-1,1]:
                    zcoords=[-2.01+i*4.02/48 for i in range(49)];vv=[]
                    for z in zcoords:
                        bottom=.31
                        for wz in wheelz:
                            if abs(z-wz)<R*1.19:bottom=max(bottom,R+math.sqrt((R*1.19)**2-(z-wz)**2))
                        top=.88 if z<.80 else .80-(z-.80)*.11
                        vv.extend([(sg*W*.50,bottom,z),(sg*W*.485,max(top,bottom+.055),z)])
                    ff=[(2*i,2*i+2,2*i+3,2*i+1) for i in range(48)];add(mesh('BodySidePanel',vv,ff,M[ma],root))
                    for dz in [-.94,-.13,.70]:
                        tb('DoorSeam',[(sg*W*.505,.35,dz),(sg*W*.505,.91,dz)],[.006,.006],'rubber',6)
                    tb('WaistMoulding',[(sg*W*.508,.81,-1.98),(sg*W*.508,.81,.79)],[.012,.012],'rubber',8)
                    tb('WindowSill',[(sg*W*.49,.96,-1.05),(sg*W*.49,.96,.70)],[.014,.014],'bright',8)
                    for dz in [-.60,.38]:
                        bx('InnerDoorTrim',(sg*W*.46,.72,dz),(.045,.40,.67),'coat',.025)
                        bx('DoorPull',(sg*W*.425,.83,dz),(.05,.035,.19),'rubber',.01)
            else:bx('Bonnet',(0,floor+.36,L*.32),(W*.96,.30,L*.25),ma,.065);bx('RearBody',(0,floor+.24,-L*.37),(W*.97,.48,L*.24),ma,.045)
            frontz=-.03 if key=='car' else .23;backz=-.92 if key=='car' else -.66
            for i,(x,z) in enumerate([(-.42,frontz),(.42,frontz),(-.42,backz),(.42,backz)]+([(0,backz)] if key=='offroad' else [])):seat(i,(x,floor+.24,z))
            dashboard(W*.91,floor+(.70 if key=='car' else .61),cf-.16,-.42)
            if key=='offroad':
                for sg in [-1,1]:tb('RoofRail',[(sg*.64,roof+.08,-.80),(sg*.64,roof+.08,.60)],[.025,.025],'steel',10)
                bx('RoofRack',(0,roof+.10,-.12),(1.37,.04,1.40),'steel')
                add(ring('SpareWheel',(0,1.20,-L*.515),R,.13,'rubber',axis='z',ratio=.78))
        elif key=='truck':
            cr=L*.08;cf=L*.43;car_cabin(W,cr,cf,floor,roof,ma)
            for i,x in enumerate([-.67,0,.67]):seat(i,(x,floor+.30,L*.18))
            dashboard(W*.92,floor+.79,cf-.22,-.67)
            bx('FlatbedFloor',(0,1.05,-L*.20),(W*.97,.15,L*.58),'steel')
            for sg in [-1,1]:
                bx('FlatbedSide',(sg*W*.49,1.52,-L*.20),(.07,.84,L*.58),'blue')
                for z in [-2.65,-1.65,-.65,.25]:bx('CargoStake',(sg*W*.51,1.55,z),(.09,.94,.09),'steel')
            bx('Tailgate',(0,1.52,-L*.49),(W,.84,.07),'blue')
            tb('Exhaust',[(W*.36,.62,.8),(W*.36,.62,-2.9)],[.055,.055],'steel',10)
        else:
            cr=-L*.45;cf=L*.44;car_cabin(W,cr,cf,floor,roof,ma)
            bx('FrontApron',(0,floor+.30,cf),(W,.61,.12),'paint')
            for sg in [-1,1]:
                # Bus window posts and lower belt break up the long silhouette.
                bx('IvoryBelt',(sg*W*.50,1.78,0),(.025,.25,L*.88),'paint')
                for j in range(9):bx('WindowPost',(sg*W*.48,2.24,-3.8+j*.90),(.055,1.14,.055),'paint')
            seat(0,(-.75,floor+.39,3.22),.73)
            # 23 passenger seats, central aisle; 24 canonical seats in all.
            pts=[]
            for row in range(6):
                for x in [-.83,-.34,.34,.83]:pts.append((x,floor+.29,2.00-row*.91))
            for i,p in enumerate(pts[:23],1):seat(i,p,.74,side=-1 if p[0]<0 else 1)
            dashboard(W*.94,floor+.95,cf-.25,-.75)
            bx('EntryStep',(.78,.52,3.13),(.70,.20,1.02),'steel')
            for j in range(2):panel('PassengerDoor',[(W*.508,.72,2.70+j*.40),(W*.508,2.75,2.70+j*.40),(W*.508,2.75,3.05+j*.40),(W*.508,.72,3.05+j*.40)],'glass')
        bx('BumperFront',(0,.46,L*.505),(W*1.03,.16,.13),'rubber',.035);bx('BumperRear',(0,.46,-L*.505),(W*1.03,.16,.13),'rubber',.035)
        for sg in [-1,1]:
            bx('Headlamp',(sg*W*.34,floor+.22,L*.507),(.29,.17,.045),'lamp');bx('TailLamp',(sg*W*.38,floor+.22,-L*.51),(.16,.21,.045),'stop')
        for j in range(6):bx('GrilleSlat',((j-2.5)*.10,floor+.13,L*.514),(.05,.20,.025),'steel',.003)
        bx('PlateFront',(0,.43,L*.58),(.34,.08,.012),'paint',.001);bx('PlateRear',(0,.43,-L*.58),(.34,.08,.012),'paint',.001)
    elif key in ['motorcycle','quad','bicycle']:
        bike=key=='bicycle';quad=key=='quad';L=1.85 if bike else 2.15;R=.35 if bike else .30 if quad else .34
        W=1.18 if quad else .64
        if quad:
            for i,(sg,z) in enumerate([(-1,.65),(1,.65),(-1,-.65),(1,-.65)]):wheel(i,(sg*.54,R,z),R,.25,z>0)
        else:
            for i,z in enumerate([.66,-.66]):wheel(i,(0,R,z),R,.048 if bike else .12,z>0)
        r=.021 if bike else .034
        nodes=[(0,R,-.66),(0,.43,0),(0,.95,-.15),(0,.99,.48),(0,R,.66)]
        for a,b in [(0,1),(1,2),(2,0),(2,3),(3,1),(3,4)]:tb('FrameTube',[nodes[a],nodes[b]],[r,r],'olive',12)
        for sg in [-1,1]:
            tb('Fork',[(sg*.06,.98,.48),(sg*.06,R,.66)],[r*1.1,r*.9],'bright',10)
            tb('Handlebar',[(0,1.06,.45),(sg*W*.51,1.09,.38)],[.019,.019],'steel',10)
            tb('Grip',[(sg*W*.42,1.09,.38),(sg*W*.58,1.09,.38)],[.027,.027],'rubber',10)
            bx('FootRest',(sg*(.44 if quad else .19),.40,-.04),(.16,.035,.27),'steel')
            if not bike:
                tb('RearSuspension',[(sg*.16,.79,-.33),(sg*.16,R,-.66)],[.035,.028],'bright',10)
                for j in range(6):add(ring('SpringCoil',(sg*.16,.48+j*.045,-.57+j*.02),.05,.009,'steel',axis='y',radial=12,tube_segs=5))
        bx('Saddle',(0,.91,-.22),(.22 if bike else .40,.11,.32 if bike else .72),'rubber')
        anchor('Seat_00',(0,.94,-.20));s=bpy.data.objects['Seat_00'];anchor('Eye_00',(0,.69,.08),s);anchor('Exit_00',(-.95,.1,-.15))
        if not bike:
            s=anchor('Seat_01',(0,.94,-.55));anchor('Eye_01',(0,.69,.08),s);anchor('Exit_01',(.95,.1,-.55))
            bx('EngineBlock',(0,.48,.01),(.33,.34,.37),'steel')
            for j in range(7):bx('CoolingFin',(0,.39+j*.034,.02),(.40,.012,.30),'bright',.002)
            tank=loft('FuelTank',[(-.15,.78,.15,.12),(.05,.82,.22,.15),(.32,.80,.14,.09)],M['olive'],root);add(tank)
            tb('ExhaustPipe',[(.18,.50,.07),(.23,.29,.17),(.25,.27,-.38),(.27,.35,-.85)],[.026,.027,.033,.053],'steel',12)
            for sg in [-1,1]:tb('MirrorStem',[(sg*.25,1.10,.40),(sg*.34,1.35,.46)],[.012,.012],'steel',8);bx('Mirror',(sg*.34,1.37,.46),(.12,.08,.035),'bright')
            bx('Headlamp',(0,1.03,.60),(.24,.18,.14),'lamp')
        else:
            tb('CrankAxis',[(-.13,.43,0),(.13,.43,0)],[.025,.025],'bright',10)
            for sg in [-1,1]:
                tb('CrankArm',[(sg*.13,.43,0),(sg*.13,.43+sg*.13,0)],[.016,.016],'steel',8)
                bx('Pedal',(sg*.20,.43+sg*.13,0),(.14,.035,.08),'rubber',.003)
            add(ring('Chainring',(.08,.43,0),.11,.012,'steel',axis='x',radial=20,tube_segs=5))
            tb('ChainUpper',[(.08,.53,-.02),(.08,.40,-.66)],[.008,.008],'steel',6);tb('ChainLower',[(.08,.33,-.02),(.08,.29,-.66)],[.008,.008],'steel',6)
        if quad:
            for sg in [-1,1]:
                for z in [-.65,.65]:bx('Mudguard',(sg*.49,.72,z),(.43,.08,.61),'olive')
            for z in [-.81,.78]:bx('CargoRack',(0,.82,z),(1.0,.05,.38),'steel')
        anchor('SteeringPivot',(0,.99,.48));steer((0,1.09,.39),.14) if False else None
    elif key=='boat':
        # Watertight faceted V hull with a genuinely open cockpit, transom and gunwales.
        zs=[-2.25,-1.90,-.90,.55,1.75,2.45];widths=[.70,.92,.96,.83,.49,.015];bottom=[.18,.08,.02,.08,.25,.60]
        vv=[]
        for z,w,b in zip(zs,widths,bottom):vv.extend([(-w,.83,z),(-w*.82,b+.12,z),(0,b,z),(w*.82,b+.12,z),(w,.83,z)])
        ff=[]
        for i in range(len(zs)-1):
            for j in range(4):ff.append((i*5+j,i*5+j+1,(i+1)*5+j+1,(i+1)*5+j))
        ff.extend([(0,1,2,3,4),(25,26,27,28,29)])
        add(mesh('Hull',vv,ff,M['blue'],root))
        bx('CockpitFloor',(0,.43,-.30),(1.45,.08,3.25),'steel')
        for sg in [-1,1]:
            tb('Gunwale',[(sg*w,.84,z) for z,w in zip(zs,widths)],[.04]*len(zs),'bright',10)
            tb('BowRail',[(sg*.72,.84,.70),(sg*.71,1.18,.93),(sg*.40,1.19,1.79),(0,1.05,2.31)],[.023]*4,'bright',10)
        bx('Foredeck',(0,.82,1.43),(1.05,.07,1.16),'blue')
        for i,(x,z) in enumerate([(-.42,.0),(.42,0),(-.42,-1.13),(.42,-1.13)]):seat(i,(x,.68,z),.69)
        dashboard(1.35,1.0,.61,-.42)
        panel('Windshield',[(-.81,.90,.67),(.81,.90,.67),(.68,1.46,.46),(-.68,1.46,.46)],'glass')
        for sg in [-1,1]:tb('WindscreenFrame',[(sg*.81,.89,.68),(sg*.68,1.47,.46)],[.025,.025],'bright',10)
        bx('OutboardCowling',(0,.95,-2.31),(.43,.55,.48),'rubber');bx('OutboardLeg',(0,.36,-2.35),(.12,.85,.12),'steel')
        prop=anchor('PropellerPivot',(0,.09,-2.44));tb('PropellerShaft',[(0,.09,-2.40),(0,.09,-2.60)],[.06,.045],'steel',12)
        for i in range(3):
            a=i*math.tau/3;verts=[(0,.09,-2.55),(math.cos(a)*.23,.09+math.sin(a)*.23,-2.53),(math.cos(a+.44)*.26,.09+math.sin(a+.44)*.26,-2.57),(math.cos(a+.7)*.09,.09+math.sin(a+.7)*.09,-2.61)]
            add(mesh('PropellerBlade_'+str(i),verts,[(0,1,2,3)],M['bright'],root))
        anchor('BuoyancyBow',(0,.18,1.5));anchor('BuoyancySternL',(-.6,.18,-1.4));anchor('BuoyancySternR',(.6,.18,-1.4))
    else:
        # Six-place light utility rotorcraft, bubble forward glazing / tapered tail.
        sections=[(-1.55,1.50,.64,.58),(-.85,1.58,.94,.80),(.35,1.63,.97,.83),(1.22,1.54,.83,.73),(1.89,1.42,.52,.55),(2.17,1.39,.06,.18)]
        add(loft('LowerFuselage',[(z,y-.28,rx,ry*.62) for z,y,rx,ry in sections],M['olive'],root,20))
        # Roof and rear pressure shell are opaque; front/side glazing is visible from driver.
        add(loft('CabinRoof',[(-1.5,2.02,.58,.28),(-.8,2.27,.77,.28),(.5,2.29,.77,.26),(1.4,2.02,.57,.18)],M['olive'],root,16))
        for sg in [-1,1]:
            panel('BubbleWindshield',[(sg*.08,1.22,2.04),(sg*.70,1.24,1.55),(sg*.70,2.05,1.12),(sg*.05,2.35,.86)],'glass')
            panel('PilotSideGlass',[(sg*.77,1.27,.36),(sg*.90,1.32,1.35),(sg*.70,2.06,1.12),(sg*.77,2.25,.32)],'glass')
            panel('CabinSideGlass',[(sg*.88,1.28,-1.05),(sg*.91,1.28,.28),(sg*.78,2.25,.28),(sg*.74,2.25,-1.02)],'glass')
            for z in [-1.1,.30,1.33]:tb('CanopyFrame',[(sg*.90,1.20,z),(sg*.77,2.24,z*.87)],[.045,.039],'olive',10)
            tb('LandingSkid',[(sg*1.02,.22,-1.85),(sg*1.02,.22,1.5),(sg*1.02,.40,1.87)],[.065]*3,'steel',12)
            for z in [-.9,.9]:tb('SkidStrut',[(sg*.68,1.04,z),(sg*1.02,.28,z)],[.055,.055],'steel',10)
        bx('CabinFloor',(0,1.12,-.1),(1.66,.13,2.65),'steel')
        for i,(x,z) in enumerate([(-.46,.75),(.46,.75),(-.47,-.22),(.47,-.22),(-.47,-1.05),(.47,-1.05)]):seat(i,(x,1.28,z),.70)
        dashboard(1.44,1.67,1.31,-.46)
        tb('TailBoom',[(0,1.73,-1.45),(0,1.92,-3.45),(0,2.24,-5.25)],[.42,.21,.085],'olive',16)
        add(mesh('TailFin',[(-.05,2.12,-5.18),(-.05,3.36,-5.02),(-.05,3.43,-5.61),(-.05,2.09,-5.55),(.05,2.12,-5.18),(.05,3.36,-5.02),(.05,3.43,-5.61),(.05,2.09,-5.55)],[(0,1,2,3),(4,7,6,5),(0,4,5,1),(1,5,6,2),(2,6,7,3)],M['olive'],root))
        bx('Tailplane',(0,2.01,-4.29),(2.15,.07,.53),'olive')
        bx('EngineHousing',(0,2.48,-.55),(.86,.43,1.35),'olive');tb('MainRotorMast',[(0,2.52,-.28),(0,3.15,-.28)],[.09,.07],'steel',14)
        anchor('MainRotorPivot',(0,3.15,-.28));anchor('TailRotorPivot',(.18,2.46,-5.30))
        bx('MainRotorHub',(0,3.15,-.28),(.50,.11,.50),'steel')
        for i in range(4):
            a=i*math.tau/4
            verts=[(math.cos(a)*.28,3.17,-.28+math.sin(a)*.28),(math.cos(a)*4.8,3.14,-.28+math.sin(a)*4.8),(math.cos(a)*4.8-math.sin(a)*.22,3.16,-.28+math.sin(a)*4.8+math.cos(a)*.22),(math.cos(a)*.28-math.sin(a)*.20,3.20,-.28+math.sin(a)*.28+math.cos(a)*.20)]
            add(mesh('MainRotorBlade_'+str(i),verts,[(0,1,2,3)],M['steel'],root))
            if i<2:tb('TailRotorBlade_'+str(i),[(.23,2.46-.65*(1 if i==0 else 0),-5.30-.65*(0 if i==0 else 1)),(.23,2.46+.65*(1 if i==0 else 0),-5.30+.65*(0 if i==0 else 1))],[.055,.055],'steel',8)
        for j in range(5):bx('EngineVent',(.455,2.43,-.98+j*.18),(.025,.16,.08),'rubber',.002)
    # Separate service nodes visible for inspection, with no false engine on bicycle.
    if key!='bicycle':
        loc=(0,.68,1.30) if key in ['car','offroad'] else (.65,.60,.75) if key=='truck' else (0,.70,-3.30) if key=='bus' else (.10,.56,-.05) if key in ['motorcycle','quad'] else (0,1.0,-2.32) if key=='boat' else (0,2.47,-.55)
        anchor('EngineService',loc);anchor('BatteryService',(loc[0]+.25,loc[1],loc[2]-.20));anchor('FuelService',(-.55,.65,-.85));anchor('FluidService',(loc[0]-.15,loc[1]+.12,loc[2]))
        bx('BatteryCase',(loc[0]+.25,loc[1]-.10,loc[2]-.20),(.22,.18,.14),'rubber')
        for sg in [-1,1]:bx('BatteryTerminal',(loc[0]+.25+sg*.07,loc[1],loc[2]-.20),(.025,.035,.025),'bright',.003)
    anchor('CargoAnchor',(0,.65,-.80) if key not in ['boat','helicopter'] else (0,.68,-1.4) if key=='boat' else (0,1.3,-1.4))
    if key in ['motorcycle','quad','bicycle']:
        assembly=[o for o in pieces if o.name.startswith('Handlebar') or o.name.startswith('Grip')]
        if assembly:
            whole=join(assembly,'SteeringHandlebar');whole.parent=root
            pieces[:]=[o for o in pieces if o not in assembly];pieces.append(whole)
    # All mechanical component vertices retain actual local pivots for Unity articulation.
    for o in pieces:uv_project(o,1.6)
    for w in wheelinfo:
        o=bpy.data.objects[w['mesh']];origin=P(w['position_unity_m']);o.data.transform(__import__('mathutils').Matrix.Translation(-origin));o.location=origin
    for pivot,prefixes in [('SteeringPivot',['SteeringWheel','SteeringHandlebar']),('MainRotorPivot',['MainRotorBlade_','MainRotorHub']),('TailRotorPivot',['TailRotorBlade_']),('PropellerPivot',['PropellerBlade_'])]:
        if pivot in bpy.data.objects:
            orig=bpy.data.objects[pivot].location.copy()
            for o in pieces:
                if any(o.name.startswith(p) for p in prefixes):o.data.transform(__import__('mathutils').Matrix.Translation(-orig));o.location=orig
    # Keep complete authored assembly and lower LOD duplicate meshes. No empty LOD claim.
    g0=pieces;lods=[g0]
    for level,ratio in [(1,.52),(2,.25)]:
        obs=[]
        for src in g0:
            ob=src.copy();ob.data=src.data.copy();ob.name=src.name+'_LOD'+str(level);bpy.context.collection.objects.link(ob)
            dec=ob.modifiers.new('LODTopology','DECIMATE');dec.ratio=ratio;dec.use_collapse_triangulate=True;bpy.context.view_layer.objects.active=ob
            if len(ob.data.polygons)>5:bpy.ops.object.modifier_apply(modifier=dec.name)
            else:ob.modifiers.remove(dec)
            ob.hide_render=True;obs.append(ob)
        lods.append(obs)
    meta={'kind':'vehicle','model_id':key,'label_ru':label,'seats':seats,'empty_chassis_kg':mass,'wheel_rigs':wheelinfo,'anchors':anchorlist,'mechanical_meshes':{'wheels':[w['mesh'] for w in wheelinfo],'steering':'SteeringWheel' if key not in ['motorcycle','quad','bicycle'] else 'Handlebar','rotor':['MainRotorBlade_0','MainRotorBlade_1','MainRotorBlade_2','MainRotorBlade_3'] if key=='helicopter' else [],'propeller':['PropellerBlade_0','PropellerBlade_1','PropellerBlade_2'] if key=='boat' else []},'collision_recommendation':{'type':'compound_box_capsule_convex_hull; exclude glazing, cabin interior, fine details and spinning blades','wheel_colliders':'Use WheelAnchor_## centres and measured wheel radii, keep render meshes separate','mass_kg':mass,'draft_m':.35 if key=='boat' else 0,'convex_hull_authoring_pending':True},'source_method':'original metric panel/loft/tube geometry, open glazing, driver dashboard/pedals and individual seats, separate service nodes; no external meshes','integration_status':'Blender exported; Unity import/driver view/game physics not checked'}
    if key in ['motorcycle','quad','bicycle']:meta['mechanical_meshes']['steering']='SteeringHandlebar'
    finish(key,'vehicles',root,lods,meta)

def ring(name,loc,r,minor,ma,axis='x',radial=24,tube_segs=8,ratio=None):
    vv=[];ff=[];x,y,z=loc
    for i in range(radial):
        a=i*math.tau/radial
        for j in range(tube_segs):
            b=j*math.tau/tube_segs
            if ratio is None:rr=r+minor*math.cos(b);ax=minor*math.sin(b)
            else:rr=r*(ratio+(1-ratio)*(math.cos(b)+1)*.5);ax=minor*math.sin(b)
            p=(ax,rr*math.cos(a),rr*math.sin(a)) if axis=='x' else (rr*math.cos(a),ax,rr*math.sin(a)) if axis=='y' else (rr*math.cos(a),rr*math.sin(a),ax)
            vv.append((p[0]+x,p[1]+y,p[2]+z))
    for i in range(radial):
        for j in range(tube_segs):ff.append((i*tube_segs+j,((i+1)%radial)*tube_segs+j,((i+1)%radial)*tube_segs+(j+1)%tube_segs,i*tube_segs+(j+1)%tube_segs))
    return mesh(name,vv,ff,M[ma],bpy.data.objects.get(name.split('_')[0]))

def main():
    bpy.context.preferences.filepaths.save_version=0
    args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
    wanted=set(args)
    for s in ACTORS:
        if not wanted or s[0] in wanted:actor_build(s)
    for s in VEHICLES:
        if not wanted or s[0] in wanted:vehicle_build(s)
    made=[c.get('profile_key',c.get('model_id')) for c in CAT]
    if wanted:
        for folder,specs in [('actors',ACTORS),('vehicles',VEHICLES)]:
            for spec in specs:
                key=spec[0];f=BASE/folder/key/'asset.json'
                if key not in made and f.exists():CAT.append(json.loads(f.read_text()))
    manifest={'schema':'devgame.original-content.v1','created':'2026-11-21','tool':bpy.app.version_string,'status':'integration_prototypes_with_lead_art_refinement; not_final_art; not_Unity_verified','assets':CAT,'requirements':{'actors':16,'vehicle_families':9,'matrix_present':len(CAT)==25,'regenerated_in_this_run':made},'preview_limitations':'Studio Blender review only. Animator/controller/shader/colliders and Unity driver camera are integration work.','source_sha256':sha(Path(__file__)),'license_sha256':sha(BASE/'LICENSE.txt')}
    (BASE/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
    print('PACKAGE_DONE',len(CAT),round(time.monotonic()-START,2),flush=True)
if __name__=='__main__':main()
