from pathlib import Path
import json,hashlib,copy,math,os,collections
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-6d28866874d24f7f9ee8d3a11022f974';A=P/'retake-capture-dfd0803ebbec4dfaaa0d9aef19f4c946';S=R/'work/s3-t3-load/t3-load-meshy-r1-20261110-002349-7ccdd8fd/summary.json'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def read(p,h=None):
 if h:assert sha(p)==h,('PIN',p)
 return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','2938d32aefdb5e0ac3e7ed31eeff058c4bb09c055dc8a9cb7181115ad4491345');a=read(A/'decoded-current-baseline.json','cacd9ed5aefdcf2bbd8674465dca797eefdc073bc0c30faa7e3db339a202554d');s=read(S,'ccda4fbdc68c9b298f7d4e63dd7d8b443d5acd61d7ffe867bf9c0a9167e6563b');replay=read(A/'canonical-consumption-replay.json')
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
assert len(a['characters'])==len(b['characters'])==len(replay['rows'])==50 and b['scoped_unique_item_uids']==2104 and a['scoped_unique_item_uids']==2097
assert replay['status']=='CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT' and (replay['food_units'],replay['water_ml'],replay['uses'],replay['depleted_water_uids'])==(7,4500,25,0)
assert s['failure']=='NATIVE_ACTION_FAILED' and s['measured_seconds']==0 and len(s['clients'])==50
assert [c['ordinal'] for c in s['clients'] if c['failure']]==[0,1,2,3,15,16,20,21,22,23,24,46]
assert all(c['cleanup']['native_exit_code']==0 and c['cleanup']['lease_cleanup_confirmed'] is True for c in s['clients'])
assert all(c['fees']==c['purchases']==c['storage_cycles']==c['storage_deposits']==c['storage_withdrawals']==c['actions'].get('bank-transfer',0)==0 for c in s['clients'])
acks=[]
for c in s['clients']:
 assert c['actions'].get('Hands',0)==c['actions'].get('Use',0)==sum(v['confirmedUseCount'] for v in c['supply_use_acks'].values())
 for uid,v in c['supply_use_acks'].items():
  assert v['confirmedUseCount']==1
  matches=[]
  for p in Path(c['native_directory']).glob('step-*.json'):
   raw=read(p)
   if raw.get('last_action_operation')==v['last_confirmed_operation']:matches.append((p,raw))
  assert matches,('RETAINED_LAST_USE_ACK',c['ordinal'])
  p,raw=sorted(matches,key=lambda x:x[1]['sequence'])[0];assert raw['owner_public_id']==c['owner_public_id'] and raw['server_id']==s['server_id'] and raw['run_id']==s['run_id'] and raw['complete'] is True and not raw['failure'] and raw['last_action_result']==1
  acks.append({'ordinal':c['ordinal'],'uid':uid,'operation':v['last_confirmed_operation'],'raw':ref(p)})
assert len(acks)==25 and len({x['operation'] for x in acks})==25
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits','weight_grams'};uids=set();vc=collections.Counter();removed=[];water=[]
for n,o,re in zip(a['characters'],b['characters'],replay['rows']):
 i=n['ordinal'];assert i==o['ordinal']==re['ordinal'];assert {k:v for k,v in n.items() if k not in exclude}=={k:v for k,v in o.items() if k not in exclude},('PROTECTED_CORE_EACH_WALLET_HEALTH_XP',i)
 assert n['row_version']>o['row_version'] and n['played_seconds']>=o['played_seconds'] and all(math.isfinite(v) for v in n['position'].values())
 for k,v in o['vitals'].items():
  nv=n['vitals'][k]
  if nv==v:continue
  vc[k]+=1;assert k in {'Hunger','Thirst','Fatigue'},('UNEXPECTED_VITAL',i,k);assert type(nv) in (int,float) and math.isfinite(nv)
  if k in {'Hunger','Thirst'}:assert 0<=nv<=re['expected_'+k.lower()+'_upper']+.00001<=100.00001
  else:assert 0<=v<=nv<=100
 assert all(re[k] is True for k in ['items13_exact_canonical','single_bits_exact_canonical','weight_exact_canonical'])
 old={x['Id']:x for x in o['items']};new={x['Id']:x for x in n['items']};assert set(new)<=set(old)
 for uid in set(old)-set(new):assert old[uid]['Template']==9 and old[uid]['Quantity']==1;removed.append((i,uid))
 for uid,item in new.items():
  assert uid not in uids;uids.add(uid)
  if item['WaterMl']!=old[uid]['WaterMl']:assert item['Template']==10 and old[uid]['WaterMl']-item['WaterMl']==250;water.append((i,uid))
assert len(uids)==2097 and len(removed)==7 and len(water)==18
p0=copy.deepcopy(b['whole_typed_progress']);p1=copy.deepcopy(a['whole_typed_progress']);ops0=p0.pop('ProcessedOperations');ops1=p1.pop('ProcessedOperations');assert len(ops0)==2289 and len(ops1)==2355 and len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1);assert set(p0['Characters'])==set(p1['Characters'])
for k in p0['Characters']:
 t0=p0['Characters'][k].pop('PlayedSeconds');t1=p1['Characters'][k].pop('PlayedSeconds');assert t1>=t0
assert p0==p1
c0=read(B/'current-common-readonly.json','963164cf68627c14177aff673630c6ced52ef2ad690ab522f0bf06860b613579');c1=read(A/'current-common-readonly.json','7bc497b7d3649c662c2c21ca344e872eab04a513257ed9d9a64f4f83da143e0a');assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ['marker','database','role']);assert {x['id'] for x in c0['accounts']}=={x['id'] for x in c1['accounts']} and len(c1['accounts'])==50;assert len(c1['leases'])==50 and all(x['state']=='stopped' for x in c1['leases'])
cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False and cp['world_entity_count']==7
pins=read(R/'work/s3-t3-integration/candidate-58-view-survival-throttle/source-pins.json','53f7fc1c6bb517a5bc92ee0a3cc4943eb3505f3de0919b0b3d8d1dd2db6773bd');assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items())
cache=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');assert len(cache['full_cache_files'])==13 and all(sha(Path(cache['cache_root'])/k)==v for k,v in cache['full_cache_files'].items())
result={'purpose':'ROOT58_FAILED_RAMP_PROTECTED50','status':'PROTECTED50_CANONICAL25_USES_EXACT_NO_UNKNOWN_EFFECT','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'canonical_replay':ref(A/'canonical-consumption-replay.json'),'before_assessment':ref(B/'baseline-assessment.json'),'summary':ref(S),'assessor':ref(Path(__file__)),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'cancelled_controls':ref(D/'cancelled-control-manifest.json'),'retained_native_last_use_ACKs':acks,'remaining_unique_UIDs':2097,'items13_origin_single_bits_slot_and_weight_exact':True,'every_character_body_wallet_health_ammo_identity_skills_xp_exact':True,'natural_vital_change_counts':dict(vc),'old_processed_operations':2289,'new_processed_operations':2355,'old_operations_set_retained_whole_other_progress_only_monotonic_Played':True,'all50_native0_and_leaseACKtrue_and_RO_stopped':True,'current58_source587_and_decoder_cache13_exact':True,'no_reset_refund_reseed_statewrite':True,'not_fulltyped7_or_parking_or_capacity600_1320_8h_PASS':True}
p=A/'baseline-assessment.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'sha256':sha(p),'uids':len(uids),'food':7,'water':4500,'ops':[2289,2355]}))
