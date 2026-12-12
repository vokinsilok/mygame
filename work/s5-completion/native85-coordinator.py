#!/usr/bin/env python3
"""Two owned QA clients only. Actual hit/death, calendar respawn delay, then NLR. No state fixtures."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,os,re,signal,subprocess,sys,time,uuid
R=Path('/Users/vokinsilok/DevGame');spec=importlib.util.spec_from_file_location('s5_owned_recovery',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--attempt',default='r1');p.add_argument('--trace-operation-only',action='store_true');a=p.parse_args();assert re.fullmatch('[a-z0-9-]{1,16}',a.attempt)
v,_=rec.load_recovery('t4-world-migration-r1');private=rec.iso.run_path(v['run'])/'private';aroute='s5_v85_actor0_head_'+a.attempt;broute='s5_v85_actor2_nlr_'+a.attempt;shot_op=str(uuid.uuid5(uuid.UUID(v['run_id']),f'native:0:{aroute}:headHit'))
if a.trace_operation_only:print(shot_op);sys.exit(0)
D=R/'work/s5-completion'/('native85-'+a.attempt);D.mkdir(mode=0o700,exist_ok=False);routes=D/'routes';routes.mkdir(mode=0o700);install=R/'work/s5-completion/launcher-install85/INSTALL.json';i=json.loads(install.read_text());assert i['release']=='s5.0.0-dev-qa-r28' and Path(i['entrypoint']).is_file();helper=R/'work/s5-completion/gameplay-probe85.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,value):
 assert not p.exists();fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
def path_from_log(log):
 for line in log.read_text(errors='replace').splitlines():
  if line.startswith('S4 native evidence: '):
   q=Path(line.split(': ',1)[1]);assert q.parent==private and re.fullmatch('native-[0-9a-f]{32}',q.name) and q.is_dir() and not q.is_symlink();return q
 return None
def step_from_log(log,name):
 for line in log.read_text(errors='replace').splitlines():
  prefix='S4 native step: '+name+' '
  if line.startswith(prefix):
   tail=line[len(prefix):];assert re.fullmatch(r'observed-[0-9]{4}\.json',tail);return tail
 return None
children=[];handles=[]
def launch(ordinal,route,label,seconds):
 log=D/(label+'.log');fd=os.open(log,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600);stream=os.fdopen(fd,'w');handles.append(stream)
 proc=subprocess.Popen(['python3',str(helper),'--run','t4-world-migration-r1','--ordinal',str(ordinal),'--client',i['entrypoint'],'--route',str(route),'--seconds',str(seconds)],cwd=R,stdout=stream,stderr=subprocess.STDOUT);children.append(proc);return proc,log
bsteps=[{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':5},{'id':'stationary','kind':'snapshot','timeout':10,'expect':{'life':0,'money':100000,'s4_content.collision_ready_at_owner':True}}, {'id':'hitWindow','kind':'wait','seconds':29,'timeout':30}, {'id':'ordinaryDeath','kind':'snapshot','timeout':10,'expect':{'life':2,'money':95000}}, {'id':'deathView','kind':'capture','timeout':20}, {'id':'respawnBackup','kind':'request','action':'spawn-select','args':{'point':'backup','kit':'base'},'delay_after':{'step':'ordinaryDeath','seconds':181},'retry_busy':True,'timeout':30}, {'id':'newBodySettle','kind':'wait','seconds':3,'timeout':6}, {'id':'newBody','kind':'snapshot','timeout':10,'expect':{'life':0,'money':95000}}, {'id':'ownerMap','kind':'request','action':'view','args':{},'timeout':30}, {'id':'returnApproach','kind':'move','x':40,'z':325,'tolerance':.4,'timeout':30}, {'id':'enterOwnNlr','kind':'move','x':76,'z':280,'tolerance':.4,'timeout':30}, {'id':'warningState','kind':'snapshot','timeout':5,'expect':{'life':0,'money':95000}}, {'id':'warningView','kind':'capture','timeout':10}]
bfile=routes/'victim.json';save(bfile,{'purpose':'devgame-s3-qa-v1','route_id':broute,'steps':bsteps});result={'scope':'TWO_OWNED_QA_CLIENTS_FUNCTIONAL_LIFE_NLR_NOT_LOAD','attempt':a.attempt,'shotOperation':shot_op,'helperSha256':H(helper),'installProofSha256':H(install),'finished':False};bp=ap=None
try:
 bp,blog=launch(2,bfile,'victim',600);until=time.monotonic()+60;N=None;s=None
 while time.monotonic()<until:
  N=path_from_log(blog);step=step_from_log(blog,'stationary')
  if N is not None and step:
   s=json.loads((N/step).read_text());break
  if bp.poll() is not None:raise RuntimeError('VICTIM_BEFORE_STATIONARY_FAILED')
  time.sleep(.05)
 assert s is not None and s['owner_public_id']=='DG-0dc6e70d3d37f8356f0b02eb03b4e947' and s['life']==0 and s['s4_content']['space']=='surface'
 pos=s['current_position'];assert pos['x']*pos['x']+pos['z']*pos['z']>61*61 and not any(x['template']==29 and x['slot']==11 and x['condition']>0 for x in s['inventory']);target=dict(s['owner_aim_projection']['server_eye_position']);target['y']+=.08
 asteps=[{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':5},{'id':'faceTarget','kind':'move','x':66.4,'z':-13,'tolerance':.12,'timeout':10},{'id':'firingPose','kind':'snapshot','timeout':10,'expect':{'life':0,'money':99393,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2}}, {'id':'headHit','kind':'weapon-action','action':'Fire','aim_target':target,'aim_from':'firingPose','owner_nv_commit':True,'expect_result':1,'expect_shots_delta':1,'timeout':20,'expect':{'response.result':1,'response.shots_delta':1,'response.fresh_owner_nv':True}}, {'id':'impact','kind':'wait','seconds':1.2,'timeout':4},{'id':'afterShot','kind':'snapshot','timeout':10,'expect':{'life':0,'shots':1,'money':99393}}, {'id':'view','kind':'capture','timeout':20}]
 afile=routes/'shooter.json';save(afile,{'purpose':'devgame-s3-qa-v1','route_id':aroute,'steps':asteps});result['victimDirectory']=str(N);result['targetStationarySha256']=H(N/step);ap,alog=launch(0,afile,'shooter',120);print('S5_NATIVE85_TWO_CLIENTS_STARTED',flush=True)
 warning_read=False;until=time.monotonic()+650
 baseline=json.loads((rec.iso.run_path(v['run'])/'evidence/s5-native84-pvp-no-damage-conservation50.json').read_text());account=baseline['current'][2]['account_id']
 while time.monotonic()<until:
  if ap.poll() is not None and 'shooterExitCode' not in result:
   result['shooterExitCode']=ap.returncode;A=path_from_log(alog);result['shooterDirectory']=str(A) if A else None
   if ap.returncode:raise RuntimeError('SHOOTER_NATIVE_FAILED')
  if not warning_read and step_from_log(blog,'warningState'):
   life=rec.fixture(v,['inspect-life','--account-id',account],time.monotonic()+20);save(D/'warning-life.json',life);warning_read=True;result['warningLifeSha256']=H(D/'warning-life.json')
  if bp.poll() is not None:break
  time.sleep(.1)
 if bp.poll() is None:raise RuntimeError('VICTIM_BOUNDED_DEADLINE')
 result['victimExitCode']=bp.returncode
 if bp.returncode:raise RuntimeError('VICTIM_NATIVE_FAILED')
 if not warning_read:
  life=rec.fixture(v,['inspect-life','--account-id',account],time.monotonic()+20);save(D/'warning-life.json',life);result['warningLifeSha256']=H(D/'warning-life.json')
 warning=life.get('warning');deadline=(warning or {}).get('payload',{}).get('DeadlineUnixMilliseconds')
 until=time.monotonic()+20
 while time.monotonic()<until:
  state=rec.fixture(v,['inspect-life','--account-id',account],time.monotonic()+20)
  if state.get('ban') and not state['ban']['tombstone']:
   save(D/'after-nlr-ban-life.json',state);result['afterBanLifeSha256']=H(D/'after-nlr-ban-life.json');break
  time.sleep(.5)
 else:raise RuntimeError('NLR_BAN_NOT_OBSERVED')
 result['finished']=True;print('S5_NATIVE85_DEATH_RESPAWN_NLR_BAN_OBSERVED_REVIEW_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z0-9_]{3,96}',str(error)) else type(error).__name__;print('S5_NATIVE85_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for proc in children:
  if proc.poll() is None:
   proc.send_signal(signal.SIGINT)
   try:proc.wait(timeout=45)
   except subprocess.TimeoutExpired:proc.kill();proc.wait(timeout=10)
 for stream in handles:stream.close()
 result['childExitCodes']=[proc.returncode for proc in children];save(D/'RESULT.json',result)
sys.exit(0 if result['finished'] else 1)
