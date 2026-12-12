"""Только offline data audit после diagnostic55/90s, без SQL/gameplay/refund."""
from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-e699712ea3664164b7b21120e406f2ca';A=P/'retake-capture-77cde72fc86a4e87a656624e8fcbd4b9';D=R/'work/s3-t3-load/post-diag55-consumption-audit'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def read(p,h=None):
    if h:assert sha(p)==h,('PIN',p.name)
    return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','aea1690b2e2d182b33421153f0ac5974e86f4b97f719e0af6511d7322ef5c956');a=read(A/'decoded-current-baseline.json','abc2768353d8db853937701db86541e5e077d682d27f6ffc6d8b2d29dc7e77f3');prev=read(B/'baseline-assessment.json','fb2362ffc7062ca19626779d0bf9a6727edbb50ab93424696349b70bf2353b48')
replay=read(A/'canonical-consumption-replay.json','1b5575ef08c3315575087b0922311e3210847743db33d391f17a92c476426154');summary=read(R/'work/s3-t3-load/t3-load-meshy-r1-20261109-220302-27f46dc8/summary.json','ad1a52139f1b24186eae5dc59a26c896125a767777b0332862aefaf742f9406f')
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
assert len(a['characters'])==len(b['characters'])==len(replay['rows'])==50 and b['scoped_unique_item_uids']==2112 and a['scoped_unique_item_uids']==2108
assert replay['status']=='CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT' and (replay['food_units'],replay['water_ml'],replay['uses'])==(2,5250,23)
assert replay['hands_only_count']==0 and replay['depleted_water_uids']==2
allowed={c['ordinal'] for c in summary['clients'] if c['owner_public_id']};assert allowed==set(range(50))
assert all(c['fees']==c['purchases']==0 for c in summary['clients'])
completed={6,9,42}
assert set(summary['traffic_profile']['actual_completed_storage_ordinals'])=={9,42}
assert sum(c['storage_deposits'] for c in summary['clients'])==sum(c['storage_withdrawals'] for c in summary['clients'])==3
assert all(c['storage_deposits']==c['storage_withdrawals']==c['storage_cycles']==(1 if c['ordinal'] in completed else 0) for c in summary['clients'])
# SDKACK и позднее RO — разные свидетельства. Четыре false сохраняются как unconfirmed.
assert [c['ordinal'] for c in summary['clients'] if c['cleanup']['native_exit_code']==0]==list(range(50))
assert [c['ordinal'] for c in summary['clients'] if not c['cleanup']['lease_cleanup_confirmed']]==[0,1,2,4]
assert all(c['cleanup'].get('lease_cleanup_checks')==5 and c['cleanup'].get('lease_cleanup_unconfirmed') is True for c in summary['clients'] if c['ordinal'] in {0,1,2,4})
assert all(c['failure'] is None and c['storage_failure'] is None for c in summary['clients'])
late=read(P/'retake-capture-7b882019608b4b24a084437e38b97196/current-common-readonly.json','3061dc14ae4bfd5aaf4c6c44e63383a07f9aef6a3d54c9c1fb3c35fdef1ecd13')
assert late['transaction_read_only']=='on' and late['isolation']=='repeatable read' and len(late['leases'])==50 and all(x['state']=='stopped' for x in late['leases'])
assert {c['ordinal'] for c in summary['clients'] if c['actions'].get('bank-transfer',0)}=={0,1,2,3,4,5,7,8}
assert all(c['actions'].get('bank-transfer',0) in {0,1} for c in summary['clients'])

expected_food_roles={c['ordinal'] for c in summary['clients'] if any(v['Template']==9 for v in c['supply_use_acks'].values())}
expected_depleted_roles={c['ordinal'] for c in summary['clients'] if any(v['Template']==10 and v['first_preWaterMl']==v['expected_water_ml'] for v in c['supply_use_acks'].values())}
expected_water_roles={c['ordinal'] for c in summary['clients'] if any(v['Template']==10 for v in c['supply_use_acks'].values())}-expected_depleted_roles
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','item_single_bits','weight_grams','money'};changed=[];vital_changes=Counter();uids=set();removed=[];water=[];depleted=[]
for n,o,re in zip(a['characters'],b['characters'],replay['rows']):
    ordinal=n['ordinal'];assert ordinal==o['ordinal']==re['ordinal']
    # Exactly one-unit transfers to next ordinal from canonical measured cycle; no fee/purchase.
    outgoing=summary['clients'][ordinal]['actions'].get('bank-transfer',0);incoming=summary['clients'][(ordinal-1)%50]['actions'].get('bank-transfer',0)
    assert n['money']==o['money']-outgoing+incoming,('EXACT_TRANSFER_WALLET',ordinal)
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
        else:assert item['Template']==10 and item['Quantity']==1 and item['WaterMl']==250 and ordinal in expected_depleted_roles;depleted.append((ordinal,uid))
    for uid,item in newitems.items():
        assert uid not in uids;uids.add(uid)
        if item['WaterMl']!=olditems[uid]['WaterMl']:assert item['Template']==10 and olditems[uid]['WaterMl']-item['WaterMl']==summary['clients'][ordinal]['supply_use_acks'][uid]['expected_water_ml'];water.append((ordinal,uid))
    assert all(re[k] is True for k in ('items13_exact_canonical','single_bits_exact_canonical','weight_exact_canonical'))
assert changed==list(range(50)) and len(uids)==2108 and len(removed)==2 and len(water)==19 and len(depleted)==2
assert {o for o,u in removed}==expected_food_roles and {o for o,u in water}==expected_water_roles
g0=copy.deepcopy(b['whole_typed_progress']);g1=copy.deepcopy(a['whole_typed_progress']);ops0=g0.pop('ProcessedOperations');ops1=g1.pop('ProcessedOperations')
assert len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1)
assert set(g0['Characters'])==set(g1['Characters'])
for k in g0['Characters']:
    p0=g0['Characters'][k].pop('PlayedSeconds');p1=g1['Characters'][k].pop('PlayedSeconds');assert p1>=p0
assert g0==g1,('OTHER_PROGRESS_CHANGED',)
c0=read(B/'current-common-readonly.json');c1=read(A/'current-common-readonly.json','702ee082419a720d878b8cd93e1b80b09040500906cd7588a985ee05afb6c857');pop=read(P/'population.json','5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f')
assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ('marker','database','role'))
accounts0={x['id']:x['generation'] for x in c0['accounts']};accounts1={x['id']:x['generation'] for x in c1['accounts']};assert set(accounts1)==set(accounts0)=={x['account_id'] for x in pop['accounts']} and len(accounts1)==50 and all(accounts1[k]>=v for k,v in accounts0.items())
assert len(c1['leases'])==50 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
proof=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');cache=Path(proof['cache_root']);assert len(proof['full_cache_files'])==13 and all(sha(cache/k)==v for k,v in proof['full_cache_files'].items())
pins=read(R/'work/s3-t3-integration/candidate-55-paired-network-diagnostics/source-pins.json');assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items())
cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False and cp['world_entity_count']==7
result={'purpose':'ROOT55_DIAGNOSTIC90_PROTECTED_DATA_AUDIT','status':'PROTECTED50_PRESERVED_EXACT_CONFIRMED_CONSUMPTION','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'canonical_replay':ref(A/'canonical-consumption-replay.json'),'previous_assessment':ref(B/'baseline-assessment.json'),'assessor':ref(Path(__file__).resolve()),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'all50_identity_body_ammo_health_parts_skills_xp_exact_wallet_matches_exact_eight_transfers':True,'all_remaining2108_items13_origin_singlebits_slots_weight_match_exact_canonical_hands_use_replay':True,'confirmed_water_uses21_ml':5250,'confirmed_food_uid_removals2':True,'confirmed_depleted_water_uid_removals2':True,'canonical_replay_and_full_equality_exclude_extra_durable_item_effect_not_wait_kind_alone':True,'sdk_lease_ACK_true_count':46,'sdk_lease_ACK_false_unconfirmed_ordinals':[0,1,2,4],'separate_late_RO_all50_stopped':ref(P/'retake-capture-7b882019608b4b24a084437e38b97196/current-common-readonly.json'),'storage_balanced_pairs':[6,9,42],'storage_within_actual90':[9,42],'storage_only_drain':[6],'all_old_uid_except_confirmed_food_and_depleted_water_consumption_retained':True,'natural_vital_changes':dict(vital_changes),'changed_payload_ordinals':changed,'all50_only_canonical_and_natural_changes':True,'old_processed_operations':len(ops0),'new_processed_operations':len(ops1),'all_old_operations_retained_set_other_whole_progress_exact_except_monotonic_played':True,'all_existing50_leases_stopped_or_expired':True,'lease_states':dict(Counter(x['state'] for x in c1['leases'])),'source587_current55_exact_after':True,'production_decoder_cache13_current_exact':True,'all7_world_entities_count_only_not_full_payload_audit':True,'not_parking_proof':True,'no_reset_reseed_refund_forcepose':True,'capacity50_600_1320_8h_or_T3_PASS':False}
fd=os.open(A/'baseline-assessment.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'assessment_sha256':sha(A/'baseline-assessment.json'),'remaining_uids':len(uids),'water_ml':5250,'food_removed':2,'operations':[len(ops0),len(ops1)],'changed_ordinals':changed,'lease_states':result['lease_states']}))
