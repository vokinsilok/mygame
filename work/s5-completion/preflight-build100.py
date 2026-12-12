from pathlib import Path
import hashlib,json,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/active-integration100';U='/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity';P=R/'apps/unity/DevGame';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();proof=json.loads((R/'work/s5-completion/player-shot85-play-r3/RESULT.json').read_text());assert proof['playerQueryControlsPass'] and proof['isPlaying']
rows=[]
for phase,method in [('census','Inspect'),('roots','ExportBuildPackageRoots100')]:
 log=D/(phase+'-Editor-r1.log');assert not log.exists();start=time.monotonic();print('S5_PREFLIGHT100 '+phase,flush=True)
 c=subprocess.run([U,'-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(P),'-executeMethod','DevGame.S4.Editor.S4BuildReadiness.'+method,'-logFile',str(log)],cwd=R)
 rows.append({'phase':phase,'exitCode':c.returncode,'seconds':round(time.monotonic()-start,3),'logSha256':H(log)});(D/'EDITOR-PREFLIGHT.json').write_text(json.dumps({'scope':'ACTUAL_EDITOR_PREFLIGHT_NOT_GAMEPLAY','phases':rows,'physicsProofSha256':H(R/'work/s5-completion/player-shot85-play-r3/RESULT.json'),'playEditorR3LogSha256':H(R/'work/s5-completion/player-shot85-play-Editor-r3.log')},indent=2)+'\n');print(json.dumps(rows[-1]),flush=True);assert c.returncode==0
subprocess.run(['python3',str(R/'work/s5-completion/build100-all.py')],cwd=R,check=True)
