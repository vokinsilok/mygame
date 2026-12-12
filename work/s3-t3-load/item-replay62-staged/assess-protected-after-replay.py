"""Сверка завершённого replay28 с RO до/после; никаких изменений игрового мира."""
from pathlib import Path
import copy,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent
P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
B=P/'retake-capture-70f6fd5c500d450386e083eb02fa3715';A=P/'retake-capture-dd4a41cf19454e109546fbffa1e71abe'
CASE=D/'case-8036da2521584b558657b8673c7bddbf';C=R/'work/s3-t3-integration/candidate-62-ui-boot-status-r2'
OP='b844af38-36f0-5278-8bb0-7c4c9a47a3a7';UID='30c2bfa0-7934-4423-93b4-87be93b21d5b'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(p,h=None):
 if h:assert sha(p)==h,('PIN',p)
 return json.loads(p.read_text())
def ref(p):return {'path':str(p),'sha256':sha(p)}
b=read(B/'decoded-current-baseline.json','348479cd5268f041f6829e998e061376ea8de9c9090e4b2d9b74b3d563838143')
a=read(A/'decoded-current-baseline.json','2a5b177e27b6aa60fdbeeba5b34b7c38b2454cc21bb4c3c458e09e3e00a1aea1')
s=read(CASE/'summary.json','cf6fad98076c1bb42d88eb3e2378e1c83a8532d76f62f18cccf4c9d0eee89e22')
assert s['status']=='COMMITTED_USE_REPLAY_NATIVE_COMPLETE' and s['failure'] is None
assert s['native_cleanup']['native_exit_code']==0 and s['native_cleanup']['lease_cleanup_confirmed'] is True
assert s['actor']['ordinal']==28 and s['actor']['cleanup_complete'] is True and s['actor']['actions']['Use']==1
native0=read(CASE/'before-replay.json');native1=read(CASE/'after-replay.json');terminal=read(CASE/'replay-terminal.json')
assert UID not in {x['id'] for x in native0['inventory']} and UID not in {x['id'] for x in native1['inventory']}
assert sorted(native0['inventory'],key=lambda x:x['id'])==sorted(native1['inventory'],key=lambda x:x['id'])
assert native0['last_action_operation']!=OP and terminal['last_action_operation']==OP and terminal['last_action_result']==1 and terminal['action_ends']==0
trace=terminal['qa_item_dispatch_trace'];assert len(trace)==2 and trace[0]['phase']=='client-dispatch' and trace[0]['owner_nv_matches'] is False and trace[1]['phase']=='client-ack-observed' and trace[1]['owner_nv_matches'] is True and trace[1]['owner_nv_result']==1
ack_seconds=trace[1]['realtime_seconds']-trace[0]['realtime_seconds'];assert 0<=ack_seconds<1
assert len(a['characters'])==len(b['characters'])==50 and a['scoped_unique_item_uids']==b['scoped_unique_item_uids']==2076
ignored={'row_version','state_sha256','position','position_single_bits','vitals','played_seconds'}
for n,o in zip(a['characters'],b['characters']):
 i=n['ordinal'];assert i==o['ordinal']
 assert {k:v for k,v in n.items() if k not in ignored}=={k:v for k,v in o.items() if k not in ignored},('ALL_PROTECTED_FIELDS',i)
 if i!=28:assert n==o,('UNSTARTED49_PAYLOAD',i)
 else:
  assert n['row_version']>=o['row_version'] and n['played_seconds']>=o['played_seconds']
  assert all(math.isfinite(v) for v in n['position'].values())
  for k,v in o['vitals'].items():
   w=n['vitals'][k]
   if v==w:continue
   assert k in {'Hunger','Thirst','Fatigue'} and math.isfinite(w)
   assert 0<=w<=v<=100 if k in {'Hunger','Thirst'} else 0<=v<=w<=100
p0=copy.deepcopy(b['whole_typed_progress']);p1=copy.deepcopy(a['whole_typed_progress']);ops0=p0.pop('ProcessedOperations');ops1=p1.pop('ProcessedOperations')
assert len(ops0)==2524 and len(ops1)==2525 and set(ops0)<set(ops1)
for k in p0['Characters']:
 t0=p0['Characters'][k].pop('PlayedSeconds');t1=p1['Characters'][k].pop('PlayedSeconds');assert t1>=t0
assert p0==p1
old=read(P/'retake-capture-44adccd491594e82bdec94538f320fde/target-operation-lookup.json','2e7747a5d162da1d1b12b03b69a75735337081f583fc82a62b6650a1fe961a7b')
new=read(A/'target-operation-lookup.json','dacd56559f519c3e2d380c0897bd2d67f9d0c73140f31c10236274a2f0153710')
assert old['rows']==new['rows'] and len(new['rows'])==26
common=read(A/'current-common-readonly.json','a7567e3170ab035d9f9deeb948f9802dfd451735c3375c69f0e9aa8d2767dc1d')
assert common['transaction_read_only']=='on' and common['isolation']=='repeatable read' and len(common['leases'])==50 and all(x['state']=='stopped' for x in common['leases'])
pins=read(C/'source-pins.json','0b4bedc02a07dee545707b1aca83944f0dfe3204c3c4750836c5dfc19ceae925');assert len(pins)==589 and all(sha(R/k)==v for k,v in pins.items())
result={'status':'ACTUAL_SAVED_USE_REPLAY_ACK1_NO_ITEM_EFFECT_PROTECTED50_EXACT','native_summary':ref(CASE/'summary.json'),'native_before':ref(CASE/'before-replay.json'),'native_terminal':ref(CASE/'replay-terminal.json'),'native_after':ref(CASE/'after-replay.json'),'before_decoded':ref(B/'decoded-current-baseline.json'),'after_capture':ref(A/'capture-proof.json'),'after_decoded':ref(A/'decoded-current-baseline.json'),'after_common':ref(A/'current-common-readonly.json'),'original26_receipts_after':ref(A/'target-operation-lookup.json'),'assessor':ref(Path(__file__)),'operation':OP,'gone_item_UID':UID,'fresh_owner_ACK1_after_dispatch_seconds':ack_seconds,'all2076_items13_origin_bits_weight_exact_no_second_consumption':True,'full50_identity_body_each_wallet_health_ammo_skills_xp_exact':True,'unstarted49_entire_payload_exact':True,'actor28_only_ordinary_pose_natural_vitals_Played':True,'all26_original_primary_receipt_rows_unchanged':True,'processed_operations2524_subset2525_whole_other_progress_only_Played':True,'native0_leaseACKtrue_and50_RO_latest_leases_stopped':True,'source589_exact':True,'not_GUI_visual_capacity600_1320_8h_or_owner_acceptance_PASS':True}
out=A/'replay62-protected-audit.json';fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(result,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'status':result['status'],'sha256':sha(out),'ack_seconds':ack_seconds}))
