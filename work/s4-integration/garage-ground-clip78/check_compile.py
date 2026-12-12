"""Compile only this helper with installed Unity API references. No Editor process."""
from pathlib import Path
import hashlib,json,subprocess,sys
R=Path('/Users/vokinsilok/DevGame'); P=R/'apps/unity/DevGame'; D=Path(__file__).parent
source=D/'S4GarageGroundClipRepair78.cs'
original=P/'Library/Bee/artifacts/200b0aE.dag/DevGame.S4.Editor.rsp'
evidence=D if len(sys.argv)==1 else D/sys.argv[1]
assert evidence==D or (evidence.parent==D and not evidence.exists())
evidence.mkdir(exist_ok=True)
result=evidence/'SCOPED-COMPILE.json'
assert not result.exists(), 'Preserve completed compile evidence'
out=evidence/'scoped-check.dll'; rsp=evidence/'scoped-check.rsp'
lines=[]
for line in original.read_text().splitlines():
    if line.startswith(('-r:','-define:','-langversion:','-target:','-nullable:','/nowarn:','/nologo','/utf8output')):
        lines.append(line)
legacy=P/'Assets/DevGame/S4/Editor/S4GarageGroundRepair78.cs'
lines += ['-r:"Library/ScriptAssemblies/DevGame.S4.Editor.dll"',f'-out:"{out}"',f'"{source}"',f'"{legacy}"']
rsp.write_text('\n'.join(lines)+'\n')
csc=Path('/Users/vokinsilok/.dotnet/sdk/10.0.301/Roslyn/bincore/csc.dll')
cmd=['/Users/vokinsilok/.dotnet/dotnet',str(csc),'@'+str(rsp)]
p=subprocess.run(cmd,cwd=P,text=True,stdout=subprocess.PIPE,stderr=subprocess.STDOUT,timeout=45)
log=evidence/'scoped-compile.log';log.write_text(p.stdout)
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
doc={'scope':'TWO_HELPERS_CSHARP_SEMANTIC_COMPILE_WITH_INSTALLED_UNITY_REFERENCES_NO_EDITOR_NO_GAME','exitCode':p.returncode,'sourceSha256':H(source),'legacyHelperSha256':H(legacy),'referenceResponseSha256':H(original),'derivedResponseSha256':H(rsp),'compilerSha256':H(csc),'existingEditorAssemblySha256':H(P/'Library/ScriptAssemblies/DevGame.S4.Editor.dll'),'logSha256':H(log),'outputSha256':H(out) if out.exists() else None,'fullProjectOrEditorCompilePassed':False,'runtimePassed':False}
result.write_text(json.dumps(doc,indent=2)+'\n');print(json.dumps(doc));print(p.stdout)
