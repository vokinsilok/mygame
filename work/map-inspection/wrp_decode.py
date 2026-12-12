"""Ограниченный исследовательский декодер конкретного OPRW v32/ENF0.

Структура сверена с IntelPackage/armaformats/wrp (первичный исходник),
различия v32 проверяются по длинам блоков и координатам данного файла.
"""
from __future__ import annotations
import argparse
import ctypes
import hashlib
import json
import struct
from pathlib import Path
import numpy as np

class Reader:
    def __init__(self, data: bytes):
        self.data = data
        self.pos = 0
        self.blocks: list[dict] = []
        self.lzo = ctypes.CDLL('/opt/homebrew/lib/liblzo2.dylib')
    def take(self, n: int) -> bytes:
        if n < 0 or self.pos + n > len(self.data):
            raise ValueError('WRP_TRUNCATED')
        r = self.data[self.pos:self.pos+n]
        self.pos += n
        return r
    def u32(self) -> int:
        return struct.unpack('<I', self.take(4))[0]
    def string(self) -> str:
        end = self.data.find(b'\0', self.pos, self.pos + 4096)
        if end < 0:
            raise ValueError('WRP_STRING_LIMIT')
        return self.take(end-self.pos+1)[:-1].decode('ascii')
    def quad(self) -> None:
        def node(depth: int) -> None:
            if depth > 8:
                raise ValueError('WRP_TREE_DEPTH')
            mask = struct.unpack('<H', self.take(2))[0]
            for i in range(16):
                if mask >> i & 1:
                    node(depth + 1)
                else:
                    self.take(4)
        flag = self.take(1)[0]
        if flag not in (0, 1):
            raise ValueError('WRP_TREE_FLAG')
        if flag:
            node(0)
        else:
            self.take(4)
    def decompress(self, size: int, label: str) -> bytes:
        if not 0 < size <= 64 * 1024**2:
            raise ValueError('WRP_DECOMPRESS_LIMIT')
        out = ctypes.create_string_buffer(size)
        # lzo1x_decompress_safe различает обрезанный и избыточный вход;
        # двоичный поиск ограничен размером исходного WRP и 28 итерациями.
        src = self.data[self.pos:self.pos + min(len(self.data)-self.pos, size*2+65536)]
        low, high = 1, len(src)
        for _ in range(28):
            mid = (low+high)//2
            length = ctypes.c_size_t(size)
            code = self.lzo.lzo1x_decompress_safe(src[:mid], mid, out, ctypes.byref(length), None)
            if code == 0:
                if length.value != size:
                    raise ValueError(f'WRP_BLOCK_SIZE:{label}:{length.value}:{size}')
                self.blocks.append(dict(name=label, offset=self.pos, compressed=mid, decoded=size))
                self.take(mid)
                return out.raw
            if code == -8:
                high = mid-1
            elif code in (-4, -5):
                low = mid+1
            else:
                raise ValueError(f'WRP_LZO_ERROR:{label}:{code}')
            if low > high:
                break
        raise ValueError(f'WRP_LZO_BOUNDARY:{label}')

def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument('pbo', type=Path)
    parser.add_argument('--out', type=Path, default=Path(__file__).parent)
    args = parser.parse_args()
    inventory = json.loads((Path(__file__).parent/'inventory.json').read_text())
    archive = next(x for x in inventory if x['archive'] == args.pbo.name)
    entry = next(x for x in archive['entries'] if x['name'].endswith('.wrp'))
    if entry['method'] != 0 or entry['size'] > 256*1024**2:
        raise ValueError('WRP_PBO_ENTRY_UNSUPPORTED')
    with args.pbo.open('rb') as stream:
        stream.seek(entry['offset'])
        data = stream.read(entry['size'])
    if len(data) != entry['size']:
        raise ValueError('WRP_PBO_TRUNCATED')
    r = Reader(data)
    if r.take(12) != b'OPRW\x20\0\0\x000FNE':
        raise ValueError('WRP_VERSION_UNSUPPORTED')
    unknown_header = r.take(1).hex()
    appid = r.u32()
    lx, ly, tx, ty = (r.u32() for _ in range(4))
    cell = struct.unpack('<f', r.take(4))[0]
    if (lx, ly, tx, ty, cell) != (512,512,2048,2048,40.0):
        raise ValueError('WRP_GRID_UNSUPPORTED')
    r.quad(); r.quad()
    mountains = r.u32()
    if mountains > tx*ty:
        raise ValueError('WRP_MOUNTAIN_LIMIT')
    r.take(mountains*12)
    r.quad()
    auxiliary = r.decompress(r.u32(), 'ENFI')
    if auxiliary[:16] != b'ENFI\1\0\0\0' + struct.pack('<II',tx,ty):
        raise ValueError('WRP_ENFI_HEADER')
    elevations = r.decompress(tx*ty*4, 'heights')
    heights = np.frombuffer(elevations, dtype='<f4').reshape(ty,tx)
    if not np.isfinite(heights).all() or heights.min() < -10000 or heights.max() > 10000:
        raise ValueError('WRP_HEIGHT_RANGE')
    args.out.mkdir(parents=True, exist_ok=True)
    np.save(args.out/'wrp-heights.npy', heights)
    materials = r.u32()
    if materials > 100000:
        raise ValueError('WRP_MATERIAL_LIMIT')
    for _ in range(materials):
        r.string(); r.take(1)
    model_count = r.u32()
    if model_count > 100000:
        raise ValueError('WRP_MODEL_LIMIT')
    models = [r.string() for _ in range(model_count)]
    (args.out/'wrp-models.json').write_text(json.dumps(models, ensure_ascii=False))
    entity_count = r.u32()
    if entity_count > 5_000_000:
        raise ValueError('WRP_ENTITY_LIMIT')
    with (args.out/'wrp-entities.jsonl').open('w') as target:
        for _ in range(entity_count):
            name, model = r.string(), r.string()
            x,y,z,object_id,extra = struct.unpack('<3fII', r.take(20))
            if not np.isfinite([x,y,z]).all():
                raise ValueError('WRP_ENTITY_COORDINATE')
            target.write(json.dumps(dict(class_name=name, model=model, position=[x,y,z], raw_identifier_words=[object_id,extra]))+'\n')
    r.quad(); object_bytes=r.u32();r.quad();mapinfo_bytes=r.u32()
    persistent=r.decompress(lx*ly,'persistent')
    subdivision=r.decompress(tx*ty,'subdivision')
    max_id,roadnet_bytes=r.u32(),r.u32()
    object_offset = r.pos + roadnet_bytes
    if object_bytes % 64 or object_offset + object_bytes + mapinfo_bytes != len(data):
        raise ValueError('WRP_SECTION_BOUNDARIES')
    dtype = np.dtype([('raw_id','<u4'),('model_index','<u4'),('transform','<f4',(12,)),('flags','<u4'),('extra','<u4')])
    objects = np.frombuffer(data, dtype=dtype, count=object_bytes//64, offset=object_offset)
    if objects['model_index'].max() >= model_count or not np.isfinite(objects['transform']).all():
        raise ValueError('WRP_OBJECT_INVARIANT')
    positions = objects['transform'][:,9:12]
    np.savez_compressed(args.out/'wrp-objects.npz', **{name:objects[name] for name in dtype.names})
    summary = dict(source=str(args.pbo), wrp_entry=entry, sha256=hashlib.sha256(data).hexdigest(), version=32, appid=appid, unknown_header=unknown_header, land_grid=[lx,ly], terrain_grid=[tx,ty], land_cell_m=cell, terrain_cell_m=cell*lx/tx, world_size_m=[lx*cell,ly*cell], height_range_m=[float(heights.min()),float(heights.max())], height_quantiles_m=np.quantile(heights,[0,.01,.5,.99,1]).tolist(), orientation='Исходный row-major: строки Z возрастают с юга на север по соглашению OPRW; в игре не проверено', mountains=mountains, materials=materials, models=model_count, entities=entity_count, object_bytes=object_bytes, object_count=len(objects), object_offset=object_offset, object_position_min=positions.min(axis=0).tolist(), object_position_max=positions.max(axis=0).tolist(), mapinfo_bytes=mapinfo_bytes, max_object_id=max_id, roadnet_bytes=roadnet_bytes, roadnet_offset=r.pos, blocks=r.blocks, limitations=['ENFI распакован; семантика содержимого не интерпретирована', 'Слова идентификатора сущностей сохранены без интерпретации; семантика persistent ID v32 не подтверждена', 'Ориентация соответствует соглашению формата; в игре не проверена'])
    (args.out/'wrp-summary.json').write_text(json.dumps(summary,indent=2,ensure_ascii=False))
    print(json.dumps(summary,ensure_ascii=False))

if __name__ == '__main__':
    main()
