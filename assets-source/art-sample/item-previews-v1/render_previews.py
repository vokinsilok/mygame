"""Deterministic offline previews of existing item geometry; never opens Unity.

Run from repository root:
work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background \
  --factory-startup --threads 2 --python-exit-code 1 \
  --python assets-source/art-sample/item-previews-v1/render_previews.py
Optional after --: one or more exact item names.
"""
import bpy
import hashlib
import json
import math
import re
import sys
from pathlib import Path
from mathutils import Matrix, Vector
from bpy_extras.object_utils import world_to_camera_view

OUT = Path(__file__).resolve().parent
ROOT = OUT.parents[2]
MODELS = ROOT / 'apps/unity/DevGame/Assets/DevGame/S2/Content/Models'
FP = ROOT / 'assets-source/art-sample/realism-yard-v1/first-person-v4'
VENDOR = ROOT / 'assets-source/art-sample/realism-yard-v1/vendor/stein-m700'
ITEMS = [('Food', 9), ('Water', 10), ('Bandage', 11), ('Medkit', 12),
         ('RepairKit', 18), ('ArmorVest', 28), ('Helmet', 29), ('M700', 30)]
ONLY = set(sys.argv[sys.argv.index('--') + 1:]) if '--' in sys.argv else set()
REPORT = {}
SOURCES = set()


def use(path):
    path = Path(path).resolve()
    if not path.is_file():
        raise FileNotFoundError(path)
    SOURCES.add(path)
    return path


def write_json(path, value):
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def bounds(objects):
    return [o.matrix_world @ v.co for o in objects for v in o.data.vertices]


def load_s2(name):
    use(ROOT / 'assets-source/s2/survival-workbench/PROVENANCE.md')
    obj_path = use(MODELS / (name + '_LOD0.obj'))
    use(obj_path.with_suffix('.mtl'))
    bpy.ops.wm.obj_import(filepath=str(obj_path), forward_axis='NEGATIVE_Z', up_axis='Y')
    objects = [o for o in bpy.context.scene.objects if o.type == 'MESH']
    materials = []
    # Use actual Unity Standard material constants, rather than OBJ's generic Ns.
    # These existing S2 materials have no maps; do not invent texture detail.
    for obj in objects:
        for mat in obj.data.materials:
            if not mat or mat.name in materials:
                continue
            mat_path = use(MODELS / 'Materials' / (name + '_LOD0-' + mat.name + '.mat'))
            text = mat_path.read_text()
            color = re.search(r'_Color: \{r: ([^,]+), g: ([^,]+), b: ([^,]+), a: ([^}]+)\}', text)
            rgba = tuple(float(x) for x in color.groups())
            metallic = float(re.search(r'_Metallic: (\S+)', text).group(1))
            smoothness = float(re.search(r'_Glossiness: (\S+)', text).group(1))
            mat.use_nodes = True
            mat.node_tree.nodes.clear()
            bsdf = mat.node_tree.nodes.new('ShaderNodeBsdfPrincipled')
            output = mat.node_tree.nodes.new('ShaderNodeOutputMaterial')
            bsdf.inputs['Base Color'].default_value = rgba
            bsdf.inputs['Metallic'].default_value = metallic
            bsdf.inputs['Roughness'].default_value = 1 - smoothness
            mat.node_tree.links.new(bsdf.outputs['BSDF'], output.inputs['Surface'])
            mat.diffuse_color = rgba
            materials.append(mat.name)
    return objects, {'geometry': str(obj_path.relative_to(ROOT)), 'materials': materials,
                     'quality': 'existing_s2_low_detail_untextured',
                     'qualityNote': 'Настоящая текущая low-poly S2-модель и её плоские Unity-материалы; не новый финальный реалистичный предметный арт.'}


def load_m700():
    source = use(FP / 'source/realism-fp-v4.blend')
    use(FP / 'MATERIALS.json')
    use(VENDOR / 'extracted/license.txt')
    use(VENDOR / 'PROVENANCE.md')
    use(VENDOR / 'extracted/Assets/SKM_SniperR700.fbx')
    bpy.ops.wm.open_mainfile(filepath=str(source), use_scripts=False)
    rig = bpy.data.objects.get('M700_WeaponRig')
    if rig:
        rig.animation_data_clear()
        for bone in rig.pose.bones:
            bone.matrix_basis.identity()
    bpy.context.scene.frame_set(1)
    bpy.context.view_layer.update()
    copied = []
    for name in ['M700_Rifle_LOD0', 'M700_ReceiverRail']:
        old = bpy.data.objects[name]
        mesh = bpy.data.meshes.new_from_object(old.evaluated_get(bpy.context.evaluated_depsgraph_get()))
        mesh.transform(old.matrix_world)
        obj = bpy.data.objects.new('Icon_' + name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        copied.append(obj)
    keep = {o.name for o in copied}
    for obj in list(bpy.data.objects):
        if obj.name not in keep:
            bpy.data.objects.remove(obj, do_unlink=True)
    # Retain the source weapon shader graph, UVs, normal/MS/AO interpretation.
    used_images = set()
    for obj in copied:
        for material in obj.data.materials:
            if material and material.use_nodes:
                for node in material.node_tree.nodes:
                    if node.type == 'TEX_IMAGE' and node.image:
                        used_images.add(node.image.name)
                        use(bpy.path.abspath(node.image.filepath))
    # Rotate the existing rifle to a legible side profile, without changing shape.
    rotation = Matrix.Rotation(math.radians(-90), 4, 'Z')
    for obj in copied:
        obj.data.transform(rotation)
    return copied, {'geometry': str(source.relative_to(ROOT)),
                    'objects': ['M700_Rifle_LOD0', 'M700_ReceiverRail'],
                    'materials': ['FP_M700'], 'sourceImages': sorted(used_images),
                    'quality': 'existing_v4_textured_weapon',
                    'qualityNote': 'Настоящая CC0 M700 Stein Games, подготовленная в v4; руки, камера первого лица и новый optic не включены. Внешний вид не доказывает Unity/runtime проверку.'}


def area(scene, name, location, energy, size, color):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy, data.shape, data.size, data.color = energy, 'DISK', size, color
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.location = location
    obj.rotation_euler = (Vector((0, 0, 0.4)) - obj.location).to_track_quat('-Z', 'Y').to_euler()


def compact_shadow(scene, objects, camera, points, floor_z):
    # Preserve the complete object/AA silhouette. Fade only the physically rendered
    # catcher shadow into a bounded soft oval, avoiding a gray full-canvas haze.
    # This is ordinary render compositing, with no replacement item geometry.
    for obj in objects:
        obj.pass_index = 1
    bpy.context.view_layer.use_pass_object_index = True
    scene.use_nodes = True
    nodes, links = scene.node_tree.nodes, scene.node_tree.links
    nodes.clear()
    layer = nodes.new('CompositorNodeRLayers')
    silhouette = nodes.new('CompositorNodeIDMask')
    silhouette.index, silhouette.use_antialiasing = 1, True
    links.new(layer.outputs['IndexOB'], silhouette.inputs['ID value'])
    expand = nodes.new('CompositorNodeDilateErode')
    expand.mode, expand.distance = 'DISTANCE', 3
    links.new(silhouette.outputs['Alpha'], expand.inputs['Mask'])
    ground = world_to_camera_view(scene, camera, Vector((0, 0, floor_z)))
    projected = [world_to_camera_view(scene, camera, p) for p in points]
    oval = nodes.new('CompositorNodeEllipseMask')
    oval.x = min(0.65, max(0.35, ground.x))
    oval.y = min(0.8, max(0.19, ground.y))
    oval.width = min(0.74, max(0.2, (max(p.x for p in projected) - min(p.x for p in projected)) * 0.95))
    oval.height = 0.14
    blur = nodes.new('CompositorNodeBlur')
    blur.filter_type, blur.size_x, blur.size_y = 'GAUSS', 28, 22
    links.new(oval.outputs['Mask'], blur.inputs['Image'])
    maximum = nodes.new('CompositorNodeMath')
    maximum.operation = 'MAXIMUM'
    links.new(expand.outputs['Mask'], maximum.inputs[0])
    links.new(blur.outputs['Image'], maximum.inputs[1])
    multiply = nodes.new('CompositorNodeMath')
    multiply.operation = 'MULTIPLY'
    links.new(layer.outputs['Alpha'], multiply.inputs[0])
    links.new(maximum.outputs[0], multiply.inputs[1])
    alpha = nodes.new('CompositorNodeSetAlpha')
    alpha.mode = 'REPLACE_ALPHA'
    links.new(layer.outputs['Image'], alpha.inputs['Image'])
    links.new(multiply.outputs[0], alpha.inputs['Alpha'])
    output = nodes.new('CompositorNodeComposite')
    links.new(alpha.outputs['Image'], output.inputs['Image'])


def render_item(name, template):
    reset()
    objects, info = load_m700() if name == 'M700' else load_s2(name)
    scene = bpy.context.scene
    # Normalize only the offline presentation: real aspect and topology stay intact.
    points = bounds(objects)
    lo = Vector(tuple(min(p[i] for p in points) for i in range(3)))
    hi = Vector(tuple(max(p[i] for p in points) for i in range(3)))
    scale = 1.5 / max(hi - lo)
    center = (lo + hi) / 2
    for obj in objects:
        obj.matrix_world = Matrix.Scale(scale, 4) @ Matrix.Translation(-center) @ obj.matrix_world
    points = bounds(objects)
    floor_z = min(p.z for p in points) - 0.012
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 32
    scene.cycles.seed = 1701
    scene.cycles.use_denoising = True
    scene.cycles.use_adaptive_sampling = False
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 2
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.image_settings.color_depth = '8'
    scene.render.image_settings.compression = 75
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.look = 'AgX - Medium High Contrast'
    scene.view_settings.exposure = 0
    scene.view_settings.gamma = 1
    world = bpy.data.worlds.new('Icon_StudioFill')
    scene.world, world.use_nodes = world, True
    world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.55, 0.62, 0.72, 1)
    world.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.45
    area(scene, 'Icon_Key', (-2.8, -3.8, 5), 420, 3.0, (1.0, 0.91, 0.80))
    area(scene, 'Icon_Fill', (3.0, -0.6, 2), 150, 2.8, (0.76, 0.86, 1.0))
    area(scene, 'Icon_Rim', (0, 3, 3.8), 280, 2.4, (0.9, 0.96, 1.0))
    bpy.ops.mesh.primitive_plane_add(size=12, location=(0, 0, floor_z))
    plane = bpy.context.object
    plane.name, plane.is_shadow_catcher = 'Icon_ShadowCatcher', True
    # Catcher contributes only physically cast shadow to PNG transparency.
    camera_data = bpy.data.cameras.new('Icon_Ortho')
    camera = bpy.data.objects.new('Icon_Ortho', camera_data)
    scene.collection.objects.link(camera)
    camera.location = (0, -5, 2.6) if name == 'M700' else (3.4, -5, 3.0)
    camera.rotation_euler = (-camera.location).to_track_quat('-Z', 'Y').to_euler()
    if name == 'M700':
        camera.rotation_euler.rotate_axis('Z', math.radians(-24))
    camera_data.type = 'ORTHO'
    camera_data.clip_start, camera_data.clip_end = 0.01, 100
    scene.camera = camera
    bpy.context.view_layer.update()
    # Fit projected silhouette, keeping >=38px horizontal/vertical clear margin.
    camera_data.ortho_scale = 1
    projected = [world_to_camera_view(scene, camera, p) for p in points]
    w = max(p.x for p in projected) - min(p.x for p in projected)
    h = max(p.y for p in projected) - min(p.y for p in projected)
    camera_data.ortho_scale = max(w, h) / 0.85
    # Center the actual projected mesh, independent of asymmetrical geometry.
    projected = [world_to_camera_view(scene, camera, p) for p in points]
    dx = ((max(p.x for p in projected) + min(p.x for p in projected)) / 2 - 0.5) * camera_data.ortho_scale
    dy = ((max(p.y for p in projected) + min(p.y for p in projected)) / 2 - 0.5) * camera_data.ortho_scale
    camera.location += camera.rotation_euler.to_matrix() @ Vector((dx, dy, 0))
    bpy.context.view_layer.update()
    projected = [world_to_camera_view(scene, camera, p) for p in points]
    info.update(template=template, itemType=name, output='icons/' + name + '.png',
                vertices=sum(len(o.data.vertices) for o in objects),
                polygons=sum(len(o.data.polygons) for o in objects),
                projectedBoundsPixels=[[round(min(p[i] for p in projected) * 512, 2) for i in range(2)],
                                       [round(max(p[i] for p in projected) * 512, 2) for i in range(2)]],
                camera={'type': 'ORTHO', 'location': list(camera.location),
                        'rotationEuler': list(camera.rotation_euler), 'orthoScale': camera_data.ortho_scale},
                presentationOnlyScale=scale)
    compact_shadow(scene, objects, camera, points, floor_z)
    (OUT / 'icons').mkdir(exist_ok=True)
    scene.render.filepath = str(OUT / info['output'])
    bpy.ops.render.render(write_still=True)
    REPORT[name] = info
    print('ITEM_PREVIEW_READY', name, flush=True)


for name, template in ITEMS:
    if not ONLY or name in ONLY:
        render_item(name, template)

use(ROOT / 'apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Inventory.cs')

old_report = OUT / 'RENDER_REPORT.json'
all_report = json.loads(old_report.read_text()) if old_report.exists() else {}
all_report.update(REPORT)
write_json(old_report, all_report)
manifest_path = OUT / 'SOURCE_SHA256.json'
hashes = json.loads(manifest_path.read_text()) if manifest_path.exists() else {}
hashes.update({str(p.relative_to(ROOT)): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(SOURCES)})
write_json(manifest_path, hashes)
print('ITEM_PREVIEW_BATCH_COMPLETE', len(REPORT), flush=True)
