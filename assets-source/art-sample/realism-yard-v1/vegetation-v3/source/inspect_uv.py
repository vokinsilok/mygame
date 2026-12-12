import bpy
for name in ['fir_sapling_medium_a_LOD0','fir_sapling_medium_a_LOD1','fir_sapling_medium_a_LOD2']:
 o=bpy.data.objects[name]; print(name,'uv',[(u.name,u.active_render) for u in o.data.uv_layers],'attrs',[(a.name,a.data_type,a.domain) for a in o.data.attributes])
 print('BOUNDS',[(min(v.co[i] for v in o.data.vertices),max(v.co[i] for v in o.data.vertices)) for i in range(3)])
for m in bpy.data.materials:
 print(m.name)
 for n in m.node_tree.nodes:
  if n.type=='ATTRIBUTE': print('ATTRIBUTE',n.name,n.attribute_name)
  if n.type=='MAPPING':print('MAPPING',[(i.name,list(i.default_value) if hasattr(i.default_value,'__len__') else i.default_value) for i in n.inputs])
  if n.type=='MATH':print('MATH',n.name,n.operation,[(i.name,i.default_value) for i in n.inputs])
