"""Pin reviewed S9, public motion and restored Zone catalog changes for coherent102."""
from pathlib import Path
import hashlib,json,re,subprocess,uuid
R=Path('/Users/vokinsilok/DevGame');U=R/'apps/unity/DevGame';D=R/'work/s5-completion/s9-102';A=R/'work/s5-completion/active-integration102';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert not any(x.endswith('/Unity.app/Contents/MacOS/Unity')for x in subprocess.check_output(['ps','-axo','comm='],text=True).splitlines())
assert not (U/'Assets/DevGame/QAReadiness102').exists()
proof=D/'actual-s9-102-r9.json';q=json.loads(proof.read_text());assert len(q['checks'])==99 and all(x['passed']for x in q['checks']) and json.loads((D/'EDITOR-PROCESS-r9.json').read_text())['exitCode']==0
pure=json.loads((D/'ACTIVE-PURE-CHECKS.json').read_text());assert len(pure['checks'])==44 and all(x['passed']for x in pure['checks'])
for p,h in pure['sourceInputs'].items():assert H(Path(p))==h,('DOMAIN_INPUT_DRIFT',p)
reader=json.loads((D/'READER11-QUALIFICATION.json').read_text());assert reader['all50VersionFormatStateSnapshotExact'] and not reader['writerQualified']
protocol=json.loads((D/'PROTOCOL-BINARIES.json').read_text());assert all(x['profiles']['s5.0.0-dev']==211 for x in protocol['rows'][:2])
s=(U/'Assets/DevGame/S4/Editor/S4CompletionReadiness101.cs').read_text().replace('S4CompletionReadiness101','S4CompletionReadiness102').replace('S5_READINESS101_','S5_READINESS102_').replace('NetworkProtocol==210','NetworkProtocol==211')
allowed={'S1Inventory.cs','S1InventoryValidation.cs','S1InventoryWeapons.cs','S2CombatRules.cs','S3Economy.cs','S1Game.cs','S1Player.cs','S5PublicEquipmentRules.cs','S5WeaponRenderClone.cs','S5RemoteHeldWeapon.cs','S1Dedicated.cs','S5ProjectileBudget.cs','S3GameplayProbe.cs'};deltas=[]
def pin(m):
 p=U/m[1];old=m[3];new=H(p)
 if old!=new:
  assert p.name in allowed,(str(p),'UNEXPECTED_102_SOURCE_DRIFT');deltas.append({'path':m[1],'before':old,'after':new})
 return 'Hash("'+m[1]+'")'+m[2]+'"'+new+'"'
s=re.sub(r'Hash\("(Assets/[^"\n]+)"\)(==| == )"([a-f0-9]{64})"',pin,s)
s=s.replace('work/s5-completion/projectile-budget95/pure-reservation-checks.json','work/s5-completion/s9-102/BUDGET-CHECKS.json').replace('02abef67d4b32b6fe46abec29dee34390fc862f78ed33f5c66615cc4589640b6',H(D/'BUDGET-CHECKS.json')).replace('(int)budget["capacity"]==11000','(int)budget["capacity"]==18000')
files=['Assets/DevGame/S1/Runtime/'+n for n in ['S1PlayerFirearmMotion.cs','S5FirearmMotion.cs','S5S9OwnerPose.cs','S5S9RemotePose.cs','S2RepairCatalog.cs','S3Progress.cs']]+['Assets/DevGame/S1/Server/S3CommandsServer.cs','Assets/Resources/DevGameWeapons/S9/S9Visual.prefab','Assets/Resources/DevGameWeapons/S9/S9View.prefab','Assets/DevGame/S1/Content/S9/S9.fbx','Assets/Resources/DevGameItems/S9.png','Assets/Resources/DevGameItems/S9Magazine.png']
extra=[f'            Need(Hash("{p}")=="{H(U/p)}","S9_102_VERIFIED_SOURCE_OR_ASSET");'for p in files]
extra += [
 '            var s9=Proof("work/s5-completion/s9-102/actual-s9-102-r9.json","'+H(proof)+'",99,"'+q['status']+'");',
 '            Need(!(bool)s9["savedGameOrDatabaseAccessed"]&&!(bool)s9["nativeTwoClientProof"]&&!(bool)s9["fullS5Acceptance"],"S9_102_SCOPED_GRAPHICAL");',
 '            var s9pure=Proof("work/s5-completion/s9-102/ACTIVE-PURE-CHECKS.json","'+H(D/'ACTIVE-PURE-CHECKS.json')+'",44,"'+pure['status']+'");',
 '            Need(Hash(Path.Combine(Repo,"work/s5-completion/s9-102/R9-IMAGE-REVIEW.json"))=="'+H(D/'R9-IMAGE-REVIEW.json')+'","S9_102_IMAGES_REVIEWED");'
]
s=s.replace('        public static void ValidateForBuild()\n        {','        public static void ValidateForBuild()\n        {\n'+'\n'.join(extra))
evidence=['work/s5-completion/s9-102/'+n for n in ['actual-s9-102-r9.json','actual-s9-102-Editor-r9.log','R9-IMAGE-REVIEW.json','ACTIVE-PURE-CHECKS.json','BUDGET-CHECKS.json','READER11-QUALIFICATION.json','PROTOCOL-BINARIES.json','IMPORT-PROCESS-RESULT.json','FP-FIT.json','ICONS-SOURCE.json','archived-editor102-r9/S5S9Check102.cs','archived-editor102-r9/DevGame.QA.Readiness102.Editor.asmdef','active-core-check/Program.cs','active-core-check/Check.csproj','budget-check/Program.cs','budget-check/Check.csproj','s9-remote-ads-pitch102-r9.png','s9-remote-reload102-r9.png','s9-owner-ads102-r9.png','s9-reload-side102-r9.png']]+['assets-source/s5/compact-smg-s9-v1/SOURCE.json','assets-source/s5/compact-smg-s9-v1/PREVIEW-REVIEW.json','work/s5-completion/active-integration102/APPLIED.json','work/s5-completion/active-integration102/PUBLIC-MOTION-EDITOR99.json']
for p in evidence:assert (R/p).is_file(),p
s=s.replace('BuildEvidencePaths()=>new[]{','BuildEvidencePaths()=>new[]{'+','.join('"repo:'+p+'"'for p in evidence)+',')
p=U/'Assets/DevGame/S4/Editor/S4CompletionReadiness102.cs';assert not p.exists();p.write_text(s);Path(str(p)+'.meta').write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'\n')
p=U/'Assets/DevGame/S4/Editor/S4BuildReadiness.cs';old=p.read_text();(A/'S4BuildReadiness.before102.cs.txt').write_text(old);s=old.replace('Roots101','Roots102').replace('READINESS101','READINESS102').replace('PACKAGE-ROOTS101','PACKAGE-ROOTS102').replace('S4CompletionReadiness101','S4CompletionReadiness102')
a='new[]{"Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab"';assert s.count(a)==1
s=s.replace(a,'new[]{"Assets/Resources/DevGameWeapons/S9/S9Visual.prefab","Assets/Resources/DevGameWeapons/S9/S9View.prefab","Assets/Resources/DevGameItems/S9.png","Assets/Resources/DevGameItems/S9Magazine.png","Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab"');p.write_text(s)
(A/'EDITOR-CHECKS.json').write_text(json.dumps({'actualGraphicalChecks':99,'domainChecks':44,'budgetChecks':13,'proofSha256':H(proof),'oldReadinessUpdatedSources':deltas,'native102Checked':False,'fullS5Acceptance':False},indent=2)+'\n')
s=(R/'work/s4-integration/build101.py').read_text().replace('candidate-101-s5-world','candidate-102-s5-world').replace('READINESS101','READINESS102').replace('PACKAGE-ROOTS101','PACKAGE-ROOTS102').replace('Mac101','Mac102').replace('Windows77','Windows78').replace('LinuxARM64r84','LinuxARM64r85').replace('==210','==211').replace("'network_protocol':210","'network_protocol':211").replace("'candidate':101","'candidate':102").replace("'--keep-candidate','100','--keep-candidate','101'","'--keep-candidate','101','--keep-candidate','102'")
p=R/'work/s4-integration/build102.py';assert not p.exists();p.write_text(s)
s=(R/'work/s5-completion/build101-all.py').read_text().replace('build101','build102').replace('BUILD101','BUILD102').replace('LinuxARM64r84','LinuxARM64r85').replace('Mac101','Mac102').replace('Windows77','Windows78');(R/'work/s5-completion/build102-all.py').write_text(s)
s=(R/'work/s5-completion/preflight-build101.py').read_text().replace('integration101','integration102').replace('Roots101','Roots102').replace('PREFLIGHT101','PREFLIGHT102').replace('build101','build102');(R/'work/s5-completion/preflight-build102.py').write_text(s)
print(json.dumps({'status':'PREPARED102_NOT_COMPILED_OR_NATIVE','sourceDeltas':deltas,'networkProtocol':211,'saveFormat':8,'corpseFormat':6}))
