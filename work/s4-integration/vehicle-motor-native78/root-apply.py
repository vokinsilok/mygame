"""Root-only create-new применение диагностических исходников; продукт не исправляет."""
from pathlib import Path
import argparse,hashlib,json,shutil
R=Path(__file__).resolve().parents[3];B=Path(__file__).resolve().parent
p=argparse.ArgumentParser();p.add_argument('--execute',action='store_true');a=p.parse_args();j=json.loads((B/'PINS.json').read_text())
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
for name in j['guardedNewTargets']:assert not (R/name).exists(),'NEW_DIAGNOSTIC_PATH_REQUIRED'
for name,h in j['helpersSha256'].items():assert sha(B/name)==h,'HELPER_PIN'
for name,h in j['protectedOnly'].items():assert (R/name).is_file() and sha(R/name)==h,'PROTECTED_SOURCE_PIN'
inputs=json.loads((B/j['actualInputs']).read_text())
for v in inputs['inputs']:assert sha(R/'apps/unity/DevGame'/v['asset'])==v['sha256'],'INPUT_PIN'
for t in j['targets']:
 assert t['before']=='MUST_NOT_EXIST' and not (R/t['target']).exists(),'TARGET_MUST_BE_NEW'
 assert sha(B/t['proposed'])==t['afterSha256'],'PROPOSAL_PIN'
print(json.dumps({'checkedTargets':len(j['targets']),'executed':a.execute,'productFix':False}))
if a.execute:
 for t in j['targets']:
  dst=R/t['target'];dst.parent.mkdir(parents=True,exist_ok=True)
  with dst.open('xb') as f:f.write((B/t['proposed']).read_bytes())
 with (B/'APPLIED.json').open('x') as f:json.dump({'schema':'devgame-vehicle78-diagnostic-apply-v1','targets':j['targets'],'gamePass':False},f,indent=2);f.write('\n')
