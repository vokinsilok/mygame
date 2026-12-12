from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
B=P/'retake-capture-de6ab844251d4cf59b1fc7ac8dad57c5';A=P/'retake-capture-3c7e9397850643d8ad5c66627f59a367';S=R/'work/s3-t3-load/t3-load-meshy-r1-20261107-113204-a019949c/summary.json'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
assert sha(B/'baseline-assessment.json')=='c4dff08b9aedd5f20c302321ba149caad2d8bb1308c9576651f72ebcf5be4757'
assert sha(B/'decoded-current-baseline.json')=='80c5863a99263a146d3cd62a3e77821e50868d730647bcf84981c6c3ee4bf953'
assert sha(A/'decoded-current-baseline.json')=='14eef03ae1b8d5e1257cd455dda82741ff82c7dbc2001db7b7f1de3c0dc0635e'
assert sha(S)=='999c35b33fdb5b982019985aa5cd78595e60dcc330f66e9b71418161f433e212'
b=json.loads((B/'decoded-current-baseline.json').read_text());a=json.loads((A/'decoded-current-baseline.json').read_text());s=json.loads(S.read_text());clients={c['ordinal']:c for c in s['clients']};admitted={k for k,c in clients.items() if c['owner_public_id']};assert admitted==set(range(25))|{26}
assert not s['complete'] and s['measured_seconds']==0 and all(not c['fees'] and not c['purchases'] and not c['storage_deposits'] and not c['storage_withdrawals'] for c in clients.values())
assert a['run_id']==b['run_id'] and a['server_id']==b['server_id'] and a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2200 and len(a['characters'])==len(b['characters'])==50
changed=[];uids=set();water_total=0;hands_ord=[]
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds','items','weight_grams'}
for n,o in zip(a['characters'],b['characters']):
    k=n['ordinal'];c=clients[k];assert k==o['ordinal']
    assert {x:y for x,y in n.items() if x not in exclude}=={x:y for x,y in o.items() if x not in exclude},('PROTECTED_CORE_CHANGED',k)
    assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds']
    if n['state_sha256']!=o['state_sha256']:changed.append(k);assert k in admitted
    old={x['Id']:x for x in o['items']};new={x['Id']:x for x in n['items']};assert set(old)==set(new) and len(old)==len(new)==44
    assert not uids.intersection(new);uids.update(new)
    uses=c['supply_use_acks'];assert all(v['Template']==10 and v['confirmedUseCount']==1 and v['expected_food_units']==0 and v['expected_water_ml']==250 for v in uses.values())
    assert (len(uses)==1)==(k in range(10));consumed=sum(v['expected_water_ml'] for v in uses.values());water_total+=consumed
    hands=c['actions'].get('Hands',0);assert hands==int(k in range(11));slot_changes=[]
    for uid,x in new.items():
        expected=copy.deepcopy(old[uid])
        if uid in uses:assert expected['Template']==10 and expected['WaterMl']==uses[uid]['first_preWaterMl'];expected['WaterMl']-=uses[uid]['expected_water_ml']
        if x['Slot']!=expected['Slot']:
            slot_changes.append((x['Template'],expected['Slot'],x['Slot']));expected['Slot']=x['Slot']
        assert x==expected,('UNEXPLAINED_ITEM_CHANGE',k)
    if hands:assert sorted(slot_changes)==[(1,9,1),(10,0,9)];hands_ord.append(k)
    else:assert not slot_changes
    assert n['weight_grams']==o['weight_grams']-consumed
    for name,v in o['vitals'].items():
        value=n['vitals'][name]
        if value==v:continue
        assert k in admitted and name in {'Hunger','Thirst','Fatigue','RestSeconds'} and type(value) in (int,float) and math.isfinite(value),('UNEXPLAINED_VITAL_CHANGE',k,name)
        if name=='Hunger':assert 0<=value<=v<=100
        elif name=='Thirst':assert 0<=value<=min(100,v+25*len(uses))
        elif name=='Fatigue':assert 0<=v<=value<=100
        else:assert 0<=value<=2
assert set(changed)==admitted and len(uids)==2200 and water_total==2500
g0=copy.deepcopy(b['whole_typed_progress']);g1=copy.deepcopy(a['whole_typed_progress']);ops0=g0.pop('ProcessedOperations');ops1=g1.pop('ProcessedOperations');assert len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1)
assert set(g0['Characters'])==set(g1['Characters'])
for key in g0['Characters']:assert g1['Characters'][key].pop('PlayedSeconds')>=g0['Characters'][key].pop('PlayedSeconds')
assert g0==g1
c0=json.loads((B/'current-common-readonly.json').read_text());c1=json.loads((A/'current-common-readonly.json').read_text());assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and c1['marker']==c0['marker'] and c1['database']==c0['database'] and c1['role']==c0['role']
accounts0={x['id']:x['generation'] for x in c0['accounts']};accounts1={x['id']:x['generation'] for x in c1['accounts']};assert set(accounts0)==set(accounts1) and len(accounts1)==50 and all(accounts1[k]>=v for k,v in accounts0.items())
assert {x['account_id'] for x in c0['leases']}=={x['account_id'] for x in c1['leases']} and len(c1['leases'])==35 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
v={'purpose':'ROOT_DATA_ASSESSMENT_AFTER_V12_TRANSPORT_FAILURE','status':'CORE_DATA_PRESERVED_ACKNOWLEDGED_WATER_AND_HANDS_RETAINED','source':ref(Path(__file__).resolve()),'capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'before':ref(B/'baseline-assessment.json'),'failed_summary':ref(S),'all50_identity_body_money_ammo_health_parts_skills_xp_and_item13_origin_bits_protected':True,'all2200_unique_item_uids_retained':True,'changed_payload_ordinals':changed,'other_raw_payloads_exact':50-len(changed),'water_use_10_ACKs_total_ml':water_total,'water_hands_and_rifle_weapon_slot_pairs':hands_ord,'all_old_operations_retained_set_other_progress_exact_except_played':True,'operation_counts':[len(ops0),len(ops1)],'leases':dict(Counter(x['state'] for x in c1['leases'])),'all_leases_stopped_or_expired':True,'no_native_false_cleanup_ACK_rewritten':True,'ordinary_return_needed_before_next_full_load':changed,'no_reset_reseed_refund_forcepose':True,'complete_profile_or_50_or_T3_PASS':False}
out=A/'baseline-assessment.json';fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':v['status'],'sha256':sha(out),'water_used_ml':water_total,'changed':changed,'ops':[len(ops0),len(ops1)]}))
