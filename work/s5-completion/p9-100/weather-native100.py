"""Wait for the existing natural emission without players, then one native route; always stop own world."""
from pathlib import Path
import hashlib,importlib.util,json,os,signal,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native100-p9-r7';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('r100weather',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');rec.ports_free(5380,8077)
assert not(D/'COORDINATOR.json').exists();samples=[];world=None;native=None;inhibitor=None;result={'status':'RUNNING_NOT_PASS','weatherResetOrQueueEdit':False,'fixtureWrites':False,'fullS5Acceptance':False}
log=(D/'world.log').open('x')
try:
 world=subprocess.Popen(['python3',str(R/'work/s4-integration/run-s5-world100.py'),'--seconds','1800'],cwd=R,stdin=subprocess.PIPE,stdout=log,stderr=subprocess.STDOUT,text=True)
 inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-d','-i','-w',str(os.getpid())],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 (D/'OWNED-PROCESSES.json').write_text(json.dumps({'coordinatorPid':os.getpid(),'worldControllerPid':world.pid,'idleAssertionPid':inhibitor.pid,'scope':'Only owned bounded QA coordinator, world and display idle; no auth/power settings change'},indent=2)+'\n')
 deadline=time.monotonic()+240
 while time.monotonic()<deadline:
  assert world.poll()is None,'WORLD_START_FAILED'
  if 'S5_ROUTE_READY'in(D/'world.log').read_text(errors='replace'):break
  time.sleep(.2)
 else:raise RuntimeError('WORLD_READY_TIMEOUT')
 print('WORLD100_READY_NO_PLAYERS; WAITING_NATURAL_EMISSION',flush=True);seenHarm=False;end=time.monotonic()+600;prior=None
 while time.monotonic()<end:
  assert world.poll()is None,'WORLD_EXITED'
  rec.marker(v,'world')
  raw=rec.pg(v,'world',"SELECT convert_from(payload,'UTF8') FROM devgame_world.entities WHERE server_id='"+v['server']+"' AND kind='s3-zone' AND NOT tombstone")
  z=json.loads(raw);assert z['ServerId']==v['server'];active=z.get('Active');q={'runningMilliseconds':z['RunningMilliseconds'],'active':active,'unix':int(time.time())};samples.append(q)
  phase=None if active is None else active['Phase'];seenHarm|=phase==1
  if phase!=prior:print('WEATHER_PHASE '+str(phase)+'; no native client admitted',flush=True);prior=phase
  (D/'WEATHER-SAMPLES.json').write_text(json.dumps({'samples':samples,'existingEventOnly':True,'SQLReadOnlyObservation':True,'noAdmittedNativeClients':True},indent=2)+'\n')
  if active is None and seenHarm:break
  time.sleep(10)
 else:raise RuntimeError('NATURAL_EMISSION_END_TIMEOUT')
 result['weatherCompletedNaturallyWithoutPlayers']=True;result['weatherSamplesSha256']=H(D/'WEATHER-SAMPLES.json');print('NATURAL_EMISSION_COMPLETE; START_ONE_NATIVE_OWNER',flush=True)
 with (D/'parent.log').open('x')as parent:
  native=subprocess.Popen(['python3',str(D/'run.py')],cwd=R,stdout=parent,stderr=subprocess.STDOUT)
  print('NATIVE100_R7_PID '+str(native.pid),flush=True);result['nativeParentExitCode']=native.wait(timeout=650)
 result['status']='NATIVE_ROUTE_FINISHED_REQUIRES_CAPTURE_AND_DURABLE_AUDIT'
except BaseException as error:
 result['status']='FAILED_RETAINED';result['errorType']=type(error).__name__;result['error']=str(error)[:160]
finally:
 if native is not None and native.poll()is None:
  native.send_signal(signal.SIGINT)
  try:native.wait(timeout=35)
  except subprocess.TimeoutExpired:native.kill();native.wait(timeout=5)
 if world is not None and world.poll()is None:
  try:world.stdin.write('quit\n');world.stdin.flush();result['worldControllerExitCode']=world.wait(timeout=90)
  except (BrokenPipeError,subprocess.TimeoutExpired):world.terminate();world.wait(timeout=30);result['worldControllerExitCode']=world.returncode
 if inhibitor is not None and inhibitor.poll()is None:inhibitor.terminate();inhibitor.wait(timeout=5)
 log.close();(D/'COORDINATOR.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result),flush=True)
raise SystemExit(0 if result['status']=='NATIVE_ROUTE_FINISHED_REQUIRES_CAPTURE_AND_DURABLE_AUDIT'and result.get('nativeParentExitCode')==0 else 1)
