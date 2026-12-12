from pathlib import Path
import json,hashlib,copy,math,os,collections
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-796f225ab1934eb2b84c8da03b34e6bd';A=P/'retake-capture-44adccd491594e82bdec94538f320fde';S=R/'work/s3-t3-load/t3-load-meshy-r1-20261110-013101-0121cd35/summary.json'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def read(p,h=None):
 if h:assert sha(p)==h,('PIN',p)
 return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','1220f066214c384464f5516cce7c03e755ac72e8cec7db9c6be03420af6b9a4b');a=read(A/'decoded-current-baseline.json','917d8e1354281a129db5fb45a2e5d8c3ff7bce5f0bc0f9ca8ed7e5596d3e7494');s=read(S,'7191c1bb3735bbfcc4a17e928a625437be2b9f79efb0f53bdb52cc8971620039');replay=read(A/'canonical-consumption-replay.json')
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
assert len(a['characters'])==len(b['characters'])==len(replay['rows'])==50 and b['scoped_unique_item_uids']==2088 and a['scoped_unique_item_uids']==2076
assert replay['status']=='CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT' and (replay['food_units'],replay['water_ml'],replay['uses'],replay['depleted_water_uids'])==(11,3750,26,1)
assert s['failure']=='NATIVE_ACTION_FAILED' and s['measured_seconds']==0 and len(s['clients'])==50
assert [c['ordinal'] for c in s['clients'] if c['failure']]==[28]
active={c['ordinal'] for c in s['clients'] if c['cleanup']['native_exit_code'] is not None};assert active==set(range(40));assert all(c['cleanup']['native_exit_code']==0 and c['cleanup']['lease_cleanup_confirmed'] is True for c in s['clients'][:40])
assert all(c['fees']==c['purchases']==c['storage_cycles']==c['storage_deposits']==c['storage_withdrawals']==c['actions'].get('bank-transfer',0)==0 for c in s['clients'])
ledger=read(A/'target-operation-lookup.json','2e7747a5d162da1d1b12b03b69a75735337081f583fc82a62b6650a1fe961a7b');assert ledger['status']=='EXACT25_AGGREGATED_AND_ONE_FAILED_USE_OPERATION_DURABLE_OWNED_RO_RR' and len(ledger['rows'])==26
for c in s['clients']:assert c['actions'].get('Hands',0)==sum(v['confirmedUseCount'] for v in c['supply_use_acks'].values())+(c['ordinal']==28) and c['actions'].get('Use',0)==sum(v['confirmedUseCount'] for v in c['supply_use_acks'].values())
acks=[{'ordinal':c['ordinal'],'uid':uid,'operation':v['last_confirmed_operation']} for c in s['clients'] for uid,v in c['supply_use_acks'].items()];assert len(acks)==25 and {x['operation'] for x in acks}|{'b844af38-36f0-5278-8bb0-7c4c9a47a3a7'}=={x['operation_id'] for x in ledger['rows']}
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits','weight_grams'};uids=set();vc=collections.Counter();removed=[];water=[]
for n,o,re in zip(a['characters'],b['characters'],replay['rows']):
 i=n['ordinal'];assert i==o['ordinal']==re['ordinal'];assert {k:v for k,v in n.items() if k not in exclude}=={k:v for k,v in o.items() if k not in exclude},('PROTECTED_CORE_EACH_WALLET_HEALTH_XP',i)
 assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds'] and all(math.isfinite(v) for v in n['position'].values());assert i in active or n==o,('UNSTARTED_PAYLOAD_CHANGED',i)
 for k,v in o['vitals'].items():
  nv=n['vitals'][k]
  if nv==v:continue
  vc[k]+=1;assert i in active and k in {'Hunger','Thirst','Fatigue'},('UNEXPECTED_VITAL',i,k);assert type(nv) in (int,float) and math.isfinite(nv)
  if k in {'Hunger','Thirst'}:assert 0<=nv<=re['expected_'+k.lower()+'_upper']+.00001<=100.00001
  else:assert 0<=v<=nv<=100
 assert all(re[k] is True for k in ['items13_exact_canonical','single_bits_exact_canonical','weight_exact_canonical'])
 old={x['Id']:x for x in o['items']};new={x['Id']:x for x in n['items']};assert set(new)<=set(old)
 for uid in set(old)-set(new):assert old[uid]['Template'] in {9,10} and old[uid]['Quantity']==1;removed.append((i,uid))
 for uid,item in new.items():
  assert uid not in uids;uids.add(uid)
  if item['WaterMl']!=old[uid]['WaterMl']:assert item['Template']==10 and old[uid]['WaterMl']-item['WaterMl']==250;water.append((i,uid))
assert len(uids)==2076 and len(removed)==12 and len(water)==14
p0=copy.deepcopy(b['whole_typed_progress']);p1=copy.deepcopy(a['whole_typed_progress']);ops0=p0.pop('ProcessedOperations');ops1=p1.pop('ProcessedOperations');assert len(ops0)==2465 and len(ops1)==2524 and len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1);assert set(p0['Characters'])==set(p1['Characters'])
for k in p0['Characters']:
 t0=p0['Characters'][k].pop('PlayedSeconds');t1=p1['Characters'][k].pop('PlayedSeconds');assert t1>=t0
assert p0==p1
c0=read(B/'current-common-readonly.json','e5919bd826b20ecdb9c376570152a9041c526d6d3baaa6711110a21ab32576d4');c1=read(A/'current-common-readonly.json','3cdbd516dea5da273e26e70e4344d6265c6d2cdda29390e06ea3c78345667119');assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ['marker','database','role']);assert {x['id'] for x in c0['accounts']}=={x['id'] for x in c1['accounts']} and len(c1['accounts'])==50;assert len(c1['leases'])==50 and all(x['state']=='stopped' for x in c1['leases'])
cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False and cp['world_entity_count']==7
pins=read(R/'work/s3-t3-integration/candidate-60-owned-settings/source-pins.json','cc8dcbb5390bfbce488db4b80514df785c6470d5e0be3030eec811a78b805883');assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items())
cache=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');assert len(cache['full_cache_files'])==13 and all(sha(Path(cache['cache_root'])/k)==v for k,v in cache['full_cache_files'].items())
result={'purpose':'ROOT60_FAILED_RAMP_PROTECTED50','status':'PROTECTED50_CANONICAL26_USES_WITH_ONE_COMMITTED_ACK_REJECTION_EXACT_NO_UNKNOWN_EFFECT','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'canonical_replay':ref(A/'canonical-consumption-replay.json'),'before_assessment':ref(B/'baseline-assessment.json'),'summary':ref(S),'assessor':ref(Path(__file__)),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'cancelled_controls':ref(D/'cancelled-control-manifest.json'),'summary_use_ACKs_durable_primary_receipts':acks,'targeted_ledger_RO':ref(A/'target-operation-lookup.json'),'remaining_unique_UIDs':2076,'items13_origin_single_bits_slot_and_weight_exact':True,'every_character_body_wallet_health_ammo_identity_skills_xp_exact':True,'natural_vital_change_counts':dict(vc),'old_processed_operations':2465,'new_processed_operations':2524,'old_operations_set_retained_whole_other_progress_only_monotonic_Played':True,'all40_started_native0_and_leaseACKtrue_all50_RO_stopped':True,'unstarted40_49_entire_payload_exact':True,'committedUse28_after_final_ACK2_no_capacity_credit':True,'committed28_receipt':ref(A/'failed-use-committed-receipt.json'),'current60_source587_and_decoder_cache13_exact':True,'no_reset_refund_reseed_statewrite':True,'not_fulltyped7_or_parking_or_capacity600_1320_8h_PASS':True}
p=A/'baseline-assessment.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'sha256':sha(p),'uids':len(uids),'food':11,'water':3750,'ops':[2465,2524]}))
