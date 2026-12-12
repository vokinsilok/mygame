#!/usr/bin/env python3
"""Only existing partial smoke first seed via isolated external fixture; never create accounts/services."""
import argparse
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import signal
import stat
import subprocess
import sys
import time
import uuid
ROOT=Path('/Users/vokinsilok/DevGame');HERE=Path(__file__).absolute().parent;RUN='t3-load-meshy-smoke1';RUN_ID='af7112888c5d475180f010240963802a';SERVER='b70abf8f-b532-4226-a60b-ed3d4200edce';sys.dont_write_bytecode=True
OUT=None
DOCS={'economy','auction','society','storage','progress','administration','spawn'}

def need(ok,code):
    if not ok:raise ValueError(code)

def sha(p):
    p=Path(p);need(not any(q.is_symlink() for q in (p,*p.parents)),'NO_SYMLINK_INPUT')
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def read(ref):
    p=Path(ref['path']);need(p.is_absolute() and re.fullmatch('[0-9a-f]{64}',ref['sha256']) and p.stat().st_size<=8388608 and sha(p)==ref['sha256'],'EXPLICIT_BOUNDED_INPUT_SHA');return json.loads(p.read_bytes())

def private(p):
    s=p.lstat();need(stat.S_ISREG(s.st_mode) and stat.S_IMODE(s.st_mode)==0o600 and s.st_uid==os.getuid() and s.st_nlink==1 and not p.is_symlink(),'OWN_PRIVATE_FILE600')

def save(p,value):
    raw=json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2).encode();need(len(raw)<=8388608,'PRIVATE_OUTPUT8M');fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())

def private_output(out,mode):
    need(out.is_absolute() and out.parent==HERE/'private' and re.fullmatch(mode+'-[0-9a-f]{32}',out.name),'FIXED_PRIVATE_OUTPUT_SCOPE')
    need(all(q.is_dir() and not q.is_symlink() for q in (HERE,*HERE.parents)) and HERE.stat().st_uid==os.getuid(),'REAL_OWNED_OUTPUT_SCOPE_NO_SYMLINK_ANCESTORS')
    parent=out.parent
    if parent.exists() or parent.is_symlink():
        info=parent.lstat();need(stat.S_ISDIR(info.st_mode) and not parent.is_symlink() and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700,'EXISTING_PRIVATE_PARENT_MUST_BE_REAL_OWNED700')
    else:parent.mkdir(mode=0o700)
    info=parent.lstat();need(stat.S_ISDIR(info.st_mode) and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700 and not any(q.is_symlink() for q in (parent,*parent.parents)),'PRIVATE_PARENT_REAL_OWNED700_NO_SYMLINK')
    need(not out.exists() and not out.is_symlink(),'NEW_CASE_DIRECTORY_MUST_BE_ABSENT');out.mkdir(mode=0o700)
    info=out.lstat();need(stat.S_ISDIR(info.st_mode) and not out.is_symlink() and info.st_uid==os.getuid() and stat.S_IMODE(info.st_mode)==0o700,'NEW_CASE_DIRECTORY_REAL_OWNED700');return out

def main():
    global OUT
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('mode',choices=('readonly-preflight','first-seed-existing'));p.add_argument('--execute-owned-qa',action='store_true')
    for name in ('binding','binding-sha256','manifest-sha256','output'):p.add_argument('--'+name,required=True)
    a=p.parse_args();need(a.execute_owned_qa,'EXPLICIT_ROOT_OWNED_QA_FLAG');m=read({'path':str(HERE/'manifest-adapter-v2.json'),'sha256':a.manifest_sha256});need(sha(Path(__file__))==m['adapter_sha256'],'REVIEWED_ADAPTER_SOURCE')
    b=read({'path':a.binding,'sha256':a.binding_sha256});need(b.get('execution_ready') is True and b.get('cache_compile_reviewed') is True and b.get('root_no_services_or_native_reviewed') is True and b['mode']==a.mode,'ROOT_REVIEWED_BINDING_PENDING')
    whole=60 if a.mode=='readonly-preflight' else 180;timeout_code='READONLY_PREFLIGHT60_TIMEOUT' if a.mode=='readonly-preflight' else 'FIRST_SEED180_TIMEOUT'
    signal.signal(signal.SIGALRM,lambda *_:(_ for _ in ()).throw(TimeoutError(timeout_code)));signal.alarm(whole)
    def preserved():
        need(all(sha(Path(n))==h for n,h in m['immutable_sha256'].items()),'ACTIVE_AND_SOURCE_INPUTS_UNCHANGED')
        sources=read(m['source459']);need(len(sources)==459 and all(sha(ROOT/n)==h for n,h in sources.items()),'WHOLE_GAME459_UNCHANGED')
        compile=read(m['cache_compile_proof']);need(compile['status']=='EXTERNAL_SCENE_FIXED_FIXTURE_COMPILED' and compile['manifest_source_sha256']==m['source_manifest_sha256'] and compile['source459_exact_before_after'] is True and compile['production_inputs34_exact_before_after'] is True and compile['active_fixture_and_corpse_inputs_untouched'] is True,'EXTERNAL_CACHE_COMPILE_PROOF')
        build=read(m['game_build']);need(build['source_flat_pins_sha256']==m['source459']['sha256'],'GAME33_SOURCE_BINDING')
        for key,count in (('Mac33',311),('LinuxARM64r18',956)):
            bld=build['builds'][key];tree=Path(bld['path']);need(bld['full_file_count']==len(bld['files'])==count and {str(f.relative_to(tree)):sha(f) for f in tree.rglob('*') if f.is_file()}==bld['files'],'FULL_GAME33_FROZEN_INVENTORY')
        cache=Path(compile['cache_root']);need(cache==HERE/'cache/Release/net10.0' and cache.is_dir() and not any(q.is_symlink() for q in (cache,*cache.parents)),'REAL_EXACT_CACHE_ROOT')
        files=list(cache.rglob('*'));need(len(compile['cache_files_sha256'])==len(files)==11 and all(q.parent==cache and not q.is_symlink() and q.is_file() for q in files),'FULL_CACHE11_FLAT_REGULAR_NO_EXTRA_OR_SYMLINK')
        need({q.name:sha(q) for q in files}==compile['cache_files_sha256'],'FULL_CACHE11_INVENTORY_AND_SHA_EXACT');return cache/'ScenarioFixture.SceneFixed.dll'
    fixture=preserved();need(sha(fixture)==b['new_cache_fixture_sha256']=='d31f79de98cafb306bec1345335e49725509a52a24c837942b37b1695293d5ff','EXPLICIT_NEW_CACHE_DLL')
    spec=importlib.util.spec_from_file_location('smoke_external_scene_fix',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso);v=iso.load(RUN);stand=iso.run_path(RUN);plan_path=stand/'private/population.json'
    need(v['run_id']==RUN_ID and v['server']==SERVER and v['sustain_supplies'] is True and v['initial_profile']=='baseline','EXACT_PARTIAL_SMOKE_ONLY')
    private(plan_path);plan=json.loads(plan_path.read_bytes());need(sha(plan_path)==m['partial_population_sha256'] and sha(iso.config_path(RUN))==m['partial_config_sha256'] and plan['seeded'] is False and plan['run']==RUN and plan['run_id']==RUN_ID and plan['server_id']==SERVER and plan['sustain_supplies'] is True and plan['initial_profile']=='baseline' and plan['synthetic_initial_state'] is True and plan['gameplay_progress_claimed'] is False,'SEALED_EXISTING_UNSEEDED_PLAN_ONLY')
    rows=plan['accounts'];need(len(rows)==50 and [r['ordinal'] for r in rows]==list(range(50)) and sum(r['placement']=='cluster-30' for r in rows)==30 and all(r['kind']==('society-ready' if i<8 else 'economy-basic') and r['world_owner']==(i==0) for i,r in enumerate(rows)),'EXACT_STOCK50_ROLES')
    accounts=[r['account_id'] for r in rows];need(len(set(accounts))==50 and all(str(uuid.UUID(i))==i for i in accounts) and v['owner_account']==accounts[0],'EXACT_EXISTING50_IDENTITIES_OWNER')
    layout,layout_sha=iso.load_sites_report(stand/'private/load-sites.json',m['layout_sha256']);need(layout_sha==plan['load_sites_sha256']==v['load_sites_sha256'] and plan['load_sites_scene_sha256']==v['load_sites_scene_sha256']==layout['author_sha_before'][layout['scene']],'R3_PRIVATE_REPORT_FULL_CURRENT4SCENES')
    credentials={}
    for i,r in enumerate(rows):
        f=stand/f'private/client-{i:02}.json';private(f);need(sha(f)==m['credential_sha256'][f.name],'EXISTING_CREDENTIAL_SHA_UNCHANGED');q=iso.read_json(f,private=True);need(set(q)=={'login','email','password'},'CREDENTIAL_SCHEMA');credentials[r['account_id']]={k:q[k] for k in ('login','email')}
    report_path=stand/'evidence/population-seed.json';need(not report_path.exists() and not report_path.is_symlink(),'ORIGINAL_SUCCESS_REPORT_MUST_BE_ABSENT')
    out=private_output(Path(a.output),a.mode);OUT=out
    lock=os.open(stand/'.fixture.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600)
    with os.fdopen(lock,'a') as stream:
        fcntl.flock(stream,fcntl.LOCK_EX|fcntl.LOCK_NB)
        def sql(kind,post=False):
            marker="'marker',(SELECT row_to_json(t) FROM(SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)t)"
            if kind=='common':extra="'accounts',(SELECT json_agg(t) FROM(SELECT id::text,generation,login,email FROM platform_accounts ORDER BY id LIMIT 51)t),'leases',(SELECT count(*) FROM platform_leases),'snapshots',(SELECT count(*) FROM platform_snapshots),'account_count',(SELECT count(*) FROM platform_accounts)"
            else:extra="'counts',json_build_object('characters',(SELECT count(*) FROM devgame_world.characters),'entities',(SELECT count(*) FROM devgame_world.entities),'operations',(SELECT count(*) FROM devgame_world.operations),'resource_generations',(SELECT count(*) FROM devgame_world.resource_generations),'identities',(SELECT count(*) FROM devgame_world.identities))"+(" ,'characters',(SELECT json_agg(t) FROM(SELECT server_id::text,character_id::text,version,format_version,encode(state,'hex') state_hex FROM devgame_world.characters ORDER BY character_id LIMIT 51)t),'entities',(SELECT json_agg(t) FROM(SELECT server_id::text,entity_id::text,kind,version,format_version,tombstone,encode(payload,'hex') payload_hex FROM devgame_world.entities ORDER BY entity_id LIMIT 8)t),'operations',(SELECT json_agg(t) FROM(SELECT server_id::text,operation_id::text,character_id::text,version,encode(result,'hex') result_hex,encode(world_receipt,'hex') world_receipt_hex FROM devgame_world.operations ORDER BY operation_id LIMIT 2)t)" if post else '')
            statement="BEGIN TRANSACTION ISOLATION LEVEL REPEATABLE READ READ ONLY; SET LOCAL statement_timeout='5000ms';SELECT json_build_object('default_ro',current_setting('default_transaction_read_only'),'ro',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,"+marker+","+extra+");ROLLBACK;"
            db=v[kind+'_database'];env=iso.pg_environment(55432,db,db,v[kind]);env['PGOPTIONS']='-c default_transaction_read_only=on -c statement_timeout=5000';result=subprocess.run([str(iso.PG_BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-Atq'],input=statement,text=True,capture_output=True,timeout=15,env=env)
            need(result.returncode==0 and len(result.stdout.encode())<=8388608,'BOUNDED_READONLY_PG_RESULT');d=json.loads(result.stdout);need(d['default_ro']==d['ro']=='on' and d['isolation']=='repeatable read' and d['database']==d['role']=='s3qa_'+RUN_ID+'_'+kind and d['marker']=={'purpose':iso.PURPOSE,'run_id':str(uuid.UUID(RUN_ID)),'server_id':SERVER,'database_kind':kind},'ACTUAL_BOTH_RO_FLAGS_EXACT_ROLE_MARKER');return d
        def common_proof():
            d=sql('common');rr=d.pop('accounts');need(d['account_count']==50 and d['leases']==d['snapshots']==0 and len(rr)==50 and {r['id'] for r in rr}==set(accounts) and all(r['generation']==0 and {k:r[k] for k in ('login','email')}==credentials[r['id']] for r in rr),'EXACT50_GENERATION0_CREDENTIAL_OWNERSHIP_NO_ADMISSIONS');d['account_ids_generation0']=sorted(r['id'] for r in rr);return d
        proof={'purpose':'devgame-s3-partial-smoke-firstseed-empty-readonly-v1','run_id':RUN_ID,'server_id':SERVER,'population_sha256':sha(plan_path),'config_sha256':sha(iso.config_path(RUN)),'cache_fixture_sha256':sha(fixture),'common':common_proof(),'world':sql('world')}
        need(all(x==0 for x in proof['world']['counts'].values()),'WORLD_ALL_RELEVANT_TABLES_EMPTY');save(out/'readonly-empty-proof.json',proof)
        if a.mode=='readonly-preflight':
            preserved();save(out/'summary.json',{'status':'PARTIAL_SMOKE_EMPTY_READONLY_PROOF_REVIEW_PENDING','proof_sha256':sha(out/'readonly-empty-proof.json'),'seed_invoked':False});print(json.dumps({'status':'EMPTY_RO_PROOF_REVIEW_PENDING','output':str(out),'proof_sha256':sha(out/'readonly-empty-proof.json')}));return
        need(b.get('first_seed_authorized') is True and b.get('readonly_empty_proof_reviewed') is True,'ROOT_FIRST_SEED_AND_ACTUAL_RO_REVIEW_REQUIRED');reviewed=read(b['readonly_empty_proof']);need(reviewed==proof,'FRESH_RO_PROOF_MATCHES_REVIEWED_EXACTLY')
        preserved();marker=stand/'private/external-scene-fix-firstseed-v1-once.json';save(marker,{'purpose':'ONE_FIRST_SEED_ATTEMPT_NO_RETRY','binding_sha256':a.binding_sha256,'reviewed_empty_proof_sha256':b['readonly_empty_proof']['sha256'],'new_fixture_sha256':sha(fixture),'output':str(out)})
        original=iso.FIXTURE
        try:
            iso.FIXTURE=fixture;report=iso.invoke_fixture(v,['seed-population','--population',str(plan_path),'--sustain-supplies','--load-sites',str(stand/'private/load-sites.json')])
        finally:iso.FIXTURE=original
        need(report['purpose']==iso.PURPOSE and report['action']=='seed-population' and report['run_id']==RUN_ID and report['server_id']==SERVER and report['synthetic_initial_state'] is True and report['gameplay_progress_claimed'] is False,'ACTUAL_FIXTURE_REPORT_IDENTITY')
        rr=report['result'];need(rr['accounts']==50 and rr['cluster']==30 and rr['ordinary_accounts']==49 and rr['explicit_owner_account']==accounts[0] and rr['sustain_supplies'] is True and rr['initial_profile']=='baseline' and set(rr['seeded_documents'])==DOCS and rr['expected_version']==0 and rr['committed_version']==1,'ACTUAL_FIRST_SEED_RESULT50_DOC7_VERSION1')
        iso.private_write(report_path,json.dumps(report,ensure_ascii=False,indent=2)+'\n');post={'common':common_proof(),'world':sql('world',True)};w=post['world'];need(w['counts']=={'characters':50,'entities':7,'operations':1,'resource_generations':0,'identities':0},'ACTUAL_SINGLE_SOURCE_TRANSACTION50_7_1')
        decl={r['account_id']:r for r in rr['declarations']};need(len(decl)==50 and set(decl)==set(accounts) and len(w['characters'])==50,'REPORT_DECLARATIONS_EXISTING50')
        for r in w['characters']:
            raw=bytes.fromhex(r.pop('state_hex'));r['state_sha256']=hashlib.sha256(raw).hexdigest();need(r['server_id']==SERVER and r['character_id'] in decl and r['version']==1 and r['format_version']==6 and r['state_sha256']==decl[r['character_id']]['seeded_sha256'],'ACTUAL_ALL50_BYTES_EQUAL_PRODUCTION_DECLARATIONS')
        need(len(w['entities'])==7 and {r['kind'] for r in w['entities']}=={'s3-'+n for n in DOCS} and all(r['server_id']==SERVER and r['version']==1 and r['format_version']==1 and r['tombstone'] is False for r in w['entities']),'ACTUAL_SEVEN_SOURCE_DOCUMENTS')
        for r in w['entities']:r['payload_sha256']=hashlib.sha256(bytes.fromhex(r.pop('payload_hex'))).hexdigest()
        need(len(w['operations'])==1,'ONE_ACTUAL_SEED_OPERATION');op=w['operations'][0];receipt=json.loads(bytes.fromhex(op.pop('result_hex')));world_receipt=bytes.fromhex(op.pop('world_receipt_hex'));op['world_receipt_sha256']=hashlib.sha256(world_receipt).hexdigest()
        need(op['server_id']==SERVER and op['operation_id']==rr['operation_id'] and op['character_id']==accounts[0] and op['version']==1 and world_receipt and receipt['purpose']==iso.PURPOSE and receipt['run_id']==RUN_ID and receipt['server_id']==SERVER and receipt['account_ids']==accounts and receipt['declarations']==rr['declarations'] and receipt['sustain_supplies'] is True and set(receipt['seeded_documents'])==DOCS,'ACTUAL_SOURCE_WORLD_TRANSACTION_REPORT_LINK')
        save(out/'readonly-post-seed-proof.json',post);need(sha(plan_path)==m['partial_population_sha256'],'PLAN_UNCHANGED_UNTIL_SUCCESS');plan['seeded']=True;iso.replace_private(plan_path,plan);iso.replace_private(stand/'manifest.json',iso.public_manifest(v));preserved()
        save(out/'summary.json',{'status':'FIRST_SEED_COMPLETED_POSTRO_VERIFIED_WORLD_START_PENDING','seed_report_sha256':sha(report_path),'postproof_sha256':sha(out/'readonly-post-seed-proof.json'),'population_after_sha256':sha(plan_path),'second_seed_forbidden':True});print(json.dumps({'status':'FIRST_SEED_COMPLETED_WORLD_START_PENDING','output':str(out),'summary_sha256':sha(out/'summary.json')}))

if __name__=='__main__':
    try:main()
    except Exception as e:
        failure={'status':'REFUSED_OR_PARTIAL_NO_SECOND_SEED','code':str(e) if type(e) in (ValueError,TimeoutError) and re.fullmatch('[A-Z0-9_]{1,96}',str(e)) else type(e).__name__}
        if OUT is not None:
            try:save(OUT/'failure.json',failure)
            except Exception:pass
        print(json.dumps(failure));raise SystemExit(1)
