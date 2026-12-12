"""Root-owned bounded minimal native build; no game/DB/client launch."""
from pathlib import Path
import hashlib,json,os,subprocess,time
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';B=R/'work/s4-integration/animation-native73';D=B/'production/actual-001-logs';OUT=B/'production/actual-001-linux-arm64'
D.mkdir(parents=True,exist_ok=False)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def new(p,j):
 with p.open('x') as f:json.dump(j,f,indent=2,ensure_ascii=False);f.write('\n')
inputs=json.loads((P/'Assets/DevGame/S4/SceneBinding/Editor/AnimationNative73Inputs.json').read_text());pins={str((P/x['asset']).relative_to(R)):x['sha256'] for x in inputs['inputs']}
for x in json.loads((B/'PINS.json').read_text())['targets']:pins[x['target']]=x['afterSha256']
for p in (P/'Assets/DevGame/S4/Diagnostics/animation-073').iterdir():
 if p.is_file():pins[str(p.relative_to(R))]=sha(p)
def changes():return [n for n,h in pins.items() if not (R/n).is_file() or sha(R/n)!=h]
assert not changes() and not OUT.exists(),'INPUT_OR_OUTPUT'
assert not any(x.endswith('/Unity.app/Contents/MacOS/Unity') for x in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()),'EDITOR_ALREADY_ACTIVE'
settings={}
for name in ('ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/EditorSettings.asset','UserSettings/EditorUserSettings.asset'):
 if (P/name).is_file():settings[name]=(P/name).read_bytes()
cmd=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-projectPath',str(P),'-job-worker-count','2','-buildTarget','Linux64','-standaloneBuildSubtarget','Server','-executeMethod','DevGame.S4.SceneAuthoring.S4AnimatorNativeProbeBuilder73.BuildLinuxArm64Server','-anim73Output',str(OUT),'-logFile',str(D/'Linux64.log')]
env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))};began=time.monotonic();code=None;timed=False
with (D/'console.log').open('xb') as output:
 child=subprocess.Popen(cmd,stdout=output,stderr=subprocess.STDOUT,env=env)
 inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(child.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 new(D/'OWNED.json',{'pid':child.pid,'command':cmd,'deadlineSeconds':1200,'inhibitorPID':inhibitor.pid,'protectedInputs':len(pins)})
 print(json.dumps({'state':'RUNNING','pid':child.pid,'scope':'DIAGNOSTIC_BUILD_ONLY_NOT_GAME_PASS'}),flush=True)
 try:code=child.wait(timeout=1200)
 except subprocess.TimeoutExpired:
  timed=True;child.terminate()
  try:code=child.wait(timeout=15)
  except subprocess.TimeoutExpired:child.kill();code=child.wait(timeout=15)
 finally:
  try:inhibitor.wait(timeout=5)
  except subprocess.TimeoutExpired:inhibitor.terminate();inhibitor.wait(timeout=5)
restored=[]
for name,raw in settings.items():
 p=P/name;before=sha(p) if p.exists() else None;want=hashlib.sha256(raw).hexdigest()
 if before!=want:p.write_bytes(raw)
 assert sha(p)==want;restored.append({'path':name,'sha256':want,'rewritten':before!=want})
bad=changes();receipt={'exit_code':code,'timed_out':timed,'seconds':time.monotonic()-began,'protectedInputs':len(pins),'changes':bad,'settingsRestored':restored,'buildReceiptExists':(OUT/'BUILD.json').exists(),'scope':'DIAGNOSTIC_BUILD_ONLY_NOT_GAME_PASS'};new(D/'ROOT-COMPLETE.json',receipt);print(json.dumps(receipt),flush=True)
raise SystemExit(0 if code==0 and not timed and not bad and (OUT/'BUILD.json').exists() else 1)
