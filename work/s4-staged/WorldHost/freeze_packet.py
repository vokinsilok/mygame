from pathlib import Path
import hashlib,json
root=Path('/Users/vokinsilok/DevGame');packet=root/'work/s4-staged/WorldHost';overlay=root/'work/s4-staged/composed/source-03/source-overlay'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
baselines=json.loads((packet/'COMPOSE_BASELINES.json').read_text())
for target in baselines['targets']:
 target['before_sha256']=target['baseline_sha256']
 original=root/target['path']
 if original.exists():target['original_sha256']=sha(original)
 meta=root/(target['path']+'.meta')
 if not meta.exists():meta=overlay/(target['path']+'.meta')
 target['meta_sha256']=sha(meta) if meta.exists() else None
baselines['requires']=['Main ZoneEvents S4ShelterStructure.BindScope + SameStructure revision']
(packet/'COMPOSE_BASELINES.json').write_text(json.dumps(baselines,ensure_ascii=False,indent=2)+'\n')
paths=[]
for sub in ['source','proposed']:
 for p in sorted((packet/sub).rglob('*')):
  if p.is_file():paths.append({'path':str(p.relative_to(root)),'sha256':sha(p),'bytes':p.stat().st_size})
for n in ['unifiedintegration.patch','COMPOSE_BASELINES.json','HANDOFF.md','CHECKPOINT.json']:
 p=packet/n;paths.append({'path':str(p.relative_to(root)),'sha256':sha(p),'bytes':p.stat().st_size})
manifest={'package':'WorldHost','parent':'S4_SOURCE_03','status':'written-source-only-not-integrated-not-compiled-not-tested-not-game','source_set_sha256':'5f410462120670f13653de8e6cd35d858d772aa19be3c4470b8ec9aab4f19213','new_csharp_files':4,'proposed_csharp_targets':len(baselines['targets']),'patch':'work/s4-staged/WorldHost/unifiedintegration.patch','requires':baselines['requires'],'checks_executed':[],'manual_source_inspection_only':True,'paths':paths}
(packet/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'newCSharp':4,'proposedTargets':len(baselines['targets']),'patchSha256':sha(packet/'unifiedintegration.patch'),'manifestSha256':sha(packet/'MANIFEST.json'),'compiled':False,'tested':False,'gameVerified':False}))
