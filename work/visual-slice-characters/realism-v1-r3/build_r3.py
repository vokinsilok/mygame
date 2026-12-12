"""Авторский статичный бюст r3: анатомический источник CC0, полевая куртка и новый groom."""
import bpy,bmesh,math,json,shutil,sys
import numpy as np
from pathlib import Path
from mathutils import Vector
from mathutils.bvhtree import BVHTree
sys.path.insert(0,str(Path(__file__).parent))
from geometry import make_mesh,material,apply_modifier,sew,patch,curve_mesh
ROOT=Path.cwd();OUT=ROOT/'assets-source/visual-slice/characters/realism-v1-r3';WORK=ROOT/'work/visual-slice-characters/realism-v1-r3';OLD=ROOT/'assets-source/visual-slice/characters/realism-v1-r2';TEX=OUT/'textures'
shutil.copytree(OLD/'textures',TEX,dirs_exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(OLD/'REALISM-CHAR-001-r2-short04-source.blend'),load_ui=False,use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4;scene.cycles.device='CPU'
original=bpy.data.objects['RealismMale_Source'];reference_hair=bpy.data.objects['RealismMale_Source.short04'];reference_brows=bpy.data.objects['RealismMale_Source.eyebrow009']
# Исходные MPFB helpers доступны только в construction reference, не в экспорте.
for mod in original.modifiers:mod.show_viewport=False;mod.show_render=False
bpy.context.view_layer.update();dg=bpy.context.evaluated_depsgraph_get();ev=original.evaluated_get(dg);raw=bpy.data.meshes.new_from_object(ev,depsgraph=dg,preserve_all_data_layers=True)
raw_co=[original.matrix_world@v.co for v in raw.vertices];raw_uv=raw.uv_layers.active.data
body_ids={v.index for v in original.data.vertices if any(g.group==original.vertex_groups['body'].index and g.weight>.1 for g in v.groups)}
helper_ids={v.index for v in original.data.vertices if any(g.group==original.vertex_groups['helper-tights'].index and g.weight>.1 for g in v.groups)}
# Сохраняем мировую геометрию reference-частей до скрытия старой оболочки.
def world_copy(ob,name):
    evaluated=ob.evaluated_get(dg);me=bpy.data.meshes.new_from_object(evaluated,depsgraph=dg,preserve_all_data_layers=True)
    for v in me.vertices:v.co=ob.matrix_world@v.co
    new=bpy.data.objects.new(name,me);scene.collection.objects.link(new);return new
hair_scaffold=world_copy(reference_hair,'CONSTRUCTION_ScalpGuide');brow_scaffold=world_copy(reference_brows,'CONSTRUCTION_BrowGuide')
eyes=world_copy(bpy.data.objects['RealismMale_Source.high-poly'],'R3_Eyes');cornea=world_copy(bpy.data.objects['RealismMale_Cornea'],'R3_Cornea')
for ob in list(scene.objects):
    if ob.type=='MESH' and ob not in [hair_scaffold,brow_scaffold,eyes,cornea]:ob.hide_render=True;ob.hide_set(True)
# Новая editable skin surface, настоящая топология HM08; низ бюста скрыт в стойке воротника.
selected=[p for p in raw.polygons if all(v in body_ids for v in p.vertices) and all(raw_co[v].z>1.50 for v in p.vertices)]
ids=sorted({v for p in selected for v in p.vertices});mapping={old:i for i,old in enumerate(ids)}
faces=[[mapping[v] for v in p.vertices] for p in selected];uvs=[[tuple(raw_uv[li].uv) for li in p.loop_indices] for p in selected]
head=make_mesh('R3_HeadNeck',[raw_co[i] for i in ids],faces,None,uvs);head.data.materials.append(original.data.materials[0].copy());head.data.materials[0].name='R3_Skin'
# Локальная анатомическая коррекция нижнего века и посадки глаза, в метрах.
max_lid=0
for v in head.data.vertices:
    x,y,z=v.co;front=max(0,min(1,(-y-.09)/.04));w=math.exp(-((abs(x)-.032)/.017)**2-((z-1.678)/.0035)**2)*front
    v.co.z+=.0005*w;v.co.y-=.00025*w;max_lid=max(max_lid,.0005*w)
for ob in [eyes,cornea]:
    for v in ob.data.vertices:v.co.y+=.00065
sub=head.modifiers.new('ConsistentHeadSubdivision','SUBSURF');sub.levels=1;sub.render_levels=1
# Анатомическая quad-направляющая одежды преобразуется в собственный рабочий крой.
sel=[p for p in raw.polygons if all(v in helper_ids for v in p.vertices)]
ids=sorted({v for p in sel for v in p.vertices});mapping={old:i for i,old in enumerate(ids)}
jacket=make_mesh('R3_FieldJacket',[raw_co[i] for i in ids],[[mapping[v] for v in p.vertices] for p in sel])
bm=bmesh.new();bm.from_mesh(jacket.data)
for point,normal,clear_outer in [((0,0,1.075),(0,0,1),False),((0,0,1.575),(0,0,1),True),((.455,0,0),(1,0,0),True),((-.455,0,0),(-1,0,0),True)]:
    bmesh.ops.bisect_plane(bm,geom=list(bm.verts)+list(bm.edges)+list(bm.faces),plane_co=point,plane_no=normal,clear_outer=clear_outer,clear_inner=not clear_outer,dist=.00001)
bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(jacket.data);bm.free()
sub=jacket.modifiers.new('PatternSurface','SUBSURF');sub.levels=2;sub.render_levels=2;apply_modifier(jacket,sub)
fixed_normals=[v.normal.copy() for v in jacket.data.vertices]
for v,normal in zip(jacket.data.vertices,fixed_normals):
    x,y,z=v.co;ease=.012 if abs(x)<.22 else .009
    armpit=math.exp(-((abs(x)-.25)/.065)**2-((z-1.365)/.09)**2)
    elbow=math.exp(-((abs(x)-.365)/.075)**2-((z-1.245)/.08)**2)
    fold=.0015*armpit*math.sin((z+.55*abs(x))*110)+.0018*elbow*math.sin(z*95+abs(x)*70)
    v.co+=normal*(ease+fold)
jacket.data.update()
# UV с физическим масштабом для повторяемого полотна, не глобальный шум.
for p in jacket.data.polygons:
    dominant=max(range(3),key=lambda i:abs(p.normal[i]))
    for li in p.loop_indices:
        co=jacket.data.vertices[jacket.data.loops[li].vertex_index].co
        jacket.data.uv_layers.active.data[li].uv=((co.y if dominant==0 else co.x)*3,co.z*3)
cloth=material('R3_SlateCanvas',(.105,.124,.14),.8);jacket.data.materials.append(cloth)
seammat=material('R3_Stitch',(.095,.105,.11),.84);hardware=material('R3_DarkHardware',(.045,.052,.055),.52,.7)
# Геометрический воротник: кольцо с передним разрезом, без лацканов.
verts=[];n=48
for row in range(4):
    z=[1.565,1.602,1.602,1.565][row];inside=row>=2
    for j in range(n):
        a=j*2*math.pi/n;rx=([.082,.069,.067,.080][row]);ry=([.056,.050,.048,.054][row])
        verts.append((rx*math.cos(a),-.025+ry*math.sin(a),z))
fs=[]
for row in range(3):
    for j in range(n):
        mid=(Vector(verts[row*n+j])+Vector(verts[row*n+(j+1)%n]))*.5
        if mid.y<-.067 and abs(mid.x)<.012:continue
        fs.append((row*n+j,row*n+(j+1)%n,(row+1)*n+(j+1)%n,(row+1)*n+j))
collar=make_mesh('R3_StandCollar',verts,fs,cloth)
# Карманы/планка следуют реальной кривой наружного полотна.
bpy.context.view_layer.update();tree=BVHTree.FromObject(jacket,bpy.context.evaluated_depsgraph_get())
def front(x,z):
    hit=tree.ray_cast(Vector((x,-.6,z)),Vector((0,1,0)))
    return hit[0].y if hit[0] is not None else -.11
parts=[head,eyes,cornea,jacket,collar]
for sign in [-1,1]:
    x=sign*.10;z=1.38;w=.103;h=.112
    parts.append(patch('R3_ChestPocket',front,x,z,w,h,cloth));parts.append(patch('R3_PocketFlap',front,x,z+h/2-.008,w+.006,.031,cloth,True))
    for xx in [x-w*.43,x+w*.43]:parts.append(sew('R3_PocketStitch',[(xx,front(xx,zz)-.006,zz) for zz in np.linspace(z-h*.43,z+h*.43,12)],seammat,.00014))
    parts.append(sew('R3_PocketLowerStitch',[(xx,front(xx,z-h*.43)-.006,z-h*.43) for xx in np.linspace(x-w*.43,x+w*.43,12)],seammat,.00014))
    # Плоская кнопка с реальным ободом.
    vs=[]
    for yy in [-.002,.002]:
        for j in range(16):
            a=j*2*math.pi/16;vs.append((x+.004*math.cos(a),front(x,z+h/2-.012)-.009+yy,z+h/2-.012+.004*math.sin(a)))
    fs=[tuple(range(16)),tuple(reversed(range(16,32)))]+[(j,(j+1)%16,(j+1)%16+16,j+16) for j in range(16)]
    parts.append(make_mesh('R3_Snap',vs,fs,hardware))
# Узкая застёжка и рабочие швы, без принта прежней рубашки.
for xx in [-.006,.006]:parts.append(sew('R3_PlacketStitch',[(xx,front(xx,z)-.004,z) for z in np.linspace(1.09,1.57,55)],seammat,.00014))
parts.append(sew('R3_Zipper',[(0,front(0,z)-.004,z) for z in np.linspace(1.085,1.575,70)],hardware,.0016))
solid=jacket.modifiers.new('FabricThickness','SOLIDIFY');solid.thickness=.0018;solid.offset=0;apply_modifier(jacket,solid)
# Остальные стадии добавляются ниже: карты зон и направленный hair/brow groom.
from groom import groom
from zones import skin_zones,cloth_maps
# Каждый render использует экспортируемые изображения, без post-process дорисовки.
for image in list(bpy.data.images):
    if image.filepath:
        oldpath=Path(bpy.path.abspath(image.filepath));candidate=TEX/oldpath.name
        if candidate.is_file():image.filepath=str(candidate)
skin_image=bpy.data.images.load(str(TEX/'middleage_lightskinned_male_diffuse.png'),check_existing=True)
albedo,roughness,packed,zone_report=skin_zones(head,hair_scaffold,TEX,skin_image)
sm=head.data.materials[0];nt=sm.node_tree;nt.nodes.clear();p=nt.nodes.new('ShaderNodeBsdfPrincipled');out=nt.nodes.new('ShaderNodeOutputMaterial');nt.links.new(p.outputs[0],out.inputs['Surface']);p.inputs['Specular IOR Level'].default_value=.27;p.inputs['Subsurface Weight'].default_value=.02;p.inputs['Subsurface Scale'].default_value=.0012
for image,socket in [(albedo,'Base Color'),(roughness,'Roughness')]:
    tx=nt.nodes.new('ShaderNodeTexImage');tx.image=image;nt.links.new(tx.outputs['Color'],p.inputs[socket])
normal_image=bpy.data.images.load(str(TEX/'DevGame_skin_micro_normal.png'),check_existing=True);normal_image.colorspace_settings.name='Non-Color';tx=nt.nodes.new('ShaderNodeTexImage');tx.image=normal_image;nm=nt.nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.12;nt.links.new(tx.outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs[0],p.inputs['Normal'])
canvas_maps=cloth_maps(cloth,TEX)
hair,brows,groom_report=groom(head,hair_scaffold,brow_scaffold,TEX);parts.extend([hair,brows])
for ob,name in [(eyes,'R3_EyeAlpha'),(cornea,'R3_Cornea')]:
    oldmat=ob.data.materials[0];newmat=oldmat.copy();newmat.name=name;ob.data.materials.clear();ob.data.materials.append(newmat)
# В source остаётся только необходимая construction-анатомия и направляющие, не classic suit.
for ob in list(scene.objects):
    if ob.type=='MESH' and ob not in parts and ob not in [original,hair_scaffold,brow_scaffold]:bpy.data.objects.remove(ob,do_unlink=True)
original.name='CONSTRUCTION_MPFB_Body';original.hide_render=True;original.hide_set(True)
for ob in [hair_scaffold,brow_scaffold]:ob.hide_render=True;ob.hide_set(True)
# Source и FBX совпадают по уровню видимой геометрии головы.
for ob in parts:ob.hide_render=False;ob.hide_set(False)
bpy.context.view_layer.update();dg=bpy.context.evaluated_depsgraph_get();exports=[]
coll=bpy.data.collections.new('EXPORT_R3');scene.collection.children.link(coll)
for ob in parts:
    ev=ob.evaluated_get(dg);me=bpy.data.meshes.new_from_object(ev,depsgraph=dg,preserve_all_data_layers=True)
    for v in me.vertices:v.co=ob.matrix_world@v.co
    baked=bpy.data.objects.new(ob.name+'_Export',me);coll.objects.link(baked);baked.hide_render=True;exports.append(baked)
bpy.ops.object.select_all(action='DESELECT')
for ob in exports:ob.select_set(True)
bpy.context.view_layer.objects.active=exports[0]
bpy.ops.export_scene.fbx(filepath=str(OUT/'REALISM-CHAR-001-r3-bust.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,path_mode='RELATIVE')
for ob in exports:ob.hide_set(True)
# Одинаковая нейтральная студия для front/profile/three-quarter.
for ob in list(scene.objects):
    if ob.type in ['LIGHT','CAMERA']:bpy.data.objects.remove(ob,do_unlink=True)
scene.world=bpy.data.worlds.new('FixedR3Studio');scene.world.use_nodes=True;scene.world.node_tree.nodes['Background'].inputs['Color'].default_value=(.12,.14,.15,1);scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value=.5
for loc,power,size in [((1,-2,3),180,2),((-2,-1,2),90,2),((0,2,3),200,2)]:
    bpy.ops.object.light_add(type='AREA',location=loc);l=bpy.context.object;l.data.energy=power;l.data.size=size;l.rotation_euler=(Vector((0,0,1.6))-l.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add();camera=bpy.context.object;scene.camera=camera;camera.data.type='ORTHO';camera.data.ortho_scale=.53
scene.render.engine='CYCLES';scene.cycles.device='CPU';scene.cycles.samples=32;scene.cycles.use_denoising=False;scene.render.threads_mode='FIXED';scene.render.threads=4;scene.render.resolution_x=800;scene.render.resolution_y=1000;scene.render.resolution_percentage=100
for image in bpy.data.images:
    if image.filepath and Path(bpy.path.abspath(image.filepath)).is_file():image.pack()
report={'task':'REALISM-CHAR-001-r3','head_lid_max_raise_m':max_lid,'eye_recess_m':.00065,'jacket_origin':'MPFB CC0 helper-tights anatomical quad guide, our pattern cuts/ease/folds/pockets/collar/seams','old_suit_exported':False,'skin_zones':zone_report,'groom':groom_report,'export_objects':[{'name':ob.name,'vertices':len(ob.data.vertices),'triangles':sum(len(p.vertices)-2 for p in ob.data.polygons)} for ob in exports],'threads':4,'rig':None,'unity_verified':False}
(OUT/'author-build.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
views=[('front',(0,-3,1.66),(0,-.04,1.64),.53),('profile',(3,-.04,1.66),(0,-.04,1.64),.53),('three-quarter',(1.2,-1.4,1.68),(0,-.04,1.64),.53),('upperbody',(.25,-3,1.65),(0,-.02,1.35),.91)]
for label,loc,target,scale in views:
    camera.location=loc;camera.rotation_euler=(Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.ortho_scale=scale;scene.render.filepath=str(OUT/('source-'+label+'.png'))
    if label=='front':bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'REALISM-CHAR-001-r3-source.blend'))
    bpy.ops.render.render(write_still=True)
print('R3_SOURCE_EXPORT_RENDER_COMPLETE')
