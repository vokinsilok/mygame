from pathlib import Path
import hashlib,json,subprocess,re
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame';H=R/'work/s5-completion/chamber-implementation';D=H/'overlay-compile';D.mkdir(exist_ok=False)
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
m=json.loads((H/'manifest.json').read_text());overlays={}
for row in m['files']:
 p=R/row['path'];q=H/'proposed'/row['path'];assert sha(p)==row['beforeSha256'];row['proposedSha256']=sha(q);overlays[row['path']]=q
records=[];compiled={};sources={}
for name in ['DevGame.S1','DevGame.S1.Server','DevGame.S3.Presentation']:
 candidates=list((P/'Library/Bee/artifacts').glob('*.dag/'+name+'.rsp'));assert candidates,name
 original=max(candidates,key=lambda p:p.stat().st_mtime_ns);lines=[];used=[]
 for line in original.read_text().splitlines():
  if line.startswith(('-out:','-refout:','/additionalfile:','-analyzer:','/analyzer:')):continue
  if line.startswith('"Assets/'):
   path=P/line.strip('"');key=str(path.relative_to(R));path=overlays.get(key,path);assert path.exists();sources[str(path.relative_to(R))]=sha(path);used.append(key);line='"'+str(path)+'"'
  if line.startswith('-r:'):
   for assembly,new in compiled.items():
    if re.search('/'+re.escape(assembly)+r'(?:\.ref)?\.dll"?$',line):line='-r:"'+str(new)+'"'
  lines.append(line)
 out=D/(name+'.dll');lines.append('-out:"'+str(out)+'"');rsp=D/(name+'.rsp');rsp.write_text('\n'.join(lines)+'\n')
 proc=subprocess.run(['/Users/vokinsilok/.dotnet/dotnet','/Users/vokinsilok/.dotnet/sdk/10.0.301/Roslyn/bincore/csc.dll','@'+str(rsp)],cwd=P,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=45)
 log=D/(name+'.log');log.write_text(proc.stdout);r={'assembly':name,'scope':'SCOPED_CSHARP_EDITOR_API_OVERLAY_NOT_EDITOR_NATIVE_OR_GAME','exitCode':proc.returncode,'responseSourceSha256':sha(original),'responseDerivedSha256':sha(rsp),'sourceCount':len(used),'overlaidSourcePaths':[p for p in used if p in overlays],'outputSha256':sha(out) if out.exists() else None,'logSha256':sha(log)};records.append(r);print(json.dumps(r),flush=True)
 if proc.returncode:print(proc.stdout[:3500]);break
 compiled[name]=out
m['status']='ISOLATED_COMPILED_PROPOSAL_NOT_INTEGRATED_NOT_ROLLED_OUT' if len(records)==3 and all(r['exitCode']==0 for r in records) else 'ISOLATED_OVERLAY_COMPILE_FAILED';(H/'manifest.json').write_text(json.dumps(m,indent=2)+'\n')
(D/'RESULT.json').write_text(json.dumps({'status':m['status'],'assemblies':records,'sourcePins':sources,'activeSourcesWritten':False,'allSourceFilesUnchangedDuringCheck':all(sha(R/p)==h for p,h in sources.items())},indent=2)+'\n')
assert len(records)==3 and all(r['exitCode']==0 for r in records)
