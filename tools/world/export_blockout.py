"""Воспроизводимый исследовательский экспорт V0.1/полной карты; не проверка Unity-физики."""
from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
PLAN_HASH = 'f07d1471240895b8879deef75b53928d6cda256fca4ddc6a51bf0ed5c4f37cd0'
CHUNK_SIZE = 500
RESOLUTION = 51
SPACING = 10


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def validate_heights(heights: np.ndarray) -> None:
    if heights.ndim != 2 or min(heights.shape) < 2 or heights.dtype.kind != 'f':
        raise ValueError('HEIGHT_GRID_INVALID: требуется двумерная float-сетка')
    if not np.isfinite(heights).all():
        raise ValueError('HEIGHT_GRID_NONFINITE: высоты должны быть конечными')


def sample_height(heights: np.ndarray, x: float, z: float) -> float:
    """Строки источника растут по Z, столбцы по X; исходный шаг — 10 м."""
    if not math.isfinite(x) or not math.isfinite(z):
        raise ValueError('COORDINATE_NONFINITE')
    u, v = x / 10, z / 10
    rows, columns = heights.shape
    if not (0 <= u <= columns - 1 and 0 <= v <= rows - 1):
        raise ValueError('COORDINATE_OUTSIDE_SOURCE')
    ix, iz = min(int(u), columns - 2), min(int(v), rows - 2)
    fx, fz = u - ix, v - iz
    return float((1-fz)*((1-fx)*heights[iz, ix]+fx*heights[iz, ix+1])
                 + fz*((1-fx)*heights[iz+1, ix]+fx*heights[iz+1, ix+1]))


def tile_heights(heights: np.ndarray, x: int, z: int, *, allow_partial: bool = False) -> np.ndarray:
    """Копировать исходные отсчёты без интерполяции и растяжения внешних tiles."""
    if x < 0 or z < 0 or x % SPACING or z % SPACING:
        raise ValueError('TILE_ORIGIN_INVALID: начало должно лежать на исходной сетке')
    column, row = x // SPACING, z // SPACING
    data = heights[row:row + RESOLUTION, column:column + RESOLUTION]
    if min(data.shape) < 2 or (not allow_partial and data.shape != (RESOLUTION, RESOLUTION)):
        raise ValueError('TILE_OUTSIDE_SOURCE: недостаточно исходных отсчётов')
    return np.array(data, dtype='<f4', order='C')


def dense_path(path: list[list[float]], spacing: float = 5) -> list[tuple[float, float]]:
    if len(path) < 2 or not math.isfinite(spacing) or spacing <= 0:
        raise ValueError('ROUTE_INVALID')
    vertices = np.asarray(path, dtype=float)
    if vertices.shape != (len(path), 2) or not np.isfinite(vertices).all():
        raise ValueError('ROUTE_COORDINATES_INVALID')
    result = [tuple(vertices[0])]
    for start, end in zip(vertices, vertices[1:]):
        distance = float(np.linalg.norm(end-start))
        if distance == 0:
            continue
        count = math.ceil(distance / spacing)
        result.extend(tuple(start + (end-start)*(i/count)) for i in range(1, count+1))
    if len(result) < 2:
        raise ValueError('ROUTE_ZERO_LENGTH')
    return result


def point(heights: np.ndarray, x: float, z: float, offset: float = 0) -> dict:
    return {'x': float(x), 'y': sample_height(heights, x, z)+offset, 'z': float(z)}


def write_json(path: Path, value: dict) -> None:
    temporary = path.with_name('.' + path.name + '.tmp')
    temporary.write_text(json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False)+'\n', encoding='utf-8')
    temporary.replace(path)


def ensure_meta(path: Path) -> None:
    meta = Path(str(path)+'.meta')
    if meta.exists():
        return
    guid = hashlib.sha256(('MAP-004/'+path.name).encode()).hexdigest()[:32]
    meta.write_text(f'fileFormatVersion: 2\nguid: {guid}\nTextScriptImporter:\n  externalObjects: {{}}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')


def export(source: Path, plan_path: Path, output: Path, extent: str = 'v01') -> dict:
    if extent not in ('v01', 'full'):
        raise ValueError('EXTENT_INVALID: требуется v01 либо full')
    if digest(plan_path) != PLAN_HASH:
        raise ValueError('PLAN_SNAPSHOT_CHANGED: требуется согласованный снимок MAP-003-v1')
    heights = np.load(source, allow_pickle=False)
    validate_heights(heights)
    if heights.shape != (2048, 2048):
        raise ValueError('SOURCE_SHAPE_INVALID: ожидается исходная сетка 2048×2048')
    plan = json.loads(plan_path.read_text(encoding='utf-8'))
    world = {'version': 'MAP-006-v1' if extent == 'full' else 'MAP-004-v1',
             'originX': 13000, 'originZ': 2500,
             'chunkSize': CHUNK_SIZE, 'heightResolution': RESOLUTION,
             'tiles': [], 'routes': [], 'zones': [], 'boundary': [],
             'spawn': point(heights, 13780, 1120, 2)}
    output.mkdir(parents=True, exist_ok=True)
    report = {'scope': 'Только геометрический анализ; Unity коллизии, мосты, физика и проходимость не проверены.',
              'extent': extent, 'routes': [], 'sharedBorderMaxGapMetres': 0.0,
              'tileCount': 0, 'vertexCount': 0, 'triangleCount': 0,
              'seamCount': 0, 'seamVertexPairCount': 0, 'tiles': []}
    tiles = {}
    coverage = np.zeros(heights.shape, dtype=bool)
    xs = range(0, (heights.shape[1]-1)*SPACING, CHUNK_SIZE) if extent == 'full' else range(10500, 15500, CHUNK_SIZE)
    zs = range(0, (heights.shape[0]-1)*SPACING, CHUNK_SIZE) if extent == 'full' else range(0, 5000, CHUNK_SIZE)
    for z in zs:
        for x in xs:
            tile_id = f'x{x//500}_z{z//500}'
            filename = f'tile_{tile_id}.bytes'
            data = tile_heights(heights, x, z, allow_partial=extent == 'full')
            tiles[x, z] = data
            data.tofile(output/filename)
            ensure_meta(output/filename)
            tile = {'id': tile_id, 'sourceX': x, 'sourceZ': z, 'heightsFile': filename}
            rows, columns = data.shape
            if extent == 'full':
                tile.update(heightColumns=columns, heightRows=rows)
            world['tiles'].append(tile)
            coverage[z//SPACING:z//SPACING+rows, x//SPACING:x//SPACING+columns] = True
            report['vertexCount'] += data.size
            report['triangleCount'] += 2 * (rows-1) * (columns-1)
            report['tiles'].append(dict(tile, sha256=digest(output/filename),
                                        heightColumns=columns, heightRows=rows,
                                        byteCount=int(data.nbytes)))
    for (x,z), data in tiles.items():
        for neighbor, edge, other in [((x+500,z),data[:,-1],(slice(None),0)),
                                       ((x,z+500),data[-1,:],(0,slice(None)))]:
            if neighbor in tiles:
                gap = float(np.max(np.abs(edge-tiles[neighbor][other])))
                report['sharedBorderMaxGapMetres'] = max(report['sharedBorderMaxGapMetres'],gap)
                report['seamCount'] += 1
                report['seamVertexPairCount'] += len(edge)
    report['tileCount'] = len(tiles)
    report['uniqueSourceVertexCount'] = int(coverage.sum())
    report['sourceVertexCount'] = int(heights.size)
    report['sourceUncoveredVertexCount'] = int(heights.size - coverage.sum())
    report['sourceCoverageComplete'] = bool(coverage.all())
    for route in plan['routes']:
        vertices = dense_path(route['path'])
        points = [point(heights,x,z,.12) for x,z in vertices]
        world['routes'].append({'id':route['id'],'width':2.5 if route['id']=='R3' else 8,'points':points})
        horizontal = np.linalg.norm(np.diff(np.asarray(vertices),axis=0),axis=1)
        rise = np.diff([p['y'] for p in points])
        report['routes'].append({'id':route['id'],'horizontalLengthMetres':float(horizontal.sum()),
            'surfaceLengthMetres':float(np.hypot(horizontal,rise).sum()),
            'maxSampleSpacingMetres':float(horizontal.max()),
            'maxSampleHeightDeltaMetres':float(np.abs(rise).max()),
            'maxSlopeDegrees':float(np.degrees(np.arctan2(np.abs(rise),horizontal)).max()),
            'sourceMaxSegmentMetres':max(math.dist(a,b) for a,b in zip(route['path'],route['path'][1:])),
            'sourceStatus':route['status']})
    for zone in plan['proposed_zones']:
        world['zones'].append({'id':zone['id'],'kind':zone['kind'],
            'center':point(heights,*zone['center']),'radiusX':zone['radius'][0],'radiusZ':zone['radius'][1]})
    world['boundary'] = [point(heights,x,z) for x,z in plan['polygon']]
    world['provenance'] = {'sourceFile':str(source.resolve().relative_to(ROOT) if source.resolve().is_relative_to(ROOT) else source.resolve()),
        'sourceSha256':digest(source),
        'planFile':str(plan_path.resolve().relative_to(ROOT) if plan_path.resolve().is_relative_to(ROOT) else plan_path.resolve()),
        'planSha256':digest(plan_path),
        'sourceSpacingMetres':10,'sourceOrientation':'row=Z,column=X',
        'rightsStatus':'Исследовательский blockout; права на production-переиспользование карты требуют подтверждения.'}
    if extent == 'full':
        world['extent'] = {'id': 'full', 'nominalWorldSizeMetres': 20480,
                           'sourceMaxX': 20470, 'sourceMaxZ': 20470,
                           'sourceColumns': 2048, 'sourceRows': 2048}
    report['provenance'] = dict(world['provenance'])
    for name in ['blockout-world.json','geometry-validation.json']:
        ensure_meta(output/name)
    # Каталог публикуется последним: Unity не должен увидеть ссылки на ещё не записанные tiles.
    write_json(output/'geometry-validation.json',report)
    write_json(output/'blockout-world.json',world)
    return report


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source',type=Path,default=ROOT/'work/map-inspection/wrp-heights.npy')
    parser.add_argument('--plan',type=Path,default=ROOT/'docs/world/artifacts/v01-plan-v1.json')
    parser.add_argument('--output',type=Path,default=ROOT/'apps/unity/DevGame/Assets/Extensions/Zone/Blockout/Data')
    parser.add_argument('--extent', choices=('v01', 'full'), default='v01')
    args = parser.parse_args()
    print(json.dumps(export(args.source,args.plan,args.output,args.extent),ensure_ascii=False,indent=2))


if __name__ == '__main__':
    main()
