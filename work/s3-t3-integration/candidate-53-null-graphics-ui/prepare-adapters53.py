"""Подготовка исходников52→53 после coherent build; без runtime/bindings/traffic/SQL."""
from pathlib import Path
import ast,hashlib,json,re,sys
R=Path('/Users/vokinsilok/DevGame')
OLD=R/'work/s3-t3-load/candidate52-load-adapters-staged'
NEW=R/'work/s3-t3-load/candidate53-load-adapters-staged'
C52=R/'work/s3-t3-integration/candidate-52-inventory-validation'
C53=R/'work/s3-t3-integration/candidate-53-null-graphics-ui'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
assert sha(OLD/'prepare-awake52-v13.py')=='568750a90537b21b8e21035c48801c1121d787ad916b3fe5bc7238175f3daa32'
s52=json.loads((C52/'source-pins.json').read_text());s53=json.loads((C53/'source-pins.json').read_text())
s41=json.loads((R/'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json').read_text())
assert s52.keys()==s53.keys()==s41.keys() and len(s53)==587
assert all(sha(R/k)==v for k,v in s53.items())
assert sum(s52[k]!=s53[k] for k in s52)==1
delta=[k for k in s41 if s41[k]!=s53[k]];assert len(delta)==14
assert json.loads((C53/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT'
assert json.loads((C53/'FROZEN_BUILD_HASHES.json').read_text())['builds']['LinuxARM64r38']['full_file_count']==958
NEW.mkdir();G=NEW/'generated53-r1';G.mkdir();changes=[]
donor=R/'work/s3-t3-integration/candidate-49-main-thread-lane-b0/prepare-adapters49.py'
source=donor.read_text();tree=ast.parse(source);fn=next(n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name=='clone')
exec(compile(ast.get_source_segment(source,fn),str(donor)+'::clone','exec'))
base=[('candidate-52-inventory-validation','candidate-53-null-graphics-ui'),('candidate52','candidate53'),('generated52','generated53'),('current52','current53'),('CURRENT52','CURRENT53'),('canonical52','canonical53'),('Mac52','Mac53'),('LinuxARM64r37','LinuxARM64r38'),('Linux37','Linux38'),('SOURCE52','SOURCE53'),('BUILD52','BUILD53'),('C52','C53')]
base += [(sha(C52/p),sha(C53/p)) for p in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
reader=clone(OLD/'generated52-r1/Root-preflight-current52-workers2-live-pid-v2.py',G/'Root-preflight-current53-workers2-live-pid-v2.py',base)
common=clone(OLD/'generated52-r1/Root-live-common-rate2-candidate52-proof-v4.py',G/'Root-live-common-rate2-candidate53-proof-v4.py',base+[(sha(OLD/'generated52-r1/Root-preflight-current52-workers2-live-pid-v2.py'),sha(reader))])
factory=clone(OLD/'prepare-awake52-v13.py',NEW/'prepare-awake53-v13.py',base+[('assert len(delta)==13','assert len(delta)==14'),('canonical41_to52_source_deltas13','canonical41_to53_source_deltas14')])
parser=clone(OLD/'profile-phase37-v2.py',NEW/'profile-phase37-v2.py',base+[('ROOT52','ROOT53')])
out={'status':'SOURCE_ONLY_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'clone_function_source':ref(donor),'source52_to53_delta1':[k for k in s52 if s52[k]!=s53[k]],'source41_to53_delta14':delta,'current_source':ref(C53/'source-pins.json'),'current_build':ref(C53/'FROZEN_BUILD_HASHES.json'),'factory':ref(factory),'reader':ref(reader),'common':ref(common),'parser':ref(parser)}
with (NEW/'preparation-core-proof.json').open('x') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'factory':ref(factory),'reader':ref(reader),'common':ref(common),'delta':len(delta)}))
