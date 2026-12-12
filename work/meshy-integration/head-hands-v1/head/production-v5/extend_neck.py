"""Изолированное neck-only дополнение v4; запускать только после GO координатора.

Ни сдвига головы, ни новой редукции: исходные skin-вершины/грани/UV/маска
копируются, старый нижний cap заменяется боковиной и cap на Y=-.10 м.
Все записи — только рядом с этим скриптом, source v4 остаётся read-only.
"""
import argparse
from array import array
from collections import Counter, defaultdict
import hashlib
import json
import math
from pathlib import Path
import resource
import shutil
import statistics
import struct
import sys

import bmesh
import bpy
from mathutils import Vector

OUT = Path(__file__).resolve().parent
SOURCE = OUT.parent / 'production-v4'
SOURCE_BLEND = SOURCE / 'HumanHead_Editable.blend'
EXPECTED_BLEND_SHA = '648c4d1480b87e760ed516c1955e24cccd65ec8524050006f145e061c08a1746'
NAMES = ['HumanHead_EditableSource'] + ['HumanHead_LOD' + str(i) for i in range(3)]
PIXELS_CACHE = {}
# canonical +Y = Blender +Z; original transform/pivot/scale are untouched.
LEVELS = {
    'HumanHead_EditableSource': [(-.045, .985, .990), (-.072, 1.015, 1.010), (-.100, 1.060, 1.035)],
    'HumanHead_LOD0': [(-.045, .985, .990), (-.072, 1.015, 1.010), (-.100, 1.060, 1.035)],
    'HumanHead_LOD1': [(-.055, .995, 1.000), (-.100, 1.060, 1.035)],
    'HumanHead_LOD2': [(-.100, 1.060, 1.035)],
}


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def save(name, value):
    (OUT / name).write_text(json.dumps(value, ensure_ascii=False, indent=2) + '\n')


def floats_hash(rows):
    digest = hashlib.sha256()
    for row in rows:
        digest.update(struct.pack('<' + 'f' * len(row), *row))
    return digest.hexdigest()


def matrix_tuple(obj):
    return tuple(tuple(row) for row in obj.matrix_world)


def active(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.hide_set(False)
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def bounds(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    coordinates = [obj.matrix_world @ v.co for v in mesh.vertices]
    canonical = [(v.x, v.z, -v.y) for v in coordinates]
    low = [min(v[i] for v in canonical) for i in range(3)]
    high = [max(v[i] for v in canonical) for i in range(3)]
    bm = bmesh.new()
    bm.from_mesh(mesh)
    result = {'name': obj.name, 'vertices': len(mesh.vertices),
              'triangles': len(mesh.loop_triangles),
              'boundsCanonicalMeters': {'min': low, 'max': high,
                  'size': [high[i] - low[i] for i in range(3)]},
              'boundaryEdges': sum(e.is_boundary for e in bm.edges),
              'nonManifoldEdges': sum(not e.is_manifold for e in bm.edges)}
    bm.free()
    return result


def boundary_ring(mesh, skin_polygons, cap_polygons):
    """Один замкнутый контур, общий для original skin и старого cap."""
    skin_edges = {}
    for polygon in skin_polygons:
        loops = list(polygon.loop_indices)
        for a, b in zip(loops, loops[1:] + loops[:1]):
            va, vb = mesh.loops[a].vertex_index, mesh.loops[b].vertex_index
            skin_edges[tuple(sorted((va, vb)))] = (polygon.index, {va: a, vb: b})
    cap_edges = Counter()
    for polygon in cap_polygons:
        vertices = list(polygon.vertices)
        for a, b in zip(vertices, vertices[1:] + vertices[:1]):
            cap_edges[tuple(sorted((a, b)))] += 1
    edges = [e for e, count in cap_edges.items() if count == 1 and e in skin_edges]
    neighbors = defaultdict(list)
    for a, b in edges:
        neighbors[a].append(b)
        neighbors[b].append(a)
    if len(edges) < 16 or any(len(row) != 2 for row in neighbors.values()):
        raise ValueError('Нужен один чистый boundary ring старого neck cap')
    ring, previous, current = [], None, min(neighbors)
    while current not in ring:
        ring.append(current)
        next_vertex = next(v for v in neighbors[current] if v != previous)
        previous, current = current, next_vertex
    if current != ring[0] or len(ring) != len(neighbors):
        raise ValueError('Найдено несколько контуров cap')
    # CCW seen from +BlenderZ, for outward sidewall and down-facing cap.
    area = sum(mesh.vertices[a].co.x * mesh.vertices[b].co.y -
               mesh.vertices[b].co.x * mesh.vertices[a].co.y
               for a, b in zip(ring, ring[1:] + ring[:1]))
    if area < 0:
        ring.reverse()
    return ring, skin_edges


def neck_skin_patch(mesh, ring, edge_faces, uv_values):
    """Малый валидный skin patch без вытягивания случайных полос вдоль шеи.

    Из исходных соседних skin-треугольников выбирается спокойный фрагмент,
    близкий к медианному тону кромки. Исходная texture/UV не меняются.
    """
    albedo_node = mesh.materials[0].node_tree.nodes.get('Head_albedo')
    if not albedo_node or not albedo_node.image:
        raise ValueError('Не найдена каноническая albedo для выбора neck skin patch')
    image = albedo_node.image
    width, height = image.size
    if image.name not in PIXELS_CACHE:
        pixels = array('f', [0.]) * (width * height * 4)
        image.pixels.foreach_get(pixels)
        PIXELS_CACHE[image.name] = pixels
    pixels = PIXELS_CACHE[image.name]

    def rgb(uv):
        x = max(0, min(width - 1, int(uv.x * (width - 1))))
        y = max(0, min(height - 1, int(uv.y * (height - 1))))
        offset = 4 * (y * width + x)
        return tuple(pixels[offset:offset + 3])

    candidates = []
    for va, vb in zip(ring, ring[1:] + ring[:1]):
        pi, endpoint_loops = edge_faces[tuple(sorted((va, vb)))]
        points = [Vector(uv_values[li]) for li in mesh.polygons[pi].loop_indices]
        center = sum(points, Vector((0, 0))) / len(points)
        distances = []
        for a, b in zip(points, points[1:] + points[:1]):
            edge = b - a
            if edge.length > .00000001:
                distances.append(abs(edge.x * (center.y - a.y) - edge.y * (center.x - a.x)) / edge.length)
        if not distances or min(distances) < .0000001:
            continue
        radius = min(distances) * .65
        color = rgb(center)
        variation = sum(sum((a - b) ** 2 for a, b in zip(color, rgb(center + Vector(delta) * radius)))
                        for delta in [(-.35, 0), (.35, 0), (0, -.35), (0, .35)])
        candidates.append((center, radius, color, variation))
    if not candidates:
        raise ValueError('Не найден валидный neck skin UV patch')
    median = [statistics.median(row[2][i] for row in candidates) for i in range(3)]
    chosen = min(candidates, key=lambda row: sum((a - b) ** 2 for a, b in zip(row[2], median)) + row[3] * 2)
    return chosen[0], chosen[1]


def extend(obj):
    old = obj.data
    transform_before = matrix_tuple(obj)
    old_positions = [tuple(v.co) for v in old.vertices]
    upper_indices = [v.index for v in old.vertices if v.co.z >= 0]
    skin = [p for p in old.polygons if p.material_index == 0]
    cap = [p for p in old.polygons if p.material_index == 1]
    if [m.name for m in old.materials] != ['DG_HumanHead_SkinHair_PBR', 'DG_HumanHead_NeckCut']:
        raise ValueError('Изменились исходные material identity/order v4')
    if not cap or len(skin) + len(cap) != len(old.polygons):
        raise ValueError('Ожидались только original skin/hair и нижний NeckCut')
    ring, edge_faces = boundary_ring(old, skin, cap)
    cut_y = sum(old_positions[i][2] for i in ring) / len(ring)
    if abs(cut_y + .02694379) > .00001:
        raise ValueError('Неожиданное положение исходного neck ring')
    skin_vertices = {i for p in skin for i in p.vertices}
    if len(skin_vertices) != len(old.vertices):
        raise ValueError('В старом cap есть внутренние вершины: нужен отдельный адресный разбор')
    original_normals = [tuple(v.vector) for v in old.corner_normals]
    uv_layers = {layer.name: [tuple(v.uv) for v in layer.data] for layer in old.uv_layers}
    neck_patches = {name: neck_skin_patch(old, ring, edge_faces, values)
                    for name, values in uv_layers.items()}
    colors = {layer.name: {'domain': layer.domain, 'type': layer.data_type,
                           'values': [tuple(v.color) for v in layer.data]}
              for layer in old.color_attributes}
    if any(layer['domain'] != 'POINT' for layer in colors.values()):
        raise ValueError('Нужен исходный POINT vertex color, без переиндексации')
    original_skin_loops = [li for p in skin for li in p.loop_indices]
    positions = list(old_positions)
    polygons = [tuple(p.vertices) for p in skin]
    materials = [0] * len(polygons)
    smooth = [p.use_smooth for p in skin]
    uv_rows = {name: [values[li] for li in original_skin_loops]
               for name, values in uv_layers.items()}
    normal_rows = [original_normals[li] for li in original_skin_loops]
    # Original skin corner normals at the shared ring, never the cap normals.
    ring_normal_sum = defaultdict(lambda: Vector((0, 0, 0)))
    for polygon in skin:
        for li in polygon.loop_indices:
            vi = old.loops[li].vertex_index
            if vi in ring:
                ring_normal_sum[vi] += Vector(original_normals[li])
    ring_normals = {i: value.normalized() for i, value in ring_normal_sum.items()}
    center = sum((Vector(old_positions[i]) for i in ring), Vector()) / len(ring)
    rings = [list(ring)]
    for y, scale_x, scale_depth in LEVELS[obj.name]:
        fraction = (cut_y - y) / (cut_y + .100)
        indices = []
        for vi in ring:
            p = Vector(old_positions[vi])
            indices.append(len(positions))
            # Slight anatomical waist, then modest lower flare under the collar.
            positions.append((center.x + (p.x - center.x) * scale_x,
                              center.y + (p.y - center.y) * scale_depth + .003 * fraction,
                              y))
        rings.append(indices)
    for level in range(len(rings) - 1):
        top, lower = rings[level], rings[level + 1]
        top_fraction = (cut_y - positions[top[0]][2]) / (cut_y + .100)
        lower_fraction = (cut_y - positions[lower[0]][2]) / (cut_y + .100)
        for i, va in enumerate(ring):
            j, vb = (i + 1) % len(ring), ring[(i + 1) % len(ring)]
            polygon_index, endpoint_loops = edge_faces[tuple(sorted((va, vb)))]
            # Every new wall face uses one calm patch of original neck skin.
            # The full cylinder fits inside that valid triangle, with nonzero UV
            # area for tangents. No original UV/texture/material is changed.
            mapped = {}
            for name, values in uv_layers.items():
                patch_center, radius = neck_patches[name]
                def patch(u, v):
                    return tuple(patch_center + Vector(((u - .5) * .6, (v - .5) * .6)) * radius)
                a, b = i / len(ring), (i + 1) / len(ring)
                mapped[name] = [patch(a, top_fraction), patch(a, lower_fraction),
                                patch(b, lower_fraction), patch(b, top_fraction)]
            quad = [top[i], lower[i], lower[j], top[j]]
            for corners in [(0, 1, 2), (0, 2, 3)]:
                polygons.append(tuple(quad[k] for k in corners))
                materials.append(0)
                smooth.append(True)
                for name in uv_rows:
                    uv_rows[name].extend(mapped[name][k] for k in corners)
                normal_rows.extend([(0, 0, 0)] * 3)
    cap_center = len(positions)
    last_ring = rings[-1]
    cap_center_position = sum((Vector(positions[i]) for i in last_ring), Vector()) / len(last_ring)
    positions.append((cap_center_position.x, cap_center_position.y, -.100))
    for i, a in enumerate(last_ring):
        b = last_ring[(i + 1) % len(last_ring)]
        polygons.append((b, a, cap_center))
        materials.append(1)
        smooth.append(False)
        for name in uv_rows:
            uv_rows[name].extend([(0, 0), (0, 0), (0, 0)])
        normal_rows.extend([(0, 0, -1)] * 3)
    new = bpy.data.meshes.new(old.name + '_NeckExtended')
    new.from_pydata(positions, [], polygons)
    for material in old.materials:
        new.materials.append(material)
    for polygon, mi, is_smooth in zip(new.polygons, materials, smooth):
        polygon.material_index = mi
        polygon.use_smooth = is_smooth
    for name, rows in uv_rows.items():
        layer = new.uv_layers.new(name=name)
        layer.data.foreach_set('uv', [value for row in rows for value in row])
    for name, color in colors.items():
        layer = new.color_attributes.new(name=name, type=color['type'], domain='POINT')
        values = color['values'] + [(0, 0, 0, 1)] * (len(positions) - len(old_positions))
        layer.data.foreach_set('color', [value for row in values for value in row])
        if old.color_attributes.active_color and old.color_attributes.active_color.name == name:
            new.color_attributes.active_color = layer
    new.update()
    # Average only lateral skin normals, with the original ring normal at the seam.
    lateral_sum = defaultdict(lambda: Vector((0, 0, 0)))
    for polygon in new.polygons[len(skin):]:
        if polygon.material_index == 0:
            for vi in polygon.vertices:
                lateral_sum[vi] += polygon.normal * polygon.area
    for polygon in new.polygons[len(skin):]:
        if polygon.material_index != 0:
            continue
        for li in polygon.loop_indices:
            vi = new.loops[li].vertex_index
            normal_rows[li] = tuple(ring_normals[vi] if vi in ring_normals else lateral_sum[vi].normalized())
    new.normals_split_custom_set(normal_rows)
    obj.data = new
    result = bounds(obj)
    result.update({'oldVertexCount': len(old_positions), 'addedVertexCount': len(positions) - len(old_positions),
                   'neckRingVertices': len(ring), 'oldNeckMinY': cut_y,
                   'extensionLevelsCanonicalY': LEVELS[obj.name]})
    position_before = floats_hash(old_positions)
    position_after = floats_hash(tuple(v.co) for v in new.vertices[:len(old_positions)])
    upper_before = floats_hash(old_positions[i] for i in upper_indices)
    upper_after = floats_hash(tuple(new.vertices[i].co) for i in upper_indices)
    proof = {'name': obj.name, 'originalIndicesRetained': True,
             'allOriginalVertexPositionsExact': position_before == position_after,
             'allOriginalVertexSHA256Before': position_before, 'allOriginalVertexSHA256After': position_after,
             'verticesCanonicalYGe0': len(upper_indices),
             'verticesCanonicalYGe0Exact': upper_before == upper_after,
             'verticesCanonicalYGe0SHA256Before': upper_before, 'verticesCanonicalYGe0SHA256After': upper_after,
             'objectMatrixExact': transform_before == matrix_tuple(obj),
             'originalSkinUVExact': {}, 'originalVertexColorExact': {},
             'originalSkinFacesExact': [tuple(p.vertices) for p in new.polygons[:len(skin)]] == [tuple(p.vertices) for p in skin]}
    original_loop_count = len(original_skin_loops)
    for name, values in uv_layers.items():
        before_hash = floats_hash(values[li] for li in original_skin_loops)
        after_hash = floats_hash(tuple(row.uv) for row in new.uv_layers[name].data[:original_loop_count])
        proof['originalSkinUVExact'][name] = {'before': before_hash, 'after': after_hash, 'exact': before_hash == after_hash}
    for name, color in colors.items():
        before_hash = floats_hash(color['values'])
        after_hash = floats_hash(tuple(row.color) for row in new.color_attributes[name].data[:len(old_positions)])
        proof['originalVertexColorExact'][name] = {'before': before_hash, 'after': after_hash, 'exact': before_hash == after_hash}
    proof['originalSkinNormalsMaxAbsDelta'] = max(abs(a - b) for expected, actual in zip(normal_rows[:original_loop_count], new.corner_normals[:original_loop_count]) for a, b in zip(expected, actual.vector))
    normal_deltas = [(max(abs(a - b) for a, b in zip(expected, actual.vector)),
                      new.loops[li].vertex_index)
                     for li, (expected, actual) in enumerate(zip(normal_rows[:original_loop_count], new.corner_normals[:original_loop_count]))]
    proof['originalSkinNormalsYGe0MaxAbsDelta'] = max(delta for delta, vi in normal_deltas if old_positions[vi][2] >= 0)
    largest_normal_delta, largest_delta_vi = max(normal_deltas)
    p = old_positions[largest_delta_vi]
    proof['largestNormalDeltaPositionCanonical'] = [p[0], p[2], -p[1]]
    proof['normalDeltaExplanation'] = 'Добавленная боковина меняет fan basis нормалей на прежней нижней кромке. Верхние normals повторно упакованы Blender (порог maxAbsDelta .001); geometry/UV/R выше Y0 остаются exact.'
    required = [proof['allOriginalVertexPositionsExact'], proof['verticesCanonicalYGe0Exact'],
                proof['objectMatrixExact'], proof['originalSkinFacesExact']]
    required += [row['exact'] for row in proof['originalSkinUVExact'].values()]
    required += [row['exact'] for row in proof['originalVertexColorExact'].values()]
    if not all(required) or result['boundaryEdges'] or result['nonManifoldEdges'] or proof['originalSkinNormalsYGe0MaxAbsDelta'] > .001:
        save('FAILED_INVARIANT.json', {'proof': proof, 'mesh': result})
        raise ValueError('Нарушена неизменность верхней головы/UV/R или замкнутость шеи')
    return result, proof


def render_views(lods):
    scene = bpy.context.scene
    for obj in scene.objects:
        if obj.type == 'MESH':
            obj.hide_render = obj is not lods[0]
    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = True
    scene.render.threads_mode = 'FIXED'
    scene.render.threads = 2
    scene.render.resolution_x = 512
    scene.render.resolution_y = 640
    scene.render.resolution_percentage = 100
    scene.view_layers[0].material_override = None
    camera = scene.camera
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = .39
    target = Vector((0, -.006, .061))
    images = []
    for name, location in [('front', (0, -.8, .065)), ('side', (.8, 0, .065)), ('threequarter', (.45, -.75, .065))]:
        camera.location = location
        camera.rotation_euler = (target - camera.location).to_track_quat('-Z', 'Y').to_euler()
        filename = 'neck-' + name + '.png'
        scene.render.filepath = str(OUT / filename)
        bpy.ops.render.render(write_still=True)
        images.append(filename)
    return images


def upper_glb_positions(path):
    data = path.read_bytes()
    length = struct.unpack_from('<I', data, 12)[0]
    doc = json.loads(data[20:20 + length])
    binary_start = 20 + length + 8
    result = {}
    for node in doc['nodes']:
        if 'mesh' not in node:
            continue
        values = []
        for primitive in doc['meshes'][node['mesh']]['primitives']:
            accessor = doc['accessors'][primitive['attributes']['POSITION']]
            view = doc['bufferViews'][accessor['bufferView']]
            offset = binary_start + view.get('byteOffset', 0) + accessor.get('byteOffset', 0)
            stride = view.get('byteStride', 12)
            for i in range(accessor['count']):
                value = struct.unpack_from('<fff', data, offset + i * stride)
                if not all(math.isfinite(x) for x in value):
                    raise ValueError('GLB содержит нечисловую position')
                if value[1] >= 0:
                    values.append(struct.pack('<fff', *value))
        result[node['name']] = sorted(set(values))
    return result


def readback():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    rows = []
    for i in range(3):
        bpy.ops.import_scene.fbx(filepath=str(OUT / f'HumanHead_LOD{i}.fbx'), use_anim=False, colors_type='LINEAR')
        for obj in list(bpy.context.selected_objects):
            if obj.type == 'MESH':
                coordinates = [obj.matrix_world @ v.co for v in obj.data.vertices]
                side_materials, cap_materials = set(), set()
                side_count, cap_count = 0, 0
                color = obj.data.color_attributes.get('HairScalpMask')
                neck_mask_nonzero = 0
                for polygon in obj.data.polygons:
                    heights = [coordinates[i].z for i in polygon.vertices]
                    material_name = obj.data.materials[polygon.material_index].name
                    if max(heights) < -.0269 and max(heights) - min(heights) > .00001:
                        side_materials.add(material_name)
                        side_count += 1
                    if max(abs(y + .1) for y in heights) < .000001:
                        cap_materials.add(material_name)
                        cap_count += 1
                    if color:
                        for li in polygon.loop_indices:
                            vi = obj.data.loops[li].vertex_index
                            ci = li if color.domain == 'CORNER' else vi
                            if coordinates[vi].z < 0 and color.data[ci].color[0] != 0:
                                neck_mask_nonzero += 1
                rows.append({'name': obj.name,
                    'finitePositions': all(math.isfinite(x) for v in coordinates for x in v),
                    'finiteNormals': all(math.isfinite(x) for n in obj.data.corner_normals for x in n.vector),
                    'canonicalMinY': min(v.z for v in coordinates),
                    'hairMaskPresent': color is not None,
                    'neckMaskNonzeroCorners': neck_mask_nonzero,
                    'sidewallFaces': side_count, 'sidewallMaterials': sorted(side_materials),
                    'bottomCapFaces': cap_count, 'bottomCapMaterials': sorted(cap_materials),
                    'sidewallIsSkin': bool(side_materials) and all(n == 'DG_HumanHead_SkinHair_PBR' or n.startswith('DG_HumanHead_SkinHair_PBR.') for n in side_materials),
                    'bottomCapIsNeckCut': bool(cap_materials) and all(n == 'DG_HumanHead_NeckCut' or n.startswith('DG_HumanHead_NeckCut.') for n in cap_materials)})
            bpy.data.objects.remove(obj, do_unlink=True)
    if len(rows) != 3 or not all(row['finitePositions'] and row['finiteNormals'] and row['hairMaskPresent'] and row['sidewallIsSkin'] and row['bottomCapIsNeckCut'] and row['neckMaskNonzeroCorners'] == 0 and abs(row['canonicalMinY'] + .1) < .000001 for row in rows):
        raise ValueError('FBX readback не прошёл')
    return rows


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--run-after-go', action='store_true')
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else [])
    if not args.run_after_go:
        raise ValueError('Запуск только после отдельного GO координатора: --run-after-go')
    if (OUT / 'HumanHead_Editable.blend').exists() or (OUT / 'MANIFEST.json').exists():
        raise ValueError('Готовый/частичный v5 не перезаписывается')
    if sha(SOURCE_BLEND) != EXPECTED_BLEND_SHA:
        raise ValueError('Изменился canonical v4 .blend')
    source_manifest_sha = sha(SOURCE / 'MANIFEST.json')
    source_manifest = json.loads((SOURCE / 'MANIFEST.json').read_text())
    bpy.ops.wm.open_mainfile(filepath=str(SOURCE_BLEND))
    bpy.context.preferences.filepaths.save_version = 0
    results, proofs = [], []
    for name in NAMES:
        result, proof = extend(bpy.data.objects[name])
        results.append(result)
        proofs.append(proof)
    (OUT / 'textures').mkdir()
    for texture in source_manifest['textures']:
        path = Path(texture['path'])
        if path.is_absolute() or '..' in path.parts:
            raise ValueError('Неожиданный source texture path')
        shutil.copyfile(SOURCE / path, OUT / path)
    for image in bpy.data.images:
        if image.filepath:
            original_path = Path(bpy.path.abspath(image.filepath))
            candidate = OUT / 'textures' / original_path.name
            if candidate.is_file():
                image.filepath = str(candidate)
    (OUT / 'provenance').mkdir()
    for name in ['READY.json', 'PASSPORT.json']:
        shutil.copyfile(SOURCE / 'provenance' / name, OUT / 'provenance' / name)
    source_mask = json.loads((SOURCE / 'HAIR_SCALP_MASK.json').read_text())
    source_mask['lods'] = []
    lods = [bpy.data.objects['HumanHead_LOD' + str(i)] for i in range(3)]
    for obj in lods:
        layer = obj.data.color_attributes['HairScalpMask']
        source_mask['lods'].append({'object': obj.name, 'domain': 'Blender POINT / pre-FBX control points',
            'vertexCount': len(obj.data.vertices), 'weightsR': [row.color[0] for row in layer.data],
            'positionsCanonicalMeters': [[v.co.x, v.co.z, -v.co.y] for v in obj.data.vertices]})
    save('HAIR_SCALP_MASK.json', source_mask)
    bpy.data.orphans_purge(do_recursive=True)
    exports = []
    for obj in lods:
        active(obj)
        path = OUT / (obj.name + '.fbx')
        bpy.ops.export_scene.fbx(filepath=str(path), use_selection=True, object_types={'MESH'},
            axis_forward='-Z', axis_up='Y', global_scale=1, apply_unit_scale=True,
            bake_space_transform=True, bake_anim=False, add_leaf_bones=False,
            path_mode='RELATIVE', embed_textures=False, mesh_smooth_type='FACE',
            colors_type='LINEAR', prioritize_active_color=True)
        exports.append({'path': path.name, 'sha256': sha(path), 'bytes': path.stat().st_size})
    bpy.ops.object.select_all(action='DESELECT')
    for obj in lods:
        obj.select_set(True)
    path = OUT / 'HumanHead_LODs.glb'
    bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', use_selection=True,
        export_yup=True, export_apply=True, export_texcoords=True, export_normals=True,
        export_tangents=True, export_materials='EXPORT', export_animations=False,
        export_image_format='AUTO', export_vertex_color='NONE')
    exports.append({'path': path.name, 'sha256': sha(path), 'bytes': path.stat().st_size})
    old_glb, new_glb = upper_glb_positions(SOURCE / path.name), upper_glb_positions(path)
    glb_proof = {name: {'uniqueVerticesYGe0': len(values), 'exact': new_glb.get(name) == values,
        'beforeSHA256': hashlib.sha256(b''.join(values)).hexdigest(),
        'afterSHA256': hashlib.sha256(b''.join(new_glb.get(name, []))).hexdigest()}
        for name, values in old_glb.items()}
    if not all(row['exact'] for row in glb_proof.values()):
        save('FAILED_GLB_INVARIANT.json', glb_proof)
        raise ValueError('GLB изменил position головы выше Y=0')
    images = render_views(lods)
    for obj in bpy.context.scene.objects:
        if obj.type == 'MESH':
            obj.hide_set(obj is not lods[0])
    for image in bpy.data.images:
        if image.filepath and str(OUT) in image.filepath:
            image.filepath = bpy.path.relpath(image.filepath, start=str(OUT))
    blend_path = OUT / 'HumanHead_Editable.blend'
    bpy.ops.wm.save_as_mainfile(filepath=str(blend_path))
    fbx_readback = readback()
    if sha(SOURCE_BLEND) != EXPECTED_BLEND_SHA or sha(SOURCE / 'MANIFEST.json') != source_manifest_sha:
        raise ValueError('Изменился source v4 во время подготовки')
    save('INVARIANT_PROOF.json', {'objects': proofs, 'glbYGe0': glb_proof,
                                'fbxReadback': fbx_readback, 'unityVerified': False})
    manifest = {key: source_manifest[key] for key in ['schemaVersion', 'assetId', 'source', 'license', 'units', 'canonicalAxes', 'blenderAxes', 'fbxExportAxes', 'pivot', 'hair', 'uv', 'rig', 'colliders']}
    manifest.update({'status': 'neck-extended-awaiting-render-review-and-Unity',
        'derivativeSource': {'path': '../production-v4/HumanHead_Editable.blend',
                            'sha256': EXPECTED_BLEND_SHA, 'manifestSHA256': source_manifest_sha},
        'neckExtension': {'canonicalMinY': -.100, 'oldMinY': -.02694379,
            'originalVerticesMoved': False, 'pivotScaleSkullFaceUnchanged': True,
            'sideMaterialIndex': 0, 'capMaterialIndex': 1,
            'sideUV': 'Новая боковина использует малый спокойный patch исходной neck skin, близкий к медианному тону кромки; все исходные UV/текстуры не изменены.',
            'levels': LEVELS, 'lowerCenterShiftCanonicalZ': -.003},
        'editableHead': results[0], 'lods': results[1:],
        'textures': source_manifest['textures'], 'exports': exports,
        'editableBlend': {'path': blend_path.name, 'sha256': sha(blend_path)},
        'proof': 'INVARIANT_PROOF.json',
        'preview': {'images': images, 'renderer': 'Cycles CPU', 'threads': 2, 'samples': 12,
                    'agentVisualReviewCompleted': False, 'unityScreenshot': False},
        'sourceUnchanged': True, 'bodyOrHandsIncluded': False,
        'unityVerified': False, 'inGameVerified': False, 'ownerAccepted': False,
        'peakProcessGiB': resource.getrusage(resource.RUSAGE_SELF).ru_maxrss / 1024**3,
        'limitations': ['Runtime neck/collar fit ещё не проверен.',
                        'Новые нижние кольца добавляют triangles; исходная голова повторно не редуцировалась.',
                        'Волосы и исходные appearance-ограничения v4 не изменены.']})
    save('MANIFEST.json', manifest)
    print('NECK_V5_PRODUCED ' + json.dumps({'lods': results[1:], 'sourceUnchanged': True,
        'originalUpperVerticesExact': True, 'unityVerified': False}), flush=True)


if __name__ == '__main__':
    main()
