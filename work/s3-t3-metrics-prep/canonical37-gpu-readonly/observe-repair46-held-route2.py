"""One bounded read-only watch of the owned Repair46 hold; starts one24s global AGX observer."""
from pathlib import Path
import hashlib,json,os,re,subprocess,sys,time
ROOT=Path('/Users/vokinsilok/DevGame');HERE=Path(__file__).resolve().parent
BINDING=ROOT/'work/s3-t3-repairkit46-staged/binding-root37-route2.ready.json'
MARKER=ROOT/'work/s3-t3-stand/stands/t3-r1/private/repairkit46-v2-routefix-one-attempt.json'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,allow_nan=False,indent=2)
b=json.loads(BINDING.read_text());expected=sha(BINDING);assert b['execution_ready'] is True and b['render_profile_hold_seconds']==36
start=time.monotonic();deadline=start+180;out=None
while time.monotonic()<deadline:
 if MARKER.exists():
  try:m=json.loads(MARKER.read_text())
  except json.JSONDecodeError:time.sleep(.25);continue
  assert m['binding_sha256']==expected and m['driver_sha256']==b['driver_sha256'];out=Path(m['output'])
  assert out.parent==ROOT/'work/s3-t3-repairkit46-staged/runs' and re.fullmatch('repairkit46-[0-9a-f]{32}',out.name)
  if (out/'summary.json').exists():
   save(HERE/'rendered-route2-skipped.json',{'status':'SKIPPED_MACRO_ENDED_BEFORE_PROFILE_HOLD','summary':str(out/'summary.json')});sys.exit(0)
  p=out/'repairkit-progress.json'
  if p.exists():
   x=json.loads(p.read_text());held=x.get('render_profile')
   if held and held.get('stage')=='repairkit-held-ready-before-hold':
    age=time.monotonic()-held['held_ready_monotonic'];assert 0<=age<=6 and held['actual_Hands_ACK_and_slot9'] is True and held['NoUse'] is True
    pid=held['native_pid'];os.kill(pid,0);runtime=Path(b['actual_binding']['runtime']['path']);assert sha(runtime)==b['actual_binding']['runtime']['sha256']
    save(HERE/'rendered-route2-start.json',{'stage':held,'hold_age_at_start':age,'runtime':b['actual_binding']['runtime'],'case':str(out),'binding_sha256':expected,'host_global_not_perPID_GPU_time':True})
    print(json.dumps({'stage':'STARTED_OWN_REPAIR46_RENDERED_AGX24','native_pid':pid,'case':str(out)}),flush=True)
    q=subprocess.run([sys.executable,str(HERE/'observe.py'),'--phase','rendered','--seconds','24','--runtime',str(runtime)],capture_output=True,text=True,timeout=45)
    assert len(q.stdout.encode())<=8192 and len(q.stderr.encode())<=4096
    rows=[json.loads(v) for v in q.stdout.splitlines() if v.startswith('{')];save(HERE/'rendered-route2-controller-result.json',{'exit_code':q.returncode,'observer_stdout':rows,'expected_native_pid':pid,'case':str(out),'elapsed_since_watch_start':time.monotonic()-start})
    print(json.dumps({'observer_exit':q.returncode,'observer_outputs':rows}),flush=True);sys.exit(q.returncode)
 time.sleep(.25)
save(HERE/'rendered-route2-skipped.json',{'status':'SKIPPED_HOLD_NOT_OBSERVED_WITHIN180','case':str(out) if out else None});raise SystemExit(1)
