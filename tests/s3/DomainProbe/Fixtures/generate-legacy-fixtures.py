#!/usr/bin/env python3
"""Синтетические fixtures старого layout3–5. Текущий Encode6 здесь не используется."""
from pathlib import Path
import hashlib
import json
import struct
import uuid

ROOT = Path(__file__).resolve().parent
# Настоящий Format5, записанный R4 до добавления bolt/chamber в каждую запись item.
ORIGINAL_SHA = 'a209365d34dc1cc863fdb52f9c83999a5175de8661649a9cb83b95b293539a3b'
ENCODER_SHA = '877b650444babc498a2612d7aace126cda003881aa55a21e8b18fccef7fcaed4'
original = (ROOT / 'format5-original.bin').read_bytes()
assert hashlib.sha256(original).hexdigest() == ORIGINAL_SHA
assert struct.unpack_from('<i', original)[0] == 5
count = struct.unpack_from('<i', original, 45)[0]
assert 1 <= count <= 64
at = 49
items = []
for _ in range(count):
    uid = str(uuid.UUID(bytes_le=original[at:at+16])); at += 16
    template = original[at]; at += 1
    quantity = struct.unpack_from('<i', original, at)[0]; at += 4
    slot = original[at]; at += 1
    parent = str(uuid.UUID(bytes_le=original[at:at+16])); at += 16
    charge, h, m = struct.unpack_from('<3f', original, at); at += 12
    water = struct.unpack_from('<i', original, at)[0]; at += 4
    contaminated = original[at]; at += 1
    length = original[at]; at += 1
    origin = original[at:at+length].decode('utf-8'); at += length
    # Старый record кончается origin. Здесь нет двух новых weapon-state bytes.
    items.append(dict(id=uid, template=template, quantity=quantity, slot=slot, parent=parent,
                      charge=charge, h=h, m=m, water=water, contaminated=bool(contaminated), origin=origin))
assert at == 1073 and count == 16
base = bytearray(original)
# Старый S2: Parts28 + Bleeding7 + Fractures/Diseases/Life3 + 14 float56.
skills_offset = at + 28 + 7 + 3 + 56
old_skill_xp = [123456, 5000, 6050, 7200]  # general, medicine, crafting, repair
struct.pack_into('<4i', base, skills_offset, *old_skill_xp)
struct.pack_into('<i', base, len(base)-52, 4)  # SurvivalQuest, введён в Format4.
combat = 1800000120
new_skill_xp = [8450, 9800, 11250, 12800, 14450, 16200]
struct.pack_into('<q6i', base, len(base)-32, combat, *new_skill_xp)
fixtures = {}
for version, omitted in [(3, 52), (4, 32), (5, 0)]:
    payload = bytearray(base[:-omitted] if omitted else base)
    struct.pack_into('<i', payload, 0, version)
    name = f'legacy-format{version}.bin'
    (ROOT / name).write_bytes(payload)
    fixtures[name] = dict(format=version, bytes=len(payload), sha256=hashlib.sha256(payload).hexdigest())
manifest = dict(provenance='Archived synthetic R4 Format5 before item bolt/chamber fields; no Encode6 used',
    original_sha256=ORIGINAL_SHA, format5_encoder_sha256=ENCODER_SHA,
    archive_evidence='work/s3-t3-domain/r4-summary.json',
    mutation='Only synthetic S2 XP, Format4 SurvivalQuest and Format5 XP/combat tail values were changed',
    items_end_offset=at, old_skill_offset=skills_offset, item_count=count,
    character_id=str(uuid.UUID(bytes_le=original[4:20])), money=struct.unpack_from('<i', original, 20)[0],
    old_skill_xp=old_skill_xp, combat_until=combat, new_skill_xp=new_skill_xp, items=items, fixtures=fixtures)
(ROOT / 'legacy-fixtures.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2)+'\n')
print('Legacy3/4/5 fixtures generated independently from archived Format5 layout')
