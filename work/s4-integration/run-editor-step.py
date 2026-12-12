"""Один принадлежащий Root Editor-процесс, ограниченный срок; без игровых/DB запусков."""
import argparse,hashlib,json,os,pathlib,re,signal,subprocess,time
ROOT=pathlib.Path('/Users/vokinsilok/DevGame'); HERE=ROOT/'work/s4-integration'
p=argparse.ArgumentParser();p.add_argument('step');p.add_argument('method');p.add_argument('--deadline',type=int,default=600);p.add_argument('--runtime-manifest-sha256');a=p.parse_args()
owned=HERE/f'{a.step}-owned.json';complete=HERE/f'{a.step}-complete.json'
assert not owned.exists() and not complete.exists(),'STEP_REFUSE_OVERWRITE'
assert 30<=a.deadline<=2400
pins=json.loads((HERE/'protected-before-first-import.json').read_text())
def changes():
 return [name for name,sha in pins.items() if not (ROOT/name).is_file() or hashlib.sha256((ROOT/name).read_bytes()).hexdigest()!=sha]
def check():
 changed=changes()
 assert not changed,'PROTECTED_INPUT_CHANGED:'+','.join(changed)
check()
cmd=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-projectPath',str(ROOT/'apps/unity/DevGame'),'-buildTarget','osxuniversal','-executeMethod',a.method,'-quit','-logFile',str(HERE/f'{a.step}-editor.log')]
started=time.monotonic();env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))}
if a.runtime_manifest_sha256:
 assert re.fullmatch('[0-9a-f]{64}',a.runtime_manifest_sha256),'RUNTIME_MANIFEST_SHA_INVALID'
 env['DEVGAME_S4_RUNTIME_MANIFEST_SHA256']=a.runtime_manifest_sha256
with (HERE/f'{a.step}-console.log').open('xb') as out:
 child=subprocess.Popen(cmd,stdout=out,stderr=subprocess.STDOUT,env=env)
 owned.write_text(json.dumps({'pid':child.pid,'command':cmd,'deadline_seconds':a.deadline,'started_unix':time.time()},indent=2)+'\n')
 print(json.dumps({'step':a.step,'pid':child.pid,'state':'RUNNING'}),flush=True)
 timed_out=False
 try: code=child.wait(timeout=a.deadline)
 except subprocess.TimeoutExpired:
  timed_out=True;child.terminate()
  try:code=child.wait(timeout=20)
  except subprocess.TimeoutExpired:child.kill();code=child.wait()
 changed=changes()
 result={'step':a.step,'pid':child.pid,'exit_code':code,'timed_out':timed_out,'elapsed_seconds':time.monotonic()-started,'protected_inputs_exact':not changed,'protected_input_changes':changed}
 complete.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result),flush=True)
 raise SystemExit(1 if changed else code if code>=0 else 128-code)
