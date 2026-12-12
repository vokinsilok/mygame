"""Проверка полного сохранения данных после ordinary idle/view мини, без parking credit."""
from pathlib import Path
from collections import Counter
import copy,hashlib,json,math,os,sys
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
assert len(sys.argv)==5
B,A,S=map(Path,sys.argv[1:4]);expected_before=sys.argv[4]
assert A.parent==B.parent==S.parent.parent==P and A.name.startswith('retake-capture-') and B.name.startswith('retake-capture-') and S.parent.name.startswith('transport-mini-')
assert all(not x.is_symlink() for p in (A,B,S) for x in (p,*p.parents)) and sha(B/'baseline-assessment.json')==expected_before
b=json.loads((B/'decoded-current-baseline.json').read_text());a=json.loads((A/'decoded-current-baseline.json').read_text());s=json.loads(S.read_text());admitted={x['ordinal'] for x in s['actors'] if x['owner_confirmed']}
assert s['purpose']=='TRANSPORT_IDLE_VIEW_MINI_NOT_CAPACITY' and s['no_gameplay_business_move_supply_or_forced_state'] is True and len(admitted)<=30
assert a['run_id']==b['run_id'] and a['server_id']==b['server_id'] and a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2200 and len(a['characters'])==len(b['characters'])==50
exclude={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds'};changed=[];position_changed=[];uids=set()
for n,o in zip(a['characters'],b['characters']):
    k=n['ordinal'];assert k==o['ordinal']
    assert {x:y for x,y in n.items() if x not in exclude}=={x:y for x,y in o.items() if x not in exclude},('PROTECTED_DATA_CHANGED',k)
    assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds']
    if n['state_sha256']!=o['state_sha256']:changed.append(k);assert k in admitted
    if n['position_single_bits']!=o['position_single_bits']:position_changed.append(k);assert k in admitted
    for axis in ('x','y','z'):assert math.isfinite(n['position'][axis])
    for name,value in n['vitals'].items():
        previous=o['vitals'][name]
        if value==previous:continue
        assert k in admitted and name in {'Hunger','Thirst','Fatigue','RestSeconds'} and type(value) in (int,float) and math.isfinite(value)
        if name in {'Hunger','Thirst'}:assert 0<=value<=previous<=100
        elif name=='Fatigue':assert 0<=previous<=value<=100
        else:assert 0<=value<=2
    for item in n['items']:assert item['Id'] not in uids;uids.add(item['Id'])
assert len(uids)==2200
g0=copy.deepcopy(b['whole_typed_progress']);g1=copy.deepcopy(a['whole_typed_progress']);ops0=g0.pop('ProcessedOperations');ops1=g1.pop('ProcessedOperations');assert len(set(ops0))==len(ops0) and len(set(ops1))==len(ops1) and set(ops0)<=set(ops1)
assert set(g0['Characters'])==set(g1['Characters'])
for key in g0['Characters']:assert g1['Characters'][key].pop('PlayedSeconds')>=g0['Characters'][key].pop('PlayedSeconds')
assert g0==g1
c0=json.loads((B/'current-common-readonly.json').read_text());c1=json.loads((A/'current-common-readonly.json').read_text());assert c1['transaction_read_only']=='on' and c1['isolation']=='repeatable read' and c1['marker']==c0['marker'] and c1['database']==c0['database'] and c1['role']==c0['role']
u0={x['id']:x['generation'] for x in c0['accounts']};u1={x['id']:x['generation'] for x in c1['accounts']};assert set(u0)==set(u1) and len(u1)==50 and all(u1[k]>=v for k,v in u0.items())
assert {x['account_id'] for x in c0['leases']}=={x['account_id'] for x in c1['leases']} and len(c1['leases'])==35 and all(x['state']=='stopped' or x['expired'] is True for x in c1['leases'])
v={'purpose':'ROOT_ORDINARY_IDLE_VIEW_MINI_DURABLE_COMPARE','status':'CORE_DATA_PRESERVED_ORDINARY_MINI_NO_PARKING_CREDIT','source':ref(Path(__file__).resolve()),'capture':ref(A/'capture-proof.json'),'decoded':ref(A/'decoded-current-baseline.json'),'common':ref(A/'current-common-readonly.json'),'before':ref(B/'baseline-assessment.json'),'mini_summary':ref(S),'all50_full_protected_core_and2200_items13_origin_single_bits_exact':True,'changed_payload_ordinals':changed,'other_raw_payloads_exact':50-len(changed),'position_changed_ordinals':position_changed,'operations':[len(ops0),len(ops1)],'all_old_operations_retained_set_other_progress_exact_except_played':True,'lease_states':dict(Counter(x['state'] for x in c1['leases'])),'all_leases_stopped_or_expired':True,'no_reset_reseed_refund_forcepose_or_ACK_rewrite':True,'parking_or_capacity_or_T3_PASS':False}
out=A/'baseline-assessment.json';fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':v['status'],'sha256':sha(out),'changed':changed,'operations':v['operations']}))
