"""Только offline data audit после FAIL30, без SQL/gameplay/refund."""
from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';B=P/'retake-capture-0f54780257e240ec8f15ff5bf468e055';A=P/'retake-capture-587b1ec094d842d983e2b8e075f91fac';D=R/'work/s3-t3-load/post-full54-network-failure-audit'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def read(p,h=None):
    if h:assert sha(p)==h,('PIN',p.name)
    return json.loads(p.read_text())
b=read(B/'decoded-current-baseline.json','074131b6dd960340019282eca4a2d99cc839289305c7e90c31e05ee04f63a97a');a=read(A/'decoded-current-baseline.json','e32922f3104dc61259abbd6bd528c1418f66927ac26b71da2844d38a093f7da9');prev=read(B/'baseline-assessment.json','b0ae87dcd354883662f6745bfe698992162c7275b624cccf2258422e6370df47')
replay=read(A/'canonical-consumption-replay.json','785a8c8186b2c46df6fc6a80ca1d88aebd24e2a11f4e81f4d502fab97ffbd0f5');summary=read(R/'work/s3-t3-load/t3-load-meshy-r1-20261109-211529-fa502904/summary.json','d98ab764e07318f40677c6fcadba36c23deaa354029ca1cbcc7ca33f6fe78b40')
assert a['run_id']==b['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and a['server_id']==b['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67'
assert len(a['characters'])==len(b['characters'])==len(replay['rows'])==50 and b['scoped_unique_item_uids']==2121 and a['scoped_unique_item_uids']==2112
assert replay['status']=='CANONICAL_ITEMS_WEIGHT_SINGLE_BITS_EXACT' and (replay['food_units'],replay['water_ml'],replay['uses'])==(6,2750,17)
assert replay['hands_only_count']==0 and replay['depleted_water_uids']==3
allowed={c['ordinal'] for c in summary['clients'] if c['owner_public_id']};assert allowed==set(range(50))
assert all(c['fees']==c['purchases']==0 for c in summary['clients'])
completed={1,10}
assert set(summary['traffic_profile']['actual_completed_storage_ordinals'])==completed
assert sum(c['storage_deposits'] for c in summary['clients'])==sum(c['storage_withdrawals'] for c in summary['clients'])==2
assert all(c['storage_deposits']==c['storage_withdrawals']==c['storage_cycles']==(1 if c['ordinal'] in completed else 0) for c in summary['clients'])
# Все50 native завершены exit0, каждый lease ACKtrue; прежние5false52 не переписываются.
assert [c['ordinal'] for c in summary['clients'] if c['cleanup']['native_exit_code']==0]==list(range(50))
assert [c['ordinal'] for c in summary['clients'] if c['cleanup']['native_exit_code']==0 and not c['cleanup']['lease_cleanup_confirmed']]==[]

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
assert changed==list(range(50)) and len(uids)==2112 and len(removed)==6 and len(water)==8 and len(depleted)==3
assert {o for o,u in removed}==expected_food_roles and {o for o,u in water}==expected_water_roles
g0=copy.deepcopy(b['whole_typed_progress']);g1=copy.deepcopy(a['whole_typed_progress']);ops0=g0.pop('ProcessedOperations');ops1=g1.pop('ProcessedOperations')
assert len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1)
assert set(g0['Characters'])==set(g1['Characters'])
for k in g0['Characters']:
    p0=g0['Characters'][k].pop('PlayedSeconds');p1=g1['Characters'][k].pop('PlayedSeconds');assert p1>=p0
assert g0==g1,('OTHER_PROGRESS_CHANGED',)
c0=read(B/'current-common-readonly.json');c1=read(A/'current-common-readonly.json','f0da355c3470addce39d218c88717b42e906f7f31340e53d75cf282bc3e5a6bd');pop=read(P/'population.json','5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f')
assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and all(c1[k]==c0[k] for k in ('marker','database','role'))
accounts0={x['id']:x['generation'] for x in c0['accounts']};accounts1={x['id']:x['generation'] for x in c1['accounts']};assert set(accounts1)==set(accounts0)=={x['account_id'] for x in pop['accounts']} and len(accounts1)==50 and all(accounts1[k]>=v for k,v in accounts0.items())
assert len(c1['leases'])==50 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
proof=read(R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json','4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff');cache=Path(proof['cache_root']);assert len(proof['full_cache_files'])==13 and all(sha(cache/k)==v for k,v in proof['full_cache_files'].items())
pins=read(R/'work/s3-t3-integration/candidate-54-standing-diagnostic-approach2/source-pins.json');assert len(pins)==587 and all(sha(R/k)==v for k,v in pins.items())
cp=read(A/'capture-proof.json');assert cp['actual_both_startup_and_transaction_RO_RR'] is True and cp['mutations_or_reseed'] is False and cp['world_entity_count']==7
result={'purpose':'ROOT54_FULL50_AFTER_FAILED_NETWORK_RATE_PROTECTED_DATA_AUDIT','status':'PROTECTED50_PRESERVED_EXACT_CONFIRMED_CONSUMPTION','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'canonical_replay':ref(A/'canonical-consumption-replay.json'),'previous_assessment':ref(B/'baseline-assessment.json'),'assessor':ref(Path(__file__).resolve()),'replay_source':ref(D/'Program.cs'),'replay_binary':ref(D/'bin/Release/net10.0/ConsumptionAudit.dll'),'all50_identity_body_ammo_health_parts_skills_xp_exact_wallet_matches_exact_four_transfers':True,'all_remaining2112_items13_origin_singlebits_slots_weight_match_exact_canonical_hands_use_replay':True,'confirmed_water_uses11_ml':2750,'confirmed_food_uid_removals6':True,'confirmed_depleted_water_uid_removals3':True,'all50_cancelled_rawcopies_wait_only_no_extra_use':True,'all_old_uid_except_confirmed_food_and_depleted_water_consumption_retained':True,'natural_vital_changes':dict(vital_changes),'changed_payload_ordinals':changed,'all50_only_canonical_and_natural_changes':True,'old_processed_operations':len(ops0),'new_processed_operations':len(ops1),'all_old_operations_retained_set_other_whole_progress_exact_except_monotonic_played':True,'all_existing50_leases_stopped_or_expired':True,'lease_states':dict(Counter(x['state'] for x in c1['leases'])),'source587_current54_exact_after':True,'production_decoder_cache13_current_exact':True,'all7_world_entities_count_only_not_full_payload_audit':True,'not_parking_proof':True,'no_reset_reseed_refund_forcepose':True,'capacity50_600_1320_8h_or_T3_PASS':False}
fd=os.open(A/'baseline-assessment.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'assessment_sha256':sha(A/'baseline-assessment.json'),'remaining_uids':len(uids),'water_ml':2750,'food_removed':6,'operations':[len(ops0),len(ops1)],'changed_ordinals':changed,'lease_states':result['lease_states']}))
