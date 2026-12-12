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
    e=module('corpse_economy',ROOT/'tools/s3/economic-route.py');n=e.native
    metrics=module('corpse_metrics',ROOT/'tools/s3/load-metrics.py');phase=module('corpse_phase',ROOT/'work/s3-t3-corpse-visual-staged/runner/corpse-phase-v2.py')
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
        n.isolated.private_write(n.isolated.run_path(args.run)/'private/corpse-visual-v1-first-only.json',json.dumps({'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'output':str(output)}))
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
