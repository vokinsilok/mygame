from pathlib import Path
import hashlib,json,os,subprocess,time
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=R/'work/s4-integration/height78-execution';D.mkdir(exist_ok=False)
protected=['Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity','Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity.meta','Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity','Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity.meta','Assets/DevGame/S1/Server/S4VehicleIntentsServer.cs','Assets/DevGame/S4/Editor/S4VehicleIssueHeightComparison78.cs']
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
pins={n:sha(P/n) for n in protected};settings={n:(P/n).read_bytes() for n in ['ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/EditorSettings.asset','UserSettings/EditorUserSettings.asset'] if (P/n).is_file()}
assert not any(x.strip().endswith('/Unity.app/Contents/MacOS/Unity') for x in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines())
cmd=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(P),'-executeMethod','DevGame.S4.Editor.S4VehicleIssueHeightComparison78.Run','-logFile',str(D/'Editor.log')]
env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))};start=time.monotonic();code=None;timed=False
with (D/'console.log').open('xb') as log:
 child=subprocess.Popen(cmd,env=env,stdout=log,stderr=subprocess.STDOUT);guard=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(child.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 (D/'OWNED.json').write_text(json.dumps({'pid':child.pid,'argv':cmd,'deadlineSeconds':900,'inhibitorPID':guard.pid},indent=2)+'\n');print(json.dumps({'state':'RUNNING','pid':child.pid,'scope':'EDITOR_MEASUREMENT_ONLY'}),flush=True)
 try:code=child.wait(timeout=900)
 except subprocess.TimeoutExpired:
  timed=True;child.terminate()
  try:code=child.wait(timeout=15)
  except subprocess.TimeoutExpired:child.kill();code=child.wait()
 finally:
  try:guard.wait(timeout=5)
  except subprocess.TimeoutExpired:guard.terminate();guard.wait(timeout=5)
  for n,b in settings.items():
   if not (P/n).exists() or (P/n).read_bytes()!=b:(P/n).write_bytes(b)
changed=[n for n,h in pins.items() if sha(P/n)!=h];result={'exit_code':code,'timed_out':timed,'seconds':time.monotonic()-start,'protectedChanges':changed,'settingsExact':all((P/n).read_bytes()==b for n,b in settings.items()),'measurementExists':(R/'work/s4-integration/vehicle-issue-height78-editor-r1/MEASUREMENTS.json').is_file(),'gamePass':False};(D/'RESULT.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result),flush=True)
assert code==0 and not timed and not changed and result['settingsExact'] and result['measurementExists']
