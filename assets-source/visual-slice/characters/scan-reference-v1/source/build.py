"""Метрическая нормализация и минимальная PBR-адаптация лицензированного скана."""
import bpy,json,math
from pathlib import Path
from mathutils import Vector
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/scan-reference-v1');M=P/'maps';M.mkdir(exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)
s=bpy.context.scene;s.unit_settings.system='METRIC';s.unit_settings.scale_length=1
s.render.engine='CYCLES';s.cycles.device='CPU';s.cycles.samples=64;s.cycles.use_denoising=False;s.render.threads_mode='FIXED';s.render.threads=4
bpy.ops.import_scene.fbx(filepath=str(P/'upstream/Head.fbx'),use_anim=False)
ob=next(o for o in s.objects if o.type=='MESH');raw=[ob.matrix_world@v.co for v in ob.data.vertices];lo=Vector([min(v[i] for v in raw) for i in range(3)]);hi=Vector([max(v[i] for v in raw) for i in range(3)])
# Размер всего обрезанного бюста — 42 см; это заявленная нормализация, не измерение человека.
scale=.42/(hi.z-lo.z);center=Vector(((lo.x+hi.x)*.5,(lo.y+hi.y)*.5,lo.z))
for v,p in zip(ob.data.vertices,raw):v.co=(p-center)*scale
ob.matrix_world.identity();ob.name='ScanReference_LeePerrySmith';ob.data.name='ScanReference_OriginalTopology'
for p in ob.data.polygons:p.use_smooth=True
mat=bpy.data.materials.new('ScanReference_Skin');mat.use_nodes=True;ob.data.materials.clear();ob.data.materials.append(mat)
nt=mat.node_tree;bsdf=nt.nodes.get('Principled BSDF');bsdf.inputs['Roughness'].default_value=.62;bsdf.inputs['Metallic'].default_value=0;bsdf.inputs['Specular IOR Level'].default_value=.5;bsdf.inputs['Subsurface Weight'].default_value=0
albedo=bpy.data.images.load(str(P/'upstream/Textures/lambertian.jpg'));albedo.colorspace_settings.name='sRGB';tx=nt.nodes.new('ShaderNodeTexImage');tx.name='UpstreamDiffuse';tx.image=albedo;nt.links.new(tx.outputs['Color'],bsdf.inputs['Base Color'])
height=bpy.data.images.load(str(P/'upstream/Textures/bump-lowRes.png'));height.colorspace_settings.name='Non-Color';ht=nt.nodes.new('ShaderNodeTexImage');ht.image=height;bn=nt.nodes.new('ShaderNodeBump');bn.inputs['Strength'].default_value=.35;bn.inputs['Distance'].default_value=.0005;nt.links.new(ht.outputs['Color'],bn.inputs['Height']);nt.links.new(bn.outputs['Normal'],bsdf.inputs['Normal'])
# Стандартный tangent normal bake переносит тот же bump в Standard, без внешнего shader-кода.
normal=bpy.data.images.new('ScanReference_Normal_OpenGL',width=2048,height=2048,alpha=False);normal.colorspace_settings.name='Non-Color';normal.filepath_raw=str(M/'ScanReference_Normal_OpenGL.png');normal.file_format='PNG';target=nt.nodes.new('ShaderNodeTexImage');target.image=normal;nt.nodes.active=target
bpy.context.view_layer.objects.active=ob;ob.select_set(True);s.render.bake.margin=12;s.render.bake.normal_space='TANGENT';s.render.bake.use_clear=True
bpy.ops.object.bake(type='NORMAL');normal.save()
nt.links.remove(next(l for l in nt.links if l.to_socket==bsdf.inputs['Normal']));nm=nt.nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=1;nt.links.new(target.outputs['Color'],nm.inputs['Color']);nt.links.new(nm.outputs['Normal'],bsdf.inputs['Normal'])
# Удаляем неактивные bump-ноды: материал использует именно экспортируемую normal map.
nt.nodes.remove(bn);nt.nodes.remove(ht)
# Сплошной пакет Metallic/Smoothness без выдуманной информации о коже.
packed=bpy.data.images.new('ScanReference_MetallicSmoothness',width=4,height=4,alpha=True);packed.colorspace_settings.name='Non-Color';packed.pixels=[0,0,0,.38]*16;packed.filepath_raw=str(M/'ScanReference_MetallicSmoothness.png');packed.file_format='PNG';packed.save()
# Записываем UV/нормали/параметры и не выдаём число полигонов за художественную проверку.
pts=[v.co for v in ob.data.vertices];bounds=[[min(v[i] for v in pts) for i in range(3)],[max(v[i] for v in pts) for i in range(3)]]
report={'task':'SCAN-REFERENCE-001','component':'licensed scan anatomy reference','contour':'N/A','server_id':'N/A','source_commit':'150b6c46ebb6a011b93ed2e0fee9b612df78281b','vertices':len(pts),'triangles':sum(len(p.vertices)-2 for p in ob.data.polygons),'finite':all(math.isfinite(x) for p in pts for x in p),'uv_layers':[u.name for u in ob.data.uv_layers],'bounds_m':bounds,'dimensions_m':list(Vector(bounds[1])-Vector(bounds[0])),'normalization':{'target_bust_height_m':.42,'raw_world_scale_multiplier':scale,'raw_origin_subtracted':list(center),'anatomical_measurement_verified':False},'axes':'source Blender +Z up, face -Y; FBX +Y up / -Z forward exporter','pivot':'center of bounds XY at lowest bust cut Z=0','topology_changed':False,'eyes':'closed; part of scan surface; no eye mesh/cornea/alpha','roughness':.62,'normal_bake':{'height':'upstream/Textures/bump-lowRes.png','distance_m':.0005,'strength':.35,'size':2048,'space':'tangent OpenGL +Y'},'albedo_resolution':list(albedo.size),'height_resolution':list(height.size),'threads':4,'render_samples':64,'denoise':False,'rigs':0,'unity_verified':False}
(P/'author-verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2))
bpy.ops.object.select_all(action='DESELECT');ob.select_set(True);bpy.context.view_layer.objects.active=ob
bpy.ops.export_scene.fbx(filepath=str(P/'SCAN-REFERENCE-001-head.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,path_mode='RELATIVE',use_mesh_modifiers=False)
# Простая фиксированная студия; никаких фильтров, внешних сцен или чужого кода.
w=bpy.data.worlds.new('ScanReference_FixedStudio');w.use_nodes=True;w.node_tree.nodes['Background'].inputs['Color'].default_value=(.12,.14,.15,1);w.node_tree.nodes['Background'].inputs['Strength'].default_value=.5;s.world=w
for loc,power in [((1,-2,1.7),180),((-2,-1,.6),90),((0,2,1.7),200)]:
 bpy.ops.object.light_add(type='AREA',location=loc);light=bpy.context.object;light.data.energy=power;light.data.size=2;light.rotation_euler=(Vector((0,0,.27))-light.location).to_track_quat('-Z','Y').to_euler()
bpy.ops.object.camera_add();cam=bpy.context.object;cam.data.type='ORTHO';cam.data.clip_start=.01;cam.data.clip_end=100;s.camera=cam;s.render.resolution_x=800;s.render.resolution_y=1000;s.render.resolution_percentage=100;s.view_settings.view_transform='AgX';s.view_settings.look='AgX - Medium High Contrast';s.view_settings.exposure=0;s.view_settings.gamma=1
for image in bpy.data.images:
 if image.filepath and Path(bpy.path.abspath(image.filepath)).is_file():image.pack()
views=[('front',(0,-3,.285),(0,0,.285),.40),('profile',(3,0,.285),(0,0,.285),.40),('three-quarter',(1.2,-1.4,.295),(0,0,.285),.40),('bust',(0,-3,.21),(0,0,.21),.54)]
for label,loc,target,framing in views:
 cam.location=loc;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.ortho_scale=framing;s.render.filepath=str(P/('source-'+label+'.png'))
 if label=='front':bpy.ops.wm.save_as_mainfile(filepath=str(P/'SCAN-REFERENCE-001-source.blend'))
 bpy.ops.render.render(write_still=True)
print('SCAN_REFERENCE_SOURCE_COMPLETE')
