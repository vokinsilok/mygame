#!/usr/bin/env python3
"""Root-only explicit proposal application. Default is read-only check."""
import argparse,hashlib,json,os,tempfile
from pathlib import Path
p=argparse.ArgumentParser();p.add_argument('--apply',action='store_true');args=p.parse_args()
packet=Path(__file__).resolve().parent;repo=packet.parents[2]
manifest=json.loads((packet/'MANIFEST.json').read_text())
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
checked=[]
for row in manifest['targets']:
    target=repo/row['target'];source=packet/row['source']
    assert target.is_relative_to(repo/'apps/unity/DevGame/Assets/DevGame'),'Target outside authorized Assets scope'
    assert source.is_relative_to(packet/'proposed'),'Source outside proposal'
    assert sha(source)==row['afterSha256'],'Proposal drift: '+row['source']
    if row['beforeSha256'] is None:assert not target.exists(),'CreateNew target exists: '+row['target']
    else:assert target.exists() and sha(target)==row['beforeSha256'],'Current target drift: '+row['target']
    checked.append((row,source,target))
if not args.apply:print(json.dumps({'status':'preconditions match; no files written','targets':len(checked)}));raise SystemExit(0)
# All guards are checked before the first write. No Unity, tests, services or DB actions.
receipt=[]
for row,source,target in checked:
    target.parent.mkdir(parents=True,exist_ok=True)
    handle,tmp=tempfile.mkstemp(prefix='.'+target.name+'.s4-',dir=target.parent)
    try:
        with os.fdopen(handle,'wb') as out:out.write(source.read_bytes());out.flush();os.fsync(out.fileno())
        os.replace(tmp,target)
    finally:
        if os.path.exists(tmp):os.unlink(tmp)
    assert sha(target)==row['afterSha256']
    receipt.append({'target':row['target'],'beforeSha256':row['beforeSha256'],'afterSha256':sha(target)})
(packet/'APPLY_RECEIPT.json').write_text(json.dumps({'schema':'devgame-vehicle-visible-parts40-apply-v1','manifestSha256':sha(packet/'MANIFEST.json'),'targets':receipt,'unityExecuted':False},indent=2)+'\n')
print(json.dumps({'status':'applied source proposal; Unity not executed','targets':len(receipt)}))
