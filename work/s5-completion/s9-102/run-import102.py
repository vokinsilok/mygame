from pathlib import Path
import hashlib,json,os,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/s9-102';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
icons=json.loads((D/'ICONS-SOURCE.json').read_text());assert len(icons['images'])==2
for name,h in icons['images'].items():assert H(D/'icons'/name)==h
assert not any(x.endswith('/Unity.app/Contents/MacOS/Unity')for x in subprocess.check_output(['ps','-axo','comm='],text=True).splitlines())
scenes=[R/'apps/unity/DevGame/Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity',R/'apps/unity/DevGame/Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity'];before={str(p.relative_to(R)):H(p)for p in scenes};assert H(scenes[0])=='f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4'
log=D/'import-Editor-r1.log';assert not log.exists();start=time.monotonic();env={k:v for k,v in os.environ.items()if not k.startswith(('DEVGAME_','PG','ASPNETCORE_','UNITY_'))}
child=subprocess.Popen(['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(R/'apps/unity/DevGame'),'-executeMethod','DevGame.S1.Editor.S5S9Content102.Build','-logFile',str(log)],cwd=R,env=env)
(D/'IMPORT-PROCESS.json').write_text(json.dumps({'pid':child.pid,'scope':'New original S9FBX/prefabs/icons only; no saved world or author/derived scene writes','scenesBefore':before},indent=2)+'\n')
code=child.wait(timeout=300);after={str(p.relative_to(R)):H(p)for p in scenes};proof={'exitCode':code,'seconds':round(time.monotonic()-start,3),'logSha256':H(log),'scenesBefore':before,'scenesAfter':after,'scenesExact':before==after,'savedGameOrDatabaseAccessed':False}
(D/'IMPORT-PROCESS-RESULT.json').write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps(proof),flush=True);assert code==0 and proof['scenesExact']
