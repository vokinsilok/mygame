"""Проверяет реальные извлечённые QA-методы без Unity, БД, стенда или клиентов."""
from pathlib import Path
from collections import Counter,deque
from types import SimpleNamespace,MethodType
from unittest.mock import patch
import ast,asyncio,copy,hashlib,json,math,os,re,stat,tempfile,time,uuid
D=Path(__file__).resolve().parent
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
manifest=json.loads((D/'manifest-source-only.json').read_text());cases=[];pins=[]
def need(value,label):
 if not value:raise AssertionError(label)
def case(name,fn):
 fn();cases.append({'name':name,'passed':True})
def extract(file,names,class_name=None):
 tree=ast.parse(file.read_text());nodes=tree.body
 if class_name:nodes=next(x for x in nodes if isinstance(x,ast.ClassDef) and x.name==class_name).body
 selected=[copy.deepcopy(x) for x in nodes if isinstance(x,(ast.FunctionDef,ast.AsyncFunctionDef)) and x.name in names]
 need({x.name for x in selected}==set(names),'EXTRACTED_NAMES')
 lines=file.read_text().splitlines(keepends=True)
 for x in selected:pins.append({'file':str(file),'member':x.name,'sha256':hashlib.sha256(''.join(lines[x.lineno-1:x.end_lineno]).encode()).hexdigest()})
 return selected
for x in manifest['changes']:
 old=Path(x['old_path']);new=Path(x['new_path']);need(sha(old)==x['old_sha256'] and sha(new)==x['new_sha256'],'SOURCE_PIN')
 text=old.read_text()
 for (a,b),n in zip(x['ordered_replacements'],x['counts']):need(text.count(a)==n,'REPLACEMENT_COUNT');text=text.replace(a,b)
 need(text==new.read_text(),'FULL_FORWARD')
 for a,b in reversed(x['ordered_replacements']):text=text.replace(b,a)
 need(text==old.read_text(),'FULL_INVERSE')
cases.append({'name':'all4_complete_forward_inverse_source_pins','passed':True})

sdk=D/'gameplay-probe-step5-v17.py';scope={'Path':Path,'os':os,'stat':stat,'re':re,'json':json,'LIMIT':600*1024}
exec(compile(ast.Module(body=extract(sdk,{'unique','invalid','read_private'}),type_ignores=[]),str(sdk)+'#actual-private-reader','exec'),scope)
reader=scope['read_private'];base=D/'checks';base.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(prefix='private-cases-',dir=base) as td:
 folder=Path(td)
 def private(name,raw=b'{"ok":true}'):
  p=folder/name;fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
  with os.fdopen(fd,'wb') as f:f.write(raw)
  return p
 def fails(fn,code):
  try:fn()
  except ValueError as e:need(str(e)==code,('EXPECTED_ERROR',code,str(e)))
  else:raise AssertionError(('EXPECTED_FAILURE',code))
 def unlinked(name,allowed):
  p=private(name);original=os.open
  def opened(path,flags,*args):
   fd=original(path,flags,*args)
   if Path(path)==p:p.unlink()
   return fd
  with patch.object(os,'open',opened):
   if allowed:need(reader(p)=={'ok':True},'ATOMIC_IPC_READ')
   else:fails(lambda:reader(p),'PRIVATE_FILE_REJECTED')
 for name,allowed in [('step-9999.json',True),('step-10000.json',True),('step-65534.json',True),('step-100000.json',False),('ordinary.json',False)]:
  case('atomic_unlinked_'+name,lambda name=name,allowed=allowed:unlinked(name,allowed))
 p=private('hard.json');os.link(p,folder/'second-link.json');case('hardlink_still_refused',lambda:fails(lambda:reader(p),'PRIVATE_FILE_REJECTED'))
 q=private('target.json');link=folder/'symlink.json';link.symlink_to(q);case('symlink_still_refused',lambda:fails(lambda:reader(link),'PRIVATE_SYMLINK_REJECTED'))
 p=private('mode.json');p.chmod(0o644);case('wrong_mode_still_refused',lambda:fails(lambda:reader(p),'PRIVATE_FILE_REJECTED'))
 p=private('owner.json');original_fstat=os.fstat
 def foreign_owner(fd):
  s=list(original_fstat(fd));s[4]=os.getuid()+1;return os.stat_result(s)
 with patch.object(os,'fstat',foreign_owner):case('wrong_owner_still_refused',lambda:fails(lambda:reader(p),'PRIVATE_FILE_REJECTED'))
 p=private('oversize.json',b'{"ok":true}');case('size_cap_still_refused',lambda:fails(lambda:reader(p,2),'PRIVATE_FILE_REJECTED'))
 p=private('duplicate.json',b'{"x":1,"x":2}');case('duplicate_JSON_still_refused',lambda:fails(lambda:reader(p),'DUPLICATE_JSON_KEY'))

driver=D/'load-clients-soak-budget-v17.py';nodes=extract(driver,{'command','request','rest','_bounded_control_terminal'},'Actor')
helpers=extract(driver,{'number'})
metric_scope={'math':math}
exec(compile(ast.Module(body=extract(D.parents[2]/'tools/s3/load-metrics.py',{'finite'}),type_ignores=[]),'actual-finite','exec'),metric_scope)
controls=[];clock=SimpleNamespace(now=0.)
fake_time=SimpleNamespace(monotonic=lambda:clock.now,time=lambda:1000000.+clock.now)
native=SimpleNamespace(write_private=lambda path,value:controls.append((str(path),copy.deepcopy(value))),LIMIT=600*1024)
globals_={'Path':Path,'asyncio':asyncio,'time':fake_time,'uuid':uuid,'native':native,'PURPOSE':'devgame-s3-qa-v1',
 'REQUEST_LOGICAL_TIMEOUT_SECONDS':25,'REQUEST_ATTEMPT_LIMIT':4,'REQUEST_RETRY_DELAY_SECONDS':.25,
 'PARTICIPANT_BUSY_ERROR':'Участник занят другим действием. Повторите позже','WORLD_VIEW_BUSY_ERROR':'Мир занят. Повторите действие',
 'json':json,'os':os,'hashlib':hashlib,'math':math,'metrics':SimpleNamespace(finite=metric_scope['finite'])}
klass=ast.ClassDef(name='Harness',bases=[],keywords=[],body=nodes,decorator_list=[])
exec(compile(ast.fix_missing_locations(ast.Module(body=[*helpers,klass],type_ignores=[])),str(driver)+'#actual-methods','exec'),globals_)
Harness=globals_['Harness']
run_node=next(x for x in ast.parse(driver.read_text()).body if isinstance(x,ast.AsyncFunctionDef) and x.name=='run')
selector=[copy.deepcopy(x) for x in run_node.body if isinstance(x,ast.Assign) and any(
 (isinstance(y,ast.Name) and y.id=='soak_budget') or (isinstance(y,ast.Attribute) and y.attr=='probe_command_limit') for t in x.targets for y in ast.walk(t))]
need(len(selector)==2,'ACTUAL_BUDGET_SELECTOR')
def selectors():
 for rest in (False,True):
  for seconds in (600,28800):
   for run in ('t3-load-meshy-r1','t3-soak-meshy-r1'):
    for count in (49,50):
     for cluster in (29,30):
      args=SimpleNamespace(rest_profile=rest,seconds=seconds,run=run,count=count,cluster=cluster,status_interval=2)
      exec(compile(ast.Module(body=selector,type_ignores=[]),'actual-selector','exec'),{'args':args})
      expected=65536 if (rest,seconds,run,count,cluster)==(True,28800,'t3-soak-meshy-r1',50,30) else 4096
      need(args.probe_command_limit==expected,'ONLY_EXPLICIT_FULL_SOAK_PROFILE')
case('actual_selector32_combinations_default600_and_soak_isolation',selectors)
def harness(limit=65536,sequence=-1,responses=None):
 h=Harness();h.args=SimpleNamespace(probe_command_limit=limit,status_interval=2);h.sequence=sequence;h.directory=Path('/not-written');h.owner='owner';h.values={'run_id':'run','server':'server'}
 h._native_control_unusable=False;h._native_terminal_task=None;h.cancelled_terminal_proof=None;h.namespace=uuid.UUID(int=1);h.ordinal=0
 h.request_busy_counts=Counter();h.request_busy_actions={x:Counter() for x in ('rejections','retry_attempts','successful_requests')};h.request_busy_first_rejection=None;h.request_busy_first_success=None;h.request_terminal_error=None;h.steps_seen=[]
 h.pin_request_busy_step=lambda full,op,raw=None:{'operation':op,'sequence':full['sequence']}
 async def terminal(self,kind,payload,allow,until,step):
  self.steps_seen.append(step.name);full={'sequence':self.sequence,'status':'complete'}
  if responses:
   status=responses.pop(0);full.update(status='response_received' if status=='ok' else 'response_error',response={'error':'' if status=='ok' else globals_['WORLD_VIEW_BUSY_ERROR']})
  self._validated_request_step=(full,json.dumps(full).encode());return full
 h._await_control_terminal=MethodType(terminal,h);return h
async def checks():
 async def acase(name,fn):await fn();cases.append({'name':name,'passed':True})
 async def boundary(limit,last):
  controls.clear();h=harness(limit,last-1);await h.command('snapshot');need(h.sequence==last,'LAST_SEQUENCE_ALLOWED')
  try:await h.command('snapshot')
  except ValueError as e:need(str(e)=='COMMAND_BUDGET_EXHAUSTED','FINAL_SEQUENCE_REJECTED')
  else:raise AssertionError('LIMIT_NOT_ENFORCED')
  need(len(controls)==1,'NO_POSTLIMIT_DISPATCH')
 await acase('default4096_4094_boundary',lambda:boundary(4096,4094))
 await acase('soak65536_65534_boundary',lambda:boundary(65536,65534))
 async def step5():
  h=harness(65536,9998);await h.command('snapshot');await h.command('snapshot');need(h.steps_seen==['step-9999.json','step-10000.json'],'FIVE_DIGIT_TRANSITION')
 await acase('actual_dispatch9999_to10000_format',step5)
 async def retry(limit,start,success):
  controls.clear();h=harness(limit,start,['busy','ok'])
  try:r=await h.request('view')
  except ValueError as e:need(not success and str(e)=='COMMAND_BUDGET_EXHAUSTED','REQUEST_RETRY_CAP')
  else:need(success and r['status']=='response_received','REQUEST_RESULT')
  need(len(controls)==(2 if success else 1),'REQUEST_DISPATCH_COUNT')
  if success:need(controls[0][1]['operation']==controls[1][1]['operation'],'SAME_BUSINESS_OPERATION')
  else:need(h.request_terminal_error is not None,'TERMINAL_ERROR_RETAINED')
 await acase('default_request_retry_boundary_retains_error',lambda:retry(4096,4093,False))
 await acase('large_budget_request_retry_crosses4094_same_operation',lambda:retry(65536,4093,True))
 await acase('large_budget_request_retry_stops_at65534',lambda:retry(65536,65533,False))
 async def resting(mode):
  clock.now=0.;h=harness();h.latest={'fatigue':80};h.rest_phase='awake';h.sleep_events=deque();h.sleep_cycles=0;h.sleep_seconds=0;released=[];h.rest_queue=SimpleNamespace(claim=lambda ordinal:True,release=lambda ordinal:released.append(ordinal));actions=[];polls=0
  async def scripted(self,kind,**payload):
   nonlocal polls
   if payload.get('action')=='Sleep':actions.append('Sleep');return {'fatigue':80}
   if payload.get('action')=='Wake':actions.append('Wake');clock.now=90.1 if mode=='counterexample' else clock.now+.1;return {'fatigue':60}
   need(kind=='wait','ONLY_ORIGINAL_REST_COMMANDS');polls+=1;actions.append('wait')
   if mode=='counterexample':clock.now=[10,20,30,40,50,60,70,89.5][polls-1]
   else:clock.now+=payload['seconds']
   return {'sleeping':True,'life':0}
  h.command=MethodType(scripted,h)
  try:await h.rest(SimpleNamespace(is_set=lambda:False))
  except ValueError as e:need(mode=='counterexample' and str(e)=='REST_WAIT_COMMAND_BUDGET_EXHAUSTED','REST_BUDGET_ERROR')
  else:need(mode=='nominal','ANOMALOUS_REST_MUST_FAIL')
  need(actions[0]=='Sleep' and actions[-1]=='Wake' and released==[0],'ORDINARY_WAKE_AND_RELEASE')
  need(polls==(8 if mode=='counterexample' else 5),'EXACT_WAIT_COUNT')
  need(h.sleep_cycles==(0 if mode=='counterexample' else 1),'NO_BUDGET_FAILURE_SLEEP_CREDIT')
  need(h.sleep_events[-1]['complete']==(mode=='nominal'),'REST_EVENT_CREDIT')
 await acase('nominal90second_rest_preserves5waits_and_success',lambda:resting('nominal'))
 await acase('8polls89_5_Wake90_1_budgetFAIL_has_no_sleepcycle_credit',lambda:resting('counterexample'))
asyncio.run(checks())
out={'status':'ACTUAL_EXTRACTED_QA_METHOD_CASES_PASS_NOT_RUNTIME','cases':cases,'extracted_member_pins':pins,'manifest_sha256':sha(D/'manifest-source-only.json'),'no_Unity_SQL_native_services_or_soak_namespace':True,'IO_terminal_clock_stubs_are_not_gameplay_or_timing_proof':True}
p=D/'offline-cases-r1.json'
with p.open('x') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':out['status'],'cases':len(cases),'sha256':sha(p)}))
