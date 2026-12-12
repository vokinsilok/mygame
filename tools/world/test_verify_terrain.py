"""Файловые регрессии сверки MAP-005 с независимой асимметричной поверхностью."""
from __future__ import annotations

import contextlib
import io
import json
from pathlib import Path
import shutil
import tempfile
import unittest

import numpy as np

from verify_terrain import TerrainInputError, main, verify_snapshot


class TerrainVerificationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.fixture_directory = tempfile.TemporaryDirectory()
        cls.fixture = Path(cls.fixture_directory.name)
        cls.source = cls.fixture / 'source.npy'
        rows, columns = np.indices((2048, 2048))
        # Двоичные дроби дают известные точные высоты, оси и знаки различимы.
        heights = rows / 8 + columns / 32 + ((rows * 7 + columns * 3) % 13) / 16 - 100
        np.save(cls.source, heights.astype('<f4'))
        (cls.fixture / 'vertices').mkdir()
        cls.tiles = []
        for z in range(10):
            for x in range(21, 31):
                points = []
                for dz in range(51):
                    for dx in range(51):
                        row, column = z * 50 + dz, x * 50 + dx
                        height = row / 8 + column / 32 + ((row * 7 + column * 3) % 13) / 16 - 100
                        points.append([x * 500 + dx * 10 - 13000, height,
                                       z * 500 + dz * 10 - 2500])
                identifier = f'x{x}_z{z}'
                filename = f'vertices/{identifier}.bin'
                np.asarray(points, dtype='<f4').tofile(cls.fixture / filename)
                cls.tiles.append({'id': identifier, 'meshAssetPath': f'Assets/{identifier}.asset',
                                  'vertexFile': filename, 'vertexCount': 2601})

    @classmethod
    def tearDownClass(cls) -> None:
        cls.fixture_directory.cleanup()

    def setUp(self) -> None:
        self.test_directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.test_directory.cleanup)
        self.directory = Path(self.test_directory.name)
        shutil.copytree(self.fixture / 'vertices', self.directory / 'vertices')
        self.manifest = self.directory / 'manifest.json'
        self.value = {'tiles': [dict(tile) for tile in self.tiles]}
        self.write_manifest()

    def write_manifest(self) -> None:
        self.manifest.write_text(json.dumps(self.value), encoding='utf-8')

    def read_tile(self, identifier: str = 'x21_z0') -> np.ndarray:
        return np.fromfile(self.directory / f'vertices/{identifier}.bin', dtype='<f4').reshape(-1, 3)

    def write_tile(self, points: np.ndarray, identifier: str = 'x21_z0') -> None:
        points.astype('<f4').tofile(self.directory / f'vertices/{identifier}.bin')

    def verify(self) -> dict:
        return verify_snapshot(self.source, self.manifest)

    def assert_input_error(self, code: str, source: Path | None = None) -> None:
        with self.assertRaises(TerrainInputError) as raised:
            verify_snapshot(source or self.source, self.manifest)
        self.assertEqual(raised.exception.code, code)

    def test_all_vertices_and_seams_match_known_asymmetric_surface(self) -> None:
        report = self.verify()
        self.assertEqual(report['status'], 'passed')
        self.assertEqual(report['vertexCount'], 260100)
        self.assertEqual(report['heightComparedVertexCount'], 260100)
        self.assertEqual(report['seamCount'], 180)
        self.assertEqual(report['seamVertexPairCount'], 9180)
        self.assertEqual(report['maxHeightErrorMetres'], 0)
        self.assertEqual(report['maxCoordinateErrorMetres'], 0)
        self.assertEqual(report['maxSeamGapMetres'], 0)
        self.assertEqual(report['failureCodes'], [])

    def test_arbitrary_mesh_vertex_order_keeps_same_geometry(self) -> None:
        self.write_tile(self.read_tile()[::-1])
        self.assertEqual(self.verify()['status'], 'passed')

    def test_single_interior_height_change_is_measured_without_rounding(self) -> None:
        points = self.read_tile()
        points[26 * 51 + 25, 1] += 1.25
        self.write_tile(points)
        report = self.verify()
        self.assertEqual(report['failureCodes'], ['HEIGHT_MISMATCH'])
        self.assertEqual(report['heightMismatchVertexCount'], 1)
        self.assertEqual(report['maxHeightErrorMetres'], 1.25)

    def test_mirror_transpose_scale_and_shift_are_rejected(self) -> None:
        original = self.read_tile()
        changed = []
        flip_x = original.reshape(51, 51, 3).copy()
        flip_x[:, :, 1] = flip_x[:, ::-1, 1]
        changed.append(('mirror_x', flip_x.reshape(-1, 3), 'HEIGHT_MISMATCH'))
        flip_z = original.reshape(51, 51, 3).copy()
        flip_z[:, :, 1] = flip_z[::-1, :, 1]
        changed.append(('mirror_z', flip_z.reshape(-1, 3), 'HEIGHT_MISMATCH'))
        transpose = original.reshape(51, 51, 3).copy()
        transpose[:, :, 1] = transpose[:, :, 1].T.copy()
        changed.append(('transpose', transpose.reshape(-1, 3), 'HEIGHT_MISMATCH'))
        for name, axis, factor, offset, code in [('vertical_scale', 1, 2, 0, 'HEIGHT_MISMATCH'),
                                               ('horizontal_scale', 0, 2, 0, 'COORDINATE_MISMATCH'),
                                               ('shift_x', 0, 1, 10, 'COORDINATE_MISMATCH'),
                                               ('shift_z', 2, 1, 1, 'COORDINATE_MISMATCH'),
                                               ('shift_y', 1, 1, 0.25, 'HEIGHT_MISMATCH')]:
            points = original.copy()
            points[:, axis] = points[:, axis] * factor + offset
            changed.append((name, points, code))
        for name, points, expected_code in changed:
            with self.subTest(name=name):
                self.write_tile(points)
                self.assertIn(expected_code, self.verify()['failureCodes'])

    def test_duplicate_vertex_cannot_replace_missing_lattice_point(self) -> None:
        points = self.read_tile()
        points[1] = points[0]
        self.write_tile(points)
        report = self.verify()
        self.assertIn('LATTICE_COVERAGE', report['failureCodes'])
        self.assertIn('COVERAGE_INCOMPLETE', report['failureCodes'])

    def test_seam_mismatch_is_checked_even_with_each_height_within_tolerance(self) -> None:
        left, right = self.read_tile(), self.read_tile('x22_z0')
        left[25 * 51 + 50, 1] += 0.00075
        right[25 * 51, 1] -= 0.00075
        self.write_tile(left)
        self.write_tile(right, 'x22_z0')
        report = self.verify()
        self.assertEqual(report['heightMismatchVertexCount'], 0)
        self.assertEqual(report['seamMismatchVertexPairCount'], 1)
        self.assertGreater(report['maxSeamGapMetres'], 0.001)
        self.assertEqual(report['failureCodes'], ['SEAM_MISMATCH'])

    def test_float_transform_tolerance_reports_actual_error(self) -> None:
        points = self.read_tile()
        points[26 * 51 + 25, 1] += 0.0005
        points[26 * 51 + 25, 0] += 0.0005
        self.write_tile(points)
        report = self.verify()
        self.assertEqual(report['status'], 'passed')
        self.assertGreater(report['maxHeightErrorMetres'], 0)
        self.assertGreater(report['maxCoordinateErrorMetres'], 0)

    def test_missing_extra_and_duplicate_tiles_are_rejected(self) -> None:
        original = [dict(tile) for tile in self.value['tiles']]
        for name, tiles, code in [('missing', original[:-1], 'TILE_SET_MISMATCH'),
                                  ('extra', original + [dict(original[0], id='x31_z0')], 'TILE_SET_MISMATCH'),
                                  ('duplicate', original + [original[0]], 'TILE_DUPLICATE')]:
            with self.subTest(name=name):
                self.value['tiles'] = tiles
                self.write_manifest()
                self.assert_input_error(code)

    def test_malformed_manifest_and_required_fields_are_rejected(self) -> None:
        for rendered in ['{', '[]', '{"tiles":null}', '{"tiles":[null]}', '{"tiles":NaN}']:
            with self.subTest(manifest=rendered):
                self.manifest.write_text(rendered)
                self.assert_input_error('MANIFEST_MALFORMED')
        for field, value, code in [('vertexCount', 1, 'VERTEX_COUNT_INVALID'),
                                   ('vertexCount', True, 'VERTEX_COUNT_INVALID'),
                                   ('meshAssetPath', '', 'MESH_PATH_INVALID'),
                                   ('vertexFile', '../outside.bin', 'VERTEX_PATH_INVALID'),
                                   ('vertexFile', str(self.source), 'VERTEX_PATH_INVALID')]:
            with self.subTest(field=field, value=value):
                self.value['tiles'][0] = dict(self.tiles[0], **{field: value})
                self.write_manifest()
                self.assert_input_error(code)

    def test_missing_truncated_and_nonfinite_vertex_files_are_rejected(self) -> None:
        path = self.directory / 'vertices/x21_z0.bin'
        original = path.read_bytes()
        path.unlink()
        self.assert_input_error('VERTEX_FILE_MISSING')
        for contents in [b'', original[:-4], original + b'xxxx']:
            path.write_bytes(contents)
            self.assert_input_error('VERTEX_FILE_SIZE')
        for value in [np.nan, np.inf, -np.inf]:
            points = self.read_tile('x22_z0')
            points[0, 1] = value
            self.write_tile(points)
            self.assert_input_error('VERTEX_NONFINITE')

    def test_missing_malformed_nonfinite_and_wrong_shape_sources_are_rejected(self) -> None:
        path = self.directory / 'source.npy'
        self.assert_input_error('SOURCE_MISSING', path)
        path.write_bytes(b'not numpy')
        self.assert_input_error('SOURCE_MALFORMED', path)
        for data in [np.zeros((2, 2), dtype='<f4'), np.zeros((2048, 2048), dtype=np.int32)]:
            np.save(path, data)
            self.assert_input_error('SOURCE_GRID_INVALID', path)
        data = np.zeros((2048, 2048), dtype='<f4')
        data[100, 100] = np.nan
        np.save(path, data)
        self.assert_input_error('SOURCE_NONFINITE', path)

    def test_cli_failure_is_machine_readable_and_nonzero(self) -> None:
        self.manifest.unlink()
        output = self.directory / 'result.json'
        with contextlib.redirect_stdout(io.StringIO()):
            code = main(['--source', str(self.source), '--manifest', str(self.manifest), '--output', str(output)])
        self.assertEqual(code, 1)
        self.assertEqual(json.loads(output.read_text())['failureCodes'], ['MANIFEST_MISSING'])


class FullWorldVerificationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls) -> None:
        cls.fixture_directory = tempfile.TemporaryDirectory()
        cls.fixture = Path(cls.fixture_directory.name)
        cls.source = cls.fixture / 'source.npy'
        rows, columns = np.indices((2048, 2048))
        heights = (rows / 8 + columns / 32 + ((rows * 7 + columns * 3) % 13) / 16 - 100).astype('<f4')
        np.save(cls.source, heights)
        (cls.fixture / 'vertices').mkdir()
        cls.tiles = []
        # Фикстура строится по исходным целым индексам, без exporter и функций validator.
        for z in range(41):
            for x in range(41):
                source_rows = np.arange(z * 50, min(z * 50 + 51, 2048))
                source_columns = np.arange(x * 50, min(x * 50 + 51, 2048))
                grid_x, grid_z = np.meshgrid(source_columns, source_rows)
                points = np.stack((grid_x * 10 - 13000, heights[grid_z, grid_x],
                                   grid_z * 10 - 2500), axis=-1).astype('<f4')
                identifier = f'x{x}_z{z}'
                filename = f'vertices/{identifier}.bin'
                points.tofile(cls.fixture / filename)
                cls.tiles.append({'id': identifier, 'meshAssetPath': f'Assets/{identifier}.asset',
                                  'vertexFile': filename, 'vertexCount': int(points.size // 3),
                                  'heightColumns': len(source_columns), 'heightRows': len(source_rows)})

    @classmethod
    def tearDownClass(cls) -> None:
        cls.fixture_directory.cleanup()

    def setUp(self) -> None:
        self.test_directory = tempfile.TemporaryDirectory()
        self.addCleanup(self.test_directory.cleanup)
        self.directory = Path(self.test_directory.name)
        shutil.copytree(self.fixture / 'vertices', self.directory / 'vertices')
        self.manifest = self.directory / 'manifest.json'
        self.value = {'tiles': [dict(tile) for tile in self.tiles]}
        self.write_manifest()

    def write_manifest(self) -> None:
        self.manifest.write_text(json.dumps(self.value), encoding='utf-8')

    def verify(self) -> dict:
        return verify_snapshot(self.source, self.manifest, 'full')

    def test_all_source_nodes_and_partial_seams_are_covered(self) -> None:
        report = self.verify()
        self.assertEqual(report['status'], 'passed')
        for field, expected in [('vertexCount', 4359744), ('heightComparedVertexCount', 4359744),
                                ('uniqueSourceVertexCount', 4194304), ('seamCount', 3280),
                                ('seamVertexPairCount', 167040), ('sourceUncoveredVertexCount', 0),
                                ('maxHeightErrorMetres', 0), ('maxCoordinateErrorMetres', 0),
                                ('maxSeamGapMetres', 0)]:
            self.assertEqual(report[field], expected, field)
        self.assertTrue(report['sourceCoverageComplete'])

    def test_stretching_partial_tiles_to_500_metres_is_rejected(self) -> None:
        for identifier, axis, start in [('x40_z0', 0, 7000), ('x0_z40', 2, 17500)]:
            with self.subTest(tile=identifier):
                path = self.directory / f'vertices/{identifier}.bin'
                original = path.read_bytes()
                points = np.frombuffer(original, dtype='<f4').reshape(-1, 3).copy()
                points[:, axis] = start + (points[:, axis] - start) * 500 / 470
                points.tofile(path)
                report = self.verify()
                self.assertIn('COORDINATE_MISMATCH', report['failureCodes'])
                self.assertIn('COVERAGE_INCOMPLETE', report['failureCodes'])
                path.write_bytes(original)

    def test_last_corner_node_must_exist_and_match_source(self) -> None:
        path = self.directory / 'vertices/x40_z40.bin'
        original = np.fromfile(path, dtype='<f4').reshape(-1, 3)
        changed = original.copy()
        changed[-1, 1] += 2
        changed.tofile(path)
        self.assertEqual(self.verify()['failureCodes'], ['HEIGHT_MISMATCH'])
        changed[-1] = changed[-2]
        changed.tofile(path)
        report = self.verify()
        self.assertIn('LATTICE_COVERAGE', report['failureCodes'])
        self.assertEqual(report['uniqueSourceVertexCount'], 4194303)
        self.assertEqual(report['sourceUncoveredVertexCount'], 1)

    def test_partial_dimension_and_vertex_counts_are_validated(self) -> None:
        for field, value, code in [('heightColumns', 51, 'TILE_DIMENSIONS_INVALID'),
                                   ('heightRows', 0, 'TILE_DIMENSIONS_INVALID'),
                                   ('heightRows', True, 'TILE_DIMENSIONS_INVALID'),
                                   ('vertexCount', 2601, 'VERTEX_COUNT_INVALID')]:
            with self.subTest(field=field, value=value):
                self.value['tiles'][-1] = dict(self.tiles[-1], **{field: value})
                self.write_manifest()
                with self.assertRaises(TerrainInputError) as raised:
                    self.verify()
                self.assertEqual(raised.exception.code, code)

    def test_invented_outer_strip_is_not_accepted_as_source(self) -> None:
        self.value['tiles'].append(dict(self.tiles[-1], id='x41_z40'))
        self.write_manifest()
        with self.assertRaises(TerrainInputError) as raised:
            self.verify()
        self.assertEqual(raised.exception.code, 'TILE_SET_MISMATCH')
        self.value['tiles'] = [dict(tile) for tile in self.tiles]
        self.write_manifest()
        path = self.directory / 'vertices/x40_z40.bin'
        with path.open('ab') as stream:
            stream.write(b'\0' * 12)
        with self.assertRaises(TerrainInputError) as raised:
            self.verify()
        self.assertEqual(raised.exception.code, 'VERTEX_FILE_SIZE')


if __name__ == '__main__':
    unittest.main()
