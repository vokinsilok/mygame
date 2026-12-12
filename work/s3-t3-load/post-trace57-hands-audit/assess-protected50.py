"""Offline protected50 after one traced Hands; exact payloads and a separately reported metadata-only rewrite."""
from pathlib import Path
import copy,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-075dd689486245bf8b3398b0a9360eba';A=P/'retake-capture-cf73c9698cbb4a3390a1cf1345246b3e';D=Path(__file__).resolve().parent;C=R/'work/s3-t3-load/survival-intent-trace57-r2-staged/case-ae2c876b01474fc2a606cd8d8e3b8931'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();ref=lambda p:{'path':str(p),'sha256':sha(p)}
def read(p,h=None):
 if h:assert sha(p)==h,('PIN',p.name)
 return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','4ca6dde85ac950453089ef27b9b2c6f262c944ca23144590a98335da124e156d');a=read(A/'decoded-current-baseline.json','3de681063e665baf6c83457ccfa7884ac219fe13fc50b003ee5c4567ba82bbb2');prev=read(B/'baseline-assessment.json','e4990c5ce21bd1bac3b29a112024e8e4728cb55396ef039fad1e8f5ffdc9f295');r=read(A/'canonical-hands-replay.json');assert r['status']=='ALL50_ITEMS_BITS_WEIGHT_HANDS_EXACT_ONE_PRODUCTION_HANDS_REPLAY' and r['UID_count']==a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2104 and r['Use_count']==0 and r['one_Hands_actor']==5
s=read(C/'summary.json','995d0ce144a69ceff1f11b88ed34d2c8a32bae8287a24ec86c121323fcc12a8f');assert s['status']=='ONE_HANDS_DIAGNOSTIC_COMPLETE' and s['failure'] is None and s['native_cleanup']['native_exit_code']==0 and s['native_cleanup']['lease_cleanup_confirmed'] is True;assert s['actor']['actions'].get('Use',0)==s['actor']['purchases']==s['actor']['fees']==s['actor']['storage_cycles']==0 and s['actor']['actions']['Hands']==1
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67';assert len(a['characters'])==len(b['characters'])==len(r['rows'])==50;changed=[];metadata=[];uids=set()
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits'}
for n,o,re in zip(a['characters'],b['characters'],r['rows']):
 i=n['ordinal'];assert i==o['ordinal']==re['ordinal'] and re['items13_bits_weight_hands_exact_canonical'] is True
 assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds'];assert {k:v for k,v in n.items() if k not in exclude}=={k:v for k,v in o.items() if k not in exclude},('PROTECTED_CORE_EACH_WALLET_HEALTH_XP',i)
 if n['state_sha256']!=o['state_sha256']:changed.append(i);assert i==5
 if i!=5:
  assert {k:v for k,v in n.items() if k!='row_version'}=={k:v for k,v in o.items() if k!='row_version'},('OTHER49_PAYLOAD_CHANGED',i)
  if n['row_version']!=o['row_version']:metadata.append(i);assert i==10 and n['row_version']==o['row_version']+1
 else:
  assert all(math.isfinite(v) for v in n['position'].values())
  for k,v in o['vitals'].items():
   nv=n['vitals'][k]
   if nv==v:continue
   assert k in {'Hunger','Thirst','Fatigue','RestSeconds'} and type(nv) in (int,float) and math.isfinite(nv)
   if k in {'Hunger','Thirst'}:assert 0<=nv<=v<=100
   elif k=='Fatigue':assert 0<=v<=nv<=100
   else:assert 0<=nv<=2
 for item in n['items']:assert item['Id'] not in uids;uids.add(item['Id'])
assert changed==[5] and metadata==[10] and len(uids)==2104
p0=copy.deepcopy(b['whole_typed_progress']);p1=copy.deepcopy(a['whole_typed_progress']);op0=p0.pop('ProcessedOperations');op1=p1.pop('ProcessedOperations');assert len(op0)==2263 and len(op1)==2268 and len(set(op0))==len(op0) and len(set(op1))==len(op1) and set(op0)<=set(op1)
for key in p0['Characters']:
 t0=p0['Characters'][key].pop('PlayedSeconds');t1=p1['Characters'][key].pop('PlayedSeconds');assert t1>=t0
assert p0==p1
c0=read(B/'current-common-readonly.json','b1b43146aec741165a46bf1ac6bb1b55a107f093a8fefa7f8bbcde6942f46cc3');c1=read(A/'current-common-readonly.json','4cfcc57dfc2baa8c2143fb58b8d6e41aecc69c8036780ad81fba1521aa2b9480');assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ['marker','database','role']);assert len(c1['leases'])==50 and all(x['state']=='stopped' for x in c1['leases']);g0={x['id']:x['generation'] for x in c0['accounts']};g1={x['id']:x['generation'] for x in c1['accounts']};assert set(g0)==set(g1) and len(g0)==50 and all(g1[k]>=v for k,v in g0.items())
pins=read(R/'work/s3-t3-integration/candidate-57-survival-intent-trace/source-pins.json','ad57a6f0a5db6a4e9ca38dad48306571cb576669380a17eba658a3a4721ba50a');assert len(pins)==587 and all(sha(R/k)==h for k,h in pins.items());cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False
proof=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');cache=Path(proof['cache_root']);assert len(proof['full_cache_files'])==13 and all(sha(cache/k)==h for k,h in proof['full_cache_files'].items())
out={'status':'PROTECTED50_EXACT_ONE_CANONICAL_HANDS_AND_IDENTICAL_OTHER49_PAYLOADS','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'previous_assessment':ref(B/'baseline-assessment.json'),'canonical_hands':ref(A/'canonical-hands-replay.json'),'native':ref(C/'summary.json'),'trace_analysis':ref(C/'trace-analysis.json'),'assessor':ref(Path(__file__)),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'every2104_UID_items13_bits_origin_slots_weight_HandsId_exact_canonical':True,'all50_identity_body_every_wallet_ammo_health_parts_skills_xp_exact':True,'only_actor5_payload_changed_ordinary_pose_natural_vitals_Played_and_Hands':True,'actor10_metadata_rowversion_plus1_payload_SHA_and_every_decoded_field_exact':True,'no_cause_attribution_for_identical_payload_metadata_rewrite':True,'old_processed_operations':len(op0),'new_processed_operations':len(op1),'all_old_operations_retained_set_other_progress_only_monotonic_Played':True,'all50_leases_stopped':True,'production_cache13_source587_current57_exact_after':True,'noUse_noPurchase_noBusinessCapacitycredit':True,'not_full50_parking_or_capacity600_1320_8h_or_T3_PASS':True}
p=A/'baseline-assessment.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(out,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':out['status'],'assessment_sha256':sha(p),'canonical_sha256':sha(A/'canonical-hands-replay.json'),'uid_count':len(uids)}))
