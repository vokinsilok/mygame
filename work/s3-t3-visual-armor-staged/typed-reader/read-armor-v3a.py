#!/usr/bin/env python3
"""Root-only bounded readonly Armor47 linkage; never drives clients or changes saves."""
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
    m=read({'path':str(HERE/'manifest-v3a.json'),'sha256':a.manifest_sha256});need(digest(__file__)==m['reader_sha256'],'REVIEWED_READER')
    need(m.get('runner_source_pins_bound') is True and all(type(m['source_sha256'].get(n)) is str and re.fullmatch('[0-9a-f]{64}',m['source_sha256'][n]) for n in m['required_runner_source_paths']),'REVIEWED_V2_RUNNER_SOURCE_PINS_PENDING')
    b=read({'path':a.inputs,'sha256':a.inputs_sha256});need(b.get('execution_ready') is True and b['run_id']==RUN and b['server_id']==SERVER,'REVIEWED_INPUTS_PENDING')
    signal.signal(signal.SIGALRM,lambda *_:(_ for _ in ()).throw(TimeoutError('READONLY60')));signal.alarm(60)
    need(all(digest(ROOT/n)==h for n,h in m['source_sha256'].items()),'SOURCE_PINS')
    need(b['source_manifest']==m['canonical_source_ref'],'EXACT_COMPILED_SOURCE_BINDING');sources=read(b['source_manifest']);need(len(sources)==459 and all(digest(ROOT/n)==h for n,h in sources.items()),'FULL_SOURCE459')
    runtime=read(b['runtime']);info=Path(b['runtime']['path']).stat()
    need(Path(b['runtime']['path']).parent==PRIVATE.parent and stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1,'OWN_PRIVATE_RUNTIME_FILE')
    need(runtime['run']=='t3-r1' and runtime['run_id']==RUN and runtime['server_id']==SERVER and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204 and not any(k.startswith('qa_') and v for k,v in runtime.items()),'DEFAULT_OWN_RUNTIME')
    summary=read(b['native_summary']);phase=read(b['armor_evidence']);index=read(b['native_index'])
    case=Path(b['native_summary']['path']).parent;bound=read(b['case_binding'])
    need(case.parent==ROOT/'work/s3-t3-visual-armor-staged/runner/runs' and re.fullmatch('armor-two-[0-9a-f]{32}',case.name) and all(Path(b[k]['path']).parent==case for k in ('armor_evidence','native_index','case_binding')) and bound['runtime_sha256']==b['runtime']['sha256'] and bound['source_manifest_sha256']==b['source_manifest']['sha256'] and bound['driver_sha256']==m['source_sha256']['work/s3-t3-visual-armor-staged/runner/armor-two-v2a.py'],'ACTUAL_CASE_SOURCE_RUNTIME_LINK')
    need(summary['status']=='NATIVE_ARMOR_TYPED_ART_REVIEW_PENDING' and summary['failure'] is None and not summary['cleanup_errors'] and summary['elapsed_seconds']<=600,'NATIVE_COMPLETE_CLEAN')
    need(summary['new_shots']==summary['medical_actions']==summary['new_corpses']==0,'NO_FIRE_MEDICAL_CORPSE')
    need({r['ordinal'] for r in summary['actors']}=={47,48} and all(r['native']['native_exit_code']==0 and r['native']['lease_cleanup_confirmed'] is True for r in summary['actors']),'BOTH_OWN_LEASES_CLOSED')
    need(phase['status']=='NATIVE_ARMOR_FRAMES_TYPED_HUMAN_REVIEW_PENDING' and not phase.get('failure') and phase['uncertain_stage'] is None and phase['restoration_pending'] is False,'COMPLETE_PHASE_ONLY')
    before={i:snapshot(b['before'][str(i)],c) for i,c in ((47,BUYER),(48,OBSERVER))};after={i:snapshot(b['after'][str(i)],c) for i,c in ((47,BUYER),(48,OBSERVER))}
    purchases=phase['purchases'];need(len(purchases)==2 and set(phase['new_UIDs'])=={'ArmorVest','Helmet'} and [(r['catalog'],r['template']) for r in purchases]==[('ArmorVest',28),('Helmet',29)],'TWO_KNOWN_PURCHASES')
    equip=[r for r in phase['proof'] if 'actual_owner_ACK_operation' in r]
    need([(r['catalog'],r['target'],r['ui_action']) for r in equip]==[('ArmorVest',1,'Equip'),('Helmet',1,'Equip'),('Helmet',0,'Unequip'),('ArmorVest',0,'Unequip')],'FOUR_UI_OPERATIONS')
    transitions=[];flagrows=[r for r in phase['proof'] if 'flags' in r]
    for r in flagrows:
        if not transitions or transitions[-1]!=r['flags']:transitions.append(r['flags'])
    need(transitions==[28,29,31,29,28] and len({r['owner_client_id'] for r in flagrows})==len({r['observer_client_id'] for r in flagrows})==1 and flagrows[0]['owner_client_id']!=flagrows[0]['observer_client_id'],'ACTUAL_FLAGS28_31_28_DISTINCT_PEER')
    ops={};tokens={};totals={};steps=[]
    for row in purchases:
        catalog=row['catalog'];total=row['quoted_Total'];need(type(total) is int and 0<total<=({'ArmorVest':250,'Helmet':100}[catalog]) and row['buy_response_observed'] is True,'PERSONAL_QUOTE_CAP')
        totals[catalog]=total;uid=guid(row['issued_UID']);need(phase['new_UIDs'][catalog]==uid==derived(guid(row['buy_operation']),'s3-npc:'+catalog+':0'),'ACTUAL_NPC_UID_SOURCE')
        for key,action in (('quote_operation','shop-quote'),('buy_operation','shop-buy')):
            op=guid(row[key]);need(op not in ops,'DISTINCT_OPERATION');ops[op]=(action,row)
            selected=[r for r in index if r['ordinal']==47 and r.get('operation')==op and r['status']=='response_received'];need(len(selected)==1,'ONE_SUCCESSFUL_REQUEST_STEP')
            ref={'path':selected[0]['evidence'],'sha256':b['step_files'][selected[0]['evidence']]};step=read(ref);reply=step['response'];need(step['owner_public_id']==before[47]['snapshot']['public_id'] and reply['operation']==op and reply['server']==SERVER and not reply.get('error'),'ACTUAL_OWNER_REPLY')
            steps.append(ref);args={'trader':None,'catalog':catalog,'quantity':1}
            if action=='shop-quote':
                q=reply['detail']['trade'];need('ActorId' not in q and reply.get('self',{}).get('publicId')==before[47]['snapshot']['public_id'] and q['TraderId']==derived(SERVER,'s3-main-trader') and q['Total']==total and q['UsesTreasury'] is False and len(q['Lines'])==1 and q['Lines'][0]['Template']==row['template'] and q['Lines'][0]['Quantity']==1 and q['Lines'][0]['CatalogId']==catalog and q['Lines'][0]['Total']==total and q['Lines'][0]['Sold'] is True,'ACTUAL_QUOTE')
                tokens[catalog]=q;need(hashlib.sha256(q['Token'].encode()).hexdigest()==row['Token_sha256'],'ACTUAL_TOKEN_HASH')
            q=tokens[catalog];args['trader']=guid(q['TraderId'])
            if action=='shop-buy':args['token']=q['Token']
            request={'server':SERVER,'operation':op,'action':action,'args':args};row[action+'_source_intent_sha256']=hashlib.sha256(json.dumps(request,ensure_ascii=False,separators=(',',':')).encode()).hexdigest()
    for row in equip:
        op=guid(row['actual_owner_ACK_operation']);need(op not in ops and row['UID']==phase['new_UIDs'][row['catalog']],'EXACT_UI_UID_OPERATION');ops[op]=('equip',row)
        matches=[]
        for entry in index:
            if entry['ordinal']==47 and entry['kind']=='ui-button' and entry['status']=='ui_action_confirmed':
                ref={'path':entry['evidence'],'sha256':b['step_files'][entry['evidence']]};s=read(ref)
                if s['response']['operation']==op:matches.append(s);steps.append(ref)
        need(len(matches)==1 and matches[0]['owner_public_id']==before[47]['snapshot']['public_id'] and matches[0]['last_action_operation']==op and matches[0]['last_action_result']==1 and matches[0]['response']['owner_action_ack'] is True,'ACTUAL_OWNER_UI_ACK_STEP')
    need(len(ops)==8 and phase['spent']==sum(totals.values())<=350,'EXACT_EIGHT_OPS_TOTAL')
    for i in (47,48):
        x=before[i]['snapshot'];y=after[i]['snapshot'];old={r['uid']:r for r in x['items']};new={r['uid']:r for r in y['items']}
        need(set(x)==set(y) and {k for k in x if x[k]!=y[k]}<={'position','hunger','thirst','fatigue','items','money','weight_grams','general_xp','skills'},'ONLY_DECLARED_SNAPSHOT_CHANGES')
        need(len(old)==(18 if i==47 else 17) and len(old)==len(x['items']) and len(new)==len(y['items']) and all(new.get(k)==v for k,v in old.items()),'ALL_OLD_TYPED_FIELDS_ORIGIN_EXACT')
        need(all(x[k]==y[k] for k in ('character_id','body_id','public_id','health','blood_ml','life','sleeping','ammunition','water_ml','carry_limit_grams')) and y['health']==100 and y['blood_ml']==5000 and y['life']=='Conscious' and y['sleeping'] is False,'SAME_BODY_HEALTH_AMMO')
        need(x['money']==(10000 if i==47 else 9985) and x['ammunition']==(60 if i==47 else 53) and y['money']==x['money']-(phase['spent'] if i==47 else 0),'EXACT_PERSONAL_WALLET')
        need(y['general_xp']==x['general_xp']+(10 if i==47 else 0) and y['skills']==dict(x['skills'],Trading=x['skills']['Trading']+(10 if i==47 else 0)),'EXACT_TRADE_XP_NO_BLANKET_ALLOWANCE')
        need(set(new)-set(old)==(set(phase['new_UIDs'].values()) if i==47 else set()) and y['weight_grams']==x['weight_grams']+(7200 if i==47 else 0),'ONLY_TWO_ITEMS_7200G')
        if i==47:
            for r in purchases:
                expected=dict(uid=r['issued_UID'],template=r['catalog'],quantity=1,slot='Storage',parent_uid=ZERO,water_ml=0,h=100,m=100,bolt=0,chamber=0,charge_seconds=0,contaminated=False,origin='npc');need(new[r['issued_UID']]==expected,'EXACT_NEW_TYPED_NPC_ROOT')
    olddoc=progress(b['world_before']);newdoc=progress(b['world_after']);oldp=olddoc['typed_state'];newp=newdoc['typed_state'];expected_progress=copy.deepcopy(oldp);reputation_deltas={};played={}
    for actor in (BUYER,OBSERVER):
        x=copy.deepcopy(oldp['Characters'][actor]);y=copy.deepcopy(newp['Characters'][actor]);new_seconds=y.pop('PlayedSeconds');played[actor]=new_seconds-x.pop('PlayedSeconds');need(0<=played[actor]<=600,'BOUNDED_PLAYED_SECONDS')
        if actor==BUYER:
            reps=x['Reputation'];matches=[r for r in reps if r['NpcId']=='zastava-trader' and r['GroupId']==ZERO]
            if not matches:reps.append(dict(NpcId='zastava-trader',GroupId=ZERO,Value=0,TradeRemainder=0,DamageMilliHpRemainder=0));matches=[reps[-1]]
            need(len(matches)==1,'ONE_TRADER_REPUTATION');rep=matches[0]
            for purchase in purchases:
                value=rep['Value'];turnover=rep['TradeRemainder']+purchase['quoted_Total'];rep['TradeRemainder']=turnover%1000;rep['Value']=max(-1000,min(1000,value+turnover//1000));reputation_deltas[purchase['buy_operation']]=rep['Value']-value
        need(x==y,'EXACT_SOURCE_REPUTATION_AND_OTHER_PROGRESS');expected_progress['Characters'][actor]=dict(x,PlayedSeconds=new_seconds)
    buyops={r['buy_operation'] for r in purchases};newreps=[r for r in newp['ReputationEvents'] if r not in oldp['ReputationEvents']]
    need(all(r in newp['ReputationEvents'] for r in oldp['ReputationEvents']) and {r['EventId'] for r in newreps}==buyops and len(newreps)==2 and buyops<=set(newp['ProcessedEvents']),'ONLY_TWO_TRADE_REPUTATION_EVENTS')
    initial=normalized_progress(oldp);actual=normalized_progress(newp);trade_progress={derived(op,'progress') for op in buyops}
    need(not buyops.intersection(initial['ProcessedEvents']) and actual['ProcessedEvents']==sorted(set(initial['ProcessedEvents'])|buyops),'EXACT_TWO_PROCESSED_TRADE_EVENTS')
    old_operations=set(initial['ProcessedOperations']);new_operations=set(actual['ProcessedOperations'])
    need(old_operations<=new_operations and not trade_progress.intersection(old_operations) and trade_progress<=new_operations,'PRESERVED_OLD_EXACT_TRADE_OPERATIONS')
    clockops=new_operations-old_operations-trade_progress;need(len(clockops)<=128 and clockops.isdisjoint(ops) and 5*len(clockops)<=sum(played.values()) and bool(clockops)==bool(sum(played.values())),'BOUNDED_SOURCE_CLOCK_OPERATIONS_ONLY')
    expected_progress['ProcessedEvents']=list(set(initial['ProcessedEvents'])|buyops);expected_progress['ProcessedOperations']=list(old_operations|trade_progress|clockops);decoded_reputation={};clock_proof=[]
    spec=importlib.util.spec_from_file_location('armor_readonly_iso',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso)
    v=iso.load('t3-r1');db='s3qa_'+RUN+'_world';need(v['run_id']==RUN and v['server']==SERVER and v['world_database']==db,'EXACT_DATABASE')
    selected=','.join("'"+op+"'::uuid" for op in ops);events=','.join("'"+derived(op,'s3-event-receipt')+"'::uuid" for op in buyops)
    clock_ids=','.join("'"+op+"'::uuid" for op in clockops) or 'NULL';progress_entity=derived(SERVER,'s3-progress')
    sql=f"""BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY;
SET LOCAL statement_timeout='5000ms';
SELECT json_build_object('readonly',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,
'marker',(SELECT row_to_json(q) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)q),
'rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,committed_at,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_sha256,encode(world_receipt,'hex') world_receipt_hex FROM devgame_world.operations WHERE server_id='{SERVER}'::uuid AND operation_id IN ({selected}) ORDER BY committed_at LIMIT 9)q),
'clock_rows',(SELECT json_agg(row_to_json(q)) FROM (SELECT operation_id::text,character_id::text,version,encode(result,'hex') result_hex,encode(fingerprint,'hex') fingerprint_sha256,encode(world_receipt,'hex') world_receipt_hex FROM devgame_world.operations WHERE server_id='{SERVER}'::uuid AND operation_id IN ({clock_ids}) ORDER BY committed_at LIMIT 129)q),
'events',(SELECT json_agg(row_to_json(q)) FROM (SELECT entity_id::text,kind,version,format_version,tombstone,encode(payload,'hex') payload_hex FROM devgame_world.entities WHERE server_id='{SERVER}'::uuid AND entity_id IN ({events}) ORDER BY entity_id LIMIT 3)q));
ROLLBACK;"""
    destination=Path(a.output);need(destination.parent==PRIVATE and re.fullmatch('armor-durable-[0-9a-f]{32}',destination.name) and not destination.exists() and not any(q.is_symlink() for q in (destination,*destination.parents)),'NEW_OWN_PRIVATE_OUTPUT');destination.mkdir(mode=0o700);OUT=destination
    env=iso.pg_environment(55432,db,db,v['world']);env['PGOPTIONS']='-c default_transaction_read_only=on -c statement_timeout=5000'
    result=subprocess.run([str(iso.PG_BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-Atq'],input=sql,text=True,capture_output=True,env=env,timeout=15);need(result.returncode==0 and len(result.stdout.encode())<=131072,'BOUNDED_READONLY_QUERY')
    d=json.loads(result.stdout);save('ledger.json',d);need(d['readonly']=='on' and d['isolation']=='repeatable read' and d['database']==d['role']==db,'READONLY_ROLE_ISOLATION')
    need(d['marker']==dict(purpose='devgame-s3-qa-v1',run_id=str(uuid.UUID(RUN)),server_id=SERVER,database_kind='world'),'EXACT_ISOLATION_MARKER')
    need(len(d['rows'])==8 and {r['operation_id'] for r in d['rows']}==set(ops) and len(d['events'])==2,'EIGHT_ONE_PK_ROWS_TWO_EVENTS')
    receipts=[]
    for row in d['rows']:
        op=row['operation_id'];kind,expected=ops[op];need(row['character_id']==BUYER and before[47]['version']<row['version']<=after[47]['version'] and re.fullmatch('[0-9a-f]{64}',row['fingerprint_sha256']),'ACTUAL_OWNER_VERSION_STORED_HASH')
        wire=Wire(bytes.fromhex(row['world_receipt_hex']));need(wire.number('<i')==1,'WORLD_RECEIPT_FORMAT1');chars=wire.versions(1);entities=wire.versions(0);need(wire.pos==len(wire.raw) and chars.get(BUYER)==row['version'],'ACTUAL_PRODUCTION_COMMITTED_VERSIONS')
        raw=bytes.fromhex(row['result_hex']);need(len(raw)<=4096,'RESULT4K')
        if kind=='equip':
            s=Wire(raw);need(s.text()=='S2_INTENT_1' and s.number('<i')==18 and str(uuid.UUID(bytes_le=s.take(16)))==expected['UID'] and s.number('<Q')==expected['target'] and s.number('<i')==1,'ACTUAL_EQUIP_RECEIPT');message=s.text();need(s.pos==len(raw),'S2_RESULT_END')
        else:
            receipt=json.loads(raw);need(set(receipt)=={'kind','intent','message'} and receipt['kind']=='S3_INTENT_1' and receipt['intent']==expected[kind+'_source_intent_sha256'],'ACTUAL_S3_RESULT_SOURCE_REQUEST_HASH');message=receipt['message']
        if kind=='shop-buy':need(entities.get(derived(op,'s3-event-receipt'))==1 and olddoc['Version']<entities.get(progress_entity,0)<=newdoc['Version'],'TRADE_EVENT_ATOMIC_RECEIPT_VERSION1')
        receipts.append(dict(operation=op,kind=kind,actor=BUYER,version=row['version'],fingerprint_sha256=row['fingerprint_sha256'],result_sha256=hashlib.sha256(raw).hexdigest(),committed_characters=chars,committed_entities=entities,message=message))
    for row in d['events']:
        need(row['kind']=='s3-event-receipt' and row['version']==row['format_version']==1 and row['tombstone'] is False,'IMMUTABLE_PRODUCTION_TRADE_EVENT')
        event=json.loads(bytes.fromhex(row['payload_hex']));op=event['OperationId'];e=event['Event'];need(op in buyops and row['entity_id']==derived(op,'s3-event-receipt') and event['ServerId']==SERVER and event['ActorId']==BUYER and event['EventId']==op,'EXACT_TRADE_EVENT_OWNER')
        need(e['Id']==op and e['Actor']==BUYER and e['Kind']==6 and e['Skill']==8 and e['Quantity']==1 and e['TradeTurnover']==ops[op][1]['quoted_Total'] and e['NpcId']=='zastava-trader' and e['TargetCharacter']==ZERO and e['ReputationGroupIds']==[] and e['Successful'] is e['AwardSimpleActionXp'] is True,'NORMAL_TRADE_XP_EVENT')
        reps=[r for r in newreps if r['EventId']==op];need(len(reps)==1 and reps[0]['Actor']==BUYER and reps[0]['NpcId']==e['NpcId'] and reps[0]['TradeTurnover']==e['TradeTurnover'] and reps[0]['Unix']==e['Unix'] and reps[0]['GroupId']==reps[0]['TargetCharacter']==ZERO and reps[0]['ValueDelta']==reputation_deltas[op] and reps[0]['DamageMilliHp']==reps[0]['AttackPenalty']==0 and reps[0]['Hostile'] is reps[0]['Killed'] is False,'EXACT_ACTUAL_REPUTATION_EVENT')
        decoded_reputation[op]=dict(EventId=e['Id'],Actor=e['Actor'],TargetCharacter=e['TargetCharacter'],GroupId=ZERO,NpcId=e['NpcId'],Unix=e['Unix'],TradeTurnover=e['TradeTurnover'],DamageMilliHp=e['DamageMilliHp'],AttackPenalty=e['AttackPenalty'],ValueDelta=reputation_deltas[op],Hostile=e['Hostile'],Killed=e['Killed'])
        need(reps[0]==decoded_reputation[op],'COMPLETE_SOURCE_REPUTATION_EVENT_DTO')
    clocks=d['clock_rows'] or [];need(len(clocks)==len(clockops) and {r['operation_id'] for r in clocks}==clockops,'EXACT_ALL_CLOCK_PK_ROWS')
    for row in clocks:
        op=row['operation_id'];actor=row['character_id'];need(actor in (BUYER,OBSERVER) and re.fullmatch('[0-9a-f]{64}',row['fingerprint_sha256']),'ONLY_OWN_CLOCK_ACTOR')
        w=Wire(bytes.fromhex(row['world_receipt_hex']));need(w.number('<i')==1,'CLOCK_WORLD_FORMAT1');chars=w.versions(1);entities=w.versions(0)
        need(w.pos==len(w.raw) and set(chars)<={BUYER,OBSERVER} and chars.get(actor)==row['version'] and olddoc['Version']<entities.get(progress_entity,0)<=newdoc['Version'],'CLOCK_OWN_COMMITTED_PROGRESS')
        need(all(before[i]['version']<version<=after[i]['version'] for c,version in chars.items() for i in ([47] if c==BUYER else [48])),'CLOCK_INSIDE_TYPED_CAPTURE_VERSIONS')
        raw=bytes.fromhex(row['result_hex']);need(len(raw)<=4096,'CLOCK_RESULT4K');r=json.loads(raw)
        need(r==dict(kind='S3_INTENT_1',intent='played-time:'+op,message='Наигранное время сохранено'),'ACTUAL_SOURCE_PLAYED_TIME_RECEIPT')
        clock_proof.append(dict(operation=op,actor=actor,fingerprint_sha256=row['fingerprint_sha256'],result_sha256=hashlib.sha256(raw).hexdigest(),committed_characters=chars,committed_entities=entities))
    expected_progress['ReputationEvents'] += [decoded_reputation[r['buy_operation']] for r in purchases]
    need(normalized_progress(expected_progress)==actual,'FULL_PROGRESS_MODULE_EXACT_NORMALIZED_SOURCE_DELTA')
    need(all(digest(ROOT/n)==h for n,h in sources.items()) and all(digest(ROOT/n)==h for n,h in m['source_sha256'].items()) and all(digest(Path(n))==h for n,h in SEEN.items()),'SOURCE_INPUTS_EXACT_AFTER')
    save('summary.json',dict(status='SCOPED_ARMOR_TYPED_RECEIPTS_PASS_REVIEW_PENDING',run_id=RUN,server_id=SERVER,inputs_sha256=a.inputs_sha256,reader_sha256=digest(__file__),native_steps=steps,spent=phase['spent'],new_UIDs=phase['new_UIDs'],receipts=receipts,clock_receipts=clock_proof,played_seconds=played,full_progress_normalized_exact=True,source_reconstructed_request_not_raw_outbound=True,full_Wtx_fingerprint_rehashed=False,direct_replay_tested=False,human_armor_fit_and_whole_T3_PASS=False))
    signal.alarm(0);print(json.dumps({'output':str(OUT),'summary_sha256':digest(OUT/'summary.json'),'readonly':True,'receipt_rows':8}))

if __name__=='__main__':
    try:main()
    except Exception as error:
        code=str(error) if isinstance(error,Refusal) else type(error).__name__
        if OUT is not None and OUT.is_dir() and not (OUT/'summary.json').exists():save('summary.json',{'status':'FAILED','failure':code})
        print('ARMOR_READER_REFUSED_'+code,file=sys.stderr);raise SystemExit(1)
