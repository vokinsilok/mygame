"""Повторное открытие preview и сравнение неизменённой геометрии с FBX."""
import bpy
import hashlib
import json
import math
import struct
from collections import Counter
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
SOURCE=ROOT/'source/VaranBan_KolyaGastroler'

def mesh_state(obj):
 mesh=obj.data
 mesh.calc_loop_triangles()
 checksum=hashlib.sha256()
 for vertex in mesh.vertices:
  checksum.update(struct.pack('<3f', *vertex.co))
  for group in vertex.groups:
   checksum.update(struct.pack('<If',group.group,group.weight))
 for poly in mesh.polygons:
  checksum.update(struct.pack('<II',poly.material_index,len(poly.vertices)))
  checksum.update(struct.pack('<'+'I'*len(poly.vertices),*poly.vertices))
 for uv_layer in mesh.uv_layers:
  for loop in uv_layer.data:
   checksum.update(struct.pack('<2f',*loop.uv))
 return {'sha256_vertices_weights_faces_material_indices_uv':checksum.hexdigest(),'vertices':len(mesh.vertices),'triangles':len(mesh.loop_triangles),'influence_distribution':dict(Counter(len(vertex.groups) for vertex in mesh.vertices)),'custom_normals':mesh.has_custom_normals,'nonfinite_vertex_components':sum(not math.isfinite(component) for vertex in mesh.vertices for component in vertex.co),'shape_keys':[key.name for key in mesh.shape_keys.key_blocks] if mesh.shape_keys else []}

bpy.ops.wm.open_mainfile(filepath=str(ROOT/'preview/owner-kolya-v1-fbx-preview.blend'),load_ui=False,use_scripts=False)
preview_mesh=next(obj for obj in bpy.data.objects if obj.type=='MESH' and not obj.name.startswith('PREVIEW_ONLY'))
preview_state=mesh_state(preview_mesh)
images=[]
for slot in preview_mesh.material_slots:
 for node in slot.material.node_tree.nodes:
  if node.type=='TEX_IMAGE':
   path=Path(bpy.path.abspath(node.image.filepath))
   if not path.is_file():raise ValueError(f'PREVIEW_MISSING_TEXTURE: {path}')
   node.image.reload()
   if min(node.image.size)<=0:raise ValueError(f'PREVIEW_UNREADABLE_TEXTURE: {path}')
   images.append({'material':slot.material.name,'image':node.image.name,'resolved_path':str(path),'size':list(node.image.size),'colorspace':node.image.colorspace_settings.name})
assert len(images)==30
preview_height=preview_mesh.dimensions.z
preview_scale=list(bpy.data.objects['PREVIEW_ONLY_centimeter_to_meter'].scale)
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(SOURCE/'KolaGastroler.fbx'),use_anim=True)
original_state=mesh_state(next(obj for obj in bpy.data.objects if obj.type=='MESH'))
assert preview_state['sha256_vertices_weights_faces_material_indices_uv']==original_state['sha256_vertices_weights_faces_material_indices_uv']
manifest=json.loads((ROOT/'source_manifest.json').read_text())
checks=[]
for entry in manifest['files']:
 path=ROOT/entry['path']
 checksum=hashlib.sha256(path.read_bytes()).hexdigest()
 if checksum!=entry['sha256']:raise ValueError(f'SOURCE_MODIFIED: {path}')
 checks.append(entry['path'])
report={'status':'passed','blender':bpy.app.version_string,'source_sha256_files_verified':len(checks),'preview_reopened':True,'preview_all_required_texture_nodes_resolved':True,'required_texture_node_count':len(images),'unique_textures':len({image['resolved_path'] for image in images}),'preview_images':images,'preview_geometry_matches_fbx_exactly':True,'preview_mesh':preview_state,'original_fbx_mesh':original_state,'preview_height_m':preview_height,'preview_root_scale':preview_scale,'autoexec_disabled':not bpy.context.preferences.filepaths.use_scripts_auto_execute,'checks_not_performed':['Unity import','Unity normal convention','deformation/retarget','gameplay','performance','owner visual approval']}
(ROOT/'evidence/package_validation.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({key:value for key,value in report.items() if key!='preview_images'},ensure_ascii=False,indent=2))
