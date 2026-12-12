"""Подготовка исходников51→52 после coherent build; без runtime/bindings/traffic/SQL."""
from pathlib import Path
import ast,hashlib,json,re,sys
R=Path('/Users/vokinsilok/DevGame')
OLD=R/'work/s3-t3-load/candidate51-load-adapters-staged'
NEW=R/'work/s3-t3-load/candidate52-load-adapters-staged'
C51=R/'work/s3-t3-integration/candidate-51-frame-budget32'
C52=R/'work/s3-t3-integration/candidate-52-inventory-validation'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
assert sha(OLD/'prepare-awake51-v13.py')=='149bf365c244392c3aeed7c7ef4d6785bf6842f796203e81411547f2a1c29086'
s51=json.loads((C51/'source-pins.json').read_text());s52=json.loads((C52/'source-pins.json').read_text())
s41=json.loads((R/'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json').read_text())
assert s51.keys()==s52.keys()==s41.keys() and len(s52)==587
assert all(sha(R/k)==v for k,v in s52.items())
assert sum(s51[k]!=s52[k] for k in s51)==2
delta=[k for k in s41 if s41[k]!=s52[k]];assert len(delta)==13
assert json.loads((C52/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT'
assert json.loads((C52/'FROZEN_BUILD_HASHES.json').read_text())['builds']['LinuxARM64r37']['full_file_count']==958
NEW.mkdir();G=NEW/'generated52-r1';G.mkdir();changes=[]
donor=R/'work/s3-t3-integration/candidate-49-main-thread-lane-b0/prepare-adapters49.py'
source=donor.read_text();tree=ast.parse(source);fn=next(n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name=='clone')
exec(compile(ast.get_source_segment(source,fn),str(donor)+'::clone','exec'))
base=[('candidate-51-frame-budget32','candidate-52-inventory-validation'),('candidate51','candidate52'),('generated51','generated52'),('current51','current52'),('CURRENT51','CURRENT52'),('canonical51','canonical52'),('Mac51','Mac52'),('LinuxARM64r36','LinuxARM64r37'),('Linux36','Linux37'),('SOURCE51','SOURCE52'),('BUILD51','BUILD52'),('C51','C52')]
base += [(sha(C51/p),sha(C52/p)) for p in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
reader=clone(OLD/'generated51-r1/Root-preflight-current51-workers2-live-pid-v2.py',G/'Root-preflight-current52-workers2-live-pid-v2.py',base)
common=clone(OLD/'generated51-r1/Root-live-common-rate2-candidate51-proof-v4.py',G/'Root-live-common-rate2-candidate52-proof-v4.py',base+[(sha(OLD/'generated51-r1/Root-preflight-current51-workers2-live-pid-v2.py'),sha(reader))])
factory=clone(OLD/'prepare-awake51-v13.py',NEW/'prepare-awake52-v13.py',base+[('assert len(delta)==12','assert len(delta)==13'),('canonical41_to51_source_deltas12','canonical41_to52_source_deltas13')])
parser=clone(OLD/'profile-phase37-v2.py',NEW/'profile-phase37-v2.py',base+[('ROOT51','ROOT52')])
out={'status':'SOURCE_ONLY_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'clone_function_source':ref(donor),'source51_to52_delta2':[k for k in s51 if s51[k]!=s52[k]],'source41_to52_delta13':delta,'current_source':ref(C52/'source-pins.json'),'current_build':ref(C52/'FROZEN_BUILD_HASHES.json'),'factory':ref(factory),'reader':ref(reader),'common':ref(common),'parser':ref(parser)}
with (NEW/'preparation-core-proof.json').open('x') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'factory':ref(factory),'reader':ref(reader),'common':ref(common),'delta':len(delta)}))
