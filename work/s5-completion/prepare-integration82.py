from pathlib import Path
import hashlib,json,subprocess,tempfile
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion';OUT=D/'integration82';H=lambda b:hashlib.sha256(b).hexdigest();pending={};origins={};conflicts=[]
assert not OUT.exists()
for package in ['chamber-implementation','profile206','clothing-climate']:
 folder=D/package;manifest=json.loads((folder/'manifest.json').read_text())
 for row in manifest['files']:
  path=row['path'];before=(folder/'before'/path).read_bytes();after=(folder/'proposed'/path).read_bytes();assert H(before)==row['beforeSha256'] and H(after)==row['proposedSha256']
  current=pending.get(path,(R/path).read_bytes())
  if current!=before:
   assert package=='profile206' and path.endswith('/S4BuildReadiness.cs'),('UNEXPECTED_BASELINE_DRIFT',package,path)
   def advance(t,n):
    return t.replace('ExportBuildPackageRoots80','ExportBuildPackageRoots'+str(n)).replace('READINESS80','READINESS'+str(n)).replace('PACKAGE-ROOTS80','PACKAGE-ROOTS'+str(n))
   literal='{"profile","s4.0.0-dev"},{"networkProtocol",205}'
   dynamic='{"profile",S1Game.Version},{"networkProtocol",(int)S1Game.NetworkProtocol}'
   assert before.decode().count(literal)==1
   assert advance(before.decode(),81).replace(literal,dynamic)==after.decode(),'UNEXPECTED_PROFILE_READINESS_DELTA'
   expected=advance(before.decode(),81).replace('S4GarageGroundClipRepair78.ValidateForBuild(manifest)','S4UnifiedGroundRepair81.ValidateForBuild(manifest)').replace('S4GarageGroundClipRepair78.BuildEvidencePaths()','S4UnifiedGroundRepair81.BuildEvidencePaths()')
   assert current.decode()==expected,'UNEXPECTED_ACTIVE_GROUND81_READINESS_DELTA'
   text=current.decode().replace(literal,dynamic)
   text=text.replace('ExportBuildPackageRoots81','ExportBuildPackageRoots82').replace('READINESS81','READINESS82').replace('PACKAGE-ROOTS81','PACKAGE-ROOTS82');after=text.encode()
  pending[path]=after;origins.setdefault(path,[]).append(package)
OUT.mkdir();rows=[]
for path,after in pending.items():
 before=(R/path).read_bytes()
 for name,value in [('before',before),('proposed',after)]:
  p=OUT/name/path;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(value)
 rows.append({'path':path,'beforeSha256':H(before),'proposedSha256':H(after),'origins':origins[path]})
receipt={'status':'STAGED_NOT_ACTIVE_OR_NATIVE_OR_GAME_PASS','candidateTarget':82,'profile':'s5.0.0-dev','protocol':206,'saveFormat':7,'corpseFormat':5,'files':rows,'activeCandidate81SourceUntouched':True,'ground81ValidationAndEvidencePreserved':True,'remaining':['integrate only after coherent81 visual route','update save readers before format7 writes','actual Editor/native and gameplay checks','remaining S5 mechanics/content and final T5']}
(OUT/'manifest.json').write_text(json.dumps(receipt,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':receipt['status'],'files':len(rows),'activeSourceUntouched':True,'readinessMerge':'ground81 preserved; next census82'},ensure_ascii=False))
