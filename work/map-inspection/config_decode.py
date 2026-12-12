"""Чтение raP из несжатой записи PBO без исполнения содержимого архива.

Формат: https://community.bistudio.com/wiki/raP_File_Format_-_Elite
Скрипт исследования, не импортёр игровых ресурсов.
"""
from __future__ import annotations
import argparse
import hashlib
import json
from pathlib import Path
import struct
from typing import Any


class RapReader:
    """Рекурсивный читатель raP с проверкой границ и циклов смещений."""
    def __init__(self, data: bytes):
        self.data = data
        self.pos = 0
        self.active: set[int] = set()

    def read(self, size: int) -> bytes:
        if size < 0 or self.pos + size > len(self.data):
            raise ValueError(f'RAP_TRUNCATED offset={self.pos} size={size}')
        result = self.data[self.pos:self.pos + size]
        self.pos += size
        return result

    def byte(self) -> int:
        return self.read(1)[0]

    def u32(self) -> int:
        return struct.unpack('<I', self.read(4))[0]

    def string(self) -> str:
        end = self.data.find(b'\0', self.pos)
        if end < 0:
            raise ValueError('RAP_UNTERMINATED_STRING')
        raw = self.read(end - self.pos + 1)[:-1]
        return raw.decode('utf-8')

    def count(self) -> int:
        value = 0
        for shift in range(0, 35, 7):
            part = self.byte()
            value |= (part & 127) << shift
            if part < 128:
                if value > len(self.data):
                    raise ValueError('RAP_COUNT_LIMIT')
                return value
        raise ValueError('RAP_INVALID_VARINT')

    def value(self, kind: int, depth: int) -> Any:
        if kind in (0, 4):
            return self.string()
        if kind == 1:
            return struct.unpack('<f', self.read(4))[0]
        if kind == 2:
            return struct.unpack('<i', self.read(4))[0]
        if kind == 3:
            return self.array(depth + 1)
        raise ValueError(f'RAP_UNKNOWN_VALUE kind={kind} offset={self.pos}')

    def array(self, depth: int) -> list[Any]:
        if depth > 100:
            raise ValueError('RAP_DEPTH_LIMIT')
        return [self.value(self.byte(), depth) for _ in range(self.count())]

    def body(self, offset: int, depth: int = 0) -> dict[str, Any]:
        if depth > 100 or offset in self.active or not 16 <= offset < len(self.data):
            raise ValueError(f'RAP_INVALID_CLASS_OFFSET offset={offset}')
        previous = self.pos
        self.pos = offset
        self.active.add(offset)
        inherited = self.string()
        entries = []
        for _ in range(self.count()):
            kind = self.byte()
            if kind == 0:
                name = self.string()
                child_offset = self.u32()
                entry = {'kind': 'class', 'name': name, 'offset': child_offset,
                         'body': self.body(child_offset, depth + 1)}
            elif kind == 1:
                subtype = self.byte()
                name = self.string()
                entry = {'kind': 'value', 'name': name, 'subtype': subtype,
                         'value': self.value(subtype, depth)}
            elif kind in (2, 5):
                flag = self.u32() if kind == 5 else None
                name = self.string()
                entry = {'kind': 'array', 'name': name, 'value': self.array(depth)}
                if flag is not None:
                    entry['flag'] = flag
            elif kind in (3, 4):
                entry = {'kind': 'extern' if kind == 3 else 'delete', 'name': self.string()}
            else:
                raise ValueError(f'RAP_UNKNOWN_ENTRY kind={kind} offset={self.pos - 1}')
            entries.append(entry)
        self.active.remove(offset)
        self.pos = previous
        return {'inherits': inherited, 'entries': entries}

    def parse(self) -> dict[str, Any]:
        if self.read(12) != b'\0raP\0\0\0\0\x08\0\0\0':
            raise ValueError('RAP_UNSUPPORTED_HEADER')
        enum_offset = self.u32()
        root = self.body(16)
        self.pos = enum_offset
        enums = []
        for _ in range(self.u32()):
            enums.append({'name': self.string(), 'value': self.u32()})
        if self.pos != len(self.data):
            raise ValueError('RAP_TRAILING_DATA')
        return {'enum_offset': enum_offset, 'enums': enums, 'root': root}


def classes(body: dict[str, Any], path: tuple[str, ...] = ()):
    for entry in body['entries']:
        if entry['kind'] == 'class':
            current = path + (entry['name'],)
            yield current, entry['body']
            yield from classes(entry['body'], current)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', type=Path, default=Path('/Users/vokinsilok/Downloads/Telegram Desktop'))
    parser.add_argument('--output', type=Path, default=Path(__file__).parent)
    args = parser.parse_args()
    inventory = json.loads((args.output / 'inventory.json').read_text())
    archive = next(item for item in inventory if item['archive'] == 'MGStalkerMap_World.pbo')
    entry = next(item for item in archive['entries'] if item['name'] == 'config.bin')
    if entry['method'] != 0:
        raise ValueError('PBO_COMPRESSED_ENTRY_UNSUPPORTED')
    with (args.source / archive['archive']).open('rb') as stream:
        stream.seek(entry['offset'])
        data = stream.read(entry['size'])
    decoded = RapReader(data).parse()
    provenance = {'archive': archive['archive'], 'entry': entry, 'sha256': hashlib.sha256(data).hexdigest(),
                  'format_source': 'https://community.bistudio.com/wiki/raP_File_Format_-_Elite'}
    decoded['source'] = provenance
    locations = []
    world_sizes = []
    for path, body in classes(decoded['root']):
        properties = {item['name']: item.get('value') for item in body['entries'] if item['kind'] in ('value', 'array')}
        if 'worldSize' in properties:
            world_sizes.append({'path': list(path), 'worldSize': properties['worldSize']})
        if len(path) >= 2 and path[-2] == 'Names':
            locations.append({'class': path[-1], 'path': list(path), **properties})
    result = {'source': provenance, 'world_sizes': world_sizes, 'locations': locations,
              'limitations': ['Координаты и названия из конфигурации; наличие объектов и отображение в игре не проверены.',
                              'Наследуемые свойства внешних классов не разрешаются.']}
    for name, content in [('config-decoded.json', decoded), ('locations.json', result)]:
        (args.output / name).write_text(json.dumps(content, ensure_ascii=False, indent=2, allow_nan=False) + '\n')
    print(json.dumps({'world_sizes': world_sizes, 'locations': len(locations)}, ensure_ascii=False))


if __name__ == '__main__':
    main()
