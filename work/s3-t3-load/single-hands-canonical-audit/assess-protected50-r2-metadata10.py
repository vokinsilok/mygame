"""Pinned offline comparison for adjacent one-Hands cases; no SQL/services/native execution."""
from pathlib import Path
import copy,hashlib,json,math,os,sys
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();ref=lambda p:{'path':str(p),'sha256':sha(p)}
def read(p,h=None):
 assert p.is_absolute() and not any(x.is_symlink() for x in (p,*p.parents))
 if h:assert sha(p)==h,('PIN',p.name)
 return json.loads(p.read_text())
assert len(sys.argv)==4 and sys.argv[1]=='--offline-protected-one-hands';cfg=Path(sys.argv[2]);c=read(cfg,sys.argv[3]);B=Path(c['before']);A=Path(c['after']);C=Path(c['case']);assert B.parent==A.parent==P and cfg.parent==A and A!=B
b=read(B/'decoded-current-baseline.json',c['before_decoded']);a=read(A/'decoded-current-baseline.json',c['after_decoded']);prev=read(B/'baseline-assessment.json',c['previous_assessment']);r=read(A/'canonical-hands-replay.json',c['canonical']);s=read(C/'summary.json',c['native_summary']);assert r['status']=='ALL50_ITEMS_BITS_WEIGHT_HANDS_EXACT_ONE_PRODUCTION_HANDS_REPLAY' and r['UID_count']==a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2104 and r['Use_count']==0 and r['one_Hands_actor']==5
assert s['status']=='ONE_HANDS_DIAGNOSTIC_COMPLETE' and s['failure'] is None and s['native_cleanup']['native_exit_code']==0 and s['native_cleanup']['lease_cleanup_confirmed'] is True and s['actor']['actions'].get('Use',0)==s['actor']['fees']==s['actor']['purchases']==s['actor']['storage_cycles']==0 and s['actor']['actions']['Hands']==1
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67' and len(a['characters'])==len(b['characters'])==len(r['rows'])==50
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits'};changed=[];uids=set();metadata=[]
for n,o,re in zip(a['characters'],b['characters'],r['rows']):
 i=n['ordinal'];assert i==o['ordinal']==re['ordinal'] and re['items13_bits_weight_hands_exact_canonical'] is True;assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds'];assert {k:v for k,v in n.items() if k not in exclude}=={k:v for k,v in o.items() if k not in exclude},('EACH_CORE_WALLET_HEALTH_XP',i)
 if i!=5:
  assert {k:v for k,v in n.items() if k!='row_version'}=={k:v for k,v in o.items() if k!='row_version'},('OTHER49_IDENTICAL_PAYLOAD',i)
  if n['row_version']!=o['row_version']:assert i==10 and n['row_version']==o['row_version']+1;metadata.append(i)
 else:
  assert all(math.isfinite(v) for v in n['position'].values())
  for k,v in o['vitals'].items():
   nv=n['vitals'][k]
   if nv==v:continue
   assert k in {'Hunger','Thirst','Fatigue','RestSeconds'} and type(nv) in (int,float) and math.isfinite(nv)
   if k in {'Hunger','Thirst'}:assert 0<=nv<=v<=100
   elif k=='Fatigue':assert 0<=v<=nv<=100
   else:assert 0<=nv<=2
 if n['state_sha256']!=o['state_sha256']:changed.append(i)
 for item in n['items']:assert item['Id'] not in uids;uids.add(item['Id'])
assert changed==[5] and len(uids)==2104 and metadata==[10]
p0=copy.deepcopy(b['whole_typed_progress']);p1=copy.deepcopy(a['whole_typed_progress']);op0=p0.pop('ProcessedOperations');op1=p1.pop('ProcessedOperations');assert len(set(op0))==len(op0) and len(set(op1))==len(op1) and set(op0)<=set(op1)
for k in p0['Characters']:t0=p0['Characters'][k].pop('PlayedSeconds');t1=p1['Characters'][k].pop('PlayedSeconds');assert t1>=t0
assert p0==p1
c0=read(B/'current-common-readonly.json');c1=read(A/'current-common-readonly.json',c['common']);assert c1['transaction_read_only']=='on' and c1['default_transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ['marker','database','role']);assert len(c1['leases'])==50 and all(x['state']=='stopped' for x in c1['leases']);g0={x['id']:x['generation'] for x in c0['accounts']};g1={x['id']:x['generation'] for x in c1['accounts']};assert set(g0)==set(g1) and len(g0)==50 and all(g1[k]>=v for k,v in g0.items())
pins=read(R/'work/s3-t3-integration/candidate-58-view-survival-throttle/source-pins.json','53f7fc1c6bb517a5bc92ee0a3cc4943eb3505f3de0919b0b3d8d1dd2db6773bd');assert len(pins)==587 and all(sha(R/k)==h for k,h in pins.items());cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False
cacheproof=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');cache=Path(cacheproof['cache_root']);assert len(cacheproof['full_cache_files'])==13 and all(sha(cache/k)==h for k,h in cacheproof['full_cache_files'].items())
d={'status':'PROTECTED50_ONE_CANONICAL_HANDS_OTHER49_PAYLOADS_EXACT_META10_PLUS1','input_config':ref(cfg),'capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'previous_assessment':ref(B/'baseline-assessment.json'),'canonical_hands':ref(A/'canonical-hands-replay.json'),'native':ref(C/'summary.json'),'trace_analysis':ref(C/'trace-analysis.json'),'assessor':ref(Path(__file__)),'replay_source':ref(Path(__file__).parent/'Program.cs'),'replay_binary':ref(Path(__file__).parent/'bin/Release/net10.0/ConsumptionAudit.dll'),'all2104_UID_items13_Origin_bits_slots_weight_HandsId_exact_canonical':True,'all50_identity_body_EVERYwallet_ammo_health_parts_skillsXP_exact':True,'only5ordinaryHands_pose_natural_vitals_monotonicPlayed':True,'other49_payloads_entire_exact_metadata10_rowversion_plus1_explicit':True,'no_cause_attribution_for_identical_payload_rewrite':True,'old_processed_operations':len(op0),'new_processed_operations':len(op1),'all_old_operations_retained_set_other_progress_only_monotonicPlayed':True,'all50_leases_stopped':True,'source587_current58_cache13_exact_after':True,'noUse_noPurchase_noBusinessCapacitycredit':True,'not_all50parking_or_full600_1320_8h_or_T3_PASS':True};out=A/'baseline-assessment.json';fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':d['status'],'sha256':sha(out),'canonical':c['canonical'],'operations':[len(op0),len(op1)]}))
