"""Two owned clients: ordinary PvP death, real respawn delay, native NLR warning and detach sanction."""
from pathlib import Path
import hashlib,importlib.util,json,math,os,re,signal,subprocess,time
R=Path('/Users/vokinsilok/DevGame');spec=importlib.util.spec_from_file_location('r',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');D=R/'work/s5-completion/native88-nlr-r1';D.mkdir(mode=0o700);(D/'signals').mkdir(mode=0o700);P=rec.iso.run_path(v['run'])/'private';install=R/'work/s5-completion/launcher-install88/INSTALL.json';I=json.loads(install.read_text());assert I['release']=='s5.0.0-dev-qa-r30';helper=R/'work/s5-completion/gameplay-probe88.py';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();base=json.loads((rec.iso.run_path(v['run'])/'evidence/s5-native88-guide-fists-conservation50.json').read_text())['current'];account=base[2]['account_id']
def save(p,value):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
def observation(log,id):
 lines=log.read_text(errors='replace').splitlines();dirs=[x.split(': ',1)[1] for x in lines if x.startswith('S4 native evidence: ')];steps=[x.split(' ')[-1] for x in lines if x.startswith('S4 native step: '+id+' ')]
 if not dirs or not steps:return None
 n=Path(dirs[-1]);assert n.parent==P and re.fullmatch('native-[0-9a-f]{32}',n.name) and not n.is_symlink();p=n/steps[-1];assert re.fullmatch('observed-[0-9]{4}.json',p.name);return p,json.loads(p.read_text())
def emit(name,obs):save(D/'signals'/(name+'.json'),{'purpose':'devgame-s5-coordination-v1','run_id':v['run_id'],'name':name,'evidence_sha256':H(obs[0])})
def snap(id,barrier=None,expect=None):
 s={'id':id,'kind':'snapshot','timeout':8}
 if barrier:s['wait_signal']={'name':barrier,'seconds':300}
 if expect:s['expect']=expect
 return s
start=[{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':5}]
def path(ordinal,x,z):
 p=base[ordinal]['snapshot']['position'];count=math.ceil(math.hypot(x-p['x'],z-p['z'])/38);return [{'id':'walk'+str(n),'kind':'move','x':p['x']+(x-p['x'])*n/count,'z':p['z']+(z-p['z'])*n/count,'tolerance':.3,'timeout':30} for n in range(1,count+1)]
B=start+path(2,400,-25)+[snap('stationary',expect={'life':0,'money':94800}),snap('ordinaryDeath','shot-done',{'life':2,'money':90060}),{'id':'deathView','kind':'capture','timeout':15},{'id':'respawnCamp','kind':'request','action':'spawn-select','args':{'point':'camp','kit':'base'},'delay_after':{'step':'ordinaryDeath','seconds':181},'retry_busy':True,'timeout':30},{'id':'newBodySettle','kind':'wait','seconds':3,'timeout':6},snap('newBody',expect={'life':0,'money':90060}),{'id':'ownerMap','kind':'request','action':'view','args':{},'timeout':30},{'id':'outside1','kind':'move','x':35,'z':-25,'tolerance':.3,'timeout':20},{'id':'outside2','kind':'move','x':70,'z':-25,'tolerance':.3,'timeout':20},{'id':'outsideBoundary','kind':'move','x':94,'z':-25,'tolerance':.15,'timeout':15},snap('beforeNlr',expect={'life':0,'money':90060}),{'id':'enterOwnNlr','kind':'move','x':103,'z':-25,'tolerance':.15,'timeout':10},snap('warningState',expect={'life':0,'money':90060}),{'id':'warningView','kind':'capture','timeout':8}]
save(D/'b.json',{'purpose':'devgame-s3-qa-v1','route_id':'s5_v88_nlr_b_r1','capture_warning_first_repaint':True,'steps':B});children=[];streams=[];result={'scope':'TWO_OWNED_CLIENTS_DEATH_RESPAWN_NLR_FUNCTIONAL_NOT_LOAD','installSha256':H(install),'helperSha256':H(helper),'finished':False}
def launch(ordinal,label,seconds):
 log=D/(label+'.log');fd=os.open(log,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600);stream=os.fdopen(fd,'w');streams.append(stream);proc=subprocess.Popen(['python3',str(helper),'--run',v['run'],'--ordinal',str(ordinal),'--client',I['entrypoint'],'--route',str(D/(label+'.json')),'--seconds',str(seconds)],cwd=R,stdout=stream,stderr=subprocess.STDOUT);children.append(proc);return proc,log
try:
 bp,blog=launch(2,'b',850);until=time.monotonic()+180;target=None
 while time.monotonic()<until:
  target=observation(blog,'stationary')
  if target:break
  if bp.poll() is not None:raise RuntimeError('TARGET_APPROACH_FAILED')
  time.sleep(.1)
 if not target:raise RuntimeError('TARGET_APPROACH_DEADLINE')
 assert target[1]['life']==0 and abs(target[1]['current_position']['x']-400)<.4 and abs(target[1]['current_position']['z']+25)<.4
 eye=dict(target[1]['owner_aim_projection']['server_eye_position']);eye['y']+=.08;rifle=next(i['uid'] for i in base[0]['snapshot']['items'] if i['template']=='Rifle')
 A=start+[{'id':'takeRifle','kind':'item-action','action':'Hands','item':rifle,'timeout':20}]+path(0,393,-25)+[{'id':'faceTarget','kind':'move','x':394,'z':-25,'tolerance':.1,'timeout':8},snap('firingPose',expect={'life':0,'money':99393,'weapon_template':1,'weapon_bolt':1,'weapon_chamber':2}),{'id':'headHit','kind':'weapon-action','action':'Fire','aim_target':eye,'aim_from':'firingPose','owner_nv_commit':True,'expect_result':1,'expect_shots_delta':1,'timeout':20,'expect':{'response.result':1,'response.shots_delta':1,'response.fresh_owner_nv':True}},{'id':'impact','kind':'wait','seconds':1.2,'timeout':4},snap('afterShot',expect={'life':0,'money':99393}),{'id':'deadRemoteView','kind':'capture','timeout':15}]
 save(D/'a.json',{'purpose':'devgame-s3-qa-v1','route_id':'s5_v88_nlr_a_r1','steps':A});ap,alog=launch(0,'a',240);print('S5_NATIVE88_NLR_TWO_CLIENTS_STARTED',flush=True);result['targetStationarySha256']=H(target[0]);shot=False;warning=False;until=time.monotonic()+720
 while time.monotonic()<until:
  obs=observation(alog,'afterShot')
  if obs and not shot:emit('shot-done',obs);shot=True;print('S5_NATIVE88_NLR_SHOT_OBSERVED',flush=True)
  warn=observation(blog,'warningState')
  if warn and not warning:
   life=rec.fixture(v,['inspect-life','--account-id',account],time.monotonic()+20);save(D/'warning-life.json',life);result['warningLifeSha256']=H(D/'warning-life.json');warning=True;print('S5_NATIVE88_NLR_WARNING_OBSERVED',flush=True)
  if ap.poll() not in (None,0):raise RuntimeError('SHOOTER_NATIVE_FAILED')
  if bp.poll() is not None:break
  time.sleep(.1)
 else:raise RuntimeError('TARGET_LIFE_ROUTE_DEADLINE')
 if bp.returncode:raise RuntimeError('TARGET_LIFE_NATIVE_FAILED')
 assert warning and shot
 until=time.monotonic()+30
 while time.monotonic()<until:
  life=rec.fixture(v,['inspect-life','--account-id',account],time.monotonic()+20)
  if life.get('ban') and not life['ban']['tombstone']:
   save(D/'after-nlr-ban-life.json',life);result['afterBanLifeSha256']=H(D/'after-nlr-ban-life.json');break
  time.sleep(.5)
 else:raise RuntimeError('DETACH_NLR_BAN_NOT_OBSERVED')
 assert life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
 result['finished']=True;print('S5_NATIVE88_NLR_DEATH_RESPAWN_WARNING_DETACH_BAN_OBSERVED_REVIEW_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z_]{3,96}',str(error)) else type(error).__name__;print('S5_NATIVE88_NLR_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for proc in children:
  if proc.poll() is None:
   proc.send_signal(signal.SIGINT)
   try:proc.wait(timeout=45)
   except subprocess.TimeoutExpired:proc.kill();proc.wait(timeout=10)
 for stream in streams:stream.close()
 result['childExitCodes']=[p.returncode for p in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
