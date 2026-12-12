"""Two existing owned characters, ordinary movement, one K1 hit and exact replay; no load/seed/fault."""
from pathlib import Path
import argparse,hashlib,json,math,os,re,signal,subprocess,time,uuid
R=Path('/Users/vokinsilok/DevGame');run='8c4c2a9ba40d4535a934201492d8239e'
parser=argparse.ArgumentParser();parser.add_argument('--attempt',default='r1');parser.add_argument('--trace-operation-only',action='store_true');args=parser.parse_args();assert re.fullmatch('[a-z0-9-]{1,16}',args.attempt)
aroute='s5_v94_actor1_lag_a_'+args.attempt;broute='s5_v94_actor4_lag_b_'+args.attempt
shot=str(uuid.uuid5(uuid.UUID(run),'native:1:'+aroute+':movingHit'))
if args.trace_operation_only:print(shot);raise SystemExit(0)
D=R/'work/s5-completion'/('native94-rewind-'+args.attempt);D.mkdir(mode=0o700,exist_ok=False);(D/'signals').mkdir(mode=0o700)
P=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private';I=R/'work/s5-completion/launcher-install94/INSTALL.json';install=json.loads(I.read_text());assert install['release']=='s5.0.0-dev-qa-r35' and Path(install['entrypoint']).is_file()
helper=R/'work/s5-completion/gameplay-probe94.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
base=json.loads((P.parent/'evidence/s5-native93-workshop-and-conservation50.json').read_text())['current'];rifle=next(x['uid'] for x in base[1]['snapshot']['items'] if x['template']=='Rifle');assert base[4]['snapshot']['life']=='Conscious'
def save(p,value):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
def native(log):
 for line in log.read_text(errors='replace').splitlines():
  if line.startswith('S4 native evidence: '):
   p=Path(line.split(': ',1)[1]);assert p.parent==P and re.fullmatch('native-[0-9a-f]{32}',p.name) and not p.is_symlink();return p
 return None
def observed(log,id):
 n=native(log)
 if n is None:return None
 for line in log.read_text(errors='replace').splitlines():
  prefix='S4 native step: '+id+' '
  if line.startswith(prefix):
   file=line[len(prefix):];assert re.fullmatch(r'observed-[0-9]{4}\.json',file);p=n/file;return p,json.loads(p.read_text())
 return None
def emit(name,p):
 marker=D/'signals'/(name+'.json')
 if not marker.exists():save(marker,{'purpose':'devgame-s5-coordination-v1','run_id':run,'name':name,'evidence_sha256':H(p)})
def snap(id,barrier=None,expect=None):
 x={'id':id,'kind':'snapshot','timeout':15}
 if barrier:x['wait_signal']={'name':barrier,'seconds':240}
 if expect:x['expect']=expect
 return x
def initial():return [{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':10}]
def move(id,x,z,timeout=30,tolerance=.12):return {'id':id,'kind':'move','x':x,'z':z,'timeout':timeout,'tolerance':tolerance}
def road(end):
 return [move('exitGarage',-1,1),move('gateApproach',9,-8),move('exitOpenGate',9,-17)]+[move('road'+str(i),x,-25) for i,x in enumerate([35,70,99])]+[move('readyPosition',end,-25,30,.08)]
broad=road(120)
if args.attempt=='r3':
 previous=json.loads((R/'work/s5-completion/native94-rewind-r2/AFTER-CAPTURE.json').read_text())['current'][4]['snapshot'];assert previous['body_id']==base[4]['snapshot']['body_id'] and 117<previous['position']['x']<120 and abs(previous['position']['z']+25)<.2
 broad=[move('readyPosition',120,-25,30,.08)]
B=initial()+broad+[snap('ready',expect={'life':0,'money':100000,'medical.body_health.0':{'$gte':1},'s4_content.collision_ready_at_owner':True}),snap('moveGate','a-ready'),move('advance',110,-25,12,.1),snap('afterHit','hit-done',{'life':0,'money':100000}),snap('afterReplay','replay-done',{'life':0,'money':100000}),snap('targetViewGate','a-view-done'),{'id':'view','kind':'capture','timeout':20}]
save(D/'b.json',{'purpose':'devgame-s3-qa-v1','route_id':broute,'steps':B})
children=[];streams=[];logs={};result={'scope':'TWO_OWNED_CLIENTS_ONE_ORDINARY_MOVING_TARGET_HIT_AND_EXACT_REPLAY_NOT_LOAD_OR100MS_TRANSPORT_PROOF','shotOperation':shot,'helperSha256':H(helper),'installSha256':H(I),'finished':False}
def launch(ordinal,label):
 log=D/(label+'.log');fd=os.open(log,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600);stream=os.fdopen(fd,'w');streams.append(stream);logs[label]=log
 p=subprocess.Popen(['python3',str(helper),'--run','t4-world-migration-r1','--ordinal',str(ordinal),'--client',install['entrypoint'],'--route',str(D/(label+'.json')),'--seconds','600'],cwd=R,stdout=stream,stderr=subprocess.STDOUT);children.append(p);return p
try:
 target=launch(4,'b');deadline=time.monotonic()+180;ready=None
 while time.monotonic()<deadline:
  ready=observed(logs['b'],'ready')
  if ready:break
  if target.poll() is not None:raise RuntimeError('TARGET_BEFORE_READY_FAILED')
  time.sleep(.1)
 if ready is None:raise RuntimeError('TARGET_READY_DEADLINE')
 r=ready[1];assert r['owner_public_id']==base[4]['snapshot']['public_id'] and r['life']==0 and abs(r['current_position']['x']-120)<.3 and abs(r['current_position']['z']+25)<.3
 targetPoint=dict(r['current_position']);targetPoint['y']+=.55
 A=initial()+[{'id':'inventory','kind':'menu','menu':'inventory','timeout':10},{'id':'selectK1','kind':'ui-button','button_name':'item:'+rifle,'label':'Карабин К-1','timeout':20},{'id':'takeK1','kind':'ui-button','button_name':'action:TakeInHands','label':'Взять в руки','expect_ack':True,'timeout':20},{'id':'closeInventory','kind':'menu','menu':'close','timeout':10},{'id':'loadoutSettle','kind':'wait','seconds':.3,'timeout':4},snap('loadout',expect={'life':0,'money':22827,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2})]+road(100)
 A+=[snap('firingPose',expect={'life':0,'money':22827,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2}),snap('fireGate','b-moving'),{'id':'movingHit','kind':'weapon-action','action':'Fire','operation':shot,'aim_target':targetPoint,'aim_from':'firingPose','owner_nv_commit':True,'expect_result':1,'expect_shots_delta':1,'timeout':20,'expect':{'response.result':1,'response.shots_delta':1,'response.fresh_owner_nv':True}},{'id':'impact','kind':'wait','seconds':1.2,'timeout':4},snap('afterShot',expect={'life':0,'shots':1,'money':22827}),snap('targetRead','b-hit-read'),{'id':'healthyWeaponClearRejected','kind':'weapon-action','action':'ClearWeaponMalfunction','owner_nv_commit':True,'expect_result':2,'expect_shots_delta':0,'timeout':20,'expect':{'response.result':2,'response.fresh_owner_nv':True}},{'id':'sameFireReplay','kind':'weapon-action','action':'Fire','operation':shot,'aim_target':targetPoint,'aim_from':'firingPose','owner_nv_commit':True,'expect_result':1,'expect_shots_delta':0,'timeout':20,'expect':{'response.result':1,'response.shots_delta':0,'response.fresh_owner_nv':True}},snap('afterReplay',expect={'life':0,'shots':1,'money':22827}),snap('targetReplayRead','b-replay-read'),{'id':'view','kind':'capture','timeout':20}]
 save(D/'a.json',{'purpose':'devgame-s3-qa-v1','route_id':aroute,'steps':A});shooter=launch(1,'a');print('S5_NATIVE94_TWO_CLIENTS_STARTED',flush=True);reported=set();deadline=time.monotonic()+660
 while time.monotonic()<deadline:
  if 'a-ready' not in reported:
   obs=observed(logs['a'],'firingPose')
   if obs:emit('a-ready',obs[0]);reported.add('a-ready');print('S5_NATIVE94_BARRIER a-ready',flush=True)
  if 'a-ready' in reported and 'b-moving' not in reported:
   n=native(logs['b']);p=n/'status.json' if n else None
   if p and p.exists():
    raw=p.read_bytes();s=json.loads(raw);pos=s.get('current_position',{})
    if s.get('owner_public_id')==base[4]['snapshot']['public_id'] and s.get('life')==0 and 117<pos.get('x',0)<119.9 and abs(pos.get('z',0)+25)<.3:
     capture=D/'MOVING-TARGET.json';save(capture,s);emit('b-moving',capture);reported.add('b-moving');result['movementSnapshotSha256']=H(capture);print('S5_NATIVE94_BARRIER b-moving',flush=True)
   if observed(logs['b'],'advance') is not None:raise RuntimeError('MOVING_TARGET_WINDOW_MISSED')
  for name,label,id in [('hit-done','a','afterShot'),('b-hit-read','b','afterHit'),('replay-done','a','afterReplay'),('b-replay-read','b','afterReplay'),('a-view-done','a','view')]:
   obs=observed(logs[label],id)
   if obs and name not in reported:emit(name,obs[0]);reported.add(name);print('S5_NATIVE94_BARRIER '+name,flush=True)
  if any(p.poll() not in (None,0) for p in children):raise RuntimeError('NATIVE_CLIENT_FAILED')
  if all(p.poll() is not None for p in children):break
  time.sleep(.05)
 else:raise RuntimeError('COORDINATION_DEADLINE')
 assert len(reported)==7
 first=observed(logs['b'],'afterHit');last=observed(logs['b'],'afterReplay');assert first and last and first[1]['medical']['body_health']==last[1]['medical']['body_health'] and last[1]['life']==0 and sum(first[1]['medical']['body_health'])<sum(ready[1]['medical']['body_health'])-.01
 for label in ['a','b']:
  n=native(logs[label]);summary=json.loads((n/'summary.json').read_text());assert summary['route_complete'] and all(x['passed'] for x in summary['steps']) and summary['client']['lease_cleanup_confirmed'] and summary['client']['native_exit_code']==0
  result[label]={'directory':str(n),'summarySha256':H(n/'summary.json'),'steps':len(summary['steps'])}
 result['finished']=True;print('S5_NATIVE94_MOVING_HIT_REPLAY_OBSERVED_TYPED_AUDIT_AND_IMAGE_REVIEW_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z0-9_]{3,96}',str(error)) else type(error).__name__;print('S5_NATIVE94_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for p in children:
  if p.poll() is None:
   p.send_signal(signal.SIGINT)
   try:p.wait(timeout=45)
   except subprocess.TimeoutExpired:p.kill();p.wait(timeout=10)
 for stream in streams:stream.close()
 result['childExitCodes']=[p.returncode for p in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
