"""Two existing owners: public K1/M700 carry model switches and detached body. Ordinary owner4 food/water use, no shots or purchases."""
from pathlib import Path
import argparse,hashlib,json,os,re,signal,subprocess,time,uuid
R=Path('/Users/vokinsilok/DevGame');run='8c4c2a9ba40d4535a934201492d8239e'
p=argparse.ArgumentParser();p.add_argument('--attempt',default='r1');p.add_argument('--trace-operation-only',action='store_true');args=p.parse_args();assert re.fullmatch('[a-z0-9-]{1,16}',args.attempt)
aroute='s5_v98_actor1_visibility_'+args.attempt;broute='s5_v98_actor4_visibility_'+args.attempt
shot=str(uuid.uuid5(uuid.UUID(run),'native:1:'+aroute+':groundShot'))
if args.trace_operation_only:print(shot);raise SystemExit(0)
D=R/'work/s5-completion'/('native98-held-weapon-'+args.attempt);D.mkdir(mode=0o700,exist_ok=False);(D/'signals').mkdir(mode=0o700)
P=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private';I=R/'work/s5-completion/launcher-install98/INSTALL.json';install=json.loads(I.read_text());assert install['release']=='s5.0.0-dev-qa-r39' and Path(install['entrypoint']).is_file()
helper=R/'work/s5-completion/gameplay-probe98.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
base=json.loads((P.parent/'evidence/s5-native97-connected-detached-physical-body-conservation50.json').read_text())['current']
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
def peerExpect(public,money):return {'life':0,'money':money,'shots':0,'clothing_projection.remote_players.0.public_id':public,'clothing_projection.remote_players.0.equipment_flags':284,'clothing_projection.remote_players.0.matching_renderers':6}
operations=[]
def item(ordinal,id,action,uid):
 route=aroute if ordinal==1 else broute
 op=str(uuid.uuid5(uuid.UUID(run),'native:'+str(ordinal)+':'+route+':'+id))
 operations.append({'ownerOrdinal':ordinal,'step':id,'action':action,'item':uid,'operation':op})
 return {'id':id,'kind':'item-action','action':action,'item':uid,'operation':op,'timeout':25,'expect':{'response.ack_observed':True,'response.result':1,'shots':0}}
def capture(id):return {'id':id,'kind':'capture','timeout':20}
def weaponExpect(public,type):
 e=peerExpect(public,100000);e['clothing_projection.remote_players.0.equipment_flags']=28+(256 if type==1 else 512)
 for k,v in [('public_template',type),('shown_template',type),('visible',True)]:e['clothing_projection.remote_players.0.held_weapon.'+k]=v
 return e
food=next(i['uid']for i in base[4]['snapshot']['items']if i['template']=='Food')
water=next(i['uid']for i in base[4]['snapshot']['items']if i['template']=='Water')
k1a=next(i['uid']for i in base[1]['snapshot']['items']if i['template']=='Rifle')
k1b=next(i['uid']for i in base[4]['snapshot']['items']if i['template']=='Rifle')
m700=next(i['uid']for i in base[1]['snapshot']['items']if i['template']=='M700')
B=initial()+[item(4,'takeFood','Hands',food),item(4,'eatFood','Use',food),item(4,'takeWater','Hands',water),item(4,'drinkWater','Use',water),item(4,'restoreK1','Hands',k1b),snap('ready',expect={'life':0,'money':100000,'shots':0,'weapon_template':1}),snap('moveGate','a-ready'),move('faceShooter',109.8,-25),snap('k1Seen',expect=weaponExpect(base[1]['snapshot']['public_id'],1)),capture('k1View'),snap('m700Gate','a-m700'),{'id':'m700Settle','kind':'wait','seconds':.8,'timeout':4},snap('m700Seen',expect=weaponExpect(base[1]['snapshot']['public_id'],30)),capture('m700View'),snap('restoreGate','a-restored'),{'id':'restoreSettle','kind':'wait','seconds':.8,'timeout':4},snap('restoredSeen',expect=weaponExpect(base[1]['snapshot']['public_id'],1)),capture('restoredView'),snap('exitGate','a-exited'),{'id':'detachSettle','kind':'wait','seconds':.8,'timeout':4},snap('detachedSeen',expect=weaponExpect(base[1]['snapshot']['public_id'],1)),capture('detachedView'),snap('final',expect={'life':0,'money':100000,'shots':0,'weapon_template':1})]
A=initial()+[move('stepBackForFacing',99.8,-25),move('faceTarget',100.2,-25),snap('ready',expect=peerExpect(base[4]['snapshot']['public_id'],22827)),snap('bothReady','b-ready'),capture('k1OwnerView'),snap('k1ObservedGate','b-k1-seen'),item(1,'takeM700','Hands',m700),snap('m700Ready',expect={'life':0,'money':22827,'weapon_template':30,'shots':0}),snap('m700ObservedGate','b-m700-seen'),capture('m700OwnerView'),item(1,'restoreK1','Hands',k1a),snap('k1Restored',expect={'life':0,'money':22827,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2,'shots':0}),snap('restoreObservedGate','b-restored'),capture('finalView')]
save(D/'a.json',{'purpose':'devgame-s3-qa-v1','route_id':aroute,'steps':A});save(D/'b.json',{'purpose':'devgame-s3-qa-v1','route_id':broute,'steps':B})
children=[];streams=[];logs={};result={'scope':'TWO_OWNED_CLIENTS_PUBLIC_HELD_K1_M700_AND_DETACHED_BODY_WITH_ORDINARY_FOOD_WATER_NOT_LOAD','newShotsRequested':False,'ordinaryNutritionUseRequested':True,'operations':operations,'helperSha256':H(helper),'installSha256':H(I),'finished':False}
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
 emit('b-ready',obs[0]);time.sleep(2);shooter=launch(1,'a');print('S5_NATIVE98_TWO_CLIENTS_STARTED',flush=True);reported=set();deadline=time.monotonic()+330
 while time.monotonic()<deadline:
  for name,id in [('a-ready','ready'),('a-m700','m700Ready'),('a-restored','k1Restored')]:
   obs=observed(logs['a'],id)
   if obs and name not in reported:emit(name,obs[0]);reported.add(name);print('S5_NATIVE98_BARRIER '+name,flush=True)
  for name,id in [('b-k1-seen','k1View'),('b-m700-seen','m700View'),('b-restored','restoredView')]:
   obs=observed(logs['b'],id)
   if obs and name not in reported:emit(name,obs[0]);reported.add(name);print('S5_NATIVE98_BARRIER '+name,flush=True)
  if shooter.poll()==0 and 'a-exited' not in reported:
   n=native(logs['a']);summary=json.loads((n/'summary.json').read_text());assert summary['route_complete'] and summary['client']['lease_cleanup_confirmed'] and summary['client']['native_exit_code']==0
   q=D/'A-PROCESS-EXIT.json';save(q,{'nativeSummarySha256':H(n/'summary.json'),'processExitCode':0,'leaseCleanupConfirmed':True,'nativeExitCode':0,'observedUnixSeconds':time.time()});emit('a-exited',q);reported.add('a-exited');result['aExitProofSha256']=H(q);print('S5_NATIVE98_BARRIER a-exited',flush=True)
  if any(c.poll() not in (None,0) for c in children):raise RuntimeError('NATIVE_CLIENT_FAILED')
  if all(c.poll() is not None for c in children):break
  time.sleep(.1)
 else:raise RuntimeError('COORDINATION_DEADLINE')
 assert len(reported)==7
 for label in ['a','b']:
  n=native(logs[label]);s=json.loads((n/'summary.json').read_text());assert s['route_complete'] and all(x['passed'] for x in s['steps']) and s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
  result[label]={'directory':str(n),'summarySha256':H(n/'summary.json'),'steps':len(s['steps'])}
 result['finished']=True;print('S5_NATIVE98_ROUTES_COMPLETE_IMAGE_AND_TYPED_AUDIT_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z0-9_]{3,97}',str(error)) else type(error).__name__;print('S5_NATIVE98_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for child in children:
  if child.poll() is None:
   child.send_signal(signal.SIGINT)
   try:child.wait(timeout=45)
   except subprocess.TimeoutExpired:child.kill();child.wait(timeout=10)
 for stream in streams:stream.close()
 result['childExitCodes']=[c.returncode for c in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
