from pathlib import Path
import hashlib,json,os,subprocess,time
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=R/'work/s4-integration/garage-ground78-clip-apply-run-r1';D.mkdir(exist_ok=False)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def disk(n):return R/n[5:] if n.startswith('repo:') else P/n if n.startswith('Assets/') else R/n
j=json.loads((P/'Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json').read_text());pins={}
def collect(x):
 if isinstance(x,dict):
  if isinstance(x.get('path'),str) and isinstance(x.get('sha256'),str):pins[x['path']]=x['sha256']
  for v in x.values():collect(v)
 elif isinstance(x,list):
  for v in x:collect(v)
collect(j)
for n in ['Assets/DevGame/S4/Editor/S4GarageGroundRepair78.cs','Assets/DevGame/S4/Editor/S4GarageGroundRepair78.cs.meta','Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json','Assets/DevGame/S4/Editor/S4GarageGroundRepair78.inputs.json.meta','Assets/DevGame/S4/Editor/S4BuildReadiness.cs']:pins[n]=sha(P/n)
for n in ['Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.cs','Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.cs.meta','Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.plan.json','Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.plan.json.meta','repo:work/s4-integration/garage-ground-clip78/S4GarageGroundRepair78.before.cs.txt']:pins[n]=sha(disk(n))
for n in ['Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.contact-review.json','Assets/DevGame/S4/Editor/S4GarageGroundClipRepair78.contact-review.json.meta','repo:work/s4-integration/garage-ground-clip78-execution-r3/PREFLIGHT.json']:pins[n]=sha(disk(n))
assert all(sha(disk(n))==h for n,h in pins.items()),'INPUTS_EXACT'
(D/'SOURCE-PINS.json').write_text(json.dumps(pins,indent=2)+'\n')
assert not any(x.strip().endswith('/Unity.app/Contents/MacOS/Unity') for x in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()),'EDITOR_ACTIVE'
settings={n:(P/n).read_bytes() for n in ['ProjectSettings/ProjectSettings.asset','ProjectSettings/EditorBuildSettings.asset','ProjectSettings/EditorSettings.asset','UserSettings/EditorUserSettings.asset'] if (P/n).is_file()}
cmd=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(P),'-executeMethod','DevGame.S4.Editor.S4GarageGroundClipRepair78.Apply','-logFile',str(D/'Editor.log')]
env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))};start=time.monotonic();code=None;timed=False
with (D/'console.log').open('xb') as log:
 child=subprocess.Popen(cmd,env=env,stdout=log,stderr=subprocess.STDOUT);guard=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(child.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 (D/'OWNED.json').write_text(json.dumps({'pid':child.pid,'argv':cmd,'deadlineSeconds':900,'inhibitorPID':guard.pid,'scope':'APPLY_DERIVED_VISUALS_AND_MAIN_TWO_FIELDS_NO_DB'},indent=2)+'\n');print(json.dumps({'state':'RUNNING','pid':child.pid,'protectedInputs':len(pins),'scope':'EDITOR_CLIPPED_REPAIR_APPLY'}),flush=True)
 try:code=child.wait(timeout=900)
 except subprocess.TimeoutExpired:
  timed=True;child.terminate()
  try:code=child.wait(timeout=15)
  except subprocess.TimeoutExpired:child.kill();code=child.wait()
 finally:
  try:guard.wait(timeout=5)
  except subprocess.TimeoutExpired:guard.terminate();guard.wait(timeout=5)
  for n,b in settings.items():
   if not (P/n).exists() or (P/n).read_bytes()!=b:
    report=D/'settings-delta'/n;report.parent.mkdir(parents=True,exist_ok=True)
    report.with_suffix(report.suffix+'.before').write_bytes(b)
    if (P/n).exists():report.with_suffix(report.suffix+'.after').write_bytes((P/n).read_bytes())
    (P/n).write_bytes(b)
changed=[n for n,h in pins.items() if not disk(n).exists() or sha(disk(n))!=h];census=R/'work/s4-integration/garage-ground-clip78-execution-r4/PREFLIGHT.json';v=json.loads(census.read_text()) if census.exists() else {}
result={'exit_code':code,'timed_out':timed,'seconds':time.monotonic()-start,'protectedInputs':len(pins),'protectedChanges':changed,'settingsExact':all((P/n).read_bytes()==b for n,b in settings.items()),'preflightExists':census.is_file(),'preflightRequiresReview':v.get('requiresReview'),'preflightTargetCount':v.get('targetCount'),'gamePass':False};(D/'RESULT.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result),flush=True)
receipt=P/'Assets/DevGame/S4/OriginalWorld/original-002/Repairs/garage-ground-078-r2/RECEIPT.json'
v=json.loads(receipt.read_text()) if receipt.exists() else {}
assert code==0 and not timed and changed==['Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity'] and result['settingsExact'] and result['preflightExists']
assert v.get('status')=='REPAIRED_EDITOR_NOT_GAME_PASS' and v.get('sceneBeforeSha256')=='85ea558b915b3d781bb4cd5878f8b5d78c8ea32758cc492a48344d3254b2855f' and sha(P/'Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity')==v['sceneAfterSha256']
print(json.dumps({'receiptSha256':sha(receipt),'newMainSha256':v['sceneAfterSha256'],'runtimeSha256':v['runtimeSha256'],'fullSha256':v['fullSha256'],'derivedVisuals':len(v['visuals']),'gamePass':False}),flush=True)
