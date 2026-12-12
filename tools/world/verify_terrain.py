"""Независимая сверка Unity-снимка V0.1/полной карты с исходными высотами."""
from __future__ import annotations

import argparse
import hashlib
import io
import json
from pathlib import Path
from typing import Any

import numpy as np

ROOT = Path(__file__).resolve().parents[2]
ORIGIN_X = 13000
ORIGIN_Z = 2500
SPACING = 10
TILE_SIZE = 500
RESOLUTION = 51
VERTICES_PER_TILE = RESOLUTION * RESOLUTION
TOLERANCE_METRES = 0.001
EXPECTED_TILES = {f'x{x}_z{z}': (x * TILE_SIZE, z * TILE_SIZE)
                  for z in range(10) for x in range(21, 31)}


def _expected_tiles(extent: str) -> dict[str, tuple[int, int, int, int]]:
    """Размеры задаёт контракт источника, а не потенциально ошибочный снимок."""
    _require(extent in ('v01', 'full'), 'EXTENT_INVALID', 'требуется v01 либо full')
    if extent == 'v01':
        return {identifier: (x, z, RESOLUTION, RESOLUTION)
                for identifier, (x, z) in EXPECTED_TILES.items()}
    return {f'x{x}_z{z}': (x * TILE_SIZE, z * TILE_SIZE,
                          48 if x == 40 else RESOLUTION, 48 if z == 40 else RESOLUTION)
            for z in range(41) for x in range(41)}


class TerrainInputError(ValueError):
    """Неполный либо недопустимый снимок не даёт положительного заключения."""

    def __init__(self, code: str, message: str) -> None:
        super().__init__(f'{code}: {message}')
        self.code = code


def _require(condition: bool, code: str, message: str) -> None:
    if not condition:
        raise TerrainInputError(code, message)


def _read(path: Path, code: str) -> bytes:
    try:
        return path.read_bytes()
    except OSError as error:
        raise TerrainInputError(code, str(path)) from error


def _sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def _load_source(source: Path) -> tuple[np.ndarray, str]:
    data = _read(source, 'SOURCE_MISSING')
    try:
        heights = np.load(io.BytesIO(data), allow_pickle=False)
    except (ValueError, OSError, EOFError) as error:
        raise TerrainInputError('SOURCE_MALFORMED', 'требуется NPY без pickle') from error
    _require(isinstance(heights, np.ndarray), 'SOURCE_MALFORMED', 'требуется массив NPY')
    _require(heights.shape == (2048, 2048) and heights.dtype == np.dtype('<f4'),
             'SOURCE_GRID_INVALID', 'ожидается исходная сетка 2048×2048 little-endian float32')
    _require(bool(np.isfinite(heights).all()), 'SOURCE_NONFINITE', 'источник содержит NaN/Infinity')
    return heights, _sha256(data)


def _reject_constant(value: str) -> None:
    raise ValueError(value)


def _manifest(path: Path, expected: dict[str, tuple[int, int, int, int]]) -> tuple[list[dict[str, Any]], str]:
    data = _read(path, 'MANIFEST_MISSING')
    try:
        value = json.loads(data, parse_constant=_reject_constant)
    except (ValueError, UnicodeDecodeError) as error:
        raise TerrainInputError('MANIFEST_MALFORMED', 'требуется конечный JSON') from error
    _require(isinstance(value, dict) and isinstance(value.get('tiles'), list),
             'MANIFEST_MALFORMED', 'требуется объект с массивом tiles')
    tiles = value['tiles']
    _require(all(isinstance(tile, dict) for tile in tiles),
             'MANIFEST_MALFORMED', 'каждый tile должен быть объектом')
    identifiers = [tile.get('id') for tile in tiles]
    _require(all(isinstance(identifier, str) for identifier in identifiers),
             'TILE_ID_INVALID', 'каждый tile должен иметь строковый id')
    _require(len(set(identifiers)) == len(identifiers), 'TILE_DUPLICATE', 'повтор tile id')
    _require(set(identifiers) == set(expected), 'TILE_SET_MISMATCH',
             f'ожидается согласованный набор {len(expected)} tiles')
    for tile in tiles:
        _, _, columns, rows = expected[tile['id']]
        for field, required in [('heightColumns', columns), ('heightRows', rows)]:
            if field in tile:
                value = tile[field]
                _require(type(value) is int and (value == required or value == 0 and required == RESOLUTION),
                         'TILE_DIMENSIONS_INVALID', f"{tile['id']}: недопустимый {field}")
    return tiles, _sha256(data)


def _vertices(tile: dict[str, Any], directory: Path, vertex_count: int) -> tuple[np.ndarray, str]:
    identifier = tile['id']
    count = tile.get('vertexCount')
    _require(type(count) is int and count == vertex_count, 'VERTEX_COUNT_INVALID',
             f'{identifier}: требуется {vertex_count} вершин')
    _require(isinstance(tile.get('meshAssetPath'), str) and bool(tile['meshAssetPath'].strip()),
             'MESH_PATH_INVALID', f'{identifier}: отсутствует meshAssetPath')
    filename = tile.get('vertexFile')
    _require(isinstance(filename, str) and bool(filename), 'VERTEX_PATH_INVALID', identifier)
    relative = Path(filename)
    path = (directory / relative).resolve()
    _require(not relative.is_absolute() and path.is_relative_to(directory.resolve()),
             'VERTEX_PATH_INVALID', f'{identifier}: vertexFile должен находиться внутри снимка')
    data = _read(path, 'VERTEX_FILE_MISSING')
    _require(len(data) == vertex_count * 3 * 4, 'VERTEX_FILE_SIZE', identifier)
    vertices = np.frombuffer(data, dtype='<f4').reshape(vertex_count, 3).astype(np.float64)
    _require(bool(np.isfinite(vertices).all()), 'VERTEX_NONFINITE', identifier)
    return vertices, _sha256(data)


def verify_snapshot(source: Path, manifest: Path, extent: str = 'v01') -> dict[str, Any]:
    """Проверить все вершины и парные границы без импорта exporter/Unity-кода.

    Порядок вершин mesh не является контрактом. Координаты определяют ячейку,
    а id участка — допустимую область; дубли/пропуски не заменяют покрытие.
    """
    expected = _expected_tiles(extent)
    heights, source_hash = _load_source(source)
    tiles, manifest_hash = _manifest(manifest, expected)
    expected_vertices = sum(columns * rows for _, _, columns, rows in expected.values())
    expected_unique = 2048 * 2048 if extent == 'full' else 501 * 501
    expected_seams, expected_pairs = (3280, 167040) if extent == 'full' else (180, 9180)
    report: dict[str, Any] = {
        'status': 'passed', 'contract': 'MAP-006' if extent == 'full' else 'MAP-005', 'extent': extent,
        'sourceFile': str(source), 'sourceSha256': source_hash,
        'manifestFile': str(manifest), 'manifestSha256': manifest_hash,
        'toleranceMetres': TOLERANCE_METRES,
        'tileCount': len(tiles), 'vertexCount': 0, 'heightComparedVertexCount': 0,
        'coordinateMismatchVertexCount': 0, 'heightMismatchVertexCount': 0,
        'latticeInvalidTileCount': 0, 'maxCoordinateErrorMetres': 0.0,
        'maxHeightErrorMetres': 0.0, 'seamCount': 0, 'seamVertexPairCount': 0,
        'seamMismatchVertexPairCount': 0, 'maxSeamGapMetres': 0.0,
        'expectedVertexCount': expected_vertices, 'expectedUniqueSourceVertexCount': expected_unique,
        'sourceVertexCount': int(heights.size), 'uniqueSourceVertexCount': 0,
        'expectedSeamCount': expected_seams, 'expectedSeamVertexPairCount': expected_pairs,
        'failureCodes': [], 'examples': [], 'tiles': [],
        'limitations': ['Проверяются вершины снимка; происхождение снимка, индексы треугольников, '
                        'collider и игровой запуск подтверждает отдельная Unity QA-проверка.'],
    }
    coverage = np.zeros(heights.shape, dtype=bool)
    borders: dict[tuple[int, int], dict[str, np.ndarray]] = {}
    for tile in tiles:
        identifier = tile['id']
        start_x, start_z, columns_count, rows_count = expected[identifier]
        vertex_count = columns_count * rows_count
        vertices, vertex_hash = _vertices(tile, manifest.parent, vertex_count)
        grid_coordinates = (vertices[:, [0, 2]] + [ORIGIN_X - start_x, ORIGIN_Z - start_z]) / SPACING
        # До целочисленного преобразования ограничиваем произвольно большие конечные входы.
        bounded = np.clip(grid_coordinates, -1, [columns_count, rows_count])
        nearest = np.rint(bounded).astype(np.int64)
        expected_xz = nearest * SPACING + [start_x - ORIGIN_X, start_z - ORIGIN_Z]
        coordinate_error = np.max(np.abs(vertices[:, [0, 2]] - expected_xz), axis=1)
        in_bounds = ((nearest >= 0) & (nearest < [columns_count, rows_count])).all(axis=1)
        coordinate_bad = (coordinate_error > TOLERANCE_METRES) | ~in_bounds
        valid = ~coordinate_bad
        cell_ids = nearest[:, 1] * columns_count + nearest[:, 0]
        complete = bool(valid.all() and len(np.unique(cell_ids)) == vertex_count)
        report['vertexCount'] += len(vertices)
        report['coordinateMismatchVertexCount'] += int(coordinate_bad.sum())
        report['latticeInvalidTileCount'] += int(not complete)
        report['maxCoordinateErrorMetres'] = max(report['maxCoordinateErrorMetres'], float(coordinate_error.max()))
        valid_vertices = vertices[valid]
        columns = start_x // SPACING + nearest[valid, 0]
        rows = start_z // SPACING + nearest[valid, 1]
        coverage[rows, columns] = True
        expected_y = heights[rows, columns].astype(np.float64)
        height_error = np.abs(valid_vertices[:, 1] - expected_y)
        height_bad = height_error > TOLERANCE_METRES
        report['heightComparedVertexCount'] += len(height_error)
        report['heightMismatchVertexCount'] += int(height_bad.sum())
        if len(height_error):
            report['maxHeightErrorMetres'] = max(report['maxHeightErrorMetres'], float(height_error.max()))
        if (coordinate_bad.any() or height_bad.any() or not complete) and len(report['examples']) < 5:
            example: dict[str, Any] = {'tile': identifier, 'latticeComplete': complete}
            if coordinate_bad.any():
                index = int(np.flatnonzero(coordinate_bad)[0])
                example.update(vertexIndex=index, actual=vertices[index].tolist(),
                               expectedXZ=expected_xz[index].tolist())
            elif height_bad.any():
                index = int(np.flatnonzero(height_bad)[0])
                example.update(actual=valid_vertices[index].tolist(), expectedY=float(expected_y[index]),
                               sourceRow=int(rows[index]), sourceColumn=int(columns[index]))
            report['examples'].append(example)
        if complete:
            ordered = np.empty_like(vertices)
            ordered[cell_ids] = vertices
            grid = ordered.reshape(rows_count, columns_count, 3)
            # Для стыков достаточно четырёх краёв; всю геометрию в памяти не накапливаем.
            borders[start_x, start_z] = {'west': grid[:, 0].copy(), 'east': grid[:, -1].copy(),
                                         'south': grid[0].copy(), 'north': grid[-1].copy()}
        report['tiles'].append({'id': identifier, 'meshAssetPath': tile['meshAssetPath'],
                                'vertexFile': tile['vertexFile'], 'vertexSha256': vertex_hash,
                                'heightColumns': columns_count, 'heightRows': rows_count,
                                'vertexCount': len(vertices), 'latticeComplete': complete})
    for (x, z), edges in borders.items():
        for neighbor, edge, other_edge in [((x + TILE_SIZE, z), edges['east'], 'west'),
                                           ((x, z + TILE_SIZE), edges['north'], 'south')]:
            if neighbor not in borders:
                continue
            gaps = np.linalg.norm(edge - borders[neighbor][other_edge], axis=1)
            report['seamCount'] += 1
            report['seamVertexPairCount'] += len(gaps)
            report['seamMismatchVertexPairCount'] += int((gaps > TOLERANCE_METRES).sum())
            report['maxSeamGapMetres'] = max(report['maxSeamGapMetres'], float(gaps.max()))
    for count, code in [('coordinateMismatchVertexCount', 'COORDINATE_MISMATCH'),
                        ('heightMismatchVertexCount', 'HEIGHT_MISMATCH'),
                        ('latticeInvalidTileCount', 'LATTICE_COVERAGE'),
                        ('seamMismatchVertexPairCount', 'SEAM_MISMATCH')]:
        if report[count]:
            report['failureCodes'].append(code)
    report['uniqueSourceVertexCount'] = int(coverage.sum())
    report['expectedUncoveredSourceVertexCount'] = expected_unique - int(coverage.sum())
    report['sourceUncoveredVertexCount'] = int(heights.size - coverage.sum())
    report['sourceCoverageComplete'] = bool(coverage.all())
    if (report['seamCount'] != expected_seams or report['seamVertexPairCount'] != expected_pairs
            or report['heightComparedVertexCount'] != expected_vertices
            or report['uniqueSourceVertexCount'] != expected_unique):
        report['failureCodes'].append('COVERAGE_INCOMPLETE')
    if report['failureCodes']:
        report['status'] = 'failed'
    return report


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=ROOT / 'work/map-inspection/wrp-heights.npy')
    parser.add_argument('--manifest', type=Path, default=ROOT / 'work/qa-map005/unity-terrain-manifest.json')
    parser.add_argument('--output', type=Path, help='Сохранить JSON-отчёт, включая отказ')
    parser.add_argument('--extent', choices=('v01', 'full'), default='v01')
    args = parser.parse_args(argv)
    try:
        report = verify_snapshot(args.source, args.manifest, args.extent)
    except TerrainInputError as error:
        report = {'status': 'failed', 'failureCodes': [error.code], 'message': str(error)}
    rendered = json.dumps(report, ensure_ascii=False, indent=2, allow_nan=False) + '\n'
    if args.output:
        args.output.write_text(rendered, encoding='utf-8')
    print(rendered, end='')
    return 0 if report['status'] == 'passed' else 1


if __name__ == '__main__':
    raise SystemExit(main())
