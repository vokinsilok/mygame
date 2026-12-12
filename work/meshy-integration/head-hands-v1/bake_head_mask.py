"""Pack technical skin/hair tint channels from the authored head UV and scalp weights."""
from __future__ import annotations

import argparse
import hashlib
import json
import itertools
import math
import struct
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageFilter


COMPONENTS = {5120: ('b', 1), 5121: ('B', 1), 5122: ('h', 2),
              5123: ('H', 2), 5125: ('I', 4), 5126: ('f', 4)}
WIDTHS = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4}


def load_glb(path):
    raw = path.read_bytes()
    magic, version, size = struct.unpack_from('<III', raw)
    if (magic, version, size) != (0x46546c67, 2, len(raw)):
        raise ValueError('Invalid GLB2 header')
    offset, document, binary = 12, None, None
    while offset < len(raw):
        length, kind = struct.unpack_from('<II', raw, offset)
        chunk = raw[offset + 8:offset + 8 + length]
        if kind == 0x4e4f534a:
            document = json.loads(chunk)
        elif kind == 0x004e4942:
            binary = chunk
        offset += 8 + length
    if document is None or binary is None:
        raise ValueError('GLB JSON/BIN required')
    return document, binary


def accessor(document, binary, index):
    a = document['accessors'][index]
    if 'sparse' in a:
        raise ValueError('Sparse accessor not supported by this production packet')
    view = document['bufferViews'][a['bufferView']]
    code, component_size = COMPONENTS[a['componentType']]
    width = WIDTHS[a['type']]
    stride = view.get('byteStride', component_size * width)
    offset = view.get('byteOffset', 0) + a.get('byteOffset', 0)
    normalizer = 1
    if a.get('normalized'):
        normalizer = {5121: 255, 5123: 65535}.get(a['componentType'])
        if normalizer is None:
            raise ValueError('Unexpected normalized component')
    result = []
    for i in range(a['count']):
        values = struct.unpack_from('<' + code * width, binary, offset + i * stride)
        result.append(tuple(v / normalizer for v in values))
    return result


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--glb', type=Path, required=True)
    parser.add_argument('--albedo', type=Path, required=True)
    parser.add_argument('--out', type=Path, required=True)
    parser.add_argument('--scalp-json', type=Path)
    parser.add_argument('--lod-name', default='Head_LOD0')
    args = parser.parse_args()
    if args.out.exists():
        raise FileExistsError(args.out)
    document, binary = load_glb(args.glb)
    selected = [n['mesh'] for n in document.get('nodes', [])
                if n.get('name') == args.lod_name and 'mesh' in n]
    meshes = [document['meshes'][i] for i in selected]
    if len(meshes) != 1:
        raise ValueError('One explicitly named head LOD is required: ' + args.lod_name)
    albedo = Image.open(args.albedo).convert('RGB')
    width, height = albedo.size
    if max(width, height) > 8192:
        raise ValueError('Unexpected texture dimensions')
    scalp = Image.new('L', albedo.size, 0)
    paint = ImageDraw.Draw(scalp)
    counts = {'triangles': 0, 'weightedTriangles': 0}
    position_weights = None
    if args.scalp_json:
        source = json.loads(args.scalp_json.read_text())
        rows = [r for r in source['lods'] if r['object'] == args.lod_name]
        if len(rows) != 1:
            raise ValueError('One matching authored scalp sidecar is required')
        row = rows[0]
        position_weights = {}
        for position, weight in zip(row['positionsCanonicalMeters'], row['weightsR'], strict=True):
            key = tuple(round(v, 5) for v in position)
            if key in position_weights and abs(position_weights[key][1] - weight) > .001:
                raise ValueError('Ambiguous authored scalp position')
            position_weights[key] = (position, weight)
    def weight_at(position):
        key = tuple(round(v, 5) for v in position)
        candidates = []
        for delta in itertools.product((-1, 0, 1), repeat=3):
            adjacent = tuple(round(key[i] + delta[i] * .00001, 5) for i in range(3))
            if adjacent in position_weights:
                point, weight = position_weights[adjacent]
                candidates.append((math.dist(point, position), weight))
        if not candidates or min(candidates)[0] > .000001:
            raise ValueError('GLB vertex does not match authored scalp within 1 micrometre')
        return min(candidates)[1]
    for primitive in meshes[0]['primitives']:
        attributes = primitive['attributes']
        uv = accessor(document, binary, attributes['TEXCOORD_0'])
        if 'COLOR_0' in attributes:
            weights = [c[0] for c in accessor(document, binary, attributes['COLOR_0'])]
        elif position_weights is not None:
            positions = accessor(document, binary, attributes['POSITION'])
            weights = [weight_at(position) for position in positions]
        else:
            raise ValueError('Authored conservative scalp vertex weights are required')
        indices = [int(x[0]) for x in accessor(document, binary, primitive['indices'])]
        for i in range(0, len(indices), 3):
            tri = indices[i:i + 3]
            value = round(255 * sum(max(0, min(1, weights[k])) for k in tri) / 3)
            counts['triangles'] += 1
            if not value:
                continue
            points = [(round(uv[k][0] * (width - 1)), round(uv[k][1] * (height - 1))) for k in tri]
            if any(x < -1 or x > width or y < -1 or y > height for x, y in points):
                raise ValueError('Scalp UV outside atlas')
            paint.polygon(points, fill=value)
            counts['weightedTriangles'] += 1
    if not counts['weightedTriangles'] or scalp.getextrema()[1] < 200:
        raise ValueError('No meaningful scalp mask')
    scalp = scalp.filter(ImageFilter.GaussianBlur(.65))
    red, green, blue = albedo.split()
    threshold = lambda image, minimum: image.point([255 if i >= minimum else 0 for i in range(256)])
    # Tint warm skin pixels; eye whites, teeth and dark iris remain their source colour.
    skin = ImageChops.multiply(threshold(ImageChops.subtract(red, green), 8),
                               threshold(ImageChops.subtract(red, blue), 15))
    skin = ImageChops.multiply(skin, threshold(red, 55))
    skin = ImageChops.multiply(skin, ImageChops.invert(scalp)).filter(ImageFilter.GaussianBlur(.6))
    args.out.parent.mkdir(parents=True, exist_ok=True)
    Image.merge('RGB', (skin, scalp, Image.new('L', albedo.size, 0))).save(args.out)
    receipt = {
        'purpose': 'R=skin tint, G=conservative scalp tint; no geometry is removed',
        'sourceGlb': str(args.glb), 'sourceGlbSha256': digest(args.glb),
        'sourceAlbedo': str(args.albedo), 'sourceAlbedoSha256': digest(args.albedo),
        'output': str(args.out), 'outputSha256': digest(args.out),
        'dimensions': albedo.size, 'lodName': args.lod_name, **counts,
        'uvConvention': 'glTF image origin/top-left; same atlas convention as source albedo',
        'authoredScalpSidecar': str(args.scalp_json) if args.scalp_json else None,
        'authoredScalpSidecarSha256': digest(args.scalp_json) if args.scalp_json else None,
        'inGameVerified': False,
    }
    args.out.with_suffix('.json').write_text(json.dumps(receipt, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps({'output': str(args.out), **counts}))


if __name__ == '__main__':
    main()
