"""Только source preparation после coherent49; runtime/bindings/traffic не запускает."""
from pathlib import Path
import ast,hashlib,json,re,sys

R=Path('/Users/vokinsilok/DevGame')
OLD=R/'work/s3-t3-load/candidate48-load-adapters-staged'
NEW=R/'work/s3-t3-load/candidate49-load-adapters-staged'
C48=R/'work/s3-t3-integration/candidate-48-view-copy-supply'
C49=R/'work/s3-t3-integration/candidate-49-main-thread-lane-b0'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
assert sys.argv[1:]==['--prepare-source-only']
assert sha(OLD/'prepare-awake48-v13.py')=='fb581f8f707f6b1b92111f3f7fd247799a4be559361677a5252a4b62c553404f'
s48=json.loads((C48/'source-pins.json').read_text());s49=json.loads((C49/'source-pins.json').read_text())
s41=json.loads((R/'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json').read_text())
assert s48.keys()==s49.keys()==s41.keys() and len(s49)==587
assert all(sha(R/p)==h for p,h in s49.items())
delta=[p for p in s41 if s41[p]!=s49[p]];assert len(delta)==12
assert json.loads((C49/'build-sequence-complete.json').read_text())['status']=='ALL_THREE_BUILDS_EXIT0_SOURCES_EXACT'
NEW.mkdir();G=NEW/'generated49-r1';G.mkdir();changes=[]
base=[('candidate-48-view-copy-supply','candidate-49-main-thread-lane-b0'),('candidate48','candidate49'),('generated48','generated49'),('current48','current49'),('Current48','Current49'),('CURRENT48','CURRENT49'),('canonical48','canonical49'),('Mac48','Mac49'),('LinuxARM64r33','LinuxARM64r34'),('SOURCE48','SOURCE49'),('BUILD48','BUILD49'),('C48','C49')]
base += [(sha(C48/p),sha(C49/p)) for p in ['source-pins.json','FROZEN_BUILD_HASHES.json','compile-witness.json']]
base += [('server957_exact','server958_exact'),('==957','==958'),('=957;','=958;'),("'server_full_bundle_files': 957","'server_full_bundle_files': 958"),("len(server['files']) == 957","len(server['files']) == 958"),('== 957','== 958'),('refs/957count','refs/958count')]
def clone(old,new,pairs):
    before=old.read_text();mapping=dict(pairs);assert len(mapping)==len(pairs)
    pattern=re.compile('|'.join(re.escape(k) for k in sorted(mapping,key=len,reverse=True)))
    used=set();after=pattern.sub(lambda m:(used.add(m.group()),mapping[m.group()])[1],before)
    active={k:mapping[k] for k in used};inverse={v:k for k,v in active.items()};assert len(inverse)==len(active)
    backpattern=re.compile('|'.join(re.escape(k) for k in sorted(inverse,key=len,reverse=True)))
    assert backpattern.sub(lambda m:inverse[m.group()],after)==before
    oldhex=set(re.findall(r'[0-9a-f]{64}',before));newhex=set(re.findall(r'[0-9a-f]{64}',after))
    allowed={v for k,v in pairs if re.fullmatch('[0-9a-f]{64}',k) and re.fullmatch('[0-9a-f]{64}',v)}
    assert newhex-oldhex<=allowed,'UNEXPLAINED_HEX_CHANGE'
    ast.parse(after)
    with new.open('x') as f:f.write(after)
    changes.append({'old':ref(old),'new':ref(new),'simultaneous_literal_replacements':active,'full_inverse_exact':True,'all_new_hex_literals_explicit_whole_hash_substitutions':True})
    return new
reader=clone(OLD/'generated48-r1/Root-preflight-current48-workers2-live-pid-v2.py',G/'Root-preflight-current49-workers2-live-pid-v2.py',base+[('Linux29','Linux34')])
common=clone(OLD/'generated48-r1/Root-live-common-rate2-candidate48-proof-v4.py',G/'Root-live-common-rate2-candidate49-proof-v4.py',base+[(sha(OLD/'generated48-r1/Root-preflight-current48-workers2-live-pid-v2.py'),sha(reader))])
factory=clone(OLD/'prepare-awake48-v13.py',NEW/'prepare-awake49-v13.py',base+[('assert len(delta)==12','assert len(delta)==12'),('canonical41_to48_source_deltas12','canonical41_to49_source_deltas13')])
parser=clone(OLD/'profile-phase37-v2.py',NEW/'profile-phase37-v2.py',base+[('ROOT48','ROOT49')])
with (NEW/'preparation-core-proof.json').open('x') as f:json.dump({'status':'SOURCE_ONLY_NO_RUNTIME_BINDINGS_OR_EXECUTION','changes':changes,'source41_to49_delta12':delta,'current_source':ref(C49/'source-pins.json'),'current_build':ref(C49/'FROZEN_BUILD_HASHES.json'),'factory':ref(factory),'reader':ref(reader),'common':ref(common),'parser':ref(parser)},f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'factory':ref(factory),'reader':ref(reader),'common':ref(common),'delta':len(delta)}))
