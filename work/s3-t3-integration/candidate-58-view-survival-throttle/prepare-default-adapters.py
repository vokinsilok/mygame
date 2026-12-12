"""Source-only current58 default/no-trace full600 adapters, preserving original traffic and resource bounds."""
from pathlib import Path
import ast,hashlib,json,re
R=Path('/Users/vokinsilok/DevGame');C=Path(__file__).resolve().parent;C0=R/'work/s3-t3-integration/candidate-56-paired-callback-rate';O=R/'work/s3-t3-load/candidate56-load-adapters-staged';D=R/'work/s3-t3-load/candidate58-load-adapters-staged';G=D/'generated58-r1';D.mkdir(exist_ok=True);G.mkdir(exist_ok=True);sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();ref=lambda p:{'path':str(p),'sha256':sha(p)}
def write(p,d):
 with p.open('x') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
def literal(s,m):
 pattern=re.compile('|'.join(re.escape(k) for k in sorted(m,key=len,reverse=True)));used={}
 def sub(x):used[x.group()]=m[x.group()];return m[x.group()]
 out=pattern.sub(sub,s);inverse={v:k for k,v in used.items()};assert len(inverse)==len(used);back=re.compile('|'.join(re.escape(k) for k in sorted(inverse,key=len,reverse=True))).sub(lambda x:inverse[x.group()],out);assert back==s;return out,used
pins=json.loads((C/'source-pins.json').read_text());assert len(pins)==587 and all(sha(R/k)==h for k,h in pins.items());f=json.loads((C/'FROZEN_BUILD_HASHES.json').read_text());server=f['builds']['LinuxARM64r43'];meta=Path(server['path'])/'DevGameS1Server_Data/il2cpp_data/Metadata/global-metadata.dat';m55=R/'work/s3-t3-integration/candidate-55-paired-network-diagnostics/compiled-timing-member-proof.json';oldproof=json.loads(m55.read_text());raw=meta.read_bytes();groups={k:oldproof[k] for k in ['B0_names_present','fixed37_names_present','network_diagnostic_field_names_present']}
for names in groups.values():
 for name in names:assert name.encode()+b'\0' in raw,name
assert b'NextS3Message\0' in raw
write(C/'compiled-timing-member-proof.json',{'status':'COMPILED_CURRENT58_MEMBER_NAMES_OBSERVED_NOT_RUNTIME_PROOF','source_manifest':ref(C/'source-pins.json'),'build_manifest':ref(C/'FROZEN_BUILD_HASHES.json'),'compile_witness':ref(C/'compile-witness.json'),'metadata':ref(meta),**groups,'NextS3Message_field_name_present':True,'expected_name_groups_from55':ref(m55),'same_metadata_bytes_as55_claimed':False,'actual_event_fence_or_capacity_proved':False})
fix=R/'work/s3-t3-load/view-survival-throttle58-staged';write(fix/'runtime-fix-accepted.json',{'scope':'SOURCE58_AND_ONE_TARGETED_RUNTIME_CROSS_THROTTLE_WINDOW_FIX_NOT_FULLGATE','source_manifest':ref(fix/'manifest-source-only.json'),'source_review_accepted':True,'independent_runtime_closure_accepted':True,'reviewer':'/root/s3_t3_review_resume','basis':'direct actual58tight c21be closure accepted; same message separately reading post-data','actual_trace':ref(fix/'case-149263950abb4357afc16354663edbfa/trace-analysis.json'),'root_post_data':ref(R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private/retake-capture-3519197248a14a039ff4b079be61d2db/baseline-assessment.json'),'independent_post_data_review_at_creation':'pending','original_retry5_TTL25_and_full_load_host_cadence_unchanged':True,'default_full600_1320_8h_or_T3_PASS':False})
versions={'candidate-56-paired-callback-rate':'candidate-58-view-survival-throttle','candidate56':'candidate58','current56':'current58','generated56-r1':'generated58-r1','Mac56':'Mac58','LinuxARM64r41':'LinuxARM64r43','SOURCE56':'SOURCE58','BUILD56':'BUILD58',sha(C0/'source-pins.json'):sha(C/'source-pins.json'),sha(C0/'FROZEN_BUILD_HASHES.json'):sha(C/'FROZEN_BUILD_HASHES.json')};changes=[]
for name in ['Root-preflight-current56-workers2-live-pid-v2.py','Root-live-common-rate2-candidate56-proof-v4.py']:
 old=O/'generated56-r1'/name;new=G/name.replace('56','58');s,used=literal(old.read_text(),versions);extra=[]
 if name.startswith('Root-preflight'):
  extra=[("'DEVGAME_S3_QA_SHAPE_QUERY'):","'DEVGAME_S3_QA_SHAPE_QUERY','DEVGAME_S3_QA_SURVIVAL_TRACE_OPERATION','DEVGAME_S3_QA_SURVIVAL_TRACE_ACTOR','DEVGAME_SYNTHETIC_TEST'):"),("'authoritative_online_before_native':0,","'authoritative_online_before_native':0,'simulated_bodies_before_native':sample['simulated_bodies'],'actual_survival_trace_and_synthetic_flags_off':True,")]
  for a,b in extra:assert s.count(a)==1;s=s.replace(a,b)
 ast.parse(s)
 with new.open('x') as h:h.write(s)
 back=s
 for a,b in reversed(extra):back=back.replace(b,a)
 inverse={v:k for k,v in used.items()};back=re.compile('|'.join(re.escape(k) for k in sorted(inverse,key=len,reverse=True))).sub(lambda x:inverse[x.group()],back);assert back==old.read_text();changes.append({'old':ref(old),'new':ref(new),'literal_simultaneous':used,'extra_declared_replacements':extra,'full_inverse_exact':True})
 if name.startswith('Root-preflight'):versions[sha(old)]=sha(new)
write(D/'live-readers-source-inverse.json',{'status':'DEFAULT58_SOURCE_ONLY_NO_TRACE_AND_BODY_COUNT_PROOF','changes':changes,'same_full587958_workers2_readonly_PID_lsof_online0_guards':True})
old=O/'prepare-full56-v15.py';s=old.read_text();repl=[('candidate-56-paired-callback-rate','candidate-58-view-survival-throttle'),('candidate56','candidate58'),('canonical56','canonical58'),('current56','current58'),('CURRENT56','CURRENT58'),('SOURCE56','SOURCE58'),('BUILD56','BUILD58'),('generated56-r1','generated58-r1'),('Mac56','Mac58'),('LinuxARM64r41','LinuxARM64r43'),(sha(C0/'source-pins.json'),sha(C/'source-pins.json')),(sha(C0/'FROZEN_BUILD_HASHES.json'),sha(C/'FROZEN_BUILD_HASHES.json')),('len(delta)==16','len(delta)==18'),('canonical41_to56_source_deltas16','canonical41_to58_source_deltas18'),("R/'work/s3-t3-load/paired-callback-rate-v15-staged/check-offline.py']","R/'work/s3-t3-load/paired-callback-rate-v15-staged/check-offline.py',R/'work/s3-t3-load/view-survival-throttle58-staged/manifest-source-only.json',R/'work/s3-t3-load/view-survival-throttle58-staged/runtime-fix-accepted.json']")]
used=[]
for a,b in repl:
 assert a in s,a;s=s.replace(a,b);used.append((a,b))
new=D/'prepare-full58-v15.py';ast.parse(s)
with new.open('x') as h:h.write(s)
back=s
for a,b in reversed(used):back=back.replace(b,a)
assert back==old.read_text();write(D/'preparation-factory-source-inverse.json',{'old':ref(old),'new':ref(new),'ordered_replacements':used,'full_inverse_exact':True,'source_only_not_executed':True,'same_original600_14roles_FIFO1_08_25_status5_27Hz_p99frame500_phase1380_1320_180_BOTH5':True})
print(json.dumps({'factory':ref(new),'default_reader_graph':ref(D/'live-readers-source-inverse.json'),'compiled_members':ref(C/'compiled-timing-member-proof.json')}))
