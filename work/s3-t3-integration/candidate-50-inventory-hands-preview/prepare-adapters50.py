"""Подготовка исходников49→50: без runtime/bindings/traffic/SQL."""
from pathlib import Path
import ast,hashlib,json,re,sys
R=Path('/Users/vokinsilok/DevGame')
OLD=R/'work/s3-t3-load/candidate49-load-adapters-staged'
NEW=R/'work/s3-t3-load/candidate50-load-adapters-staged'
C49=R/'work/s3-t3-integration/candidate-49-main-thread-lane-b0'
C50=R/'work/s3-t3-integration/candidate-50-inventory-hands-preview'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
assert sha(OLD/'prepare-awake49-v13.py')=='fbc2d5b3b1b308342dd1a17e7bffe06050353bfc2f5e3c87588506310f951ace'
s49=json.loads((C49/'source-pins.json').read_text());s50=json.loads((C50/'source-pins.json').read_text())
s41=json.loads((R/'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json').read_text())
assert s49.keys()==s50.keys()==s41.keys() and len(s50)==587
assert all(sha(R/k)==v for k,v in s50.items())
assert sum(s49[k]!=s50[k] for k in s49)==1
delta=[k for k in s41 if s41[k]!=s50[k]];assert len(delta)==12
assert json.loads((C50/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT'
assert json.loads((C50/'FROZEN_BUILD_HASHES.json').read_text())['builds']['LinuxARM64r35']['full_file_count']==958
NEW.mkdir();G=NEW/'generated50-r1';G.mkdir();changes=[]
# Та же уже проверенная функция simultaneous longest-match/full inverse/whole64hex whitelist.
donor=R/'work/s3-t3-integration/candidate-49-main-thread-lane-b0/prepare-adapters49.py'
source=donor.read_text();tree=ast.parse(source);fn=next(n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name=='clone')
exec(compile(ast.get_source_segment(source,fn),str(donor)+'::clone','exec'))
base=[('candidate-49-main-thread-lane-b0','candidate-50-inventory-hands-preview'),('candidate49','candidate50'),('generated49','generated50'),('current49','current50'),('CURRENT49','CURRENT50'),('canonical49','canonical50'),('Mac49','Mac50'),('LinuxARM64r34','LinuxARM64r35'),('Linux34','Linux35'),('SOURCE49','SOURCE50'),('BUILD49','BUILD50'),('C49','C50')]
base += [(sha(C49/p),sha(C50/p)) for p in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
reader=clone(OLD/'generated49-r1/Root-preflight-current49-workers2-live-pid-v2.py',G/'Root-preflight-current50-workers2-live-pid-v2.py',base)
common=clone(OLD/'generated49-r1/Root-live-common-rate2-candidate49-proof-v4.py',G/'Root-live-common-rate2-candidate50-proof-v4.py',base+[(sha(OLD/'generated49-r1/Root-preflight-current49-workers2-live-pid-v2.py'),sha(reader))])
factory=clone(OLD/'prepare-awake49-v13.py',NEW/'prepare-awake50-v13.py',base+[('canonical41_to49_source_deltas13','canonical41_to50_source_deltas12')])
parser=clone(OLD/'profile-phase37-v2.py',NEW/'profile-phase37-v2.py',base+[('ROOT49','ROOT50')])
out={'status':'SOURCE_ONLY_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'clone_function_source':ref(donor),'source41_to50_delta12':delta,'current_source':ref(C50/'source-pins.json'),'current_build':ref(C50/'FROZEN_BUILD_HASHES.json'),'factory':ref(factory),'reader':ref(reader),'common':ref(common),'parser':ref(parser)}
with (NEW/'preparation-core-proof.json').open('x') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'factory':ref(factory),'reader':ref(reader),'common':ref(common),'delta':len(delta)}))
