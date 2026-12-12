#!/usr/bin/env python3
"""Pure frozen linked S3 calendar cases; no SQL/process/network/native execution."""
import argparse, copy, hashlib, importlib.util, json, math, uuid
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame'); HERE=Path(__file__).resolve().parent
checks=[]
def check(value,code):
    if not value: raise ValueError(code)
    checks.append(code)
def read(path): return json.loads(Path(path).read_text())
def sha(path): return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def module(name,path):
    spec=importlib.util.spec_from_file_location(name,path); value=importlib.util.module_from_spec(spec); spec.loader.exec_module(value); return value
def main():
    parser=argparse.ArgumentParser(description=__doc__); parser.add_argument('--ledger-world',type=Path); parser.add_argument('--ledger-common',type=Path); parser.add_argument('--out',type=Path,required=True); args=parser.parse_args()
    m=read(HERE/'manifest.json')
    check(sha(__file__)==m['verifier_sha256'],'VERIFIER_SHA')
    for path,h in m['source_pins'].items(): check(sha(ROOT/path)==h,'SOURCE_PIN_'+path)
    for row in m['inputs'].values(): check(sha(ROOT/row['path'])==row['sha256'],'INPUT_SHA_'+row['path'])
    load=lambda name:read(ROOT/m['inputs'][name]['path'])
    cal=module('linked_calendar',ROOT/'tools/s3/calendar-route.py'); native=module('linked_native',ROOT/'tools/s3/gameplay-probe.py')
    seed=load('seed'); calendar=seed['result']['calendar']; initial=load('initial'); after=load('after'); server=seed['server_id']
    doc=lambda world,name:cal.CalendarRun.document(world,name)
    final={'result':{'documents':after['documents']}}; initial_docs={d['name']:d['typed_state'] for d in initial['result']['documents']}
    check(calendar['clock_override']is False and calendar['deadline_unix_seconds']==calendar['captured_real_unix_seconds']+180,'FIXED_REAL_GAME_CALENDAR')
    check(len(after['characters'])==50 and len(after['documents'])==7,'CAPTURE_50_7')
    check({d['name'] for d in after['documents']}=={'economy','auction','society','storage','progress','administration','spawn'},'NAMED_DOCUMENTS')
    check(all(c['readonly_inspection'] is True and c['foreign_namespace_character_missing'] is True and c['format']==6 for c in after['characters']),'READONLY_FORMAT_FOREIGN_50')
    check(all(d['persisted'] is True and d['foreign_namespace_document_missing'] is True and d['FormatVersion']==1 for d in after['documents']),'PERSISTED_FORMAT_FOREIGN_DOC7')
    rows={d['ordinal']:d for d in seed['result']['declarations']}; chars={c['account_id']:c for c in after['characters']}
    check(len(rows)==len(chars)==50 and {d['account_id']for d in rows.values()}==set(chars),'CHARACTER_IDENTITY_SET')
    storage=doc(final,'storage'); auction=doc(final,'auction'); progress=doc(final,'progress'); society=doc(final,'society')
    context=object.__new__(cal.CalendarRun); context.calendar=calendar; context.d=calendar['deadline_unix_seconds']; context.summary={'checks':{}}
    context.check_rent_storage(final,expired=False,empty=True); checks.extend('REUSED_'+k for k in context.summary['checks'])
    for ordinal,paid in ((4,1794134840),(6,1794134843)):
        cupboard=next(c for c in calendar['cupboards']if c['owner_ordinal']==ordinal); room=next(b for b in storage['Bunkers']if b['Id']==cupboard['room'])
        rent_op=next(c['operation']for c in m['contracts']if 'renew'+str(ordinal)+':rent' in c['labels'])
        audits=[a for a in storage['Audit']if a['ObjectId']==room['Id'] and a['Reason']=='RenewRent' and a['OperationId']==rent_op]
        check(len(audits)==1 and room['PaidUntilUnixSeconds']==paid==audits[0]['UnixSeconds']+604800,'RENT_AUDIT_PERIOD_'+str(ordinal))
        check(audits[0]['Amount']==(4000 if ordinal==4 else 1000),'RENT_AUDIT_AMOUNT_'+str(ordinal))
    check(next(g for g in society['Groups']if g['Id']==calendar['faction'])['TreasuryBalance']==0,'TREASURY_ZERO')
    templates='Rifle Magazine Ammo Torso Pants Boots Backpack Knife Food Water Bandage Medkit Detector Battery ArtifactCase Artifact Cloth RepairKit Metal Saline Sedative Splint Painkiller Antiseptic Enterosorbent Antibiotic Radio ArmorVest Helmet M700 M700FixedMagazine Ammo308'.split()
    slots='Storage Weapon Torso Pants Boots Backpack Sheath CaseMount Attachment Hands Armor Headgear Chamber'.split()
    def normalized(i):
        return dict(uid=i['Id'],template=templates[i['Template']-1],quantity=i['Quantity'],slot=slots[i['Slot']],parent_uid=i['ParentId'],water_ml=i['WaterMl'],h=i['H'],m=i['M'],bolt=i['BoltState'],chamber=i['ChamberState'],charge_seconds=i['ChargeSeconds'],contaminated=i['Contaminated'],origin=i['Origin'])
    def custody(characters,world):
        result=[(i['uid'],i,'actor')for c in characters for i in c['items']]
        result += [(i['Id'],normalized(i),'storage')for c in world['storage']['Containers']for i in c['Items']]
        result += [(i['Id'],normalized(i),'auction')for lot in world['auction']['Lots']if lot['Item']is not None for i in lot['Item']['Items']]
        return result
    before_custody=custody([d['snapshot']for d in rows.values()],initial_docs)
    current_custody=custody([c['snapshot']for c in chars.values()],{'storage':storage,'auction':auction})
    check(len(before_custody)==len({u for u,_,_ in before_custody})==900,'INITIAL_STRUCTURED_900_UNIQUE')
    check(len(current_custody)==len({u for u,_,_ in current_custody})==900,'FINAL_ALL50_STRUCTURED_900_UNIQUE')
    check({u for u,_,_ in before_custody}=={u for u,_,_ in current_custody},'SAME_INITIAL_900_UID_SET')
    original_items={u:i for u,i,_ in before_custody}; extras={1:calendar['unsold_item'],3:calendar['active_item']}
    extras.update({c['owner_ordinal']:c['item'] for c in calendar['cupboards']})
    normal_deltas={}; stow=next(i['uid']for i in rows[5]['snapshot']['items']if i['template']=='Rifle' and i['slot']=='Hands')
    for ordinal,d in rows.items():
        old=d['snapshot']; saved=chars[d['account_id']]; new=saved['snapshot']
        if ordinal>=8:
            check(new==old and saved['state_sha256']==d['seeded_sha256'],'UNTOUCHED_EXACT_'+str(ordinal)); continue
        old_items={i['uid']:i for i in old['items']}; new_items={i['uid']:i for i in new['items']}
        check(set(new_items)==set(old_items)|({extras[ordinal]}if ordinal in extras else set()),'OWNER_UID_SET_'+str(ordinal))
        for uid,item in old_items.items():
            expected=copy.deepcopy(item)
            if ordinal==5 and uid==stow: expected['slot']='Weapon'
            check(new_items[uid]==expected,'BASE_ITEM_EXACT_'+str(ordinal)+'_'+uid)
        if ordinal in extras: check(new_items[extras[ordinal]]==original_items[extras[ordinal]],'RETURNED_TREE_FULLFIELDS_'+str(ordinal))
        allowed={'position','money','hunger','thirst','fatigue','weight_grams','items'}
        check(all(new[k]==old[k]for k in old if k not in allowed),'BODY_PUBLIC_HEALTH_BLOOD_XP_SKILLS_EXACT_'+str(ordinal))
        check(new['weight_grams']==old['weight_grams']+({1:1200,3:600,4:600,6:600}.get(ordinal,0)),'WEIGHT_EXACT_'+str(ordinal))
        check(all(math.isfinite(v)for v in new['position'].values()),'FINITE_POSE_'+str(ordinal))
        check(0<=new['hunger']<=old['hunger'] and 0<=new['thirst']<=old['thirst'] and old['fatigue']<=new['fatigue']<=100,'NORMAL_PHYSIOLOGY_DIRECTION_'+str(ordinal))
        normal_deltas[str(ordinal)]={k:{'before':old[k],'after':new[k]}for k in ('position','hunger','thirst','fatigue')if old[k]!=new[k]}
    check(load('macro2')['values']['room_prime']=={'ugui_item_ack':True,'direct_item_rpc_used':False,'aged_before_D':True},'ACTOR5_STOW_SOURCE_UGUI')
    p0=initial_docs['progress']
    check(all(progress[k]==p0[k]for k in progress if k not in {'Characters','ProcessedOperations'}),'PROGRESS_REMAINDER_EXACT')
    played={}
    for account,old in p0['Characters'].items():
        new=progress['Characters'][account]; check(all(new[k]==old[k]for k in old if k!='PlayedSeconds'),'PROGRESS_FIELDS_EXACT_'+account)
        check(new['PlayedSeconds']>=old['PlayedSeconds'],'PLAYED_MONOTONIC_'+account)
        if new['PlayedSeconds']!=old['PlayedSeconds']: played[account]=new['PlayedSeconds']-old['PlayedSeconds']
    check(set(p0['ProcessedOperations'])<=set(progress['ProcessedOperations']) and len(progress['ProcessedOperations'])==len(set(progress['ProcessedOperations'])),'PROCESSED_PROGRESS_SET_MONOTONIC_UNIQUE')
    r1=load('macro1'); r2=load('macro2'); part=load('partial'); r9=load('R9')
    check(r1['failure']=='CHILD_COLLECT_0_FAILED' and r2['failure']=='ROOM_RENDERER_NOT_FOCUSED' and part['failure']=='CHILD_WITHDRAW_0_FAILED','AUTHENTIC_FAILURE_BOUNDARIES')
    check(not r1['programmatic_sequence_complete'] and not r2['programmatic_sequence_complete'] and not part['remaining_business_complete'],'NO_FABRICATED_CONTINUOUS_SUCCESS')
    check(part['original900macro_failed']is True and part['independent_window_seconds']==600,'INDEPENDENT_WINDOW_SCOPE')
    for key in ('OFFLINE_PRIMARY_SETTLED','STARTUP_UNSOLD_CATCHUP','SETTLEMENT_NOT_REPEATED','ROOM_VISIT_DURABLY_CLOSED','ROOM_SAFE_POSITION_DURABLE_READBACK','STOP_ACK_BEFORE_UNSOLD_DEADLINE'):
        check(r1['checks'].get(key)is True,'R1_PREFIX_'+key)
    check(r9['delivery_stamps']==[0,0,1793528428,1793528428] and r9['same_first_repaint_frame']==24 and r9['focused']is True and r9['actual_screen_readback']is True and r9['all_three_native_clean']is True,'R9_LINKED_METADATA')
    check(next(l for l in auction['Lots']if l['Id']==calendar['warning_lot'])['OfflineWarningDeliveredUnixSeconds']==1793528428,'DURABLE_R9_STAMP')
    contracts={}; replay_observed=[]; all_samples={}
    for case in m['native_cases']:
        route=load(case['route']); summary=load(case['summary']); directory=(ROOT/m['inputs'][case['summary']]['path']).parent
        check(summary['route_complete']is True and summary['failure']is None and summary['client']['lease_cleanup_confirmed']is True and summary['client']['native_exit_code']==0 and not summary.get('cleanup_incomplete'),'NATIVE_CLEAN_'+case['label'])
        results={'initial':read(directory/'step-0000.json')}; sequence={s['id']:s for s in summary['steps']}; all_samples[case['label']]={}
        for raw in route['steps']:
            step=native.resolve(raw,results); sample=read(directory/sequence[raw['id']]['evidence']); results[raw['id']]=sample; all_samples[case['label']][raw['id']]=sample
            if step['kind']!='request' or step['action']=='view': continue
            reply=sample['response']; check(reply['operation']==step['operation'],'REQUEST_OPERATION_'+case['label']+'_'+step['id'])
            error=reply.get('error',''); negative=step.get('allow_error')is True
            if negative: check(bool(error) and sample['status']=='response_error','NEGATIVE_REPLY_'+case['label']+'_'+step['id'])
            else: check(not error and sample['status']=='response_received','POSITIVE_REPLY_'+case['label']+'_'+step['id'])
            if step['action']in {'service-quote','bank-quote'} and not negative: continue
            wire={'server':server,'operation':step['operation'],'action':step['action'],'args':step['args']}
            intent=hashlib.sha256(json.dumps(wire,ensure_ascii=False,separators=(',',':')).encode()).hexdigest(); op=step['operation']
            contract={'operation':op,'actor':rows[case['ordinal']]['account_id'],'positive':not negative,'intent':intent,'action':step['action'],'command':step['args'].get('command'),'labels':[case['label']+':'+step['id']]}
            if op in contracts:
                check(all(contracts[op][k]==contract[k]for k in contract if k!='labels'),'SAME_REPLAY_REQUEST_'+op); contracts[op]['labels']+=contract['labels']
            else: contracts[op]=contract
            if reply.get('replayed')is True: replay_observed.append(op)
            check(op not in progress['ProcessedOperations'],'NONPROGRESS_OPERATION_NOT_IN_PROGRESS_CACHE_'+op)
            audits=[a for a in storage['Audit']if a['OperationId']==op]
            if negative: check(not audits,'NEGATIVE_NO_STORAGE_AUDIT_'+op)
            elif step['action']=='storage': check(len(audits)==1 and audits[0]['Reason']==step['args']['command'],'STORAGE_AUDIT_ONCE_'+op)
    funding=all_samples['funding']; totals=[funding['fund-'+str(i)+'-quote']['response']['detail']['transfer']['Total']for i in (4,6)]
    check(all(isinstance(x,int)for x in totals),'ACTUAL_QUOTE_TOTAL_INTEGER')
    expected_wallet={o:d['snapshot']['money']for o,d in rows.items()}; expected_wallet.update({0:expected_wallet[0]-sum(totals),1:expected_wallet[1]+142,2:expected_wallet[2]+100,4:0,6:0})
    for o,d in rows.items(): check(chars[d['account_id']]['snapshot']['money']==expected_wallet[o],'FINAL_WALLET_'+str(o))
    check(sum(expected_wallet.values())==after['summary']['money_total']==914929,'EXACT_ALL50_MONEY_TOTAL')
    for label in ('collect3','collect1'):
        samples=all_samples[label]; check(samples['collect-replay']['response']['replayed']is True and 'версия лота изменилась' in samples['collect-new-operation']['response']['error'].casefold(),'COLLECT_REPLAY_NEWOP_DENIAL_'+label)
    for label in ('withdraw4','withdraw6'):
        check('только для изъятия' in all_samples[label]['expired-deposit']['response']['error'].casefold(),'EXPIRED_DEPOSIT_EXACT_REASON_'+label)
        check(all_samples[label]['entry-permission']['response']['storageAvailability']['bunkers'][0]['actions']['enter']['can']is True,'FRESH_ENTER_PERMISSION_'+label)
    for key in ('active_lot','unsold_lot'): check(next(l for l in auction['Lots']if l['Id']==calendar[key])['Status']==3 and next(l for l in auction['Lots']if l['Id']==calendar[key])['Item']is None,'ISSUED_NO_TREE_'+key)
    ledger_checked=False
    if args.ledger_world or args.ledger_common:
        check(bool(args.ledger_world and args.ledger_common),'BOTH_LEDGER_CAPTURES_REQUIRED')
        for which,path in (('world',args.ledger_world),('common',args.ledger_common)):
            report=read(path); check(report['startup_readonly']=='on' and report['transaction_readonly']=='on' and report['server_id']==server and report['run_id']==seed['run_id'],'LEDGER_READONLY_IDENTITY_'+which)
            check(report['database']==f"s3qa_{seed['run_id']}_{which}" and report['tables']==after['tables'][which] and set(report['table_names'])==set(after['tables'][which]),'FROZEN_ALL_TABLE_METADATA_'+which)
            if which=='world':
                check(report['receipt_count']==after['receipt_count'],'FROZEN_RECEIPT_COUNT')
                data={r['operation']:r for r in report['operations']}; check(set(data)==set(contracts),'LEDGER_EXACT_OPERATION_SET')
                for op,c in contracts.items():
                    row=data[op]; check(row['count']==(1 if c['positive']else 0),'OPERATION_PK_COUNT_'+op)
                    if c['positive']: check(row['actor']==c['actor'] and row['kind']=='S3_INTENT_1' and row['intent']==c['intent'] and row['fingerprint_bytes']==32 and row['receipt_bytes']>0 and len(row['receipt_sha256'])==64 and row['result_bytes']>0 and row['committed_unix']>0,'S3_RESULT_RECEIPT_METADATA_'+op)
        ledger_checked=True
    check(list(contracts.values())==m['contracts'],'SOURCE_BOUND_REQUEST_RECONSTRUCTION')
    check(args.out.resolve().parent==HERE.resolve(),'OWNED_NEW_OUTPUT')
    args.out.mkdir(parents=False,exist_ok=False)
    result={'status':'SCOPED_LINKED_TYPED_AND_LEDGER_PASS'if ledger_checked else'SCOPED_LINKED_TYPED_PASS_LEDGER_PENDING','checks':len(checks),'ledger_checked':ledger_checked,'ledger_inputs':{k:{'path':str(v),'sha256':sha(v)}for k,v in [('world',args.ledger_world),('common',args.ledger_common)]}if ledger_checked else None,'all50_characters':True,'untouched42_exact':True,'custody900_unique_same_initial_set':True,'money_total':914929,'normal_pose_physiology_changes':normal_deltas,'played_seconds_deltas':played,'actor5_only_item_exception':{'uid':stow,'slot':'Hands→Weapon','source':'actual UGUI prime ACK'},'native_collect_replay_operations':replay_observed,'withdraw_explicit_replay_verified':False,'request_source_reconstruction_raw_outbound_retained':False,'original900_macro_pass':False,'original600_complete':False,'full_t3_complete':False,'not_verified':['withdraw explicit native replay','full WorldTransaction receipt decoding/fingerprint rehash','uninterrupted900/600 PASS','new r2 outage/room focus proof','Linux13/Windows/load/soak']}
    (args.out/'summary.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n'); (args.out/'checks.json').write_text(json.dumps(checks,ensure_ascii=False,indent=2)+'\n')
    print(result['status']+'; '+str(args.out/'summary.json'))
if __name__=='__main__':
    try: main()
    except Exception as error: raise SystemExit(str(error)if isinstance(error,ValueError)else type(error).__name__)
