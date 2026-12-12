from pathlib import Path
import difflib,hashlib,json
root=Path(__file__).parent
repo=root.parents[2]
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def put(path,value):path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n')
f=root/'COMPOSE_BASELINES.json';doc=json.loads(f.read_text())
patch=[]
for row in doc['targets']:
 before=repo/row['baseline_file'];after=repo/row['proposed_file']
 row['after_sha256']=sha(after)
 patch.extend(difflib.unified_diff(before.read_text().splitlines(True),after.read_text().splitlines(True),fromfile='a/'+row['path'],tofile='b/'+row['path']))
(root/'integration.patch').write_text(''.join(patch))
parents=[]
for name in ['WorldLifecycle','DurableWorldFrames','WorldHost','VehicleAuthority']:
 p=repo/'work/s4-staged'/name/'MANIFEST.json';parents.append(dict(packet=name,path=str(p.relative_to(repo)),sha256=sha(p)))
doc.update(packet='S4_CORPSE_SPACE_1',parents=parents,patch='work/s4-staged/CorpseSpace/integration.patch',patch_sha256=sha(root/'integration.patch'),promotion='all-or-nothing scoped corpse replacement; no active writes')
put(f,doc)
copy_mapping={str(p.relative_to(root)):str(p.relative_to(root/'source')) for p in sorted((root/'source').rglob('*')) if p.is_file()}
outputs=[dict(path=str(p.relative_to(root)),sha256=sha(p)) for p in sorted(root.rglob('*')) if p.is_file() and p.name!='MANIFEST.json']
manifest=dict(format='devgame-s4-source-packet-v1',packet='S4_CORPSE_SPACE_1',status='written-source-only-not-integrated-not-compiled-not-tested-not-game',parents=parents,existing_targets=len(doc['targets']),new_csharp_files=1,copy_mapping=copy_mapping,outputs=outputs)
put(root/'MANIFEST.json',manifest)
print('CorpseSpace packaged:',len(doc['targets']),'existing targets,',len(copy_mapping),'new file mappings; manifest',sha(root/'MANIFEST.json'))
