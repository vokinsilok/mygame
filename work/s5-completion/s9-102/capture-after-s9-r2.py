"""Read-only qualified reader11 capture after owned world/common stop; no interpretation of acceptance."""
from pathlib import Path
import hashlib,importlib.util,json,math,struct,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native102-coordinator-r2';Q=R/'work/s5-completion/s9-102';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();out=D/'AFTER-CAPTURE.json';assert not out.exists()
reader=Q/'readonly-reader11/bin/Release/net10.0/S5ReadOnly11.dll';assert H(reader)=='f24a72a7aca60368c6c5f2968b5e6188a4bd85def11b5a936ded313f623114ee'
assert H(Q/'READER11-QUALIFICATION.json')=='6d66370ba455d25c7195c8ec397bc77875f942c5f6b492b4ce7c92fe9378bdf3'
baseline=R/'work/s5-completion/native102-coordinator-r1/AFTER-CAPTURE.json';b=json.loads(baseline.read_text());opsBefore=json.loads((Q/'OPERATIONS-BEFORE-S9.json').read_text());assert opsBefore['baselineSha256']==H(baseline)
spec=importlib.util.spec_from_file_location('r102capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);old=rec.iso.FIXTURE;assert H(old)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 before={w:rec.table_metadata(v,w)for w in ['common','world']}
 try:
  rec.iso.FIXTURE=reader
  current=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in b['current']]
  world=rec.fixture(v,['inspect-world'],time.monotonic()+30)
  life=rec.fixture(v,['inspect-life','--account-id',b['current'][2]['account_id']],time.monotonic()+30)
 finally:rec.iso.FIXTURE=old
 where="server_id='"+v['server']+"' AND character_id IN ("+','.join("'"+a+"'"for a in opsBefore['accounts'])+")"
 rows=json.loads(rec.pg(v,'world',"SELECT COALESCE(json_agg(j ORDER BY j.operation),'[]'::json) FROM (SELECT operation_id::text AS operation,character_id::text AS owner,version,encode(sha256(result),'hex') AS result_hash,encode(sha256(world_receipt),'hex') AS receipt_hash FROM devgame_world.operations WHERE "+where+") j"))
 oldMap={x['operation']:x for x in opsBefore['rows']};nowMap={x['operation']:x for x in rows};assert all(nowMap.get(op)==row for op,row in oldMap.items()),'PREVIOUS_OPERATION_RECEIPTS_CHANGED'
 new=[x for x in rows if x['operation']not in oldMap];ids=[x['operation']for x in new];newResults=[]
 if ids:
  query="SELECT COALESCE(json_agg(j ORDER BY j.version),'[]'::json) FROM (SELECT operation_id::text AS operation,character_id::text AS owner,version,encode(result,'hex') AS result,world_receipt IS NOT NULL AS receipt FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id IN ("+','.join("'"+op+"'"for op in ids)+")) j"
  newResults=json.loads(rec.pg(v,'world',query))
 fires=[]
 for x in newResults:
  raw=bytes.fromhex(x['result'])
  if len(raw)<17 or raw[:4]!=struct.pack('<i',4):continue
  action,ax,ay,az=struct.unpack_from('<ifff',raw);at=16;size=0;shift=0
  while at<len(raw):
   z=raw[at];at+=1;size|=(z&127)<<shift;shift+=7
   if z<128:break
   assert shift<=35
  if at+size!=len(raw):continue
  try:message=raw[at:].decode('utf8')
  except UnicodeDecodeError:continue
  if message not in ['Выстрел','Задержка оружия']:continue
  assert all(math.isfinite(a)for a in [ax,ay,az])and .9<=ax*ax+ay*ay+az*az<=1.1
  fires.append({'operation':x['operation'],'owner':x['owner'],'version':x['version'],'projectile':message=='Выстрел','aim':{'x':ax,'y':ay,'z':az},'durableReceipt':x['receipt']})
 after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
 rec.write(out,{'status':'READONLY_NATIVE102_CAPTURE_NOT_ACCEPTANCE','current':current,'world':world,'target2Life':life,'baselineSha256':H(baseline),'readerSha256':H(reader),'operationsBeforeSha256':H(Q/'OPERATIONS-BEFORE-S9.json'),'allPreviousActor1And5OperationsExact':True,'newOperations':new,'newOperationResults':newResults,'newFireOperations':fires,'allReadOnlyTableDigestsExact':True,'tableDigests':after,'DBWritten':False})
print(json.dumps({'status':'NATIVE102_READONLY_CAPTURED','path':str(out),'sha256':H(out),'newOperations':len(new),'fireOperations':len(fires)}))
