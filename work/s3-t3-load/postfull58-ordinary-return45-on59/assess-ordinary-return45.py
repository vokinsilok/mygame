"""Сверка обычного возврата без бизнеса: полные50/UID/progress и исходные XYZ."""
from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os,sys
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
OLD=P/'retake-capture-dfd0803ebbec4dfaaa0d9aef19f4c946'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
assert len(sys.argv)==2
A=Path(sys.argv[1]);assert A.is_absolute() and A.parent==P and A.name.startswith('retake-capture-') and not any(p.is_symlink() for p in (A,*A.parents))
assert sha(OLD/'baseline-assessment.json')=='defb6e0ca9257b68ab9163fe36e6be21832675eef4fc172dd817a224dccd4836'
assert sha(OLD/'decoded-current-baseline.json')=='cacd9ed5aefdcf2bbd8674465dca797eefdc073bc0c30faa7e3db339a202554d'
assert sha(P/'population.json')=='5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f'
b=json.loads((OLD/'decoded-current-baseline.json').read_text());a=json.loads((A/'decoded-current-baseline.json').read_text());pop=json.loads((P/'population.json').read_text())
assert a['run_id']==b['run_id'] and a['server_id']==b['server_id'] and a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2097
assert len(a['characters'])==len(b['characters'])==50
targets={x['ordinal']:x for x in pop['accounts']};allowed={x['ordinal'] for x in b['characters'] if any(abs(x['position'][k]-targets[x['ordinal']][k])>.08 for k in ['x','y','z'])};assert allowed==set(range(45));changed=[];vitals=Counter();uids=set()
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
    if ordinal not in allowed:assert {k:v for k,v in new.items() if k!='row_version'}=={k:v for k,v in old.items() if k!='row_version'},('NOT_SELECTED_PAYLOAD_CHANGED',ordinal)
    target=next(x for x in pop['accounts'] if x['ordinal']==ordinal)
    for axis in ('x','y','z'):assert math.isfinite(new['position'][axis]) and abs(new['position'][axis]-target[axis])<=.08,('PARKING_XYZ',ordinal,axis,new['position'][axis],target[axis])
    for item in new['items']:
        uid=item['Id'];assert uid not in uids;uids.add(uid)
assert len(uids)==2097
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
assert len(c1['leases'])==len(c0['leases'])==50 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
D=Path(__file__).resolve().parent
summary=json.loads((D/'summary.json').read_text());assert summary['status']=='ALL45_ORDINARY_RETURN_NATIVE_COMPLETE_POSTRO_PENDING' and [x['ordinal'] for x in summary['results']]==list(range(45))
for result in summary['results']:
    path=Path(result['summary']['path']);assert sha(path)==result['summary']['sha256'];v=json.loads(path.read_text());assert v['route_complete'] is True and v['client']['native_exit_code']==0 and v['client']['lease_cleanup_confirmed'] is True
body=json.loads((D/'actual-body0-before-postreturn-RO.json').read_text());assert body['status']=='TWO_FRESH_AUTHORITATIVE_BODY0_ONLINE0_PUBLICATIONS_AFTER_NORMAL_RETURN' and all(x['body_count']==0 and x['fresh_publication'] is True for x in body['samples'][-2:])
result={'purpose':'ROOT59_FULL50_POST_FULL58_ORDINARY_RETURN45','status':'ALL_CORE_DATA_PRESERVED_ALL50_PARKED','capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'previous_assessment':ref(OLD/'baseline-assessment.json'),'assessor':ref(Path(__file__).resolve()),'all2097_items13_origin_singlebits_and_all50_identity_body_wallet_ammo_health_parts_skills_xp_exact':True,'changed_payload_ordinals':changed,'other_character_payloads_exact':50-len(changed),'natural_vital_changes':dict(vitals),'old_processed_operations':len(ops0),'new_processed_operations':len(ops1),'all_old_operations_retained_set_other_progress_exact_except_played':True,'all50_parking_fullXYZ_per_sealed_population_tolerance':.08,'all_existing_leases_stopped_or_expired':True,'lease_rows':len(c1['leases']),'lease_states':dict(Counter(x['state'] for x in c1['leases'])),'return_summary':ref(D/'summary.json'),'body0_before_RO':ref(D/'actual-body0-before-postreturn-RO.json'),'all45_native0_and_leaseACKtrue':True,'no_reset_reseed_refund_forcepose':True,'game50_or_T3_PASS':False}
out=A/'baseline-assessment.json';fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'assessment_sha256':sha(out),'changed_ordinals':changed,'operations':[len(ops0),len(ops1)]}))
