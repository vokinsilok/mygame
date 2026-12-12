"""Чтение дорожных SHP/SHX/DBF без распаковки или исполнения мода."""

from pathlib import Path
import collections
import hashlib
import json
import math
import struct

HERE = Path(__file__).resolve().parent
SOURCE = Path('/Users/vokinsilok/Downloads/Telegram Desktop')


def read_entry(record: dict, suffix: str) -> bytes:
    entry = next(e for e in record['entries'] if e['name'].endswith(suffix))
    if entry['method'] != 0:
        raise ValueError('Сжатый ресурс не поддерживается')
    with (SOURCE / record['archive']).open('rb') as stream:
        stream.seek(entry['offset'])
        data = stream.read(entry['size'])
    if len(data) != entry['size']:
        raise ValueError('Неполный ресурс')
    return data


def decode_dbf(data: bytes) -> tuple[list[dict], list[str]]:
    count = struct.unpack_from('<I', data, 4)[0]
    header, size = struct.unpack_from('<HH', data, 8)
    fields = []
    for offset in range(32, header - 1, 32):
        if data[offset] == 13:
            break
        name = data[offset:offset + 11].split(b'\0')[0].decode('ascii')
        fields.append((name, chr(data[offset + 11]), data[offset + 16]))
    if header + count * size > len(data):
        raise ValueError('DBF выходит за границы')
    rows = []
    for index in range(count):
        start = header + index * size
        if data[start] != 32:
            raise ValueError('Удалённая DBF-запись требует явной обработки')
        cursor = start + 1
        row = {}
        for name, kind, width in fields:
            text = data[cursor:cursor + width].decode('utf-8', errors='replace').strip()
            row[name] = text
            cursor += width
        rows.append(row)
    return rows, [field[0] for field in fields]


def decode_shp(data: bytes, shx: bytes) -> list[dict]:
    if struct.unpack_from('>I', data)[0] != 9994:
        raise ValueError('Не SHP')
    if struct.unpack_from('>I', data, 24)[0] * 2 != len(data):
        raise ValueError('Размер SHP не совпадает')
    if struct.unpack_from('<II', data, 28) != (1000, 3):
        raise ValueError('Ожидался PolyLine SHP 1000')
    result = []
    offset = 100
    while offset < len(data):
        number, words = struct.unpack_from('>II', data, offset)
        idx = 100 + len(result) * 8
        if struct.unpack_from('>II', shx, idx) != (offset // 2, words):
            raise ValueError('SHP/SHX не согласованы')
        start = offset + 8
        end = start + words * 2
        if end > len(data) or struct.unpack_from('<I', data, start)[0] != 3:
            raise ValueError('Неверный дорожный record')
        parts, count = struct.unpack_from('<II', data, start + 36)
        if not parts or parts > count or start + 44 + 4 * parts + count * 16 != end:
            raise ValueError('Неверные размеры PolyLine')
        indices = list(struct.unpack_from(f'<{parts}I', data, start + 44))
        if indices[0] != 0 or indices != sorted(set(indices)) or indices[-1] >= count:
            raise ValueError('Неверные индексы частей')
        points = list(struct.iter_unpack('<dd', data[start + 44 + 4 * parts:end]))
        if not all(math.isfinite(v) for point in points for v in point):
            raise ValueError('Нечисловая координата')
        indices.append(count)
        # Смещение проверяется далее сопоставлением с мировыми локациями/объектами.
        lines = [[[x - 200000, y] for x, y in points[a:b]] for a, b in zip(indices, indices[1:])]
        result.append({'record': number, 'lines': lines})
        offset = end
    if 100 + len(result) * 8 != len(shx):
        raise ValueError('Лишние записи SHX')
    return result


def main() -> None:
    inventory = json.loads((HERE / 'inventory.json').read_text())
    record = next(r for r in inventory if r['archive'] == 'MGStalkerMap_World.pbo')
    shp, shx, dbf = (read_entry(record, f'roads.{ext}') for ext in ('shp', 'shx', 'dbf'))
    roads = decode_shp(shp, shx)
    attributes, fields = decode_dbf(dbf)
    if len(roads) != len(attributes):
        raise ValueError('Число геометрий и атрибутов не совпадает')
    length = 0
    for road, row in zip(roads, attributes):
        road['attributes'] = row
        road['length_m'] = sum(math.dist(a, b) for line in road['lines'] for a, b in zip(line, line[1:]))
        length += road['length_m']
    out = {'source': record['archive'], 'sha256_shp': hashlib.sha256(shp).hexdigest(),
           'coordinate_transform': {'x': 'shp_x - 200000', 'z': 'shp_y', 'status': 'проверить наложением'},
           'records': len(roads), 'fields': fields, 'total_polyline_length_m': length, 'roads': roads}
    (HERE / 'roads.json').write_text(json.dumps(out, ensure_ascii=False, separators=(',', ':')))
    print(json.dumps({k: v for k, v in out.items() if k != 'roads'}, ensure_ascii=False))
    for name in fields:
        print(name, collections.Counter(row[name] for row in attributes).most_common(15))


if __name__ == '__main__':
    main()
