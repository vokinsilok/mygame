"""Аудит сохранённого NPY и сырых tiles; WRP повторно не декодируется."""
from __future__ import annotations

import hashlib
import json
from pathlib import Path

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
OUT = Path(__file__).resolve().parent
DATA = ROOT / 'apps/unity/DevGame/Assets/Extensions/Zone/Blockout/Data'


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main() -> None:
    source = ROOT / 'work/map-inspection/wrp-heights.npy'
    heights = np.load(source, allow_pickle=False)
    assert heights.shape == (2048, 2048) and heights.dtype == np.dtype('<f4')
    assert np.isfinite(heights).all()
    catalog_path = DATA / 'blockout-world.json'
    catalog = json.loads(catalog_path.read_text())
    assert catalog['originX'] == 13000 and catalog['originZ'] == 2500
    assert catalog['heightResolution'] == 51 and catalog['chunkSize'] == 500
    assert catalog['provenance']['sourceSha256'] == digest(source)
    expected_ids = {f'x{x}_z{z}' for z in range(10) for x in range(21, 31)}
    assert len(catalog['tiles']) == 100
    assert {tile['id'] for tile in catalog['tiles']} == expected_ids
    tiles = []
    grids = {}
    maximum = 0.0
    mismatches = 0
    vertices = 0
    for tile in catalog['tiles']:
        x_index, z_index = (int(part[1:]) for part in tile['id'].split('_'))
        assert tile['sourceX'] == x_index * 500 and tile['sourceZ'] == z_index * 500
        path = DATA / tile['heightsFile']
        assert path.stat().st_size == 51 * 51 * 4
        values = np.fromfile(path, dtype='<f4').reshape(51, 51)
        assert np.isfinite(values).all()
        expected = heights[z_index * 50:z_index * 50 + 51, x_index * 50:x_index * 50 + 51]
        error = np.abs(values.astype(np.float64) - expected.astype(np.float64))
        maximum = max(maximum, float(error.max()))
        mismatches += int(np.count_nonzero(error))
        vertices += values.size
        grids[x_index, z_index] = values
        tiles.append({'id': tile['id'], 'file': str(path.relative_to(ROOT)),
                      'sha256': digest(path), 'heightRangeMetres': [float(values.min()), float(values.max())]})
    seam_maximum = 0.0
    seam_pairs = 0
    for (x, z), values in grids.items():
        for neighbor, edge, other in [((x + 1, z), values[:, -1], (slice(None), 0)),
                                      ((x, z + 1), values[-1, :], (0, slice(None)))]:
            if neighbor in grids:
                seam_maximum = max(seam_maximum, float(np.abs(edge - grids[neighbor][other]).max()))
                seam_pairs += 1
    area = heights[0:501, 1050:1551]
    files = ['work/map-inspection/wrp-heights.npy', 'work/map-inspection/wrp_decode.py',
             'work/map-inspection/wrp-summary.json', 'work/map-inspection/wrp-parser-notes.md',
             'work/map-inspection/verification.json', 'tools/world/export_blockout.py',
             'docs/world/artifacts/v01-plan-v1.json', str(catalog_path.relative_to(ROOT))]
    result = {
        'status': 'passed' if mismatches == 0 and seam_maximum == 0 else 'failed',
        'scope': 'Сохранённый NPY → исходные Unity .bytes. Фактические Unity mesh/collider здесь не проверяются.',
        'sourceShape': list(heights.shape), 'sourceDtype': heights.dtype.str,
        'sourceSampleCount': int(heights.size), 'sourceSpacingMetres': 10,
        'sourceLastSampleXZMetres': [20470, 20470],
        'sourceNominalExtentMetres': [20480, 20480], 'sourceNominalAreaSquareKilometres': 419.4304,
        'sourceHeightRangeMetres': [float(heights.min()), float(heights.max())],
        'sourceOriginConvention': 'row=Z,column=X; Y — абсолютные метры без нормализации',
        'sourceSamplePayloadSha256': hashlib.sha256(heights.tobytes(order='C')).hexdigest(),
        'tileCount': len(tiles), 'tileVertexCountIncludingSeams': vertices,
        'tileSampleCountWithoutSeamDuplicates': int(area.size),
        'tileBoundsSourceXZMetres': [10500, 15500, 0, 5000],
        'tileBoundsLocalXZMetres': [-2500, 2500, -2500, 2500],
        'tileExtentMetres': [5000, 5000], 'tileAreaSquareKilometres': 25,
        'nominalSourceAreaCoveragePercent': 25 / 419.4304 * 100,
        'tileHeightRangeMetres': [float(area.min()), float(area.max())],
        'heightMismatchCount': mismatches, 'maxHeightErrorMetres': maximum,
        'seamCount': seam_pairs, 'maxSeamGapMetres': seam_maximum,
        'controlPoints': [{'sourceX': column * 10, 'sourceZ': row * 10, 'height': float(heights[row, column])}
                          for row, column in [(0, 1050), (0, 1550), (500, 1050), (500, 1550), (112, 1378), (250, 1300)]],
        'inputFiles': [{'file': filename, 'sha256': digest(ROOT / filename)} for filename in files],
        'tiles': tiles,
    }
    target = OUT / 'source-audit.json'
    target.write_text(json.dumps(result, ensure_ascii=False, indent=2, allow_nan=False) + '\n')
    print(json.dumps({key: value for key, value in result.items() if key not in ('tiles', 'inputFiles')}, ensure_ascii=False, indent=2))
    if result['status'] != 'passed':
        raise SystemExit(1)


if __name__ == '__main__':
    main()
