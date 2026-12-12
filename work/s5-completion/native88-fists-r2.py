"""Two owned native clients, ordinary walking/UI, authoritative fist hit/miss/replay."""
from pathlib import Path
import hashlib,json,math,os,re,signal,subprocess,time,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native88-fists-r2';D.mkdir(mode=0o700);(D/'signals').mkdir(mode=0o700)
P=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private';run='8c4c2a9ba40d4535a934201492d8239e';I=R/'work/s5-completion/launcher-install88/INSTALL.json';install=json.loads(I.read_text());assert install['release']=='s5.0.0-dev-qa-r30';helper=R/'work/s5-completion/gameplay-probe88.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
def observation(log,id):
 lines=log.read_text(errors='replace').splitlines();dirs=[x.split(': ',1)[1] for x in lines if x.startswith('S4 native evidence: ')];steps=[x.split(' ')[-1] for x in lines if x.startswith('S4 native step: '+id+' ')]
 if not dirs or not steps:return None
 n=Path(dirs[-1]);assert n.parent==P and re.fullmatch('native-[0-9a-f]{32}',n.name) and not n.is_symlink();p=n/steps[-1];assert re.fullmatch('observed-[0-9]{4}.json',p.name);return p,json.loads(p.read_text())
def emit(name,obs):
 p=D/'signals'/(name+'.json')
 if not p.exists():save(p,{'purpose':'devgame-s5-coordination-v1','run_id':run,'name':name,'evidence_sha256':H(obs[0])})
def snap(id,barrier=None,expect=None):
 s={'id':id,'kind':'snapshot','timeout':10}
 if barrier:s['wait_signal']={'name':barrier,'seconds':300}
 if expect:s['expect']=expect
 return s
base=json.loads((R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native86-respawn-exact-conservation50.json').read_text())['current']
guide=D.parent/'native88-guide-r2/native.log';g=observation(guide,'afterGuide');assert g is not None and g[1]['life']==0;startB=g[1]['current_position'];assert abs(startB['x'])<60 and abs(startB['z'])<60
routeA='s5_v88_fists_a_r2';routeB='s5_v88_fists_b_r2';op=str(uuid.uuid5(uuid.UUID(run),'native:0:'+routeA+':hit'))
def route(ordinal,start,end,rid):
 rifle=next(x['uid'] for x in base[ordinal]['snapshot']['items'] if x['template']=='Rifle');s=[{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':5},{'id':'inventory','kind':'menu','menu':'inventory','timeout':5},{'id':'selectRifle','kind':'ui-button','button_name':'item:'+rifle,'label':'Карабин К-1','timeout':10},{'id':'stow','kind':'ui-button','button_name':'action:StowHands','label':'Убрать из рук','expect_ack':True,'timeout':20},{'id':'closeInventory','kind':'menu','menu':'close','timeout':5},{'id':'handsSettle','kind':'wait','seconds':1,'timeout':4},snap('freeHands',expect={'weapon_template':0,'melee_motion.owner_rig_ready':True,'melee_motion.owner_visible':True})]
 # Approach from the side so the final movement establishes actual facing.
 intermediate=(end[0]-2 if ordinal==0 else end[0]+2,end[1]);s=s[:2]+s[6:];distance=math.hypot(intermediate[0]-start[0],intermediate[1]-start[1]);count=math.ceil(distance/39)
 for n in range(1,count+1):
  t=n/count;s.append({'id':'walk'+str(n),'kind':'move','x':start[0]+(intermediate[0]-start[0])*t,'z':start[1]+(intermediate[1]-start[1])*t,'tolerance':.3,'sprint':True,'timeout':30})
 s.append({'id':'face','kind':'move','x':end[0],'z':end[1],'tolerance':.05,'timeout':10});s.append(snap('ready',expect={'life':0,'weapon_template':0,'melee_motion.owner_visible':True}))
 return s
A=route(0,(191.59964,122.136086),(249.05,100),routeA);B=route(2,(124.741676,90.92269),(250,100),routeB)
A += [snap('bothReady','b-ready'),{'id':'hit','kind':'item-action','action':'Melee','operation':op,'melee_owner_commit':True,'timeout':20,'expect':{'response.result':1,'response.fresh_owner_ack':True,'response.impact_commit_owner_result':True}},{'id':'hitView','kind':'capture','timeout':15},snap('afterHit'),snap('targetRead','b-hit-read'),{'id':'backOff','kind':'move','x':242,'z':100,'tolerance':.1,'timeout':12},{'id':'miss','kind':'item-action','action':'Melee','melee_owner_commit':True,'allow_error':True,'timeout':15,'expect':{'response.result':2,'response.fresh_owner_ack':True,'response.impact_commit_owner_result':False}},{'id':'returnToRange','kind':'move','x':249.05,'z':100,'tolerance':.05,'timeout':12},{'id':'sameHitReplay','kind':'item-action','action':'Melee','operation':op,'melee_owner_commit':True,'timeout':20,'expect':{'response.result':1,'response.fresh_owner_ack':True,'response.impact_commit_owner_result':True}},snap('afterReplay'),snap('targetReplayRead','b-replay-read'),{'id':'finalView','kind':'capture','timeout':15}]
B += [snap('afterHit','hit-done',{'life':0,'medical.body_health.2':{'$lte':68}}),{'id':'hitView','kind':'capture','timeout':15},snap('afterReplay','replay-done',{'life':0,'medical.body_health.2':{'$lte':68}}),{'id':'remoteView','kind':'capture','timeout':15}]
for label,rid,steps in [('a',routeA,A),('b',routeB,B)]:save(D/(label+'.json'),{'purpose':'devgame-s3-qa-v1','route_id':rid,'steps':steps})
children=[];streams=[];logs={};result={'scope':'TWO_OWNED_CLIENTS_FUNCTIONAL_NOT_LOAD','hitOperation':op,'helperSha256':H(helper),'installSha256':H(I),'finished':False}
try:
 for ordinal,label in [(2,'b'),(0,'a')]:
  log=D/(label+'.log');fd=os.open(log,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600);stream=os.fdopen(fd,'w');streams.append(stream);logs[label]=log;children.append(subprocess.Popen(['python3',str(helper),'--run','t4-world-migration-r1','--ordinal',str(ordinal),'--client',install['entrypoint'],'--route',str(D/(label+'.json')),'--seconds','1000'],cwd=R,stdout=stream,stderr=subprocess.STDOUT))
 print('S5_NATIVE88_TWO_CLIENT_FISTS_STARTED',flush=True);until=time.monotonic()+1040;reported=set()
 while time.monotonic()<until:
  for name,label,step in [('b-ready','b','ready'),('hit-done','a','afterHit'),('b-hit-read','b','afterHit'),('replay-done','a','afterReplay'),('b-replay-read','b','afterReplay')]:
   obs=observation(logs[label],step)
   if obs is not None and name not in reported:
    emit(name,obs);reported.add(name);print('S5_NATIVE88_BARRIER '+name,flush=True)
  for proc in children:
   if proc.poll() not in (None,0):raise RuntimeError('NATIVE_CLIENT_FAILED')
  if all(p.poll() is not None for p in children):break
  time.sleep(.1)
 else:raise RuntimeError('COORDINATION_DEADLINE')
 assert len(reported)==5
 for label in ('a','b'):
  before=observation(logs[label],'ready');after=observation(logs[label],'afterReplay');assert before and after
  x,y=before[1],after[1];assert x['inventory']==y['inventory'] and x['money']==y['money'] and y['life']==0
  if label=='b':
   assert x['medical']['body_health']==[40.0,100.0,80.0,60.0,60.0,80.0,80.0];assert y['medical']['body_health']==[40.0,100.0,68.0,60.0,60.0,80.0,80.0];assert x['medical']['body_bleeding']==y['medical']['body_bleeding']
  result[label]={'beforeSha256':H(before[0]),'afterSha256':H(after[0]),'directory':str(after[0].parent)}
 result['finished']=True;print('S5_NATIVE88_FIST_HIT_MISS_REPLAY_OBSERVED_REVIEW_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z_]{3,96}',str(error)) else type(error).__name__;print('S5_NATIVE88_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for proc in children:
  if proc.poll() is None:
   proc.send_signal(signal.SIGINT)
   try:proc.wait(timeout=45)
   except subprocess.TimeoutExpired:proc.kill();proc.wait(timeout=10)
 for stream in streams:stream.close()
 result['childExitCodes']=[p.returncode for p in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
