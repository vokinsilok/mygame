from pathlib import Path
import json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native91-workshop-r1';i=json.loads((R/'work/s5-completion/launcher-install91/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r33'
with (D/'native.log').open('x') as out:p=subprocess.run(['python3',str(R/'work/s5-completion/gameplay-probe91.py'),'--run','t4-world-migration-r1','--ordinal','1','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','180'],cwd=R,stdout=out,stderr=subprocess.STDOUT)
print('NATIVE91_EXIT '+str(p.returncode),flush=True);raise SystemExit(p.returncode)
