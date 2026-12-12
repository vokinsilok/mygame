"""Один ограниченный native diagnostic build. Не запускает игру/мир/БД."""
from pathlib import Path
import argparse,hashlib,json,os,re,shutil,subprocess,time
S=Path(__file__).resolve().parent;B=S.parent;R=S.parents[3];P=R/'apps/unity/DevGame'
a=argparse.ArgumentParser();a.add_argument('--attempt',default='actual-003',choices=['actual-003']);args=a.parse_args()
assert re.fullmatch(r'actual-\d{3}',args.attempt),'ATTEMPT'
D=B/'production'/f'{args.attempt}-logs';OUT=B/'production'/f'{args.attempt}-linux-arm64'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def new(p,v):
 with p.open('x') as f:json.dump(v,f,indent=2,ensure_ascii=False);f.write('\n')
packet=json.loads((S/'PINS.json').read_text())
for n,h in packet['helpersSha256'].items():assert sha(S/n)==h,'HELPER_PIN'
pins={x['target']:x['afterSha256'] for x in packet['targets']}
inputs=json.loads((S/packet['actualInputs']).read_text())
pins.update({str(Path('apps/unity/DevGame')/x['asset']):x['sha256'] for x in inputs['inputs']});pins.update(packet['protectedOnly'])
def changes():return [n for n,h in pins.items() if not (R/n).is_file() or sha(R/n)!=h]
assert not changes() and not D.exists() and not OUT.exists(),'INPUT_OR_OUTPUT'
assert not (P/'Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r3').exists(),'NEW_DIAGNOSTIC_SCENE_REQUIRED'
assert not (P/'Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r2/link.xml').exists() and not (P/'Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r2/link.xml.meta').exists(),'OLD_LINKER_MUST_BE_RETIRED'
assert not any(x.strip().endswith('/Unity.app/Contents/MacOS/Unity') for x in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()),'EDITOR_ACTIVE'
settings={n:(P/n).read_bytes() for n in ('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/EditorSettings.asset','UserSettings/EditorUserSettings.asset') if (P/n).is_file()}
D.mkdir(parents=True,exist_ok=False)
cmd=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-projectPath',str(P),'-job-worker-count','2','-buildTarget','Linux64','-standaloneBuildSubtarget','Server','-executeMethod','DevGame.S4.SceneAuthoring.S4VehicleMotorNativeProbeBuilder78.CreateAndBuildLinuxArm64Server','-vehicle78Output',str(OUT),'-logFile',str(D/'Editor.log')]
env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))};began=time.monotonic();code=None;timed=False;child=None;inhibitor=None;failure=None;restored=[]
try:
 with (D/'console.log').open('xb') as log:
  child=subprocess.Popen(cmd,stdout=log,stderr=subprocess.STDOUT,env=env)
  inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(child.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
  new(D/'OWNED.json',{'pid':child.pid,'argv':cmd,'deadlineSeconds':1200,'inhibitorPID':inhibitor.pid,'protectedInputs':len(pins),'scope':'DIAGNOSTIC_ONLY_NOT_GAME_PASS'})
  print(json.dumps({'state':'RUNNING','pid':child.pid,'scope':'VEHICLE_NATIVE_DIAGNOSTIC_ONLY'}),flush=True)
  try:code=child.wait(timeout=1200)
  except subprocess.TimeoutExpired:timed=True
except BaseException as e:failure=type(e).__name__
finally:
 if child is not None and child.poll() is None:
  child.terminate()
  try:child.wait(timeout=15)
  except subprocess.TimeoutExpired:child.kill();child.wait(timeout=15)
 if inhibitor is not None:
  try:inhibitor.wait(timeout=5)
  except subprocess.TimeoutExpired:inhibitor.terminate();inhibitor.wait(timeout=5)
 for n,raw in settings.items():
  p=P/n;changed=not p.exists() or p.read_bytes()!=raw
  if changed:p.write_bytes(raw)
  assert p.read_bytes()==raw;restored.append({'path':n,'sha256':hashlib.sha256(raw).hexdigest(),'rewritten':changed})
 bad=changes();removed=[];preserved_metadata=[]
 # Диагностический output ещё не запускался; compiler debug dirs не являются runtime inputs.
 if code==0 and OUT.is_dir():
  for p in OUT.iterdir():
   if p.is_dir() and (p.name.endswith('_BackUpThisFolder_ButDontShipItWithYourGame') or p.name.endswith('_BurstDebugInformation_DoNotShip')):
    assert not any(str(OUT) in line for line in subprocess.run(['ps','-axo','command='],capture_output=True,text=True,check=True).stdout.splitlines()),'DIAGNOSTIC_OUTPUT_IN_USE'
    for source in sorted(p.rglob('*')):
     if source.is_file() and source.suffix.lower() in ('.json','.meta'):
      target=D/'retired-metadata'/p.name/source.relative_to(p);target.parent.mkdir(parents=True,exist_ok=True)
      with target.open('xb') as f:f.write(source.read_bytes())
      assert sha(target)==sha(source);preserved_metadata.append({'path':str(target.relative_to(D)),'sha256':sha(target)})
    removed.append(p.name);shutil.rmtree(p)
 runtime_files={str(p.relative_to(OUT)):sha(p) for p in sorted(OUT.rglob('*')) if p.is_file()} if code==0 and OUT.is_dir() else {}
 receipt={'runtimeFiles':runtime_files,'exit_code':code,'timed_out':timed,'failureType':failure,'seconds':time.monotonic()-began,'changes':bad,'settingsRestored':restored,'removedCompilerDebugDirectories':removed,'preservedCompilerMetadata':preserved_metadata,'buildReceiptExists':(OUT/'BUILD.json').exists(),'gamePass':False}
 new(D/'ROOT-COMPLETE.json',receipt);print(json.dumps({k:v for k,v in receipt.items() if k!='runtimeFiles'} | {'runtimeFilesCount':len(runtime_files)}),flush=True)
assert code==0 and not timed and failure is None and not bad and (OUT/'BUILD.json').is_file(),'DIAGNOSTIC_BUILD_FAILED'
build=json.loads((OUT/'BUILD.json').read_text());assert build['result']=='Succeeded' and build['settingsRestoredExact'] and not build.get('errorType') and not build.get('restoreErrorType')
