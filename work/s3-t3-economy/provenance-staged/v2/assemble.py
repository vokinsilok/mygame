"""QA v2 delta over immutable v1; inspect AST/hashes only, no runtime imports."""
from pathlib import Path
import ast
import difflib
import hashlib
import json
BASE=Path(__file__).resolve().parent
ROOT=BASE.parents[3]
V1=BASE.parent
PRODUCT=ROOT/'work/s3-t3-economy/craft-replay-staged'
sha=lambda path:hashlib.sha256(path.read_bytes()).hexdigest()
assert sha(V1/'staged.patch')=='39cc43279def2ab4edd8bdd31dfd3ad6770cde4949abc18bd5982fc672729306'
assert sha(PRODUCT/'staged.patch')=='707f085996aaf06a6fa00ed858687030b081e29e5743c747a00ca077255b1beb'
product=json.loads((PRODUCT/'manifest.json').read_text())
assert all(sha(ROOT/name)==row['after'] for name,row in product['files'].items()),'Product must remain at reviewed after SHA; never roll it back'
initial=json.loads((V1/'active-before-sha256.json').read_text())
assert all(sha(ROOT/name)==value for name,value in initial.items()),'Active QA helper changed; rebase staged v1/v2 before integration'
preimages=json.loads((BASE/'before-sha256.json').read_text())
patch=[];files={}
for name,value in preimages.items():
    before=BASE/'before'/name;after=BASE/'after'/name
    assert sha(before)==value==sha(V1/'after'/name)
    patch.extend(difflib.unified_diff(before.read_text().splitlines(True),after.read_text().splitlines(True),fromfile='a/'+name,tofile='b/'+name))
    files[name]={'before':value,'after':sha(after)}
(BASE/'staged.patch').write_text(''.join(patch))
(BASE/'beforeSHA.txt').write_text('# Apply after immutable QA v1, with reviewed product already at after SHA.\n'+''.join(value+'  '+name+'\n' for name,value in preimages.items()))
ast.parse((BASE/'after/tools/s3/provenance-route.py').read_text())
helper=(BASE/'after/apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs').read_text()
assert 'stopAfterPending&&(action!="CraftBandage"||savedReplay)' in helper
assert '["terminal"]=false' in helper and 'production_pending_observed' in helper
runner=(BASE/'after/tools/s3/provenance-route.py').read_text()
assert 'await a.stop()' in runner and 'await a.boot(reconnect=True)' in runner
assert 'replay=True, result=2' in runner and 'C1_SOLD_RESULT_REPLAY' in runner
result={'mode':'STAGED QA v2 delta, not applied/run', 'patch_sha256':sha(BASE/'staged.patch'),'files':files,
    'dependencies':{'product_patch':product['patch_sha256'],'product_active_after_sha':{n:r['after'] for n,r in product['files'].items()},'qa_v1_patch':sha(V1/'staged.patch')},
    'apply_order':['product already applied after matching SHA','QA v1','this QA v2 delta'],
    'checks':'runner AST + source contract + dependency/preimage SHA only',
    'ordinary_actor_only':[8,9],'no_seed_reset_database_write':True,
    'product_state':'source-ready per existing reviewer, applied by root; active source never written by QA v2',
    'runtime_prerequisite':'close old manual preview/Linux8; coherent instrumented Mac22/Linux9 or newer explicitly selected by root',
    'compile_runs':0,'runtime_runs':0,'test_runs':0,'typed_readback_pending':True,'t3_go':False}
(BASE/'manifest.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
(BASE/'source-sha256.json').write_text(json.dumps({name:sha(ROOT/name) for name in [*product['files'],*initial,
    'tools/s3/economic-route.py','tools/s3/gameplay-probe.py','apps/unity/DevGame/Assets/DevGame/S1/Server/S3HistoryServer.cs']},indent=2)+'\n')
print(json.dumps({'patch_sha256':result['patch_sha256'],'files':len(files),'product_matches_reviewed_after':True,'v1_unchanged':True,'AST':'parsed','runtime_compile_tests':'NOT RUN'},indent=2))
