from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/active-integration85';D.mkdir(exist_ok=False);B=R/'work/s5-completion/player-query85';H=lambda b:hashlib.sha256(b).hexdigest();o=json.loads((B/'overlay-r4/RESULT.json').read_text());assert len(o['assemblies'])==4 and all(x['exitCode']==0 for x in o['assemblies']) and all(H((R/p).read_bytes())==h for p,h in o['sourcePins'].items());physics=json.loads((R/'work/s5-completion/player-shot85-play-r3/RESULT.json').read_text());assert physics['playerQueryControlsPass'] and physics['isPlaying'] and not physics['crossRoomHit'];m=json.loads((B/'manifest.json').read_text());planned={};origins={}
for row in m['files']:
 p=row['path'];before=(R/p).read_bytes() if (R/p).exists() else None;new=(B/'proposed'/p).read_bytes();assert (H(before) if before else None)==row['beforeSha256'] and H(new)==row['proposedSha256'];planned[p]=new;origins[p]='player-query85'
p='apps/unity/DevGame/Assets/DevGame/S4/Editor/S4BuildReadiness.cs';old=(R/p).read_bytes();new=old.decode().replace('READINESS84.json','READINESS85.json').replace('PACKAGE-ROOTS84.json','PACKAGE-ROOTS85.json').replace('ExportBuildPackageRoots84','ExportBuildPackageRoots85').encode();assert new!=old;planned[p]=new;origins[p]='candidate85-readiness-name-only';rows=[]
for p,new in planned.items():
 q=R/p;assert not q.is_symlink();old=q.read_bytes() if q.exists() else None;b=D/'before'/p;b.parent.mkdir(parents=True,exist_ok=True)
 if old is not None:b.write_bytes(old)
 rows.append({'path':p,'beforeSha256':H(old) if old is not None else None,'afterSha256':H(new),'origin':origins[p]})
for p,new in planned.items():q=R/p;q.parent.mkdir(parents=True,exist_ok=True);q.write_bytes(new)
helpers={}
for name in ['S5PlayerShotChecks85.cs','S5PlayerShotChecks85Play.cs']:
 p=R/'apps/unity/DevGame/Assets/DevGame/S4/Editor'/name;helpers[str(p.relative_to(R))]=H(p.read_bytes())
proof={'status':'SOURCE_ACTIVE_NOT_ACTUAL_EDITOR_NATIVE_OR_GAME_PASS','files':rows,'editorDiagnosticHelpersAlreadyAdded':helpers,'overlayResultSha256':H((B/'overlay-r4/RESULT.json').read_bytes()),'actualPlayPhysicsResultSha256':H((R/'work/s5-completion/player-shot85-play-r3/RESULT.json').read_bytes()),'profile':'s5.0.0-dev','protocol':206,'schemaUIDRPCNVChanges':False,'DBAccessed':False,'oldFrozen84Rewritten':False,'fistsPackageActivated':False,'diagnostics':'debug S5, one canonical env-selected operation, max16 launch/query rows, disabled by default; does not alter guards/ACKs'};(D/'APPLIED.json').write_text(json.dumps(proof,indent=2)+'\n');print({'activeFiles':len(rows),'newServerFiles':sum(x['beforeSha256'] is None for x in rows),'separateEditorHelpers':len(helpers)})
