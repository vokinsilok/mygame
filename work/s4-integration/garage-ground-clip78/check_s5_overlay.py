"""Compile reviewed S5 proposals in isolation using existing Unity response references."""
from pathlib import Path
import hashlib,json,subprocess,re
R=Path('/Users/vokinsilok/DevGame');P=R/'apps/unity/DevGame'
D=R/'work/s4-integration/s5-overlay-compile-20261209'
assert not D.exists();D.mkdir()
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
overlays={}
for name in ['nlr-sanction','death-map']:
    package=R/'work/s5-completion'/name;manifest=json.loads((package/'manifest.json').read_text())
    for row in manifest['files']:
        path=R/row['path'];proposed=package/'proposed'/row['path']
        assert H(path)==row['before_sha256'] and H(proposed)==row['proposed_sha256']
        assert row['path'] not in overlays;overlays[row['path']]=proposed
records=[];compiled={};sources={}
for name in ['DevGame.S1','DevGame.S1.Server','DevGame.S3.Presentation']:
    original=P/'Library/Bee/artifacts/1900b0aE.dag'/(name+'.rsp');lines=[];used=[]
    for line in original.read_text().splitlines():
        if line.startswith(('-out:','-refout:','/additionalfile:','-analyzer:','/analyzer:')):continue
        if line.startswith('"Assets/'):
            path=P/line.strip('"');key=str(path.relative_to(R));path=overlays.get(key,path)
            assert path.exists();sources[str(path.relative_to(R))]=H(path);used.append(key);line='"'+str(path)+'"'
        if line.startswith('-r:'):
            for assembly,new in compiled.items():
                if re.search('/'+re.escape(assembly)+r'(?:\.ref)?\.dll"?$',line):line='-r:"'+str(new)+'"'
        lines.append(line)
    output=D/(name+'.dll');lines.append('-out:"'+str(output)+'"');rsp=D/(name+'.rsp');rsp.write_text('\n'.join(lines)+'\n')
    proc=subprocess.run(['/Users/vokinsilok/.dotnet/dotnet','/Users/vokinsilok/.dotnet/sdk/10.0.301/Roslyn/bincore/csc.dll','@'+str(rsp)],cwd=P,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=45)
    log=D/(name+'.log');log.write_text(proc.stdout)
    row={'assembly':name,'scope':'SCOPED_CSHARP_EDITOR_API_OVERLAY_NOT_UNITY_EDITOR_OR_NATIVE_BUILD','exitCode':proc.returncode,'responseSourceSha256':H(original),'responseDerivedSha256':H(rsp),'sourceCount':len(used),'overlaidSourcePaths':[p for p in used if p in overlays],'outputSha256':H(output) if output.exists() else None,'logSha256':H(log)};records.append(row);print(json.dumps(row),flush=True)
    if proc.returncode:print(proc.stdout[:6000]);break
    compiled[name]=output
doc={'status':'SOURCE_OVERLAY_COMPILE_ONLY_NOT_INTEGRATED_NOT_EDITOR_NOT_GAME','assemblies':records,'sourcePins':sources,'activeSourcesWritten':False,'fullProjectOrNativeBuildPassed':False,'allSourceFilesUnchangedDuringCheck':all(H(R/p)==h for p,h in sources.items())}
(D/'RESULT.json').write_text(json.dumps(doc,indent=2)+'\n')
