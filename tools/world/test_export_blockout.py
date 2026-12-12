"""Контроль координат и бинарных границ без Unity-зависимостей."""
import tempfile
import unittest
import json
from pathlib import Path

import numpy as np

from export_blockout import ROOT, dense_path, digest, export, sample_height, tile_heights, validate_heights


class ExportTests(unittest.TestCase):
    def test_bilinear_and_source_orientation(self) -> None:
        heights = np.array([[0.,10.,20.],[100.,110.,120.],[200.,210.,220.]])
        self.assertEqual(sample_height(heights,2.5,7.5),77.5)
        self.assertEqual(sample_height(heights,20,0),20)
        self.assertEqual(sample_height(heights,0,20),200)
        self.assertEqual(sample_height(heights,20,20),220)

    def test_shared_borders_and_little_endian_storage(self) -> None:
        z,x = np.indices((101,101))
        heights = (z*1000+x).astype(float)
        left = tile_heights(heights,0,0)
        right = tile_heights(heights,500,0)
        north = tile_heights(heights,0,500)
        np.testing.assert_array_equal(left[:,-1],right[:,0])
        np.testing.assert_array_equal(left[-1,:],north[0,:])
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)/'tile.bytes'
            left.tofile(path)
            self.assertEqual(path.stat().st_size,51*51*4)
            data = np.fromfile(path,dtype='<f4').reshape(51,51)
            self.assertEqual(data[1,0],1000)
            self.assertEqual(data[0,1],1)

    def test_invalid_source_and_coordinates_rejected(self) -> None:
        for bad in [np.zeros(3),np.zeros((1,3)),np.zeros((3,3),dtype=int),np.array([[0.,np.nan],[0.,0.]])]:
            with self.assertRaises(ValueError):
                validate_heights(bad)
        for x,z in [(-1,0),(0,-1),(21,0),(0,21),(float('nan'),0),(0,float('inf'))]:
            with self.assertRaises(ValueError):
                sample_height(np.zeros((3,3)),x,z)

    def test_dense_routes_preserve_endpoints_and_bends(self) -> None:
        path = [[0,0],[0,12],[10,12],[10,12]]
        result = dense_path(path)
        self.assertEqual(result[0],(0,0))
        self.assertEqual(result[-1],(10,12))
        self.assertIn((0,12),result)
        self.assertTrue(all(0 < np.linalg.norm(np.subtract(a,b)) <= 5 for a,b in zip(result,result[1:])))
        for bad in [[],[[0,0]],[[0,0],[0,0]],[[0,0],[float('nan'),0]]]:
            with self.assertRaises(ValueError):
                dense_path(bad)

    def test_partial_tiles_keep_source_nodes_and_reject_invalid_origins(self) -> None:
        heights = np.arange(2048 * 2048, dtype='<f4').reshape(2048, 2048)
        for x, z, shape in [(20000, 0, (51, 48)), (0, 20000, (48, 51)),
                             (20000, 20000, (48, 48))]:
            data = tile_heights(heights, x, z, allow_partial=True)
            self.assertEqual(data.shape, shape)
            np.testing.assert_array_equal(data, heights[z//10:z//10+shape[0], x//10:x//10+shape[1]])
            with self.assertRaises(ValueError):
                tile_heights(heights, x, z)
        for x, z in [(-10, 0), (0, -10), (1, 0), (0, 1), (20470, 0), (0, 20480)]:
            with self.assertRaises(ValueError):
                tile_heights(heights, x, z, allow_partial=True)

    def test_full_export_coverage_and_v01_compatibility_preserve_existing_meta(self) -> None:
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            source = root / 'source.npy'
            heights = np.arange(2048 * 2048, dtype='<f4').reshape(2048, 2048) / 16
            np.save(source, heights)
            plan = ROOT / 'docs/world/artifacts/v01-plan-v1.json'
            v01, full = root / 'v01', root / 'full'
            legacy = export(source, plan, v01)
            full.mkdir()
            existing_meta = full / 'tile_x21_z0.bytes.meta'
            existing_meta.write_text('existing GUID and importer\n')
            report = export(source, plan, full, 'full')
            self.assertEqual(existing_meta.read_text(), 'existing GUID and importer\n')
            self.assertEqual(legacy['tileCount'], 100)
            self.assertEqual(report['tileCount'], 1681)
            self.assertEqual(report['vertexCount'], 4359744)
            self.assertEqual(report['triangleCount'], 8380418)
            self.assertEqual(report['uniqueSourceVertexCount'], 4194304)
            self.assertEqual(report['sourceUncoveredVertexCount'], 0)
            self.assertTrue(report['sourceCoverageComplete'])
            self.assertEqual(report['seamCount'], 3280)
            self.assertEqual(report['seamVertexPairCount'], 167040)
            self.assertEqual(report['sharedBorderMaxGapMetres'], 0)
            self.assertEqual(report['provenance']['sourceSha256'], digest(source))
            world = json.loads((full / 'blockout-world.json').read_text())
            self.assertEqual(world['extent']['sourceMaxX'], 20470)
            self.assertEqual(world['tiles'][-1]['heightColumns'], 48)
            self.assertEqual(world['tiles'][-1]['heightRows'], 48)
            self.assertEqual((full / 'tile_x40_z40.bytes').stat().st_size, 48*48*4)
            for tile in legacy['tiles']:
                filename = tile['heightsFile']
                self.assertEqual((v01 / filename).read_bytes(), (full / filename).read_bytes())
            for tile in world['tiles']:
                x, z = tile['sourceX']//10, tile['sourceZ']//10
                rows, columns = tile['heightRows'], tile['heightColumns']
                actual = np.fromfile(full / tile['heightsFile'], dtype='<f4').reshape(rows, columns)
                np.testing.assert_array_equal(actual, heights[z:z+rows, x:x+columns])


if __name__ == '__main__':
    unittest.main()
