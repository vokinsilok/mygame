"""Только полное guarded применение проверенного composite63; без запуска или изменений БД."""
from pathlib import Path
import hashlib,json,os,re,subprocess
R=Path('/Users/vokinsilok/DevGame');C=Path(__file__).resolve().parent
BASE=R/'work/s3-t3-integration/candidate-62-ui-boot-status-r2'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(name,value):
 with (C/name).open('x') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
promotion=C/'promotion-source-only.json'
assert sha(promotion)=='70fd6c055bb96971b1cad6f25a0af60f21e7e365be159dff2c438fca7ba74473'
m=json.loads(promotion.read_text());review=json.loads((C/'source-review-accepted.json').read_text())
assert review['promotion_sha256']==sha(promotion) and review['source_review_accepted'] is True
assert not (C/'applied.json').exists()
assert sha(BASE/'source-pins.json')==m['base_source_sha256']
old=json.loads((BASE/'source-pins.json').read_text());assert len(old)==589
assert all(sha(R/p)==h for p,h in old.items()),'BASE589_DRIFT'
for p,h in m['readonly_dependency_pins'].items():assert sha(R/p)==h,('READONLY_DEPENDENCY_DRIFT',p)
for x in m['changes']:
 p=R/x['path'];q=Path(x['staged_path'])
 assert not any(z.is_symlink() for z in (p,*p.parents,q,*q.parents))
 assert sha(q)==x['after_sha256']
 assert (not p.exists()) if x['kind']=='add' else sha(p)==x['before_sha256']
 if x['kind']=='add' and p.suffix=='.meta':
  guid=re.search(r'^guid: ([0-9a-f]{32})$',q.read_text(),re.M).group(1)
  found=subprocess.run(['rg','-l','-F','--glob','*.meta','guid: '+guid,str(R/'apps/unity/DevGame/Assets'),str(R/'packages')],capture_output=True,text=True,timeout=15)
  assert found.returncode==1 and not found.stdout.strip(),('NEW_GUID_COLLISION',guid)
for x in m['changes']:
 p=R/x['path'];p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(Path(x['staged_path']).read_bytes())
pins={p:sha(R/p) for p in old}
for x in m['changes']:pins[x['path']]=sha(R/x['path'])
pins.update(m['readonly_dependency_pins'])
assert all(sha(R/p)==h for p,h in pins.items())
modified=[p for p in old if pins[p]!=old[p]];added=[p for p in pins if p not in old]
assert set(modified)=={x['path'] for x in m['changes'] if x['kind']=='modify'}
save('source-pins.json',pins)
save('source-delta.json',{'before_manifest':sha(BASE/'source-pins.json'),'modified_existing':modified,'added_paths':added,'new_product_files':[x['path'] for x in m['changes'] if x['kind']=='add'],'added_paths_include_preexisting_readonly_model_dependencies_and_CA':True,'unchanged_old_sources':len(old)-len(modified)})
save('applied.json',{'status':'WORKING_SET_FINAL_VISUAL_BUDGET_REVIEWED_APPLIED','source_files':len(pins),'promotion_sha256':sha(promotion),'independent_source_review_accepted':True,'source_review':review,'no_gameplay_protocol_saveformat_physics_or_user_data_change':True,'not_runtime_visual_capacity_or_8h_PASS':True})
print(json.dumps({'status':'COMPOSITE63_APPLIED','source_files':len(pins),'source_sha256':sha(C/'source-pins.json'),'applied_sha256':sha(C/'applied.json'),'changed':len(modified),'added_flat_paths':len(added)}))
