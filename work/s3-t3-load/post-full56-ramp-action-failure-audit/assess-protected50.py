"""Offline protected50 audit: exact settled+cancelled ACK effects and prior logout120 settling."""
from pathlib import Path
from collections import Counter
import copy,datetime,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-2d471ed312d54c3b8a5c8dfcd75bb5f6';A=P/'retake-capture-075dd689486245bf8b3398b0a9360eba'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def read(p,h=None):
 if h:assert sha(p)==h,('PIN',p.name)
 return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','b990de1c8ab584ca70a2e6e9b9e95347c6e40fb39e2691f2c9ac76c377aad339');a=read(A/'decoded-current-baseline.json','4ca6dde85ac950453089ef27b9b2c6f262c944ca23144590a98335da124e156d');prev=read(B/'baseline-assessment.json','80fcd61190274962bd17e58e4a01d54147289643f833efadf80b5e4f5b7940d3');replay=read(A/'canonical-consumption-replay.json','8e3d520e5f040e20f7cc6afec7c6fbc7259a0a086f280da717e4b3d09401f39e');summarypath=R/'work/s3-t3-load/t3-load-meshy-r1-20261109-225349-8b779724/summary.json';s=read(summarypath,'2e059fc96744199766a7b569441d9a3fd32e162ffca097ae776ed82e54d14037')
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
assert len(a['characters'])==len(b['characters'])==len(replay['rows'])==50 and b['scoped_unique_item_uids']==2108 and a['scoped_unique_item_uids']==2104
assert replay['status']=='CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT' and (replay['food_units'],replay['water_ml'],replay['uses'],replay['depleted_water_uids'],replay['cancelled_use_ACK_count_no_capacity_credit'],replay['cancelled_wait_raw_count'])==(4,250,5,0,4,14)
assert s['failure']=='NATIVE_ACTION_FAILED' and s['measured_seconds']==0 and [c['ordinal'] for c in s['clients'] if c['owner_public_id']]==list(range(20))
assert [c['ordinal'] for c in s['clients'] if c['failure']]==[5]
assert all(c['fees']==c['purchases']==c['storage_deposits']==c['storage_withdrawals']==c['storage_cycles']==0 and c['actions'].get('bank-transfer',0)==0 for c in s['clients'])
assert all(c['cleanup']['native_exit_code']==0 and c['cleanup']['lease_cleanup_confirmed'] is True for c in s['clients'][:20])
assert [c['ordinal'] for c in s['clients'] if c['supply_use_acks']]==[2]
# Prior return logout leaves physical bodies vulnerable for exactly120s. Derive the affected set from saved final snapshots and DB time, never from changed DTOs.
rawbefore=read(B/'decoder-input.json','42820e75039f8edc2e0ec27ea62b05c62204c470024b3793cab550d72721e25b');cut=datetime.datetime.fromisoformat(rawbefore['world_capture']['captured_at']).timestamp();retpath=R/'work/s3-t3-load/postdiag55-ordinary-return50-on56/summary.json';ret=read(retpath);settling={};retrefs=[]
for row in ret['results']:
 path=Path(row['summary']['path']);assert sha(path)==row['summary']['sha256'];rs=read(path);assert rs['route_complete'] is True and rs['client']['lease_cleanup_confirmed'] is True and rs['client']['native_exit_code']==0
 final=path.parent/'step-0012.json';f=read(final);assert f['status']=='snapshot_ready' and f['sequence']==12 and f['complete'] is True
 left=f['unix_seconds']+120-cut
 if left>0:settling[row['ordinal']]=left
 retrefs.append(ref(final))
assert set(settling)==set(range(37,50))
pins=read(R/'work/s3-t3-integration/candidate-56-paired-callback-rate/source-pins.json','a64e5cbe7c17e1c20cadeb2069a42d1f2175aafd937f1094729703e93ab78aed');assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items());source=R/'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs';assert 's.Detached=true;s.VulnerableUntil=Time.realtimeSinceStartupAsDouble+120;' in source.read_text()
active=set(range(20));natural=active|set(settling);exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits','weight_grams'};changed=[];vitals=Counter();uids=set();removed=[];water=[]
for n,o,re in zip(a['characters'],b['characters'],replay['rows']):
 i=n['ordinal'];assert i==o['ordinal']==re['ordinal'];assert {k:v for k,v in n.items() if k not in exclude}=={k:v for k,v in o.items() if k not in exclude},('PROTECTED_CORE_EACH_WALLET_HEALTH_XP',i)
 assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds']
 if i not in active:assert n['played_seconds']==o['played_seconds'] and n['position']==o['position'] and n['position_single_bits']==o['position_single_bits']
 if n!=o:changed.append(i);assert i in natural,('UNKNOWN_ACTOR_CHANGED',i)
 for k,v in o['vitals'].items():
  nv=n['vitals'][k]
  if nv==v:continue
  vitals[k]+=1;assert i in natural and k in {'Hunger','Thirst','Fatigue','RestSeconds'},('UNEXPECTED_VITAL',i,k);assert type(nv) in (int,float) and math.isfinite(nv)
  if k in {'Hunger','Thirst'}:assert 0<=nv<=re['expected_'+k.lower()+'_upper']+.00001<=100.00001
  elif k=='Fatigue':assert 0<=v<=nv<=100
  else:assert i in active and 0<=nv<=2
 if i not in natural:assert n==o
 assert all(math.isfinite(v) for v in n['position'].values())
 old={x['Id']:x for x in o['items']};new={x['Id']:x for x in n['items']};assert set(new)<=set(old)
 for uid in set(old)-set(new):assert i in {11,12,13,14} and old[uid]['Template']==9 and old[uid]['Quantity']==1;removed.append((i,uid))
 for uid,item in new.items():
  assert uid not in uids;uids.add(uid)
  if item['WaterMl']!=old[uid]['WaterMl']:assert i==2 and item['Template']==10 and old[uid]['WaterMl']-item['WaterMl']==250;water.append((i,uid))
 assert all(re[k] is True for k in ['items13_exact_canonical','single_bits_exact_canonical','weight_exact_canonical'])
assert changed==list(range(20))+list(range(37,50)) and len(uids)==2104 and {i for i,u in removed}=={11,12,13,14} and len(removed)==4 and len(water)==1
p0=copy.deepcopy(b['whole_typed_progress']);p1=copy.deepcopy(a['whole_typed_progress']);ops0=p0.pop('ProcessedOperations');ops1=p1.pop('ProcessedOperations');assert len(ops0)==2226 and len(ops1)==2263 and len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1);assert set(p0['Characters'])==set(p1['Characters'])
for k in p0['Characters']:
 t0=p0['Characters'][k].pop('PlayedSeconds');t1=p1['Characters'][k].pop('PlayedSeconds');assert t1>=t0
assert p0==p1
c0=read(B/'current-common-readonly.json','7c2d035889ccc8cc1263ceabe4e5e9c0d0febfadafa7945950246615c6bf35fa');c1=read(A/'current-common-readonly.json','b1b43146aec741165a46bf1ac6bb1b55a107f093a8fefa7f8bbcde6942f46cc3');pop=read(P/'population.json','5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f');assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ['marker','database','role']);g0={x['id']:x['generation'] for x in c0['accounts']};g1={x['id']:x['generation'] for x in c1['accounts']};assert set(g0)==set(g1)=={x['account_id'] for x in pop['accounts']} and len(g0)==50
for x in pop['accounts']:assert g1[x['account_id']]>=g0[x['account_id']] and (x['ordinal'] in active or g1[x['account_id']]==g0[x['account_id']])
assert len(c1['leases'])==50 and all(x['state']=='stopped' for x in c1['leases']);cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False and cp['world_entity_count']==7
cacheproof=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');cache=Path(cacheproof['cache_root']);assert len(cacheproof['full_cache_files'])==13 and all(sha(cache/k)==v for k,v in cacheproof['full_cache_files'].items())
result={'purpose':'ROOT56_FAILED_RAMP_PROTECTED50_EXACT_CONFIRMED_AND_CANCELLED_EFFECTS','status':'PROTECTED50_PRESERVED_EXACT_ACK_CONSUMPTION_AND_PRIOR_LOGOUT120_SETTLING','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'canonical_replay':ref(A/'canonical-consumption-replay.json'),'previous_assessment':ref(B/'baseline-assessment.json'),'original_summary':ref(summarypath),'assessor':ref(Path(__file__)),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'every2104_items13_origin_singlebits_slots_weight_exact_canonical':True,'all50_identity_body_wallet_ammo_health_parts_skills_xp_exact':True,'settled_water_ack_actor2_ml':250,'four_cancelled_terminal_food_uses_no_capacitycredit':[11,12,13,14],'original_summary_not_rewritten_or_credited':True,'prior_return_logouts120_after_baseline_ordinals_and_seconds':settling,'prior_return_final_snapshot_refs':retrefs,'detached120_source':ref(source),'unstarted37_49_only_prior_return_natural_vitals_rowversion_no_played_or_core_item_change':True,'all_unstarted20_36_entire_exact':True,'old_processed_operations':len(ops0),'new_processed_operations':len(ops1),'all_old_operations_retained_set_other_progress_exact_except_monotonic_played':True,'all50_leases_stopped':True,'all20_started_native_exit0_and_leaseACKtrue':True,'source587_current56_exact_after':True,'production_decoder_cache13_exact':True,'natural_vital_change_counts':dict(vitals),'changed_payload_ordinals':changed,'no_reset_reseed_refund_forcepose':True,'not_parking_proof':True,'seven_entity_count_only_not_fulltyped7':True,'capacity600_1320_8h_or_T3_PASS':False}
p=A/'baseline-assessment.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'sha256':sha(p),'remaining_uids':len(uids),'changed':changed,'prior_settling_count':len(settling)}))
