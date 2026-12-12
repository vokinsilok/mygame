from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/active-integration84';D.mkdir(exist_ok=False);H=lambda b:hashlib.sha256(b).hexdigest();layers=['recoil-context','long-weapon-obstruction','owner-weapon-retry'];planned={};origins={}
proof=json.loads((R/'work/s5-completion/overlay84-r1/RESULT.json').read_text());assert len(proof['assemblies'])==4 and all(x['exitCode']==0 for x in proof['assemblies'])
for layer in layers:
 B=R/'work/s5-completion'/layer;m=json.loads((B/'manifest.json').read_text())
 for row in m['files']:
  p=row['path'];before=planned.get(p,(R/p).read_bytes() if (R/p).exists() else b'');new=(B/'proposed'/p).read_bytes();assert (H(before) if before else None)==row['beforeSha256'] and H(new)==row['proposedSha256'];planned[p]=new;origins.setdefault(p,[]).append(layer)
p='apps/unity/DevGame/Assets/DevGame/S4/Editor/S4BuildReadiness.cs';old=(R/p).read_bytes();new=old.decode().replace('READINESS83.json','READINESS84.json').replace('PACKAGE-ROOTS83.json','PACKAGE-ROOTS84.json').replace('ExportBuildPackageRoots83','ExportBuildPackageRoots84').encode();assert new!=old;planned[p]=new;origins[p]=['candidate84-readiness-name-only']
rows=[]
for p,new in planned.items():
 q=R/p;old=q.read_bytes() if q.exists() else None;assert not q.is_symlink();b=D/'before'/p;b.parent.mkdir(parents=True,exist_ok=True)
 if old is not None:b.write_bytes(old)
 rows.append({'path':p,'beforeSha256':H(old) if old is not None else None,'afterSha256':H(new),'origins':origins[p]})
for p,new in planned.items():
 q=R/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_bytes(new)
(D/'APPLIED.json').write_text(json.dumps({'status':'SOURCE_ACTIVE_NOT_ACTUAL_EDITOR_NATIVE_OR_GAME','files':rows,'layers':layers,'overlayResultSha256':H((R/'work/s5-completion/overlay84-r1/RESULT.json').read_bytes()),'pureRecoilChecks':38,'schemaUIDRPCNVChanges':False,'protocol':206,'characterFormat':7,'corpseFormat':5,'DBAccessed':False,'sourceFrozen83Rewritten':False},indent=2)+'\n');print({'activeFiles':len(rows),'newFiles':sum(x['beforeSha256'] is None for x in rows),'actualEditorNext':True})
