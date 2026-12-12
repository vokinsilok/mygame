"""REALISM-ENV-001: метрический фасадный узел и ведро.

Геометрия и сборка — DevGame. Фототекстуры — CC0 Poly Haven, их авторы
и неизменённые исходники отдельно в vendor/. Никаких runtime API.
Запускать только для draft этой новой версии; freeze фиксирует manifest.
"""
from __future__ import annotations
import bpy, math, json, shutil
from pathlib import Path
from mathutils import Vector

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT.parents[3]/'work/visual-slice-environment/realism-v1'
TEX=ROOT/'textures';VENDOR=ROOT/'vendor'; EXPORT=ROOT/'export'
for p in (TEX,EXPORT,OUT):p.mkdir(parents=True,exist_ok=True)
bpy.ops.object.select_all(action='SELECT');bpy.ops.object.delete(use_global=False)
scene=bpy.context.scene;scene.render.engine='CYCLES';scene.cycles.samples=48;scene.cycles.use_denoising=True
scene.render.threads_mode='FIXED';scene.render.threads=4
scene.unit_settings.system='METRIC';scene.unit_settings.scale_length=1
MATS={};REG={};FACADE=[];PROP=[];GROUND=[]


def image(path:Path,noncolor:bool=False):
    img=bpy.data.images.load(str(path),check_existing=True)
    if noncolor:img.colorspace_settings.name='Non-Color'
    return img


def source_path(asset:str,channel:str)->Path:
    info=json.loads((VENDOR/asset/'files.json').read_text());k='jpg' if channel in ('Diffuse','Rough','AO') else ('exr' if 'exr' in info[channel]['2k'] else 'jpg')
    return VENDOR/asset/info[channel]['2k'][k]['url'].rsplit('/',1)[1]


def convert_maps(asset:str)->dict:
    result={}
    for channel,suffix in [('Diffuse','BaseColor'),('nor_gl','Normal'),('Rough','Roughness'),('AO','AO'),('Displacement','Height')]:
        src=source_path(asset,channel);im=image(src,channel!='Diffuse');target=TEX/f'{asset}_{suffix}.png'
        im.pixels[0]  # Принудительно загрузить lazy-buffer до смены пути.
        im.file_format='PNG';im.filepath_raw=str(target);im.save();result[suffix]=target
    return result


def material(name:str,asset:str|None=None,tile:float=1,tint=(1,1,1,1),rough:float=.75,metal:float=0,normal_strength:float=.65,glass:bool=False):
    mat=bpy.data.materials.new(name);mat.use_nodes=True;n=mat.node_tree.nodes;l=mat.node_tree.links;p=n.get('Principled BSDF')
    p.inputs['Base Color'].default_value=tint;p.inputs['Roughness'].default_value=rough;p.inputs['Metallic'].default_value=metal
    maps={}
    if asset:
        maps=convert_maps(asset)
        for channel,slot in [('BaseColor','Base Color'),('Roughness','Roughness')]:
            tex=n.new('ShaderNodeTexImage');tex.image=image(maps[channel],channel!='BaseColor')
            if channel=='BaseColor' and tint!=(1,1,1,1):
                mix=n.new('ShaderNodeMixRGB');mix.blend_type='MULTIPLY';mix.inputs[0].default_value=1;mix.inputs[2].default_value=tint;l.new(tex.outputs['Color'],mix.inputs[1]);l.new(mix.outputs[0],p.inputs[slot])
            else:l.new(tex.outputs['Color'],p.inputs[slot])
        tex=n.new('ShaderNodeTexImage');tex.image=image(maps['Normal'],True);nm=n.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=normal_strength;l.new(tex.outputs['Color'],nm.inputs['Color']);l.new(nm.outputs[0],p.inputs['Normal'])
    if glass:
        rough=.12  # Эффективная roughness стекла должна попасть также в registry/packed map.
        p.inputs['Transmission Weight'].default_value=1;p.inputs['IOR'].default_value=1.52;p.inputs['Roughness'].default_value=rough
    MATS[name]=mat
    REG[name]={'shader':'Standard','asset_source':asset,'base_color_tint':list(tint),'metallic':metal,'roughness_fallback':rough,'normal_strength':normal_strength,'tile_m':tile,'maps':{k:str(v.relative_to(ROOT)) for k,v in maps.items()},'alpha_mode':'Transparent' if glass else 'Opaque','glass_preview_physics':'Cycles transmission/IOR; Standard transparent approximation requires Unity verification' if glass else None}
    if glass:REG[name]['standard_alpha']=0.0
    return mat


def uv_project(ob,tile:float,wood_axis:int|None=None,offset:float=.1):
    mesh=ob.data;uv=mesh.uv_layers.active or mesh.uv_layers.new(name='UV0')
    # Проекция в физических единицах, ветви UV древесины идут вдоль детали.
    for poly in mesh.polygons:
        dominant=max(range(3),key=lambda a:abs(poly.normal[a]))
        for li in poly.loop_indices:
            p=ob.matrix_world@mesh.vertices[mesh.loops[li].vertex_index].co
            if wood_axis is not None:
                cross_axis=0 if wood_axis!=0 else 2
                coord=(offset+p[cross_axis]/tile,p[wood_axis]/tile+.12)
            elif dominant==1:coord=(p.x/tile+.5,p.z/tile)
            elif dominant==0:coord=(p.y/tile+.5,p.z/tile)
            else:coord=(p.x/tile+.5,p.y/tile)
            uv.data[li].uv=coord


def finalize(ob,name,mat,group,bevel=.0015,wood_axis=None):
    ob.name=name;ob.data.materials.append(mat);bpy.context.view_layer.objects.active=ob
    bpy.ops.object.transform_apply(location=False,rotation=False,scale=True)
    if bevel:
        mod=ob.modifiers.new('Микрофаска реальной кромки','BEVEL');mod.width=bevel;mod.segments=3;mod.limit_method='ANGLE'
        bpy.ops.object.modifier_apply(modifier=mod.name)
        wn=ob.modifiers.new('Нормали плоских поверхностей','WEIGHTED_NORMAL');wn.keep_sharp=True;wn.weight=50
        bpy.ops.object.modifier_apply(modifier=wn.name)
    uv_project(ob,REG[mat.name]['tile_m'],wood_axis)
    group.append(ob);return ob


def box(name,loc,size,mat,group=FACADE,bevel=.0015,wood_axis=None):
    bpy.ops.mesh.primitive_cube_add(size=1,location=loc);ob=bpy.context.object;ob.dimensions=size
    return finalize(ob,name,mat,group,bevel,wood_axis)


def cylinder(name,a,b,r,mat,group=FACADE,vertices=32):
    a,b=Vector(a),Vector(b);d=b-a;bpy.ops.mesh.primitive_cylinder_add(vertices=vertices,radius=r,depth=d.length,location=(a+b)/2)
    ob=bpy.context.object;ob.rotation_euler=d.to_track_quat('Z','Y').to_euler();return finalize(ob,name,mat,group,.0007)


def curve(name,pts,r,mat,group=FACADE):
    cu=bpy.data.curves.new(name,'CURVE');cu.dimensions='3D';cu.resolution_u=16;cu.bevel_depth=r;cu.bevel_resolution=4;cu.use_fill_caps=False
    spline=cu.splines.new('BEZIER');spline.bezier_points.add(len(pts)-1)
    for p,co in zip(spline.bezier_points,pts):p.co=co;p.handle_left_type='AUTO';p.handle_right_type='AUTO'
    ob=bpy.data.objects.new(name,cu);bpy.context.collection.objects.link(ob);bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob;bpy.ops.object.convert(target='MESH')
    return finalize(ob,name,mat,group,0)


# Исходные сканы2K сохраняются vendor/; PNG конверсия отдельно, без чужого авторства.
plaster=material('Facade_DryPlaster','plastered_wall_02',2.23)
worn=material('Facade_DampPlaster','worn_plaster_wall',1.8,normal_strength=.6)
concrete=material('Concrete_Plinth','concrete_wall_004',2,tint=(.58,.60,.56,1),normal_strength=.8)
wood=material('Weathered_WindowTimber','wood_planks_grey',1.5,normal_strength=.45)
metal=material('Oxidized_PaintedSteel','rusty_metal_02',1,rough=.73,metal=.02,normal_strength=.45)
earth=material('Damp_LeafLitter','brown_mud_leaves_01',1.3,normal_strength=.7)
putty=material('Aged_WindowPutty',None,tint=(.43,.43,.36,1),rough=.91)
rubber=material('Dark_WeatherSeal',None,tint=(.017,.021,.018,1),rough=.84)
steel=material('Bare_SteelFastener',None,tint=(.27,.29,.26,1),rough=.43,metal=.83)
glass=material('Dusty_WindowGlass',None,tint=(.86,.92,.88,1),glass=True)
interior=material('Unlit_InteriorBackdrop',None,tint=(.035,.043,.035,1),rough=.92)

# Главная штукатурка: реальные сканы, локальное увлажнение нижней части.
# Сначала запекается плоский4K PBR-атлас; он же используется Standard-материалом.
def bake_wall_atlas():
    bpy.ops.mesh.primitive_plane_add(size=3,location=(0,0,-10));ob=bpy.context.object;ob.name='BakeOnly_Facade_PBR';ob.data.materials.clear()
    mat=bpy.data.materials.new('BakeOnly_WallBlend');mat.use_nodes=True;n=mat.node_tree.nodes;l=mat.node_tree.links;n.clear()
    output=n.new('ShaderNodeOutputMaterial');emit=n.new('ShaderNodeEmission');l.new(emit.outputs[0],output.inputs['Surface'])
    coord=n.new('ShaderNodeTexCoord');separate=n.new('ShaderNodeSeparateXYZ');l.new(coord.outputs['UV'],separate.inputs[0])
    noise=n.new('ShaderNodeTexNoise');noise.inputs['Scale'].default_value=19;noise.inputs['Detail'].default_value=2;l.new(coord.outputs['UV'],noise.inputs['Vector'])
    band=n.new('ShaderNodeMapRange');band.clamp=True;band.inputs['From Min'].default_value=.14;band.inputs['From Max'].default_value=.34;band.inputs['To Min'].default_value=.8;band.inputs['To Max'].default_value=0;l.new(separate.outputs['Y'],band.inputs['Value'])
    mask=n.new('ShaderNodeMath');mask.operation='MULTIPLY';l.new(noise.outputs['Fac'],mask.inputs[0]);l.new(band.outputs['Result'],mask.inputs[1])
    mappings={}
    for asset,tile in [('plastered_wall_02',2.23),('worn_plaster_wall',1.8)]:
        mapping=n.new('ShaderNodeVectorMath');mapping.operation='MULTIPLY';mapping.inputs[1].default_value=(3/tile,3/tile,1);l.new(coord.outputs['UV'],mapping.inputs[0]);mappings[asset]=mapping
    ob.data.materials.append(mat)
    result={}
    for channel,suffix in [('Diffuse','BaseColor'),('Rough','Roughness'),('nor_gl','Normal'),('AO','AO')]:
        textures=[]
        for asset in mappings:
            tx=n.new('ShaderNodeTexImage');tx.image=image(source_path(asset,channel),channel!='Diffuse');l.new(mappings[asset].outputs[0],tx.inputs['Vector']);textures.append(tx)
        mix=n.new('ShaderNodeMixRGB');mix.blend_type='MIX';l.new(mask.outputs[0],mix.inputs[0]);l.new(textures[0].outputs['Color'],mix.inputs[1]);l.new(textures[1].outputs['Color'],mix.inputs[2]);l.new(mix.outputs[0],emit.inputs['Color'])
        target=bpy.data.images.new('FacadeAtlas_'+suffix,4096,4096,alpha=False,float_buffer=False);target.colorspace_settings.name='sRGB' if channel=='Diffuse' else 'Non-Color'
        bake=n.new('ShaderNodeTexImage');bake.image=target;n.active=bake;bpy.context.view_layer.objects.active=ob;bpy.ops.object.select_all(action='DESELECT');ob.select_set(True)
        scene.cycles.samples=1;bpy.ops.object.bake(type='EMIT',margin=4,use_clear=True)
        path=TEX/f'Facade_Atlas_{suffix}.png';target.filepath_raw=str(path);target.file_format='PNG';target.save();result[suffix]=path
        # Ноды временного bake-канала удаляются; исходные изображения сохранены.
        n.remove(bake);n.remove(mix)
        for tx in textures:n.remove(tx)
    bpy.data.objects.remove(ob,do_unlink=True)
    final=bpy.data.materials.new('Facade_BakedPhotographicPlaster');final.use_nodes=True;n=final.node_tree.nodes;l=final.node_tree.links;p=n.get('Principled BSDF')
    for ch,slot in [('BaseColor','Base Color'),('Roughness','Roughness')]:
        tx=n.new('ShaderNodeTexImage');tx.image=image(result[ch],ch!='BaseColor');l.new(tx.outputs['Color'],p.inputs[slot])
    tx=n.new('ShaderNodeTexImage');tx.image=image(result['Normal'],True);nm=n.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.65;l.new(tx.outputs['Color'],nm.inputs['Color']);l.new(nm.outputs[0],p.inputs['Normal'])
    REG[final.name]={'shader':'Standard','asset_source':['plastered_wall_02','worn_plaster_wall'],'tile_m':3,'maps':{k:str(v.relative_to(ROOT)) for k,v in result.items()},'normal_strength':.65,'metallic':0,'alpha_mode':'Opaque','adaptation':'4K PBR atlas, photographic plaster; dampness mask confined to lower facade, no baked contact lights'};MATS[final.name]=final
    scene.cycles.samples=48
    return final

wallmat=bake_wall_atlas()
wall=box('Wall_3000mm_thickness320mm',(0,.16,1.69),(3,.32,2.62),wallmat,bevel=0)
# Проём насквозь, не нарисованное тёмное окно.
cut=box('Temporary_WindowVoid',(0,.16,1.73),(1.32,.8,1.54),plaster,group=[],bevel=0)
bpy.context.view_layer.objects.active=wall;mod=wall.modifiers.new('Сквозной оконный проём','BOOLEAN');mod.operation='DIFFERENCE';mod.object=cut;bpy.ops.object.modifier_apply(modifier=mod.name);bpy.data.objects.remove(cut,do_unlink=True)
bev=wall.modifiers.new('Кромка штукатурки2мм','BEVEL');bev.width=.002;bev.segments=3;bpy.ops.object.modifier_apply(modifier=bev.name);uv_project(wall,3)
# Небольшой поворот стены показывает толщину узла; это фрагмент, не целый дом.
box('Right_WallReturn',(1.38,.49,1.69),(.24,.65,2.62),wallmat,bevel=.002)
box('Concrete_Plinth',(0,.15,.19),(3.015,.36,.38),concrete,bevel=.004)
box('Plinth_UpperDrip',(0,-.018,.385),(3.025,.075,.055),concrete,bevel=.003)

# Реальные деревянные рамы, рейки, стекло и штукатурные откосы.
for x in (-.617,.617):box('FixedFrame_Vertical',(x,.178,1.73),(.070,.12,1.49),wood,wood_axis=2)
for z in (1.015,2.445):box('FixedFrame_Horizontal',(0,.178,z),(1.22,.12,.070),wood,wood_axis=0)
for x in (-.704,.704):box('FacadeCasing_Vertical',(x,-.016,1.73),(.085,.035,1.70),wood,wood_axis=2)
box('FacadeCasing_Top',(0,-.016,2.565),(1.50,.035,.08),wood,wood_axis=0)
for center in (-.291,.291):
    for x in (center-.272,center+.272):box('Casement_Stile',(x,.098,1.73),(.045,.068,1.34),wood,wood_axis=2)
    for z in (1.082,1.952,2.378):box('Casement_Rail',(center,.098,z),(.54,.068,.044),wood,wood_axis=0)
    for z,h in [(1.515,.82),(2.164,.38)]:
        box('WindowPane_3mm',(center,.143,z),(.487,.003,h),glass,bevel=.0003)
        for sign in (-1,1):box('GlazingPutty_Edge',(center+sign*.247,.130,z),(.009,.016,h+.016),putty,bevel=.001)
        for sign in (-1,1):box('GlazingPutty_Rail',(center,.130,z+sign*(h/2+.005)),(.502,.016,.009),putty,bevel=.001)
# Шов уплотнения и оконный крепёж не заменяются толстыми чёрными полосами.
box('CenterWeatherSeal',(0,.123,1.73),(.009,.008,1.30),rubber,bevel=.0003)
for x in (-.594,.594):
    for z in (1.26,2.18):
        cylinder('Hinge_Pin',(x,.045,z-.028),(x,.045,z+.028),.006,metal,vertices=16)
        box('Hinge_Plate',(x,.061,z),(.033,.009,.065),metal,bevel=.0008)
        for dz in (-.020,.020):cylinder('Slotted_Screw',(x,.052,z+dz),(x,.047,z+dz),.003,steel,vertices=12)
curve('Window_Handle',[(-.031,.039,1.74),(-.031,.016,1.74),(-.031,.009,1.81),(-.031,.037,1.81)],.004,steel)

# Подоконник клиновидный: вода уходит наружу, снизу капельник.
verts=[(-.80,.25,.955),(.80,.25,.955),(.80,-.28,.91),(-.80,-.28,.91),(-.80,.25,.903),(.80,.25,.903),(.80,-.28,.858),(-.80,-.28,.858)]
faces=[(0,3,2,1),(4,5,6,7),(0,1,5,4),(1,2,6,5),(2,3,7,6),(3,0,4,7)]
mesh=bpy.data.meshes.new('Sill_Wedge');mesh.from_pydata(verts,[],faces);mesh.update();ob=bpy.data.objects.new('CastSill_45mmSlope',mesh);bpy.context.collection.objects.link(ob);finalize(ob,ob.name,concrete,FACADE,.002)
box('Sill_DripGroove',(0,-.236,.854),(1.47,.006,.005),rubber,bevel=.0004)
# За стеклом только неглубокая затенённая полость, не обещание интерьера.
box('Window_Recess_Back',(0,.66,1.73),(1.30,.035,1.5),interior,bevel=0)
for x in (-.65,.65):box('Window_Recess_Side',(x,.47,1.73),(.025,.37,1.5),plaster,bevel=.001)

# Водосток с открытым срезом и отдельными хомутами.
pipe=curve('Downpipe_90mm',[(1.155,-.105,2.92),(1.155,-.105,2.55),(1.155,-.105,.43),(1.155,-.18,.27),(1.155,-.35,.20)],.045,metal)
bpy.context.view_layer.objects.active=pipe;sol=pipe.modifiers.new('Толщина металла1мм','SOLIDIFY');sol.thickness=.001;bpy.ops.object.modifier_apply(modifier=sol.name)
for z in (.67,2.18):
    bpy.ops.mesh.primitive_torus_add(major_segments=40,minor_segments=8,major_radius=.047,minor_radius=.003,location=(1.155,-.105,z));ob=bpy.context.object;finalize(ob,'Pipe_Clamp',metal,FACADE,0)
    box('Clamp_Anchor',(1.155,-.012,z),(.058,.065,.026),steel,bevel=.001)
    cylinder('Clamp_Screw',(1.155,-.050,z),(1.155,-.058,z),.005,steel,vertices=16)

# Единственный близкий пропс: тонкостенное ведро, кромка и проволочная ручка.
bx,by=-.99,-.49
rings=[(.112,.012),(.120,.018),(.122,.037),(.132,.15),(.151,.30),(.155,.316),(.151,.322),(.148,.315),(.146,.30),(.127,.15),(.117,.038),(.114,.030)]
verts=[];faces=[];N=64
for r,z in rings:
    for i in range(N):
        angle=i*math.tau/N;dent=1-.018*math.exp(-((angle-2.2)/.2)**2)*math.sin(z/.322*math.pi)
        verts.append((bx+math.cos(angle)*r*dent,by+math.sin(angle)*r*dent,z))
for j in range(len(rings)-1):
    for i in range(N):k=j*N+i;n=j*N+(i+1)%N;faces.append((k,n,n+N,k+N))
faces.append(tuple(reversed(range(N))));faces.append(tuple((len(rings)-1)*N+i for i in range(N)))
mesh=bpy.data.meshes.new('Bucket_ThinSteel');mesh.from_pydata(verts,[],faces);mesh.update();ob=bpy.data.objects.new('Bucket_320mm',mesh);bpy.context.collection.objects.link(ob);finalize(ob,ob.name,metal,PROP,0)
for p in mesh.polygons:p.use_smooth=True
# Цилиндрическая UV-развёртка сохраняет метрический масштаб фотографии.
uv=mesh.uv_layers.active
for poly in mesh.polygons:
    for li in poly.loop_indices:
        p=mesh.vertices[mesh.loops[li].vertex_index].co;angle=math.atan2(p.y-by,p.x-bx)
        uv.data[li].uv=((angle/math.tau+.5)*.95,p.z+.1)
for sign in (-1,1):
    x=bx+sign*.148;box('Bucket_HandleLug',(x,by,.272),(.022,.025,.055),metal,group=PROP,bevel=.001)
    cylinder('Bucket_Rivet',(x,by-.017,.28),(x,by-.025,.28),.006,steel,group=PROP,vertices=16)
curve('Bucket_WireHandle',[(bx-.15,by,.278),(bx-.175,by,.37),(bx-.14,by,.50),(bx,by,.57),(bx+.14,by,.50),(bx+.175,by,.37),(bx+.15,by,.278)],.003,steel,group=PROP)
curve('Bucket_HandGrip',[(bx-.055,by,.559),(bx,by,.568),(bx+.055,by,.559)],.006,wood,group=PROP)
# Контекст контакта с землёй: небольшой узкий участок, не новый ландшафт.
box('Footing_ConcretePad',(-.85,-.46,-.012),(.78,.82,.05),concrete,group=GROUND,bevel=.008)
bpy.ops.mesh.primitive_grid_add(x_subdivisions=65,y_subdivisions=65,size=3.5,location=(0,-.63,-.018));ground=bpy.context.object
finalize(ground,'Context_LeafLitter_3500mm',earth,GROUND,0)
tex=bpy.data.textures.new('Ground_Height_Photo',type='IMAGE');tex.image=image(source_path('brown_mud_leaves_01','Displacement'),True)
mod=ground.modifiers.new('Фотографический микрорельеф грунта','DISPLACE');mod.texture=tex;mod.texture_coords='UV';mod.strength=.022;mod.mid_level=.5;bpy.context.view_layer.objects.active=ground;bpy.ops.object.modifier_apply(modifier=mod.name)

# UV/normal/PBR остаются в источнике и экспортируются, освещение не запекается в albedo.
(ROOT/'materials.json').write_text(json.dumps(REG,indent=2,ensure_ascii=False)+'\n')
world=bpy.data.worlds.new('Neutral_Photo_Daylight');world.use_nodes=True;scene.world=world
n=world.node_tree.nodes;l=world.node_tree.links;n.clear();output=n.new('ShaderNodeOutputWorld');bg=n.new('ShaderNodeBackground');bg.inputs['Strength'].default_value=.7;env=n.new('ShaderNodeTexEnvironment')
hdri=list((VENDOR/'kloofendal_48d_partly_cloudy').glob('*.hdr'))[0];env.image=image(hdri);mapping=n.new('ShaderNodeMapping');mapping.inputs['Rotation'].default_value[2]=math.radians(112);coord=n.new('ShaderNodeTexCoord');l.new(coord.outputs['Generated'],mapping.inputs[0]);l.new(mapping.outputs[0],env.inputs[0]);l.new(env.outputs[0],bg.inputs[0]);l.new(bg.outputs[0],output.inputs[0])
# Нейтральный рассеянный fill раскрывает узел, без тумана/DOF/цветных фильтров.
bpy.ops.object.light_add(type='AREA',location=(-2.8,-3.0,4.7));fill=bpy.context.object;fill.name='Diffuse_SkyFill';fill.data.energy=180;fill.data.shape='DISK';fill.data.size=4;fill.rotation_euler=(Vector((0,0,1.5))-fill.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add(location=(3.4,-5.5,2.35));camera=bpy.context.object;camera.name='Quality_Proof_Camera';camera.data.lens=52;camera.data.dof.use_dof=False;scene.camera=camera
scene.render.resolution_x=1800;scene.render.resolution_y=1500;scene.render.resolution_percentage=100;scene.render.image_settings.file_format='PNG';scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.view_settings.exposure=0
scene.render.film_transparent=False
# Фон контекстный HDRI; два одинаково освещённых ракурса без постпроцессинга.
for name,position,target,lens in [('mid',(3.35,-5.2,2.40),(0,0,1.45),52),('close',(-1.38,-2.55,1.52),(-.19,.02,1.20),57),('prop',(-1.6,-1.7,.73),(-.95,-.45,.26),58)]:
    camera.location=position;camera.rotation_euler=(Vector(target)-camera.location).to_track_quat('-Z','Y').to_euler();camera.data.lens=lens;scene.render.filepath=str(OUT/f'REALISM-ENV-001_{name}.png');bpy.ops.render.render(write_still=True)

# Экспорт — три проверяемых статических части, без камер/света в mesh.
stats=[]
for name,group in [('Facade_Window_3m',FACADE),('Bucket_32cm',PROP),('Context_Ground',GROUND)]:
    bpy.ops.object.select_all(action='DESELECT')
    for ob in group:ob.select_set(True)
    bpy.context.view_layer.objects.active=group[0]
    path=EXPORT/f'{name}.obj'
    bpy.ops.wm.obj_export(filepath=str(path),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
    stats.append({'id':name,'path':str(path.relative_to(ROOT)),'objects':len(group),'vertices':sum(len(o.data.vertices) for o in group),'polygons':sum(len(o.data.polygons) for o in group),'materials':sorted(set(m.name for o in group for m in o.data.materials))})
# Конечный источник содержит редактируемые mesh/UV/material nodes/свет/камеры.
scene.cycles.samples=48;bpy.ops.wm.save_as_mainfile(filepath=str(ROOT/'source/REALISM-ENV-001.blend'))
(ROOT/'geometry.json').write_text(json.dumps(stats,indent=2,ensure_ascii=False)+'\n')
# Фактический импорт штатным OBJ importer отдельно от исходных mesh.
validation=[]
for rec in stats:
    before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(ROOT/rec['path']),forward_axis='NEGATIVE_Z',up_axis='Y');added=[o for o in bpy.data.objects if o not in before]
    validation.append({'path':rec['path'],'mesh_objects':len([o for o in added if o.type=='MESH']),'vertices':sum(len(o.data.vertices) for o in added if o.type=='MESH'),'polygons':sum(len(o.data.polygons) for o in added if o.type=='MESH'),'uv_layers':all(len(o.data.uv_layers)>0 for o in added if o.type=='MESH'),'finite':all(math.isfinite(v) for o in added if o.type=='MESH' for ve in o.data.vertices for v in ve.co)})
    for o in added:bpy.data.objects.remove(o,do_unlink=True)
(OUT/'blender-validation.json').write_text(json.dumps({'blender':bpy.app.version_string,'imports':validation,'render_views':['mid','close','prop'],'unit_scale':1,'units':'metres','source_up_axis':'+Z','export_up_axis':'+Y','postprocessing':'AgX exposure0; no compositor/fog/DOF; HDRI daylight+diffuse fill','not_unity':True},indent=2)+'\n')
print('REALISM_ENV_AUTHORING_COMPLETE',flush=True)
