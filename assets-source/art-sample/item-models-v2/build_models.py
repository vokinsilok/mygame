"""Metric, authored item construction + FBX/LOD and offline sprites (no Unity).
Blender --background --threads 2 --python-exit-code 1 --python this.py [-- Food ...]
"""
import bpy, math, json, hashlib, sys, random, os
from pathlib import Path
from mathutils import Vector, Matrix
from bpy_extras.object_utils import world_to_camera_view

OUT=Path(__file__).resolve().parent;ROOT=OUT.parents[2]
for n in ['source','export','icons','collisions']:(OUT/n).mkdir(exist_ok=True)
SPEC=json.loads((OUT/'MATERIALS.json').read_text())['materials']
ONLY=set(sys.argv[sys.argv.index('--')+1:]) if '--' in sys.argv else set()
ITEMS=[('Food',9),('Water',10),('Bandage',11),('Medkit',12),('RepairKit',18),('ArmorVest',28),('Helmet',29)]
MATS={};PARTS=[];REPORT={};rng=random.Random(711)

def J(path,value):path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n')
def reset():
    global MATS,PARTS
    bpy.ops.wm.read_factory_settings(use_empty=True);MATS={};PARTS=[]
    bpy.context.scene.unit_settings.system='METRIC';bpy.context.scene.unit_settings.scale_length=1
    bpy.context.preferences.filepaths.save_version=0

def material(name):
    if name in MATS:return MATS[name]
    s=next(x for x in SPEC if x['name']==name);m=bpy.data.materials.new('IT2_'+name);m.use_nodes=True
    ns=m.node_tree.nodes;ns.clear();lk=m.node_tree.links;sh=ns.new('ShaderNodeBsdfPrincipled');op=ns.new('ShaderNodeOutputMaterial');lk.new(sh.outputs['BSDF'],op.inputs['Surface'])
    sh.inputs['IOR'].default_value=s['ior'];sh.inputs['Transmission Weight'].default_value=s['transmission']
    textures={}
    for role,path in s['maps'].items():
        im=bpy.data.images.load(str(OUT/path),check_existing=True);im.colorspace_settings.name='sRGB' if role=='BaseColor' else 'Non-Color'
        tx=ns.new('ShaderNodeTexImage');tx.image=im;tx.label=role;textures[role]=tx
        if role=='BaseColor':
            lk.new(tx.outputs['Color'],sh.inputs['Base Color'])
            if s['alphaMode']!='Opaque':lk.new(tx.outputs['Alpha'],sh.inputs['Alpha'])
        elif role=='Normal':
            no=ns.new('ShaderNodeNormalMap');no.inputs['Strength'].default_value=s['normalStrength'];lk.new(tx.outputs['Color'],no.inputs['Color']);lk.new(no.outputs['Normal'],sh.inputs['Normal'])
        elif role=='MetallicSmoothness':
            sep=ns.new('ShaderNodeSeparateColor');lk.new(tx.outputs['Color'],sep.inputs[0]);lk.new(sep.outputs['Red'],sh.inputs['Metallic'])
            inv=ns.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;lk.new(tx.outputs['Alpha'],inv.inputs[1]);lk.new(inv.outputs[0],sh.inputs['Roughness'])
    if 'AO' in textures:
        mix=ns.new('ShaderNodeMixRGB');mix.blend_type='MULTIPLY';mix.inputs[0].default_value=.4
        lk.new(textures['BaseColor'].outputs['Color'],mix.inputs[1]);lk.new(textures['AO'].outputs['Color'],mix.inputs[2]);lk.new(mix.outputs[0],sh.inputs['Base Color'])
    MATS[name]=m;return m

def uv_metric(obj,mat):
    tile=next(x for x in SPEC if x['name']==mat)['tileMetres'] or .25
    uv=obj.data.uv_layers.active or obj.data.uv_layers.new(name='UVMap')
    for p in obj.data.polygons:
        n=p.normal;drop=max(range(3),key=lambda i:abs(n[i]));axes=[i for i in range(3) if i!=drop]
        for li in p.loop_indices:
            co=obj.data.vertices[obj.data.loops[li].vertex_index].co
            uv.data[li].uv=(co[axes[0]]/tile,co[axes[1]]/tile)

def finish(obj,name,mat,custom_uv=False,smooth=True):
    obj.name=name;obj.data.materials.clear();obj.data.materials.append(material(mat))
    for p in obj.data.polygons:p.use_smooth=smooth
    if not custom_uv:uv_metric(obj,mat)
    PARTS.append(obj);return obj

def mesh(name,verts,faces,mat,uvcoords=None):
    me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update();ob=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(ob)
    if uvcoords:
        uv=me.uv_layers.new(name='UVMap')
        for poly in me.polygons:
            for li in poly.loop_indices:uv.data[li].uv=uvcoords[me.loops[li].vertex_index]
    return finish(ob,name,mat,bool(uvcoords))

def apply(obj,modifier):
    bpy.context.view_layer.objects.active=obj;bpy.ops.object.modifier_apply(modifier=modifier.name)

def box(name,loc,dim,mat,bevel=.003,segments=3):
    bpy.ops.mesh.primitive_cube_add(size=1,location=loc);o=bpy.context.object;o.dimensions=dim;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        b=o.modifiers.new('PhysicalEdgeBevel','BEVEL');b.width=bevel;b.segments=segments;b.harden_normals=True;apply(o,b)
    for p in o.data.polygons:p.use_smooth=True
    w=o.modifiers.new('SurfaceNormals','WEIGHTED_NORMAL');w.keep_sharp=True;apply(o,w)
    return finish(o,name,mat)

def softbox(name,loc,dim,mat,bevel=.018):
    o=box(name,loc,dim,mat,bevel,5)
    su=o.modifiers.new('SoftFabricSurface','SUBSURF');su.levels=2;apply(o,su)
    # Authored broad sewing compression/folds, not high-frequency random noise.
    for v in o.data.vertices:
        x,y,z=v.co; nz=z/max(dim[2]/2,1e-4); nx=x/max(dim[0]/2,1e-4)
        factor=(1-nz*nz)*(1-nx*nx)
        v.co.y+=math.sin(x*72+z*51)*.0013*max(0,factor)
        v.co.z+=math.sin(x*53+y*64)*.0008*max(0,1-abs(nz))
    o.data.update();uv_metric(o,mat);return o

def lathe(name,profile,mat,segments=96,center=(0,0,0),uv_label=False,radial=None):
    v=[];uv=[];faces=[]
    zlo=min(p[1] for p in profile);zhi=max(p[1] for p in profile)
    for j,(r,z) in enumerate(profile):
        for i in range(segments+1):
            t=2*math.pi*i/segments;rr=r+(radial(t,z) if radial else 0)
            v.append((center[0]+rr*math.cos(t),center[1]+rr*math.sin(t),center[2]+z))
            # Put central artwork toward -Y for a clear front three-quarter view.
            u=(i/segments+.75)%1 if uv_label else i/segments*(2*math.pi*max(p[0] for p in profile)/.25)
            uv.append((u,(z-zlo)/(zhi-zlo) if uv_label else z/.25))
    for j in range(len(profile)-1):
        for i in range(segments):
            a=j*(segments+1)+i;faces.append((a,a+1,a+segments+2,a+segments+1))
    o=mesh(name,v,faces,mat,uv)
    # Label seam uses a continuous UV range, not modulo interpolation across faces.
    if uv_label:
        layer=o.data.uv_layers.active
        for poly in o.data.polygons:
            us=[layer.data[li].uv.x for li in poly.loop_indices]
            if max(us)-min(us)>.5:
                for li in poly.loop_indices:
                    if layer.data[li].uv.x<.5:layer.data[li].uv.x+=1
    return o

def tube(name,points,mat,r=.001,cyclic=False,res=3):
    bpy.ops.object.select_all(action='DESELECT')
    cu=bpy.data.curves.new(name,'CURVE');cu.dimensions='3D';cu.resolution_u=1;cu.bevel_depth=r;cu.bevel_resolution=res
    s=cu.splines.new('POLY');s.points.add(len(points)-1)
    for p,co in zip(s.points,points):p.co=(*co,1)
    s.use_cyclic_u=cyclic;ob=bpy.data.objects.new(name,cu);bpy.context.collection.objects.link(ob)
    bpy.context.view_layer.objects.active=ob;ob.select_set(True);bpy.ops.object.convert(target='MESH');ob.select_set(False)
    return finish(ob,name,mat)

def torus(name,loc,major,minor,mat,rotate=(0,0,0)):
    bpy.ops.mesh.primitive_torus_add(major_segments=72,minor_segments=10,location=loc,rotation=rotate,major_radius=major,minor_radius=minor)
    return finish(bpy.context.object,name,mat)

def circle_pts(rx,ry,z,cx=0,cy=0,n=80):return [(cx+rx*math.cos(2*math.pi*i/n),cy+ry*math.sin(2*math.pi*i/n),z) for i in range(n)]

def rounded_rect_xz(cx,y,cz,w,h,r,n=7):
    pts=[]
    for ox,oz,start in [(w/2-r,h/2-r,0),(-w/2+r,h/2-r,90),(-w/2+r,-h/2+r,180),(w/2-r,-h/2+r,270)]:
        for j in range(n+1):
            a=math.radians(start+j*90/n);pts.append((cx+ox+r*math.cos(a),y,cz+oz+r*math.sin(a)))
    return pts

def rounded_rect_xy(cx,cy,z,w,d,r,n=7):
    return [(x,zz,z) for x,_,zz in rounded_rect_xz(cx,0,cy,w,d,r,n)]

def ribbon(name,points,width,mat,across=(1,0,0),thickness=.0015):
    off=Vector(across).normalized()*width/2;v=[]
    for p in points:v.extend([Vector(p)-off,Vector(p)+off])
    f=[(i*2,i*2+1,i*2+3,i*2+2) for i in range(len(points)-1)]
    o=mesh(name,v,f,mat);s=o.modifiers.new('WovenThickness','SOLIDIFY');s.thickness=thickness;apply(o,s)
    b=o.modifiers.new('SoftRibbonEdge','BEVEL');b.width=.00065;b.segments=2;apply(o,b);uv_metric(o,mat);return o

def stitch(name,points,mat='Thread',step=.006):
    k=0
    for a,b in zip(points,points[1:]+points[:1]):
        a,b=Vector(a),Vector(b);length=(b-a).length
        count=max(1,int(length/step))
        for i in range(count):
            p=a+(b-a)*(i+.1)/count;q=a+(b-a)*(i+.55)/count
            tube(name+str(k),[p,q],mat,.00022,res=1);k+=1

def label_plane(name,loc,w,h,mat):
    x,y,z=loc
    o=mesh(name,[(x-w/2,y,z-h/2),(x+w/2,y,z-h/2),(x+w/2,y,z+h/2),(x-w/2,y,z+h/2)],[(0,1,2,3)],mat,[(0,0),(1,0),(1,1),(0,1)])
    return o

def Food():
    profile=[(.00001,0),(.038,0),(.041,.001),(.042,.003),(.042,.005),(.040,.007),(.0395,.010)]
    for z in [.016,.024,.032,.040,.048,.056,.064,.072,.080,.088,.096]:profile.extend([(.0395,z),(.0402,z+.001),(.0395,z+.002)])
    profile.extend([(.0395,.105),(.040,.108),(.042,.110),(.042,.113),(.040,.115),(.00001,.115)])
    lathe('Food_TinBody_RolledRims',profile,'Steel',128)
    lathe('Food_WornPaperLabel',[(.0407,.017),(.0407,.103)],'FoodLabel',128,uv_label=True)
    for r in [.014,.025,.034]:torus('Food_Lid_Emboss',(0,0,.1153),r,.0006,'Steel')
    tab=[(.007*math.cos(t),-.009+.014*math.sin(t),.1177) for t in [2*math.pi*i/60 for i in range(60)]]
    tube('Food_PullTab',tab,'Steel',.0019,True,3)
    box('Food_TabBridge',(0,-.002,.1176),(.010,.008,.0015),'Steel',.0006)
    lathe('Food_TabRivet',[(.00001,.115),(.0027,.115),(.0027,.119),(.00001,.119)],'Steel',32,center=(0,.003,0))

def Water():
    profile=[(.00001,.004),(.028,.004),(.038,.007),(.043,.017),(.044,.03)]
    for z in [.035,.052,.069,.086,.103,.12,.19]:profile.extend([(.043,z),(.041,z+.003),(.043,z+.006)])
    profile.extend([(.043,.201),(.04,.213),(.032,.226),(.023,.239),(.017,.246),(.0165,.26)])
    body=lathe('Water_PET_Shell',profile,'PET',128,radial=lambda t,z:.0012*math.cos(5*t)*max(0,1-z/.22))
    so=body.modifiers.new('RealPETWall','SOLIDIFY');so.thickness=.00065;apply(body,so)
    lathe('Water_Liquid',[(.00001,.008),(.038,.008),(.040,.025),(.040,.194),(.038,.196),(.00001,.196)],'WaterLiquid',96)
    lathe('Water_PaperSleeve',[(.0437,.128),(.0437,.184)],'WaterLabel',128,uv_label=True)
    lathe('Water_NeckSafetyRing',[(.016,.25),(.019,.25),(.019,.253),(.016,.253)],'Polymer',96)
    points=[]
    for i in range(230):
        t=i/229*5*math.pi;points.append((.0172*math.cos(t),.0172*math.sin(t),.247+i/229*.011))
    tube('Water_RealNeckThread',points,'PET',.0008,res=2)
    lathe('Water_RibbedScrewCap',[(.00001,.259),(.0187,.259),(.0187,.276),(.0165,.279),(.00001,.279)],'Polymer',128,radial=lambda t,z:.00065*(.5+.5*math.cos(44*t)) if z<.276 else 0)

def Bandage():
    # Roll axis along X; open ends and layered spiral show its actual construction.
    roll=lathe('Bandage_WovenRoll',[(.006,0),(.031,0),(.031,.10),(.006,.10),(.006,0)],'Gauze',96)
    tr=Matrix.Translation(Vector((-.05,0,.033)))@Matrix.Rotation(math.pi/2,4,'Y');roll.data.transform(tr)
    for x in [-.0504,.0504]:
        pts=[]
        for i in range(650):
            t=i/649*math.pi*2*13;r=.006+(.030-.006)*i/649;pts.append((x,r*math.cos(t),.033+r*math.sin(t)))
        tube('Bandage_LayeredEnd',pts,'Thread',.00021,res=1)
    v=[];f=[]
    for j in range(24):
        y=-.015-j/23*.08
        for i in range(15):
            x=-.05+i/14*.10;z=.004+.009*math.exp(-((y+.055)/.02)**2)+.0014*math.sin(x*100+y*80)
            v.append((x,y,z))
    for j in range(23):
        for i in range(14):
            a=j*15+i;f.append((a,a+15,a+16,a+1))
    tail=mesh('Bandage_LooseWovenTail',v,f,'Gauze');so=tail.modifiers.new('GauzeThickness','SOLIDIFY');so.thickness=.0008;apply(tail,so)
    # A narrow wrapping band preserves the exposed fabric at both ends.
    band=lathe('Bandage_PaperBand',[(.0315,0),(.0315,.035)],'BandageLabel',96,uv_label=True)
    band.data.transform(Matrix.Translation(Vector((-.0175,0,.033)))@Matrix.Rotation(math.pi/2,4,'Y'))

def Medkit():
    softbox('Medkit_StitchedPouch',(0,0,.09),(.23,.092,.17),'CanvasRed',.025)
    softbox('Medkit_FrontPocket',(0,-.049,.084),(.197,.018,.124),'CanvasRed',.014)
    path=rounded_rect_xz(0,-.058,.09,.21,.145,.024)
    tube('Medkit_SeamPiping',path,'Webbing',.0015,True)
    stitch('Medkit_Thread_',rounded_rect_xz(0,-.060,.086,.194,.119,.017))
    # Functional zipper track follows the actual front perimeter.
    for shift in [-.002,.002]:
        track=[(x,y+shift,z) for x,y,z in path];tube('Medkit_ZipperTape',track,'Webbing',.0017,True)
    count=0
    for a,b in zip(path,path[1:]+path[:1]):
        a,b=Vector(a),Vector(b);n=max(1,int((b-a).length/.005))
        for i in range(n):
            p=a+(b-a)*(i+.5)/n
            box('Medkit_ZipTooth'+str(count),p,(.0022,.003,.0025),'Steel',.0003,1);count+=1
    box('Medkit_ZipperSlider',(.083,-.064,.148),(.009,.005,.012),'Steel',.002)
    tube('Medkit_ZipPull',[(.083,-.069,.15),(.085,-.071,.166),(.078,-.071,.166),(.078,-.069,.151)],'Steel',.0012,False,2)
    label_plane('Medkit_FieldLabel',(0,-.060,.088),.095,.079,'AidLabel')
    # Readable, own geometric first-aid mark on a separate sewn fabric patch.
    softbox('Medkit_MarkPatch',(-.068,-.061,.098),(.035,.002,.042),'Gauze',.003)
    box('Medkit_MarkVertical',(-.068,-.063,.098),(.006,.001,.026),'CanvasRed',.0005)
    box('Medkit_MarkHorizontal',(-.068,-.0635,.098),(.023,.001,.006),'CanvasRed',.0005)
    ribbon('Medkit_CarryHandle',[(-.065,0,.174),(-.055,0,.205),(.055,0,.205),(.065,0,.174)],.021,'Webbing',across=(0,1,0))
    for x in [-.072,.072]:
        ribbon('Medkit_RearStrap',[(x,.047,.03),(x,.053,.08),(x,.05,.16)],.026,'Webbing')
        stitch('Medkit_HandleStitch',[(x-.008,-.002,.172),(x+.008,-.002,.172)],step=.005)

def RepairKit():
    box('RepairKit_LowerShell',(0,0,.046),(.285,.164,.086),'PaintOlive',.014,5)
    box('RepairKit_Lid',(0,0,.103),(.285,.164,.034),'PaintOlive',.012,5)
    tube('RepairKit_RubberSeal',rounded_rect_xy(0,0,.086,.276,.157,.014),'Rubber',.0021,True)
    for x in [-.084,0,.084]:box('RepairKit_PressedLidRib',(x,0,.123),(.007,.128,.005),'PaintOlive',.0023,3)
    for x in [-.125,.125]:
        for y in [-.068,.068]:box('RepairKit_CornerGuard',(x,y,.039),(.031,.027,.060),'Rubber',.006)
    for x in [-.088,.088]:
        box('RepairKit_FrontLatchBody',(x,-.085,.085),(.026,.009,.032),'Steel',.003)
        box('RepairKit_FrontLatchLever',(x,-.092,.091),(.017,.005,.025),'Steel',.0015)
        box('RepairKit_RearHinge',(x,.084,.087),(.032,.008,.028),'Steel',.002)
        for z in [.075,.108]:
            for y in [-.091,.089]:
                riv=lathe('RepairKit_Rivet',[(.00001,0),(.0024,0),(.0024,.0018),(.00001,.0018)],'Steel',24)
                riv.data.transform(Matrix.Translation(Vector((x,y,z)))@Matrix.Rotation(math.pi/2,4,'X'))
    handle=[(-.054,-.088,.061),(-.054,-.115,.061),(-.045,-.129,.061),(.045,-.129,.061),(.054,-.115,.061),(.054,-.088,.061)]
    tube('RepairKit_HandleFrame',handle,'Steel',.004,False,3)
    box('RepairKit_RubberGrip',(0,-.129,.061),(.088,.013,.014),'Rubber',.006)
    label_plane('RepairKit_WornBrand',(0,-.0836,.049),.087,.04,'RepairLabel')

def plate(name,outline,yfront,yback,mat):
    n=len(outline);v=[(x,yfront,z) for x,z in outline]+[(x,yback,z) for x,z in outline]
    faces=[tuple(range(n-1,-1,-1)),tuple(range(n,n*2))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    o=mesh(name,v,faces,mat);b=o.modifiers.new('SewnPanelRoundover','BEVEL');b.width=.009;b.segments=4;apply(o,b)
    w=o.modifiers.new('PanelNormals','WEIGHTED_NORMAL');w.keep_sharp=True;apply(o,w);uv_metric(o,mat);return o

def buckle(name,x,y,z):
    # Two-bar body, actual opening and male prongs rather than a solid white cube.
    path=rounded_rect_xz(x,y,z,.041,.039,.006,5);tube(name+'_Frame',path,'Polymer',.004,True,2)
    box(name+'_Crossbar',(x,y,z+.004),(.033,.006,.005),'Polymer',.001)
    for dx in [-.010,.010]:box(name+'_Prong',(x+dx,y,z-.013),(.006,.006,.020),'Polymer',.0018)

def ArmorVest():
    outline=[(-.145,.035),(-.161,.12),(-.153,.306),(-.11,.385),(-.079,.414),(.079,.414),(.11,.385),(.153,.306),(.161,.12),(.145,.035)]
    plate('ArmorVest_FrontProtection',outline,-.082,-.050,'CanvasOlive')
    plate('ArmorVest_BackProtection',outline,.059,.083,'CanvasOlive')
    for y in [-.084,.085]:
        edge=[(x,y,z) for x,z in outline];tube('ArmorVest_BoundPanelEdge',edge,'Webbing',.0034,True)
        stitch('ArmorVest_PanelThread',[(x*.967,y-.001 if y<0 else y+.001,.225+(z-.225)*.965) for x,z in outline])
    softbox('ArmorVest_PlatePocket',(0,-.087,.204),(.259,.022,.27),'CanvasOlive',.022)
    for z in [.107,.166,.225,.283]:
        for x in [-.091,-.030,.030,.091]:
            pts=[(x-.027,-.098,z),(x-.020,-.106,z),(x+.020,-.106,z),(x+.027,-.098,z)]
            ribbon('ArmorVest_FrontMolle',pts,.024,'Webbing',across=(0,0,1))
    for side in [-1,1]:
        x=side*.112
        ribbon('ArmorVest_ShoulderWebbing',[(x,-.060,.38),(x,-.042,.446),(x,.020,.462),(x,.067,.393)],.049,'Webbing')
        buckle('ArmorVest_ShoulderFastex',x,-.066,.396)
        # The two sides form a continuous wearable cummerbund around the volume.
        for z in [.175,.235]:
            ribbon('ArmorVest_SideCummerbund',[(side*.13,-.065,z),(side*.184,-.025,z),(side*.187,.040,z),(side*.132,.070,z)],.048,'CanvasOlive',across=(0,0,1))
        buckle('ArmorVest_SideFastex',side*.158,-.068,.201)
    ribbon('ArmorVest_RescueHandle',[(-.069,.084,.389),(-.06,.101,.429),(.06,.101,.429),(.069,.084,.389)],.023,'Webbing',across=(0,1,0))

def Helmet():
    seg=112;rings=30;v=[];f=[];uv=[]
    for j in range(rings+1):
        phi=.005+(math.pi/2-.005)*j/rings
        for i in range(seg+1):
            t=i/seg*2*math.pi;rim=.045+.023*(abs(math.cos(t))**5)-.011*max(0,math.sin(t))
            x=.133*math.sin(phi)*math.cos(t);y=.153*math.sin(phi)*math.sin(t)
            z=rim+(.229-rim)*math.cos(phi)
            v.append((x,y,z))
            uv.append((i/seg*4,j/rings))
    for j in range(rings):
        for i in range(seg):
            a=j*(seg+1)+i;f.append((a,a+seg+1,a+seg+2,a+1))
    f.append(tuple(range(seg)))
    shell=mesh('Helmet_ShapedShell',v,f,'PaintOlive',uv)
    # Weld the cylindrical seam geometrically while retaining per-corner UVs.
    bpy.ops.object.select_all(action='DESELECT');shell.select_set(True);bpy.context.view_layer.objects.active=shell;bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT');bpy.ops.mesh.remove_doubles(threshold=.00001);bpy.ops.object.mode_set(mode='OBJECT')
    so=shell.modifiers.new('CompositeShellThickness','SOLIDIFY');so.thickness=.0065;apply(shell,so)
    edge=[]
    for i in range(seg):
        t=i/seg*2*math.pi;rim=.045+.023*(abs(math.cos(t))**5)-.011*max(0,math.sin(t));edge.append((.133*math.cos(t),.153*math.sin(t),rim))
    tube('Helmet_RubberBoundRim',edge,'Rubber',.0047,True,3)
    for side in [-1,1]:
        x=side*.125
        ribbon('Helmet_ChinHarness',[(x,-.023,.085),(side*.119,-.093,.018),(side*.063,-.115,-.035),(0,-.106,-.048)],.019,'Webbing',across=(0,1,0))
        ribbon('Helmet_RearHarness',[(x,.066,.079),(side*.106,.047,.001),(side*.063,-.115,-.035)],.016,'Webbing',across=(0,1,0))
        buckle('Helmet_Adjuster',side*.094,-.096,-.007)
        # Fasteners are seated on the curved shell sides.
        riv=lathe('Helmet_HarnessBolt',[(.00001,0),(.0046,0),(.0046,.0025),(.00001,.003)],'Steel',32)
        riv.data.transform(Matrix.Translation(Vector((side*.134,-.018,.091)))@Matrix.Rotation(side*math.pi/2,4,'Y'))
    softbox('Helmet_ChinCup',(0,-.106,-.046),(.067,.039,.018),'Rubber',.008)
    for t in [0,math.pi/2,math.pi,math.pi*1.5]:
        pad=softbox('Helmet_InnerPad',(.075*math.cos(t),.091*math.sin(t),.095),(.064,.043,.017),'Rubber',.012)
        pad.rotation_euler.z=t

def duplicate_join(objects,name):
    bpy.ops.object.select_all(action='DESELECT');dups=[]
    for ob in objects:
        cp=ob.copy();cp.data=ob.data.copy();bpy.context.collection.objects.link(cp);cp.select_set(True);dups.append(cp)
    bpy.context.view_layer.objects.active=dups[0];bpy.ops.object.join();joined=bpy.context.object;joined.name=name;return joined

def export_item(name,template):
    parts=list(PARTS);points=[o.matrix_world@v.co for o in parts for v in o.data.vertices]
    lo=[min(p[i] for p in points) for i in range(3)];hi=[max(p[i] for p in points) for i in range(3)]
    lod0=duplicate_join(parts,name+'_LOD0');lod1=duplicate_join([lod0],name+'_LOD1')
    de=lod1.modifiers.new('Inventory_LOD1','DECIMATE');de.ratio=.40;de.use_collapse_triangulate=True;apply(lod1,de)
    # The source contains editable construction pieces, while only merged LODs are exported.
    for ob in parts:ob.hide_render=True;ob.hide_set(True)
    lod1.hide_render=True;lod1.hide_set(True)
    lod0['itemType']=name;lod0['templateId']=template;lod0['units']='metres';lod0['role']='render mesh LOD0'
    lod1['role']='render mesh LOD1; triangle reduction, no runtime LODGroup is claimed'
    bpy.ops.object.select_all(action='DESELECT')
    lod0.hide_set(False);lod1.hide_set(False);lod0.select_set(True);lod1.select_set(True);bpy.context.view_layer.objects.active=lod0
    bpy.ops.export_scene.fbx(filepath=str(OUT/'export'/f'{name}.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,bake_anim=False,add_leaf_bones=False,path_mode='STRIP',use_mesh_modifiers=True,mesh_smooth_type='FACE')
    lod1.hide_set(True)
    # A simple, conservative collision helper is kept separate from visual FBX.
    center=[(lo[i]+hi[i])/2 for i in range(3)];size=[hi[i]-lo[i] for i in range(3)]
    collision={'itemType':name,'templateId':template,'unityYUp':{'type':'BoxCollider','center':[center[0],center[2],-center[1]],'size':[size[0],size[2],size[1]]},'purpose':'world pickup approximation; not detailed armor hit zone or wearable player collision','sourceBoundsBlenderZUp':{'min':lo,'max':hi}}
    J(OUT/'collisions'/f'{name}.json',collision)
    bpy.ops.object.select_all(action='DESELECT');bpy.ops.mesh.primitive_cube_add(size=1,location=center);helper=bpy.context.object;helper.name=name+'_CollisionBounds';helper.dimensions=size;bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    helper.display_type='WIRE';helper.hide_render=True;helper['role']='separate conservative collision helper; use BoxCollider descriptor'
    bpy.ops.export_scene.fbx(filepath=str(OUT/'collisions'/f'{name}_Collision.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',global_scale=1,apply_unit_scale=True,bake_anim=False,add_leaf_bones=False)
    helper.hide_set(True)
    for ob in [lod0,lod1]:ob.hide_render=ob==lod1
    source_file=OUT/'source'/f'{name}.blend'
    for image in bpy.data.images:
        if image.source=='FILE':image.filepath='//'+os.path.relpath(bpy.path.abspath(image.filepath),source_file.parent)
    bpy.ops.wm.save_as_mainfile(filepath=str(source_file))
    info={'itemType':name,'templateId':template,'source':f'source/{name}.blend','fbx':f'export/{name}.fbx','png':f'icons/{name}.png','units':'metres','fbxAxes':'-Z forward / Y up','constructionParts':len(parts),'boundsBlenderZUp':{'min':lo,'max':hi},'lods':{o.name:{'vertices':len(o.data.vertices),'triangles':sum(len(p.vertices)-2 for p in o.data.polygons)} for o in [lod0,lod1]},'materials':sorted({m.name for m in lod0.data.materials if m}),'collision':f'collisions/{name}.json','runtimeImported':False,'inGameVerified':False}
    # Remove hidden construction meshes from render scene only; saved source retains them.
    for ob in parts+[lod1]:bpy.data.objects.remove(ob,do_unlink=True)
    render_icon(name,[lod0],info)
    REPORT[name]=info

def light(scene,name,loc,power,size,color):
    da=bpy.data.lights.new(name,'AREA');da.energy=power;da.shape='DISK';da.size=size;da.color=color
    ob=bpy.data.objects.new(name,da);scene.collection.objects.link(ob);ob.location=loc;ob.rotation_euler=(-ob.location).to_track_quat('-Z','Y').to_euler()

def render_icon(name,objects,info):
    scene=bpy.context.scene;p=[o.matrix_world@v.co for o in objects for v in o.data.vertices]
    lo=Vector([min(v[i] for v in p) for i in range(3)]);hi=Vector([max(v[i] for v in p) for i in range(3)]);center=(lo+hi)/2;scale=1.5/max(hi-lo)
    for o in objects:o.matrix_world=Matrix.Scale(scale,4)@Matrix.Translation(-center)@o.matrix_world;o.pass_index=1
    points=[o.matrix_world@v.co for o in objects for v in o.data.vertices]
    scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32;scene.cycles.seed=711;scene.cycles.use_denoising=True;scene.cycles.use_adaptive_sampling=False;scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_x=scene.render.resolution_y=512;scene.render.resolution_percentage=100;scene.render.film_transparent=True
    scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.image_settings.color_depth='8';scene.render.image_settings.compression=75
    scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast'
    world=bpy.data.worlds.new('Item_Studio');scene.world=world;world.use_nodes=True;world.node_tree.nodes['Background'].inputs['Color'].default_value=(.55,.62,.70,1);world.node_tree.nodes['Background'].inputs['Strength'].default_value=.35
    light(scene,'Softbox_Key',(-3,-4,5),500,3,(1,.93,.85));light(scene,'Softbox_Fill',(3,-.5,3),200,2.5,(.82,.91,1));light(scene,'Softbox_Rim',(0,3,4),350,2,(.9,.96,1))
    floor=min(v.z for v in points)-.012;bpy.ops.mesh.primitive_plane_add(size=12,location=(0,0,floor));plane=bpy.context.object;plane.name='PreviewShadowCatcher';plane.is_shadow_catcher=True
    camd=bpy.data.cameras.new('InventoryOrtho');cam=bpy.data.objects.new('InventoryOrtho',camd);scene.collection.objects.link(cam);cam.location=(3.2,-5,3.0) if name!='M700' else (0,-5,2.6);cam.rotation_euler=(-cam.location).to_track_quat('-Z','Y').to_euler()
    if name=='M700':cam.rotation_euler.rotate_axis('Z',math.radians(-24))
    camd.type='ORTHO';camd.ortho_scale=1;scene.camera=cam;bpy.context.view_layer.update()
    pp=[world_to_camera_view(scene,cam,p) for p in points];camd.ortho_scale=max(max(v.x for v in pp)-min(v.x for v in pp),max(v.y for v in pp)-min(v.y for v in pp))/.82
    pp=[world_to_camera_view(scene,cam,p) for p in points];dx=((max(v.x for v in pp)+min(v.x for v in pp))/2-.5)*camd.ortho_scale;dy=((max(v.y for v in pp)+min(v.y for v in pp))/2-.5)*camd.ortho_scale;cam.location+=cam.rotation_euler.to_matrix()@Vector((dx,dy,0));bpy.context.view_layer.update()
    # Physical shadow compositing; object ID protects complete anti-aliased silhouette.
    bpy.context.view_layer.use_pass_object_index=True;scene.use_nodes=True;ns=scene.node_tree.nodes;ns.clear();lk=scene.node_tree.links
    layer=ns.new('CompositorNodeRLayers');mask=ns.new('CompositorNodeIDMask');mask.index=1;mask.use_antialiasing=True;lk.new(layer.outputs['IndexOB'],mask.inputs[0]);expand=ns.new('CompositorNodeDilateErode');expand.mode='DISTANCE';expand.distance=3;lk.new(mask.outputs[0],expand.inputs[0])
    oval=ns.new('CompositorNodeEllipseMask');ground=world_to_camera_view(scene,cam,Vector((0,0,floor)));oval.x=min(.65,max(.35,ground.x));oval.y=max(.19,min(.8,ground.y));oval.width=.65;oval.height=.14
    blur=ns.new('CompositorNodeBlur');blur.filter_type='GAUSS';blur.size_x=28;blur.size_y=22;lk.new(oval.outputs[0],blur.inputs[0]);mx=ns.new('CompositorNodeMath');mx.operation='MAXIMUM';lk.new(expand.outputs[0],mx.inputs[0]);lk.new(blur.outputs[0],mx.inputs[1]);mul=ns.new('CompositorNodeMath');mul.operation='MULTIPLY';lk.new(layer.outputs['Alpha'],mul.inputs[0]);lk.new(mx.outputs[0],mul.inputs[1]);sa=ns.new('CompositorNodeSetAlpha');sa.mode='REPLACE_ALPHA';lk.new(layer.outputs['Image'],sa.inputs['Image']);lk.new(mul.outputs[0],sa.inputs['Alpha']);co=ns.new('CompositorNodeComposite');lk.new(sa.outputs[0],co.inputs[0])
    scene.render.filepath=str(OUT/'icons'/f'{name}.png');bpy.ops.render.render(write_still=True)
    info['render']={'camera':'orthographic','engine':'CyclesCPU','samples':32,'threads':2,'size':[512,512],'background':'transparent','shadow':'physical catcher with bounded fade; object silhouette protected'}
    print('ITEM_V2_READY',name,flush=True)

for name,template in ITEMS:
    if ONLY and name not in ONLY:continue
    reset();globals()[name]();export_item(name,template)

if not ONLY or 'M700' in ONLY:
    reset();source=ROOT/'assets-source/art-sample/realism-yard-v1/first-person-v4/source/realism-fp-v4.blend';bpy.ops.wm.open_mainfile(filepath=str(source),use_scripts=False)
    rig=bpy.data.objects['M700_WeaponRig'];rig.animation_data_clear()
    for b in rig.pose.bones:b.matrix_basis.identity()
    bpy.context.scene.frame_set(1);bpy.context.view_layer.update();gun=[]
    for n in ['M700_Rifle_LOD0','M700_ReceiverRail']:
        old=bpy.data.objects[n];me=bpy.data.meshes.new_from_object(old.evaluated_get(bpy.context.evaluated_depsgraph_get()));me.transform(Matrix.Rotation(-math.pi/2,4,'Z')@old.matrix_world);ob=bpy.data.objects.new('Preview_'+n,me);bpy.context.scene.collection.objects.link(ob);gun.append(ob)
    for o in list(bpy.data.objects):
        if o not in gun:bpy.data.objects.remove(o,do_unlink=True)
    info={'itemType':'M700','templateId':30,'png':'icons/M700.png','source':str(source.relative_to(ROOT)),'geometry':'existing v4 source; not remade','license':'Stein Games CC0-1.0','runtimeImported':False,'inGameVerified':False};render_icon('M700',gun,info);REPORT['M700']=info

if not ONLY or 'Ammo308' in ONLY:
    reset();base=ROOT/'assets-source/art-sample/realism-yard-v1/first-person-animation-v1';path=base/'export/load-round-visual.fbx';contract=json.loads((base/'ROUND_PROP.json').read_text())
    actual=hashlib.sha256(path.read_bytes()).hexdigest()
    if actual!=contract['sha256']:raise ValueError('Unfrozen .308 source changed')
    bpy.ops.import_scene.fbx(filepath=str(path));round_objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
    for o in round_objects:
        o.data.transform(o.matrix_world);o.matrix_world=Matrix.Identity(4)
        for mat in o.data.materials:
            s=next(m for m in contract['materials'] if mat.name.startswith(m['materialName']));mat.use_nodes=True;ns=mat.node_tree.nodes;ns.clear();bs=ns.new('ShaderNodeBsdfPrincipled');op=ns.new('ShaderNodeOutputMaterial');mat.node_tree.links.new(bs.outputs[0],op.inputs[0]);bs.inputs['Base Color'].default_value=s['baseColor'];bs.inputs['Metallic'].default_value=s['metallic'];bs.inputs['Roughness'].default_value=s['roughness']
    points=[o.matrix_world@v.co for o in round_objects for v in o.data.vertices];extent=[max(v[i] for v in points)-min(v[i] for v in points) for i in range(3)];axis=max(range(3),key=lambda i:extent[i]);direction=Vector(tuple(1 if i==axis else 0 for i in range(3)));rotation=direction.rotation_difference(Vector((0,0,1))).to_matrix().to_4x4()
    for o in round_objects:o.data.transform(rotation)
    for o in list(bpy.data.objects):
        if o not in round_objects:bpy.data.objects.remove(o,do_unlink=True)
    info={'itemType':'Ammo308','templateId':32,'png':'icons/Ammo308.png','source':str(path.relative_to(ROOT)),'sourceSha256':actual,'sourceContract':str((base/'ROUND_PROP.json').relative_to(ROOT)),'geometry':'existing dedicated visual prop; not remade','materials':contract['materials'],'license':'own DevGame visual prop','runtimeImported':False,'inGameVerified':False};render_icon('Ammo308',round_objects,info);REPORT['Ammo308']=info
path=OUT/'MODELS.json';all_rows=json.loads(path.read_text()) if path.exists() else {};all_rows.update(REPORT);J(path,all_rows)
print('ITEM_V2_BATCH_COMPLETE',len(REPORT),flush=True)
