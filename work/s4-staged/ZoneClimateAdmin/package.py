from pathlib import Path
import hashlib,json,difflib,uuid
pkg=Path(__file__).resolve().parent;root=pkg.parents[2]
def sha(data):return hashlib.sha256(data).hexdigest()
def dump(path,data):path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n')
base=json.loads((pkg/'BASELINES.pending.json').read_text())
parent_paths={'WorldHost':root/'work/s4-staged/WorldHost/MANIFEST.json','LiveProfiles':root/'work/s4-staged/LiveProfiles/MANIFEST.json','Source03':root/'work/s4-staged/composed/source-03/COMPOSITION.json','DurableWorldFrames':root/'work/s4-staged/DurableWorldFrames/MANIFEST.json','ArtifactRestoreDependency':root/'work/s4-staged/ArtifactRestore/MANIFEST.json'}
parents={name:{'path':str(path.relative_to(root)),'sha256':sha(path.read_bytes())}for name,path in parent_paths.items()}
patch=[];entries=[]
for target,entry in sorted(base.items()):
 source=root/entry['source'];before=source.read_bytes()
 if sha(before)!=entry['before_sha256']:raise RuntimeError('Frozen input changed: '+target)
 after=(pkg/'proposed'/target).read_bytes();dest=pkg/'baseline'/target;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(before)
 entries.append(dict(target=target,**entry,after_sha256=sha(after),before_bytes=len(before),after_bytes=len(after),baseline_copy=str(dest.relative_to(pkg)),proposed=str((pkg/'proposed'/target).relative_to(pkg))))
 patch.append('diff --git a/'+target+' b/'+target+'\n'+''.join(difflib.unified_diff(before.decode().splitlines(True),after.decode().splitlines(True),fromfile='a/'+target,tofile='b/'+target)))
(pkg/'integration.patch').write_text(''.join(patch))
mapping={}
for source in sorted((pkg/'source').rglob('*.cs')):
 target=str(source.relative_to(pkg/'source'));meta=source.with_suffix('.cs.meta');guid=uuid.uuid5(uuid.NAMESPACE_URL,'devgame:s4-zone-climate-admin:'+target).hex;meta.write_text('fileFormatVersion: 2\nguid: '+guid+'\n')
 for path in [source,meta]:mapping[str(path.relative_to(pkg))]=str(path.relative_to(pkg/'source'))
dump(pkg/'copy_mapping.json',mapping)
dump(pkg/'COMPOSE_BASELINES.json',{'format':'DEVGAME_S4_ZONE_CLIMATE_ADMIN_BASELINES_1','parents':parents,'source_only':True,'baseline_inputs_unchanged_when_packaged':True,'targets':entries,'manual_merge_required':['DurableWorldFrames RunS4WorldTick body + our optional gateHeld/conditional acquire-release and WatchS4WorldEdit','WorldLifecycle/Main bootstrap before RestoreS4WorldHost reconfigure','Root timing43 S3World/Commands/Projection/Calendar/S2Survival overlaps; do not overwrite active files','Main ZoneUI+LiveProfiles S3Hud combined editor'],'new_files_only':mapping})
artifacts=[]
for path in sorted([*(pkg/'proposed').rglob('*'),*(pkg/'source').rglob('*'),pkg/'integration.patch',pkg/'COMPOSE_BASELINES.json',pkg/'copy_mapping.json',pkg/'HANDOFF.md',pkg/'CHECKPOINT.json']):
 if path.is_file():artifacts.append({'path':str(path.relative_to(pkg)),'sha256':sha(path.read_bytes()),'bytes':path.stat().st_size})
manifest={'package':'S4_ZONE_CLIMATE_ADMIN_1','date':'2026-11-07','written':True,'mode':'source-only-staged','active_applied':False,'siblings_written':False,'compiled':False,'tested':False,'unity_imported':False,'game_verified':False,'independent_review':'not-run; unified T4','parent_manifests':parents,'counts':{'modified_csharp':len(entries),'new_csharp':2,'new_meta':2,'numeric_zone_climate_settings':88},'patch':'integration.patch','baselines':'COMPOSE_BASELINES.json','copy_mapping':'copy_mapping.json','checks_performed':['targeted source reading and source authoring','baseline/output SHA256 inventory and patch packaging only'],'checks_not_performed':['compiler','tests','Unity','services/DB/UI','independent review','game','capacity'],'remaining':['guarded composition after T3 and coherent build','unified T4 review/game/durable/race/UNKNOWN/phase/dose checks','compose Main ArtifactRestore exact legacy-UID verifier; advanced births/census remains separate','unlisted authored content/live knobs remain outside this packet'],'outputs':artifacts}
dump(pkg/'MANIFEST.json',manifest)
print(json.dumps({'modified_csharp':len(entries),'new_files':len(mapping),'manifest_sha256':sha((pkg/'MANIFEST.json').read_bytes()),'baselines_sha256':sha((pkg/'COMPOSE_BASELINES.json').read_bytes()),'patch_sha256':sha((pkg/'integration.patch').read_bytes()),'handoff_sha256':sha((pkg/'HANDOFF.md').read_bytes()),'parents':parents},ensure_ascii=False))
