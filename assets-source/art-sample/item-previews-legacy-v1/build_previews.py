"""Offline source-only legacy previews; Blender 4.5 LTS, no Unity/services.

Blender --background --factory-startup --disable-autoexec --threads 2
  --python-exit-code 1 --python this.py [-- Rifle Magazine Torso ...]
"""
import bpy, bmesh, json, math, hashlib, re, sys
from pathlib import Path
from mathutils import Vector, Matrix
from bpy_extras.object_utils import world_to_camera_view

OUT = Path(__file__).resolve().parent
ROOT = OUT.parents[2]
CHAR = ROOT / 'assets-source/visual-slice/characters/owner-kolya-v1'
V2 = ROOT / 'assets-source/art-sample/item-models-v2'
S1 = ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Content'
R7 = ROOT / 'apps/unity/DevGame/Assets/DevGame/VisualSlice/EnvironmentFacadeR7'
ITEMS = [('Rifle',1),('Magazine',2),('Torso',4),('Pants',5),('Boots',6),('Backpack',7),('Knife',8),('Saline',20)]
ONLY = set(sys.argv[sys.argv.index('--')+1:]) if '--' in sys.argv else set()
SOURCES = set()
REPORT = {}
PARTS = []
MATS = {}

def use(p):
    p = Path(p).resolve()
    if not p.is_file(): raise FileNotFoundError(p)
    SOURCES.add(p)
    return p

def J(p, x): p.write_text(json.dumps(x,ensure_ascii=False,indent=2)+'\n')

def reset():
    global PARTS,MATS
    bpy.ops.wm.read_factory_settings(use_empty=True)
    PARTS=[];MATS={}
    bpy.context.preferences.filepaths.save_version=0
    bpy.context.scene.unit_settings.system='METRIC'
    bpy.context.scene.unit_settings.scale_length=1

def simple(name, color, rough=.5, metal=0, transmission=0):
    m=bpy.data.materials.new(name);m.use_nodes=True
    s=m.node_tree.nodes.get('Principled BSDF')
    s.inputs['Base Color'].default_value=(*color,1)
    s.inputs['Roughness'].default_value=rough
    s.inputs['Metallic'].default_value=metal
    s.inputs['Transmission Weight'].default_value=transmission
    s.inputs['IOR'].default_value=1.45
    MATS[name]=m;return m

def material(name):
    if name in MATS:return MATS[name]
    if name in ['Steel','Rubber','CanvasOlive','Webbing','Thread','Polymer']:
        spec=next(x for x in json.loads(use(V2/'MATERIALS.json').read_text())['materials'] if x['name']==name)
        m=bpy.data.materials.new('Legacy_'+name);m.use_nodes=True
        ns=m.node_tree.nodes;lk=m.node_tree.links;s=ns.get('Principled BSDF')
        for role,path in spec['maps'].items():
            im=bpy.data.images.load(str(use(V2/path)),check_existing=True);im.colorspace_settings.name='sRGB' if role=='BaseColor' else 'Non-Color'
            t=ns.new('ShaderNodeTexImage');t.image=im;t.label=role
            if role=='BaseColor':lk.new(t.outputs['Color'],s.inputs['Base Color'])
            elif role=='Normal':
                n=ns.new('ShaderNodeNormalMap');n.inputs['Strength'].default_value=spec['normalStrength'];lk.new(t.outputs['Color'],n.inputs['Color']);lk.new(n.outputs['Normal'],s.inputs['Normal'])
            elif role=='MetallicSmoothness':
                sep=ns.new('ShaderNodeSeparateColor');lk.new(t.outputs['Color'],sep.inputs[0]);lk.new(sep.outputs['Red'],s.inputs['Metallic'])
                inv=ns.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;lk.new(t.outputs['Alpha'],inv.inputs[1]);lk.new(inv.outputs[0],s.inputs['Roughness'])
        MATS[name]=m;return m
    raise KeyError(name)

def finish(o,name,mat):
    o.name=name;o.data.materials.append(material(mat) if isinstance(mat,str) else mat)
    for p in o.data.polygons:p.use_smooth=True
    PARTS.append(o);return o

def apply(o,m):
    bpy.context.view_layer.objects.active=o;bpy.ops.object.modifier_apply(modifier=m.name)

def box(name,loc,dim,mat,bevel=.005):
    bpy.ops.mesh.primitive_cube_add(size=1,location=loc);o=bpy.context.object;o.dimensions=dim
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        b=o.modifiers.new('AuthoredEdgeRadius','BEVEL');b.width=bevel;b.segments=4;apply(o,b)
    w=o.modifiers.new('WeightedNormals','WEIGHTED_NORMAL');w.keep_sharp=True;apply(o,w)
    return finish(o,name,mat)

def softbox(name,loc,dim,mat):
    o=box(name,loc,dim,mat,min(dim)*.24)
    s=o.modifiers.new('SoftSewnPanel','SUBSURF');s.levels=2;apply(o,s)
    for v in o.data.vertices:
        x,y,z=v.co;v.co.y+=.0015*math.sin(x*55+z*37)*(1-min(1,abs(z)/(dim[2]/2)))
    return o

def tube(name,points,mat,r=.002,cyclic=False):
    bpy.ops.object.select_all(action='DESELECT')
    c=bpy.data.curves.new(name,'CURVE');c.dimensions='3D';c.bevel_depth=r;c.bevel_resolution=2
    s=c.splines.new('POLY');s.points.add(len(points)-1)
    for p,co in zip(s.points,points):p.co=(*co,1)
    s.use_cyclic_u=cyclic;o=bpy.data.objects.new(name,c);bpy.context.collection.objects.link(o)
    bpy.context.view_layer.objects.active=o;o.select_set(True);bpy.ops.object.convert(target='MESH');o.select_set(False)
    return finish(o,name,mat)

def circle(cx,cy,z,rx,ry,n=64):return [(cx+rx*math.cos(i*2*math.pi/n),cy+ry*math.sin(i*2*math.pi/n),z) for i in range(n)]

def lathe(name,profile,mat,n=80):
    v=[];f=[]
    for r,z in profile:
        v.extend([(r*math.cos(i*2*math.pi/n),r*math.sin(i*2*math.pi/n),z) for i in range(n)])
    for j in range(len(profile)-1):
        for i in range(n):a=j*n+i;b=j*n+(i+1)%n;f.append((a,b,b+n,a+n))
    me=bpy.data.meshes.new(name);me.from_pydata(v,[],f);me.update();o=bpy.data.objects.new(name,me);bpy.context.collection.objects.link(o)
    return finish(o,name,mat)

def planar_uv(o,tile=.4):
    uv=o.data.uv_layers.active or o.data.uv_layers.new(name='UVMap')
    for p in o.data.polygons:
        axes=[i for i in range(3) if i!=max(range(3),key=lambda i:abs(p.normal[i]))]
        for li in p.loop_indices:
            co=o.matrix_world@o.data.vertices[o.data.loops[li].vertex_index].co;uv.data[li].uv=(co[axes[0]]/tile,co[axes[1]]/tile)

def mesh_subset(o,keep,name):
    bm=bmesh.new();bm.from_mesh(o.data)
    bm.faces.ensure_lookup_table()
    bmesh.ops.delete(bm,geom=[f for f in bm.faces if not keep(f)],context='FACES')
    bmesh.ops.delete(bm,geom=[v for v in bm.verts if not v.link_faces],context='VERTS')
    bm.to_mesh(o.data);bm.free();o.data.update();o.name=name

def unity_mat(path):
    text=use(path).read_text();name=path.stem
    m=bpy.data.materials.new(name);m.use_nodes=True;ns=m.node_tree.nodes;lk=m.node_tree.links;s=ns.get('Principled BSDF')
    color=re.search(r'_Color: \{r: ([^,]+), g: ([^,]+), b: ([^,]+), a: ([^}]+)',text)
    if color:s.inputs['Base Color'].default_value=tuple(map(float,color.groups()))
    for prop,inp in [('_Metallic','Metallic'),('_Glossiness','Roughness')]:
        val=float(re.search(r'- '+prop+r': (\S+)',text).group(1));s.inputs[inp].default_value=1-val if inp=='Roughness' else val
    for prop in ['_MainTex','_BumpMap','_MetallicGlossMap']:
        match=re.search(r'- '+prop+r':\s*m_Texture: \{fileID: \d+, guid: ([0-9a-f]+)',text)
        if not match:continue
        guid=match.group(1)
        candidates=[p for p in (R7/'Content/Textures').glob('*.meta') if 'guid: '+guid in p.read_text()]
        if len(candidates)!=1:raise ValueError('R7_TEXTURE_GUID '+guid)
        use(candidates[0]);im=bpy.data.images.load(str(use(candidates[0].with_suffix(''))),check_existing=True)
        im.colorspace_settings.name='sRGB' if prop=='_MainTex' else 'Non-Color'
        t=ns.new('ShaderNodeTexImage');t.image=im
        if prop=='_MainTex':lk.new(t.outputs['Color'],s.inputs['Base Color'])
        elif prop=='_BumpMap':
            n=ns.new('ShaderNodeNormalMap');n.inputs['Strength'].default_value=float(re.search(r'- _BumpScale: (\S+)',text).group(1));lk.new(t.outputs['Color'],n.inputs['Color']);lk.new(n.outputs['Normal'],s.inputs['Normal'])
        else:
            sep=ns.new('ShaderNodeSeparateColor');lk.new(t.outputs['Color'],sep.inputs[0]);lk.new(sep.outputs['Red'],s.inputs['Metallic'])
            inv=ns.new('ShaderNodeMath');inv.operation='SUBTRACT';inv.inputs[0].default_value=1;lk.new(t.outputs['Alpha'],inv.inputs[1]);lk.new(inv.outputs[0],s.inputs['Roughness'])
    return m

def load_k1(name):
    p=use(S1/'Models/Carbine_LOD0.obj');use(p.with_suffix('.mtl'))
    use(S1/'Generated/CarbineVisual.prefab');use(ROOT/'assets-source/s1/zastava-pump/PROVENANCE.md')
    bpy.ops.wm.obj_import(filepath=str(p),forward_axis='NEGATIVE_Z',up_axis='Y')
    objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
    for o in objects:
        # OBJ importer retains its axis conversion in the object transform.
        # Bake it before selecting source-space islands or rotating for display.
        o.data.transform(o.matrix_world);o.matrix_world.identity()
        for i,m in enumerate(o.data.materials):
            path=R7/'Materials'/('Downpipe_DullGalvanizedPaint_r7.mat' if m.name=='Metal' else 'WindowTimber_r7.mat')
            o.data.materials[i]=unity_mat(path)
        if name=='Magazine':
            # The authored detached connected component at (0,-.10,-.17) in
            # Blender source space; exact 56-vertex box from the actual K-1.
            bm=bmesh.new();bm.from_mesh(o.data)
            remaining=set(bm.verts);components=[]
            while remaining:
                target=remaining.pop();island={target};pending=[target]
                while pending:
                    for e in pending.pop().link_edges:
                        for v in e.verts:
                            if v in remaining:remaining.remove(v);island.add(v);pending.append(v)
                center=sum((v.co for v in island),Vector())/len(island)
                if (center-Vector((0,-.10,-.17))).length<.00001:components.append(island)
            if len(components)!=1:raise ValueError('K1_MAGAZINE_ISLAND_MISSING')
            island=components[0]
            bmesh.ops.delete(bm,geom=[v for v in bm.verts if v not in island],context='VERTS')
            bm.to_mesh(o.data);bm.free();o.data.update()
            if len(o.data.vertices)!=56:raise ValueError('K1_MAGAZINE_COMPONENT_MISMATCH')
        if name=='Rifle':o.data.transform(Matrix.Rotation(math.pi/2,4,'Z'))
    return objects,{'source':'existing_K1_Carbine_LOD0','note':'Настоящий вымышленный К-1 S1 с текущими R7материалами; исходная low-poly геометрия сохранена. Магазин выделен из его геометрии.'}

def load_clothes(name):
    use(CHAR/'HANDOFF.md');use(CHAR/'MATERIAL_BINDING.json');use(CHAR/'source_manifest.json')
    p=use(CHAR/'preview/owner-kolya-v1-fbx-preview.blend')
    use(CHAR/'source/VaranBan_KolyaGastroler/KolaGastroler.fbx')
    bpy.ops.wm.open_mainfile(filepath=str(p),load_ui=False,use_scripts=False)
    old=next(o for o in bpy.data.objects if o.type=='MESH' and len(o.data.vertices)>60000)
    me=old.data.copy();me.transform(old.matrix_world)
    o=bpy.data.objects.new(name+'_ActualCharacterSection',me);bpy.context.scene.collection.objects.link(o)
    # Slot 1 is the character-wide loose-thread atlas (also on pants/head),
    # rather than jacket geometry. Keep the actual jacket's slot 0 alone.
    slots={'Torso':{0},'Pants':{2},'Boots':{3}}[name]
    mesh_subset(o,lambda f:f.material_index in slots,o.name)
    for other in list(bpy.data.objects):
        if other!=o:bpy.data.objects.remove(other,do_unlink=True)
    o.data.transform(Matrix.Rotation(-math.pi/2,4,'Z'))
    used_materials={p.material_index for p in o.data.polygons}
    for i in used_materials:
        m=o.data.materials[i]
        for node in m.node_tree.nodes:
            if node.type=='TEX_IMAGE' and node.image:
                p=use(bpy.path.abspath(node.image.filepath));node.image.filepath=str(p)
    return [o],{'source':'owner-kolya-v1_actual_material_sections','materialSlots':sorted(slots),'note':'Реальная одежда текущего CharacterTemplate; выделены собственные грани/UV/текстуры. Это предметный render, не новый wearable prefab.'}

def Backpack():
    softbox('Backpack_SewnMainBody',(0,0,.235),(.31,.16,.43),'CanvasOlive')
    softbox('Backpack_FrontPocket',(0,-.108,.17),(.26,.07,.22),'CanvasOlive')
    softbox('Backpack_TopLid',(0,-.008,.438),(.32,.18,.065),'CanvasOlive')
    for x in [-.165,.165]:softbox('Backpack_SidePocket',(x,.005,.19),(.055,.14,.23),'CanvasOlive')
    for x in [-.095,.095]:
        tube('Backpack_ShoulderStrap',[(x,.085,.39),(x,.15,.34),(x,.17,.21),(x,.11,.06)],'Webbing',.018)
        box('Backpack_FrontCompressionStrap',(x,-.15,.245),(.025,.007,.34),'Webbing',.002)
        box('Backpack_BuckleBody',(x,-.16,.25),(.041,.012,.032),'Polymer',.003)
        for side in [-1,1]:box('Backpack_BuckleOpening',(x+side*.012,-.168,.25),(.009,.005,.017),'Rubber',.001)
    tube('Backpack_CarryHandle',[(-.055,.02,.46),(-.047,.02,.493),(.047,.02,.493),(.055,.02,.46)],'Webbing',.009)
    for z,y,w in [(.268,-.148,.24),(.436,-.101,.28)]:
        tube('Backpack_VisibleZip', [(-w/2,y,z),(w/2,y,z)],'Rubber',.003)
        for i in range(38):box('Backpack_ZipTooth',(-w/2+i*w/37,y-.001,z),(.002,.004,.006),'Steel',.0005)
        box('Backpack_ZipSlider',(.055,y-.005,z),(.013,.008,.012),'Steel',.002)
        tube('Backpack_ZipPull',[(.055,y-.01,z),(.061,y-.013,z-.023),(.049,y-.013,z-.024),(.055,y-.01,z)],'Steel',.0015)
    for x in [-.12,.12]:
        for i in range(28):tube('Backpack_PocketStitch',[(x,-.146,.071+i*.0065),(x,-.147,.074+i*.0065)],'Thread',.00045)

def Knife():
    steel=material('Steel')
    # Real extruded drop-point profile, separate sharpened bevel and spine.
    profile=[(-.022,.13),(-.022,.26),(-.013,.31),(.0,.34),(.019,.29),(.022,.13)]
    verts=[(x,y,z) for y in [-.002,.002] for x,z in profile];n=len(profile)
    faces=[tuple(range(n-1,-1,-1)),tuple(range(n,2*n))]+[(i,(i+1)%n,(i+1)%n+n,i+n) for i in range(n)]
    me=bpy.data.meshes.new('Knife_DropPointBlade');me.from_pydata(verts,[],faces);me.update();o=bpy.data.objects.new('Knife_DropPointBlade',me);bpy.context.collection.objects.link(o);finish(o,o.name,steel)
    b=o.modifiers.new('BladeEdgeBevel','BEVEL');b.width=.0007;b.segments=2;apply(o,b)
    edge=simple('SharpenedSteel',(.57,.6,.61),.18,.9)
    me=bpy.data.meshes.new('Knife_SharpenedEdge');me.from_pydata([(.022,-.0021,.13),(.019,-.0021,.29),(0,-.0021,.34),(.011,-.0035,.286),(.014,-.0035,.13)],[],[(0,1,2,3,4)]);me.update();o=bpy.data.objects.new('Knife_SharpenedEdge',me);bpy.context.collection.objects.link(o);finish(o,o.name,edge)
    box('Knife_FullTang',(0,0,.071),(.031,.008,.135),'Steel',.004)
    for y in [-.009,.009]:box('Knife_HandleScale',(0,y,.067),(.035,.012,.125),'Rubber',.008)
    box('Knife_Guard',(0,0,.133),(.066,.02,.012),'Steel',.004)
    for z in [.027,.066,.104]:
        o=lathe('Knife_HandleRivet',[(0,0),(.003,0),(.003,.003),(0,.003)],'Steel',24);o.rotation_euler.x=math.pi/2;o.location=(0,-.016,z)
    tube('Knife_LanyardRing',[(.006*math.cos(t),0,.005+.006*math.sin(t)) for t in [i*2*math.pi/40 for i in range(40)]],'Steel',.0012,True)
    rotation=Matrix.Rotation(math.radians(-24),4,'Y')
    for o in PARTS:o.matrix_world=rotation@o.matrix_world

def Saline():
    plastic=simple('Saline_TransparentPET',(.93,.97,.99),.13,0,.94)
    liquid=simple('Saline_ClearLiquid',(.84,.94,.98),.06,0,.98)
    lathe('Saline_BottleWall',[(0,.004),(.032,.004),(.035,.008),(.036,.025),(.036,.155),(.033,.171),(.021,.185),(.014,.19),(.014,.207)],plastic,96)
    o=PARTS[-1];s=o.modifiers.new('PETWallThickness','SOLIDIFY');s.thickness=.0007;apply(o,s)
    lathe('Saline_500mlFluid',[(0,.009),(.033,.009),(.033,.155),(.032,.158),(0,.158)],liquid,96)
    lathe('Saline_SealedInfusionCap',[(0,.204),(.017,.204),(.017,.221),(.014,.224),(0,.224)],'Polymer',96)
    lathe('Saline_CapBlueInsert',[(0,.224),(.008,.224),(.008,.226),(0,.226)],simple('Saline_BluePort',(.06,.23,.36),.38),48)
    for z in [.019,.039,.163]:tube('Saline_BottleReinforcement',circle(0,0,z,.036,.036),'Polymer',.00065,True)
    # Text is an authored label texture, attached to the physical bottle.
    label=bpy.data.materials.new('Saline_Label');label.use_nodes=True;ns=label.node_tree.nodes;lk=label.node_tree.links;s=ns.get('Principled BSDF');s.inputs['Roughness'].default_value=.78
    im=bpy.data.images.load(str(use(OUT/'textures/Saline_Label.png')),check_existing=True);t=ns.new('ShaderNodeTexImage');t.image=im;lk.new(t.outputs['Color'],s.inputs['Base Color'])
    v=[];uv=[];f=[]
    for j,z in enumerate([.055,.144]):
        for i in range(49):
            a=-math.pi*.5+(i/48-.5)*math.pi*1.28;v.append((.0368*math.cos(a),.0368*math.sin(a),z));uv.append((i/48,j))
    for i in range(48):f.append((i,i+1,i+50,i+49))
    me=bpy.data.meshes.new('Saline_WrappedLabel');me.from_pydata(v,[],f);me.update();layer=me.uv_layers.new()
    for p in me.polygons:
        for li in p.loop_indices:layer.data[li].uv=uv[me.loops[li].vertex_index]
    o=bpy.data.objects.new('Saline_WrappedLabel',me);bpy.context.collection.objects.link(o);finish(o,o.name,label)

def light(name,loc,power,size,color):
    d=bpy.data.lights.new(name,'AREA');d.energy=power;d.shape='DISK';d.size=size;d.color=color
    o=bpy.data.objects.new(name,d);bpy.context.scene.collection.objects.link(o);o.location=loc;o.rotation_euler=(-o.location).to_track_quat('-Z','Y').to_euler()

def render(name,template):
    reset()
    if name in ['Rifle','Magazine']:objects,info=load_k1(name)
    elif name in ['Torso','Pants','Boots']:objects,info=load_clothes(name)
    else:
        globals()[name]();objects=list(PARTS)
        for o in objects:
            if name!='Saline' or o.name!='Saline_WrappedLabel':planar_uv(o,.4 if name=='Backpack' else .25)
        info={'source':'new_DevGame_editable_geometry','note':'Новый небольшой source-only предмет; геометрия/материалы изготовлены командой. Unity prefab/held/посадка не назначены.'}
    # Keep metric editable meshes, store the studio as a separate presentation.
    points=[o.matrix_world@v.co for o in objects for v in o.data.vertices]
    lo=Vector([min(p[i] for p in points) for i in range(3)]);hi=Vector([max(p[i] for p in points) for i in range(3)])
    info['metricBounds']=[list(lo),list(hi)];info['vertices']=sum(len(o.data.vertices) for o in objects);info['polygons']=sum(len(o.data.polygons) for o in objects)
    for image in bpy.data.images:
        if image.filepath and Path(bpy.path.abspath(image.filepath)).is_file():image.filepath=bpy.path.relpath(bpy.path.abspath(image.filepath),start=str(OUT/'source'))
    bpy.context.scene.camera=None
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'source'/f'{name}.blend'),compress=True,relative_remap=False)
    scale=1.5/max(hi-lo);center=(lo+hi)/2
    for o in objects:o.matrix_world=Matrix.Scale(scale,4)@Matrix.Translation(-center)@o.matrix_world
    scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32;scene.cycles.seed=411;scene.cycles.use_denoising=True
    scene.render.threads_mode='FIXED';scene.render.threads=2
    scene.render.resolution_x=scene.render.resolution_y=512;scene.render.resolution_percentage=100
    scene.render.film_transparent=True;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.image_settings.color_depth='8'
    scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast'
    world=bpy.data.worlds.new('Legacy_StudioFill');world.use_nodes=True;world.node_tree.nodes['Background'].inputs['Color'].default_value=(.55,.62,.72,1);world.node_tree.nodes['Background'].inputs['Strength'].default_value=.5;scene.world=world
    light('Legacy_Key',(-2.5,-4,4),460,3,(1,.92,.84));light('Legacy_Fill',(3,-1,2),230,3,(.78,.88,1));light('Legacy_Rim',(0,3,3),300,2.5,(.9,.96,1))
    d=bpy.data.cameras.new('Legacy_IconCamera');d.type='ORTHO';d.ortho_scale=1
    camera=bpy.data.objects.new('Legacy_IconCamera',d);scene.collection.objects.link(camera)
    camera.location=(0,-5,1.8) if name=='Rifle' else ((1.2,-5,1.25) if name in ['Torso','Pants'] else (2.5,-5,2.3))
    if name=='Saline':camera.location=(.5,-5,1.6)
    camera.rotation_euler=(-camera.location).to_track_quat('-Z','Y').to_euler()
    if name=='Rifle':camera.rotation_euler.rotate_axis('Z',math.radians(-24))
    scene.camera=camera;bpy.context.view_layer.update()
    points=[o.matrix_world@v.co for o in objects for v in o.data.vertices]
    projected=[world_to_camera_view(scene,camera,p) for p in points]
    d.ortho_scale=max(max(p[i] for p in projected)-min(p[i] for p in projected) for i in range(2))/.85
    bpy.context.view_layer.update();projected=[world_to_camera_view(scene,camera,p) for p in points]
    delta=[((max(p[i] for p in projected)+min(p[i] for p in projected))/2-.5)*d.ortho_scale for i in range(2)]
    camera.location+=camera.rotation_euler.to_matrix()@Vector((*delta,0));bpy.context.view_layer.update()
    scene.render.filepath=str(OUT/'icons'/f'{name}.png');bpy.ops.render.render(write_still=True)
    info.update(itemType=name,templateId=template,sourceBlend=f'source/{name}.blend',output=f'icons/{name}.png',status='source_rendered_not_native_verified')
    REPORT[name]=info;print('LEGACY_PREVIEW_READY',name,flush=True)

for directory in ['source','textures','icons']:(OUT/directory).mkdir(exist_ok=True)
for name,template in ITEMS:
    if not ONLY or name in ONLY:render(name,template)
use(ROOT/'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs')
report_path=OUT/'RENDER_REPORT.json';report=json.loads(report_path.read_text()) if report_path.exists() else {};report.update(REPORT);J(report_path,report)
hash_path=OUT/'SOURCE_SHA256.json';hashes=json.loads(hash_path.read_text()) if hash_path.exists() else {};hashes.update({str(p.relative_to(ROOT)):hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(SOURCES)});J(hash_path,hashes)
print('LEGACY_BATCH_COMPLETE',len(REPORT),flush=True)
