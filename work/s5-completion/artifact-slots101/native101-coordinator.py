"""One actual installed101 client; temporary ordinary game key binding restored on exit."""
from pathlib import Path
import hashlib,importlib.util,json,os,signal,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native101-belt-p9-r1';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('r101native',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
v,_=rec.load_recovery('t4-world-migration-r1');rec.ports_free(5380,8077)
assert not (D/'COORDINATOR.json').exists();build=json.loads((R/'work/s5-completion/active-integration101/BUILD.json').read_text());assert build['networkProtocol']==210
settings=Path('/Users/vokinsilok/Library/Application Support/DevGame/DevGameS4/S2-controls.json')
assert settings.parent.is_dir() and settings.parent.resolve()==settings.parent and not settings.is_symlink()
previous=None;changed=False;newHash=None;world=None;native=None;inhibitor=None
result={'status':'RUNNING_NOT_PASS','noFixtureWrites':True,'newShotsRequested':False,'fullS5Acceptance':False}
log=(D/'world.log').open('x')
def waitlog(marker,seconds):
    end=time.monotonic()+seconds
    while time.monotonic()<end:
        assert world.poll()is None,'WORLD_CONTROLLER_EXITED'
        if marker in(D/'world.log').read_text(errors='replace'):return
        time.sleep(.2)
    raise RuntimeError('WORLD_MARKER_TIMEOUT')
try:
    inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-d','-i','-w',str(os.getpid())],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
    world=subprocess.Popen(['python3',str(R/'work/s4-integration/run-s5-world101.py'),'--seconds','1800','--defer-world'],cwd=R,stdin=subprocess.PIPE,stdout=log,stderr=subprocess.STDOUT,text=True)
    (D/'OWNED-PROCESSES.json').write_text(json.dumps({'coordinatorPid':os.getpid(),'worldControllerPid':world.pid,'idleAssertionPid':inhibitor.pid,'scope':'Bounded QA process only, display/CPU idle assertion; no auth or power settings'},indent=2)+'\n')
    waitlog('S5_ROUTE_READY; world deferred=True',240)
    with (D/'install.log').open('x')as installlog:
        c=subprocess.run(['dotnet','run','--project',str(R/'work/s5-completion/launcher-install101/Install.csproj'),'-c','Release'],cwd=R,stdout=installlog,stderr=subprocess.STDOUT,timeout=650)
    assert c.returncode==0,'INSTALLER101_FAILED'
    c=subprocess.run(['python3',str(R/'work/s5-completion/verify-install101.py')],cwd=R,check=True,capture_output=True,text=True,timeout=180);result['installVerification']=c.stdout.strip()
    print('QA42_INSTALLED101_EXACT; START_WORLD101',flush=True)
    world.stdin.write('world-start\n');world.stdin.flush();waitlog('S4_WORLD_READY s5.0.0-dev',240)
    rec.marker(v,'world');zone=json.loads(rec.pg(v,'world',"SELECT convert_from(payload,'UTF8') FROM devgame_world.entities WHERE server_id='"+v['server']+"' AND kind='s3-zone' AND NOT tombstone"));assert zone['ServerId']==v['server'] and zone.get('Active')is None,'WEATHER_NOT_CLEAR_NO_ADMISSION'
    result['weatherClearBeforeAdmission']=True
    if settings.exists():
        info=settings.stat();assert settings.is_file()and info.st_uid==os.getuid()and info.st_size<=16384
        previous=settings.read_bytes();p=D/'controls.before.private.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
        with os.fdopen(fd,'wb')as f:f.write(previous)
        value=json.loads(previous)
    else:value={'Version':1}
    value['Aim']=108;raw=(json.dumps(value,separators=(',',':'))+'\n').encode();temporary=settings.with_name('S2-controls.qa101.tmp');fd=os.open(temporary,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
    with os.fdopen(fd,'wb')as f:f.write(raw)
    os.replace(temporary,settings);changed=True;newHash=H(settings)
    result['temporaryGameControls']={'previousPresent':previous is not None,'previousSha256':hashlib.sha256(previous).hexdigest()if previous is not None else None,'temporarySha256':newHash,'change':'Only ordinary Aim binding L108; no OS settings'}
    with (D/'parent.log').open('x')as parent:
        native=subprocess.Popen(['python3',str(D/'run.py')],cwd=R,stdout=parent,stderr=subprocess.STDOUT);print('NATIVE101_SINGLE_OWNER_PID '+str(native.pid),flush=True);result['nativeParentExitCode']=native.wait(timeout=650)
    result['status']='NATIVE101_FINISHED_REQUIRES_CAPTURE_IMAGE_AND_DURABLE_AUDIT'
except BaseException as e:
    result['status']='FAILED_RETAINED';result['errorType']=type(e).__name__;result['error']=str(e)[:160]
finally:
    if native is not None and native.poll()is None:
        native.send_signal(signal.SIGINT)
        try:native.wait(timeout=35)
        except subprocess.TimeoutExpired:native.kill();native.wait(timeout=5)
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
raise SystemExit(0 if result['status']=='NATIVE101_FINISHED_REQUIRES_CAPTURE_IMAGE_AND_DURABLE_AUDIT'and result.get('nativeParentExitCode')==0 and result.get('temporaryControlsRestoredExact')else 1)
