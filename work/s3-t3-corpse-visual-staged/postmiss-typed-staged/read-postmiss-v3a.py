#!/usr/bin/env python3
"""Owned AFTER-only post-committed-MISS corpse readback; original BEFORE stays frozen."""
import argparse
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import sys
import uuid

ROOT=Path('/Users/vokinsilok/DevGame');HERE=Path(__file__).absolute().parent;RUN='t3-visual-corpse-s3b-r1';sys.dont_write_bytecode=True

def need(ok,code):
    if not ok:raise ValueError(code)

def digest(p):
    p=Path(p);need(p.is_absolute() and not any(q.is_symlink() for q in (p,*p.parents)),'ABSOLUTE_NON_SYMLINK')
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def read(ref,cap=262144):
    p=Path(ref['path']);need(re.fullmatch('[0-9a-f]{64}',ref['sha256']) and p.stat().st_size<=cap and digest(p)==ref['sha256'],'EXPLICIT_BOUNDED_INPUT_SHA');return json.loads(p.read_bytes())

def save(p,data):
    raw=json.dumps(data,ensure_ascii=False,allow_nan=False,indent=2).encode();need(len(raw)<=262144,'PRIVATE_OUTPUT256K')
    fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw);f.flush();os.fsync(f.fileno())

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-owned-read-only',action='store_true');p.add_argument('--mode',choices=('after',),required=True)
    for n in ('manifest','manifest-sha256','binding','binding-sha256','output'):p.add_argument('--'+n,required=True)
    a=p.parse_args();need(a.execute_owned_read_only,'ROOT_READ_ONLY_FLAG_BEFORE_IMPORT_OR_CONNECT');need(Path(a.manifest).parent==HERE,'FIXED_REVIEWED_MANIFEST_DIRECTORY')
    m=read({'path':a.manifest,'sha256':a.manifest_sha256});need(digest(Path(__file__))==m['reader_sha256'],'PINNED_READER')
    b=read({'path':a.binding,'sha256':a.binding_sha256});need(b.get('execution_ready') is True and b['run']==RUN and b['mode']==a.mode and b.get('root_existing_postmiss_namespace_reviewed') is True,'ROOT_FRESH_BINDING_PENDING')
    signal.signal(signal.SIGALRM,lambda *_:(_ for _ in ()).throw(TimeoutError('READONLY_WHOLE60')));signal.alarm(60)
    need(all(digest(ROOT/n)==h for n,h in m['source_sha256'].items()),'READER_AND_PRODUCTION_SOURCE_PINS')
    source=read(b['source_manifest']);build=read(b['build_manifest']);witness=read(b['compile_witness'])
    need(len(source)==459 and all(digest(ROOT/n)==h for n,h in source.items()) and build['source_flat_pins_sha256']==b['source_manifest']['sha256']==witness['source_flat_pins_sha256'] and witness['build_exit_code']==0 and witness['sources_unchanged'] is True and build['profile']=='s3.0.0-dev' and build['ngo']==204,'EXPLICIT_CANONICAL459_COHERENT')
    need(b['binary_files']==m['frozen_helper_binary_files'] and digest(HERE/'Program-v3.cs')=='01b970c1716da9fa82e15a557553443f276a11e86e7baf8696587b8ef814b6b4','BEFORE_AND_AFTER_IDENTICAL_COMPILED_HELPER_NO_RECOMPILE')
    bins=b['binary_files'];need(type(bins) is dict and {'TypedCorpsePostMissV3.dll','TypedCorpsePostMissV3.deps.json','TypedCorpsePostMissV3.runtimeconfig.json','ScenarioFixture.dll','Npgsql.dll','Newtonsoft.Json.dll'}<=set(bins) and 6<=len(bins)<=32 and all(Path(n).name==n for n in bins) and all(re.fullmatch('[0-9a-f]{64}',h) and digest(HERE/'bin-v3/Release/net10.0'/n)==h for n,h in bins.items()),'ROOT_COMPILED_HELPER_ALL_COPIED_DEPENDENCY_SHA')
    actual=list((HERE/'bin-v3/Release/net10.0').rglob('*'));need(not any(x.is_symlink() for x in actual) and {str(x.relative_to(HERE/'bin-v3/Release/net10.0')):digest(x) for x in actual if x.is_file()}==bins,'EXACT_COMPILED_CACHE_FULL_INVENTORY')
    need(b['production_fixture_sha256']==bins['ScenarioFixture.dll'] and b['helper_source_sha256']==m['source_sha256'][str((HERE/'Program-v3.cs').relative_to(ROOT))],'COMPILED_PRODUCTION_DECODER_AND_HELPER_SOURCE')
    spec=importlib.util.spec_from_file_location('corpse_readonly_isolation',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso)
    v=iso.load(RUN);need(v['run_id']==b['run_id'] and v['server']==b['server_id'] and v.get('initial_profile','baseline')=='baseline' and not v.get('sustain_supplies'),'FRESH_BASELINE_NAMESPACE')
    population_path=iso.run_path(RUN)/'private/population.json';need(str(population_path)==b['population']['path'],'CANONICAL_POPULATION_PATH');population=read(b['population'])
    need(population['run_id']==v['run_id'] and population['server_id']==v['server'] and population['seeded'] is True and len(population['accounts'])==50 and population.get('initial_profile','baseline')=='baseline' and not population.get('sustain_supplies'),'BASELINE50_NO_CALENDAR_OR_SUPPLIES')
    rows=[next(r for r in population['accounts'] if r['ordinal']==i) for i in (2,3)];accounts=[r['account_id'] for r in rows]
    need(all(r['world_owner'] is False and r.get('kind')=='society-ready' and r['account_id']!=v['owner_account'] and str(uuid.UUID(r['account_id']))==r['account_id'] for r in rows) and len(set(accounts))==2 and accounts==b['accounts'],'FIXED_TWO_ORDINARY_OWNED_ACCOUNTS')
    need(m.get('after_cap_plan_ready') is True and re.fullmatch('[0-9a-f]{64}',m.get('runner_sha256') or '') and re.fullmatch('[0-9a-f]{64}',m.get('phase_sha256') or ''),'AFTER_FUTURE_PLAN_SOURCE_PINS_PENDING')
    runtime=read(b['runtime']);controller=read(b['controller_plan']);plan=read(b['future_intent_plan']);op='4d19bd7c-42a6-4d12-a769-80fb73709a84'
    need(b['before']==m['actual_before'] and b['before']['sha256']=='cf19c0e16b0287916aaf7fbb6c0f2c84985f375ad0b029787bdc77c5ce915219','EXACT_ACTUAL531_POSTMISS_BEFORE_NOT_NEW_CAPTURE')
    need(controller['purpose']==plan['purpose']=='devgame-s3-root-one-addressed-postMISS-physics-intent-plan-v1' and controller['execution_controller_ready'] is True and controller['execution_fire_ready'] is False and plan['execution_controller_ready'] is True and plan['execution_fire_ready'] is True,'SEPARATE_IMMUTABLE_START_PLAN_AND_POST_RUNTIME_INTENT_APPROVAL')
    for scoped in (controller,plan):
        need(scoped['run']==RUN and scoped['run_id']==v['run_id'] and scoped['server_id']==v['server'] and scoped['operation']==op and scoped['accepted_shots_prior']==1 and scoped['new_script_intents_max']==1 and scoped['global_accepted_shots_max_after']==2 and scoped['postmiss_typed_before']==b['before'] and scoped['temporary_server_manifest']==b['server_build_manifest'] and scoped['QA_overlay_sha256']=='d2ea1288110eda081f70c59a5a09c47743f960c26a384f2ca98d222df41d39f6' and scoped['fault_flags_required_off'] is True,'SAME_OWN_WORLD_OPERATION_TYPED_BEFORE_OVERLAY_AND_EXPLICIT_CAPS')
    need(plan['controller_plan']==b['controller_plan'] and plan['future_actual_runtime']==b['runtime'] and plan['future_source_runner']==m['native_runner_ref'] and plan['future_source_phase']==m['native_phase_ref'],'ADDITIONAL_INTENT_BINDS_START_PLAN_ACTUAL_RUNTIME_AND_NATIVE_SOURCES_NO_HASH_CYCLE')
    server=read(b['server_build_manifest']);need(server['kind']=='TEMPORARY_PHYSICS_DIAGNOSTIC_NOT_CANONICAL_LOAD_IMAGE' and server['source_flat_pins_sha256']==b['source_manifest']['sha256'] and server['outside459_QA_overlay_sha256']==plan['QA_overlay_sha256'] and server['actual_compile_exit_code']==0,'EXACT_TEMPORARY_SERVER_BUILD_SOURCE_OVERLAY')
    need(runtime['run']==RUN and runtime['run_id']==v['run_id'] and runtime['server_id']==v['server'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204 and runtime['canonical_default_or_perf_image'] is False and runtime['qa_physics_diagnostic']=={'plan_sha256':b['controller_plan']['sha256'],'operation':op,'outside459_QA_overlay_sha256':plan['QA_overlay_sha256']} and runtime['world_bundle_manifest']==b['server_build_manifest'] and not any(k.startswith('qa_') and x for k,x in runtime.items() if k!='qa_physics_diagnostic'),'OWN_TEMP_RUNTIME_PINS_CONTROLLER_START_PLAN_NOT_INTENT_PLAN')
    payload={'run':RUN,'profile':'s3.0.0-dev','protocol':204,'mode':a.mode,'run_id':v['run_id'],'server_id':v['server'],'foreign_server_id':v['foreign_server'],'accounts':accounts,'binary_sha256':bins}
    fixed=m['fixed_refs'];historical=read(fixed['miss_summary']);miss=read(fixed['miss_progress']);index=read(fixed['miss_index']);shot=read(fixed['miss_fire_step']);ro=read(fixed['miss_readonly'])
    need(historical['status']=='FAILED' and historical['failure']=='TARGET_DEATH10S_AFTER_AWAIT' and historical['cleanup_errors']==[] and sorted(x['ordinal'] for x in historical['actors'])==[2,3] and all(x['native']['native_exit_code']==0 and x['native']['lease_cleanup_confirmed'] is True for x in historical['actors']),'AUTHENTIC_COMMITTED_MISS_FAILED_TWO_CLEAN')
    need(sum(x['kind']=='fire' for x in index)==1 and any(x['kind']=='fire' and x['evidence']==fixed['miss_fire_step']['path'] for x in index) and shot['status']=='fire_commit_observed' and shot['shots']==1 and shot['response']=={'operation':'4fbf5271-2c8b-5d30-a2cd-c8373c7fb321','shot_commit_observed':True,'shots_delta':1,'owner_NV_observed':True,'owner_NV_result':1,'ack_observed':False},'OLD_REAL_COMMITTED_SHOT_NOT_HIT_ACK')
    need(ro['default_transaction_read_only']==ro['transaction_read_only']=='on' and ro['isolation']=='repeatable read' and ro['rollback_completed'] is True and ro['fire_receipts']==1 and ro['damage_receipts']==ro['corpse_entities_count']==0,'LINKED_ROOT_READONLY_MISS_ONLY')
    payload.update(opening=read(fixed['opening']),miss_native=miss,current_checkpoints=[read(fixed['checkpoint2']),read(fixed['checkpoint3'])])
    refs={};frames=[]
    if a.mode=='after':
        before=read(b['before']);need(before['status']=='SCOPED_CORPSE_POSTMISS_BEFORE_TYPED_PASS' and before.get('baseline_kind')=='society-ready-postmiss' and before.get('opening_profile_verified') is True and before.get('current_postmiss_verified') is True and before.get('old_accepted_miss_preserved') is True and before['run_id']==v['run_id'] and before['server_id']==v['server'],'PINNED_PRODUCTION_BEFORE')
        summary=read(b['native_summary']);native=read(b['native_progress']);index=read(b['native_index']);bound=read(b['native_binding'])
        case=Path(b['native_summary']['path']).parent;need(case.parent==ROOT/'work/s3-t3-corpse-visual-staged/postmiss-native-staged/runs' and re.fullmatch('corpse-two-[0-9a-f]{32}',case.name) and all(Path(b[k]['path']).parent==case for k in ('native_progress','native_index','native_binding')),'ACTUAL_SINGLE_CASE_PATHS')
        need(bound['controller_plan']==b['controller_plan'] and bound['additional_intent_plan']==b['future_intent_plan'] and bound['phase_ref']==plan['future_source_phase'] and bound['postmiss_typed_before']==b['before'] and bound['temporary_server_manifest_sha256']==b['server_build_manifest']['sha256'] and bound['diagnostic_operation']==op and native['fire_operation']==op,'NATIVE_CASE_EXACT_POST_RUNTIME_INTENT_AND_ORIGINAL_ACTUAL_BEFORE')
        need(bound['runtime_sha256']==b['runtime']['sha256'] and bound['source_manifest_sha256']==b['source_manifest']['sha256'] and bound['driver_sha256']==m['runner_sha256'] and bound['full_source_count']==459 and bound['full_app_count']==311,'ACTUAL_NATIVE_CANONICAL_RUNTIME_LINK')
        need(summary['status']=='NATIVE_ONE_SHOT_DEAD_FRAMES_ROOT_TYPED_ART_PENDING' and summary['failure'] is None and summary['cleanup_errors']==[] and summary['elapsed_seconds']<=600 and summary['new_purchases']==summary['medical_actions']==0 and summary['script_fire_attempts']==1,'COMPLETE_NATIVE_ONE_SHOT_CASE')
        need(sorted(r['ordinal'] for r in summary['actors'])==[2,3] and all(r['native']['native_exit_code']==0 and r['native']['lease_cleanup_confirmed'] is True for r in summary['actors']),'BOTH_LEASES_CLOSED')
        need(native['status']=='NATIVE_ONE_SHOT_DEAD_FRAMES_ROOT_CORPSE_TYPED_ART_PENDING' and not native.get('failure') and native['fire_attempts']==1 and native['shot_commit_observed'] is True and native['fire_outcome_uncertain'] is False and native['victim_dead_observed'] is True and native['corpse_DTO_or_Count_observed'] is False and len(native['frames'])==3,'ACTUAL_PHASE_ONLY_ONE_SHOT_NO_FAKE_FEED')
        need(len(b['native_steps'])==3,'EXACT_THREE_CURRENT_NATIVE_PROOF_STEPS')
        for label,ref in b['native_steps'].items():
            matches=[r for r in index if r['label']==label];need(len(matches)==1 and matches[0]['evidence']==ref['path'],'FRESH_NATIVE_INDEX_EVIDENCE_LINK');refs[label]=read(ref)
        shot=refs['ONE-real-ordinary-fire'];stow=refs['normal-stow-for-corpse-view-ordinary-UI'];dead=refs['final-target-dead'];op=native['fire_operation']
        need(shot['complete'] is True and shot['status']=='fire_commit_observed' and shot['owner_public_id']==before['owners'][0]['public_id'] and shot['last_weapon_operation']==op and shot['last_weapon_result']==1 and shot['shots']==1 and shot['response']['operation']==op and shot['response']['owner_NV_observed'] is True and shot['response']['ack_observed'] is False,'REAL_OWNER_NV_COMMIT_NOT_WIRE_ACK')
        need(stow['status']=='ui_action_confirmed' and stow['last_action_result']==1 and stow['response']['owner_action_ack'] is True and stow['response']['operation']==stow['last_action_operation'] and dead['owner_public_id']==before['owners'][1]['public_id'] and dead['life']==2 and dead['inventory']==[] and dead['money']==before['owners'][1]['money']-before['owners'][1]['money']//20,'REAL_STOW_ACK_AND_TARGET_DEAD_READBACK')
        proof=[r for r in native['proof'] if r.get('UI_action')=='StowHands'];need(len(proof)==len(native['proof'])==1 and proof[0]['actual_owner_ACK_operation']==stow['last_action_operation'],'NO_EXTRA_ITEM_UI_OPERATIONS')
        for f in native['frames']:
            path=Path(f['file']);meta=f['capture'];need(meta.get('actual_screen_readback') is True and meta.get('graphics_device')=='Metal' and meta.get('focused_at_capture') is True and meta.get('owner_ready_at_capture') is True and meta.get('avatar_camera_present') is True and path.parent.parent==iso.run_path(RUN)/'private' and re.fullmatch('native-[0-9a-f]{32}',path.parent.name) and f['camera_ground_target_dot']>=.85 and f['view'] in ('front','side','back') and path.is_file() and path.stat().st_size<=33554432 and digest(path)==meta['sha256'],'ACTUAL_THREE_PNG_SHA');frames.append({'path':str(path),'sha256':meta['sha256']})
        need({f['view'] for f in native['frames']}=={'front','side','back'} and sum(Path(f['file']).stat().st_size for f in native['frames'])<=134217728,'THREE_VIEWS_TOTAL_PNG128M')
        need([r['body'] for r in before['owners']]==b['bodies'] and [r['account'] for r in before['owners']]==accounts,'MANUAL_BEFORE_BODY_ACCOUNT_BINDING')
        payload.update(before=before,native=native,bodies=b['bodies'])
    output=Path(a.output);need(output.is_absolute() and output.parent==HERE/'runs' and re.fullmatch(a.mode+'-[0-9a-f]{32}',output.name) and not output.exists(),'FIRST_ONLY_NEW_PRIVATE_OUTPUT')
    need(not any(q.is_symlink() for q in (output.parent,*output.parents)),'NO_SYMLINK_OUTPUT');need(output.parent.is_dir() and output.parent.stat().st_uid==os.getuid() and output.parent.stat().st_mode&0o777==0o700,'OWN_PRIVATE_RUNS_PARENT_REQUIRED');output.mkdir(mode=0o700,exist_ok=False)
    save(output/'binding.json',{'binding':{'path':a.binding,'sha256':a.binding_sha256},'manifest':{'path':a.manifest,'sha256':a.manifest_sha256},'input_refs':b,'frames':frames})
    env={k:os.environ[k] for k in ('PATH','HOME','DOTNET_ROOT','TMPDIR','LANG') if k in os.environ};env.update(CORPSE_POSTMISS_READ_ONLY='1',CORPSE_WORLD_DATABASE=iso.connection(v,'world'),CORPSE_COMMON_DATABASE=iso.connection(v,'common'))
    raw=json.dumps(payload,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=262144,'PRIVATE_HELPER_INPUT256K');result=subprocess.run(['dotnet',str(HERE/'bin-v3/Release/net10.0/TypedCorpsePostMissV3.dll')],input=raw,text=True,capture_output=True,timeout=15,env=env)
    need(len(result.stdout.encode())<=262144 and len(result.stderr.encode())<=16384,'HELPER_OUTPUT_BOUNDS');decoded=json.loads(result.stdout);save(output/'helper-output.json',decoded)
    if result.stderr:save(output/'stderr-metadata.json',{'byte_count':len(result.stderr.encode()),'sha256':hashlib.sha256(result.stderr.encode()).hexdigest()})
    need(result.returncode==0 and decoded['status']==('SCOPED_CORPSE_POSTMISS_BEFORE_TYPED_PASS' if a.mode=='before' else 'SCOPED_CORPSE_POSTMISS_AFTER_TYPED_PASS_ART_REVIEW_PENDING'),'PRODUCTION_READONLY_HELPER_REJECTED')
    need(all(digest(ROOT/n)==h for n,h in m['source_sha256'].items()) and all(digest(HERE/'bin-v3/Release/net10.0'/n)==h for n,h in bins.items()) and digest(Path(a.binding))==a.binding_sha256,'SOURCE_BINARY_BINDING_UNCHANGED_AFTER_READ')
    save(output/'summary.json',{'status':decoded['status'],'checks':decoded['checks'],'corpse_entities_count':decoded['corpse_entities_count'],'capture_sha256':digest(output/'helper-output.json'),'feed_DTO_observed':False,'human_frame_review_pending':True,'whole_T3_pass':False,'new_intent_authorized':False,'old_accepted_miss_preserved':True})
    print(json.dumps({'status':decoded['status'],'checks':decoded['checks'],'corpses':decoded['corpse_entities_count'],'output':str(output),'summary_sha256':digest(output/'summary.json')}))

if __name__=='__main__':
    try:main()
    except Exception as e:
        print(json.dumps({'status':'REJECTED','code':str(e) if type(e) is ValueError and re.fullmatch('[A-Z0-9_]{1,96}',str(e)) else type(e).__name__}));raise SystemExit(2)
