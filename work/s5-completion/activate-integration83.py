from pathlib import Path
import hashlib,json,os,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion';O=D/'active-integration83';H=lambda b:hashlib.sha256(b).hexdigest();assert not O.exists();pending={};origins={}
procs=subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines();assert not any(x.endswith(('/Unity.app/Contents/MacOS/Unity','/MacOS/DevGameS4','/DevGameS4Server')) for x in procs),'ACTIVE_EDITOR_OR_CLIENT'
for package in ['nlr-correction','body-budget1000','owner-weapon-probe']:
 base=D/package;manifest=json.loads((base/'manifest.json').read_text())
 for row in manifest['files']:
  path=row['path'];before=(R/path).read_bytes() if (R/path).exists() else None;assert (H(before) if before is not None else None)==row['beforeSha256'],('SOURCE_DRIFT',path)
  after=(base/'proposed'/path).read_bytes();assert H(after)==row['proposedSha256'];assert path not in pending;pending[path]=after;origins[path]=package
O.mkdir();rows=[]
for path,after in pending.items():
 p=R/path;before=p.read_bytes() if p.exists() else None
 for kind,data in [('before',before),('proposed',after)]:
  if data is not None:q=O/kind/path;q.parent.mkdir(parents=True,exist_ok=True);q.write_bytes(data)
 rows.append({'path':path,'beforeSha256':H(before) if before is not None else None,'afterSha256':H(after),'origin':origins[path]})
(O/'PLAN.json').write_text(json.dumps({'status':'PREIMAGES_AND_EXACT_PROPOSALS_SEALED_BEFORE_WRITE','files':rows},indent=2)+'\n')
for row in rows:
 p=R/row['path'];assert (H(p.read_bytes()) if p.exists() else None)==row['beforeSha256']
for row in rows:
 p=R/row['path'];p.parent.mkdir(parents=True,exist_ok=True);tmp=p.with_name(p.name+'.s5-integration.tmp');assert not tmp.exists()
 with tmp.open('xb') as f:f.write(pending[row['path']]);f.flush();os.fsync(f.fileno())
 os.replace(tmp,p)
for row in rows:assert H((R/row['path']).read_bytes())==row['afterSha256']
(O/'APPLIED.json').write_text(json.dumps({'status':'SOURCE_ACTIVE_NOT_EDITOR_NATIVE_OR_GAME_PASS','files':rows,'profile':'s5.0.0-dev','protocol':206,'characterFormat':7,'corpseFormat':5,'schemaOrUIDMigration':False,'DBAccessed':False,'oldFrozen82Rewritten':False,'remaining':['actual Editor/native build','resume saved open K1 with fresh owner NV verification','NLR moderator view/correction/negative/replay gameplay','1000-capacity performance/actual load only final T5','remaining WPN/full S5 feature/content matrix and final T5']},indent=2)+'\n');print(json.dumps({'files':len(rows),'newFiles':sum(r['beforeSha256'] is None for r in rows),'status':'SOURCE_ACTIVE_NOT_EDITOR_NATIVE_OR_GAME_PASS','DBAccessed':False,'appliedSha256':H((O/'APPLIED.json').read_bytes())}))
