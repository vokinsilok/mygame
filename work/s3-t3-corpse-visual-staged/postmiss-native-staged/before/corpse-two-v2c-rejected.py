#!/usr/bin/env python3
"""Only fresh corpse visual namespace ordinary2/3: one guarded fire maximum, no reset/respawn/loot."""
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
    need(own.get('fresh_namespace_reviewed') is True and own.get('static_geometry_reviewed') is True,'FRESH_NAMESPACE_AND_ACTUAL_STATIC_GEOMETRY_REQUIRED')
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
    need(args.client.absolute()==tree/build['executable'] and args.client_sha256==build['executable_sha256'],'EXACT_CLIENT_EXECUTABLE')
    pins[args.client.absolute()]=args.client_sha256;pins[tree.parent/'s3-build.json']=build['marker_sha256']
    witness=own['compile_witness'];outer=own['server_preflight'];need(witness in own['input_sha256'] and outer in own['input_sha256'],'PINNED_COMPILE_AND_SERVER_OUTER_GUARDS')
    def verify():
        need(all(sha(p)==h for p,h in pins.items()),'SOURCE_INPUT_RUNTIME_DRIFT')
        entries=list(tree.rglob('*'));need(not any(p.is_symlink() for p in entries),'APP_SYMLINK_REJECTED')
        need({str(p.relative_to(tree)):sha(p) for p in entries if p.is_file()}==files,'FULL_CLIENT_INVENTORY_DRIFT')
    verify();compiled=json.loads((ROOT/witness).read_text())
    need(compiled['build_exit_code']==0 and compiled['sources_unchanged'] is True and compiled['source_files']==counts['source_files']
         and compiled['full_bundle_files']==counts['full_bundle_files'] and compiled['source_flat_pins_sha256']==args.source_manifest_sha256
         and compiled['build_manifest_sha256']==args.client_build_manifest_sha256,'ACTUAL_COHERENT_COMPILE_WITNESS')
    server=own['server_reference'];server_build=builds['builds'][server['build_key']]
    need(len(server_build['files'])==counts['server_full_bundle_files'] and server_build['files'].get(server['game_assembly_relative_path'])==server['game_assembly_sha256'],'EXPLICIT_SERVER_FULL_BUNDLE_REFERENCE')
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
    def sealed_preshoot(ref):
        path=Path(ref['path']);need(path.is_absolute() and path.is_relative_to(ROOT) and own['input_sha256'].get(str(path.relative_to(ROOT)))==ref['sha256'] and sha(path)==ref['sha256'],'PINNED_PRESHOOT_ACTUAL_EVIDENCE');return json.loads(path.read_text())
    need(own.get('linked_preshoot_boot_only_continuation_reviewed') is True,'ONE_PRESHOOT_CONTINUATION_REVIEW_REQUIRED')
    link_ref=own['preshoot_link'];need(link_ref['path']==str(HERE/'current-preshoot-saved-link.json') and link_ref['sha256']=='fedd9457d856412162ebf3a5497072c43704417b9e1a42054aed659ee9c24991','EXACT_OBSERVED_SAVEDHEIGHT_LINK_NO_GENERAL_DRIFT')
    linked=sealed_preshoot(link_ref);need(linked['purpose']=='devgame-s3-root-corpse-pre-shot-boot-only-current-saved-link-v1' and linked['reset_seed_heal_position_force'] is False,'REAL_LINK_NO_FORCED_STATE')
    need(linked['old_failure']['sha256']=='9ac33d38b032bdd19c22cdfc2ae0108056a70cc1d02689f7608d8109cb675842' and linked['old_index']['sha256']=='10963af4e649d2be592ae7713eaa03bb6dae0bde4253e78f016c4b89ce5ce856','EXACT_FIRST_COLD_FAILURE_INDEX')
    prior=sealed_preshoot(linked['old_failure']);index=sealed_preshoot(linked['old_index']);prior_case=Path(linked['old_failure']['path']).parent
    need(prior['status']=='FAILED' and prior['failure']=='COLD_CONTINUE_OWN_SAVED_POSE_POINT5_NO_FALLBACK' and prior['cleanup_errors']==[] and prior['new_purchases']==prior['medical_actions']==0 and sorted(a['ordinal'] for a in prior['actors'])==[2,3] and all(a['native']['native_exit_code']==0 and a['native']['lease_cleanup_confirmed'] is True for a in prior['actors']),'ONLY_PREPHASE_COLD_HEIGHT_FAILURE_TWO_CLEAN_LEASES')
    prior_binding=sealed_preshoot(own['preshoot_prior_binding']);need(own['preshoot_prior_binding']['sha256']=='62976cbaa69c9a588f094de2a18dc62518dd380c98846a66cead9e834cf90cdf' and prior_binding['driver_sha256']=='b44e40724fbbe16e10a073d4bb119fb9bb555622800a5996c680876c0468bf36' and prior_binding['source_manifest_sha256']==args.source_manifest_sha256 and prior_binding['full_source_count']==459 and prior_binding['full_app_count']==311,'PRIOR_SAME_SOURCE459_APP311_BOOT_CASE')
    old_marker=sealed_preshoot(own['preshoot_original_first_marker']);need(old_marker['driver_sha256']==prior_binding['driver_sha256'] and old_marker['binding_sha256']==prior_binding['binding_sha256'] and old_marker['output']==str(prior_case),'PRESERVED_ORIGINAL_FIRST_ONLY_MARKER')
    labels=[('boot','snapshot'),('arrival-continue','arrival'),('arrival-avatar-ready-2','snapshot'),('close-initial-menu','menu'),('initial-view-4','request'),('initial-owner-healthy-pose','snapshot'),('sealed-initial-inventory-view-6','request')]
    need([(x['ordinal'],x['label'],x['kind']) for x in index]==[(i,label,kind) for i,n in ((3,7),(2,6)) for label,kind in labels[:n]] and len(linked['all13_steps_sha256'])==13 and set(linked['all13_steps_sha256'])=={x['evidence'] for x in index},'EXACT13_BOOT_ONLY_NO_MOVE_DRAW_MEDICAL_FIRE_COMMANDS')
    need([x['ordinal'] for x in linked['actors']]==[2,3],'LINKED_FIXED_TWO_ROLES');original_owners={}
    for actor in linked['actors']:
        i=actor['ordinal'];old=sealed_preshoot(actor['old_checkpoint'])['result']['snapshot'];current=sealed_preshoot(actor['current_checkpoint'])['result']['snapshot'];actual=sealed_preshoot(actor['actual_native_healthy_snapshot']);original_owners[i]=old['public_id']
        need(old.keys()==current.keys(),'HISTORICAL_SAVEDHEIGHT_LINK_KEYS_UNCHANGED')
        diff={k:{'before':old[k],'after':current[k]} for k in old if old[k]!=current[k]};need(diff==actor['exact_observed_drift'] and set(diff)=={'position','hunger','thirst','fatigue'} and actor['all_other_snapshot_fields_deep_equal'] is True,'ONLY_PINNED_OBSERVED_POSITION_NUTRITION_VALUES_ALL_OTHER_FIELDS_EXACT')
        medical=actual['medical'];need(actual['owner_public_id']==current['public_id'] and actual['life']==0 and actual['blood']==5000 and actual['shots']==0 and actual['sleeping'] is False and medical['body_health']==[40,100,80,60,60,80,80] and medical['body_bleeding']==[0]*7 and medical['shock']==medical['pain']==medical['fractures']==medical['stabilized_fractures']==0,'ACTUAL_PRIOR_OWNER_FULL_HEALTH_NO_WOUNDS_NO_SHOTS')
        need(current['position']['x']==old['position']['x']==actual['current_position']['x'] and current['position']['z']==old['position']['z']==actual['current_position']['z'] and abs(current['position']['y']-actual['current_position']['y'])<=1e-6,'ACTUAL_SAVED_Y_LINK_ONLY_JSON_FLOAT_SPELLING_NOT_POSE_TOLERANCE')
    for row in index:
        sample=sealed_preshoot({'path':row['evidence'],'sha256':linked['all13_steps_sha256'][row['evidence']]});need(sample['complete'] is True and sample['ready'] is True and sample['shots']==0 and sample['owner_public_id']==original_owners[row['ordinal']] and sample['status']==row['status'],'ALL13_FRESH_REAL_OWNER_BOOT_PACKETS_ZERO_SHOTS')
        if row['kind']=='request':need(sample['response'].get('error')=='' and sample['response']['operation']==row['operation'] and sample['response']['self']['publicId']==sample['owner_public_id'],'ACTUAL_READONLY_BOOT_VIEW_RESPONSES')
    opening=linked['opening_typed_before'];need(opening['sha256']=='71a16a6c0d7300f95ce5f6e182f1f03ba4bcf1de1701030f5111a65d246f3402' and own['typed_before']==str(Path(opening['path']).relative_to(ROOT)) and own['input_sha256'][own['typed_before']]==opening['sha256'],'HISTORICAL_OPENING_BEFORE_PRESERVED_NOT_RESEEDED');sealed_preshoot(opening);sealed_preshoot(linked['new_world_inspect'])
    need(own.get('explicit_rejected_successor_reviewed') is True,'EXPLICIT_ONE_REJECTED_INTENT_SUCCESSOR_REVIEW_REQUIRED')
    rejected_ref=own['rejected_link'];need(rejected_ref['path']==str(HERE/'current-rejected-fire-saved-link.json') and rejected_ref['sha256']=='67e93b6c5a76374278cbcae923e03538e0709c6a942259d0e26eed0ece8e4009','EXACT_POST_REJECTION_ROOT_LINK')
    rejected=sealed_preshoot(rejected_ref);need(rejected['purpose']=='devgame-s3-root-corpse-explicit-rejected-fire-current-saved-link-v1' and rejected['prior_preshoot_link']==link_ref and rejected['reset_seed_heal_position_force'] is False and rejected['old_intent_explicitly_rejected_no_commit'] is True and rejected['actual_accepted_shots_so_far']==0,'ONLY_PROVEN_REJECTED_ZERO_COMMITTED_SHOT_EXCEPTION')
    for k,h in {'old_failure':'d9d6f52a275aa39c2726a97c5bc1498036f81d94aca5e3b70752be07f7ba1b7c','old_index':'d70ea4f9a7de4230ab0c5e430268b16138fdcc3dadb6704083c76fb4cb5d4e56','old_progress':'68905f144a438b45c90d40dd5b002e9f36706bec957ea3a9ca488b610db94c0b','old_binding':'11d13cea311198ea661afa0fb42a6bcc16a34f0f3a5ccd99aa970bd4942d1c2a','old_rejected_fire_step':'e09b506c1647e811d6a38e7ec1e94110037b4ac35872aacffe99f0ea776639b5','preserved_old_fire_marker':'abee3e211613a64fd6f0429550bb01a83fe4c6415eb2618f7c15a0f368caf4d3','actual_no_commit_readonly':'fdcd0045bc2491853792654e67241ffc6ee8f8a58c6ae08b6f0378270a8c08d1'}.items():need(rejected[k]['sha256']==h,'EXACT_REJECTED_CASE_SOURCE_AND_RECEIPT_PINS')
    previous=sealed_preshoot(rejected['old_failure']);progress=sealed_preshoot(rejected['old_progress']);old_index=sealed_preshoot(rejected['old_index']);previous_binding=sealed_preshoot(rejected['old_binding']);rejected_case=Path(rejected['old_failure']['path']).parent
    need(previous['status']=='FAILED' and previous['failure']=='ACTUAL_OWNER_NV_ONE_SHOT_COMMIT_NOT_WIRE_HIT_ACK' and previous['cleanup_errors']==[] and previous['new_purchases']==previous['medical_actions']==0 and previous['elapsed_seconds']<=600 and sorted(a['ordinal'] for a in previous['actors'])==[2,3] and all(a['native']['native_exit_code']==0 and a['native']['lease_cleanup_confirmed'] is True for a in previous['actors']),'AUTHENTIC_FAILED_REJECTION_TWO_CLEAN_LEASES')
    old_op=rejected['old_fire_operation'];need(old_op=='8f07a50b-a72a-5b05-8d69-97756eecd76b' and rejected['old_damage_operation']=='96ea85f4-646a-9e1f-ac3b-a2a98cb3cc7a','EXACT_REJECTED_FIRE_AND_DERIVED_TARGET_DAMAGE_OPERATIONS')
    need(progress['fire_operation']==old_op and progress['fire_attempts']==1 and progress['fire_outcome_uncertain'] is True and progress['shot_commit_observed'] is False and progress['victim_dead_observed'] is False and progress['proof']==[] and progress['frames']==[],'OLD_UNCERTAINTY_AND_ATTEMPT_REMAIN_AUTHENTIC_NOT_SUCCESS')
    need(previous_binding['driver_sha256']=='5505c1930017e7cd29071dc9bd954222abeeff05c43dcc14702aa9f51a7e692a' and previous_binding['source_manifest_sha256']==args.source_manifest_sha256 and previous_binding['full_source_count']==459 and previous_binding['full_app_count']==311,'REJECTED_CASE_SAME_SOURCE459_APP311')
    need(own['preserved_rejected_case_marker']=={'path':str(ROOT/'work/s3-t3-stand/stands/t3-visual-corpse-s3b-r1/private/corpse-visual-v1-preshoot-savedheight-continuation.once.json'),'sha256':'c98efe69db2baff2b1237ae87a3a552932e5f8acd4e200f4db0a8e66af4e80e1'},'EXACT_OLD_PRESHOOT_MARKER_REFERENCE')
    previous_marker=sealed_preshoot(own['preserved_rejected_case_marker']);need(previous_marker['driver_sha256']==previous_binding['driver_sha256'] and previous_marker['binding_sha256']==previous_binding['binding_sha256'] and previous_marker['output']==str(rejected_case),'OLD_PRESHOOT_FIRST_MARKER_PRESERVED')
    sample=sealed_preshoot(rejected['old_rejected_fire_step']);response=sample['response'];need(sample['complete'] is True and sample['ready'] is True and sample['status']=='fire_commit_rejected' and sample['owner_public_id']==original_owners[2] and sample['last_weapon_operation']==old_op and sample['last_weapon_result']==2 and sample['shots']==0 and response=={'operation':old_op,'shot_commit_observed':False,'owner_NV_observed':True,'owner_NV_result':2,'ack_observed':False},'EXPLICIT_REAL_OWNER_NV_REJECTION_NOT_ACK_OR_COMMIT')
    fire_rows=[r for r in old_index if r['kind']=='fire'];need(len(old_index)==52 and len(fire_rows)==1 and fire_rows[0]['ordinal']==2 and fire_rows[0]['label']=='ONE-real-ordinary-fire' and fire_rows[0]['operation']==old_op and fire_rows[0]['evidence']==rejected['old_rejected_fire_step']['path'] and {r['kind'] for r in old_index}<={'snapshot','arrival','menu','request','move','fire'},'ONE_OLD_REJECTED_INTENT_NO_OTHER_ACTIONS')
    for row in old_index:
        path=Path(row['evidence']);sample=sealed_preshoot({'path':str(path),'sha256':own['input_sha256'][str(path.relative_to(ROOT))]});medical=sample['medical'];need(sample['ready'] is True and sample['complete'] is True and sample['status']==row['status'] and sample['owner_public_id']==original_owners[row['ordinal']] and sample['shots']==0 and sample['life']==0 and sample['blood']==5000 and medical['body_health']==[40,100,80,60,60,80,80] and medical['body_bleeding']==[0]*7 and medical['shock']==medical['pain']==medical['fractures']==medical['stabilized_fractures']==0,'ALL52_OLD_REAL_PACKETS_ZERO_SHOTS_FULL_HEALTH')
    marker=sealed_preshoot(rejected['preserved_old_fire_marker']);need(marker=={'operation':old_op,'output':str(rejected_case)},'ORIGINAL_FIRE_MARKER_RETAINED_NO_DELETE_OR_REPLAY')
    ro=sealed_preshoot(rejected['actual_no_commit_readonly']);need(ro['default_transaction_read_only']==ro['transaction_read_only']=='on' and ro['isolation']=='repeatable read' and ro['rollback_completed'] is True and ro['database']==ro['role']=='s3qa_'+own['run_id']+'_world' and ro['marker']=={'purpose':'devgame-s3-qa-v1','run_id':str(uuid.UUID(own['run_id'])),'server_id':own['server_id'],'database_kind':'world'} and ro['old_fire_operation']==old_op and ro['old_damage_operation']==rejected['old_damage_operation'] and ro['matching_receipts']==0 and ro['corpse_entities_count']==0,'ROOT_ACTUAL_READONLY_RR_ROLLBACK_NO_FIRE_DAMAGE_RECEIPTS_OR_CORPSES')
    need([a['ordinal'] for a in rejected['actors']]==[2,3] and rejected['opening_typed_before']==opening,'SAME_TWO_ROLES_AND_ORIGINAL_OPENING_BEFORE')
    for actor,historical in zip(rejected['actors'],linked['actors']):
        need(actor['old_checkpoint']==historical['current_checkpoint'],'CURRENT_CHAIN_STARTS_AT_PREVIOUS_ACTUAL_DURABLE_CHECKPOINT')
        old=sealed_preshoot(actor['old_checkpoint'])['result']['snapshot'];current=sealed_preshoot(actor['current_checkpoint'])['result']['snapshot'];need(own['checkpoints'][str(actor['ordinal'])]==str(Path(actor['current_checkpoint']['path']).relative_to(ROOT)) and old.keys()==current.keys(),'EXACT_CURRENT_POST_REJECT_CHECKPOINT_NO_LATEST')
        diff={k:{'before':old[k],'after':current[k]} for k in old if old[k]!=current[k]};need(diff==actor['exact_observed_drift'] and set(diff)=={'position','hunger','thirst','fatigue'} and actor['all_other_snapshot_fields_deep_equal'] is True,'ONLY_EXACT_POST_REJECT_POSITION_NUTRITION_NO_BODY_UID_MONEY_XP_HEALTH_AMMO_WEAR_DRIFT')
    sealed_preshoot(rejected['new_world_inspect']);new_fire_marker=ROOT/'work/s3-t3-stand/stands/t3-visual-corpse-s3b-r1/private/corpse-single-fire-v3-after-explicit-rejection.once.json';need(not new_fire_marker.exists() and not new_fire_marker.is_symlink(),'NEW_FIRST_ONLY_INTENT_MARKER_ABSENT_AFTER_PROVEN_ZERO_COMMITTED_SHOTS')
    e=module('corpse_economy',ROOT/'tools/s3/economic-route.py');n=e.native
    metrics=module('corpse_metrics',ROOT/'tools/s3/load-metrics.py');phase=module('corpse_phase',ROOT/'work/s3-t3-corpse-visual-staged/runner/corpse-phase-v3-rejected.py')
    proposal=module('corpse_aim_proposal',ROOT/'work/s3-t3-corpse-visual-staged/aim-proposal.py')
    values=n.isolated.load(args.run);population=n.read_private(n.isolated.run_path(args.run)/'private/population.json');runtime=n.read_private(args.runtime)
    need(values['ready'] is True and population['seeded'] is True and values['run_id']==population['run_id']==runtime['run_id']
         and values['server']==population['server_id']==runtime['server_id'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204
         and not any(k.startswith('qa_') and v for k,v in runtime.items()),'OWNED_DEFAULT_EXISTING_NAMESPACE')
    need(values['run']==args.run and values['initial_profile']==population['initial_profile']=='baseline' and not values.get('sustain_supplies') and not population.get('sustain_supplies')
         and len(population['accounts'])==50 and values['run_id']==own['run_id'] and values['server']==own['server_id'],'EXPLICIT_FRESH_BASELINE50_NO_LOAD_CALENDAR_OR_OLD_CLINICAL')
    before=own['typed_before'];need(before in own['input_sha256'],'ROOT_TYPED_FRESH_ZERO_CORPSE_BEFORE_REQUIRED')
    fresh=json.loads((ROOT/before).read_text());need(fresh['run_id']==values['run_id'] and fresh['server_id']==values['server'] and fresh['corpse_entities_count']==0
         and fresh.get('baseline_kind')=='society-ready' and fresh.get('opening_profile_verified') is True and fresh['readonly_startup'] is True and fresh['transaction_read_only']=='on' and fresh['default_transaction_read_only']=='on','ACTUAL_ROOT_READONLY_BEFORE_NO_EXISTING_CORPSE')
    pre=json.loads((ROOT/outer).read_text())
    need(pre['runtime_path']==str(args.runtime.absolute()) and pre['runtime_sha256']==args.runtime_sha256 and pre['source_manifest_sha256']==args.source_manifest_sha256
         and pre['build_manifest_sha256']==args.client_build_manifest_sha256 and pre['server_game_assembly_sha256']==server['game_assembly_sha256']
         and pre['run_id']==values['run_id'] and pre['server_id']==values['server'] and pre['world_pid']==runtime['world_pid'] and pre['common_pid']==runtime['common_pid']
         and pre['world_log']==runtime['world_log'] and pre['default_fault_trace_off'] is True and pre['source'+str(counts['source_files'])+'_exact'] is True
         and pre['server'+str(counts['server_full_bundle_files'])+'_exact'] is True and pre['authoritative_online_before_native']==0,'ROOT_ACTUAL_SERVER_SOURCE_RUNTIME_OUTER_GUARD')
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
        need(row.get('kind')=='society-ready' and s['money']==100000 and s['general_xp']==100000 and s['ammunition']==60 and len(s['items'])==18
             and set(s['skills'])=={'Strength','Endurance','Weapons','Medicine','Repair','Crafting','Gathering','Trading','ArtifactSearch'} and all(x==80000 for x in s['skills'].values()),'EXACT_STOCK_SOCIETY_READY_SYNTHETIC_PREHISTORY_NOT_EARNED_PROGRESS')
        checkpoints[i]=s;credential=n.read_private(n.isolated.run_path(args.run)/f'private/client-{i:02}.json',2048)
        route.actors[i]=e.Actor(route,i,row,credential)
    lock=os.open(n.isolated.run_path(args.run)/'private/.economic-route.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600);fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    try:
        route.live();need(telemetry.sample(time.monotonic())['authoritative_online']==0,'FRESH_ZERO_BEFORE_BOTH_NATIVE')
        n.isolated.private_write(n.isolated.run_path(args.run)/'private/corpse-visual-v3-after-explicit-rejection.once.json',json.dumps({'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'output':str(output)}))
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
            proof.append({'corpse_feed_or_renderer_structured_check':False,'typed_unique_corpse_full_UID_5percentfee_and_frames':'ROOT_REVIEW_REQUIRED','one_real_fire_only':phase_result['fire_attempts']==1})
        except Exception as error:failure=e.code(error)
        finally:
            route.interrupted.set();heartbeat.cancel();await asyncio.gather(heartbeat,return_exceptions=True)
            stopped=await asyncio.gather(*(a.stop() for a in route.actors.values() if a.active),return_exceptions=True);cleanup=[e.code(x) for x in stopped if isinstance(x,BaseException)]
            for a in route.actors.values():
                if a.client and (a.client.metrics.get('native_exit_code')!=0 or a.client.metrics.get('lease_cleanup_confirmed') is not True):cleanup.append('OWN_NATIVE_CLEANUP_NOT_CONFIRMED_'+str(a.ordinal))
            try:verify()
            except Exception:failure=failure or 'FINAL_SOURCE_FULLAPP_INPUT_DRIFT'
            if time.monotonic()-started>600:failure=failure or 'TOTAL600_WITH_CLEANUP'
            save('binding.json',{'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'inputs':own['input_sha256'],'source_manifest_sha256':args.source_manifest_sha256,'full_source_count':len(sources),'full_app_count':len(files),'runtime_sha256':args.runtime_sha256,'full_build_manifest_sha256':args.client_build_manifest_sha256,'helper_sha256':args.helper_sha256})
            if phase_result is not None:save('corpse-evidence.json',phase_result)
            save('summary.json',{'status':'NATIVE_ONE_SHOT_DEAD_FRAMES_ROOT_TYPED_ART_PENDING' if not failure and not cleanup else 'FAILED','failure':failure,'cleanup_errors':cleanup,'elapsed_seconds':time.monotonic()-started,'proof':proof,
                 'actors':[{'ordinal':a.ordinal,'native':a.client.metrics if a.client else None} for a in route.actors.values()], 'new_purchases':0,'script_fire_attempts':phase_result['fire_attempts'] if phase_result else 'SEE_PRIVATE_PROGRESS','medical_actions':0,'corpse_DTO_Count_observed':False,'Root_unique_corpse_typed_proof_pending':True,'all_art_or_T3_PASS':False})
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
