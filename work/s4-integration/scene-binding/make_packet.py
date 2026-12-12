#!/usr/bin/env python3
"""Finalize isolated proposal metadata; never writes active Unity files."""
from pathlib import Path
import hashlib,json,uuid
packet=Path(__file__).resolve().parent
repo=packet.parents[2]
proposed=packet/'proposed'
hashfile=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
inputs=[
'Assets/DevGame/S1/Runtime/'+n+'.cs' for n in ['S1Game','S4WorldBootstrap','S4WorldPropContent','S4WorldPropReplica','S4PopulationContent','S4PopulationReplica','S4VehicleContent','S4Vehicles','S4ClimatePresentation','S4ZonePresentation','S4SurfaceStreaming','S4SurfaceTileContent','S4PhysicsSpaces','S4WorldClientLifecycle','S4WorldServicesContent','S4ZoneClient','S4ZonePublicFrame']]
inputs+=['Assets/DevGame/S1/Server/S4ShelterQuery.cs','Assets/DevGame/S1/Server/S4ZoneServerBridge.cs','Assets/DevGame/S4/WorldContent/Runtime/S4OriginalWorldManifest.cs','Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity','Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity.meta']
contract=[]
for asset in inputs:
    relative=Path('apps/unity/DevGame')/asset
    src=proposed/relative
    if not src.exists():src=repo/relative
    assert src.exists(),str(src)
    contract.append({'asset':asset,'sha256':hashfile(src)})
contract_path=proposed/'apps/unity/DevGame/Assets/DevGame/S4/SceneBinding/Editor/ContractPins.json'
contract_path.write_text(json.dumps({'schema':'devgame-s4-scene-contract-pins-v1','inputs':contract},indent=2)+'\n')
# Preserve existing .meta exactly. New GUIDs are deterministic from the final target path.
newfiles=list(p for p in proposed.rglob('*') if p.is_file() and p.suffix!='.meta')
for p in newfiles:
    relative=p.relative_to(proposed);meta=p.with_name(p.name+'.meta');current=repo/relative.with_name(relative.name+'.meta')
    if current.exists():meta.write_bytes(current.read_bytes());continue
    guid=uuid.uuid5(uuid.NAMESPACE_URL,'devgame:s4-scene-binding:'+relative.as_posix()).hex
    importer='MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n' if p.suffix=='.cs' else ('AssemblyDefinitionImporter:' if p.suffix=='.asmdef' else 'ShaderImporter:' if p.suffix=='.shader' else 'TextScriptImporter:')+'\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    meta.write_text('fileFormatVersion: 2\nguid: '+guid+'\n'+importer)
# Only new owned folders; never overlay an existing parent folder meta.
for relative in ['apps/unity/DevGame/Assets/DevGame/S4/SceneBinding','apps/unity/DevGame/Assets/DevGame/S4/SceneBinding/Editor']:
    p=proposed/relative;meta=p.with_name(p.name+'.meta');current=repo/Path(relative+'.meta')
    if current.exists():meta.write_bytes(current.read_bytes())
    else:meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame:s4-scene-binding:'+relative).hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
before=json.loads((packet/'runtime-before-pins.json').read_text())
for relative,sha in before.items():assert hashfile(repo/relative)==sha,'Current protected runtime changed: '+relative
entries=[]
for p in sorted(proposed.rglob('*')):
    if not p.is_file():continue
    relative=p.relative_to(proposed);current=repo/relative
    entries.append({'target':relative.as_posix(),'source':'proposed/'+relative.as_posix(),'beforeSha256':hashfile(current) if current.exists() else None,'afterSha256':hashfile(p),'bytes':p.stat().st_size})
manifest={'schema':'devgame-s4-scene-binding-proposal-v1','scope':'work/s4-integration/scene-binding only','world':'627b1fae-7420-4177-9128-3ad5e7bab657','status':'source proposal; not compiled/executed/Unity/game/art PASS','targets':entries,'commands':['DevGame.S4.SceneAuthoring.S4HubDecorationCreateNew.CreateNew','DevGame.S4.Editor.S4BakeNavigation.Run (Root-owned command)','DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.CreateNew'],'runtimeManifestSha256':'Required explicit DEVGAME_S4_RUNTIME_MANIFEST_SHA256 after Root navigation','proof':{'unityRun':False,'gameRun':False,'sourceInspectionOnly':True},'limitations':['Real Unity compilation/import/authoring execution not performed by this writer','Actual NavMesh/physical clearance may reject placements; failures are explicit, no Y invention or guard bypass','Existing S3B human idle pose and simple original hub/prop meshes are integration visuals, not final art acceptance','Boat/helicopter stations are not advertised without measured dedicated dock/landing/service clearance; six ground hub stations are authored','No anomaly-family visual rigs added here; only climate and warning audio bindings'],'provenance':['Existing licensed project Meshy S3B human/profile/material derivatives, source preserved','Own generated hub/prop geometry, precipitation textures, procedural PCM audio and shader; no downloads/API calls'],'sourcePins':{'geometryManifest':'f5e0233e92907f2ce4e18ee2fdaac4ea834ca091dcec8e46f61a0806266bd623','authorS3':'f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4','emptyS4Stub':'2dab5017419a2ee28505c5594da8f22a492895f3ae30dd8afc70a6a0c52ddc1a'}}
(packet/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'targets':len(entries),'manifestSha256':hashfile(packet/'MANIFEST.json'),'bytes':sum(e['bytes'] for e in entries)}))
