#!/usr/bin/env python3
"""Адресное readonly чтение одного уже выполненного QA Aid; без игрового намерения."""
import hashlib
import importlib.util
import json
from pathlib import Path
import struct
import uuid

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('v10_receipt_isolation', ROOT/'tools/s3/isolated-world.py')
iso = importlib.util.module_from_spec(spec)
spec.loader.exec_module(iso)
v = iso.load('t3-r1')
assert v['run_id'] == 'a41a03de27c14e63abf94e4d750808a8'
assert v['server'] == '157bec0d-ed45-49be-9d32-196f3fa8b555'
actor = '64f6c1ec-c78e-4f69-9652-bf28b5dda394'
patient = '8bcbd9d8-fa2b-4184-be66-f03c3f8ac316'
op = '330e493a-31cd-4ac2-a3f1-9955150a5fab'
db = v['world_database']
sql = f"""BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL statement_timeout='5000ms';
SELECT json_build_object('readonly',current_setting('transaction_read_only'),
 'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,
 'marker',(SELECT row_to_json(q) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)q),
 'rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,committed_at,encode(result,'hex') result_hex,
 encode(fingerprint,'hex') fingerprint_sha256,octet_length(world_receipt) world_receipt_bytes
 FROM devgame_world.operations WHERE server_id='{v['server']}'::uuid AND character_id='{actor}'::uuid
 AND operation_id='{op}'::uuid LIMIT 2)q));
ROLLBACK;"""
raw = iso.sql(55432, db, db, v['world'], sql)
assert len(raw.encode()) <= 32768
d = json.loads(raw)
assert d['readonly'] == 'on' and d['isolation'] == 'repeatable read'
assert d['database'] == d['role'] == db
assert d['marker'] == {'purpose':iso.PURPOSE,'run_id':str(uuid.UUID(v['run_id'])),'server_id':v['server'],'database_kind':'world'}
assert len(d['rows']) == 1
r = d['rows'][0]
assert r['character_id'] == actor and r['operation_id'] == op
b = bytes.fromhex(r.pop('result_hex'))
assert 36 < len(b) <= 4096
pos = 0
def string():
    global pos
    length = 0
    for shift in range(0,35,7):
        n = b[pos]; pos += 1; length |= (n & 127) << shift
        if n < 128: break
    else: raise ValueError('STRING_LENGTH')
    assert pos + length <= len(b)
    value = b[pos:pos+length].decode('utf-8'); pos += length
    return value
assert string() == 'S2_INTENT_1'
action = struct.unpack_from('<i',b,pos)[0]; pos += 4
item = str(uuid.UUID(bytes_le=b[pos:pos+16])); pos += 16
target = struct.unpack_from('<Q',b,pos)[0]; pos += 8
part = struct.unpack_from('<i',b,pos)[0]; pos += 4
message = string()
assert pos == len(b) and action == 2 and item == '84d66c54-60e6-d3ab-80a9-28e9f2efa169' and target == 6 and part == 1
r.update(action=action,item=item,target_client_id=target,part=part,message=message,receipt_sha256=hashlib.sha256(b).hexdigest())
evidence = ROOT/'work/s3-t3-stand/stands/t3-r1/evidence'
links = []
for character in (actor,patient):
    before = evidence/f'{character}-inspect-after-v10-before-medical-target-fix.json'
    after = evidence/f'{character}-inspect-after-v12-one-sedative-before-continuation.json'
    a = json.loads(before.read_text())['result']['snapshot']; z = json.loads(after.read_text())['result']['snapshot']
    ai = {x['uid']:x for x in a['items']}; zi = {x['uid']:x for x in z['items']}
    assert a['body_id'] == z['body_id'] and a['money'] == z['money'] and ai.keys() == zi.keys()
    changes = [{'uid':uid,'changes':{k:[ai[uid].get(k),zi[uid].get(k)] for k in ai[uid] if ai[uid].get(k)!=zi[uid].get(k)}} for uid in ai if ai[uid]!=zi[uid]]
    if character == patient: assert not changes
    else:
        assert {x['uid'] for x in changes} == {'2e212077-846b-13cc-dccf-dcc59e318368',item}
        assert ai[item]['quantity'] - zi[item]['quantity'] == 1
        assert a['ammunition'] == z['ammunition'] == 53
        assert z['skills']['Medicine']-a['skills']['Medicine'] == z['general_xp']-a['general_xp'] == 5
    links.append({'character_id':character,'body_id':z['body_id'],'uid_count':len(zi),'money':z['money'],
        'before':str(before),'before_sha256':hashlib.sha256(before.read_bytes()).hexdigest(),
        'after':str(after),'after_sha256':hashlib.sha256(after.read_bytes()).hexdigest(),
        'item_changes':changes,'field_changes':{k:[a.get(k),z.get(k)] for k in a if k!='items' and a.get(k)!=z.get(k)}})
d.update(purpose='devgame-s3-v12-first-sedative-committed-with-fresh-ack',source_sha256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
    links=links,scope='one existing QA operation; read only; no replay or new intent; fresh native ACK observed; whole clinical FAIL preserved',
    t3_go=False)
out = Path(__file__).with_name('v12-sedative-durable-link.json')
iso.private_write(out,json.dumps(d,ensure_ascii=False,allow_nan=False,indent=2)+'\n')
print(json.dumps({'output':str(out),'sha256':hashlib.sha256(out.read_bytes()).hexdigest(),'readonly':d['readonly'],
    'rows':len(d['rows']),'action':action,'target_client_id':target,'part':part,'message':message,'same_body_uid_money':True}))
