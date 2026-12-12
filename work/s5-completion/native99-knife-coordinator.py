"""Two existing owners: normal knife unsheath/take/miss/frames/restore/sheath. No shots, purchases or fixture writes."""
from pathlib import Path
import argparse,hashlib,json,os,re,signal,subprocess,time,uuid
R=Path('/Users/vokinsilok/DevGame');run='8c4c2a9ba40d4535a934201492d8239e'
p=argparse.ArgumentParser();p.add_argument('--attempt',choices=['r1'],default='r1');p.add_argument('--trace-operation-only',action='store_true');args=p.parse_args();assert re.fullmatch('[a-z0-9-]{1,16}',args.attempt)
aroute='s5_v99_actor1_knife_'+args.attempt;broute='s5_v99_actor4_knife_'+args.attempt
shot=str(uuid.uuid5(uuid.UUID(run),'native:1:'+aroute+':groundShot'))
if args.trace_operation_only:print(shot);raise SystemExit(0)
D=R/'work/s5-completion'/('native99-knife-'+args.attempt);D.mkdir(mode=0o700,exist_ok=False);(D/'signals').mkdir(mode=0o700)
P=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private';I=R/'work/s5-completion/launcher-install99/INSTALL.json';install=json.loads(I.read_text());assert install['release']=='s5.0.0-dev-qa-r40' and Path(install['entrypoint']).is_file()
helper=R/'work/s5-completion/gameplay-probe99.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
base=json.loads((P.parent/'evidence/s5-gui98-login-launch-continue-stop-conservation50.json').read_text())['current']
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
 e=peerExpect(public,100000);e['owner_aim_projection.camera_forward.x']={'$lte':-.98};e['clothing_projection.remote_players.0.equipment_flags']=28+(256 if type==1 else 512)
 for k,v in [('public_template',type),('shown_template',type),('visible',True)]:e['clothing_projection.remote_players.0.held_weapon.'+k]=v
 return e
k1a=next(i['uid']for i in base[1]['snapshot']['items']if i['template']=='Rifle')
k1b=next(i['uid']for i in base[4]['snapshot']['items']if i['template']=='Rifle')
m700=next(i['uid']for i in base[1]['snapshot']['items']if i['template']=='M700')
knifeA=next(i['uid']for i in base[1]['snapshot']['items']if i['template']=='Knife')
def ui(id,name,label,ack=False):
 return {'id':id,'kind':'ui-button','button_name':name,'label':label,'expect_ack':ack,'timeout':25}
def menu(id,value):return {'id':id,'kind':'menu','menu':value,'timeout':10}
def wait(id,seconds):return {'id':id,'kind':'wait','seconds':seconds,'timeout':5}
def knifeExpect():
 e=peerExpect(base[1]['snapshot']['public_id'],100000);e['clothing_projection.remote_players.0.equipment_flags']=1052;e['owner_aim_projection.camera_forward.x']={'$lte':-.98}
 e['clothing_projection.remote_players.0.knife.public_held']=True;e['clothing_projection.remote_players.0.knife.visible']=True;e['clothing_projection.remote_players.0.held_weapon.visible']=False
 return e
B=initial()+[snap('ready',expect={'life':0,'money':100000,'shots':0,'weapon_template':1}),snap('moveGate','a-ready'),move('stepForFacing',103.9,-25),move('faceKnifeOwner',103.5,-25),wait('baseSettle',.8),snap('baseSeen',expect=weaponExpect(base[1]['snapshot']['public_id'],1)),capture('baseView'),snap('knifeGate','a-knife'),wait('knifeSettle',.5),snap('knifeSeen',expect=knifeExpect()),capture('knifeView'),snap('restoreGate','a-restored'),wait('restoreSettle',.8),snap('restoredSeen',expect=weaponExpect(base[1]['snapshot']['public_id'],1)),capture('restoredView'),snap('exitGate','a-exited'),wait('detachSettle',.8),snap('detachedSeen',expect=weaponExpect(base[1]['snapshot']['public_id'],1)),capture('detachedView'),snap('final',expect={'life':0,'money':100000,'shots':0,'weapon_template':1})]
miss=str(uuid.uuid5(uuid.UUID(run),'native:1:'+aroute+':airKnife'))
A=initial()+[move('stepBackForFacing',99.8,-25),move('faceObserver',100.2,-25),snap('ready',expect=peerExpect(base[4]['snapshot']['public_id'],22827)),snap('baseObservedGate','b-base-seen'),menu('inventory','inventory'),ui('selectKnife','item:'+knifeA,'Нож'),ui('unsheathKnife','action:Unequip','Снять',True),ui('takeKnife','action:TakeInHands','Взять в руки',True),menu('closeInventory','close'),wait('knifePoseSettle',.6),snap('knifeReady',expect={'life':0,'money':22827,'weapon_template':0,'knife_projection.visible':True,'knife_projection.public_held':True,'shots':0}),capture('knifeOwnerView'),snap('knifeObservedGate','b-knife-seen'),{'id':'airKnife','kind':'item-action','action':'Melee','operation':miss,'melee_owner_commit':True,'allow_error':True,'timeout':20,'expect':{'response.result':2,'response.fresh_owner_ack':True,'response.impact_commit_owner_result':False,'melee_motion.style':2,'knife_projection.visible':True}},capture('knifeStrikeView'),wait('strikeSettle',.15),capture('knifeLateView'),menu('restoreInventory','inventory'),ui('selectK1','item:'+k1a,'Карабин К-1'),ui('restoreK1','action:TakeInHands','Взять в руки',True),ui('selectKnifeForSheath','item:'+knifeA,'Нож'),ui('sheathKnife','action:Equip','Надеть / закрепить',True),menu('closeRestoredInventory','close'),snap('k1Restored',expect={'life':0,'money':22827,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2,'knife_projection.visible':False,'shots':0}),capture('finalView'),snap('restoreObservedGate','b-restored')]
save(D/'a.json',{'purpose':'devgame-s3-qa-v1','route_id':aroute,'steps':A});save(D/'b.json',{'purpose':'devgame-s3-qa-v1','route_id':broute,'steps':B})
children=[];streams=[];logs={};result={'scope':'TWO_OWNED_CLIENTS_EXISTING_KNIFE_UNSHEATH_HANDS_MISS_FRAMES_RESTORE_SHEATH_NOT_LOAD','newShotsRequested':False,'ordinaryNutritionUseRequested':False,'priorNutritionProof':'s5-gui98-login-launch-continue-stop-conservation50.json','operations':operations,'uiReceiptSteps':['unsheathKnife','takeKnife','restoreK1','sheathKnife'],'missOperation':miss,'helperSha256':H(helper),'installSha256':H(I),'finished':False}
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
 emit('b-ready',obs[0]);time.sleep(2);shooter=launch(1,'a');print('S5_NATIVE99_TWO_CLIENTS_STARTED',flush=True);reported=set();deadline=time.monotonic()+330
 while time.monotonic()<deadline:
  for name,id in [('a-ready','ready'),('a-knife','knifeReady'),('a-restored','k1Restored')]:
   obs=observed(logs['a'],id)
   if obs and name not in reported:emit(name,obs[0]);reported.add(name);print('S5_NATIVE99_BARRIER '+name,flush=True)
  for name,id in [('b-base-seen','baseView'),('b-knife-seen','knifeView'),('b-restored','restoredView')]:
   obs=observed(logs['b'],id)
   if obs and name not in reported:emit(name,obs[0]);reported.add(name);print('S5_NATIVE99_BARRIER '+name,flush=True)
  if shooter.poll()==0 and 'a-exited' not in reported:
   n=native(logs['a']);summary=json.loads((n/'summary.json').read_text());assert summary['route_complete'] and summary['client']['lease_cleanup_confirmed'] and summary['client']['native_exit_code']==0
   q=D/'A-PROCESS-EXIT.json';save(q,{'nativeSummarySha256':H(n/'summary.json'),'processExitCode':0,'leaseCleanupConfirmed':True,'nativeExitCode':0,'observedUnixSeconds':time.time()});emit('a-exited',q);reported.add('a-exited');result['aExitProofSha256']=H(q);print('S5_NATIVE99_BARRIER a-exited',flush=True)
  if any(c.poll() not in (None,0) for c in children):raise RuntimeError('NATIVE_CLIENT_FAILED')
  if all(c.poll() is not None for c in children):break
  time.sleep(.1)
 else:raise RuntimeError('COORDINATION_DEADLINE')
 assert len(reported)==7
 for label in ['a','b']:
  n=native(logs[label]);s=json.loads((n/'summary.json').read_text());assert s['route_complete'] and all(x['passed'] for x in s['steps']) and s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
  result[label]={'directory':str(n),'summarySha256':H(n/'summary.json'),'steps':len(s['steps'])}
 result['finished']=True;print('S5_NATIVE99_ROUTES_COMPLETE_IMAGE_AND_TYPED_AUDIT_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z0-9_]{3,97}',str(error)) else type(error).__name__;print('S5_NATIVE99_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for child in children:
  if child.poll() is None:
   child.send_signal(signal.SIGINT)
   try:child.wait(timeout=45)
   except subprocess.TimeoutExpired:child.kill();child.wait(timeout=10)
 for stream in streams:stream.close()
 result['childExitCodes']=[c.returncode for c in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
