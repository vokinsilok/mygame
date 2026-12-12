"""После фактического просмотра: показать реальный BOLT, вернуть rest, FBX."""
import bpy,math,json,hashlib
from pathlib import Path
OUT=Path(__file__).resolve().parent.parent
bpy.ops.wm.open_mainfile(filepath=str(OUT/'source/realism-fp-v3.blend'),use_scripts=False)
scene=bpy.context.scene;rig=bpy.data.objects['M700_WeaponRig'];bolt=rig.pose.bones['BOLT']
mesh=bpy.data.objects['M700_Rifle_LOD0'];rest=bolt.matrix_basis.copy();index=mesh.vertex_groups['BOLT'].index
weighted=[v.index for v in mesh.data.vertices if any(g.group==index and g.weight>.5 for g in v.groups)]
def points():
    dg=bpy.context.evaluated_depsgraph_get();ev=mesh.evaluated_get(dg);me=ev.to_mesh();p={i:mesh.matrix_world@me.vertices[i].co for i in weighted};ev.to_mesh_clear();return p
bpy.context.view_layer.update();before=points()
bolt.rotation_mode='XYZ';bolt.rotation_euler.y=math.radians(65);bolt.location.y=.092
bpy.context.view_layer.update();after=points()
movement={'bone':'BOLT','weighted_vertices':len(weighted),'blenderBoneLocalYRotationDegrees':65,'blenderBoneLocalYTranslationMetres':.092,'maxVertexDisplacementMetres':max((after[i]-before[i]).length for i in weighted),'rootSpaceUnityEquivalent':'lift about WeaponRoot +Z axis by65deg, slide toward WeaponRoot -Z by.092m; actual imported bone-parent transform must be respected','notFullHandReload':True}
scene.camera=bpy.data.objects['M700_RightSideInspection'];scene.cycles.samples=32
scene.render.filepath=str(OUT/'preview/v3-bolt-open-demo.png');bpy.ops.render.render(write_still=True)
bolt.matrix_basis=rest;bpy.context.view_layer.update()
bpy.ops.object.select_all(action='DESELECT')
for ob in bpy.data.objects:
    if ob.type in ['MESH','ARMATURE','EMPTY']:ob.select_set(True)
    if ob.type=='MESH':
        mod=ob.modifiers.new('Export triangulation for tangent basis','TRIANGULATE')
        if hasattr(mod,'keep_custom_normals'):mod.keep_custom_normals=True
bpy.context.view_layer.objects.active=bpy.data.objects['FP_ArmsRig']
bpy.ops.export_scene.fbx(filepath=str(OUT/'export/realism-fp-v3.fbx'),use_selection=True,object_types={'MESH','ARMATURE','EMPTY'},apply_unit_scale=True,apply_scale_options='FBX_SCALE_UNITS',axis_forward='-Z',axis_up='Y',add_leaf_bones=False,bake_anim=False,path_mode='RELATIVE',use_mesh_modifiers=True,use_tspace=True,mesh_smooth_type='OFF')
p=OUT/'source/production-report.json';report=json.loads(p.read_text())
report.update(status='Source/FBX готовы после производственного просмотра; Unity/runtime не проверены',producer_review={'viewed':['preview/v3-production-closeup.png','preview/v3-right-side.png','preview/v3-fp-hold.png'],'normalComparisonViewed':['preview/normal-comparison/original.png','preview/normal-comparison/green-flipped.png'],'normalDecision':'Original RGB retained: consistent rail tooth and screw bevel shading; Gflip creates alternating broken highlights. Integrability metrics mixed and not used as sole verdict.','corrected':['Right index placed along stock outside trigger guard, left thumb opposed around thinner wooden fore-end','Shallow hand contacts retouched against real source surfaces without modifying weapon','Actual Blender vertical angle_y70 verified'],'runtimeGate':False},bolt_demo=movement)
report['exports']={str(p.relative_to(OUT)):{'bytes':p.stat().st_size,'sha256':hashlib.sha256(p.read_bytes()).hexdigest()} for p in [OUT/'source/realism-fp-v3.blend',OUT/'export/realism-fp-v3.fbx']}
p.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
comparison=OUT/'source/normal-comparison.json';d=json.loads(comparison.read_text())
d.update(status='Both candidates actually rendered and viewed; final uses ORIGINAL RGB without green inversion',selected='original',visualDecision='Original gives consistent rounded rail teeth and screw bevels; Gflip creates alternating broken highlights. Mixed-derivative estimates were inconclusive and not the sole decision criterion.',previewPaths=['preview/normal-comparison/original.png','preview/normal-comparison/green-flipped.png'],nativeTangentVerificationPending=True)
comparison.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n')
print('V3_FBX_READY')
