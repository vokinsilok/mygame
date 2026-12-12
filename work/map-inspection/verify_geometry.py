"""Проверки реальных данных и отказов исследовательских декодеров."""

import importlib.util
import json
from pathlib import Path
import struct

import numpy as np

from roads_decode import decode_shp, read_entry

HERE = Path(__file__).resolve().parent


def main() -> None:
    locations = json.loads((HERE / 'locations.json').read_text())
    assert locations['world_sizes'][0]['worldSize'] == 20480
    places = locations['locations']
    assert len(places) == 285
    assert len({p['class'] for p in places}) == len(places)
    assert all(0 <= x <= 20480 for p in places for x in p['position'])
    inventory = json.loads((HERE / 'inventory.json').read_text())
    record = next(r for r in inventory if r['archive'] == 'MGStalkerMap_World.pbo')
    shp, shx = (read_entry(record, f'roads.{ext}') for ext in ('shp', 'shx'))
    roads = decode_shp(shp, shx)
    assert len(roads) == 1167
    rejected = []
    bad_type = bytearray(shp)
    struct.pack_into('<I', bad_type, 32, 5)
    bad_index = bytearray(shx)
    struct.pack_into('>I', bad_index, 100, 99)
    for name, shape, index in [('truncated', shp[:-8], shx), ('wrong_type', bad_type, shx), ('index_mismatch', shp, bad_index)]:
        try:
            decode_shp(shape, index)
        except (ValueError, struct.error):
            rejected.append(name)
        else:
            raise AssertionError(name)
    height = np.load(HERE / 'wrp-heights.npy')
    assert height.shape == (2048, 2048) and np.isfinite(height).all()
    positions = np.array([json.loads(line)['position'] for line in (HERE / 'wrp-entities.jsonl').read_text().splitlines()])
    valid = ((positions[:, 0] >= 0) & (positions[:, 0] < 20470) &
             (positions[:, 2] >= 0) & (positions[:, 2] < 20470) &
             (abs(positions[:, 1]) < 1000))
    positions = positions[valid]
    rows, cols = (positions[:, 2] / 10).astype(int), (positions[:, 0] / 10).astype(int)
    comparison = {}
    for name, terrain in [('native', height), ('flip_z', height[::-1]), ('flip_x', height[:, ::-1]), ('transpose', height.T)]:
        actual = terrain[rows, cols]
        comparison[name] = {'median_absolute_error_m': float(np.median(abs(positions[:, 1] - actual))),
                            'correlation': float(np.corrcoef(positions[:, 1], actual)[0, 1])}
    assert comparison['native']['median_absolute_error_m'] < 2
    assert comparison['native']['correlation'] > .7
    assert all(comparison['native']['median_absolute_error_m'] < v['median_absolute_error_m'] for k, v in comparison.items() if k != 'native')
    # Это статистическая сверка геоданных, а не гарантия посадки каждого объекта в игре.
    result = {'status': 'passed', 'roads_rejected_inputs': rejected,
              'entity_height_samples': len(positions), 'orientation_comparison': comparison,
              'limitations': ['Не проверены игровые меши, коллизии и запуск DayZ/Unity.',
                              'Оси сверены по данным, а не по измерению в запущенной игре.']}
    (HERE / 'verification.json').write_text(json.dumps(result, ensure_ascii=False, indent=2))
    print(json.dumps(result, ensure_ascii=False))


if __name__ == '__main__':
    main()
