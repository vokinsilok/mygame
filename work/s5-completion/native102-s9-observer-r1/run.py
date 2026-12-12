from pathlib import Path
import json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native102-s9-observer-r1';i=json.loads((R/'work/s5-completion/launcher-install102/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r43'
assert json.loads((R/'work/s5-completion/launcher-install102/FILES.json').read_text())['status']=='INSTALLED_FILES_EXACT_FROZEN_MAC102'
assert json.loads((R/'work/s5-completion/launcher-install102/SIGNATURE.json').read_text())['exitCode']==0
with (D/'native.log').open('x')as out:
 p=subprocess.Popen(['python3',str(R/'work/s5-completion/gameplay-probe102.py'),'--run','t4-world-migration-r1','--ordinal','1','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','1200','--probe-command-limit','768'],cwd=R,stdout=out,stderr=subprocess.STDOUT);(D/'PROCESS.json').write_text(json.dumps({'parentPid':p.pid,'actorOrdinal':1,'deadlineSeconds':1200},indent=2)+'\n');code=p.wait(timeout=1240)
print('NATIVE102_EXIT '+str(code),flush=True);raise SystemExit(code)
