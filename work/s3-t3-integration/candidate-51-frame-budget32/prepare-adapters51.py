"""Подготовка исходников50→51: без runtime/bindings/traffic/SQL."""
from pathlib import Path
import ast,hashlib,json,re,sys
R=Path('/Users/vokinsilok/DevGame')
OLD=R/'work/s3-t3-load/candidate50-load-adapters-staged'
NEW=R/'work/s3-t3-load/candidate51-load-adapters-staged'
C50=R/'work/s3-t3-integration/candidate-50-inventory-hands-preview'
C51=R/'work/s3-t3-integration/candidate-51-frame-budget32'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
assert sha(OLD/'prepare-awake50-v13.py')=='828e7dfb2867617fdebaa3ebf45843a031a19cf9f6d5e220f8304e0d3c99e6a3'
s50=json.loads((C50/'source-pins.json').read_text());s51=json.loads((C51/'source-pins.json').read_text())
s41=json.loads((R/'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json').read_text())
assert s50.keys()==s51.keys()==s41.keys() and len(s51)==587
assert all(sha(R/k)==v for k,v in s51.items())
assert sum(s50[k]!=s51[k] for k in s50)==1
delta=[k for k in s41 if s41[k]!=s51[k]];assert len(delta)==12
assert json.loads((C51/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT'
assert json.loads((C51/'FROZEN_BUILD_HASHES.json').read_text())['builds']['LinuxARM64r36']['full_file_count']==958
NEW.mkdir();G=NEW/'generated51-r1';G.mkdir();changes=[]
# Та же уже проверенная функция simultaneous longest-match/full inverse/whole64hex whitelist.
donor=R/'work/s3-t3-integration/candidate-49-main-thread-lane-b0/prepare-adapters49.py'
source=donor.read_text();tree=ast.parse(source);fn=next(n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name=='clone')
exec(compile(ast.get_source_segment(source,fn),str(donor)+'::clone','exec'))
base=[('candidate-50-inventory-hands-preview','candidate-51-frame-budget32'),('candidate50','candidate51'),('generated50','generated51'),('current50','current51'),('CURRENT50','CURRENT51'),('canonical50','canonical51'),('Mac50','Mac51'),('LinuxARM64r35','LinuxARM64r36'),('Linux35','Linux36'),('SOURCE50','SOURCE51'),('BUILD50','BUILD51'),('C50','C51')]
base += [(sha(C50/p),sha(C51/p)) for p in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
reader=clone(OLD/'generated50-r1/Root-preflight-current50-workers2-live-pid-v2.py',G/'Root-preflight-current51-workers2-live-pid-v2.py',base)
common=clone(OLD/'generated50-r1/Root-live-common-rate2-candidate50-proof-v4.py',G/'Root-live-common-rate2-candidate51-proof-v4.py',base+[(sha(OLD/'generated50-r1/Root-preflight-current50-workers2-live-pid-v2.py'),sha(reader))])
factory=clone(OLD/'prepare-awake50-v13.py',NEW/'prepare-awake51-v13.py',base+[('canonical41_to50_source_deltas12','canonical41_to51_source_deltas12')])
parser=clone(OLD/'profile-phase37-v2.py',NEW/'profile-phase37-v2.py',base+[('ROOT50','ROOT51')])
out={'status':'SOURCE_ONLY_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'clone_function_source':ref(donor),'source41_to51_delta12':delta,'current_source':ref(C51/'source-pins.json'),'current_build':ref(C51/'FROZEN_BUILD_HASHES.json'),'factory':ref(factory),'reader':ref(reader),'common':ref(common),'parser':ref(parser)}
with (NEW/'preparation-core-proof.json').open('x') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'factory':ref(factory),'reader':ref(reader),'common':ref(common),'delta':len(delta)}))
