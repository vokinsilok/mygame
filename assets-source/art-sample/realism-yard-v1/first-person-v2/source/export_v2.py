"""Второй шаг: вызывать после фактического просмотра v2-production-closeup.png."""
import bpy,json,hashlib
from pathlib import Path
OUT=Path(__file__).resolve().parent.parent
(OUT/'export').mkdir(exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/realism-fp-v2.blend'),use_scripts=False)
bpy.ops.object.select_all(action='DESELECT')
for o in bpy.data.objects:
    if o.type in ['MESH','ARMATURE','EMPTY']:o.select_set(True)
    if o.type=='MESH':
        mod=o.modifiers.new('Export triangulation for tangent basis','TRIANGULATE')
        if hasattr(mod,'keep_custom_normals'):mod.keep_custom_normals=True
bpy.context.view_layer.objects.active=bpy.data.objects['FP_ArmsRig']
bpy.ops.export_scene.fbx(filepath=str(OUT/'export/realism-fp-v2.fbx'),use_selection=True,object_types={'MESH','ARMATURE','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',use_mesh_modifiers=True,use_tspace=True,mesh_smooth_type='OFF')
report=json.loads((OUT/'source/production-report.json').read_text())
report['status']='source/FBX complete after actual producer image inspection; Unity/runtime pending'
report['producer_review']={'viewed':['preview/v2-production-closeup.png','preview/v2-fp-hold.png'],'tool':'view_image','runtime_gate':False,'finding_corrected':'Periodic bright wear dots removed from broad coated surfaces. Sparse directional handling marks retained; coated surface and cloth metallic corrected to0.'}
report['material_contract']={'schemaVersion':1,'paths':'repo-relative','MetallicSmoothness':'linear Rmetal/A1-roughness','AO':'neutral1','BaseColor':'sRGB','Normal':'linear tangent+Y; Unity import verification pending'}
report['exports']={str(p.relative_to(OUT)):{'bytes':p.stat().st_size,'sha256':hashlib.sha256(p.read_bytes()).hexdigest()} for p in [OUT/'source/realism-fp-v2.blend',OUT/'export/realism-fp-v2.fbx']}
(OUT/'source/production-report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('V2_FBX_READY')
