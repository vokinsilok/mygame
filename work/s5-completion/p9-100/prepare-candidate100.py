"""Pin the completed scoped P9 check, then prepare a new coherent candidate. No runtime or DB writes."""
from pathlib import Path
import hashlib,json,re,shutil,subprocess
R=Path('/Users/vokinsilok/DevGame');U=R/'apps/unity/DevGame';D=R/'work/s5-completion/p9-100';A=R/'work/s5-completion/active-integration100'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert not any(x.endswith('/Unity.app/Contents/MacOS/Unity')for x in subprocess.check_output(['ps','-axo','comm='],text=True).splitlines())
proof=D/'actual-p9-100-r10.json';q=json.loads(proof.read_text());assert len(q['checks'])>=70 and all(x['passed']for x in q['checks']) and q['fullS5Acceptance']is False
assert json.loads((D/'EDITOR-PROCESS-r10.json').read_text())['exitCode']==0
review=D/'IMAGE-REVIEW.json';assert review.is_file()and json.loads(review.read_text())['proofSha256']==H(proof)
pure=D/'ACTIVE-PURE-CHECKS.json';pq=json.loads(pure.read_text());assert len(pq['checks'])==31 and all(x['passed']for x in pq['checks']) and not pq['databaseAccessed']
for p,h in pq['sourceInputs'].items():assert H(Path(p))==h
A.mkdir(exist_ok=True)
archive=D/'archived-editor100-r10';assert not archive.exists();shutil.move(U/'Assets/DevGame/QAReadiness100',archive);shutil.move(U/'Assets/DevGame/QAReadiness100.meta',D/'QAReadiness100.meta')
s=(U/'Assets/DevGame/S4/Editor/S4CompletionReadiness99.cs').read_text().replace('S4CompletionReadiness99','S4CompletionReadiness100').replace('S5_READINESS98_','S5_READINESS100_')
allowed={'S1Player.cs','S5MeleePoseDriver.cs','S5PublicEquipmentRules.cs','S5RemoteHeldWeapon.cs','S1Dedicated.cs','S3GameplayProbe.cs'};deltas=[]
def pin(m):
 p=U/m[1];old=m[2];new=H(p)
 if old!=new:assert p.name in allowed,(str(p),'UNEXPECTED_OLD_READINESS_SOURCE_DRIFT');deltas.append({'path':m[1],'old':old,'new':new})
 return 'Hash("'+m[1]+'")'+m[3]+'"'+new+'"'
s=re.sub(r'Hash\("(Assets/[^"\n]+)"\)(==| == )"([a-f0-9]{64})"',lambda m: pin((m[0],m[1],m[3],m[2])),s)
# The legacy regexp above captures only compact checks; verify and update any spaced forms explicitly.
extra=[]
paths=['Assets/DevGame/S1/Runtime/S5P9OwnerPose.cs','Assets/DevGame/S1/Runtime/S5P9RemotePose.cs','Assets/DevGame/S1/Runtime/S1Inventory.cs','Assets/DevGame/S1/Runtime/S1InventoryValidation.cs','Assets/DevGame/S1/Runtime/S1InventoryWeapons.cs','Assets/DevGame/S1/Runtime/S2CombatRules.cs','Assets/DevGame/S1/Runtime/S3Economy.cs','Assets/DevGame/S1/Runtime/S1Game.cs','Assets/Resources/DevGameWeapons/P9/P9Visual.prefab','Assets/Resources/DevGameWeapons/P9/P9View.prefab','Assets/DevGame/S1/Content/P9/P9.fbx']
for p in paths:extra.append('            Need(Hash("'+p+'") == "'+H(U/p)+'", "P9_VERIFIED_SOURCE_OR_ASSET");')
extra+=['            var p9=Proof("work/s5-completion/p9-100/actual-p9-100-r10.json","'+H(proof)+'",'+str(len(q['checks']))+',"'+q['status']+'");','            Need(!(bool)p9["savedGameOrDatabaseAccessed"]&&!(bool)p9["nativeTwoClientProof"]&&!(bool)p9["fullS5Acceptance"],"P9_SCOPE");','            Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-100/IMAGE-REVIEW.json"))=="'+H(review)+'","P9_IMAGE_REVIEW");','            var p9pure=JObject.Parse(File.ReadAllText(Path.Combine(Repo,"work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json")));Need(Hash(Path.Combine(Repo,"work/s5-completion/p9-100/ACTIVE-PURE-CHECKS.json"))=="'+H(pure)+'"&&((JArray)p9pure["checks"]).Count==31&&((JArray)p9pure["checks"]).All(x=>(bool)x["passed"])&&!(bool)p9pure["databaseAccessed"],"P9_ACTIVE_PURE_PROOF");']
s=s.replace('        public static void ValidateForBuild()\n        {','        public static void ValidateForBuild()\n        {\n'+'\n'.join(extra))
evidence=['actual-p9-100-r10.json','actual-p9-100-Editor-r10.log','IMAGE-REVIEW.json','IMPORT.json','AXIS-NORMALIZE.json','ACTIVE-BODY-FIX.json','ACTIVE-PURE-CHECKS.json','READER9-QUALIFICATION.json','PROTOCOL-BINARIES.json','archived-editor100-r10/S5P9Check100.cs','archived-editor100-r10/DevGame.QA.Readiness100.Editor.asmdef','derive-render-assets.py','DERIVED-ASSET.json']
for p in evidence:assert (D/p).is_file(),p
s=s.replace('BuildEvidencePaths()=>new[]{','BuildEvidencePaths()=>new[]{'+','.join('"repo:work/s5-completion/p9-100/'+p+'"'for p in evidence)+',')
p=U/'Assets/DevGame/S4/Editor/S4CompletionReadiness100.cs';assert not p.exists();p.write_text(s)
p=U/'Assets/DevGame/S4/Editor/S4BuildReadiness.cs';old=p.read_text();(A/'S4BuildReadiness.before100.cs').write_text(old);s=old.replace('Roots99','Roots100').replace('READINESS99','READINESS100').replace('PACKAGE-ROOTS99','PACKAGE-ROOTS100').replace('S4CompletionReadiness99','S4CompletionReadiness100');s=s.replace('new[]{"Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab"}','new[]{"Assets/Resources/DevGameWeapons/Knife99/KnifeVisual.prefab","Assets/Resources/DevGameWeapons/P9/P9Visual.prefab","Assets/Resources/DevGameWeapons/P9/P9View.prefab","Assets/Resources/DevGameItems/P9.png","Assets/Resources/DevGameItems/P9Magazine.png","Assets/Resources/DevGameItems/Ammo9x19.png"}');assert s!=old;p.write_text(s)
(A/'EDITOR-CHECKS.json').write_text(json.dumps({'checks':len(q['checks']),'processExitCode':0,'proofSha256':H(proof),'imageReviewSha256':H(review),'nativeGameVerified':False,'oldReadinessUpdatedSources':deltas,'fullS5Acceptance':False},indent=2)+'\n')
s=(R/'work/s4-integration/build99.py').read_text().replace('candidate-99-s5-world','candidate-100-s5-world').replace('READINESS99','READINESS100').replace('PACKAGE-ROOTS99','PACKAGE-ROOTS100').replace('Mac99','Mac100').replace('Windows75','Windows76').replace('LinuxARM64r82','LinuxARM64r83').replace('==208','==209').replace("'network_protocol':208","'network_protocol':209").replace("'candidate':99","'candidate':100").replace("'--keep-candidate','98','--keep-candidate','99'","'--keep-candidate','99','--keep-candidate','100'")
p=R/'work/s4-integration/build100.py';assert not p.exists();p.write_text(s)
s=(R/'work/s5-completion/build99-all.py').read_text().replace('build99','build100').replace('BUILD99','BUILD100').replace('LinuxARM64r82','LinuxARM64r83').replace('Mac99','Mac100').replace('Windows75','Windows76');(R/'work/s5-completion/build100-all.py').write_text(s)
s=(R/'work/s5-completion/preflight-build99.py').read_text().replace('integration99','integration100').replace('Roots99','Roots100').replace('PREFLIGHT99','PREFLIGHT100').replace('build99','build100');(R/'work/s5-completion/preflight-build100.py').write_text(s)
print(json.dumps({'status':'PREPARED100_NOT_COMPILED_OR_RUNTIME','checks':len(q['checks']),'sourcesUpdatedFrom99':deltas}),flush=True)
