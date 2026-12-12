#!/usr/bin/env python3
"""Addressed neck/head47 front+side with observer48, existing helmet and optional idle Medkit."""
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
    need(args.execute_owned_qa and args.run=='t3-r1','EXPLICIT_OWNED_NECK_V4_ONLY')
    need(args.binding_manifest.absolute().parent==HERE and re.fullmatch(r'[0-9a-f]{64}',args.binding_manifest_sha256) and sha(args.binding_manifest)==args.binding_manifest_sha256,'EXPLICIT_REVIEWED_BINDING')
    own=json.loads(args.binding_manifest.read_text())
    need(sha(Path(__file__))==args.driver_sha256==own['driver_sha256'],'EXPLICIT_REVIEWED_DRIVER')
    need(own.get('execution_ready') is True and own.get('canonical_rebind_pending') is False and own.get('runtime_rebind_pending') is False,'PENDING_NEW_CANDIDATE_RUNTIME_CHECKPOINTS')
    need(own.get('source_package_accepted') is True and own.get('authorized_new_purchases')==0 and type(own.get('capture_optional_Medkit')) is bool,'SOURCE_ACCEPTED_TWO_ACTORS_NECK_ONLY_OPTIONAL_MEDKIT')
    need(set(own['checkpoints'])==set(own['identity_anchors'])=={'47','48'} and set(own['closeup_routes'])=={'subject','observer_relative_offsets','visual_front_offset_degrees','side_offset_degrees'} and isinstance(own['closeup_routes']['subject'],list) and own['closeup_routes']['observer_relative_offsets']==[3,1.5] and type(own['closeup_routes']['visual_front_offset_degrees']) is int and own['closeup_routes']['visual_front_offset_degrees']==0 and type(own['closeup_routes']['side_offset_degrees']) is int and own['closeup_routes']['side_offset_degrees'] in (-90,90),'FIXED_ROLES_AND_EXPLICIT_CLOSEUP_ROUTES')
    need(type(own['manual_focus_seconds']) in (int,float) and math.isfinite(own['manual_focus_seconds']) and 0<=own['manual_focus_seconds']<=10,'REVIEWED_MANUAL_FOCUS_MAX10')
    prior=own['prior_core34'];need(set(prior)=={'summary','durable_guard'} and all(p in own['input_sha256'] for p in prior.values()),'PINNED_CLOSED_CORE34_NATIVE_TYPED_CARRY')
    need(own['input_sha256'][prior['summary']]=='d554427545d2d527a243d99b94cfcc78da87213901c14441aa88bf8ddfda1164' and own['input_sha256'][prior['durable_guard']]=='ff43fddbf9a519b678359d6eada99d8df8a9de487ffc004dbf9d1d965101cf83','EXACT_CORE34_SUCCESS_AND_DURABLE_RESTORATION')
    prior_native=json.loads((ROOT/prior['summary']).read_text());prior_guard=json.loads((ROOT/prior['durable_guard']).read_text())
    need(prior_native['status']=='NATIVE_HEAD_FOUR_HELD_RESTORED_TYPED_HUMAN_AND_REPAIRKIT_PENDING' and prior_native['failure'] is None and prior_native['cleanup_errors']==[] and {a['ordinal'] for a in prior_native['actors']}=={47,48} and all(a['native']['native_exit_code']==0 and a['native']['lease_cleanup_confirmed'] is True for a in prior_native['actors']),'AUTHENTIC_CORE34_TWO_CLEAN_NO_LAUNDERED_FAIL')
    need(prior_guard['status']=='CORE_NATIVE_COMPLETE_AND_PRODUCTION_SNAPSHOT_CUSTODY_RESTORED_VISUAL_HOLD_NECK_GAP' and prior_guard['native_summary']['sha256']==own['input_sha256'][prior['summary']] and prior_guard['new_purchase_fire_Use_Save']==0 and prior_guard['four_held_images_captured'] is True and all(a['all_UIDs_13itemfields_Origin_floatbits_slots_money_ammo_XP_body_exact'] is True for a in prior_guard['actors']),'CORE34_FULL37_CUSTODY_CARRY_HEAD_GAP_RETAINED')
    counts=own['expected_counts'];need(all(type(counts.get(k)) is int and counts[k]>0 for k in ('source_files','full_bundle_files','server_full_bundle_files')),'ACTUAL_REVIEWED_COUNTS')
    need(type(own['build_key']) is str and args.build_key==own['build_key'],'EXACT_ACTUAL_BUILD_KEY')
    pins={}
    for p,h in own['input_sha256'].items():
        need(not Path(p).is_absolute() and '..' not in Path(p).parts and re.fullmatch(r'[0-9a-f]{64}',h),'RELATIVE_PINNED_INPUT');pins[ROOT/p]=h
    pins[args.binding_manifest.absolute()]=args.binding_manifest_sha256;pins[Path(__file__)]=args.driver_sha256
    for field in ('runtime','source_manifest','client_build_manifest','helper_manifest'):
        p=getattr(args,field).absolute();h=getattr(args,field+'_sha256')
        need(re.fullmatch(r'[0-9a-f]{64}',h) and str(p)==own['actual_binding'][field]['path'] and h==own['actual_binding'][field]['sha256'],'EXACT_ROOT_ACTUAL_BINDING')
        need(p not in pins or pins[p]==h,'INPUT_PIN_CONFLICT');pins[p]=h
    sources=json.loads(args.source_manifest.read_text());need(type(sources) is dict and len(sources)==counts['source_files'],'FULL_FLAT_SOURCE_COUNT')
    for p,h in sources.items():
        need(not Path(p).is_absolute() and '..' not in Path(p).parts and re.fullmatch(r'[0-9a-f]{64}',h),'SOURCE_SCOPE')
        p=ROOT/p;need(p not in pins or pins[p]==h,'SOURCE_PIN_CONFLICT');pins[p]=h
    need(args.helper_sha256==own['required_helper_sha256']==sources.get(own['helper_target']),'ACTUAL_COMPILED_UNCHANGED_FULLSNAP_HELPER')
    builds=json.loads(args.client_build_manifest.read_text());build=builds['builds'][args.build_key]
    need(builds['profile']=='s3.0.0-dev' and builds['ngo']==204 and builds['character_format']==6 and builds['corpse_format']==3 and builds['source_flat_pins_sha256']==args.source_manifest_sha256,'COHERENT_BUILD_SOURCE_PROTOCOL')
    tree=Path(build['path']);files=build['files'];need(tree.is_absolute() and len(files)==counts['full_bundle_files'],'EXACT_FULL_APP_COUNT')
    need(args.client.absolute()==tree/build['executable'] and args.client_sha256==build['executable_sha256'],'EXACT_CLIENT_EXECUTABLE')
    pins[args.client.absolute()]=args.client_sha256;pins[tree.parent/'s3-build.json']=build['marker_sha256']
    witness=own['compile_witness'];outer=own['server_preflight'];need(witness in own['input_sha256'] and outer in own['input_sha256'],'PINNED_COMPILE_AND_DEFAULT_SERVER_OUTER_GUARD')
    server=own['server_reference'];server_build=builds['builds'][server['build_key']];server_tree=Path(server_build['path'])
    need(len(server_build['files'])==counts['server_full_bundle_files'] and server_build['files'].get(server['game_assembly_relative_path'])==server['game_assembly_sha256'],'EXACT_COHERENT_SERVER_GA_REFERENCE')
    pins[server_tree/'s3-build.json']=server_build['marker_sha256']
    def verify():
        need(all(sha(p)==h for p,h in pins.items()),'SOURCE_INPUT_RUNTIME_DRIFT')
        for root,expected in ((tree,files),(server_tree,server_build['files'])):
            entries=list(root.rglob('*'));need(not any(p.is_symlink() for p in entries),'BUNDLE_SYMLINK_REJECTED')
            need({str(p.relative_to(root)):sha(p) for p in entries if p.is_file()}==expected,'FULL_CLIENT_SERVER_INVENTORY_DRIFT')
    verify();compiled=json.loads((ROOT/witness).read_text())
    need(compiled['build_exit_code']==compiled['windows_build_exit_code']==compiled['linux_build_exit_code']==0 and compiled['sources_unchanged'] is True and compiled['source_files']==counts['source_files'] and compiled['full_bundle_files']==counts['full_bundle_files'] and compiled['source_flat_pins_sha256']==args.source_manifest_sha256 and compiled['build_manifest_sha256']==args.client_build_manifest_sha256,'ACTUAL_THREE_TARGET_COMPILE_WITNESS')
    e=module('head_hands_economy',ROOT/'tools/s3/economic-route.py');n=e.native
    startup={'events':[],'counts':{}}
    def note(client,kind,**fields):
        key=str(client.account)+':'+kind;startup['counts'][key]=startup['counts'].get(key,0)+1
        if kind not in ('in:pong','in:ping','out:pong','out:ping') or startup['counts'][key]<=3:
            if len(startup['events'])<100:startup['events'].append({'account':client.account,'kind':kind,'elapsed':time.monotonic()-started,**fields})
        raw=json.dumps(startup,allow_nan=False);need(len(raw.encode())<=65536,'STARTUP_TIMELINE64K');temp=HERE/'.startup-taper-events.tmp';temp.write_text(raw);os.chmod(temp,0o600);os.replace(temp,HERE/'startup-taper-events.json')
    class ObservedNative(e.GuardedNative):
        def __init__(self,*args,**kwargs):
            super().__init__(*args,**kwargs)
            self.bootstrap_started=None
            self.first_valid_response_at=None
            self.startup_expired=False
        async def send(self,**packet):
            if packet.get('kind')=='bootstrap':
                need(self.bootstrap_started is None,'BOOTSTRAP_ONCE')
                self.bootstrap_started=time.monotonic()
            note(self,'out:'+str(packet.get('kind')));return await super().send(**packet)
        async def http(self,path,body=None):
            begin=time.monotonic();note(self,'http-begin:'+path)
            result=await super().http(path,body);note(self,'http-end:'+path,seconds=time.monotonic()-begin);return result
        async def read(self):
            original=self.proc.stdout.readline
            async def line():
                value=await original()
                if value.startswith(b'{') and len(value)<=65536:
                    try:packet=json.loads(value,object_pairs_hook=n.unique)
                    except (ValueError,UnicodeError):packet=None
                    if isinstance(packet,dict) and packet.get('nonce')==self.nonce and packet.get('kind') in ('ping','pong','catalog','select'):
                        if self.first_valid_response_at is None:
                            need(self.bootstrap_started is not None,'VALID_RESPONSE_AFTER_BOOTSTRAP')
                            now=time.monotonic()
                            if self.startup_expired or now-self.bootstrap_started>30:
                                self.startup_expired=True;self.error='NATIVE_STARTUP_FIRST_VALID_RESPONSE_TIMEOUT'
                                note(self,'startup-expired-before-late-packet')
                                return b''  # Do not forward late catalog/select to the base reader.
                            self.first_valid_response_at=now
                            self.last_pong=now
                            note(self,'first-valid-response',startup_seconds=now-self.bootstrap_started)
                        note(self,'in:'+packet['kind'])
                elif value.startswith(b'S3_PROBE_BOOT_FAILED '):note(self,'probe-boot-failed-marker')
                return value
            self.proc.stdout.readline=line
            return await super().read()
        async def tick(self):
            try:
                if self.startup_expired:raise ValueError('NATIVE_STARTUP_FIRST_VALID_RESPONSE_TIMEOUT')
                if self.first_valid_response_at is None:
                    if self.error:raise ValueError(self.error)
                    if self.proc.returncode is not None:raise ValueError('NATIVE_EXITED')
                    need(self.bootstrap_started is not None,'BOOTSTRAP_BEFORE_TICK')
                    if time.monotonic()-self.bootstrap_started>30:
                        self.startup_expired=True;self.error='NATIVE_STARTUP_FIRST_VALID_RESPONSE_TIMEOUT'
                        raise ValueError(self.error)
                    if time.monotonic()>=self.next_ping:
                        await self.send(kind='ping');self.next_ping=time.monotonic()+1
                    return
                return await super().tick()
            except ValueError as error:
                note(self,'tick-failure',code=str(error),last_pong_age=time.monotonic()-self.last_pong,known_lease=self.lease is not None,pongs=self.metrics['pongs'],process_exit=self.proc.returncode);raise
        async def stop(self):
            note(self,'stop-begin',known_lease=self.lease is not None);await super().stop();note(self,'stop-end',known_lease=self.lease is not None,exit_code=self.metrics.get('native_exit_code'))
    e.GuardedNative=ObservedNative
    metrics=module('head_hands_metrics',ROOT/'tools/s3/load-metrics.py');base=module('head_hands_existing_visual',ROOT/'work/s3-t3-visual-two-client-staged/clothing-phases.py')
    phase=module('head_neck_phase',HERE/'head-neck-phase.py')
    values=n.isolated.load('t3-r1');population=n.read_private(n.isolated.run_path('t3-r1')/'private/population.json');runtime=n.read_private(args.runtime)
    need(values['ready'] is True and population['seeded'] is True and values['run_id']==population['run_id']==runtime['run_id'] and values['server']==population['server_id']==runtime['server_id'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204 and not any(k.startswith('qa_') and v for k,v in runtime.items()),'OWNED_DEFAULT_EXISTING_NAMESPACE')
    pre=json.loads((ROOT/outer).read_text())
    need(pre['runtime_path']==str(args.runtime.absolute()) and pre['runtime_sha256']==args.runtime_sha256 and pre['source_manifest_sha256']==args.source_manifest_sha256 and pre['build_manifest_sha256']==args.client_build_manifest_sha256 and pre['server_game_assembly_sha256']==server['game_assembly_sha256'] and pre['run_id']==values['run_id'] and pre['server_id']==values['server'] and pre['world_pid']==runtime['world_pid'] and pre['common_pid']==runtime['common_pid'] and pre['world_log']==runtime['world_log'] and pre['default_fault_trace_off'] is True and pre['source'+str(counts['source_files'])+'_exact'] is True and pre['server'+str(counts['server_full_bundle_files'])+'_exact'] is True and pre['authoritative_online_before_native']==0,'ROOT_ACTUAL_DEFAULT_SERVER_SOURCE_RUNTIME_GUARD')
    await asyncio.to_thread(n.owned_common_preflight,values)
    output=HERE/'runs'/('head-neck-two-'+uuid.uuid4().hex);n.isolated.private_directory(output.parent,create=True);output.mkdir(mode=0o700)
    def save(name,data):
        raw=json.dumps(data,ensure_ascii=False,allow_nan=False);need(len(raw.encode())<=65536,'PRIVATE_SUMMARY64K');n.isolated.private_write(output/name,raw)
    args.client=args.client.absolute();args.headless=False;args.probe_metrics_only=False;args.probe_command_limit=600;args.probe_status_interval=.2;args.route_id='head-neck-two-'+uuid.uuid4().hex;args.seconds=600
    telemetry=metrics.WorldLogMetrics(Path(runtime['world_log']),values)
    class Visual(e.Route):
        def __init__(self):
            super().__init__(args,values,output,started);self.work_deadline=started+480;self.deadline=started+600;self.max_online=0;self.observed_at=0
        def live(self):
            super().live()
            if time.monotonic()-self.observed_at>=1:
                need(sha(args.runtime)==args.runtime_sha256,'RUNTIME_CHANGED');need(telemetry.sample(time.monotonic())['authoritative_online']<=self.max_online,'OTHER_NATIVE_SESSION')
                index=output/'private-steps.json';need(not index.exists() or index.stat().st_size<=65536,'PRIVATE_INDEX64K');self.observed_at=time.monotonic()
    route=Visual();checkpoints={};proof=[];failure=None;cleanup=[];phase_result=None
    expected={47:(20,9720,60,10,{'Trading':10}),48:(17,9985,53,40,{'Weapons':10,'Medicine':25,'Trading':5})}
    for i in (47,48):
        cp_path=own['checkpoints'][str(i)];anchor_path=own['identity_anchors'][str(i)];need(cp_path in own['input_sha256'] and anchor_path in own['input_sha256'],'PINNED_CURRENT_AND_IDENTITY_CHECKPOINTS_NO_LATEST')
        cp=n.read_private(ROOT/cp_path);anchor=n.read_private(ROOT/anchor_path)['result']['snapshot'];s=cp['result']['snapshot'];row=e.find(population['accounts'],lambda r:r.get('ordinal')==i,'FIXED_ORDINARY_ROLE')
        need(cp['run_id']==values['run_id'] and cp['server_id']==values['server'] and cp['result']['readonly_inspection'] is True and row['world_owner'] is False and row['account_id']!=values['owner_account'] and row['account_id']==s['character_id'],'SEALED_CURRENT_OWN_NONOWNER_CHARACTER')
        need(set(s)==set(anchor) and all(s[k]==anchor[k] for k in s if k not in ('position','hunger','thirst','fatigue')),'SAME_FULL_STANDARD_SNAPSHOT_BODY_ORIGIN_ITEMS_MONEY_XP_EXCEPT_NATURAL_POSE_NUTRITION')
        count,money,ammo,xp,skills=expected[i]
        need(len(s['items'])==count and s['money']==money and s['ammunition']==ammo and s['general_xp']==xp and all(v==skills.get(k,0) for k,v in s['skills'].items()) and s['health']==100 and s['blood_ml']==5000 and s['life']=='Conscious','EXACT_POST_GEAR_CLINICAL_OWNED_BASELINE')
        checkpoints[i]=s;credential=n.read_private(n.isolated.run_path('t3-r1')/f'private/client-{i:02}.json',2048);route.actors[i]=e.Actor(route,i,row,credential)
    lock=os.open(n.isolated.run_path('t3-r1')/'private/.economic-route.lock',os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW,0o600);fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    try:
        route.live();need(telemetry.sample(time.monotonic())['authoritative_online']==0,'FRESH_ZERO_BEFORE_TWO_NATIVE')
        n.isolated.private_write(n.isolated.run_path('t3-r1')/'private/head-neck47-48-v4-taper-one-attempt.json',json.dumps({'driver_sha256':args.driver_sha256,'binding_sha256':args.binding_manifest_sha256,'output':str(output)}))
        loop=asyncio.get_running_loop()
        for sig in (signal.SIGINT,signal.SIGTERM):loop.add_signal_handler(sig,route.interrupted.set)
        heartbeat=asyncio.create_task(route.heartbeat())
        try:
            for i in (47,48):
                a=route.actors[i];route.max_online+=1;await a.boot();s=await a.command({'kind':'snapshot'},'initial-owner-healthy-pose');base.health(s)
                need(s['owner_public_id']==checkpoints[i]['public_id'] and distance(s['current_position'],checkpoints[i]['position'])<=.5,'COLD_CONTINUE_OWN_SAVED_POSE_POINT5_NO_FALLBACK')
                await a.refresh('sealed-initial-inventory');need(item_core(e.inventory(a.view))==item_core(checkpoints[i]['items'],True) and e.money(a.view)==checkpoints[i]['money'],'INITIAL_SINGLE_BITS_ALL_NATIVE_FIELDS_AND_MONEY')
            phase_result=await phase.run_phase(e,route,base,checkpoints,own,item_core)
            for i in (47,48):
                a=route.actors[i];await a.refresh('final-exact-UID-state');s=await a.command({'kind':'snapshot'},'final-owner-no-injury');base.health(s)
                need(item_core(e.inventory(a.view))==item_core(checkpoints[i]['items'],True) and e.money(a.view)==checkpoints[i]['money'] and sum(x['quantity'] for x in e.inventory(a.view) if x['template'] in (3,32))==checkpoints[i]['ammunition'] and s['shots']==0 and s['clothing_projection']['owner_equipment_flags']==28,'FINAL_ALL_NATIVE_SINGLE_BITS_UIDS_SLOTS_AMMO_FLAGS28_WALLET')
                proof.append({'actor':i,'all_native_visible_fields_ammo_flags28_exact':True,'Body_Origin_XP_fulltyped_after':'ROOT_REQUIRED'})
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
            if phase_result is not None:save('head-neck-evidence.json',phase_result)
            save('summary.json',{'status':'NATIVE_NECK_V4_RESTORED_TYPED_HUMAN_REVIEW_PENDING' if not failure and not cleanup else 'FAILED','failure':failure,'cleanup_errors':cleanup,'elapsed_seconds':time.monotonic()-started,'proof':proof,'actors':[{'ordinal':a.ordinal,'native':a.client.metrics if a.client else None} for a in route.actors.values()],'new_purchases':0,'new_shots':0,'Use_or_Save':False,'closed_four_held_carry':own['prior_core34'],'optional_Medkit_requested':own['capture_optional_Medkit'],'full_Origin_XP_after':'ROOT_TYPED_REQUIRED','all_art_or_T3_PASS':False})
    finally:fcntl.flock(lock,fcntl.LOCK_UN);os.close(lock)
    print(json.dumps({'status':'FAILED' if failure or cleanup else 'NATIVE_NECK_V4_TYPED_HUMAN_PENDING','output':str(output),'summary_sha256':sha(output/'summary.json')}));return 1 if failure or cleanup else 0


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-owned-qa',action='store_true');p.add_argument('--run',choices=['t3-r1'],required=True)
    p.add_argument('--binding-manifest',type=Path,required=True);p.add_argument('--binding-manifest-sha256',required=True);p.add_argument('--driver-sha256',required=True)
    p.add_argument('--client',type=Path,required=True);p.add_argument('--client-sha256',required=True);p.add_argument('--build-key',required=True);p.add_argument('--helper-sha256',required=True)
    for field in ('runtime','source-manifest','client-build-manifest','helper-manifest'):p.add_argument('--'+field,type=Path,required=True);p.add_argument('--'+field+'-sha256',required=True)
    return asyncio.run(run(p.parse_args(),time.monotonic()))


if __name__=='__main__':
    try:raise SystemExit(main())
    except Exception as error:print('HEAD_NECK_REFUSED_'+(str(error) if isinstance(error,ValueError) else type(error).__name__),file=sys.stderr);raise SystemExit(1)
