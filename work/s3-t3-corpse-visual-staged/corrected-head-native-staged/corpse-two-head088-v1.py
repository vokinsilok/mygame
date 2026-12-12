#!/usr/bin/env python3
"""Only fresh corpse visual namespace ordinary2/3: one separately approved postMISS diagnostic intent, no retry/reset/respawn/loot."""
import argparse
import asyncio
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import signal
import struct
import sys
import time
import uuid

sys.dont_write_bytecode=True
HERE=Path(__file__).resolve().parent
ROOT=HERE.parents[2]
TEMPLATES=('','Rifle','Magazine','Ammo','Torso','Pants','Boots','Backpack','Knife','Food','Water','Bandage','Medkit','Detector','Battery','ArtifactCase','Artifact','Cloth','RepairKit','Metal','Saline','Sedative','Splint','Painkiller','Antiseptic','Enterosorbent','Antibiotic','Radio','ArmorVest','Helmet','M700','M700FixedMagazine','Ammo308')
SLOTS=('Storage','Weapon','Torso','Pants','Boots','Backpack','Sheath','CaseMount','Attachment','Hands','Armor','Headgear','Chamber')


def need(ok, code):
    if not ok:raise ValueError(code)


def sha(path):
    path=Path(path);need(not any(p.is_symlink() for p in (path,*path.parents)),'SYMLINK_REJECTED')
    with path.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()


def module(name,path):
    spec=importlib.util.spec_from_file_location(name,path);value=importlib.util.module_from_spec(spec);spec.loader.exec_module(value);return value


def distance(a,b):
    need(all(type(p.get(k)) in (int,float) and math.isfinite(p[k]) for p in (a,b) for k in ('x','y','z')),'FINITE_ACTUAL_POSES')
    return math.sqrt(sum((a[k]-b[k])**2 for k in ('x','y','z')))


def item_core(rows, typed=False):
    result={}
    for r in rows:
        uid=r['uid' if typed else 'id'];need(uid not in result,'NO_DUPLICATE_OWN_UID')
        template=TEMPLATES.index(r['template']) if typed else r['template']
        slot=SLOTS.index(r['slot']) if typed else r['slot']
        values=[template,slot,r['parent_uid' if typed else 'parent'],r['quantity'],r['contaminated']]
        for a,b in (('h','condition'),('m','maximum'),('water_ml','waterMl')):
            value=r[a if typed else b];need(type(value) in (int,float) and math.isfinite(value),'FINITE_TYPED_ITEM_FLOAT')
            values.append(struct.pack('<f',value).hex())
        charge=r['water_ml' if template==10 else 'charge_seconds'] if typed else r['charge']
        values += [struct.pack('<f',charge).hex(),r['bolt' if typed else 'boltState'],r['chamber' if typed else 'chamberState']]
        result[uid]=values
    return result


async def run(args,started):
    need(args.execute_owned_qa and args.run=='t3-visual-corpse-s3b-r1','EXPLICIT_OWNED_VISUAL_ONLY')
    need(args.binding_manifest.absolute().parent==HERE and re.fullmatch(r'[0-9a-f]{64}',args.binding_manifest_sha256)
         and sha(args.binding_manifest)==args.binding_manifest_sha256,'EXPLICIT_REVIEWED_BINDING')
    own=json.loads(args.binding_manifest.read_text())
    need(sha(Path(__file__))==args.driver_sha256==own['driver_sha256'],'EXPLICIT_REVIEWED_DRIVER')
    need(own.get('execution_ready') is True and own.get('canonical_rebind_pending') is False and own.get('runtime_rebind_pending') is False,'STAGED_NOT_EXECUTABLE_NEW_CANONICAL_PENDING')
    need(own.get('two_miss_namespace_reviewed') is True and own.get('head088_validation_reviewed') is True and own.get('static_geometry_reviewed') is True,'FRESH_NAMESPACE_AND_ACTUAL_STATIC_GEOMETRY_REQUIRED')
    need(own.get('victim_headless') is True and own.get('shooter_headless') is False and own.get('boot_order')==[3,2],'EXPLICIT_ONE_RENDERED_SHOOTER_TWO_NATIVE_BOOT_ORDER')
    counts=own['expected_counts'];need(all(type(counts.get(k)) is int and counts[k]>0 for k in ('source_files','full_bundle_files','server_full_bundle_files')),'EXACT_REVIEWED_COUNTS')
    need(type(own['build_key']) is str and args.build_key==own['build_key'],'EXACT_NEW_BUILD_KEY')
    pins={}
    for p,h in own['input_sha256'].items():
        need(not Path(p).is_absolute() and '..' not in Path(p).parts and re.fullmatch(r'[0-9a-f]{64}',h),'RELATIVE_PINNED_INPUT');pins[ROOT/p]=h
    pins[args.binding_manifest.absolute()]=args.binding_manifest_sha256;pins[Path(__file__)]=args.driver_sha256
    for field in ('runtime','source_manifest','client_build_manifest','helper_manifest'):
        p=getattr(args,field).absolute();h=getattr(args,field+'_sha256')
        need(re.fullmatch(r'[0-9a-f]{64}',h) and str(p)==own['actual_binding'][field]['path'] and h==own['actual_binding'][field]['sha256'],'EXACT_ROOT_ACTUAL_BINDING')
        need(p not in pins or pins[p]==h,'INPUT_PIN_CONFLICT');pins[p]=h
    sources=json.loads(args.source_manifest.read_text())
    need(type(sources) is dict and len(sources)==counts['source_files'],'FULL_FLAT_SOURCE_COUNT')
    for p,h in sources.items():
        need(not Path(p).is_absolute() and '..' not in Path(p).parts and re.fullmatch(r'[0-9a-f]{64}',h),'SOURCE_SCOPE')
        p=ROOT/p;need(p not in pins or pins[p]==h,'SOURCE_PIN_CONFLICT');pins[p]=h
    need(args.helper_sha256==own['required_helper_sha256']==sources.get(own['helper_target']),'ACTUAL_COMPILED_FULLSNAP_HELPER')
    builds=json.loads(args.client_build_manifest.read_text());build=builds['builds'][args.build_key]
    need(builds['profile']=='s3.0.0-dev' and builds['ngo']==204 and builds['character_format']==6 and builds['corpse_format']==3
         and builds['source_flat_pins_sha256']==args.source_manifest_sha256,'CANONICAL_BUILD_SOURCE_PROTOCOL')
    tree=Path(build['path']);files=build['files'];need(tree.is_absolute() and len(files)==counts['full_bundle_files'],'EXACT_FULL_APP_COUNT')
    need(args.build_key=='Mac33' and args.client_build_manifest_sha256=='9cf524d235ebe34ec1285a1c84ba2c399e66e667c47ae96c7875499c61746a1e' and args.source_manifest_sha256=='41bbbedaf98032a3f39d70c4893c55c6cb526aae1e91e1797eac093af7aa5b14' and counts=={'source_files':459,'full_bundle_files':311,'server_full_bundle_files':956},'EXACT_CANONICAL33_18_SOURCE459_CLIENT311_SERVER956')
    server_build=builds['builds']['LinuxARM64r18'];server_tree=Path(server_build['path']);server_files=server_build['files']
    need(server_tree.is_absolute() and len(server_files)==server_build['full_file_count']==956 and server_files.get('GameAssembly.so')==server_build['game_assembly_sha256']=='bc24911dcae8cea36fc4d3085d94fbb9709a21fad00bc832a3fde39349adebb1','CANONICAL_DEFAULT_LINUX18_FULL_BUNDLE_NOT_DIAGNOSTIC955')
    need(args.client.absolute()==tree/build['executable'] and args.client_sha256==build['executable_sha256'],'EXACT_CLIENT_EXECUTABLE')
    pins[args.client.absolute()]=args.client_sha256;pins[tree.parent/'s3-build.json']=build['marker_sha256']
    witness=own['compile_witness'];outer=own['server_preflight'];need(witness in own['input_sha256'] and outer in own['input_sha256'],'PINNED_COMPILE_AND_SERVER_OUTER_GUARDS')
    def verify():
        need(all(sha(p)==h for p,h in pins.items()),'SOURCE_INPUT_RUNTIME_DRIFT')
        entries=list(tree.rglob('*'));need(not any(p.is_symlink() for p in entries),'APP_SYMLINK_REJECTED')
        need({str(p.relative_to(tree)):sha(p) for p in entries if p.is_file()}==files,'FULL_CLIENT_INVENTORY_DRIFT')
        server_entries=list(server_tree.rglob('*'));need(not any(p.is_symlink() for p in server_entries),'CANONICAL_SERVER_SYMLINK')
        need({str(p.relative_to(server_tree)):sha(p) for p in server_entries if p.is_file()}==server_files,'FULL_CANONICAL_SERVER956_DRIFT')
    verify();compiled=json.loads((ROOT/witness).read_text())
    need(compiled['build_exit_code']==0 and compiled['sources_unchanged'] is True and compiled['source_files']==counts['source_files']
         and compiled['full_bundle_files']==counts['full_bundle_files'] and compiled['source_flat_pins_sha256']==args.source_manifest_sha256
         and compiled['build_manifest_sha256']==args.client_build_manifest_sha256,'ACTUAL_COHERENT_COMPILE_WITNESS')
    server=own['server_reference'];need(server['build_key']=='LinuxARM64r18' and server['game_assembly_sha256']==server_build['game_assembly_sha256'],'EXPLICIT_CANONICAL_DEFAULT_SERVER_REFERENCE')
    gp=own['geometry_proof'];need(gp in own['input_sha256'],'PINNED_ACTUAL_GEOMETRY_ARTIFACT')
    geometry=json.loads((ROOT/gp).read_text())
    need(geometry['purpose']=='devgame-s3-corpse-static-clearance-v1' and geometry['scope']=='static_world_only'
         and geometry['source_manifest_sha256']==args.source_manifest_sha256 and geometry['build_manifest_sha256']==args.client_build_manifest_sha256
         and geometry['scene_sha256']==sources.get(own['scene_target']) and geometry['source_scene_before_after_equal'] is True
         and geometry['shoulder_to_muzzle_clear'] is True and geometry['nominal_head_ray_clear'] is True and geometry['ray_envelope_clear'] is True
         and geometry['no_colliders_excluded'] is True and geometry['runtime_ballistic_proof'] is False,'ACTUAL_S3B_STATIC_ENVELOPE_NOT_OLD_VIS_OR_NPC_RAY')
    for role in ('2','3'):
        points=own['normal_walk_routes'][role];need(type(points) is list and 1<=len(points)<=16 and all(type(p) is list and len(p)==2 and all(type(x) in (int,float) and math.isfinite(x) and abs(x)<=50 for x in p) for p in points),'EXPLICIT_REVIEWED_NORMAL_APPROACH')
        box=geometry['foot_bounds'][role];need(all(type(box[k][v]) in (int,float) and math.isfinite(box[k][v]) for k in ('min','max') for v in ('x','y','z'))
             and all(0<=box['max'][v]-box['min'][v]<=1.5 for v in ('x','z')) and 0<=box['max']['y']-box['min']['y']<=.2,'BOUNDED_ROOT_APPROVED_ACTUAL_FOOT_BOXES')
    need(own['normal_walk_routes']['2'][-1]==[11.5,-8] and own['normal_walk_routes']['3'][-1]==[9,-8],'SOURCE_PROPOSED_OUTSIDE_TRADER_FINAL_POINTS')
    for view in ('front','side','back'):
        points=own['corpse_walk_routes'][view];need(type(points) is list and 1<=len(points)<=8 and all(type(p) is list and len(p)==2 and all(type(x) in (int,float) and math.isfinite(x) and abs(x)<=50 for x in p) for p in points),'EXPLICIT_BOUNDED_NORMAL_CAMERA_WALK')
    def sealed(ref):
        path=Path(ref['path']);need(path.is_absolute() and path.is_relative_to(ROOT) and own['input_sha256'].get(str(path.relative_to(ROOT)))==ref['sha256'] and sha(path)==ref['sha256'],'PINNED_POSTMISS_REF');return json.loads(path.read_text())
    need(own.get('Root_approved_additional_one_intent') is True,'EXPLICIT_ADDITIONAL_CORRECTED_HEAD_INTENT_REVIEW')
    need(own['phase_ref']['path']==str(HERE/'corpse-phase-head088-v1.py') and own['input_sha256'].get(str((HERE/'corpse-phase-head088-v1.py').relative_to(ROOT)))==own['phase_ref']['sha256'],'EXPLICIT_CURRENT_PHASE_SOURCE_PIN')
    need(own['aim_ref']['path']==str(HERE/'aim-proposal-head088.py') and own['input_sha256'].get(str((HERE/'aim-proposal-head088.py').relative_to(ROOT)))==own['aim_ref']['sha256'],'EXPLICIT_HEAD088_AIM_SOURCE_PIN')
    plan=sealed(own['additional_intent_plan']);before_ref=own['two_miss_typed_before'];fresh=sealed(before_ref);head=sealed(own['head088_validation']);op='a984fe58-4e10-4985-b9f3-1a41012bef38'
    need(plan['purpose']=='devgame-s3-root-corrected-head088-default-one-intent-plan-v1' and plan['execution_fire_ready'] is True and plan['run']==args.run and plan['run_id']==own['run_id']=='4ecfdf74f82b4ea8aef81413cc001ef4' and plan['server_id']==own['server_id']=='627b1fae-7420-4177-9128-3ad5e7bab657'
         and plan['actor']=='949dd73b-82e1-4536-8f5b-67bdc719d6fd' and plan['target']=='7665a210-3c36-4140-ad6e-be016e198541' and plan['operation']==own['operation']==op
         and plan['accepted_shots_prior']==2 and plan['new_script_intents_max']==1 and plan['global_accepted_shots_max_after']==3 and plan['two_miss_typed_before']==before_ref
         and plan['future_source_runner']=={'path':str(Path(__file__)),'sha256':args.driver_sha256} and plan['future_source_phase']==own['phase_ref'] and plan['future_aim_source']==own['aim_ref']
         and plan['future_actual_runtime']==own['actual_binding']['runtime'] and plan['head088_validation']==own['head088_validation'] and plan['canonical_server_build_key']=='LinuxARM64r18' and plan['fault_flags_required_off'] is True,'EXACT_REVIEWED_DEFAULT_PLAN_TWO_PRIOR_ONE_NEW_INTENT')
    need(fresh['status']=='SCOPED_CORPSE_TWO_MISS_BEFORE_TYPED_PASS' and fresh['baseline_kind']=='society-ready-two-misses' and fresh['current_two_miss_verified'] is True and fresh['opening_profile_verified'] is True
         and fresh['accepted_misses_preserved']==2 and fresh['old_accepted_misses_preserved'] is True and fresh['both_miss_damage_operations_absent'] is True and fresh['new_fire_authorized'] is False and fresh['new_intent_authorized'] is False
         and fresh['miss_fire_operations']==['4fbf5271-2c8b-5d30-a2cd-c8373c7fb321','4d19bd7c-42a6-4d12-a769-80fb73709a84'] and fresh['corpse_entities_count']==0
         and fresh['opening_before_sha256']=='71a16a6c0d7300f95ce5f6e182f1f03ba4bcf1de1701030f5111a65d246f3402' and fresh['run_id']==own['run_id'] and fresh['server_id']==own['server_id']
         and fresh['readonly_startup'] is True and fresh['default_transaction_read_only']==fresh['transaction_read_only']=='on','ACTUAL_PRODUCTION_TWO_MISS_BEFORE58_60')
    need(len(own['historical_misses'])==2,'PRESERVED_TWO_AUTHENTIC_MISS_CASES')
    for prior,expected_op in zip(own['historical_misses'],fresh['miss_fire_operations']):
        old=sealed(prior['summary']);progress=sealed(prior['progress']);marker=sealed(prior['fire_marker']);sealed(prior['receipt'])
        need(old['status']=='FAILED' and old['failure'] in ('TARGET_DEATH10S_AFTER_AWAIT','TARGET_DEATH10S_NO_SECOND_SHOT') and old['cleanup_errors']==[] and old['new_purchases']==old['medical_actions']==0 and sorted(a['ordinal'] for a in old['actors'])==[2,3]
             and all(a['native']['native_exit_code']==0 and a['native']['lease_cleanup_confirmed'] is True for a in old['actors']) and progress['fire_operation']==expected_op and progress['fire_attempts']==1 and progress['shot_commit_observed'] is True and progress['fire_outcome_uncertain'] is False and progress['victim_dead_observed'] is False
             and marker=={'operation':expected_op,'output':str(Path(prior['summary']['path']).parent)},'OLD_COMMITTED_MISS_FAILURE_AND_MARKER_RETAINED_NO_REPLAY')
    need([r['ordinal'] for r in fresh['owners']]==[2,3],'EXACT_TWO_TYPED_OWNERS')
    for role,ammo in ((2,58),(3,60)):
        cp=ROOT/own['checkpoints'][str(role)];need(str(cp.relative_to(ROOT)) in own['input_sha256'],'EXPLICIT_NEW_CURRENT_CP_NO_LATEST');s=json.loads(cp.read_text())['result']['snapshot'];owner=next(r for r in fresh['owners'] if r['ordinal']==role)
        need(owner['account']==s['character_id'] and owner['body']==s['body_id'] and owner['public_id']==s['public_id'] and owner['ammo']==s['ammunition']==ammo and owner['money']==s['money']==100000
             and owner['health']==s['health']==100 and owner['life']==0 and s['life']=='Conscious' and owner['blood']==s['blood_ml']==5000 and owner['general_xp']==s['general_xp']==100000
             and owner['skill_xp']==s['skills'] and len(owner['skill_xp'])==9 and all(v==80000 for v in owner['skill_xp'].values()) and {x['id'] for x in owner['items']}=={x['uid'] for x in s['items']} and len(owner['items'])==18,'CURRENT_TYPED_BEFORE_LINKS_EXACT_CP_CORE58_60')
    need(head['purpose']=='devgame-s3-head088-no-fire-validation-v1' and head['run_id']==own['run_id'] and head['server_id']==own['server_id'] and head['source_overlay_sha256']=='8ece579bfdee40980f081ceaf9b0f71d0b71a1cbcf71b2a678e36eb953d4033f' and head['temporary_not_canonical'] is True,'SEALED_TEMPORARY_NO_FIRE_HEAD088_EVIDENCE')
    query=head['query_id'];need(str(uuid.UUID(query))==query and uuid.UUID(query).int!=0,'CANONICAL_NO_FIRE_QUERY_ID');raw=head['raw_log_line'];marker='S3_QA_SHAPE_QUERY ';row=head['row']
    need(type(raw) is str and len(raw.encode())<=16384 and raw.count(marker)==1 and hashlib.sha256(raw.encode()).hexdigest()==head['raw_log_line_sha256'] and json.loads(raw.split(marker,1)[1])==row,'EXACT_RAW_LOG_HASH_AND_PARSED_PHYSICAL_ROW')
    need(row.get('purpose')=='devgame-s3-qa-v1' and row.get('kind')=='no_fire_shape_query_v1' and row.get('protocol')==204 and row.get('read_only') is True and row.get('no_fire') is True and row.get('runtime_hit_proof') is False and not row.get('diagnostic_error') and row.get('planned_west_is_counterfactual_geometry_only') is True and row.get('planned_west_yaw_degrees')==270 and row.get('server_head_threshold_exclusive')==.84,'ACTUAL_BOUND_QUERY_NOT_SYNTHETIC_HIT_OR_GAMEPLAY_ACK')
    for kind,value in (('world',own['server_id']),('actor',fresh['owners'][0]['account']),('target',fresh['owners'][1]['account']),('query',query)):
        need(row.get(kind+'_hash')==hashlib.sha256(('s3-qa-shape-v1:'+own['run_id']+':'+kind+':'+value).encode()).hexdigest(),'NO_FIRE_QUERY_OWNERS_WORLD_CORRELATION')
    rays=[r for r in row['rays'] if r.get('kind')=='planned_west_yaw270_head_geometry_088'];need(len(rays)==1,'ONE_ACTUAL_PLANNED_WEST_HEAD088_RAY');hit=rays[0]['global'];fraction=hit.get('hit_fraction')
    need(hit.get('hit') is True and hit.get('is_target_cc') is True and type(fraction) in (int,float) and math.isfinite(fraction) and fraction>.84,'NO_FIRE_GLOBAL_TARGET_CC_HIT_ABOVE_SERVER_HEAD_THRESHOLD_REQUIRED')
    new_fire_marker=ROOT/'work/s3-t3-stand/stands/t3-visual-corpse-s3b-r1/private/corpse-head088-default-a984fe58-fire.once.json';need(not new_fire_marker.exists() and not new_fire_marker.is_symlink(),'NEW_EXPLICIT_ONE_INTENT_MARKER_ABSENT')
    e=module('corpse_economy',ROOT/'tools/s3/economic-route.py');n=e.native
    metrics=module('corpse_metrics',ROOT/'tools/s3/load-metrics.py');phase=module('corpse_phase',HERE/'corpse-phase-head088-v1.py')
    proposal=module('corpse_aim_proposal',HERE/'aim-proposal-head088.py')
    values=n.isolated.load(args.run);population=n.read_private(n.isolated.run_path(args.run)/'private/population.json');runtime=n.read_private(args.runtime)
    need(values['ready'] is True and population['seeded'] is True and values['run_id']==population['run_id']==runtime['run_id']
         and values['server']==population['server_id']==runtime['server_id'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204
         and not any(k.startswith('qa_') and v for k,v in runtime.items()) and runtime.get('world_bundle_manifest') is None and runtime.get('world_bundle_path') is None and runtime.get('canonical_default_or_perf_image',True) is True,'OWNED_DEFAULT_CANONICAL18_NO_DIAGNOSTIC_OVERRIDE')
    need(values['run']==args.run and values['initial_profile']==population['initial_profile']=='baseline' and not values.get('sustain_supplies') and not population.get('sustain_supplies')
         and len(population['accounts'])==50 and values['run_id']==own['run_id'] and values['server']==own['server_id'],'EXPLICIT_FRESH_BASELINE50_NO_LOAD_CALENDAR_OR_OLD_CLINICAL')
    need(fresh['run_id']==values['run_id'] and fresh['server_id']==values['server'],'TWO_MISS_TYPED_SAME_SAVED_WORLD')
    pre=json.loads((ROOT/outer).read_text())
    need(pre['runtime_path']==str(args.runtime.absolute()) and pre['runtime_sha256']==args.runtime_sha256 and pre['source_manifest_sha256']==args.source_manifest_sha256
         and pre['build_manifest_sha256']==args.client_build_manifest_sha256 and pre['server_game_assembly_sha256']==server['game_assembly_sha256']
         and pre['run_id']==values['run_id'] and pre['server_id']==values['server'] and pre['world_pid']==runtime['world_pid'] and pre['common_pid']==runtime['common_pid']
         and pre['world_log']==runtime['world_log'] and pre['default_fault_trace_off'] is True and pre['canonical_server_build_key']=='LinuxARM64r18' and pre['actual_world_mount_matches_canonical_server'] is True and pre['source'+str(counts['source_files'])+'_exact'] is True
         and pre['server'+str(counts['server_full_bundle_files'])+'_exact'] is True and pre['authoritative_online_before_native']==0,'ROOT_ACTUAL_DEFAULT_MOUNT_FLAGS_SOURCE459_SERVER956_OUTER_GUARD')
    await asyncio.to_thread(n.owned_common_preflight,values)
    output=HERE/'runs'/('corpse-two-'+uuid.uuid4().hex);n.isolated.private_directory(output.parent,create=True);output.mkdir(mode=0o700)
    def save(name,data):
        raw=json.dumps(data,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'PRIVATE_SUMMARY64K');n.isolated.private_write(output/name,raw)
    args.client=args.client.absolute();args.headless=False;args.probe_metrics_only=False;args.probe_command_limit=600;args.probe_status_interval=.2
    args.route_id='corpse-two-'+uuid.uuid4().hex;args.seconds=600
    native_base=e.GuardedNative
    shooter_account=e.find(population['accounts'],lambda row:row['ordinal']==2,'SHOOTER_ROLE')['account_id'];victim_account=e.find(population['accounts'],lambda row:row['ordinal']==3,'VICTIM_ROLE')['account_id']
    class RoleNative(native_base):
        def __init__(self,client_args,client_values,directory,credential,account):
            need(client_args is args and client_args.headless is False and account in (shooter_account,victim_account),'UNCHANGED_RENDERED_ROUTE_ARGS_FIXED_TWO_ACCOUNTS')
            private_args=argparse.Namespace(**vars(client_args));private_args.headless=account==victim_account
            super().__init__(private_args,client_values,directory,credential,account)
    e.GuardedNative=RoleNative
    telemetry=metrics.WorldLogMetrics(Path(runtime['world_log']),values)
    class Visual(e.Route):
        def __init__(self):
            super().__init__(args,values,output,started);self.work_deadline=started+480;self.deadline=started+600;self.max_online=0;self.observed_at=0
        def live(self):
            super().live()
            if time.monotonic()-self.observed_at>=1:
                need(sha(args.runtime)==args.runtime_sha256,'RUNTIME_CHANGED')
                need(telemetry.sample(time.monotonic())['authoritative_online']<=self.max_online,'OTHER_NATIVE_SESSION')
                index=output/'private-steps.json';need(not index.exists() or index.stat().st_size<=65536,'PRIVATE_INDEX64K');self.observed_at=time.monotonic()
    route=Visual();checkpoints={};proof=[];failure=None;cleanup=[];phase_result=None
    for i in (2,3):
        cp_path=own['checkpoints'][str(i)];need(cp_path in own['input_sha256'],'EXPLICIT_PINNED_CHECKPOINT_NO_LATEST')
        cp=n.read_private(ROOT/cp_path);s=cp['result']['snapshot'];row=e.find(population['accounts'],lambda r:r.get('ordinal')==i,'FIXED_ROLE')
        need(cp['run_id']==values['run_id'] and cp['server_id']==values['server'] and cp['result']['readonly_inspection'] is True
             and row['world_owner'] is False and row['account_id']!=values['owner_account'] and row['account_id']==s['character_id']
             and s['health']==100 and s['blood_ml']==5000 and s['life']=='Conscious','SEALED_ORDINARY_HEALTHY_BASELINE')
        need(row.get('kind')=='society-ready' and s['money']==100000 and s['general_xp']==100000 and s['ammunition']==(58 if i==2 else 60) and len(s['items'])==18
             and set(s['skills'])=={'Strength','Endurance','Weapons','Medicine','Repair','Crafting','Gathering','Trading','ArtifactSearch'} and all(x==80000 for x in s['skills'].values()),'EXACT_STOCK_SOCIETY_READY_SYNTHETIC_PREHISTORY_NOT_EARNED_PROGRESS')
        checkpoints[i]=s;credential=n.read_private(n.isolated.run_path(args.run)/f'private/client-{i:02}.json',2048)
        route.actors[i]=e.Actor(route,i,row,credential)
    lock=os.open(n.isolated.run_path(args.run)/'private/.economic-route.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600);fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    try:
        route.live();need(telemetry.sample(time.monotonic())['authoritative_online']==0,'FRESH_ZERO_BEFORE_BOTH_NATIVE')
        n.isolated.private_write(n.isolated.run_path(args.run)/'private/corpse-head088-default-a984fe58-first.once.json',json.dumps({'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'output':str(output)}))
        loop=asyncio.get_running_loop()
        for sig in (signal.SIGINT,signal.SIGTERM):loop.add_signal_handler(sig,route.interrupted.set)
        heartbeat=asyncio.create_task(route.heartbeat())
        try:
            for i in own['boot_order']:
                a=route.actors[i];route.max_online+=1;await a.boot();s=await a.command({'kind':'snapshot'},'initial-owner-healthy-pose');phase.health(s)
                need(s['blood']==5000 and s['owner_public_id']==checkpoints[i]['public_id'] and distance(s['current_position'],checkpoints[i]['position'])<=.5,'COLD_CONTINUE_OWN_SAVED_POSE_POINT5_NO_FALLBACK')
                cam=s.get('owner_aim_projection',{});need(all(type(cam.get(k)) is dict and all(type(cam[k].get(x)) in (int,float) and math.isfinite(cam[k][x]) for x in ('x','y','z')) for k in ('camera_position','camera_forward')),'ACTUAL_OWNER_CAMERA_PROJECTION')
                await a.refresh('sealed-initial-inventory');need(item_core(e.inventory(a.view))==item_core(checkpoints[i]['items'],True) and e.money(a.view)==checkpoints[i]['money'],'INITIAL_ALL_NATIVE_VISIBLE_UID_FIELDS_MONEY')
            phase_result=await phase.run_phase(e,route,proposal,checkpoints,own,geometry,item_core)
            proof.append({'corpse_feed_or_renderer_structured_check':False,'typed_unique_corpse_full_UID_5percentfee_and_frames':'ROOT_REVIEW_REQUIRED','one_new_corrected_head_intent_only':phase_result['fire_attempts']==1,'accepted_shots_prior':2,'global_accepted_cap':3})
        except Exception as error:failure=e.code(error)
        finally:
            route.interrupted.set();heartbeat.cancel();await asyncio.gather(heartbeat,return_exceptions=True)
            stopped=await asyncio.gather(*(a.stop() for a in route.actors.values() if a.active),return_exceptions=True);cleanup=[e.code(x) for x in stopped if isinstance(x,BaseException)]
            for a in route.actors.values():
                if a.client and (a.client.metrics.get('native_exit_code')!=0 or a.client.metrics.get('lease_cleanup_confirmed') is not True):cleanup.append('OWN_NATIVE_CLEANUP_NOT_CONFIRMED_'+str(a.ordinal))
            try:verify()
            except Exception:failure=failure or 'FINAL_SOURCE_FULLAPP_INPUT_DRIFT'
            if time.monotonic()-started>600:failure=failure or 'TOTAL600_WITH_CLEANUP'
            save('binding.json',{'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'inputs':own['input_sha256'],'source_manifest_sha256':args.source_manifest_sha256,'full_source_count':len(sources),'full_app_count':len(files),'runtime_sha256':args.runtime_sha256,'full_build_manifest_sha256':args.client_build_manifest_sha256,'helper_sha256':args.helper_sha256,'canonical_server_build_key':'LinuxARM64r18','operation':op,'additional_intent_plan':own['additional_intent_plan'],'two_miss_typed_before':before_ref,'head088_validation':own['head088_validation'],'phase_ref':own['phase_ref'],'aim_ref':own['aim_ref']})
            if phase_result is not None:save('corpse-evidence.json',phase_result)
            save('summary.json',{'status':'NATIVE_ONE_SHOT_DEAD_FRAMES_ROOT_TYPED_ART_PENDING' if not failure and not cleanup else 'FAILED','failure':failure,'cleanup_errors':cleanup,'elapsed_seconds':time.monotonic()-started,'proof':proof,
                 'actors':[{'ordinal':a.ordinal,'native':a.client.metrics if a.client else None} for a in route.actors.values()], 'new_purchases':0,'script_fire_attempts':phase_result['fire_attempts'] if phase_result else 'SEE_PRIVATE_PROGRESS','medical_actions':0,'corpse_DTO_Count_observed':False,'Root_unique_corpse_typed_proof_pending':True,'all_art_or_T3_PASS':False,'canonical_default_runtime':True,'accepted_shots_prior':2,'new_script_intents_max':1,'global_accepted_cap':3,'original_two_misses_preserved':True})
    finally:fcntl.flock(lock,fcntl.LOCK_UN);os.close(lock)
    print(json.dumps({'status':'FAILED' if failure or cleanup else 'NATIVE_ONE_SHOT_DEAD_FRAMES_ROOT_TYPED_ART_PENDING','output':str(output),'summary_sha256':sha(output/'summary.json')}));return 1 if failure or cleanup else 0


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-owned-qa',action='store_true');p.add_argument('--run',choices=['t3-visual-corpse-s3b-r1'],required=True)
    p.add_argument('--binding-manifest',type=Path,required=True);p.add_argument('--binding-manifest-sha256',required=True);p.add_argument('--driver-sha256',required=True)
    p.add_argument('--client',type=Path,required=True);p.add_argument('--client-sha256',required=True);p.add_argument('--build-key',required=True);p.add_argument('--helper-sha256',required=True)
    for field in ('runtime','source-manifest','client-build-manifest','helper-manifest'):p.add_argument('--'+field,type=Path,required=True);p.add_argument('--'+field+'-sha256',required=True)
    return asyncio.run(run(p.parse_args(),time.monotonic()))


if __name__=='__main__':
    try:raise SystemExit(main())
    except Exception as error:print('CORPSE_VISUAL_REFUSED_'+(str(error) if isinstance(error,ValueError) else type(error).__name__),file=sys.stderr);raise SystemExit(1)
