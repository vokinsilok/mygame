#!/usr/bin/env python3
"""Only guarded ordinary 47/48 clothing visual route; no purchase, medical, weapon or corpse intent."""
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
    need(args.execute_owned_qa and args.run=='t3-r1','EXPLICIT_OWNED_VISUAL_ONLY')
    need(args.binding_manifest.absolute().parent==HERE and re.fullmatch(r'[0-9a-f]{64}',args.binding_manifest_sha256)
         and sha(args.binding_manifest)==args.binding_manifest_sha256,'EXPLICIT_REVIEWED_BINDING')
    own=json.loads(args.binding_manifest.read_text())
    need(sha(Path(__file__))==args.driver_sha256==own['driver_sha256'],'EXPLICIT_REVIEWED_DRIVER')
    need(own.get('execution_ready') is True and own.get('canonical_rebind_pending') is False and own.get('runtime_rebind_pending') is False,'STAGED_NOT_EXECUTABLE_NEW_CANONICAL_PENDING')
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
    e=module('visual_economy',ROOT/'tools/s3/economic-route.py');n=e.native
    metrics=module('visual_metrics',ROOT/'tools/s3/load-metrics.py');phase=module('visual_phase',ROOT/'work/s3-t3-visual-two-client-staged/clothing-phases.py')
    values=n.isolated.load('t3-r1');population=n.read_private(n.isolated.run_path('t3-r1')/'private/population.json');runtime=n.read_private(args.runtime)
    need(values['ready'] is True and population['seeded'] is True and values['run_id']==population['run_id']==runtime['run_id']
         and values['server']==population['server_id']==runtime['server_id'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204
         and not any(k.startswith('qa_') and v for k,v in runtime.items()),'OWNED_DEFAULT_EXISTING_NAMESPACE')
    pre=json.loads((ROOT/outer).read_text())
    need(pre['runtime_path']==str(args.runtime.absolute()) and pre['runtime_sha256']==args.runtime_sha256 and pre['source_manifest_sha256']==args.source_manifest_sha256
         and pre['build_manifest_sha256']==args.client_build_manifest_sha256 and pre['server_game_assembly_sha256']==server['game_assembly_sha256']
         and pre['run_id']==values['run_id'] and pre['server_id']==values['server'] and pre['world_pid']==runtime['world_pid'] and pre['common_pid']==runtime['common_pid']
         and pre['world_log']==runtime['world_log'] and pre['default_fault_trace_off'] is True and pre['source'+str(counts['source_files'])+'_exact'] is True
         and pre['server'+str(counts['server_full_bundle_files'])+'_exact'] is True and pre['authoritative_online_before_native']==0,'ROOT_ACTUAL_SERVER_SOURCE_RUNTIME_OUTER_GUARD')
    await asyncio.to_thread(n.owned_common_preflight,values)
    output=HERE/'runs'/('visual-two-'+uuid.uuid4().hex);n.isolated.private_directory(output.parent,create=True);output.mkdir(mode=0o700)
    def save(name,data):
        raw=json.dumps(data,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'PRIVATE_SUMMARY64K');n.isolated.private_write(output/name,raw)
    args.client=args.client.absolute();args.headless=False;args.probe_metrics_only=False;args.probe_command_limit=600;args.probe_status_interval=.2
    args.route_id='visual-two-'+uuid.uuid4().hex;args.seconds=600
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
    route=Visual();checkpoints={};baseline={};proof=[];failure=None;cleanup=[];phase_result=None
    for i in (47,48):
        cp_path=own['checkpoints'][str(i)];need(cp_path in own['input_sha256'],'EXPLICIT_PINNED_CHECKPOINT_NO_LATEST')
        if i==48:need(own['input_sha256'][cp_path]=='355d8996504515b448fa642b23cbdbb95c27238cb453cac7a07535281bece8cb','FIXED_ACCEPTED_POST_CLINICAL48_BASELINE')
        cp=n.read_private(ROOT/cp_path);s=cp['result']['snapshot'];row=e.find(population['accounts'],lambda r:r.get('ordinal')==i,'FIXED_ROLE')
        need(cp['run_id']==values['run_id'] and cp['server_id']==values['server'] and cp['result']['readonly_inspection'] is True
             and row['world_owner'] is False and row['account_id']!=values['owner_account'] and row['account_id']==s['character_id']
             and s['health']==100 and s['blood_ml']==5000 and s['life']=='Conscious','SEALED_ORDINARY_HEALTHY_BASELINE')
        if i==47:
            anchor_path=own['baseline47_identity_anchor'];need(own['input_sha256'].get(anchor_path)=='f337aab499e599ab87fe6e4aec249746c03c2df174056cc8749328e7f0118d5e','SEALED_HISTORICAL47_IDENTITY_ANCHOR')
            anchor=n.read_private(ROOT/anchor_path)['result']['snapshot']
            need(all(s[k]==anchor[k] for k in ('character_id','body_id','public_id','money','health','life','blood_ml','ammunition'))
                 and sorted(s['items'],key=lambda x:x['uid'])==sorted(anchor['items'],key=lambda x:x['uid']),'EXPLICIT_NEW47_CHECKPOINT_SAME_BODY_ALL_TYPED_ITEMS_WALLET')
        checkpoints[i]=s;credential=n.read_private(n.isolated.run_path('t3-r1')/f'private/client-{i:02}.json',2048)
        route.actors[i]=e.Actor(route,i,row,credential)
    lock=os.open(n.isolated.run_path('t3-r1')/'private/.economic-route.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600);fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    try:
        route.live();need(telemetry.sample(time.monotonic())['authoritative_online']==0,'FRESH_ZERO_BEFORE_BOTH_NATIVE')
        n.isolated.private_write(n.isolated.run_path('t3-r1')/'private/visual-two-clothing-v2-framing-one-attempt.json',json.dumps({'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'output':str(output)}))
        loop=asyncio.get_running_loop()
        for sig in (signal.SIGINT,signal.SIGTERM):loop.add_signal_handler(sig,route.interrupted.set)
        heartbeat=asyncio.create_task(route.heartbeat())
        try:
            for i in (47,48):
                a=route.actors[i];route.max_online+=1;await a.boot();s=await a.command({'kind':'snapshot'},'initial-owner-healthy-pose');phase.health(s)
                need(s['blood']==5000 and s['owner_public_id']==checkpoints[i]['public_id'] and distance(s['current_position'],checkpoints[i]['position'])<=.5,'COLD_CONTINUE_OWN_SAVED_POSE_POINT5_NO_FALLBACK')
                cam=s.get('owner_aim_projection',{});need(all(type(cam.get(k)) is dict and all(type(cam[k].get(x)) in (int,float) and math.isfinite(cam[k][x]) for x in ('x','y','z')) for k in ('camera_position','camera_forward')),'ACTUAL_OWNER_CAMERA_PROJECTION')
                await a.refresh('sealed-initial-inventory');need(item_core(e.inventory(a.view))==item_core(checkpoints[i]['items'],True) and e.money(a.view)==checkpoints[i]['money'],'INITIAL_ALL_NATIVE_VISIBLE_UID_FIELDS_MONEY')
                baseline[i]=phase.fields(e,a)
            for i,points in ((47,((8,2.5),(9,-1),(9,.2))),(48,((8,2.5),(9,5.5),(9,4)))):
                for index,(x,z) in enumerate(points):await route.actors[i].move(x,z,'ordinary-clear-view-'+str(i)+'-'+str(index))
            await asyncio.sleep(.75);route.live()
            parked={i:await route.actors[i].command({'kind':'snapshot'},'actual-distinct-parking') for i in (47,48)}
            for s in parked.values():
                phase.health(s);need(-.1<=s['current_position']['y']<=.45 and distance(s['current_position'],{'x':0,'y':0,'z':6})<=12,'REAL_FREE_GROUND_SAFE_TRADER')
            need(2.5<=distance(parked[47]['current_position'],parked[48]['current_position'])<=5,'TWO_DISTINCT_SAFE_STANCES')
            for i in (47,48):
                camera=parked[i]['owner_aim_projection'];peer=parked[48 if i==47 else 47]['current_position']
                delta=[peer[k]+(1.2 if k=='y' else 0)-camera['camera_position'][k] for k in ('x','y','z')]
                length=math.sqrt(sum(x*x for x in delta));dot=sum(delta[j]*camera['camera_forward'][k] for j,k in enumerate(('x','y','z')))/length
                need(math.isfinite(dot) and dot>=.85,'ACTUAL_OWNER_CAMERA_FACES_PEER_AFTER_ORDINARY_WALK')
                proof.append({'actor':i,'ordinary_camera_peer_dot':dot,'framing_pixels_review_pending':True})
            config={'execution_ready':True,'post_clinical48_reviewed':own['post_clinical48_reviewed'],'new_purchases_allowed':False,
                    'owner_public_ids':{str(i):checkpoints[i]['public_id'] for i in (47,48)},'expected_uids':{str(i):[x['uid'] for x in checkpoints[i]['items']] for i in (47,48)}}
            phase_result=await phase.clothing_phases(e,route,config)
            captures=[x['capture'] for x in phase_result['proof'] if 'capture' in x]
            need(len(captures)==24 and all(c.get('avatar_camera_present') is True and c.get('graphics_device')=='Metal' and type(c.get('focused_at_capture')) is bool for c in captures),'24_ACTUAL_OWNER_CAMERA_METAL_PNGS')
            for i in (47,48):
                a=route.actors[i];await a.refresh('final-complete-old-UID-state');s=await a.command({'kind':'snapshot'},'final-owner-no-injury');phase.health(s)
                need(phase.fields(e,a)==baseline[i] and item_core(e.inventory(a.view))==item_core(checkpoints[i]['items'],True)
                     and e.money(a.view)==checkpoints[i]['money'] and sum(x['quantity'] for x in e.inventory(a.view) if x['template'] in (3,32))==checkpoints[i]['ammunition']
                     and s['clothing_projection']['owner_equipment_flags']==28,'FINAL_UID_SLOTS_FIELDS_MONEY_AMMO_FLAGS28_EXACT')
                proof.append({'actor':i,'same_visible_UID_fields':True,'wallet_ammo_flags28_restored':True,'final_position':s['current_position'],'persistent_bodyID_and_Origin_typed_after':'ROOT_REQUIRED'})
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
            if phase_result is not None:save('clothing-evidence.json',phase_result)
            save('summary.json',{'status':'NATIVE_CLOTHING_TYPED_ART_REVIEW_PENDING' if not failure and not cleanup else 'FAILED','failure':failure,'cleanup_errors':cleanup,'elapsed_seconds':time.monotonic()-started,'proof':proof,
                 'actors':[{'ordinal':a.ordinal,'native':a.client.metrics if a.client else None} for a in route.actors.values()], 'new_purchases':0,'new_shots':0,'medical_actions':0,'new_corpses':0,'armor_helmet_corpse':'SEPARATE_PENDING_GATES','all_art_or_T3_PASS':False})
    finally:fcntl.flock(lock,fcntl.LOCK_UN);os.close(lock)
    print(json.dumps({'status':'FAILED' if failure or cleanup else 'NATIVE_CLOTHING_TYPED_ART_REVIEW_PENDING','output':str(output),'summary_sha256':sha(output/'summary.json')}));return 1 if failure or cleanup else 0


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-owned-qa',action='store_true');p.add_argument('--run',choices=['t3-r1'],required=True)
    p.add_argument('--binding-manifest',type=Path,required=True);p.add_argument('--binding-manifest-sha256',required=True);p.add_argument('--driver-sha256',required=True)
    p.add_argument('--client',type=Path,required=True);p.add_argument('--client-sha256',required=True);p.add_argument('--build-key',required=True);p.add_argument('--helper-sha256',required=True)
    for field in ('runtime','source-manifest','client-build-manifest','helper-manifest'):p.add_argument('--'+field,type=Path,required=True);p.add_argument('--'+field+'-sha256',required=True)
    return asyncio.run(run(p.parse_args(),time.monotonic()))


if __name__=='__main__':
    try:raise SystemExit(main())
    except Exception as error:print('VISUAL_TWO_REFUSED_'+(str(error) if isinstance(error,ValueError) else type(error).__name__),file=sys.stderr);raise SystemExit(1)
