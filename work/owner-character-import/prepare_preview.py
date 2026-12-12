"""Восстанавливает материалы реального FBX из узлов исходника в отдельной сцене."""
import bpy
import json
import hashlib
from pathlib import Path
from mathutils import Vector

ROOT = Path('/Users/vokinsilok/DevGame/assets-source/visual-slice/characters/owner-kolya-v1')
SOURCE = ROOT / 'source/VaranBan_KolyaGastroler'
OUT = ROOT / 'preview'
EVIDENCE = ROOT / 'evidence'
bpy.ops.wm.open_mainfile(filepath=str(SOURCE / 'KolaGastroler.blend'), load_ui=False, use_scripts=False)
textures = {path.name: path for path in SOURCE.rglob('*.png')}
repairs = []
missing_unused = []
for image in bpy.data.images:
    filename = Path(image.filepath.replace('\\', '/')).name
    if filename in textures:
        before = image.filepath
        image.filepath = str(textures[filename])
        image.reload()
        repairs.append({'image': image.name, 'before': before, 'after': image.filepath, 'size': list(image.size), 'colorspace': image.colorspace_settings.name})
    elif image.type == 'IMAGE':
        missing_unused.append({'image': image.name, 'path': image.filepath, 'users': image.users})
source_materials = {material.name: material for material in bpy.data.materials if material.use_nodes}
for material in source_materials.values():
    material.use_fake_user = True
for obj in list(bpy.data.objects):
    bpy.data.objects.remove(obj, do_unlink=True)
bpy.ops.import_scene.fbx(filepath=str(SOURCE / 'KolaGastroler.fbx'), use_anim=True)
imported = list(bpy.context.selected_objects)
restored = []
mesh = next(obj for obj in imported if obj.type == 'MESH')
for slot in mesh.material_slots:
    imported_name = slot.material.name
    original_name = imported_name
    if original_name not in source_materials and original_name.rsplit('.', 1)[-1].isdigit():
        original_name = original_name.rsplit('.', 1)[0]
    if original_name not in source_materials:
        raise ValueError(f'MATERIAL_WITHOUT_SOURCE: {imported_name}')
    slot.material = source_materials[original_name]
    restored.append({'slot': len(restored), 'fbx_imported_material': imported_name, 'source_material': original_name})

# Исходная геометрия не меняется: масштаб для метрического просмотра задаёт только родитель.
root = bpy.data.objects.new('PREVIEW_ONLY_centimeter_to_meter', None)
bpy.context.collection.objects.link(root)
for obj in imported:
    if obj.parent is None:
        obj.parent = root
root.scale = (0.01, 0.01, 0.01)
bpy.context.view_layer.update()
scene = bpy.context.scene
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1
scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = 24
scene.cycles.use_denoising = True
scene.render.threads_mode = 'FIXED'
scene.render.threads = 4
scene.render.resolution_x = 1000
scene.render.resolution_y = 1100
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.render.film_transparent = False
scene.view_settings.view_transform = 'AgX'
scene.world = bpy.data.worlds.new('Preview_Studio_World')
scene.world.use_nodes = True
scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (0.17, 0.19, 0.23, 1)
scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = 0.35

floor_material = bpy.data.materials.new('PREVIEW_ONLY_floor')
floor_material.diffuse_color = (0.11, 0.12, 0.14, 1)
floor_material.use_nodes = True
floor_material.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.11, 0.12, 0.14, 1)
floor_material.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 0.8
bpy.ops.mesh.primitive_plane_add(size=200, location=(0, 0, -0.004))
floor = bpy.context.object
floor.name = 'PREVIEW_ONLY_studio_floor'
floor.data.materials.append(floor_material)

def point_at(obj, target):
    obj.rotation_euler = (Vector(target) - obj.location).to_track_quat('-Z', 'Y').to_euler()

def area(name, position, energy, size, color):
    light_data = bpy.data.lights.new(name, 'AREA')
    light_data.energy = energy
    light_data.shape = 'DISK'
    light_data.size = size
    light_data.color = color
    light = bpy.data.objects.new(name, light_data)
    bpy.context.collection.objects.link(light)
    light.location = position
    point_at(light, (0, 0, 1))

area('PREVIEW_ONLY_key', (3.5, -2.5, 4), 600, 4, (1, 0.94, 0.88))
area('PREVIEW_ONLY_fill', (1.8, 3.0, 2.3), 340, 3, (0.8, 0.88, 1))
area('PREVIEW_ONLY_rim', (-2, 0, 3.1), 500, 2.5, (0.85, 0.91, 1))
camera_data = bpy.data.cameras.new('PREVIEW_ONLY_Camera')
camera_data.type = 'ORTHO'
camera_data.ortho_scale = 2.18
camera = bpy.data.objects.new('PREVIEW_ONLY_Camera', camera_data)
bpy.context.collection.objects.link(camera)
scene.camera = camera
camera.location = (4, 0, 1.05)
point_at(camera, (0, 0, 0.93))
scene.render.filepath = str(OUT / 'owner-kolya-v1-front.png')
# Пути становятся переносимыми относительно отдельного preview, исходник остаётся неизменным.
for material in source_materials.values():
    for node in material.node_tree.nodes:
        if node.type == 'TEX_IMAGE' and node.image and not Path(node.image.filepath).is_file():
            raise ValueError(f'REQUIRED_IMAGE_MISSING: {node.image.filepath}')
for image in bpy.data.images:
    if image.filepath and Path(image.filepath).is_file():
        image.filepath = bpy.path.relpath(image.filepath, start=str(OUT))
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / 'owner-kolya-v1-fbx-preview.blend'), compress=True, relative_remap=False)
report = {'asset_id': 'owner-kolya-v1', 'geometry_source': 'original KolaGastroler.fbx', 'material_source': 'original KolaGastroler.blend node graph', 'geometry_edited': False, 'preview_parent_scale': 0.01, 'path_repairs': repairs, 'missing_unused_images': missing_unused, 'restored_slots': restored, 'render_engine': 'Cycles CPU', 'threads': 4, 'samples': 24, 'cameras': []}
for label, position in [('front', (4, 0, 1.05)), ('three-quarter', (3.5, -2.3, 1.3))]:
    camera.location = position
    point_at(camera, (0, 0, 0.93))
    scene.render.filepath = str(OUT / f'owner-kolya-v1-{label}.png')
    bpy.ops.render.render(write_still=True)
    report['cameras'].append({'view': label, 'location': list(camera.location), 'target': [0, 0, 0.93], 'ortho_scale': camera_data.ortho_scale, 'file': Path(scene.render.filepath).name})
(EVIDENCE / 'preview_report.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
print('PREVIEW_COMPLETE')
