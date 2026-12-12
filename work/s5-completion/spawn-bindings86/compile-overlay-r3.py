from pathlib import Path
import hashlib,json,subprocess,re
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';D=R/'work/s5-completion/spawn-bindings86/overlay-r3';D.mkdir(exist_ok=False);H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
overlays={};layers=['dead-visual86','spawn-bindings86']
for layer in layers:
 for p in (R/'work/s5-completion'/layer/'proposed').rglob('*.cs'):overlays[str(p.relative_to(R/'work/s5-completion'/layer/'proposed'))]=p
records=[];compiled={};sources={}
for name in ['DevGame.V01.Presentation','DevGame.S1','DevGame.S1.Server','DevGame.S3.Presentation','DevGame.S3.Verification']:
 original=P/'Library/Bee/artifacts/1900b0aE.dag'/(name+'.rsp');assert original.exists() and '-define:UNITY_EDITOR\n' in original.read_text();lines=[];used=[]
 for line in original.read_text().splitlines():
  if line.startswith(('-out:','-refout:','/additionalfile:','-analyzer:','/analyzer:')):continue
  if line.startswith('"Assets/'):
   path=P/line.strip('"');key=str(path.relative_to(R));path=overlays.get(key,path);assert path.exists();sources[str(path.relative_to(R))]=H(path);used.append(key);line='"'+str(path)+'"'
  if line.startswith('-r:'):
   for assembly,new in compiled.items():
    if re.search('/'+re.escape(assembly)+r'(?:\.ref)?\.dll"?$',line):line='-r:"'+str(new)+'"'
  lines.append(line)
 if name in ['DevGame.S1','DevGame.S1.Server']:
  for key,path in overlays.items():
   if not (R/key).exists() and (('/S1/Runtime/' in key and name=='DevGame.S1') or ('/S1/Server/' in key and name=='DevGame.S1.Server')) and key not in used:lines.append('"'+str(path)+'"');used.append(key);sources[str(path.relative_to(R))]=H(path)
 out=D/(name+'.dll');lines.append('-out:"'+str(out)+'"');rsp=D/(name+'.rsp');rsp.write_text('\n'.join(lines)+'\n')
 proc=subprocess.run(['/Users/vokinsilok/.dotnet/dotnet','/Users/vokinsilok/.dotnet/sdk/10.0.301/Roslyn/bincore/csc.dll','@'+str(rsp)],cwd=P,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=45)
 log=D/(name+'.log');log.write_text(proc.stdout);r={'assembly':name,'scope':'SCOPED_CSHARP_EDITOR_API_OVERLAY_NOT_EDITOR_NATIVE_OR_GAME','exitCode':proc.returncode,'responseSourceSha256':H(original),'responseDerivedSha256':H(rsp),'sourceCount':len(used),'overlaidSourcePaths':[p for p in used if p in overlays],'outputSha256':H(out) if out.exists() else None,'logSha256':H(log)};records.append(r);print(json.dumps({k:v for k,v in r.items() if k not in ['overlaidSourcePaths']}),flush=True)
 if proc.returncode:print(proc.stdout[:3500]);break
 compiled[name]=out
status='ISOLATED_COMPILED_PROPOSAL_NOT_ACTIVE_NATIVE_OR_GAME' if len(records)==5 and all(r['exitCode']==0 for r in records) else 'ISOLATED_OVERLAY_COMPILE_FAILED';(D/'RESULT.json').write_text(json.dumps({'status':status,'assemblies':records,'layers':layers,'sourcePins':sources,'activeSourcesWritten':False,'allSourceFilesUnchangedDuringCheck':all(H(R/p)==h for p,h in sources.items())},indent=2)+'\n');assert len(records)==5 and all(r['exitCode']==0 for r in records)
