#!/usr/bin/env python3
"""Проверка происхождения и обязательных символов поставленного PT Sans без импорта Unity."""
import hashlib
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / 'assets-source/ui/UI-001/fonts/pt-sans/PT_Sans-Web-Regular.ttf'
RUNTIME = ROOT / 'packages/com.devgame.presentation/Runtime/Resources/DevGamePresentation/PT_Sans-Web-Regular.ttf'
EXPECTED = '9cc831490532009bae2b3ce0d39c62adfc889060beb421593bfd9d2396d0f10a'
REQUIRED = 'АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя0123456789₽%×•…'


def has_glyph(data, code):
    count = struct.unpack_from('>H', data, 4)[0]
    tables = {}
    for i in range(count):
        tag, _, offset, _ = struct.unpack_from('>4sIII', data, 12 + i * 16)
        tables[tag] = offset
    cmap = tables[b'cmap']
    maps = struct.unpack_from('>H', data, cmap + 2)[0]
    for i in range(maps):
        platform, encoding, relative = struct.unpack_from('>HHI', data, cmap + 4 + i * 8)
        if platform != 0 and not (platform == 3 and encoding in (1, 10)):
            continue
        start = cmap + relative
        format_id = struct.unpack_from('>H', data, start)[0]
        if format_id == 12:
            groups = struct.unpack_from('>I', data, start + 12)[0]
            for j in range(groups):
                lo, hi, first = struct.unpack_from('>III', data, start + 16 + j * 12)
                if lo <= code <= hi and first + code - lo:
                    return True
        if format_id != 4 or code > 65535:
            continue
        segments = struct.unpack_from('>H', data, start + 6)[0] // 2
        end_base = start + 14
        begin_base = end_base + segments * 2 + 2
        delta_base = begin_base + segments * 2
        range_base = delta_base + segments * 2
        for j in range(segments):
            end = struct.unpack_from('>H', data, end_base + j * 2)[0]
            begin = struct.unpack_from('>H', data, begin_base + j * 2)[0]
            if not begin <= code <= end:
                continue
            delta = struct.unpack_from('>h', data, delta_base + j * 2)[0]
            relative_glyph = struct.unpack_from('>H', data, range_base + j * 2)[0]
            if relative_glyph == 0:
                glyph = (code + delta) & 65535
            else:
                glyph = struct.unpack_from('>H', data, range_base + j * 2 + relative_glyph + (code - begin) * 2)[0]
                if glyph:
                    glyph = (glyph + delta) & 65535
            if glyph:
                return True
    return False


def main():
    data = SOURCE.read_bytes()
    if hashlib.sha256(data).hexdigest() != EXPECTED or data != RUNTIME.read_bytes():
        raise SystemExit('FAIL: изменён исходник или runtime-копия шрифта')
    source_license = SOURCE.with_name('OFL.txt').read_bytes()
    runtime_license = (ROOT / 'packages/com.devgame.presentation/ThirdParty/PTSans/OFL.txt').read_bytes()
    if source_license != runtime_license or b'SIL OPEN FONT LICENSE Version 1.1' not in runtime_license:
        raise SystemExit('FAIL: отсутствует или изменена поставляемая лицензия')
    missing = [f'{character} U+{ord(character):04X}' for character in REQUIRED if not has_glyph(data, ord(character))]
    if missing:
        raise SystemExit('FAIL: отсутствуют символы ' + ', '.join(missing))
    print(f'PASS: SHA-256, неизменная runtime-копия, OFL, {len(REQUIRED)} обязательных символов cmap')


if __name__ == '__main__':
    main()
