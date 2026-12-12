from pathlib import Path
import hashlib,json,uuid,difflib
packet=Path(__file__).resolve().parent;repo=packet.parents[2];overlay=packet/'proposed'
h=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
before=json.loads((packet/'BEFORE.json').read_text())
for p in list(overlay.rglob('*')):
 if not p.is_file()or p.suffix=='.meta':continue
 rel=p.relative_to(overlay);meta=p.with_name(p.name+'.meta');existing=(repo/rel).with_name(p.name+'.meta')
 if existing.exists():meta.write_bytes(existing.read_bytes())
 else:
  guid=uuid.uuid5(uuid.NAMESPACE_URL,'devgame:vehicle-visible-parts40:'+rel.as_posix()).hex
  importer='MonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n' if p.suffix=='.cs' else 'ShaderImporter:\n  externalObjects: {}\n  defaultTextures: []\n  nonModifiableTextures: []\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
  meta.write_text('fileFormatVersion: 2\nguid: '+guid+'\n'+importer)
folder=Path('apps/unity/DevGame/Assets/DevGame/S4/Resources')
if not (repo/folder).exists():
 p=overlay/Path(str(folder)+'.meta');p.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame:vehicle-visible-parts40:'+folder.as_posix()).hex+'\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
rows=[];(packet/'patches').mkdir(exist_ok=True)
for p in sorted(overlay.rglob('*')):
 if not p.is_file():continue
 rel=p.relative_to(overlay).as_posix();current=repo/rel;old=before.get(rel)
 if current.exists():assert old is not None and h(current)==old,'Current target drift:'+rel
 else:assert old is None,'Current target missing:'+rel
 rows.append({'target':rel,'source':'proposed/'+rel,'beforeSha256':old,'afterSha256':h(p),'bytes':p.stat().st_size})
 if old and p.suffix=='.cs':
  original=(packet/'preimages'/rel).read_text();patch=''.join(difflib.unified_diff(original.splitlines(True),p.read_text().splitlines(True),fromfile='a/'+rel,tofile='b/'+rel,n=3));(packet/'patches'/(p.name+'.patch')).write_text(patch)
evidence=json.loads((packet/'MAPPING-EVIDENCE.json').read_text())
inputs=[{'path':'apps/unity/DevGame/'+m['prefab'],'sha256':m['prefabSha256']} for m in evidence['models']]
for rel in ['apps/unity/DevGame/Assets/DevGame/S4/Content/ActorsVehicles/v5/BallisticsFinalization/v1/COMPLETE.json','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4VehicleBallisticRig.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S4Vehicles.cs','apps/unity/DevGame/Assets/DevGame/S1/Server/S4LiveConfigurationServer.cs']:
 inputs.append({'path':rel,'sha256':h(repo/rel)})
m={'schema':'devgame-vehicle-visible-parts40-proposal-v1','status':'source only; not compiled/executed/game/art PASS','targets':rows,'inputs':inputs,'noPrefabMutation':True,'rendererMatrix':{'models':9,'lodsPerModel':3,'rendererPaths':2157,'runtimeGuessFallback':False,'data':'embedded in S4VehicleVisiblePartsCatalog.cs'},'readinessCalls':['DevGame.S1.S4VehicleVisiblePartsCatalog.ValidatePrefab(prefab)','DevGame.S1.S4VehicleVisiblePartsCatalog.RequireDamageShader()'],'shaderAsset':'Assets/DevGame/S4/Resources/S4VehiclePartsRemains.shader','shaderResource':'S4VehiclePartsRemains','projection':'post-committed immutable fleet masks; no UID/owner/cargo/rights/amounts','visualChangesOnly':['Renderer.forceRenderingOff','Renderer.sharedMaterials','Renderer MaterialPropertyBlock'], 'unchanged':['solver/query colliders/GOActive/rig transforms','25FBX/maps/clips','v5prefab/meta/GUID/NetworkHash','ballistic/durable algorithms'],'proof':{'sourceInspected':True,'activeWritten':False,'unityEditorBuildTestsServicesDbRun':False},'limitations':['Root must add exact census+shader guard and update relevant SceneContractPins before build66','Dedicated UNITY_SERVER skips stripped rendering catalog checks; Editor prebuild census validates original prefabs','Damage shader/import, masks and actual repair/remove/rejoin gameplay require Root T4','Hidden internal fuel/fluid/covered engines have no external renderer in original source geometry; presence remains projected without removing body cover']}
(packet/'MANIFEST.json').write_text(json.dumps(m,ensure_ascii=False,indent=2)+'\n')
(packet/'PINS.json').write_text(json.dumps({'targets':rows,'inputs':inputs},indent=2)+'\n')
print(json.dumps({'targets':len(rows),'bytes':sum(r['bytes']for r in rows),'manifestSha256':h(packet/'MANIFEST.json')}))
