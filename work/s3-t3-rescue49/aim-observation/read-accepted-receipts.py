#!/usr/bin/env python3
"""Одно bounded readonly чтение шести уже выполненных собственных QA Fire."""
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import sys
import uuid

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('receipt_isolation', ROOT/'tools/s3/isolated-world.py')
iso = importlib.util.module_from_spec(spec)
spec.loader.exec_module(iso)
values = iso.load('t3-r1')
assert values['run_id'] == 'a41a03de27c14e63abf94e4d750808a8'
assert values['server'] == '157bec0d-ed45-49be-9d32-196f3fa8b555'
actor = '64f6c1ec-c78e-4f69-9652-bf28b5dda394'
ops = ['352b4eca-6eb4-4caa-9bee-46ad2ae0bc37', '748d20b5-4990-485c-be7a-083b7b568b57',
       'd327e498-1f06-42c9-a3f4-7f8d69437431', '711f3c7a-766d-4069-84b8-517057d7563a',
       '55ca100e-1af5-4cef-9756-65404adbf28a', '57db0974-30bf-44a7-b1d1-418015490757']
assert all(str(uuid.UUID(x)) == x for x in [actor, *ops])
db = values['world_database']
statement = f"""BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL statement_timeout='5000ms';
SELECT json_build_object('readonly',current_setting('transaction_read_only'),
 'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,
 'marker',(SELECT row_to_json(q) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)q),
 'rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,committed_at,encode(result,'hex') AS result_hex,
 encode(fingerprint,'hex') AS fingerprint_sha256 FROM devgame_world.operations
 WHERE server_id='{values['server']}'::uuid AND character_id='{actor}'::uuid
 AND operation_id IN ({','.join(chr(39)+x+chr(39)+'::uuid' for x in ops)}) ORDER BY committed_at,operation_id LIMIT 7)q));
ROLLBACK;"""
raw = iso.sql(55432, db, db, values['world'], statement)
assert len(raw.encode()) < 32768
data = json.loads(raw)
assert data['readonly'] == 'on' and data['isolation'] == 'repeatable read'
assert data['database'] == data['role'] == db
assert data['marker'] == {'purpose':iso.PURPOSE,'run_id':str(uuid.UUID(values['run_id'])),
                          'server_id':values['server'],'database_kind':'world'}
assert len(data['rows']) == 6 and {r['operation_id'] for r in data['rows']} == set(ops)
rows = []
for row in data['rows']:
    assert row['character_id'] == actor
    receipt = bytes.fromhex(row.pop('result_hex'))
    assert 17 <= len(receipt) <= 4096
    action,x,y,z = struct.unpack('<ifff',receipt[:16])
    offset = 16; length = 0; shift = 0
    for _ in range(5):
        b = receipt[offset];offset += 1;length |= (b&127)<<shift
        if b < 128:break
        shift += 7
    else:raise ValueError('MESSAGE_LENGTH_INVALID')
    assert offset+length == len(receipt)
    message = receipt[offset:].decode('utf-8')
    row.update(receipt_sha256=hashlib.sha256(receipt).hexdigest(), action=action,
               accepted_aim={'x':x,'y':y,'z':z}, message=message)
    rows.append(row)
data['rows'] = rows
data.update(purpose='devgame-s3-rescue-readonly-accepted-aim',
            scope='six historical accepted Fire receipts; no new fire/no character writes',
            source_sha256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest())
output = Path(__file__).with_name('accepted-six-fire-receipts.json')
iso.private_write(output,json.dumps(data,ensure_ascii=False,allow_nan=False,indent=2)+'\n')
print(json.dumps({'output':str(output),'sha256':hashlib.sha256(output.read_bytes()).hexdigest(),
                  'readonly':data['readonly'],'count':len(rows),
                  'accepted_aims':[{'op':r['operation_id'],'aim':r['accepted_aim']} for r in rows]}))
