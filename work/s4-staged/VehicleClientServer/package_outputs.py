from pathlib import Path
import hashlib,json,uuid,difflib
HERE=Path(__file__).resolve().parent
BASE=HERE.parent/'composed/source-03/source-overlay'
sha=lambda b:hashlib.sha256(b).hexdigest()
for source in sorted((HERE/'source').rglob('*.cs')):
    target=source.relative_to(HERE/'source').as_posix()
    if (BASE/target).exists():raise RuntimeError('New target exists in parent: '+target)
    guid=uuid.uuid5(uuid.NAMESPACE_URL,'DevGame/S4/VCS1/'+target).hex
    source.with_suffix('.cs.meta').write_text('fileFormatVersion: 2\nguid: '+guid+'\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
baselines=json.loads((HERE/'COMPOSE_BASELINES.json').read_text())
baselines['targets']=[r for r in baselines['targets'] if r.get('before_sha256') is not None]
mapping=[]
for source in sorted((HERE/'source').rglob('*')):
    if not source.is_file():continue
    target=source.relative_to(HERE/'source').as_posix()
    baselines['targets'].append({'target':target,'parent':'S4_SOURCE_03','kind':'add','before_sha256':None,'after_sha256':sha(source.read_bytes())})
    mapping.append({'source':source.relative_to(HERE).as_posix(),'target':target,'sha256':sha(source.read_bytes())})
(HERE/'COMPOSE_BASELINES.json').write_text(json.dumps(baselines,ensure_ascii=False,indent=2)+'\n')
qpath='apps/unity/DevGame/Assets/DevGame/S1/Server/S4VehicleQuotesServer.cs'
before=(HERE/'source'/qpath).read_text()
old='=>work.VehicleRequestSettings??(work.VehicleRequestSettings=s4VehicleSettings);'
new='=>work.VehicleRequestSettings??(work.VehicleRequestSettings=S4VehicleSettingsFor(work.Realm));'
if before.count(old)!=1:raise RuntimeError('LiveProfiles seam ambiguous')
after=before.replace(old,new)
(HERE/'live-profiles-followup.patch').write_text(''.join(difflib.unified_diff(before.splitlines(True),after.splitlines(True),fromfile='a/'+qpath,tofile='b/'+qpath)))
(HERE/'COMPOSE_LIVE_PROFILES_FOLLOWUP.json').write_text(json.dumps({'requires':['VehicleClientServer base package','LiveProfiles with S4VehicleSettingsFor(S3Realm)'],'target':qpath,'before_sha256':sha(before.encode()),'after_sha256':sha(after.encode()),'preserve':'Use the cached S4VehicleRequestSettings(work) in ApplyIntent, preview, binding and issue geometry; preserve LiveProfiles staged-boundary validation.'},ensure_ascii=False,indent=2)+'\n')
inputs={}
for path in [HERE.parent/'VehicleClient/SERVER_ADDITIONS.md',HERE.parent/'composed/source-03/COMPOSITION.json',HERE.parent/'VehicleAuthority/HANDOFF.md',HERE.parent/'VehicleSeating/HANDOFF.md']:
    inputs[path.relative_to(HERE.parent.parent.parent).as_posix()]=sha(path.read_bytes())
outputs={}
for path in sorted(HERE.rglob('*')):
    if path.is_file() and path.name not in {'MANIFEST.json'}:outputs[path.relative_to(HERE).as_posix()]=sha(path.read_bytes())
manifest={'package':'VehicleClientServer','contract':'VCS1','parent':'S4_SOURCE_03','status':'written-source-only; NOT compiled; NOT tested; NOT game-tested; no independent review','write_scope':'work/s4-staged/VehicleClientServer/','copy_mapping':mapping,'patch':'integration.patch','proposed_policy':'proposed/ contains review-only snapshots of modified existing targets; do not copy them over other packages','live_profiles_followup':'live-profiles-followup.patch; apply only after LiveProfiles; required for combined candidate','inputs':inputs,'outputs':outputs}
(HERE/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'new_csharp':len(list((HERE/'source').rglob('*.cs'))),'new_files':len(mapping),'modified_targets':len([r for r in baselines['targets'] if r.get('before_sha256')]),'contract_sha256':inputs['work/s4-staged/VehicleClient/SERVER_ADDITIONS.md'],'integration_patch_sha256':outputs['integration.patch']}))
