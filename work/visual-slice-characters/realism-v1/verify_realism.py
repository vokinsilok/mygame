"""Проверяет реальные source/static FBX, текстуры, UV и происхождение этапа."""
import bpy,json,math
from pathlib import Path
from mathutils import Vector
R=Path.cwd()/'assets-source/visual-slice/characters/realism-v1'
bpy.ops.wm.open_mainfile(filepath=str(R/'REALISM-CHAR-001-source.blend'))
source=bpy.data.objects['RealismMale_Source'];slots=[]
for m in bpy.data.materials:
 if not m.use_nodes:continue
 for n in m.node_tree.nodes:
  if n.type=='BSDF_PRINCIPLED':slots.append({'material':m.name,'roughness_linked':n.inputs['Roughness'].is_linked,'subsurface_weight':n.inputs['Subsurface Weight'].default_value,'subsurface_scale_m':n.inputs['Subsurface Scale'].default_value})
assert source.data.shape_keys and len(source.data.shape_keys.key_blocks)>5
assert bpy.data.objects['REALISM_CHAR_001_Root'].scale.x>0
source_report={'base_vertices':len(source.data.vertices),'base_faces':len(source.data.polygons),'base_quad_faces':sum(len(p.vertices)==4 for p in source.data.polygons),'shape_keys':len(source.data.shape_keys.key_blocks),'materials':slots,'packed_images':[(i.name,list(i.size)) for i in bpy.data.images if i.packed_file]}
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(R/'REALISM-CHAR-001-static.fbx'))
meshes=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert len(meshes)==6
coords=[o.matrix_world@v.co for o in meshes for v in o.data.vertices];bounds={'min':[min(v[i] for v in coords) for i in range(3)],'max':[max(v[i] for v in coords) for i in range(3)]}
assert 1.79<bounds['max'][2]<1.88 and abs(bounds['min'][2])<.015
assert all(o.data.uv_layers for o in meshes)
assert all(all(math.isfinite(c) for c in v.co) for o in meshes for v in o.data.vertices)
missing=[i.filepath for i in bpy.data.images if i.source=='FILE' and not Path(bpy.path.abspath(i.filepath)).is_file()];assert not missing,missing
report={'source':source_report,'fbx':{'mesh_count':len(meshes),'bounds_m':bounds,'vertices':sum(len(o.data.vertices) for o in meshes),'triangles':sum(sum(len(p.vertices)-2 for p in o.data.polygons) for o in meshes),'uv_present':True,'finite_coordinates':True,'missing_textures':missing,'static':True,'rig':None},'unity_verified':False}
(R/'verification.json').write_text(json.dumps(report,ensure_ascii=False,indent=2));print('REALISM_VERIFIED',json.dumps(report['fbx']))
