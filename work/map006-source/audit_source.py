"""Проверка полного .bytes-экспорта; WRP повторно не декодируется, Unity не запускается."""
from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path
import shutil

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
OUT = Path(__file__).resolve().parent
DATA = ROOT / 'apps/unity/DevGame/Assets/Extensions/Zone/Blockout/Data'


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write(path: Path, value: dict) -> None:
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2, allow_nan=False) + '\n', encoding='utf-8')


def require(condition: bool, code: str) -> None:
    if not condition:
        raise ValueError(code)


def baseline() -> None:
    target = OUT / 'v01-baseline.json'
    require(not target.exists(), 'BASELINE_ALREADY_EXISTS')
    previous = OUT / 'prior-v01'
    previous.mkdir(exist_ok=False)
    for filename in ('blockout-world.json', 'geometry-validation.json'):
        shutil.copy2(DATA / filename, previous / filename)
    files = sorted(DATA.glob('*.meta')) + sorted(DATA.glob('tile_*.bytes'))
    write(target, {'scope': 'Состояние Data перед MAP-006; не Unity snapshot.',
                   'files': [{'file': path.name, 'sha256': digest(path)} for path in files]})
    print(f'V01_BASELINE_SAVED: {len(files)} файлов')


def audit() -> None:
    source = ROOT / 'work/map-inspection/wrp-heights.npy'
    heights = np.load(source, allow_pickle=False)
    require(heights.shape == (2048, 2048) and heights.dtype == np.dtype('<f4'), 'SOURCE_GRID_INVALID')
    require(bool(np.isfinite(heights).all()), 'SOURCE_NONFINITE')
    catalog_path = DATA / 'blockout-world.json'
    catalog = json.loads(catalog_path.read_text())
    require(catalog['originX'] == 13000 and catalog['originZ'] == 2500, 'ORIGIN_MISMATCH')
    require(catalog['heightResolution'] == 51 and catalog['chunkSize'] == 500, 'TILE_GRID_MISMATCH')
    require(catalog['provenance']['sourceSha256'] == digest(source), 'SOURCE_HASH_MISMATCH')
    require(catalog['version'] == 'MAP-006-v1', 'CATALOG_VERSION_MISMATCH')
    expected_ids = {f'x{x}_z{z}' for z in range(41) for x in range(41)}
    require(len(catalog['tiles']) == 1681 and {tile['id'] for tile in catalog['tiles']} == expected_ids,
            'TILE_SET_MISMATCH')
    coverage = np.zeros(heights.shape, dtype=bool)
    tiles, grids = [], {}
    mismatches = vertices = triangles = 0
    maximum = 0.0
    for tile in catalog['tiles']:
        x, z = (int(part[1:]) for part in tile['id'].split('_'))
        require(tile['sourceX'] == x * 500 and tile['sourceZ'] == z * 500, 'TILE_ORIGIN_MISMATCH')
        expected = heights[z*50:min(z*50+51, 2048), x*50:min(x*50+51, 2048)]
        rows, columns = expected.shape
        require(tile['heightColumns'] == columns and tile['heightRows'] == rows, 'TILE_DIMENSIONS_MISMATCH')
        require(tile['heightsFile'] == f"tile_{tile['id']}.bytes", 'TILE_FILE_MISMATCH')
        path = DATA / tile['heightsFile']
        require(path.stat().st_size == expected.size * 4, 'TILE_BYTE_COUNT_MISMATCH')
        values = np.fromfile(path, dtype='<f4').reshape(rows, columns)
        require(bool(np.isfinite(values).all()), 'TILE_NONFINITE')
        # Сравниваем битовые float32-представления, включая знак нуля.
        mismatches += int(np.count_nonzero(values.view('<u4') != expected.view('<u4')))
        maximum = max(maximum, float(np.abs(values.astype(np.float64)-expected).max()))
        coverage[z*50:z*50+rows, x*50:x*50+columns] = True
        vertices += int(values.size)
        triangles += 2 * (columns-1) * (rows-1)
        grids[x, z] = values
        tiles.append({'id': tile['id'], 'sha256': digest(path), 'heightColumns': columns,
                      'heightRows': rows, 'byteCount': path.stat().st_size})
    seam_count = seam_pairs = 0
    seam_maximum = 0.0
    for (x, z), values in grids.items():
        for neighbor, edge, other in [((x+1, z), values[:, -1], (slice(None), 0)),
                                      ((x, z+1), values[-1], (0, slice(None)))]:
            if neighbor in grids:
                seam_maximum = max(seam_maximum, float(np.abs(edge-grids[neighbor][other]).max()))
                seam_count += 1
                seam_pairs += len(edge)
    prior = json.loads((OUT / 'v01-baseline.json').read_text())
    changed = [entry['file'] for entry in prior['files'] if digest(DATA / entry['file']) != entry['sha256']]
    files = ['work/map-inspection/wrp-heights.npy', 'work/map-inspection/wrp_decode.py',
             'work/map-inspection/wrp-summary.json', 'work/map-inspection/wrp-parser-notes.md',
             'work/map-inspection/verification.json', 'tools/world/export_blockout.py',
             'tools/world/verify_terrain.py', 'docs/world/artifacts/v01-plan-v1.json',
             str(catalog_path.relative_to(ROOT))]
    result = {
        'status': 'passed' if (mismatches == 0 and seam_maximum == 0 and not changed
                               and bool(coverage.all()) and vertices == 4359744
                               and triangles == 8380418 and seam_count == 3280 and seam_pairs == 167040) else 'failed',
        'scope': 'Сохранённый NPY → все исходные Unity .bytes; фактический Unity mesh/collider проверяет QA.',
        'sourceSha256': digest(source), 'sourceShape': list(heights.shape), 'sourceDtype': heights.dtype.str,
        'sourceSampleCount': int(heights.size), 'sourceSpacingMetres': 10,
        'sourceLastSampleXZMetres': [20470, 20470], 'sourceNominalExtentMetres': [20480, 20480],
        'sourceHeightRangeMetres': [float(heights.min()), float(heights.max())],
        'sourceSamplePayloadSha256': hashlib.sha256(heights.tobytes(order='C')).hexdigest(),
        'tileCount': len(tiles), 'vertexCount': vertices, 'triangleCount': triangles,
        'uniqueSourceVertexCount': int(coverage.sum()), 'sourceUncoveredVertexCount': int((~coverage).sum()),
        'sourceCoverageComplete': bool(coverage.all()), 'heightBitMismatchCount': mismatches,
        'maxHeightErrorMetres': maximum, 'seamCount': seam_count,
        'seamVertexPairCount': seam_pairs, 'maxSeamGapMetres': seam_maximum,
        'actualSourceBoundsXZMetres': [0, 20470, 0, 20470],
        'actualUnityBoundsXZMetres': [-13000, 7470, -2500, 17970],
        'surfaceAreaSquareKilometres': 20.47 ** 2,
        'priorDataFileCount': len(prior['files']), 'priorDataChangedFiles': changed,
        'rightsStatus': catalog['provenance']['rightsStatus'],
        'inputFiles': [{'file': filename, 'sha256': digest(ROOT / filename)} for filename in files],
        'tiles': tiles,
    }
    write(OUT / 'source-audit.json', result)
    print(json.dumps({key: value for key, value in result.items() if key not in ('tiles', 'inputFiles')},
                     ensure_ascii=False, indent=2))
    if result['status'] != 'passed':
        raise SystemExit(1)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--baseline', action='store_true')
    args = parser.parse_args()
    baseline() if args.baseline else audit()
