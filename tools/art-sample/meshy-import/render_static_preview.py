"""Bounded CPU preview of a prepared source, explicitly not a game screenshot."""
import argparse
import json
from pathlib import Path
import sys

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[3]


def aim(obj, point):
    obj.rotation_euler = (point - obj.location).to_track_quat('-Z', 'Y').to_euler()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--blend', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    source, output = args.blend.resolve(), args.output.resolve()
    if not source.is_relative_to(ROOT / 'work/meshy-import/prepared'):
        raise ValueError('Expected a derived source under work/meshy-import/prepared')
    if not output.is_relative_to(ROOT / 'work/meshy-import/previews') or output.exists():
        raise ValueError('Expected a new preview directory')
    bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False)
    scene = bpy.context.scene
    meshes = [o for o in scene.objects if o.type == 'MESH']
    for obj in meshes:
        obj.hide_render = not obj.name.endswith('_LOD0')
    high = [o for o in meshes if not o.hide_render]
    if len(high) != 1:
        raise ValueError('Expected one visible LOD0 mesh')
    points = [high[0].matrix_world @ Vector(c) for c in high[0].bound_box]
    low = Vector([min(p[i] for p in points) for i in range(3)])
    upper = Vector([max(p[i] for p in points) for i in range(3)])
    target = (low + upper) * .5
    extent = max(upper - low)
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 8
    scene.cycles.use_denoising = True
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 2
    scene.render.resolution_x = 1024
    scene.render.resolution_y = 640
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.film_transparent = False
    scene.world = bpy.data.worlds.new('PreviewNeutralWorld')
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs['Color'].default_value = (.55, .55, .55, 1)
    scene.world.node_tree.nodes['Background'].inputs['Strength'].default_value = .65
    scene.view_settings.view_transform = 'AgX'
    bpy.ops.object.camera_add(location=target + Vector((.3, -1.7, .55)) * extent)
    camera = bpy.context.object
    aim(camera, target)
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = extent * 1.18
    scene.camera = camera
    for name, delta, energy in [('Key', (.2, -.8, 1.6), 170), ('Fill', (-1.0, .3, .8), 80)]:
        bpy.ops.object.light_add(type='AREA', location=target + Vector(delta) * extent)
        light = bpy.context.object
        light.name = name
        light.data.energy = energy
        light.data.shape = 'DISK'
        light.data.size = extent * 1.3
        aim(light, target)
    output.mkdir(parents=True)
    scene.render.filepath = str(output / 'ak74m-lod0-source-preview.png')
    bpy.ops.render.render(write_still=True)
    (output / 'PREVIEW.json').write_text(json.dumps({
        'source': str(source.relative_to(ROOT)), 'renderer': 'Blender Cycles CPU',
        'samples': 8, 'threads': 2, 'unityScreenshot': False, 'inGameVerified': False,
        'image': 'ak74m-lod0-source-preview.png', 'visibleModel': high[0].name
    }, ensure_ascii=False, indent=2) + '\n')
    print('MESHY_SOURCE_PREVIEW_WRITTEN unityScreenshot=false')


if __name__ == '__main__':
    main()
