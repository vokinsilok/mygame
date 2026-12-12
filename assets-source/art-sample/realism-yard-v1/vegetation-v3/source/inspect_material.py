import bpy,json,pathlib
p=pathlib.Path(__file__).resolve().parents[1]
for m in bpy.data.materials:
 print('MATERIAL',m.name)
 if not m.node_tree:continue
 for n in m.node_tree.nodes:
  print('NODE',n.name,n.type, 'mute',n.mute)
  if n.type in ['HUE_SAT','MIX','MIX_RGB','MAP_RANGE','BSDF_PRINCIPLED','VALTORGB']:
   print('INPUTS',[(i.name,list(i.default_value) if hasattr(i.default_value,'__len__') else i.default_value) for i in n.inputs if hasattr(i,'default_value')])
 for l in m.node_tree.links:print('LINK',l.from_node.name,l.from_socket.name,'->',l.to_node.name,l.to_socket.name)
