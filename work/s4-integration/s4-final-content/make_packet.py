#!/usr/bin/env python3
"""Metadata for this isolated proposal only; no active writes or Unity execution."""
from pathlib import Path
import hashlib,json,uuid
packet=Path(__file__).resolve().parent;repo=packet.parents[2];overlay=packet/'proposed'
hashfile=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
contract=overlay/'apps/unity/DevGame/Assets/DevGame/S4/SceneBinding/Editor/ContractPins.json'
d=json.loads(contract.read_text())
for row in d['inputs']:
 p=overlay/Path('apps/unity/DevGame')/row['asset']
 if p.exists():row['sha256']=hashfile(p)
contract.write_text(json.dumps(d,indent=2)+'\n')
for p in list(overlay.rglob('*')):
 if not p.is_file() or p.suffix=='.meta':continue
 rel=p.relative_to(overlay);current=repo/rel;meta=p.with_name(p.name+'.meta');existing=current.with_name(current.name+'.meta')
 if existing.exists():meta.write_bytes(existing.read_bytes())
 else:
  guid=uuid.uuid5(uuid.NAMESPACE_URL,'devgame:s4-final-content:'+rel.as_posix()).hex
  importer='MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n' if p.suffix=='.cs' else 'TextScriptImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
  meta.write_text('fileFormatVersion: 2\nguid: '+guid+'\n'+importer)
rows=[]
for p in sorted(overlay.rglob('*')):
 if not p.is_file():continue
 rel=p.relative_to(overlay);current=repo/rel;pre=packet/'preimages'/rel
 before=None
 if current.exists():
  if not pre.exists():pre.parent.mkdir(parents=True,exist_ok=True);pre.write_bytes(current.read_bytes())
  assert hashfile(current)==hashfile(pre),'Current target changed after captured preimage: '+str(rel)
  before=hashfile(pre)
 rows.append({'target':rel.as_posix(),'source':'proposed/'+rel.as_posix(),'beforeSha256':before,'afterSha256':hashfile(p),'bytes':p.stat().st_size})
manifest={'schema':'devgame-s4-final-content-proposal-v1','scope':'work/s4-integration/s4-final-content only','status':'source proposal; not compiled or executed by writer; no game/art PASS','baseline':'Root current + applied Scene24; Root six World qualifications and a2065e world-services pin preserved','world':'627b1fae-7420-4177-9128-3ad5e7bab657','targets':rows,'dependencies':{'scene24ManifestSha256':'8b94874618377beee3c1e0c280e7832ecd3f4e4a78da436ddb1637c0600cff99','ballisticRuntimeDtoSha256':'eb207aadf5b77b8850bd9563c69cd59d68f6c9d2d10a47e87de3a3980e038938','hubDecoratedManifestSha256':'0d6c21e472e377b73afc2bfd1be623890f010647b40ad2d94b9aaf474aff5f75','actorVehicleFrozenSourceManifestSha256':'8e5e7fe774a9aecd563d9e31d6406a5d4170e66beaf25dd3f3d4a78c809c7a87','knownV5IndexSha256':'59d4cd1c1021ac5ebb4323f3e399651c02fda091d970d4b8d479cadb75ce9c34','v5PathHardcoded':False},'commands':['DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.CreateSpecialServicesNew','DevGame.S4.Editor.S4BakeNavigation.Run (Root-owned; manifest-services.json)','DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.CreateNew (explicit runtime SHA env)','DevGame.S4.SceneAuthoring.S4VehicleBallisticsFinalizeNew.FinalizeNew'],'preserved':['S3 authored source/scene/GUID','existing Scene24 weather roof/private projection','current world UUID and stable factory IDs','binder index/COMPLETE and frozen FBX/maps/clips','six ground service stations; exact prefab/NetworkObject identity'],'proof':{'sourceInspected':True,'unityRun':False,'testsRun':False,'blenderRun':False,'activeWritten':False},'limitations':['Runtime ballistic DTO must be applied before Editor compilation','Dock/landing measurements and post-nav pedestrian access are execution guards; failed selection is not a usable station','Existing S2SurfaceKind has no rubber/plastic; soft query parts use explicit Wood resistance proxy','Existing server projection lacks artifact effect/charge appearance; uniform neutral mineral visual reveals neither','Actual shot/seat/repair/dock/landing/anomaly/physical artifact gameplay requires meaningful T4','Source models/VFX are integration content, not owner art acceptance']}
(packet/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'targets':len(rows),'bytes':sum(r['bytes'] for r in rows),'manifestSha256':hashfile(packet/'MANIFEST.json')}))
