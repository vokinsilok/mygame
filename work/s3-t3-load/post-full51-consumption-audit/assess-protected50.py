"""Только offline data audit после FAIL30, без SQL/gameplay/refund."""
from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-0f7da127809745fb917475d891fd60f5';A=P/'retake-capture-5c2bab46b67b48128cd52c9dbc42e051';D=R/'work/s3-t3-load/post-full51-consumption-audit'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def read(p,h=None):
    if h:assert sha(p)==h,('PIN',p.name)
    return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','3bc9d91f1348b67e65390f08bf1e19615bad960a06f9fd4d83e836261704f86f');a=read(A/'decoded-current-baseline.json','93f08d9a79df73c13c2ae6b7fdc96b9654c3d9efb34b3769d955379daae69ae6');prev=read(B/'baseline-assessment.json','c407fc54511e52d728dddb7038a9224ae6fc1613cecd75e092b019ce1a9b4f0e')
replay=read(A/'canonical-consumption-replay.json','8c3c3200ddc4dec1281c65107c38bf0b844d1e3fa750fd08c8a5db2adcad6965');summary=read(R/'work/s3-t3-load/t3-load-meshy-r1-20261107-230727-95082e5d/summary.json','44553dd3bf58f9a851cef9000bf0cbb585565788173a8ba74a566cd6d3781545')
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
assert len(a['characters'])==len(b['characters'])==len(replay['rows'])==50 and b['scoped_unique_item_uids']==2163 and a['scoped_unique_item_uids']==2160
assert replay['status']=='CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT' and (replay['food_units'],replay['water_ml'],replay['uses'])==(0,2000,8)
assert replay['hands_only_count']==1 and replay['depleted_water_uids']==3 and replay['hands_only_native7_operation']=='42fcdf8c-b607-5181-a970-2ed803b86dfb'
allowed={c['ordinal'] for c in summary['clients'] if c['owner_public_id']};assert allowed==set(range(30))
assert all(c['fees']==c['purchases']==c['storage_deposits']==c['storage_withdrawals']==0 for c in summary['clients'])
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits','weight_grams'};changed=[];vital_changes=Counter();uids=set();removed=[];water=[];depleted=[]
for n,o,re in zip(a['characters'],b['characters'],replay['rows']):
    ordinal=n['ordinal'];assert ordinal==o['ordinal']==re['ordinal']
    assert {k:v for k,v in n.items() if k not in exclude}=={k:v for k,v in o.items() if k not in exclude},('PROTECTED_CORE',ordinal)
    assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds']
    if n['state_sha256']!=o['state_sha256']:changed.append(ordinal);assert ordinal in allowed
    for k,v in o['vitals'].items():
        nv=n['vitals'][k]
        if nv==v:continue
        vital_changes[k]+=1;assert ordinal in allowed and k in {'Hunger','Thirst','Fatigue','RestSeconds'},('UNEXPECTED_VITAL',ordinal,k)
        assert type(nv) in (int,float) and math.isfinite(nv)
        if k in {'Hunger','Thirst'}:assert 0<=nv<=re['expected_'+k.lower()+'_upper']+0.00001<=100.00001,('NUTRITION',ordinal,k)
        elif k=='Fatigue':assert 0<=v<=nv<=100
        else:assert 0<=nv<=2
    if ordinal not in allowed:assert n==o,('UNSTARTED_CHANGED',ordinal)
    for v in n['position'].values():assert math.isfinite(v)
    olditems={x['Id']:x for x in o['items']};newitems={x['Id']:x for x in n['items']};assert set(newitems)<=set(olditems)
    for uid in set(olditems)-set(newitems):
        item=olditems[uid]
        if item['Template']==9:assert item['Quantity']==1;removed.append((ordinal,uid))
        else:assert item['Template']==10 and item['Quantity']==1 and item['WaterMl']==250 and ordinal in {1,3,4};depleted.append((ordinal,uid))
    for uid,item in newitems.items():
        assert uid not in uids;uids.add(uid)
        if item['WaterMl']!=olditems[uid]['WaterMl']:assert item['Template']==10 and olditems[uid]['WaterMl']-item['WaterMl']==250;water.append((ordinal,uid))
    assert all(re[k] is True for k in ('items13_exact_canonical','single_bits_exact_canonical','weight_exact_canonical'))
assert changed==list(range(30)) and len(uids)==2160 and len(removed)==0 and len(water)==5 and len(depleted)==3
assert {o for o,u in removed}==set() and {o for o,u in water}=={15,16,17,18,19}
g0=copy.deepcopy(b['whole_typed_progress']);g1=copy.deepcopy(a['whole_typed_progress']);ops0=g0.pop('ProcessedOperations');ops1=g1.pop('ProcessedOperations')
assert len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1)
assert set(g0['Characters'])==set(g1['Characters'])
for k in g0['Characters']:
    p0=g0['Characters'][k].pop('PlayedSeconds');p1=g1['Characters'][k].pop('PlayedSeconds');assert p1>=p0
assert g0==g1,('OTHER_PROGRESS_CHANGED',)
c0=read(B/'current-common-readonly.json');c1=read(A/'current-common-readonly.json','e5bc296848f2b130bed005fa29578f896dd73a2a168f5c3255859a5637d14d3b');pop=read(P/'population.json','5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f')
assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ('marker','database','role'))
accounts0={x['id']:x['generation'] for x in c0['accounts']};accounts1={x['id']:x['generation'] for x in c1['accounts']};assert set(accounts1)==set(accounts0)=={x['account_id'] for x in pop['accounts']} and len(accounts1)==50 and all(accounts1[k]>=v for k,v in accounts0.items())
assert len(c1['leases'])==35 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
proof=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');cache=Path(proof['cache_root']);assert len(proof['full_cache_files'])==13 and all(sha(cache/k)==v for k,v in proof['full_cache_files'].items())
pins=read(R/'work/s3-t3-integration/candidate-51-frame-budget32/source-pins.json');assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items())
cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False and cp['world_entity_count']==7
result={'purpose':'ROOT51_FULL50_AFTER_FAILED30_PROTECTED_DATA_AUDIT','status':'PROTECTED50_PRESERVED_EXACT_CONFIRMED_CONSUMPTION','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'canonical_replay':ref(A/'canonical-consumption-replay.json'),'previous_assessment':ref(B/'baseline-assessment.json'),'assessor':ref(Path(__file__).resolve()),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'all50_identity_body_wallet_ammo_health_parts_skills_xp_exact':True,'all_remaining2160_items13_origin_singlebits_slots_weight_match_exact_canonical_hands_use_replay':True,'confirmed_water_uses8_ml':2000,'confirmed_food_uid_removals0':True,'confirmed_depleted_water_uid_removals3':True,'confirmed_extra_hands_only_actor7_native_ack':True,'all_old_uid_except_confirmed_food_and_depleted_water_consumption_retained':True,'natural_vital_changes':dict(vital_changes),'changed_payload_ordinals':changed,'other20_payloads_exact':True,'old_processed_operations':len(ops0),'new_processed_operations':len(ops1),'all_old_operations_retained_set_other_whole_progress_exact_except_monotonic_played':True,'all_existing35_leases_stopped_or_expired':True,'lease_states':dict(Counter(x['state'] for x in c1['leases'])),'source587_current51_exact_after':True,'production_decoder_cache13_current_exact':True,'all7_world_entities_count_only_not_full_payload_audit':True,'not_parking_proof':True,'no_reset_reseed_refund_forcepose':True,'capacity50_600_1320_8h_or_T3_PASS':False}
fd=os.open(A/'baseline-assessment.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'assessment_sha256':sha(A/'baseline-assessment.json'),'remaining_uids':len(uids),'water_ml':2000,'food_removed':0,'operations':[len(ops0),len(ops1)],'changed_ordinals':changed,'lease_states':result['lease_states']}))
