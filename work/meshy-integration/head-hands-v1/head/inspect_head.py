"""Bounded derivative inspection: original head render + FBX readback only."""
import json
import math
import argparse
import hashlib
from pathlib import Path
import sys

import bpy
from mathutils import Vector

SCOPE = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument('--production', default='production-v4')
args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
OUT = (SCOPE / args.production).resolve()
if not OUT.is_relative_to(SCOPE):
    raise ValueError('Только headscope')
bpy.ops.wm.open_mainfile(filepath=str(OUT / 'HumanHead_Editable.blend'))
bpy.data.orphans_purge(do_recursive=True)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'HumanHead_Editable.blend'))
source = bpy.data.objects['HumanHead_EditableSource']
lod0 = bpy.data.objects['HumanHead_LOD0']
# Masks are data, so FBX R is exported linearly rather than as an sRGB color.
for lod in range(3):
    bpy.ops.object.select_all(action='DESELECT')
    obj = bpy.data.objects['HumanHead_LOD' + str(lod)]
    obj.hide_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(filepath=str(OUT / (obj.name + '.fbx')), use_selection=True,
        object_types={'MESH'}, axis_forward='-Z', axis_up='Y',
        global_scale=1, apply_unit_scale=True, bake_space_transform=True,
        bake_anim=False, add_leaf_bones=False, path_mode='RELATIVE',
        embed_textures=False, mesh_smooth_type='FACE', colors_type='LINEAR',
        prioritize_active_color=True)
manifest = json.loads((OUT / 'MANIFEST.json').read_text())
manifest['editableBlend']['sha256'] = hashlib.sha256((OUT / manifest['editableBlend']['path']).read_bytes()).hexdigest()
for row in manifest['exports']:
    path = OUT / row['path']
    row['sha256'] = hashlib.sha256(path.read_bytes()).hexdigest()
    row['bytes'] = path.stat().st_size
manifest['hair']['fbxColorEncoding'] = 'LINEAR (R is mask data, not diffuse RGB)'
(OUT / 'MANIFEST.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n')
for obj in bpy.context.scene.objects:
    if obj.type == 'MESH':
        obj.hide_render = obj != lod0
        obj.hide_set(False)
scene = bpy.context.scene
scene.render.resolution_percentage = 55
scene.cycles.samples = 1
scene.cycles.use_denoising = False
mask_material = bpy.data.materials.new('HairMask_Review_Only')
mask_material.use_nodes = True
nodes = mask_material.node_tree.nodes
nodes.clear()
attribute = nodes.new('ShaderNodeVertexColor')
attribute.layer_name = 'HairScalpMask'
separate = nodes.new('ShaderNodeSeparateColor')
mix = nodes.new('ShaderNodeMixRGB')
mix.inputs[1].default_value = (.015, .08, .14, 1)
mix.inputs[2].default_value = (1, .025, .006, 1)
emission = nodes.new('ShaderNodeEmission')
output_node = nodes.new('ShaderNodeOutputMaterial')
links = mask_material.node_tree.links
links.new(attribute.outputs['Color'], separate.inputs['Color'])
links.new(separate.outputs['Red'], mix.inputs[0])
links.new(mix.outputs['Color'], emission.inputs['Color'])
links.new(emission.outputs[0], output_node.inputs['Surface'])
scene.view_layers[0].material_override = mask_material
for view, location in [('front', (0, -.8, .11)), ('side', (.8, 0, .11)), ('back', (0, .8, .11))]:
    scene.camera.location = location
    scene.camera.rotation_euler = (Vector((0, -.006, .105)) - scene.camera.location).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = str(OUT / ('hair-mask-' + view + '.png'))
    bpy.ops.render.render(write_still=True)

# Source connected components establish whether hair is a separable delivery.
adj = [[] for _ in source.data.vertices]
for edge in source.data.edges:
    a, b = edge.vertices
    adj[a].append(b)
    adj[b].append(a)
seen = set()
components = []
for start in range(len(adj)):
    if start in seen:
        continue
    pending = [start]
    seen.add(start)
    size = 0
    while pending:
        current = pending.pop()
        size += 1
        for neighbor in adj[current]:
            if neighbor not in seen:
                seen.add(neighbor)
                pending.append(neighbor)
    components.append(size)

bpy.ops.wm.read_factory_settings(use_empty=True)
rows = []
for lod in range(3):
    bpy.ops.import_scene.fbx(filepath=str(OUT / f'HumanHead_LOD{lod}.fbx'), use_anim=False, colors_type='LINEAR')
    meshes = [o for o in bpy.context.selected_objects if o.type == 'MESH']
    for obj in meshes:
        coordinates = [obj.matrix_world @ v.co for v in obj.data.vertices]
        rows.append({'lod': lod, 'name': obj.name,
                     'finitePositions': all(math.isfinite(x) for v in coordinates for x in v),
                     'boundsBlenderXYZ': {'min': [min(v[i] for v in coordinates) for i in range(3)],
                                          'max': [max(v[i] for v in coordinates) for i in range(3)]},
                     'finiteNormals': all(math.isfinite(x) for n in obj.data.corner_normals for x in n.vector),
                     'colorLayers': [{'name': layer.name, 'domain': layer.domain,
                                      'redMin': min(v.color[0] for v in layer.data),
                                      'redMax': max(v.color[0] for v in layer.data),
                                      'positiveCount': sum(v.color[0] > 0 for v in layer.data)}
                                     for layer in obj.data.color_attributes]})
    for obj in list(bpy.context.selected_objects):
        bpy.data.objects.remove(obj, do_unlink=True)
report = {'sourceHeadConnectedComponents': sorted(components, reverse=True),
          'hairIsSeparateSourceComponent': len(components) > 1,
          'fbxReadback': rows, 'unityVerified': False}
(OUT / 'INSPECTION.json').write_text(json.dumps(report, indent=2) + '\n')
print('HEAD_INSPECTED ' + json.dumps(report), flush=True)
