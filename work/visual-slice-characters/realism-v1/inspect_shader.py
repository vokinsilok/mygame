import bpy
from pathlib import Path
bpy.ops.wm.open_mainfile(filepath=str(Path.cwd()/'assets-source/visual-slice/characters/realism-v1/REALISM-CHAR-001-source.blend'))
for m in bpy.data.materials:
 for n in m.node_tree.nodes if m.use_nodes else []:
  if n.type=='BSDF_PRINCIPLED':
   print('SHADER',m.name,[(k,n.inputs[k].default_value if not n.inputs[k].is_linked else 'LINKED') for k in ['Roughness','Subsurface Weight','Subsurface Scale','Specular IOR Level']])
