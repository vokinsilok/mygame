#!/usr/bin/env python3
"""Root-only source application. Shared presentation file is deliberately NOT copied."""
from pathlib import Path
import argparse,json,hashlib,os,tempfile
p=argparse.ArgumentParser();p.add_argument('--apply',action='store_true');args=p.parse_args()
packet=Path(__file__).resolve().parent;repo=packet.parents[2];m=json.loads((packet/'MANIFEST.json').read_text())
h=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
for row in m['targets']:
 source=packet/row['source'];target=repo/row['target'];assert h(source)==row['afterSha256'],'Proposal drift'
 assert target.is_relative_to(repo/'apps/unity/DevGame/Assets/DevGame') or target.is_relative_to(repo/'tools/s4'),'Out of target scope'
 if row['beforeSha256'] is None:assert not target.exists(),'CreateNew target exists: '+row['target']
 else:assert target.exists() and h(target)==row['beforeSha256'],'Current target drift: '+row['target']
c=m['composition'];assert h(packet/c['basePreimage'])==c['beforeSha256'];assert h(packet/c['patch'])==c['patchSha256']
if not args.apply:print(json.dumps({'fullTargetsMatch':len(m['targets']),'sharedPatch':'validated source; Root composition pending','activeWritten':False}));raise SystemExit(0)
receipt=[]
for row in m['targets']:
 source=packet/row['source'];target=repo/row['target'];target.parent.mkdir(parents=True,exist_ok=True)
 fd,tmp=tempfile.mkstemp(prefix='.'+target.name+'.t4-',dir=target.parent)
 try:
  with os.fdopen(fd,'wb')as stream:stream.write(source.read_bytes());stream.flush();os.fsync(stream.fileno())
  os.chmod(tmp,0o755 if row['executable'] else 0o644);os.replace(tmp,target)
 finally:
  if os.path.exists(tmp):os.unlink(tmp)
 assert h(target)==row['afterSha256'];receipt.append({'target':row['target'],'sha256':h(target)})
(packet/'APPLY_RECEIPT.json').write_text(json.dumps({'schema':'devgame-t4-native-adapter-apply-v1','manifestSha256':h(packet/'MANIFEST.json'),'targets':receipt,'sharedPresentationCompositionPending':True,'unityExecuted':False},indent=2)+'\n')
print(json.dumps({'appliedFullTargets':len(receipt),'sharedPatch':'ROOT MUST MERGE BEFORE COMPILE','unityExecuted':False}))
