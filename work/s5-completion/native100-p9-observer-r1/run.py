from pathlib import Path
import json,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native100-p9-observer-r1';i=json.loads((R/'work/s5-completion/launcher-install100/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r41'
with (D/'native.log').open('x')as out:
 p=subprocess.Popen(['python3',str(R/'work/s5-completion/gameplay-probe100-p9-pose.py'),'--run','t4-world-migration-r1','--ordinal','4','--client',i['entrypoint'],'--route',str(D/'route.json'),'--seconds','600'],cwd=R,stdout=out,stderr=subprocess.STDOUT)
 inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-d','-i','-w',str(p.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 (D/'PROCESS.json').write_text(json.dumps({'probePid':p.pid,'idleAssertionPid':inhibitor.pid,'deadlineSeconds':600,'scope':'Display and CPU idle assertion only while this owned bounded probe exists; no unlock or auth/power settings changes'},indent=2)+'\n')
 p.wait()
 try:inhibitor.wait(timeout=5)
 except subprocess.TimeoutExpired:inhibitor.terminate();inhibitor.wait(timeout=5)
print('NATIVE100_EXIT '+str(p.returncode),flush=True);raise SystemExit(p.returncode)
