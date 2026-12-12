"""One coherent local world; at most two clients, normal buys and owned inputs, no fixture writes."""
from pathlib import Path
import hashlib,importlib.util,json,os,signal,subprocess,time
R=Path('/Users/vokinsilok/DevGame');ROOT=R/'work/s5-completion';D=ROOT/'native102-coordinator-r2';H=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest();read=lambda p:json.loads(p.read_text())
unlock=ROOT/'s9-102/MAC-UNLOCK-CONFIRMED.json'
assert unlock.is_file()and read(unlock).get('explicitUserReplyConfirmed')is True,'REQUIRED_USER_MAC_UNLOCK_PENDING'
assert not (ROOT/'native102-s9-r1/native.log').exists()and not (ROOT/'native102-s9-observer-r1/native.log').exists()
D.mkdir(exist_ok=False);assert read(ROOT/'active-integration102/BUILD.json')['networkProtocol']==211
spec=importlib.util.spec_from_file_location('r102native',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');rec.ports_free(5380,8077)
settings=Path('/Users/vokinsilok/Library/Application Support/DevGame/DevGameS4/S2-controls.json');assert settings.parent.is_dir()and not settings.is_symlink()and settings.parent.resolve()==settings.parent
world=None;inhibitor=None;children={};logs=[];previous=None;changed=False;newHash=None
result={'status':'RUNNING_NOT_PASS','noFixtureWrites':True,'newFoundActivationResetRefund':False,'maximumSimultaneousClients':2,'fullS5Acceptance':False}
log=(D/'world.log').open('x')
def require_alive():
 assert world is not None and world.poll()is None,'WORLD_CONTROLLER_EXITED'
def waitlog(marker,seconds=240):
 until=time.monotonic()+seconds
 while time.monotonic()<until:
  require_alive()
  if marker in(D/'world.log').read_text(errors='replace'):return
  time.sleep(.2)
 raise RuntimeError('WORLD_MARKER_TIMEOUT')
def start(name):
 out=(D/(name+'-parent.log')).open('x');logs.append(out);p=subprocess.Popen(['python3',str(ROOT/name/'run.py')],cwd=R,stdout=out,stderr=subprocess.STDOUT);children[name]=p;print('NATIVE102_STARTED '+name+' PID '+str(p.pid),flush=True);return p

def native_directory(name):
 p=ROOT/name/'native.log'
 if not p.exists():return None
 rows=[x for x in p.read_text(errors='replace').splitlines()if x.startswith('S4 native evidence: ')]
 if not rows:return None
 assert len(rows)==1
 path=Path(rows[0].split(': ',1)[1]);assert path.parent==rec.iso.run_path(v['run'])/'private' and not path.is_symlink();return path

def step_done(name,id):
 p=ROOT/name/'native.log';return p.exists()and ('S4 native step: '+id+' ')in p.read_text(errors='replace')

def wait_step(name,id,seconds):
 until=time.monotonic()+seconds
 while time.monotonic()<until:
  require_alive()
  if step_done(name,id):return
  assert children[name].poll()is None,'NATIVE_CHILD_ENDED_BEFORE_'+id
  time.sleep(.15)
 raise RuntimeError('NATIVE_STEP_DEADLINE_'+id)

def send_signal(name,signalName,evidence):
 p=ROOT/name/'signals'/(signalName+'.json');assert not p.exists();raw=json.dumps({'purpose':'devgame-s5-coordination-v1','run_id':v['run_id'],'name':signalName,'evidence_sha256':H(evidence)},separators=(',',':'))+'\n';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
 with os.fdopen(fd,'w')as f:f.write(raw)

def collect(name):
 c=subprocess.run(['python3',str(ROOT/'s9-102/collect-native102.py'),name],cwd=R,capture_output=True,text=True,timeout=30)
 p=ROOT/name/'RESULT.json'
 if p.exists():result[name]={'exitCode':children[name].returncode,'resultSha256':H(p),'finished':read(p)['finished']}
 assert c.returncode==0,'NATIVE_ROUTE_FAILED_'+name

try:
 inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-d','-i','-w',str(os.getpid())],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 world=subprocess.Popen(['python3',str(R/'work/s4-integration/run-s5-world102.py'),'--seconds','5400','--defer-world'],cwd=R,stdin=subprocess.PIPE,stdout=log,stderr=subprocess.STDOUT,text=True)
 (D/'OWNED-PROCESSES.json').write_text(json.dumps({'coordinatorPid':os.getpid(),'worldControllerPid':world.pid,'idleAssertionPid':inhibitor.pid,'scope':'bounded QA display/CPU idle assertion only; no auth or power settings'},indent=2)+'\n')
 waitlog('S5_ROUTE_READY; world deferred=True')
 if not (ROOT/'launcher-install102/INSTALL.json').exists():
  with (D/'install.log').open('x')as out:
   c=subprocess.run(['dotnet',str(ROOT/'launcher-install102/bin/Release/net10.0/Install.dll')],cwd=R,stdout=out,stderr=subprocess.STDOUT,timeout=650);assert c.returncode==0,'ACTUAL_INSTALLER_FAILED'
 if not (ROOT/'launcher-install102/FILES.json').exists():subprocess.run(['python3',str(ROOT/'s9-102/verify-install102.py')],cwd=R,check=True,timeout=180)
 assert read(ROOT/'launcher-install102/FILES.json')['status']=='INSTALLED_FILES_EXACT_FROZEN_MAC102'and read(ROOT/'launcher-install102/SIGNATURE.json')['exitCode']==0
 result['installFilesExact']=True;print('QA43_INSTALLED102_EXACT; START_WORLD102',flush=True)
 world.stdin.write('world-start\n');world.stdin.flush();waitlog('S4_WORLD_READY s5.0.0-dev')
 rec.marker(v,'world');until=time.monotonic()+300
 while True:
  require_alive();raw=rec.pg(v,'world',"SELECT convert_from(payload,'UTF8') FROM devgame_world.entities WHERE server_id='"+v['server']+"' AND kind='s3-zone' AND NOT tombstone");zone=json.loads(raw);assert zone['ServerId']==v['server']
  if zone.get('Active')is None:break
  assert time.monotonic()<until,'NATURAL_ZONE_EVENT_STILL_ACTIVE_NO_ADMISSION';time.sleep(2)
 result['weatherClearBeforeAdmission']=True
 priorAudit=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native102-restored-catalog-belt-conservation50-s9-pending.json'
 assert H(priorAudit)=='6c489a2b750e514b7348d9aef0eafe5f304707bf65fda3ddb02eb695ae393dbb'and read(priorAudit)['summary']['beltBoughtFor565Equipped13ThenStored0']
 assert read(ROOT/'native102-belt-r1/RESULT.json')['finished']
 result['previousBeltAuditReusedWithoutNewPurchase']=True
 print('NATIVE102_BELT_PRIOR_PROOF_REUSED; S9_ONLY_CONTINUATION',flush=True)
 if settings.exists():
  info=settings.stat();assert settings.is_file()and info.st_uid==os.getuid()and info.st_size<=16384;previous=settings.read_bytes();p=D/'controls.before.private.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
  with os.fdopen(fd,'wb')as f:f.write(previous)
  value=json.loads(previous)
 else:value=read(ROOT/'s9-102/DEFAULT-CONTROLS-TEMPLATE102.json')
 value['Fire']=108;value['Aim']=107;raw=(json.dumps(value,separators=(',',':'))+'\n').encode();temporary=settings.with_name('S2-controls.qa102.tmp');fd=os.open(temporary,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
 with os.fdopen(fd,'wb')as f:f.write(raw)
 os.replace(temporary,settings);changed=True;newHash=H(settings)
 result['temporaryGameControls']={'previousPresent':previous is not None,'previousSha256':hashlib.sha256(previous).hexdigest()if previous is not None else None,'temporarySha256':newHash,'change':'ordinary Fire=L108/Aim=K107; full defaults if absent; no OS/input injection'}
 name='native102-s9-r1';start(name);wait_step(name,'closeFirst',250);path=native_directory(name);assert path is not None;print('S9_FIRE_GATE_READY '+str(path/'status.json'),flush=True)
 wait_step(name,'automaticDone',230);print('S9_AUTOMATIC_BURST_CONFIRMED3',flush=True)
 wait_step(name,'loadSecond2',60);print('S9_AIM_GATE_READY '+str(path/'status.json'),flush=True)
 wait_step(name,'ownerAdsView',230);print('S9_OWNER_ADS_CAPTURED; START_OBSERVER',flush=True)
 observer='native102-s9-observer-r1';start(observer);wait_step(observer,'remoteAdsView',120);observerPath=native_directory(observer);assert observerPath is not None
 send_signal(name,'observer-ready',observerPath/'status.json');send_signal(observer,'reload-ready',path/'status.json');print('S9_TWO_CLIENT_RELOAD_WINDOW_STARTED',flush=True)
 assert children[observer].wait(timeout=45)==0,'OBSERVER_ROUTE_FAILED';collect(observer);send_signal(name,'observer-done',ROOT/observer/'RESULT.json')
 assert children[name].wait(timeout=80)==0,'OWNER_ROUTE_FAILED';collect(name)
 result['status']='NATIVE102_ROUTES_FINISHED_IMAGES_AND_DURABLE_AUDIT_PENDING'
except BaseException as e:
 result['status']='FAILED_RETAINED';result['errorType']=type(e).__name__;result['error']=str(e)[:200]
finally:
 for name,p in children.items():
  if p.poll()is None:
   p.send_signal(signal.SIGINT)
   try:p.wait(timeout=35)
   except subprocess.TimeoutExpired:p.kill();p.wait(timeout=5)
 for out in logs:out.close()
 if changed:
  if settings.is_file()and not settings.is_symlink()and H(settings)==newHash:
   if previous is None:settings.unlink()
   else:settings.write_bytes(previous)
   result['temporaryControlsRestoredExact']=not settings.exists()if previous is None else settings.read_bytes()==previous
  else:result['temporaryControlsRestoredExact']=False;result['controlsRestoreReason']='Concurrent changes preserved; automatic replacement refused'
 if world is not None and world.poll()is None:
  try:world.stdin.write('quit\n');world.stdin.flush();result['worldControllerExitCode']=world.wait(timeout=90)
  except (BrokenPipeError,subprocess.TimeoutExpired):world.terminate();world.wait(timeout=30);result['worldControllerExitCode']=world.returncode
 if inhibitor is not None and inhibitor.poll()is None:inhibitor.terminate();inhibitor.wait(timeout=5)
 log.close();(D/'COORDINATOR.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result),flush=True)
raise SystemExit(0 if result['status']=='NATIVE102_ROUTES_FINISHED_IMAGES_AND_DURABLE_AUDIT_PENDING'and result.get('temporaryControlsRestoredExact')and result.get('worldControllerExitCode')==0 else 1)
