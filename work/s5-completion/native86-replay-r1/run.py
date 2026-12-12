from pathlib import Path
import json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native86-replay-r1';i=json.loads((R/'work/s5-completion/launcher-install86/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r29'
with (D/'native.log').open('x') as out:p=subprocess.run(['python3',str(R/'work/s5-completion/gameplay-probe85.py'),'--run','t4-world-migration-r1','--ordinal','2','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','120'],cwd=R,stdout=out,stderr=subprocess.STDOUT)
print('S5_NATIVE86_EXACT_RESPAWN_REPLAY_EXIT '+str(p.returncode),flush=True);raise SystemExit(p.returncode)
