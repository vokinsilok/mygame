from pathlib import Path
import json,os,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/knife99';log=D/'actual-knife99-Editor-r5.log'
assert not log.exists()
command=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-job-worker-count','2','-projectPath',str(R/'apps/unity/DevGame'),'-executeMethod','DevGame.QA.S5KnifeCheck99.Run','--s5-knife-qa','-logFile',str(log)]
child=subprocess.Popen(command,cwd=R,env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))})
start=time.monotonic();print('OWNED_KNIFE99_EDITOR '+str(child.pid),flush=True)
try:code=child.wait(timeout=300)
except subprocess.TimeoutExpired:
    child.terminate()
    try:code=child.wait(timeout=20)
    except subprocess.TimeoutExpired:child.kill();code=child.wait()
(D/'EDITOR-PROCESS-r5.json').write_text(json.dumps({'pid':child.pid,'exitCode':code,'elapsedSeconds':time.monotonic()-start,'deadlineSeconds':300},indent=2)+'\n')
raise SystemExit(code)
