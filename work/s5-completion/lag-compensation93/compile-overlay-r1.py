from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=Path(__file__).parent;O=D/'overlay-r1';O.mkdir(exist_ok=False)
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
name='DevGame.S1.Server';original=P/'Library/Bee/artifacts/1900b0aE.dag'/(name+'.rsp')
assert original.is_file() and '-define:UNITY_EDITOR\n' in original.read_text()
replaced=[];sources={};lines=[]
for line in original.read_text().splitlines():
 if line.startswith(('-out:','-refout:','/additionalfile:','-analyzer:','/analyzer:')):continue
 if line.startswith('"Assets/'):
  path=P/line.strip('"');proposal=D/'proposed'/path.name
  if proposal.is_file():path=proposal;replaced.append(path.name)
  sources[str(path.relative_to(R))]=H(path);line='"'+str(path)+'"'
 lines.append(line)
assert set(replaced)=={'S1Dedicated.cs','S5PlayerBallisticsServer.cs','S2CombatServer.cs'}
new=D/'proposed/S5BallisticHistory.cs';lines.append('"'+str(new)+'"');sources[str(new.relative_to(R))]=H(new)
out=O/(name+'.dll');lines.append('-out:"'+str(out)+'"');rsp=O/(name+'.rsp');rsp.write_text('\n'.join(lines)+'\n')
p=subprocess.run(['/Users/vokinsilok/.dotnet/dotnet','/Users/vokinsilok/.dotnet/sdk/10.0.301/Roslyn/bincore/csc.dll','@'+str(rsp)],cwd=P,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=60)
(O/'compile.log').write_text(p.stdout)
j={'status':'SCOPED_CSHARP_EDITOR_API_OVERLAY_NOT_ACTUAL_EDITOR_NATIVE_OR_GAME','exitCode':p.returncode,'responseSourceSha256':H(original),'responseDerivedSha256':H(rsp),'sourcePins':sources,'activeSourcesWritten':False,'sourcesUnchanged':all(H(R/f)==h for f,h in sources.items()),'outputSha256':H(out) if out.exists() else None}
(O/'RESULT.json').write_text(json.dumps(j,indent=2)+'\n');print(json.dumps({k:v for k,v in j.items() if k!='sourcePins'}));print(p.stdout[:2500]);raise SystemExit(p.returncode)
