"""Адресные проверки настоящих Actor методов: замена current step не меняет immutable request proof."""
from pathlib import Path
import ast,asyncio,collections,hashlib,json,os,stat,tempfile,time,types,uuid
D=Path(__file__).resolve().parent;manifest=json.loads((D/'manifest-source-only.json').read_text());source=Path(manifest['driver']['path']);sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();assert sha(source)==manifest['driver']['sha256'];s=source.read_text();back=s
for a,b in reversed(manifest['ordered_replacements']):assert back.count(b)==1;back=back.replace(b,a)
assert back==Path(manifest['donor']['path']).read_text()
native=types.SimpleNamespace(LIMIT=1024*1024,PROFILE='s3.0.0-dev',read_private=lambda p:json.loads(p.read_bytes()))
ns={'Path':Path,'asyncio':asyncio,'Counter':collections.Counter,'deque':collections.deque,'hashlib':hashlib,'json':json,'os':os,'stat':stat,'time':time,'uuid':uuid,'native':native,'PURPOSE':'devgame-s3-qa-v1','REQUEST_ATTEMPT_LIMIT':4,'REQUEST_LOGICAL_TIMEOUT_SECONDS':25,'REQUEST_RETRY_DELAY_SECONDS':.25,'PARTICIPANT_BUSY_ERROR':'Участник занят другим действием. Повторите позже','WORLD_VIEW_BUSY_ERROR':'Мир занят. Повторите действие'}
node=next(n for n in ast.parse(s).body if isinstance(n,ast.ClassDef) and n.name=='Actor');exec(compile(ast.Module(body=[node],type_ignores=[]),str(source),'exec'),ns);Actor=ns['Actor'];results=[]
def check(name,fn):fn();results.append({'case':name,'passed':True})
def fresh(path):
 a=object.__new__(Actor);a.directory=path;a._validated_request_step=None;a._request_proof_paths=set();a.steps=collections.deque(maxlen=8);a.sequence=1;a.owner='OWNED';a.values={'run_id':'a'*32,'server':str(uuid.UUID(int=42))};a.observe=lambda:None;a.ingest=lambda x:None;a.completed_commands=0;a.counts=collections.Counter();a.client=types.SimpleNamespace(tick=lambda:asyncio.sleep(0));return a
def packet(a,seq=1,op=None):return {'purpose':ns['PURPOSE'],'run_id':a.values['run_id'],'server_id':a.values['server'],'version':native.PROFILE,'protocol':204,'sequence':seq,'complete':True,'ready':True,'owner_public_id':a.owner,'status':'response_error','failure':'','inventory':[],'response':{'operation':op or str(uuid.UUID(int=55)),'error':ns['WORLD_VIEW_BUSY_ERROR']}}
def put(path,j):raw=(json.dumps(j,ensure_ascii=False,indent=2)+'\n').encode();path.write_bytes(raw);path.chmod(0o600);return raw
def must(code,fn):
 try:fn()
 except ValueError as e:assert str(e)==code;return
 raise AssertionError('MISSING_REJECTION_'+code)
with tempfile.TemporaryDirectory(dir=D,prefix='offline-') as temp:
 p=Path(temp);a=fresh(p);full=packet(a);step=p/'step-0001.json';raw=put(step,full)
 actual=asyncio.run(a._await_control_terminal('request',{'action':'view','operation':full['response']['operation']},True,time.monotonic()+2,step));assert actual==full and a._validated_request_step==(full,raw)
 put(step,dict(full,status='CONTROL_SEQUENCE_OR_DEADLINE',failure='CONTROL_SEQUENCE_OR_DEADLINE'))
 proof=a.pin_request_busy_step(full,full['response']['operation']);pinned=Path(proof['path']);check('actual_reader_captures_validated_original_bytes_before_expiry',lambda:exec('assert pinned.read_bytes()==raw and proof["sha256"]==hashlib.sha256(raw).hexdigest()'))
 old=pinned.stat().st_mtime_ns;again=a.pin_request_busy_step(full,full['response']['operation']);assert again==proof and pinned.stat().st_mtime_ns==old;results.append({'case':'same_request_reuses_only_identical_CreateNew_proof','passed':True})
 for seq in [2,3]:
  f=packet(a,seq);rr=(json.dumps(f)+'\n').encode();a._validated_request_step=(f,rr);a.pin_request_busy_step(f,f['response']['operation'])
 f=packet(a,4);rr=json.dumps(f).encode();must('REQUEST_PROOF_BUDGET_EXHAUSTED',lambda:a.pin_request_busy_step(f,f['response']['operation'],rr));results.append({'case':'fourth_actor_proof_rejected_bound3','passed':True})
 must('REQUEST_PROOF_RAW_MISMATCH',lambda:a.pin_request_busy_step(full,full['response']['operation'],json.dumps(dict(full,status='wrong')).encode()));results.append({'case':'mismatched_bytes_rejected_before_copy','passed':True})
 # Execute the actual logical request loop: all four replies were validated, but current files changed before caller resumed.
 q=p/'logical';q.mkdir();a=fresh(q);a.sequence=0;a.ordinal=15;a.namespace=uuid.UUID(int=99);a.request_busy_first_rejection=None;a.request_busy_first_success=None;a.request_busy_counts=collections.Counter();a.request_busy_actions={k:collections.Counter() for k in ['rejections','retry_attempts','successful_requests']};a.request_terminal_error=None;calls=[];original={}
 async def command(kind,**kw):
  assert kind=='request' and kw['_allow_request_error'] is True;a.sequence+=1;f=packet(a,a.sequence,kw['operation']);rr=put(q/f'step-{a.sequence:04}.json',f);a._validated_request_step=(f,rr);original[a.sequence]=rr;put(q/f'step-{a.sequence:04}.json',dict(f,status='CONTROL_SEQUENCE_OR_DEADLINE',failure='CONTROL_SEQUENCE_OR_DEADLINE'));calls.append(kw);return f
 a.command=command
 try:asyncio.run(a.request('view'))
 except ValueError as e:assert str(e)=='NATIVE_ACTION_FAILED'
 else:raise AssertionError('EXPECTED_ORIGINAL_FAILURE')
 proof=a.request_terminal_error;assert proof['sequence']==4 and Path(proof['path']).read_bytes()==original[4] and len(calls)==4 and len({x['operation'] for x in calls})==1 and a.request_busy_counts['retry_attempts']==3 and len(a._request_proof_paths)==2
 results.append({'case':'actual_request_keeps_failure_and_4_attempts_sameop_and_exact_preexpiry_bytes','passed':True})
report={'status':'OFFLINE_ACTUAL_ACTOR_RETENTION_CASES_PASS','driver':manifest['driver'],'harness_sha256':sha(Path(__file__)),'cases':results,'no_services_SQL_or_native_clients':True,'no_capacity_or_clock_performance_PASS':True};out=D/'offline-cases-r1.json'
with out.open('x') as f:json.dump(report,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':report['status'],'cases':len(results),'sha256':sha(out)}))
