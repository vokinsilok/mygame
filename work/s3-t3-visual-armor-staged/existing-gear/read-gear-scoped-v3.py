#!/usr/bin/env python3
"""Root-only durable proof for one sealed framing-failed gear case; original macro stays FAILED."""
import argparse
import copy
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import signal
import stat
import struct
import subprocess
import sys
import uuid

ROOT=Path('/Users/vokinsilok/DevGame'); HERE=Path(__file__).absolute().parent
RUN='a41a03de27c14e63abf94e4d750808a8'; SERVER='157bec0d-ed45-49be-9d32-196f3fa8b555'
BUYER='3c6f5b56-9802-4052-8dec-a933ac0b2b26'; OBSERVER='64f6c1ec-c78e-4f69-9652-bf28b5dda394'
PRIVATE=ROOT/'work/s3-t3-stand/stands/t3-r1/private'; ZERO=str(uuid.UUID(int=0)); OUT=None; SEEN={}
sys.dont_write_bytecode=True

class Refusal(ValueError):pass

def need(ok,code):
    if not ok: raise Refusal(code)

def digest(p):
    p=Path(p);need(p.is_absolute() and not any(q.is_symlink() for q in (p,*p.parents)),'ABSOLUTE_NON_SYMLINK')
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def read(ref):
    p=Path(ref['path']);need(re.fullmatch('[0-9a-f]{64}',ref['sha256']) and p.stat().st_size<=16*1024*1024 and digest(p)==ref['sha256'],'EXPLICIT_INPUT_SHA')
    SEEN[str(p)]=ref['sha256'];return json.loads(p.read_bytes())

def save(name,value):
    raw=json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2).encode();need(len(raw)<=131072,'OUTPUT128K')
    fd=os.open(OUT/name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())

def guid(s):
    need(type(s) is str and str(uuid.UUID(s))==s and s!=ZERO,'CANONICAL_NONZERO_UUID');return s

def derived(op,role):
    return str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+op+':'+role).encode()).digest()[:16]))

class Wire:
    def __init__(self,raw):self.raw,self.pos=raw,0
    def take(self,n):
        need(0<=n<=len(self.raw)-self.pos,'RECEIPT_BOUNDS');v=self.raw[self.pos:self.pos+n];self.pos+=n;return v
    def number(self,fmt):return struct.unpack(fmt,self.take(struct.calcsize(fmt)))[0]
    def text(self):
        length=0
        for shift in range(0,35,7):
            n=self.number('<B');length|=(n&127)<<shift
            if n<128:return self.take(length).decode('utf-8')
        raise Refusal('BINARY_STRING_LENGTH')
    def versions(self,minimum):
        n=self.number('<i');need(minimum<=n<=128,'PRODUCTION_VERSION_COUNT');pairs=[(str(uuid.UUID(bytes_le=self.take(16))),self.number('<q')) for _ in range(n)]
        need(len(dict(pairs))==n and all(k!=ZERO and v>0 for k,v in pairs),'COMMITTED_VERSIONS');return dict(pairs)

def snapshot(ref,actor):
    d=read(ref);r=d['result'];s=r['snapshot']
    need(d['purpose']=='devgame-s3-qa-v1' and d['run_id']==RUN and d['server_id']==SERVER and r['readonly_inspection'] is True and s['character_id']==actor,'TYPED_NAMESPACE_OWNER');return r

def progress(ref):
    d=read(ref);need(d['run_id']==RUN and d['server_id']==SERVER and d['result']['readonly_inspection'] is True,'PROGRESS_NAMESPACE')
    rows=[r for r in d['result']['documents'] if r['name']=='progress'];need(len(rows)==1 and rows[0]['persisted'] is True and rows[0]['typed_state']['ServerId']==SERVER,'SAVED_PROGRESS');return rows[0]

def normalized_progress(state):
    result=copy.deepcopy(state)
    for key in ('ProcessedEvents','ProcessedOperations'):
        ids=[guid(i) for i in result[key]];need(len(ids)==len(set(ids)),'UNIQUE_PROGRESS_HASHSET');result[key]=sorted(ids)
    return result


def main():
    global OUT
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-owned-readonly',action='store_true')
    for name in ('inputs','inputs-sha256','manifest-sha256','output'):p.add_argument('--'+name,required=True)
    a=p.parse_args();need(a.execute_owned_readonly,'ROOT_READONLY_FLAG')
    m=read({'path':str(HERE/'reader-manifest-scoped-v3.json'),'sha256':a.manifest_sha256});need(digest(__file__)==m['reader_sha256'],'REVIEWED_READER')
    need(m.get('runner_source_pins_bound') is True and all(type(m['source_sha256'].get(n)) is str and re.fullmatch('[0-9a-f]{64}',m['source_sha256'][n]) for n in m['required_runner_source_paths']),'REVIEWED_EXISTING_GEAR_SOURCE_PINS_PENDING')
    b=read({'path':a.inputs,'sha256':a.inputs_sha256});need(b.get('execution_ready') is True and b['run_id']==RUN and b['server_id']==SERVER,'REVIEWED_INPUTS_PENDING')
    signal.signal(signal.SIGALRM,lambda *_:(_ for _ in ()).throw(TimeoutError('READONLY60')));signal.alarm(60)
    need(all(digest(ROOT/n)==h for n,h in m['source_sha256'].items()),'SOURCE_PINS')
    need(b['source_manifest']==m['canonical_source_ref'],'EXACT_COMPILED_SOURCE_BINDING');sources=read(b['source_manifest']);need(len(sources)==459 and all(digest(ROOT/n)==h for n,h in sources.items()),'FULL_SOURCE459')
    runtime=read(b['runtime']);info=Path(b['runtime']['path']).stat()
    need(Path(b['runtime']['path']).parent==PRIVATE.parent and stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1,'OWN_PRIVATE_RUNTIME_FILE')
    need(runtime['run']=='t3-r1' and runtime['run_id']==RUN and runtime['server_id']==SERVER and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204 and not any(k.startswith('qa_') and v for k,v in runtime.items()),'DEFAULT_OWN_RUNTIME')
    summary=read(b['native_summary']);phase=read(b['gear_progress']);index=read(b['native_index'])
    case=Path(b['native_summary']['path']).parent;bound=read(b['case_binding'])
    sealed=m['sealed_framing_case'];need(case==HERE/'runs/gear-two-c4f3b9d84f304c2abbc0ea5773a85692' and b['native_summary']['sha256']=='128db9e6d654922ad6b713a7dd344044e29fb2bbcb9e0bd83ed7729bd19ca160' and all(b[k]==sealed[k] for k in ('native_summary','gear_progress','native_index','case_binding')) and len(index)==108 and not (case/'gear-evidence.json').exists() and not (case/'gear-evidence.json').is_symlink(),'EXACT_SEALED_FAILED_FRAMING_CASE_NO_SYNTHETIC_SUCCESS')
    need(case.parent==HERE/'runs' and re.fullmatch('gear-two-[0-9a-f]{32}',case.name) and all(Path(b[k]['path']).parent==case for k in ('gear_progress','native_index','case_binding')) and bound['runtime_sha256']==b['runtime']['sha256'] and bound['source_manifest_sha256']==b['source_manifest']['sha256'] and bound['driver_sha256']==m['source_sha256']['work/s3-t3-visual-armor-staged/existing-gear/gear-two-warm-v2.py'],'ACTUAL_CASE_SOURCE_RUNTIME_LINK')
    need(summary['status']=='FAILED' and summary['failure']=='ACTUAL_FRAME_GEOMETRY_PENDING_FAIL' and summary['proof']==[] and summary['all_art_or_T3_PASS'] is False and not summary['cleanup_errors'] and summary['elapsed_seconds']<=600,'EXACT_ORIGINAL_FRAMING_FAIL_RETAINED_CLEAN_NATIVE_EXIT')
    need(summary['new_shots']==summary['medical_actions']==summary['new_corpses']==0,'NO_FIRE_MEDICAL_CORPSE')
    need({r['ordinal'] for r in summary['actors']}=={47,48} and all(r['native']['native_exit_code']==0 and r['native']['lease_cleanup_confirmed'] is True for r in summary['actors']),'BOTH_OWN_LEASES_CLOSED')
    need(phase['status']=='IN_PROGRESS' and phase['failure']==summary['failure'] and phase['uncertain_stage'] is None and phase['restoration_pending'] is False and phase['pending_views']==sealed['pending_views'],'ONLY_FINAL_FRAMING_GUARD_FAILURE_NO_UNCERTAIN_MUTATION')
    before={i:snapshot(b['before'][str(i)],c) for i,c in ((47,BUYER),(48,OBSERVER))};after={i:snapshot(b['after'][str(i)],c) for i,c in ((47,BUYER),(48,OBSERVER))}
    gear=m['owned_gear_UIDs'];prior=read(b['prior_durable_proof']);need(b['prior_durable_proof']==m['prior_durable_proof'] and prior['full_progress_normalized_exact'] is True and prior['spent']==280 and prior['new_UIDs']==gear and len(prior['receipts'])==8,'PRIOR_DURABLE_OWNERSHIP')
    need(phase['existing_UIDs']==gear and phase['spent']==phase['new_purchases']==summary['new_purchases']==0,'NO_ITEM_ACQUISITION')
    equip=[r for r in phase['proof'] if 'actual_owner_ACK_operation' in r];need([(r['catalog'],r['target'],r['ui_action']) for r in equip]==[('ArmorVest',1,'Equip'),('Helmet',1,'Equip'),('Helmet',0,'Unequip'),('ArmorVest',0,'Unequip')],'FOUR_UI_OPERATIONS')
    transitions=[];flags=[r for r in phase['proof'] if 'flags' in r]
    for r in flags:
        if not transitions or transitions[-1]!=r['flags']:transitions.append(r['flags'])
    need(transitions==[28,29,31,29,28] and len({r['owner_client_id'] for r in flags})==len({r['observer_client_id'] for r in flags})==1 and flags[0]['owner_client_id']!=flags[0]['observer_client_id'],'SAME_TWO_CLIENT_FLAGS')
    verified_native=[]
    def selected(ordinal,label,kind,status):
        rows=[r for r in index if r['ordinal']==ordinal and r['label']==label and r['kind']==kind and r['status']==status];need(len(rows)==1,'ONE_ACTUAL_SELECTED_STEP');entry=rows[0]
        need(Path(entry['evidence']).parent==Path(sealed['native_directories'][str(ordinal)]),'ACTUAL_SEALED_OWN_NATIVE_DIRECTORY')
        ref={'path':entry['evidence'],'sha256':b['step_files'][entry['evidence']]};sample=read(ref);verified_native.append(ref)
        need(sample['purpose']=='devgame-s3-qa-v1' and sample['run_id']==RUN and sample['server_id']==SERVER and sample['protocol']==204 and sample['sequence']==entry['sequence'] and sample['status']==status and sample['complete'] is True and sample['ready'] is True and not sample['failure'] and sample['owner_public_id']==before[ordinal]['snapshot']['public_id'],'ACTUAL_FRESH_OWN_SELECTED_STEP');return sample
    need([[f['actor'],f['label'],f['expected_flags']] for f in phase['frames']]==sealed['frames'] and len({f['file'] for f in phase['frames']})==10,'TEN_ORIGINAL_CAPTURE_LABELS_NOT_RECLASSIFIED');pngbytes=0
    for frame in phase['frames']:
        sample=selected(frame['actor'],frame['label'],'capture','capture_written');c=sample['capture'];png=Path(frame['file']);size=png.stat().st_size
        need(c==frame['capture'] and png.parent==Path(sealed['native_directories'][str(frame['actor'])]) and png.name==c['file'] and png.suffix=='.png' and 0<size<=32*1024*1024 and digest(png)==c['sha256'] and c['actual_screen_readback'] is True and c['owner_ready_at_capture'] is True and c['avatar_camera_present'] is True and c['graphics_device']=='Metal' and frame['human_review_pending'] is True,'AUTHENTIC_PNG_METADATA_ONLY_NOT_ART_PASS');pngbytes+=size;SEEN[str(png)]=c['sha256']
    need(pngbytes==phase['PNG_bytes'] and pngbytes<=128*1024*1024,'UNCHANGED_PNG128M')
    for ordinal,viewlabel,healthlabel in ((47,'armor-final-view-59','armor-final-healthy'),(48,'observer-final-view-45','observer-final-healthy')):
        sample=selected(ordinal,viewlabel,'request','response_received');reply=sample['response'];items=reply['inventory']['items'];final=selected(ordinal,healthlabel,'snapshot','snapshot_ready')
        need(reply['self']['publicId']==before[ordinal]['snapshot']['public_id'] and not reply['error'] and reply['self']['money']==final['money']==after[ordinal]['snapshot']['money'] and len(items)==len({r['id'] for r in items})==(20 if ordinal==47 else 17) and {r['id'] for r in items}=={r['uid'] for r in after[ordinal]['snapshot']['items']} and final['life']==0 and final['blood']==5000,'ACTUAL_FINAL_VIEWS_HEALTH_UIDS_WALLETS')
        if ordinal==47:need(all(len([r for r in items if r['id']==uid and r['slot']==0 and r['quantity']==1])==1 for uid in gear.values()) and final['clothing_projection']['owner_equipment_flags']==28,'BOTH_OWNED_GEARS_RESTORED_STORAGE_FLAGS28')
    ops={};steps=[]
    for row in equip:
        op=guid(row['actual_owner_ACK_operation']);need(op not in ops and row['UID']==gear[row['catalog']],'EXACT_EXISTING_UID_OPERATION');ops[op]=row;matches=[]
        for entry in index:
            if entry['ordinal']==47 and entry['kind']=='ui-button' and entry['status']=='ui_action_confirmed':
                ref={'path':entry['evidence'],'sha256':b['step_files'][entry['evidence']]};sample=read(ref)
                if sample['response']['operation']==op:matches.append(sample);steps.append(ref)
        need(len(matches)==1 and matches[0]['owner_public_id']==before[47]['snapshot']['public_id'] and matches[0]['last_action_operation']==op and matches[0]['last_action_result']==1 and matches[0]['response']['owner_action_ack'] is True,'ACTUAL_OWNER_UI_ACK')
    need(len(ops)==4,'FOUR_DISTINCT_OWNED_OPS')
    for i,actor in ((47,BUYER),(48,OBSERVER)):
        x=before[i]['snapshot'];y=after[i]['snapshot'];anchor=snapshot(m['identity_anchors'][str(i)],actor)['snapshot']
        need(all(x[k]==anchor[k] for k in x if k not in ('position','hunger','thirst','fatigue')),'EXACT_POST_PURCHASE_IDENTITY_ANCHOR')
        need(set(x)==set(y) and {k for k in x if x[k]!=y[k]}<={'position','hunger','thirst','fatigue'},'ALL_TYPED_ITEMS_ORIGIN_XP_WALLET_EXACT')
        need(len(x['items'])==len({r['uid'] for r in x['items']})==(20 if i==47 else 17) and y['money']==(9720 if i==47 else 9985) and y['ammunition']==(60 if i==47 else 53),'EXACT_OWNED_COUNTS_WALLET_AMMO')
        need(y['health']==100 and y['blood_ml']==5000 and y['life']=='Conscious' and y['sleeping'] is False,'BOTH_HEALTHY_SAME_BODY')
    olddoc=progress(b['world_before']);newdoc=progress(b['world_after']);oldp=olddoc['typed_state'];newp=newdoc['typed_state'];expected_progress=copy.deepcopy(oldp);played={}
    for actor in (BUYER,OBSERVER):
        x=copy.deepcopy(oldp['Characters'][actor]);y=copy.deepcopy(newp['Characters'][actor]);seconds=y.pop('PlayedSeconds');played[actor]=seconds-x.pop('PlayedSeconds')
        need(0<=played[actor]<=600 and x==y,'ONLY_OWN_BOUNDED_PLAYED_SECONDS');expected_progress['Characters'][actor]=dict(x,PlayedSeconds=seconds)
    initial=normalized_progress(oldp);actual=normalized_progress(newp);need(actual['ProcessedEvents']==initial['ProcessedEvents'],'NO_NEW_PROGRESS_EVENTS')
    old_operations=set(initial['ProcessedOperations']);new_operations=set(actual['ProcessedOperations']);need(old_operations<=new_operations,'NO_PROGRESS_OPERATIONS_REMOVED')
    clockops=new_operations-old_operations;need(len(clockops)<=128 and clockops.isdisjoint(ops) and 5*len(clockops)<=sum(played.values()) and bool(clockops)==bool(sum(played.values())),'ONLY_BOUNDED_ACTUAL_CLOCK_ADDITIONS')
    expected_progress['ProcessedOperations']=list(old_operations|clockops);clock_proof=[]
    spec=importlib.util.spec_from_file_location('armor_readonly_iso',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso)
    v=iso.load('t3-r1');db='s3qa_'+RUN+'_world';need(v['run_id']==RUN and v['server']==SERVER and v['world_database']==db,'EXACT_DATABASE')
    selected=','.join("'"+op+"'::uuid" for op in ops);clock_ids=','.join("'"+op+"'::uuid" for op in clockops) or 'NULL';progress_entity=derived(SERVER,'s3-progress')
    sql=f"""BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL statement_timeout='5000ms';
SELECT json_build_object('readonly',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,
'marker',(SELECT row_to_json(q) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)q),
'rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_sha256,encode(world_receipt,'hex') world_receipt_hex FROM devgame_world.operations WHERE server_id='{SERVER}'::uuid AND operation_id IN ({selected}) ORDER BY committed_at LIMIT 5)q),
'clock_rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_sha256,encode(world_receipt,'hex') world_receipt_hex FROM devgame_world.operations WHERE server_id='{SERVER}'::uuid AND operation_id IN ({clock_ids}) ORDER BY committed_at LIMIT 129)q));
ROLLBACK;"""
    destination=Path(a.output);need(destination.parent==PRIVATE and re.fullmatch('gear-durable-[0-9a-f]{32}',destination.name) and not destination.exists() and not any(q.is_symlink() for q in (destination,*destination.parents)),'NEW_OWN_PRIVATE_OUTPUT');destination.mkdir(mode=0o700);OUT=destination
    env=iso.pg_environment(55432,db,db,v['world']);env['PGOPTIONS']='-c default_transaction_read_only=on -c statement_timeout=5000'
    result=subprocess.run([str(iso.PG_BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-Atq'],input=sql,text=True,capture_output=True,env=env,timeout=15);need(result.returncode==0 and len(result.stdout.encode())<=131072,'BOUNDED_READONLY_QUERY')
    d=json.loads(result.stdout);save('ledger.json',d);need(d['readonly']=='on' and d['isolation']=='repeatable read' and d['database']==d['role']==db,'READONLY_ROLE_ISOLATION')
    need(d['marker']==dict(purpose='devgame-s3-qa-v1',run_id=str(uuid.UUID(RUN)),server_id=SERVER,database_kind='world'),'EXACT_ISOLATION_MARKER')
    need(len(d['rows'])==4 and {r['operation_id'] for r in d['rows']}==set(ops),'FOUR_ONE_PK_ROWS');receipts=[]
    for row in d['rows']:
        op=row['operation_id'];expected=ops[op];need(row['character_id']==BUYER and before[47]['version']<row['version']<=after[47]['version'] and re.fullmatch('[0-9a-f]{64}',row['fingerprint_sha256']),'ACTUAL_OWNED_EQUIP_VERSION_HASH')
        wire=Wire(bytes.fromhex(row['world_receipt_hex']));need(wire.number('<i')==1,'WORLD_RECEIPT_FORMAT1');chars=wire.versions(1);entities=wire.versions(0);need(wire.pos==len(wire.raw) and chars.get(BUYER)==row['version'],'ACTUAL_COMMITTED_VERSIONS')
        raw=bytes.fromhex(row['result_hex']);need(len(raw)<=4096,'RESULT4K');w=Wire(raw)
        need(w.text()=='S2_INTENT_1' and w.number('<i')==18 and str(uuid.UUID(bytes_le=w.take(16)))==expected['UID'] and w.number('<Q')==expected['target'] and w.number('<i')==1,'ACTUAL_EQUIP18_UID_TARGET_CHEST1');message=w.text();need(w.pos==len(raw),'S2_RESULT_END')
        receipts.append(dict(operation=op,actor=BUYER,version=row['version'],fingerprint_sha256=row['fingerprint_sha256'],result_sha256=hashlib.sha256(raw).hexdigest(),committed_characters=chars,committed_entities=entities,message=message))
    clocks=d['clock_rows'] or [];need(len(clocks)==len(clockops) and {r['operation_id'] for r in clocks}==clockops,'EXACT_ALL_CLOCK_PK_ROWS')
    for row in clocks:
        op=row['operation_id'];actor=row['character_id'];need(actor in (BUYER,OBSERVER) and re.fullmatch('[0-9a-f]{64}',row['fingerprint_sha256']),'ONLY_OWN_CLOCK_ACTOR')
        w=Wire(bytes.fromhex(row['world_receipt_hex']));need(w.number('<i')==1,'CLOCK_WORLD_FORMAT1');chars=w.versions(1);entities=w.versions(0)
        need(w.pos==len(w.raw) and set(chars)<={BUYER,OBSERVER} and chars.get(actor)==row['version'] and olddoc['Version']<entities.get(progress_entity,0)<=newdoc['Version'],'CLOCK_OWN_COMMITTED_PROGRESS')
        need(all(before[i]['version']<version<=after[i]['version'] for c,version in chars.items() for i in ([47] if c==BUYER else [48])),'CLOCK_INSIDE_TYPED_CAPTURE_VERSIONS')
        raw=bytes.fromhex(row['result_hex']);need(len(raw)<=4096,'CLOCK_RESULT4K');r=json.loads(raw)
        need(r==dict(kind='S3_INTENT_1',intent='played-time:'+op,message='Наигранное время сохранено'),'ACTUAL_SOURCE_PLAYED_TIME_RECEIPT')
        clock_proof.append(dict(operation=op,actor=actor,fingerprint_sha256=row['fingerprint_sha256'],result_sha256=hashlib.sha256(raw).hexdigest(),committed_characters=chars,committed_entities=entities))
    need(normalized_progress(expected_progress)==actual,'FULL_PROGRESS_MODULE_EXACT_NORMALIZED_SOURCE_DELTA')
    need(all(digest(ROOT/n)==h for n,h in sources.items()) and all(digest(ROOT/n)==h for n,h in m['source_sha256'].items()) and all(digest(Path(n))==h for n,h in SEEN.items()),'SOURCE_INPUTS_EXACT_AFTER')
    save('summary.json',dict(status='SCOPED_EXISTING_GEAR_TYPED_RECEIPTS_PASS_REVIEW_PENDING',run_id=RUN,server_id=SERVER,inputs_sha256=a.inputs_sha256,reader_sha256=digest(__file__),native_steps=steps,scoped_native_steps=verified_native,original_macro_failed_framing=True,original_failure=summary['failure'],original_macro_summary=b['native_summary'],original_phase_status=phase['status'],original_pending_views=phase['pending_views'],frame_metadata_verified=10,spent=0,new_purchases=0,existing_UIDs=gear,receipts=receipts,clock_receipts=clock_proof,played_seconds=played,full_progress_normalized_exact=True,full_Wtx_fingerprint_rehashed=False,direct_replay_tested=False,human_armor_fit_and_whole_T3_PASS=False))
    signal.alarm(0);print(json.dumps({'output':str(OUT),'summary_sha256':digest(OUT/'summary.json'),'readonly':True,'receipt_rows':4}))

if __name__=='__main__':
    try:main()
    except Exception as error:
        code=str(error) if isinstance(error,Refusal) else type(error).__name__
        if OUT is not None and OUT.is_dir() and not (OUT/'summary.json').exists():save('summary.json',{'status':'FAILED','failure':code})
        print('ARMOR_READER_REFUSED_'+code,file=sys.stderr);raise SystemExit(1)
