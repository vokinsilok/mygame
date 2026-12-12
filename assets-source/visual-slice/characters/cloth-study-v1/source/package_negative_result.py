"""CLOTH-STUDY-001: отрицательный опыт, техническая поставка без полировки формы.

Новой симуляции/скульпта/smoothing здесь нет. Разница с raw: толщина внутрь,
UV новых торцов и явные фотоматериалы. Дефекты остаются видны в clay proof.
"""
from pathlib import Path
import bpy,math,json
from mathutils import Vector
P=Path(__file__).resolve().parents[1];W=P.parents[3]/'work/visual-slice-characters/cloth-study-v1';T=P/'textures'
bpy.ops.wm.open_mainfile(filepath=str(P/'source/CLOTH-STUDY-001-simulated.blend'),load_ui=False,use_scripts=False)
scene=bpy.context.scene;scene.render.threads_mode='FIXED';scene.render.threads=4
raw=bpy.data.objects['CLOTH_BakedSurface_Frame48'];raw.name='RAW_UnacceptedCloth_Frame48';raw.hide_render=True;raw.hide_set(True)
# Только внешняя поверхность сохраняется точно; Solidify добавляет материал внутрь.
mesh=raw.data.copy();final=bpy.data.objects.new('EXPORT_ExperimentalClothShell_VISUAL_FAIL',mesh);scene.collection.objects.link(final);final.data.materials.clear()
bpy.ops.object.select_all(action='DESELECT');final.select_set(True);bpy.context.view_layer.objects.active=final
solid=final.modifiers.new('TechnicalThickness_14mm_Inward','SOLIDIFY');solid.thickness=.0014;solid.offset=-1;solid.use_rim=True
oldfaces=len(mesh.polygons);bpy.ops.object.modifier_apply(modifier=solid.name)
outer_error=max((final.data.vertices[i].co-raw.data.vertices[i].co).length for i in range(len(raw.data.vertices)));assert outer_error<1e-7,outer_error
# Только добавленные торцы получают planar UV, внешняя/внутренняя развёртка прежняя.
uv=final.data.uv_layers.active;tile=[.2701520343364256,.27149999141693115];rim_faces=0
for poly in final.data.polygons:
 if poly.index<2*oldfaces:continue
 coords=[final.data.vertices[final.data.loops[li].vertex_index].co.copy() for li in poly.loop_indices];a=coords[0];t=(coords[1]-a).normalized();n=poly.normal.normalized();b=n.cross(t).normalized()
 for li,co in zip(poly.loop_indices,coords):d=co-a;uv.data[li].uv=(.13+d.dot(t)/tile[0],.13+d.dot(b)/tile[1])
 rim_faces+=1;poly.use_smooth=False
# EXR Normal(GL) переводится в обычный linear PNG без view transform.
normal=bpy.data.images.load(str(P/'vendor/denim_fabric_05_nor_gl_2k.exr'),check_existing=False);normal.colorspace_settings.name='Non-Color';normal.pixels[0];normal.filepath_raw=str(T/'Cloth_Denim_NormalGL.png');normal.file_format='PNG';normal.save()
mat=bpy.data.materials.new('STUDY_DenimFabric05_Standard');mat.use_nodes=True;nodes=mat.node_tree.nodes;links=mat.node_tree.links;bs=nodes.get('Principled BSDF');bs.inputs['Roughness'].default_value=.8;bs.inputs['Metallic'].default_value=0;bs.inputs['Specular IOR Level'].default_value=.25
maps={'BaseColor':'textures/Cloth_Denim_BaseColor.jpg','Roughness':'textures/Cloth_Denim_Roughness.jpg','Normal':'textures/Cloth_Denim_NormalGL.png','AO':'textures/Cloth_Denim_AO.jpg','MetallicSmoothness':'textures/Cloth_Denim_MetallicSmoothness.png'}
for key,socket in [('BaseColor','Base Color'),('Roughness','Roughness'),('Normal','Normal')]:
 tx=nodes.new('ShaderNodeTexImage');tx.image=bpy.data.images.load(str(P/maps[key]),check_existing=False);tx.image.colorspace_settings.name='sRGB' if key=='BaseColor' else 'Non-Color'
 if key=='Normal':nm=nodes.new('ShaderNodeNormalMap');nm.inputs['Strength'].default_value=.35;links.new(tx.outputs['Color'],nm.inputs['Color']);links.new(nm.outputs['Normal'],bs.inputs['Normal'])
 else:links.new(tx.outputs['Color'],bs.inputs[socket])
final.data.materials.append(mat)
registry={mat.name:{'shader':'Standard','maps':maps,'base_color_tint':[1,1,1,1],'metallic':0,'roughness_fallback':.8,'normal_strength':.35,'alpha_mode':'Opaque','metallic_channel':'R','smoothness_channel':'A','physical_tile_m':tile,'tiling':[1,1],'srgb':{'BaseColor':True,'Normal':False,'AO':False,'Roughness':False,'MetallicSmoothness':False},'description':'CC0 фото-деним с метрической UV0. Это материальная демонстрация отрицательного cloth-опыта, не принятая куртка.'}}
(P/'materials.json').write_text(json.dumps(registry,indent=2,ensure_ascii=False)+'\n')
# Чужие персонажи/rig/старые материалы не экспортируются. Mannequin остаётся только guide.
for im in bpy.data.images:
 if im.filepath and Path(bpy.path.abspath(im.filepath)).resolve().is_relative_to(P):im.filepath=bpy.path.relpath(bpy.path.abspath(im.filepath),start=str(P/'source'))
scene.frame_set(48);bpy.context.preferences.filepaths.save_version=0
bpy.ops.wm.save_as_mainfile(filepath=str(P/'source/CLOTH-STUDY-001-source.blend'),relative_remap=False)
bpy.ops.object.select_all(action='DESELECT');final.select_set(True);bpy.context.view_layer.objects.active=final
obj=P/'export/CLOTH-STUDY-001-visual-fail.obj';bpy.ops.wm.obj_export(filepath=str(obj),export_selected_objects=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_materials=True,path_mode='RELATIVE',export_triangulated_mesh=True)
lines=[]
for line in obj.read_text().splitlines():
 if line.startswith('vn '):
  n=list(map(float,line.split()[1:]));length=math.sqrt(sum(x*x for x in n));line='vn '+' '.join(f'{x/length:.8f}' for x in n)
 lines.append(line)
obj.write_text('\n'.join(lines)+'\n');obj.with_suffix('.mtl').write_text('\n'.join(['# CLOTH-STUDY-001 VISUAL FAIL / not for Unity production','newmtl '+mat.name,'Kd 1 1 1','d 1','illum 2','map_Kd ../'+maps['BaseColor'],'map_Bump ../'+maps['Normal'],'map_Pr ../'+maps['Roughness'],'# Standard_MetallicSmoothness_RA ../'+maps['MetallicSmoothness'],'# Standard_Occlusion ../'+maps['AO'],''])+'\n')
bpy.ops.export_scene.fbx(filepath=str(P/'export/CLOTH-STUDY-001-visual-fail.fbx'),use_selection=True,object_types={'MESH'},axis_forward='-Z',axis_up='Y',apply_unit_scale=True,bake_anim=False,path_mode='RELATIVE')
# Новый actual OBJ import, binding из нашего registry, затем три честных кадра.
final.hide_render=True;before=set(bpy.data.objects);bpy.ops.wm.obj_import(filepath=str(obj),forward_axis='NEGATIVE_Z',up_axis='Y');added=[ob for ob in bpy.data.objects if ob not in before and ob.type=='MESH'];assert len(added)==1
for ob in added:
 assert len(ob.material_slots)==1;ob.material_slots[0].material=mat
 for poly in ob.data.polygons:assert len(poly.vertices)==3
cam=scene.camera;scene.render.resolution_x=1400;scene.render.resolution_y=1200;scene.cycles.samples=32;scene.cycles.use_denoising=False;scene.render.film_transparent=False
clay=bpy.data.materials['Study_InspectionClay']
views=[('clay-three-quarter',(1.2,-1.8,1.62),(0,0,1.34),True),('fabric-three-quarter',(1.2,-1.8,1.62),(0,0,1.34),False),('fabric-front',(0,-2,1.4),(0,0,1.34),False)]
for label,loc,target,isclay in views:
 cam.location=loc;cam.rotation_euler=(Vector(target)-cam.location).to_track_quat('-Z','Y').to_euler();cam.data.type='ORTHO';cam.data.ortho_scale=1.02
 for ob in added:ob.material_slots[0].material=clay if isclay else mat
 scene.render.filepath=str(W/('CLOTH-STUDY-001-'+label+'.png'));bpy.ops.render.render(write_still=True)
report={'technical_status':'exported-and-reimported','visual_result':'fail','for_unity_production':False,'cloth_runs':2,'addressed_corrections':1,'new_simulation_in_this_stage':False,'raw_to_final_differences':{'surface_outer_vertex_max_error_m':outer_error,'solidify_thickness_inward_m':.0014,'added_rim_faces':rim_faces,'rim_UV':'Только новые торцы получили planar UV; внешняя raw-поверхность не сглажена/не sculpted.','material':'Назначен фото-PBR, но отдельный clay proof оставляет дефекты видимыми.'},'actual_obj_import_parts':len(added),'triangles':sum(len(ob.data.polygons) for ob in added),'vertices':sum(len(ob.data.vertices) for ob in added),'missing_bindings':0,'normal_binding':'TANGENT/OpenGL+Y strength0.35','source':'source/CLOTH-STUDY-001-source.blend','export_OBJ':'export/CLOTH-STUDY-001-visual-fail.obj','export_FBX':'export/CLOTH-STUDY-001-visual-fail.fbx','proof_views':[v[0] for v in views],'lighting':'Один неизменный studio-world/3Area lights/AgX exposure0, без DOF/compositor/фильтров; clay/PBR three-quarter камера идентична.','not_completed':['Чистый конструктивный воротник/карман/швы не достраивались поверх проваленной основы.','Нет принятой garment shape, rig/skin/LOD/UV2/collision/runtime cloth/Unity proof.']}
(W/'reimport-negative-result.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print('CLOTH_NEGATIVE_RESULT_PACKAGED',flush=True)
