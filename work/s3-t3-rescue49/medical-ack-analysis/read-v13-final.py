#!/usr/bin/env python3
"""Readonly final linkage of existing V13 medical receipts and saved bodies."""
from pathlib import Path
import hashlib
import importlib.util
import json
import math
import struct
import uuid

ROOT=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('v13_readonly_iso',ROOT/'tools/s3/isolated-world.py')
iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso)
v=iso.load('t3-r1');assert v['run_id']=='a41a03de27c14e63abf94e4d750808a8' and v['server']=='157bec0d-ed45-49be-9d32-196f3fa8b555'
actor='64f6c1ec-c78e-4f69-9652-bf28b5dda394';patient='8bcbd9d8-fa2b-4184-be66-f03c3f8ac316'
ops={'16ead2f6-a9fe-49bd-981f-9f1f622ad49e':(2,'84d66c54-60e6-d3ab-80a9-28e9f2efa169'),
 '4f608249-3e71-4615-a492-707b93d7248c':(2,'84d66c54-60e6-d3ab-80a9-28e9f2efa169'),
 'ec9b530e-488f-44e2-a3aa-461d82f0c500':(3,'f3a9097e-3a8d-d9bc-974c-7b313471afe6')}
db=v['world_database'];selected=','.join("'"+op+"'::uuid" for op in ops)
sql=f"""BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL statement_timeout='5000ms';
SELECT json_build_object('readonly',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),
 'database',current_database(),'role',current_user,
 'marker',(SELECT row_to_json(q) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)q),
 'rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,committed_at,encode(result,'hex') result_hex,
 encode(fingerprint,'hex') fingerprint_sha256,octet_length(world_receipt) world_receipt_bytes FROM devgame_world.operations
 WHERE server_id='{v['server']}'::uuid AND character_id='{actor}'::uuid AND operation_id IN ({selected}) ORDER BY committed_at LIMIT 4)q));
ROLLBACK;"""
raw=iso.sql(55432,db,db,v['world'],sql);assert len(raw.encode())<=32768;d=json.loads(raw)
assert d['readonly']=='on' and d['isolation']=='repeatable read' and d['database']==d['role']==db
assert d['marker']=={'purpose':iso.PURPOSE,'run_id':str(uuid.UUID(v['run_id'])),'server_id':v['server'],'database_kind':'world'}
assert len(d['rows'])==3 and {r['operation_id'] for r in d['rows']}==set(ops)
for r in d['rows']:
 b=bytes.fromhex(r.pop('result_hex'));assert 36<len(b)<=4096;pos=0
 def string():
  global pos
  length=0
  for shift in range(0,35,7):
   n=b[pos];pos+=1;length|=(n&127)<<shift
   if n<128:break
  else:raise ValueError('STRING_LENGTH')
  assert pos+length<=len(b);s=b[pos:pos+length].decode('utf-8');pos+=length;return s
 assert string()=='S2_INTENT_1';action=struct.unpack_from('<i',b,pos)[0];pos+=4
 item=str(uuid.UUID(bytes_le=b[pos:pos+16]));pos+=16;target=struct.unpack_from('<Q',b,pos)[0];pos+=8;part=struct.unpack_from('<i',b,pos)[0];pos+=4
 message=string();assert pos==len(b) and (action,item)==ops[r['operation_id']] and target==2 and part==1 and r['character_id']==actor
 r.update(action=action,item=item,target_client_id=target,part=part,message=message,receipt_sha256=hashlib.sha256(b).hexdigest())
evidence=ROOT/'work/s3-t3-stand/stands/t3-r1/evidence';links=[]
for c in [actor,patient]:
 before=evidence/f'{c}-inspect-after-v12-one-sedative-before-continuation.json';after=evidence/f'{c}-inspect-after-v13-rescued-safe.json'
 a=json.loads(before.read_text())['result']['snapshot'];z=json.loads(after.read_text())['result']['snapshot'];ai={x['uid']:x for x in a['items']};zi={x['uid']:x for x in z['items']}
 assert a['body_id']==z['body_id'] and a['money']==z['money'] and a['ammunition']==z['ammunition'] and z['life']=='Conscious'
 assert math.dist([z['position'][k] for k in ['x','y','z']],[0,0,6])<=8
 removed=set(ai)-set(zi);assert not set(zi)-set(ai)
 assert all(ai[k]==zi[k] for k in zi)
 if c==actor:
  assert removed=={'84d66c54-60e6-d3ab-80a9-28e9f2efa169','f3a9097e-3a8d-d9bc-974c-7b313471afe6'} and len(zi)==17
  assert a['items'] and z['general_xp']-a['general_xp']==z['skills']['Medicine']-a['skills']['Medicine']==15 and z['ammunition']==53 and z['blood_ml']==5000
 else:assert not removed and len(zi)==18 and z['blood_ml']==a['blood_ml']==4879.035 and z['health']==a['health']==84
 links.append({'character_id':c,'body_id':z['body_id'],'before':str(before),'before_sha256':hashlib.sha256(before.read_bytes()).hexdigest(),
  'after':str(after),'after_sha256':hashlib.sha256(after.read_bytes()).hexdigest(),'remaining_uids':len(zi),'all_remaining_item_fields_exact':True,
  'removed_consumed_uids':sorted(removed),'money':z['money'],'ammunition':z['ammunition'],'position':z['position'],'life':z['life'],'blood_ml':z['blood_ml'],
  'field_changes':{k:[a.get(k),z.get(k)] for k in a if k!='items' and a.get(k)!=z.get(k)}})
run=ROOT/'work/s3-t3-rescue49/runner-staged/runs/rescue-166e8308abad43cba8c9fabf6679e421';s=json.loads((run/'summary.json').read_text())
assert s['failure'] is None and not s['cleanup_errors'] and all(x['native']['native_exit_code']==0 and x['native']['lease_cleanup_confirmed'] for x in s['actors'])
d.update(purpose='devgame-s3-v13-native-rescue-durable-final-link',links=links,native_summary=str(run/'summary.json'),
 native_summary_sha256=hashlib.sha256((run/'summary.json').read_bytes()).hexdigest(),source_sha256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
 status='SCOPED_RESCUE_NATIVE_AND_DURABLE_PASS_REVIEW_PENDING',whole_T3_go=False,
 scope='V10 one bandage + V12 first sedative linked separately; V13 two remaining doses/15s revive/normal retreat; preserve all historical FAILs')
out=Path(__file__).with_name('v13-rescue-durable-final-link.json');iso.private_write(out,json.dumps(d,ensure_ascii=False,allow_nan=False,indent=2)+'\n')
print(json.dumps({'output':str(out),'sha256':hashlib.sha256(out.read_bytes()).hexdigest(),'readonly':d['readonly'],'receipts':3,'same_bodies':True,'both_conscious_safe':True,'remaining_uids':[17,18]}))
