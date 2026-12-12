from pathlib import Path
import json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native89-hands-rights-r1';i=json.loads((R/'work/s5-completion/launcher-install89/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r31'
with (D/'native.log').open('x') as out:p=subprocess.run(['python3',str(R/'work/s5-completion/gameplay-probe89.py'),'--run','t4-world-migration-r1','--ordinal','1','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','180'],cwd=R,stdout=out,stderr=subprocess.STDOUT)
print('S5_NATIVE89_HANDS_RIGHTS_EXIT '+str(p.returncode),flush=True);raise SystemExit(p.returncode)
