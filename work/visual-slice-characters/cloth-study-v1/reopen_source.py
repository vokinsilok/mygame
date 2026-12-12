from pathlib import Path
import bpy,json
P=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/cloth-study-v1');W=P.parents[3]/'work/visual-slice-characters/cloth-study-v1'
bpy.ops.wm.open_mainfile(filepath=str(P/'source/CLOTH-STUDY-001-source.blend'),load_ui=False,use_scripts=False)
raw=bpy.data.objects['RAW_UnacceptedCloth_Frame48'];out=bpy.data.objects['EXPORT_ExperimentalClothShell_VISUAL_FAIL'];sim=bpy.data.objects['SIM_FieldJacket_RestPattern'];cloth=next(m for m in sim.modifiers if m.type=='CLOTH')
error=max((out.data.vertices[i].co-raw.data.vertices[i].co).length for i in range(len(raw.data.vertices)));assert error<1e-7
mat=out.data.materials[0];images=[]
for node in mat.node_tree.nodes:
 if node.type=='TEX_IMAGE':
  path=Path(bpy.path.abspath(node.image.filepath)).resolve();assert path.is_file() and path.is_relative_to(P);assert len(node.image.pixels)>0;images.append({'file':path.relative_to(P).as_posix(),'size':list(node.image.size),'colorspace':node.image.colorspace_settings.name})
assert len(images)==3
report={'technical_status':'source-reopened','visual_result':'fail','new_cloth_run':False,'source_contains_simulation_modifier':True,'cloth_quality':cloth.settings.quality,'cloth_cache_baked_flag':cloth.point_cache.is_baked,'source_contains_collision_guide':'GUIDE_AnatomicalCollision_MPFB_CC0' in bpy.data.objects,'source_contains_RAW_and_final':True,'outer_surface_delta_raw_final_m':error,'loaded_shader_images':images,'note':'Frozen mesh является baked-копией evaluated результата; transient point cache не объявляется переносимым запечённым cache. Повторный solve только отдельным назначением.'}
(W/'source-reopen.json').write_text(json.dumps(report,indent=2,ensure_ascii=False)+'\n');print('NEGATIVE_STUDY_SOURCE_REOPENED')
