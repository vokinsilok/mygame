from pathlib import Path
import json,subprocess,time
H=Path(__file__).resolve().parent
expected=json.loads((H.parent/'ordinary-GUI-r1/installed-proof.json').read_text())['installed_executable']
start=time.monotonic();seen=None
with (H/'child-observations.jsonl').open('x') as f:
 while time.monotonic()-start<75:
  rows=subprocess.run(['ps','-axo','pid=,ppid=,comm='],capture_output=True,text=True,timeout=3,check=True).stdout.splitlines();matches=[r.split(None,2) for r in rows if expected in r];now=time.time()
  for pid,parent,exe in matches:
   args=subprocess.run(['ps','-p',pid,'-o','args='],capture_output=True,text=True,timeout=3).stdout.strip()
   item={'unix_seconds':now,'pid':int(pid),'ppid':int(parent),'exact_installed_executable':exe==expected,'ordinary_arguments_exact':args==expected+' --s1-client -logFile -','parent_is_own_launcher':parent=='78763'}
   f.write(json.dumps(item)+'\n');f.flush();seen=int(pid)
  if seen and not matches:
   f.write(json.dumps({'unix_seconds':now,'observed_child_ended':seen})+'\n');f.flush();break
  time.sleep(.5)
print(json.dumps({'observer_seconds':time.monotonic()-start,'child_seen':seen}))
