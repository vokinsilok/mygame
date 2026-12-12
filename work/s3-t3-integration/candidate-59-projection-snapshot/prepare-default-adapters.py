from pathlib import Path
import ast,hashlib,json,re
R=Path('/Users/vokinsilok/DevGame');C=Path(__file__).resolve().parent;C0=R/'work/s3-t3-integration/candidate-58-view-survival-throttle';O=R/'work/s3-t3-load/candidate58-load-adapters-staged';D=R/'work/s3-t3-load/candidate59-load-adapters-staged';G=D/'generated59-r1';D.mkdir();G.mkdir();sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();ref=lambda p:{'path':str(p),'sha256':sha(p)}
def save(p,v):
 with p.open('x') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
def literal(s,m):
 used={};pat=re.compile('|'.join(re.escape(k) for k in sorted(m,key=len,reverse=True)))
 def sub(x):used[x[0]]=m[x[0]];return m[x[0]]
 out=pat.sub(sub,s);rev={v:k for k,v in used.items()};assert len(rev)==len(used);back=re.compile('|'.join(re.escape(k) for k in sorted(rev,key=len,reverse=True))).sub(lambda x:rev[x[0]],out);assert back==s;return out,used
pins=json.loads((C/'source-pins.json').read_text());assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items());f=json.loads((C/'FROZEN_BUILD_HASHES.json').read_text());meta=Path(f['builds']['LinuxARM64r44']['path'])/'DevGameS1Server_Data/il2cpp_data/Metadata/global-metadata.dat';raw=meta.read_bytes();proof=json.loads((C0/'compiled-timing-member-proof.json').read_text());groups={k:proof[k] for k in ['B0_names_present','fixed37_names_present','network_diagnostic_field_names_present']}
for ns in groups.values():
 for n in ns:assert n.encode()+b'\0' in raw
assert b'NextS3Message\0' in raw
save(C/'compiled-timing-member-proof.json',{'status':'COMPILED_CURRENT59_MEMBER_NAMES_NOT_RUNTIME_OR_CAPACITY_PROOF','source_manifest':ref(C/'source-pins.json'),'build_manifest':ref(C/'FROZEN_BUILD_HASHES.json'),'compile_witness':ref(C/'compile-witness.json'),'metadata':ref(meta),**groups,'NextS3Message_field_name_present':True,'same_metadata_bytes_claimed':False,'actual_runtime_or_capacity_proved':False})
mp={'candidate-58-view-survival-throttle':'candidate-59-projection-snapshot','candidate58':'candidate59','current58':'current59','CURRENT58':'CURRENT59','canonical58':'canonical59','generated58-r1':'generated59-r1','Mac58':'Mac59','LinuxARM64r43':'LinuxARM64r44','SOURCE58':'SOURCE59','BUILD58':'BUILD59',sha(C0/'source-pins.json'):sha(C/'source-pins.json'),sha(C0/'FROZEN_BUILD_HASHES.json'):sha(C/'FROZEN_BUILD_HASHES.json')};changes=[]
for name in ['Root-preflight-current58-workers2-live-pid-v2.py','Root-live-common-rate2-candidate58-proof-v4.py']:
 old=O/'generated58-r1'/name;new=G/name.replace('58','59');s,used=literal(old.read_text(),mp);ast.parse(s);new.write_text(s);changes.append({'old':ref(old),'new':ref(new),'literal':used,'full_inverse_exact':True})
s41=json.loads((R/'work/s3-t3-integration/candidate-41-diagnostic-approach/source-pins.json').read_text());n=sum(pins[k]!=v for k,v in s41.items());old=O/'prepare-full58-v15.py';s,used=literal(old.read_text(),mp);s=s.replace('len(delta)==18','len(delta)=='+str(n)).replace('canonical41_to58_source_deltas18','canonical41_to59_source_deltas'+str(n));needle="R/'work/s3-t3-load/view-survival-throttle58-staged/runtime-fix-accepted.json']";assert s.count(needle)==1;s=s.replace(needle,needle[:-1]+",R/'work/s3-t3-load/projection-snapshot59-staged/manifest-source-only.json']");s=s.replace("m['source_review_scope']='source-only coherent56", "m['source_review_scope']='source-only coherent59 lazy per-projection sourceJSON with fresh proposals")
new=D/'prepare-full59-v15.py';ast.parse(s);new.write_text(s);changes.append({'old':ref(old),'new':ref(new),'literal':used,'extra':'actual41_delta_count,59_source_manifest_input,review_scope_label'})
save(D/'preparation-source-inverse.json',{'status':'SOURCE_ONLY_NO_RUNTIME','changes':changes,'actual41_to59_source_delta_count':n,'same_traffic_caps_FIFO_TTL_and_600_1320_180_BOTH5':True});print(json.dumps({'factory':ref(new),'readers_and_factory':ref(D/'preparation-source-inverse.json'),'delta':n}))
