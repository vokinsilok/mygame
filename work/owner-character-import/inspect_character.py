"""Снимает фактическую структуру исходника и отдельно импортированного FBX."""
import bpy
import json
from pathlib import Path
from mathutils import Vector

ROOT = Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
SOURCE = ROOT / 'source/VaranBan_KolyaGastroler'
OUT = ROOT / 'evidence'

def plain(value):
    if isinstance(value, (str, int, float, bool)) or value is None:
        return value
    try:
        return list(value)
    except TypeError:
        return str(value)

def tree_info(tree):
    if not tree:
        return None
    nodes = []
    for node in tree.nodes:
        item = {'name': node.name, 'type': node.bl_idname, 'label': node.label, 'inputs': [{'index': i, 'name': socket.name, 'identifier': socket.identifier, 'default': plain(socket.default_value) if hasattr(socket, 'default_value') else None} for i, socket in enumerate(node.inputs)]}
        for attribute in ('operation', 'blend_type', 'data_type', 'space', 'uv_map', 'extension', 'interpolation'):
            if hasattr(node, attribute):
                item[attribute] = getattr(node, attribute)
        if node.type == 'TEX_IMAGE':
            item['image'] = node.image.name if node.image else None
            item['image_path'] = node.image.filepath if node.image else None
        if node.type == 'GROUP':
            item['group'] = node.node_tree.name if node.node_tree else None
        nodes.append(item)
    return {'nodes': nodes, 'links': [{'from': link.from_node.name, 'output': link.from_socket.name, 'output_index': list(link.from_node.outputs).index(link.from_socket), 'to': link.to_node.name, 'input': link.to_socket.name, 'input_index': list(link.to_node.inputs).index(link.to_socket)} for link in tree.links]}

def snapshot(kind):
    scene = bpy.context.scene
    objects = []
    all_points = []
    for obj in bpy.data.objects:
        item = {'name': obj.name, 'type': obj.type, 'location': list(obj.location), 'rotation_euler': list(obj.rotation_euler), 'scale': list(obj.scale), 'dimensions': list(obj.dimensions), 'matrix_world': [list(row) for row in obj.matrix_world], 'parent': obj.parent.name if obj.parent else None, 'hide_render': obj.hide_render, 'hide_viewport': obj.hide_viewport}
        if obj.type == 'MESH':
            mesh = obj.data
            mesh.calc_loop_triangles()
            points = [obj.matrix_world @ Vector(corner) for corner in obj.bound_box]
            all_points.extend(points)
            weights = [sum(group.weight for group in vertex.groups) for vertex in mesh.vertices]
            item.update({'vertices': len(mesh.vertices), 'polygons': len(mesh.polygons), 'triangles': len(mesh.loop_triangles), 'bounds_world': {'min': [min(point[i] for point in points) for i in range(3)], 'max': [max(point[i] for point in points) for i in range(3)]}, 'uv_layers': [{'name': layer.name, 'active_render': layer.active_render, 'uv_min': [min((loop.uv[i] for loop in layer.data), default=0) for i in range(2)], 'uv_max': [max((loop.uv[i] for loop in layer.data), default=0) for i in range(2)]} for layer in mesh.uv_layers], 'materials': [{'slot': i, 'material': material.name if material else None, 'faces': sum(poly.material_index == i for poly in mesh.polygons)} for i, material in enumerate(mesh.materials)], 'vertex_groups': [group.name for group in obj.vertex_groups], 'weights': {'unweighted_vertices': sum(weight == 0 for weight in weights), 'min_sum': min(weights, default=0), 'max_sum': max(weights, default=0), 'max_influences': max((len(vertex.groups) for vertex in mesh.vertices), default=0)}, 'modifiers': [{'name': modifier.name, 'type': modifier.type, 'target': modifier.object.name if hasattr(modifier, 'object') and modifier.object else None} for modifier in obj.modifiers], 'shape_keys': [key.name for key in mesh.shape_keys.key_blocks] if mesh.shape_keys else []})
        elif obj.type == 'ARMATURE':
            item['bones'] = [{'name': bone.name, 'parent': bone.parent.name if bone.parent else None, 'head': list(bone.head_local), 'tail': list(bone.tail_local), 'deform': bone.use_deform} for bone in obj.data.bones]
        objects.append(item)
    return {'kind': kind, 'blender': bpy.app.version_string, 'autoexec_disabled': not bpy.context.preferences.filepaths.use_scripts_auto_execute, 'scene': {'unit_system': scene.unit_settings.system, 'scale_length': scene.unit_settings.scale_length, 'length_unit': scene.unit_settings.length_unit, 'frame_start': scene.frame_start, 'frame_end': scene.frame_end, 'fps': scene.render.fps}, 'bounds_world': {'min': [min(point[i] for point in all_points) for i in range(3)], 'max': [max(point[i] for point in all_points) for i in range(3)]} if all_points else None, 'objects': objects, 'materials': [{'name': material.name, 'diffuse_color': list(material.diffuse_color), 'use_nodes': material.use_nodes, 'node_tree': tree_info(material.node_tree)} for material in bpy.data.materials], 'node_groups': [{'name': group.name, 'tree': tree_info(group)} for group in bpy.data.node_groups if group.bl_idname == 'ShaderNodeTree'], 'images': [{'name': image.name, 'path': image.filepath, 'size': list(image.size), 'colorspace': image.colorspace_settings.name, 'alpha_mode': image.alpha_mode, 'packed': image.packed_file is not None} for image in bpy.data.images], 'actions': [{'name': action.name, 'frame_range': list(action.frame_range), 'slots': [slot.identifier for slot in action.slots]} for action in bpy.data.actions], 'texts': [{'name': text.name, 'use_module': text.use_module} for text in bpy.data.texts]}

bpy.ops.wm.open_mainfile(filepath=str(SOURCE / 'KolaGastroler.blend'), load_ui=False, use_scripts=False)
(OUT / 'source_blend_inventory.json').write_text(json.dumps(snapshot('author_blend'), ensure_ascii=False, indent=2) + '\n')
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=str(SOURCE / 'KolaGastroler.fbx'), use_anim=True)
report = snapshot('original_fbx')
(OUT / 'fbx_inventory.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
print(json.dumps({'kind': report['kind'], 'objects': [{key: value for key, value in item.items() if key in ('name', 'type', 'vertices', 'triangles', 'materials', 'weights', 'dimensions')} for item in report['objects']], 'bounds': report['bounds_world'], 'actions': report['actions'], 'materials': [item['name'] for item in report['materials']]}, ensure_ascii=False, indent=2))
