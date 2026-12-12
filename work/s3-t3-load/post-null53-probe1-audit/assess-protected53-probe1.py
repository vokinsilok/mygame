"""Сверка обычного возврата без бизнеса: полные50/UID/progress и исходные XYZ."""
from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os,sys
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
OLD=P/'retake-capture-5736ec53b4cd4300878f8234926c3230'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
assert len(sys.argv)==2
A=Path(sys.argv[1]);assert A.is_absolute() and A.parent==P and A.name.startswith('retake-capture-') and not any(p.is_symlink() for p in (A,*A.parents))
assert sha(OLD/'baseline-assessment.json')=='a0f658b71721543161295adcec9c48c331e19232ad852a6c9376e2f49b111c1e'
assert sha(OLD/'decoded-current-baseline.json')=='919db4e1ad7c0e5b4be14ebd026a793e304d39cbb8cd1485b123ea37cb534fe9'
assert sha(P/'population.json')=='5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f'
b=json.loads((OLD/'decoded-current-baseline.json').read_text());a=json.loads((A/'decoded-current-baseline.json').read_text());pop=json.loads((P/'population.json').read_text())
assert a['run_id']==b['run_id'] and a['server_id']==b['server_id'] and a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2154
assert len(a['characters'])==len(b['characters'])==50
allowed={0};changed=[];vitals=Counter();uids=set()
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds'}
for new,old in zip(a['characters'],b['characters']):
    ordinal=new['ordinal'];assert ordinal==old['ordinal']
    assert {k:v for k,v in new.items() if k not in exclude}=={k:v for k,v in old.items() if k not in exclude},('CORE_DATA_CHANGED',ordinal)
    assert new['row_version']>=old['row_version'] and new['played_seconds']>=old['played_seconds']
    if new['state_sha256']!=old['state_sha256']:changed.append(ordinal);assert ordinal in allowed
    for k,v in old['vitals'].items():
        nv=new['vitals'][k]
        if nv==v:continue
        vitals[k]+=1
        assert k in {'Hunger','Thirst','Fatigue','RestSeconds'} and ordinal in allowed,('UNEXPECTED_VITAL',ordinal,k)
        assert type(nv) in (int,float) and math.isfinite(nv)
        if k in {'Hunger','Thirst'}:assert 0<=nv<=v<=100
        elif k=='Fatigue':assert 0<=v<=nv<=100
        else:assert 0<=nv<=2
    target=next(x for x in pop['accounts'] if x['ordinal']==ordinal)
    for axis in ('x','y','z'):
        destination=target[axis]+(.25 if ordinal==0 and axis=='x' else 0)
        assert math.isfinite(new['position'][axis]) and abs(new['position'][axis]-destination)<=.08,('PARTIAL_OUTBOUND0_OR_PARKING_OTHER49',ordinal,axis,new['position'][axis],destination)
    for item in new['items']:
        uid=item['Id'];assert uid not in uids;uids.add(uid)
assert len(uids)==2154
g0=copy.deepcopy(b['whole_typed_progress']);g1=copy.deepcopy(a['whole_typed_progress'])
ops0=g0.pop('ProcessedOperations');ops1=g1.pop('ProcessedOperations')
assert len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1)
assert set(g0['Characters'])==set(g1['Characters'])
for k in g0['Characters']:
    p0=g0['Characters'][k].pop('PlayedSeconds');p1=g1['Characters'][k].pop('PlayedSeconds');assert p1>=p0
assert g0==g1
c0=json.loads((OLD/'current-common-readonly.json').read_text());c1=json.loads((A/'current-common-readonly.json').read_text())
assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read'
assert c1['marker']==c0['marker'] and c1['database']==c0['database'] and c1['role']==c0['role']
accounts0={x['id']:x['generation'] for x in c0['accounts']};accounts1={x['id']:x['generation'] for x in c1['accounts']}
assert set(accounts1)==set(accounts0)=={x['account_id'] for x in pop['accounts']} and len(accounts1)==50
assert all(accounts1[k]>=v for k,v in accounts0.items())
assert len(c1['leases'])==len(c0['leases'])==35 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
result={'purpose':'ROOT53_FULL50_AFTER_NULL_PROBE1_OUTBOUND_DEADLINE','status':'ALL_CORE_DATA_PRESERVED_ONLY_ACTOR0_AT_OUTBOUND_NOT_PARKED','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'previous_assessment':ref(OLD/'baseline-assessment.json'),'assessor':ref(Path(__file__).resolve()),'all2154_items13_origin_singlebits_and_all50_identity_body_wallet_ammo_health_parts_skills_xp_exact':True,'changed_payload_ordinals':changed,'other_character_payloads_exact':50-len(changed),'natural_vital_changes':dict(vitals),'old_processed_operations':len(ops0),'new_processed_operations':len(ops1),'all_old_operations_retained_set_other_progress_exact_except_played':True,'all_other49_parking_fullXYZ_per_sealed_population_tolerance':.08,'all_existing_leases_stopped_or_expired':True,'lease_rows':len(c1['leases']),'lease_states':dict(Counter(x['state'] for x in c1['leases'])),'actor14_old_native_cleanup_false_ack_preserved':True,'no_reset_reseed_refund_forcepose':True,'game50_or_T3_PASS':False}
out=A/'baseline-assessment.json';fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'assessment_sha256':sha(out),'changed_ordinals':changed,'operations':[len(ops0),len(ops1)]}))
