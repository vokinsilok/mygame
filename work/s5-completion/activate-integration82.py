from pathlib import Path
import hashlib,json,os,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion';OUT=D/'active-integration82';H=lambda b:hashlib.sha256(b).hexdigest();pending={};origins={}
assert not OUT.exists()
procs=subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines();assert not any(p.endswith(('/Unity.app/Contents/MacOS/Unity','/MacOS/DevGameS4','/DevGameS4Server')) for p in procs),'ACTIVE_EDITOR_OR_GAME'
for package,manifest_name in [('integration82','manifest.json'),('nlr-warning','server-manifest.json'),('migration-readers','manifest.json')]:
 folder=D/package;m=json.loads((folder/manifest_name).read_text())
 for row in m['files']:
  path=row['path'];before=row['beforeSha256'];after=(folder/'proposed'/path).read_bytes();assert H(after)==row['proposedSha256'],('PROPOSAL_DRIFT',path)
  baseline=pending.get(path,(R/path).read_bytes() if (R/path).exists() else None)
  assert (H(baseline) if baseline is not None else None)==before,('MERGE_BASELINE_DRIFT',path)
  pending[path]=after;origins.setdefault(path,[]).append(package)
# The proposed profile update also needs a coherent bundle/product version.
path='apps/unity/DevGame/Assets/DevGame/S4/Editor/S4Builder.cs';s=pending[path].decode();assert s.count('"4.0.0"')==3
s=s.replace('product_version="4.0.0"','product_version=S1Game.Version=="s5.0.0-dev"?"5.0.0":"4.0.0"').replace('PlayerSettings.bundleVersion="4.0.0"','PlayerSettings.bundleVersion=S1Game.Version=="s5.0.0-dev"?"5.0.0":"4.0.0"').replace('PlayerSettings.bundleVersion!="4.0.0"','PlayerSettings.bundleVersion!=(S1Game.Version=="s5.0.0-dev"?"5.0.0":"4.0.0")');pending[path]=s.encode();origins[path].append('S5 bundle version5.0.0; stable application identifier preserved')
# Complete reviewable preimages/proposals before any active mutation.
OUT.mkdir();rows=[]
for path,after in pending.items():
 p=R/path;before=p.read_bytes() if p.exists() else None
 for name,data in [('before',before),('proposed',after)]:
  if data is not None:q=OUT/name/path;q.parent.mkdir(parents=True,exist_ok=True);q.write_bytes(data)
 rows.append({'path':path,'beforeSha256':H(before) if before is not None else None,'afterSha256':H(after),'origins':origins[path]})
(OUT/'PLAN.json').write_text(json.dumps({'status':'PREIMAGES_AND_EXACT_PROPOSALS_SEALED_BEFORE_WRITE','files':rows},indent=2)+'\n')
for row in rows:
 p=R/row['path'];assert (H(p.read_bytes()) if p.exists() else None)==row['beforeSha256'],'CHANGED_BEFORE_ACTIVATION'
for row in rows:
 p=R/row['path'];p.parent.mkdir(parents=True,exist_ok=True);tmp=p.with_name(p.name+'.s5-integration.tmp');assert not tmp.exists();data=pending[row['path']]
 with tmp.open('xb') as f:f.write(data);f.flush();os.fsync(f.fileno())
 os.replace(tmp,p)
for row in rows:assert H((R/row['path']).read_bytes())==row['afterSha256']
receipt={'status':'SOURCE_ACTIVE_NOT_EDITOR_NATIVE_OR_GAME_PASS','files':rows,'profile':'s5.0.0-dev','protocol':206,'characterFormat':7,'corpseFormat':5,'authorSceneChanged':False,'ground81Preserved':True,'DBAccessed':False,'oldFrozen81ReceiptsRewritten':False,'rolloutRequired':['actual Editor census/readiness82 and coherent native builds','rebuild common/launcher/readonly fixture for206/7','verified backup before first world format7 write','strict cold boot migration audit50 before native gameplay','NLR detach/reentry/restart gameplay and remaining S5; final T5'],'remaining':['NLR audited admin correction','remaining weapon classes/modules/ammo/jams/lag compensation','full S5 feature/content matrix and final T5']}
(OUT/'APPLIED.json').write_text(json.dumps(receipt,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':receipt['status'],'files':len(rows),'newFiles':sum(r['beforeSha256'] is None for r in rows),'profile':receipt['profile'],'DBAccessed':False,'appliedSha256':H((OUT/'APPLIED.json').read_bytes())},ensure_ascii=False))
