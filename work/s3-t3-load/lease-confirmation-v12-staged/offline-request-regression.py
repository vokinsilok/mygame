"""Actual Actor.request с controlled replies/clock; ctor/native/network/SQL не вызываются."""
from pathlib import Path
from collections import Counter,deque
from types import SimpleNamespace
import asyncio,hashlib,importlib.util,json,os,sys,uuid
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).absolute().parent
OLD=R/'work/s3-t3-load/capture-clock-v10-staged/load-clients-capture-clock-v10.py'
NEW=D/'load-clients-lease-confirmation-v12.py'
PINS={str(OLD):'017c524be71d50f038144868e1480bb0e5f2557cf7986dc0514ab7f70a8880db',str(NEW):'744bbcdeeed8ff2f7bae6b1ea25adc58fdc1240492c3e183762294a533b4735b',str(R/'work/s3-t3-load/lease-confirmation-v12-staged/gameplay-probe-lease-confirmation.py'):'9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b',str(R/'tools/s3/isolated-world.py'):'308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3',str(R/'tools/s3/load-metrics.py'):'8183b81d9d292894eeead9702c1dbc00eca2c15e1c556119580b3c2701ed8271'}
def sha(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def save(p,v):
 raw=(json.dumps(v,ensure_ascii=False,allow_nan=False,indent=2)+'\n').encode();assert len(raw)<=65536
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(raw)
def module(name,path):
 spec=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
def case(driver,parent,name,action,replies,expected_error,calls,world_count=0,advance=.1):
 folder=parent/name;folder.mkdir(mode=0o700);clock=SimpleNamespace(now=100.0)
 async def pause(seconds):assert seconds==.25;clock.now+=seconds
 driver.time=SimpleNamespace(monotonic=lambda:clock.now);driver.asyncio=SimpleNamespace(sleep=pause)
 a=driver.Actor.__new__(driver.Actor);a.ordinal=0;a.namespace=uuid.UUID('11111111-1111-4111-8111-111111111111');a.sequence=0;a.directory=folder;a.steps=deque(maxlen=8)
 a.request_busy_counts=Counter();a.request_busy_actions={k:Counter() for k in ('rejections','retry_attempts','successful_requests')};a.request_busy_first_rejection=None;a.request_busy_first_success=None;a.request_terminal_error=None
 observed=[];pending=list(replies)
 async def command(kind,**kw):
  assert kind=='request' and kw.pop('_allow_request_error') is True
  a.sequence+=1;clock.now+=advance;error=pending.pop(0);row={'sequence':a.sequence,'status':'response_received' if error is None else 'response_error','response':{'operation':kw['operation']}}
  if error is not None:row['response']['error']=error
  p=folder/f'step-{a.sequence:04}.json';save(p,row);a.steps.append(p);observed.append({'sequence':a.sequence,**kw});return row
 a.command=command;actual=None
 try:asyncio.run(a.request(action,marker='unchanged'))
 except ValueError as e:actual=str(e)
 assert actual==expected_error and len(observed)==calls,(name,actual,len(observed))
 assert len({x['operation'] for x in observed})==1 and all(x['action']==action and x['args']=={'marker':'unchanged'} for x in observed)
 assert [x['sequence'] for x in observed]==list(range(1,calls+1)) and all(0<x['timeout']<=25 for x in observed)
 assert all(observed[i]['timeout']<observed[i-1]['timeout'] for i in range(1,calls))
 assert a.request_busy_counts['world_view_rejections']==world_count
 if expected_error is not None:assert a.request_terminal_error is not None
 if calls>1 and expected_error is None:assert a.request_busy_first_rejection and a.request_busy_first_success and a.request_busy_counts['successful_requests']==1
 return {'case':name,'expected_result':expected_error or 'SUCCESS_ONCE','calls':calls,'same_operation_args_new_sequences':True,'timeouts_decrease_within_original25':True,'busy':dict(a.request_busy_counts),'terminal_retained':a.request_terminal_error is not None}
assert len(sys.argv)==4 and sys.argv[1]=='--execute-offline-source-regression' and sys.argv[2]=='--output'
out=Path(sys.argv[3]);assert out.parent==D and out.is_absolute() and not out.exists() and not any(p.is_symlink() for p in (out,*out.parents))
assert all(sha(p)==v for p,v in PINS.items());parent=D/(out.stem+'-cases');parent.mkdir(mode=0o700)
old=module('old_request_controlled',OLD);new=module('new_request_controlled',NEW);world='Мир занят. Повторите действие';busy=new.PARTICIPANT_BUSY_ERROR
results=[case(old,parent,'old_world_view_fails','view',[world],'NATIVE_ACTION_FAILED',1),case(new,parent,'new_world_view_success','view',[world,None],None,2,1),case(new,parent,'nonview_world_still_fails','bank-transfer',[world],'NATIVE_ACTION_FAILED',1),case(new,parent,'other_error_still_fails','view',['Недостаточно средств'],'NATIVE_ACTION_FAILED',1),case(new,parent,'world_four_maximum','view',[world]*4,'NATIVE_ACTION_FAILED',4,4),case(new,parent,'participant_retry_unchanged','bank-transfer',[busy,None],None,2),case(new,parent,'world_original_deadline','view',[world],'NATIVE_COMMAND_DEADLINE',1,1,advance=26)]
assert all(sha(p)==v for p,v in PINS.items())
save(out,{'status':'OFFLINE_REQUEST_SOURCE_REGRESSION_PASS','checks':results,'source_pins':PINS,'controlled_replies_and_clock':True,'native_ctor_process_network_SQL_or_game_actions':False,'queue_capacity_or_50_or_T3_PASS':False});print(json.dumps({'status':'OFFLINE_REQUEST_SOURCE_REGRESSION_PASS','checks':len(results),'output':str(out),'sha256':sha(out),'actual50_pass':False}))
