"""Freeze the reviewed 101 deltas only; retain installed100 and all its evidence."""
from pathlib import Path
import hashlib,json,re,subprocess
R=Path('/Users/vokinsilok/DevGame');U=R/'apps/unity/DevGame';D=R/'work/s5-completion/artifact-slots101';A=R/'work/s5-completion/active-integration101'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert not any(x.endswith('/Unity.app/Contents/MacOS/Unity')for x in subprocess.check_output(['ps','-axo','comm='],text=True).splitlines())
proof=R/'work/s5-completion/p9-101/actual-p9-101-r1.json';q=json.loads(proof.read_text());assert len(q['checks'])==75 and all(x['passed']for x in q['checks'])
assert json.loads((R/'work/s5-completion/p9-101/EDITOR-PROCESS-r1.json').read_text())['exitCode']==0
slots=json.loads((D/'RESULT.json').read_text());assert len(slots['checks'])==17 and all(x['passed']for x in slots['checks']) and slots['afterSha256']==H(R/slots['sourcePath'])
reader=json.loads((D/'READER10-QUALIFICATION.json').read_text());assert reader['all50VersionFormatStateSnapshotExact'] and not reader['writerQualified']
protocol=json.loads((D/'PROTOCOL-BINARIES.json').read_text());assert len(protocol['rows'])==3 and all(x['profiles']['s5.0.0-dev']==210 for x in protocol['rows'][:2])
s=(U/'Assets/DevGame/S4/Editor/S4CompletionReadiness100.cs').read_text().replace('S4CompletionReadiness100','S4CompletionReadiness101').replace('S5_READINESS100_','S5_READINESS101_')
allowed={'S5P9OwnerPose.cs','S5P9RemotePose.cs','S1InventoryValidation.cs','S1Game.cs','S3GameplayProbe.cs','S4VehicleClientBridge.cs'};deltas=[]
def pin(m):
    p=U/m[1];old=m[3];new=H(p)
    if old!=new:
        assert p.name in allowed,(str(p),'UNEXPECTED_101_SOURCE_DRIFT');deltas.append({'path':m[1],'before':old,'after':new})
    return 'Hash("'+m[1]+'")'+m[2]+'"'+new+'"'
s=re.sub(r'Hash\("(Assets/[^"\n]+)"\)(==| == )"([a-f0-9]{64})"',pin,s)
extra=[
 '            var p9follow101=Proof("work/s5-completion/p9-101/actual-p9-101-r1.json","'+H(proof)+'",75,"'+q['status']+'");',
 '            Need(!(bool)p9follow101["savedGameOrDatabaseAccessed"]&&!(bool)p9follow101["nativeTwoClientProof"]&&!(bool)p9follow101["fullS5Acceptance"],"P9_101_SCOPED_GRAPHICAL");',
 '            var slots101=Proof("work/s5-completion/artifact-slots101/RESULT.json","'+H(D/'RESULT.json')+'",17,"'+slots['status']+'");',
 '            Need(!(bool)slots101["DBWritten"]&&!(bool)slots101["nativeGameChecked"]&&S1Game.NetworkProtocol==210,"ARTIFACT_101_SCOPE_AND_COMPATIBILITY");',
 '            Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-101/IMAGE-REVIEW.json"))=="'+H(R/'work/s5-completion/p9-101/IMAGE-REVIEW.json')+'","P9_101_SIX_CHANGED_IMAGES_REVIEWED");'
]
s=s.replace('        public static void ValidateForBuild()\n        {','        public static void ValidateForBuild()\n        {\n'+'\n'.join(extra))
evidence=['work/s5-completion/p9-101/actual-p9-101-r1.json','work/s5-completion/p9-101/actual-p9-101-Editor-r1.log','work/s5-completion/p9-101/IMAGE-REVIEW.json','work/s5-completion/p9-101/APPLIED.json','work/s5-completion/p9-101/archived-editor101-r1/S5P9Check101.cs','work/s5-completion/artifact-slots101/RESULT.json','work/s5-completion/artifact-slots101/Program.cs','work/s5-completion/artifact-slots101/Check.csproj','work/s5-completion/artifact-slots101/before-r2.log','work/s5-completion/artifact-slots101/READER10-QUALIFICATION.json','work/s5-completion/artifact-slots101/PROTOCOL-BINARIES.json','work/s5-completion/active-integration101/PROTOCOL210.json']
for p in evidence:assert (R/p).is_file(),p
s=s.replace('BuildEvidencePaths()=>new[]{','BuildEvidencePaths()=>new[]{'+','.join('"repo:'+p+'"'for p in evidence)+',')
p=U/'Assets/DevGame/S4/Editor/S4CompletionReadiness101.cs';assert not p.exists();p.write_text(s)
p=U/'Assets/DevGame/S4/Editor/S4BuildReadiness.cs';old=p.read_text();(A/'S4BuildReadiness.before101.cs.txt').write_text(old);s=old.replace('Roots100','Roots101').replace('READINESS100','READINESS101').replace('PACKAGE-ROOTS100','PACKAGE-ROOTS101').replace('S4CompletionReadiness100','S4CompletionReadiness101');assert s!=old;p.write_text(s)
(A/'EDITOR-CHECKS.json').write_text(json.dumps({'p9GraphicalChecks':75,'declaredArtifactSlotChecks':17,'proofSha256':H(proof),'slotProofSha256':H(D/'RESULT.json'),'oldReadinessUpdatedSources':deltas,'native101Checked':False,'fullS5Acceptance':False},indent=2)+'\n')
s=(R/'work/s4-integration/build100.py').read_text().replace('candidate-100-s5-world','candidate-101-s5-world').replace('READINESS100','READINESS101').replace('PACKAGE-ROOTS100','PACKAGE-ROOTS101').replace('Mac100','Mac101').replace('Windows76','Windows77').replace('LinuxARM64r83','LinuxARM64r84').replace('==209','==210').replace("'network_protocol':209","'network_protocol':210").replace("'candidate':100","'candidate':101").replace("'--keep-candidate','99','--keep-candidate','100'","'--keep-candidate','100','--keep-candidate','101'")
p=R/'work/s4-integration/build101.py';assert not p.exists();p.write_text(s)
s=(R/'work/s5-completion/build100-all.py').read_text().replace('build100','build101').replace('BUILD100','BUILD101').replace('LinuxARM64r83','LinuxARM64r84').replace('Mac100','Mac101').replace('Windows76','Windows77');(R/'work/s5-completion/build101-all.py').write_text(s)
s=(R/'work/s5-completion/preflight-build100.py').read_text().replace('integration100','integration101').replace('Roots100','Roots101').replace('PREFLIGHT100','PREFLIGHT101').replace('build100','build101');(R/'work/s5-completion/preflight-build101.py').write_text(s)
print(json.dumps({'status':'PREPARED101_NOT_COMPILED_OR_NATIVE','sourceDeltas':deltas,'networkProtocol':210,'saveFormat':8,'corpseFormat':6}))
