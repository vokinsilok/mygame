"""One owned launcher40 window against signed local QA39; no automatic login/game start."""
from pathlib import Path
import hashlib,json,os,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/launcher-gui98-login-r1';D.mkdir(mode=0o700,exist_ok=False);L=R/'work/s5-completion/launcher-ui40';proof=L/'BUNDLE.json';x=json.loads(proof.read_text());B=Path(x['path']);H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert (L/'SCOPED-DELTA.json').is_file() and (R/'work/s4-integration/local-release39/ACTIVATED.json').is_file()
assert all(H(B/p)==h for p,h in x['files'].items())
entry=B/x['entry'];assert entry.is_file()
env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','PG','UNITY_'))};env.update(DEVGAME_COMMON_URL='http://127.0.0.1:5380',DEVGAME_RELEASE_TRUST=str(R/'work/s4-integration/local-release39/dev-trust.json'),DEVGAME_LAUNCHER_DATA_ROOT=str(R/'work/s5-completion/launcher-install98/data'))
with (D/'launcher.log').open('x') as out:
 child=subprocess.Popen([str(entry)],env=env,cwd=R,stdout=out,stderr=subprocess.STDOUT);inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(child.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
 (D/'OWNED.json').write_text(json.dumps({'pid':child.pid,'entry':str(entry),'bundleProofSha256':H(proof),'dataRoot':env['DEVGAME_LAUNCHER_DATA_ROOT'],'commonLoopback5380':True,'releaseQA39':True,'noAutomaticLoginOrGameStart':True,'idleInhibitorPid':inhibitor.pid},indent=2)+'\n');print('OWNED_LAUNCHER_LOGIN98_READY pid='+str(child.pid),flush=True)
 try:code=child.wait(timeout=600)
 except subprocess.TimeoutExpired:child.terminate();code=child.wait(timeout=20)
 try:inhibitor.wait(timeout=5)
 except subprocess.TimeoutExpired:inhibitor.terminate();inhibitor.wait(timeout=5)
 (D/'PROCESS.json').write_text(json.dumps({'exitCode':code,'scope':'owned GUI process exit only; visible result, independent signature and file audit required'},indent=2)+'\n');print('OWNED_LAUNCHER_LOGIN98_EXIT '+str(code),flush=True)
