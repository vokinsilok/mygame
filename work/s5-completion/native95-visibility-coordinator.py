"""Two existing owners: visible body during ordinary turns, one ground shot and replay. No load or seeding."""
from pathlib import Path
import argparse,hashlib,json,os,re,signal,subprocess,time,uuid
R=Path('/Users/vokinsilok/DevGame');run='8c4c2a9ba40d4535a934201492d8239e'
p=argparse.ArgumentParser();p.add_argument('--attempt',default='r1');p.add_argument('--trace-operation-only',action='store_true');args=p.parse_args();assert re.fullmatch('[a-z0-9-]{1,16}',args.attempt)
aroute='s5_v95_actor1_visibility_'+args.attempt;broute='s5_v95_actor4_visibility_'+args.attempt
shot=str(uuid.uuid5(uuid.UUID(run),'native:1:'+aroute+':groundShot'))
if args.trace_operation_only:print(shot);raise SystemExit(0)
D=R/'work/s5-completion'/('native95-visibility-'+args.attempt);D.mkdir(mode=0o700,exist_ok=False);(D/'signals').mkdir(mode=0o700)
P=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private';I=R/'work/s5-completion/launcher-install95/INSTALL.json';install=json.loads(I.read_text());assert install['release']=='s5.0.0-dev-qa-r36' and Path(install['entrypoint']).is_file()
helper=R/'work/s5-completion/gameplay-probe95.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
base=json.loads((P.parent/'evidence/s5-native94-moving-hit-replay-conservation50.json').read_text())['current']
def save(p,value):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
def native(log):
 for line in log.read_text(errors='replace').splitlines():
  if line.startswith('S4 native evidence: '):
   n=Path(line.split(': ',1)[1]);assert n.parent==P and re.fullmatch('native-[0-9a-f]{32}',n.name) and not n.is_symlink();return n
 return None
def observed(log,id):
 n=native(log)
 if n is None:return None
 for line in log.read_text(errors='replace').splitlines():
  prefix='S4 native step: '+id+' '
  if line.startswith(prefix):
   name=line[len(prefix):];assert re.fullmatch(r'observed-[0-9]{4}\.json',name);q=n/name;return q,json.loads(q.read_text())
 return None
def emit(name,p):
 q=D/'signals'/(name+'.json')
 if not q.exists():save(q,{'purpose':'devgame-s5-coordination-v1','run_id':run,'name':name,'evidence_sha256':H(p)})
def snap(id,barrier=None,expect=None):
 s={'id':id,'kind':'snapshot','timeout':15}
 if barrier:s['wait_signal']={'name':barrier,'seconds':180}
 if expect:s['expect']=expect
 return s
def initial():return [{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':10}]
def move(id,x,z):return {'id':id,'kind':'move','x':x,'z':z,'tolerance':.06,'timeout':12}
def peerExpect(public,money):return {'life':0,'money':money,'shots':0,'clothing_projection.remote_players.0.public_id':public,'clothing_projection.remote_players.0.equipment_flags':28,'clothing_projection.remote_players.0.matching_renderers':6}
B=initial()+[snap('ready',expect={'life':0,'money':100000,'shots':0}),snap('moveGate','a-ready')]
for loop in range(2):
 for i,(x,z) in enumerate([(110.09,-24.4),(110.7,-24.4),(110.7,-25),(110.09,-25)]):B.append(move('turn'+str(loop)+'_'+str(i),x,z))
B+=[move('faceShooter',109.8,-25),snap('afterTurns',expect=peerExpect(base[1]['snapshot']['public_id'],100000)),snap('shooterViewGate','a-view-done'),{'id':'view','kind':'capture','timeout':20},snap('final',expect={'life':0,'money':100000,'shots':0})]
A=initial()+[move('faceTarget',100.2,-25),snap('ready',expect=peerExpect(base[4]['snapshot']['public_id'],22827)),snap('bothReady','b-ready')]
for i in range(8):
 A+=[{'id':'sampleWait'+str(i),'kind':'wait','seconds':.2,'timeout':4},snap('bodySample'+str(i),expect=peerExpect(base[4]['snapshot']['public_id'],22827))]
A+=[{'id':'movingView','kind':'capture','timeout':20},snap('firingPose',expect={'life':0,'money':22827,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2,'shots':0})]
aim={'x':.6,'y':-.8,'z':0}
A+=[{'id':'groundShot','kind':'weapon-action','action':'Fire','operation':shot,'aim':aim,'owner_nv_commit':True,'expect_result':1,'expect_shots_delta':1,'timeout':20,'expect':{'response.result':1,'response.shots_delta':1,'response.fresh_owner_nv':True}}, {'id':'settleShot','kind':'wait','seconds':.3,'timeout':4},snap('afterShot',expect={'life':0,'money':22827,'shots':1}),{'id':'healthyClearRejected','kind':'weapon-action','action':'ClearWeaponMalfunction','owner_nv_commit':True,'expect_result':2,'expect_shots_delta':0,'timeout':20,'expect':{'response.result':2,'response.fresh_owner_nv':True}},{'id':'sameFireReplay','kind':'weapon-action','action':'Fire','operation':shot,'aim':aim,'owner_nv_commit':True,'expect_result':1,'expect_shots_delta':0,'timeout':20,'expect':{'response.result':1,'response.shots_delta':0,'response.fresh_owner_nv':True}},snap('afterReplay',expect={'life':0,'money':22827,'shots':1}),{'id':'view','kind':'capture','timeout':20}]
save(D/'a.json',{'purpose':'devgame-s3-qa-v1','route_id':aroute,'steps':A});save(D/'b.json',{'purpose':'devgame-s3-qa-v1','route_id':broute,'steps':B})
children=[];streams=[];logs={};result={'scope':'TWO_OWNED_CLIENTS_BODY_VISIBILITY_TURNS_GROUND_SHOT_AND_REPLAY_NOT_LOAD','shotOperation':shot,'helperSha256':H(helper),'installSha256':H(I),'finished':False}
def launch(ordinal,label):
 q=D/(label+'.log');fd=os.open(q,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600);stream=os.fdopen(fd,'w');streams.append(stream);logs[label]=q
 child=subprocess.Popen(['python3',str(helper),'--run','t4-world-migration-r1','--ordinal',str(ordinal),'--client',install['entrypoint'],'--route',str(D/(label+'.json')),'--seconds','300'],cwd=R,stdout=stream,stderr=subprocess.STDOUT);children.append(child);return child
try:
 target=launch(4,'b');deadline=time.monotonic()+80
 while time.monotonic()<deadline:
  obs=observed(logs['b'],'ready')
  if obs:break
  if target.poll() is not None:raise RuntimeError('TARGET_BEFORE_READY_FAILED')
  time.sleep(.1)
 else:raise RuntimeError('TARGET_READY_DEADLINE')
 assert obs[1]['owner_public_id']==base[4]['snapshot']['public_id'] and 109<obs[1]['current_position']['x']<111
 emit('b-ready',obs[0]);shooter=launch(1,'a');print('S5_NATIVE95_TWO_CLIENTS_STARTED',flush=True);reported=set();deadline=time.monotonic()+330
 while time.monotonic()<deadline:
  for name,id in [('a-ready','ready'),('a-view-done','view')]:
   obs=observed(logs['a'],id)
   if obs and name not in reported:emit(name,obs[0]);reported.add(name);print('S5_NATIVE95_BARRIER '+name,flush=True)
  if any(c.poll() not in (None,0) for c in children):raise RuntimeError('NATIVE_CLIENT_FAILED')
  if all(c.poll() is not None for c in children):break
  time.sleep(.1)
 else:raise RuntimeError('COORDINATION_DEADLINE')
 assert len(reported)==2
 for label in ['a','b']:
  n=native(logs[label]);s=json.loads((n/'summary.json').read_text());assert s['route_complete'] and all(x['passed'] for x in s['steps']) and s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
  result[label]={'directory':str(n),'summarySha256':H(n/'summary.json'),'steps':len(s['steps'])}
 result['finished']=True;print('S5_NATIVE95_ROUTES_COMPLETE_IMAGE_AND_TYPED_AUDIT_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z0-9_]{3,96}',str(error)) else type(error).__name__;print('S5_NATIVE95_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for child in children:
  if child.poll() is None:
   child.send_signal(signal.SIGINT)
   try:child.wait(timeout=45)
   except subprocess.TimeoutExpired:child.kill();child.wait(timeout=10)
 for stream in streams:stream.close()
 result['childExitCodes']=[c.returncode for c in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
