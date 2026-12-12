import bpy,json,pathlib
base=pathlib.Path(__file__).resolve().parents[1]
print('BLENDER',bpy.app.version_string)
print('SCENE UNITS',bpy.context.scene.unit_settings.system,bpy.context.scene.unit_settings.scale_length)
print('COLLECTIONS',[(c.name,len(c.objects),c.hide_render) for c in bpy.data.collections])
for o in bpy.data.objects:
 print('OBJECT',o.name,o.type,'loc',list(o.location),'dim',list(o.dimensions),'hide',o.hide_viewport,o.hide_render,'parent',o.parent.name if o.parent else None)
 if o.type=='MESH':print('MESH',o.name,len(o.data.vertices),len(o.data.polygons),'materials',[m.name if m else None for m in o.data.materials],'modifiers',[(m.name,m.type) for m in o.modifiers])
for m in bpy.data.materials:
 print('MATERIAL',m.name)
 if m.node_tree:
  for n in m.node_tree.nodes:
   if n.type=='TEX_IMAGE':print('IMAGE',n.image.name if n.image else None,n.image.filepath if n.image else None)
   if n.type=='BSDF_PRINCIPLED':print('PBR',[(i.name,list(i.default_value) if hasattr(i.default_value,'__len__') else i.default_value) for i in n.inputs if i.name in ['Base Color','Alpha','Roughness','Metallic']])
for n in bpy.data.node_groups:
 if n.bl_idname=='GeometryNodeTree':
  print('GEONODES',n.name,[(i.name,i.in_out,i.identifier,getattr(i,'default_value',None)) for i in n.interface.items_tree if i.item_type=='SOCKET'])
