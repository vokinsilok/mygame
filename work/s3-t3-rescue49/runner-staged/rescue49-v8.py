#!/usr/bin/env python3
"""Separate corrected-muzzle diagnostic (max2/20s), then existing rescue; no runtime PASS."""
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
import sys
import time
import uuid

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]


def need(ok, code):
    if not ok:raise ValueError(code)


def sha(path):
    path = Path(path)
    need(not any(p.is_symlink() for p in (path, *path.parents)), 'SYMLINK_REJECTED')
    with path.open('rb') as stream:return hashlib.file_digest(stream, 'sha256').hexdigest()


def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    value = importlib.util.module_from_spec(spec);spec.loader.exec_module(value)
    return value


def distance(a, b):
    need(all(type(p.get(k)) in (int, float) and math.isfinite(p[k]) for p in (a, b) for k in ('x', 'y', 'z')), 'FINITE_ACTUAL_POSES_REQUIRED')
    return math.sqrt(sum((a[k]-b[k])**2 for k in ('x', 'y', 'z')))


async def run(args, started):
    need(args.execute_owned_qa and args.run == 't3-r1', 'EXPLICIT_EXISTING_RESCUE_ONLY')
    need(args.binding_manifest.absolute().parent == HERE and re.fullmatch(r'[0-9a-f]{64}',args.binding_manifest_sha256) and sha(args.binding_manifest) == args.binding_manifest_sha256, 'EXPLICIT_REVIEWED_BINDING_MANIFEST')
    own = json.loads(args.binding_manifest.read_text())
    need(sha(Path(__file__)) == args.driver_sha256 == own['driver_sha256'], 'EXPLICIT_REVIEWED_DRIVER_SHA')
    geometry = own.get('two_scene_geometry_evidence')
    need(own.get('execution_ready') is True and type(geometry) is dict
         and geometry.get('same_reviewer_status') == 'ACCEPTED'
         and type(geometry.get('path')) is str and not Path(geometry['path']).is_absolute() and '..' not in Path(geometry['path']).parts
         and re.fullmatch(r'[0-9a-f]{64}', str(geometry.get('sha256')))
         and own['input_sha256'].get(geometry['path']) == geometry['sha256'], 'SOURCE_PREPARED_NOT_EXECUTABLE_WITHOUT_REVIEWED_ACTUAL_GEOMETRY')
    pins = {ROOT/p: h for p, h in own['input_sha256'].items()}
    pins[args.binding_manifest.absolute()] = args.binding_manifest_sha256;pins[Path(__file__)] = args.driver_sha256
    for field in ('runtime', 'client_build_manifest', 'source_manifest', 'helper_manifest'):
        path = getattr(args, field).absolute();expected = getattr(args, field+'_sha256')
        need(re.fullmatch(r'[0-9a-f]{64}', expected) and sha(path) == expected, 'EXPLICIT_INPUT_SHA')
        need(str(path) == own['actual_binding'][field]['path'] and expected == own['actual_binding'][field]['sha256'], 'FIXED_ACTUAL_BINDING_MANUAL_REBIND_ONLY')
        pins[path] = expected
    need(str(args.runtime.absolute()) == own['runtime_path'] and args.runtime_sha256 == own['runtime_sha256'], 'FIXED_CURRENT_RUNTIME_MANUAL_REBIND_ONLY')
    need(args.helper_sha256 == own['expected_active_helper_sha256'], 'REVIEWED_HELPER_COMPILEFIX_SHA')
    sources = json.loads(args.source_manifest.read_text())
    need(type(sources) is dict and sources and all(isinstance(k, str) and re.fullmatch(r'[0-9a-f]{64}', v) for k, v in sources.items()), 'FLAT_FULL_SOURCE_MAP_REQUIRED')
    for name, expected in sources.items():
        path = ROOT/name;need(not Path(name).is_absolute() and '..' not in Path(name).parts, 'SOURCE_SCOPE')
        need(path not in pins or pins[path] == expected, 'SOURCE_PIN_CONFLICT');pins[path] = expected
    helper = ROOT/own['helper_target']
    need(sources.get(own['helper_target']) == args.helper_sha256 and sha(helper) == args.helper_sha256, 'ACTUAL_ACTIVE_HELPER_SOURCE_BINDING')
    build_manifest = json.loads(args.client_build_manifest.read_text());build = build_manifest['builds'][args.build_key]
    need(build_manifest['profile'] == 's3.0.0-dev' and build_manifest['ngo'] == 204 and build_manifest['character_format'] == 6 and build_manifest['corpse_format'] == 3 and build_manifest['source_flat_pins_sha256'] == args.source_manifest_sha256, 'CANONICAL_BUILD_SOURCE_BINDING')
    tree = Path(build['path']);files = build['files']
    need(tree.is_absolute() and type(files) is dict and len(files) == own['client_reference']['full_app_files'], 'EXPLICIT_COMPILED_BUILD_SCHEMA')
    need(args.client.absolute() == tree/build['executable'] and sha(args.client) == args.client_sha256 == build['executable_sha256'], 'EXACT_CANONICAL_CLIENT_EXECUTABLE')
    pins[tree.parent/'s3-build.json'] = build['marker_sha256']
    def verify():
        need(all(sha(p) == h for p, h in pins.items()), 'SOURCE_INPUT_RUNTIME_DRIFT')
        actual = {str(p.relative_to(tree)): sha(p) for p in tree.rglob('*') if p.is_file()}
        need(actual == files, 'FULL_CLIENT_BUNDLE_DRIFT')
    verify()
    compatibility = json.loads((ROOT/own['compile_witness']).read_text())
    need(compatibility['build_exit_code'] == 0 and compatibility['source_files'] == 201 and compatibility['sources_unchanged'] is True and compatibility['full_bundle_files'] == 311, 'ACTUAL_ROOT_COMPILE_SOURCE_WITNESS')
    e = module('rescue_economy', ROOT/'tools/s3/economic-route.py');n = e.native
    metrics = module('rescue_metrics', ROOT/'tools/s3/load-metrics.py')
    boot = module('rescue_target', ROOT/'work/s3-t3-rescue49/staged/target_boot.py')
    values = n.isolated.load('t3-r1');population = n.read_private(n.isolated.run_path('t3-r1')/'private/population.json')
    runtime = n.read_private(args.runtime);checkpoints = {i: n.read_private(ROOT/own[f'checkpoint{i}']) for i in (48, 49)}
    need(values['run_id'] == runtime['run_id'] == population['run_id'] and values['server'] == runtime['server_id'] == population['server_id']
         and values['ready'] is True and population['seeded'] is True and runtime['profile'] == 's3.0.0-dev' and runtime['protocol_revision'] == 204
         and not any(k.startswith('qa_') and v for k, v in runtime.items()), 'EXACT_OWNED_DEFAULT_RUNTIME')
    await asyncio.to_thread(n.owned_common_preflight, values)
    output = HERE/'runs'/('rescue-'+uuid.uuid4().hex);n.isolated.private_directory(output.parent, create=True);output.mkdir(mode=0o700)
    def save(name, data):
        raw = json.dumps(data, ensure_ascii=False, allow_nan=False)
        need(len(raw.encode()) <= 65536, 'SUMMARY_64K_CAP');n.isolated.private_write(output/name, raw)
    lock = os.open(n.isolated.run_path('t3-r1')/'private/.economic-route.lock', os.O_RDWR|os.O_CREAT|os.O_NOFOLLOW, 0o600)
    fcntl.flock(lock, fcntl.LOCK_EX|fcntl.LOCK_NB)
    marker = n.isolated.run_path('t3-r1')/'private/rescue49-separate-corrected-muzzle-v8-one-attempt.json'
    n.isolated.private_write(marker, json.dumps({'driver_sha256': args.driver_sha256, 'runtime_sha256': args.runtime_sha256, 'output': str(output)}))
    args.client = args.client.absolute();args.headless = True;args.probe_metrics_only = False
    args.probe_command_limit = 600;args.probe_status_interval = .2;args.route_id = 'rescue49-'+uuid.uuid4().hex;args.seconds = 600
    telemetry = metrics.WorldLogMetrics(Path(runtime['world_log']), values)
    class Rescue(e.Route):
        def __init__(self):
            super().__init__(args, values, output, started)
            self.work_deadline = started+480;self.deadline = started+600;self.max_online = 0;self.observed_at = 0
        def live(self):
            super().live()
            if time.monotonic()-self.observed_at >= 2:
                need(sha(args.runtime) == args.runtime_sha256, 'RUNTIME_CHANGED')
                world = telemetry.sample(time.monotonic());need(world['authoritative_online'] <= self.max_online, 'OTHER_NATIVE_SESSION')
                index = output/'private-steps.json'
                need(not index.exists() or index.stat().st_size <= 65536, 'PRIVATE_INDEX_64K_CAP')
                self.observed_at = time.monotonic()
    route = Rescue();route.live()
    for i in (48, 49):
        row = e.find(population['accounts'], lambda r: r.get('ordinal') == i, 'FIXED_ORDINAL')
        cp = checkpoints[i];before = cp['result']['snapshot']
        need(row['world_owner'] is False and row['account_id'] != values['owner_account'] and row['account_id'] == before['character_id']
             and cp['run_id'] == values['run_id'] and cp['server_id'] == values['server'] and cp['result']['readonly_inspection'] is True, 'CHECKPOINT_ORDINARY_OWNERSHIP')
        credential = n.read_private(n.isolated.run_path('t3-r1')/f'private/client-{i:02}.json', 2048)
        cls = e.Actor if i == 48 else boot.target49_actor(e, cp)
        route.actors[i] = cls(route, i, row, credential)
    medic, patient = route.actors[48], route.actors[49]
    offline = e.GuardedNative(args, values, output, patient.credential, patient.row['account_id'])
    offline_cleanup = {'token_issued':False,'logout_attempted':False,'logout_confirmed':False,'logout_failure':None,'token_cleared':False}
    preflight_error = None
    try:
        login = await offline.http('login', {k: patient.credential[k] for k in ('login', 'password')});offline.token = login.pop('access_token')
        offline_cleanup['token_issued'] = offline.token is not None
        need(login['account_id'] == patient.row['account_id'], 'OFFLINE_PATIENT_ACCOUNT')
        current = await offline.http('sessions/current')
        if current and current.get('state') != 'stopped':
            expiry=e.datetime.fromisoformat(current['expires_at'].replace('Z','+00:00'))
            need(expiry.tzinfo is not None and expiry.timestamp() <= time.time(), 'PATIENT49_MUST_BE_OFFLINE_BEFORE_KILL')
    except BaseException as error:
        preflight_error = error
    finally:
        try:
            if offline.token is not None:
                offline_cleanup['logout_attempted'] = True
                try:
                    await asyncio.wait_for(offline.http('logout', {}), 5)
                    offline_cleanup['logout_confirmed'] = True
                except BaseException as error:
                    offline_cleanup['logout_failure'] = type(error).__name__
        finally:
            offline.token = None;offline_cleanup['token_cleared'] = True
            save('offline-access-cleanup.json', offline_cleanup)
    if preflight_error is not None or not offline_cleanup['logout_confirmed']:
        save('summary.json', {'status':'FAILED','failure':e.code(preflight_error) if preflight_error else 'OFFLINE_ACCESS_LOGOUT_FAILED',
             'cleanup_errors':[] if offline_cleanup['logout_confirmed'] else ['OFFLINE_ACCESS_LOGOUT_NOT_CONFIRMED'],
             'proof':[{'offline_access_cleanup':offline_cleanup}],'elapsed_seconds':time.monotonic()-started,'complete_clean_claimed':False,'native_started':False,'t3_go':False})
        if preflight_error is not None:raise preflight_error
        raise ValueError('OFFLINE_ACCESS_LOGOUT_FAILED')
    loop = asyncio.get_running_loop()
    for sig in (signal.SIGINT, signal.SIGTERM):loop.add_signal_handler(sig, route.interrupted.set)
    heartbeat = asyncio.create_task(route.heartbeat());failure = None;cleanup = [];proof = [{'offline_access_cleanup':offline_cleanup}];spent = 0;expected48 = {};observed_clients = {};shots = 0
    def medical(sample):
        m = sample.get('medical', {})
        need(len(m.get('body_health', [])) == len(m.get('body_bleeding', [])) == 7 and all(isinstance(m.get(k), (int, float)) and math.isfinite(m[k]) for k in ('shock', 'pain')), 'FULL_MEDICAL_SCHEMA')
        maximum=[40,100,80,60,60,80,80]
        need(all(type(v) in (int,float) and math.isfinite(v) and 0 <= v <= maximum[i] for i,v in enumerate(m['body_health']))
             and all(type(v) is int and 0 <= v <= 2 for v in m['body_bleeding']) and 0 <= m['shock'] <= 100 and 0 <= m['pain'] <= 100
             and type(m.get('fractures')) is int and type(m.get('stabilized_fractures')) is int, 'SEVEN_VALID_MEDICAL_PARTS')
        return m
    def healthy(sample):
        m = medical(sample)
        need(sample['life'] == 0 and sample['sleeping'] is False and sample['blood'] >= 4999.9
             and m['body_health'] == [40,100,80,60,60,80,80] and not any(m['body_bleeding']) and m['shock'] == m['pain'] == m['fractures'] == m['stabilized_fractures'] == 0, 'NO_NEW_INJURY48')
    def mutant(sample, dead=False):
        p = sample.get('mutant_projection', {});need(p.get('ready') is True and type(p.get('health')) in (int, float) and math.isfinite(p['health']), 'ACTUAL_MUTANT_PROJECTION')
        if dead:need(p['health'] == 0, 'MUTANT_NOT_STABLY_DEAD')
        return p
    async def snap(actor, label):
        s = await actor.command({'kind': 'snapshot'}, label);route.live()
        need(s['owner_public_id'] == checkpoints[actor.ordinal]['result']['snapshot']['public_id'], 'EXACT_PUBLIC_OWNER')
        medical(s);cid=s.get('owner_client_id')
        need(type(cid) is int and cid >= 0 and observed_clients.get(actor.ordinal,cid) == cid, 'ACTUAL_OWNER_CLIENT_ID_STABLE')
        observed_clients[actor.ordinal]=cid
        if actor.ordinal == 48:healthy(s)
        else:need(s['life'] in (0,1) and s['blood'] >= 3000, 'PATIENT_CRITICAL_OR_DEAD')
        return s
    async def move(actor, x, z, label, allow_boot_roof=False):
        await actor.move(x, z, label);s = await snap(actor, label+'-readback')
        need(-.1 <= s['current_position']['y'] <= .45 or allow_boot_roof and 3.85 <= s['current_position']['y'] <= 4.1, 'UNKNOWN_GROUND_OR_ROOF_STOP')
        proof.append({'actor':actor.ordinal,'move':label,'actual_position':s['current_position'],'allowed_boot_roof':allow_boot_roof})
        mutant(s, dead=patient.active);return s
    def quantity(actor, template):return sum(r['quantity'] for r in e.inventory(actor.view) if r['template'] == template)
    def owned_item(actor, template):
        return e.find([r for r in e.inventory(actor.view) if r['template'] == template and r['quantity'] >= 1
                       and r['parent'] == str(uuid.UUID(int=0)) and r['slot'] in (0,1)][:1],lambda r:True,'OWNED_ACCESSIBLE_MEDICAL_ITEM')
    async def action(actor, action_name, uid, label, target=None, part=None):
        actor.idle_ready = False
        if actor.idle_task:await actor.idle_task
        op = str(uuid.uuid4());payload = {'kind':'item-action','action':action_name,'item':uid,'operation':op}
        if target:payload.update(target_public_id=target['owner_public_id'], target_client_id=target['owner_client_id'], part=part)
        began = time.monotonic();task = asyncio.create_task(actor.command(payload, label));pending = False
        try:
            while not task.done():
                if action_name == 'Revive' and (actor.directory/'status.json').exists():
                    s = n.read_private(actor.directory/'status.json')
                    pending |= s.get('sequence') == actor.sequence and s.get('owner_public_id') == actor.owner and s.get('action_ends', 0) > 0
                await asyncio.sleep(.1);route.live()
            s = await task;r = s.get('response', {})
            need(s['status'] == 'item_action_confirmed' and r.get('operation') == op and r.get('ack_observed') is True and r.get('result') == 1, 'FRESH_OWNER_ACTION_ACK')
            if target:need(r.get('fresh_owner_ack') is True and all(r.get(k) == payload[k] for k in ('target_public_id','target_client_id','part')), 'EXACT_ACTUAL_TARGET_PART_ACK')
            if action_name == 'Revive':need(pending and time.monotonic()-began >= 14.5, 'ACTUAL_REVIVE_PENDING_15S')
            proof.append({'actor':actor.ordinal,'action':action_name,'operation':op,'item':uid,'part':part,'target':payload.get('target_public_id'),'elapsed':time.monotonic()-began})
            return s
        finally:
            if not task.done():task.cancel();await asyncio.gather(task, return_exceptions=True)
            actor.idle_ready = True
    async def target_core():
        await patient.refresh('patient-core');old = checkpoints[49]['result']['snapshot']
        need(e.money(patient.view) == old['money'] and e.ids(patient.view) == {r['uid'] for r in old['items']}
             and all(next(x['quantity'] for x in e.inventory(patient.view) if x['id'] == r['uid']) == r['quantity'] for r in old['items']), 'PATIENT49_18UID_QUANTITIES_MONEY')
    def medic_inventory_after(uid=None, ammo=False):
        actual = {r['id']:r['quantity'] for r in e.inventory(medic.view)}
        if uid:
            need(uid in expected48 and expected48[uid] >= 1,'OWNED_CONSUMPTION_UID');expected48[uid]-=1
            if expected48[uid] == 0:del expected48[uid]
        if ammo:
            changed = [k for k,v in expected48.items() if actual.get(k) != v]
            need(len(changed) == 1 and actual.get(changed[0]) == expected48[changed[0]]-1
                 and any(r['id'] == changed[0] and r['template'] == 3 for r in e.inventory(medic.view)), 'ONE_ACTUAL_OWN_AMMO_UID_CONSUMED')
            expected48[changed[0]]-=1
        need(actual == expected48, 'MEDIC_ALL_VISIBLE_UID_QUANTITIES_ACCOUNTED')
    async def treatment(template, action_name, part):
        target = await snap(patient, 'before-'+action_name);doctor = await snap(medic, 'doctor-before-'+action_name)
        need(1.5 <= distance(doctor['current_position'], target['current_position']) <= 2, 'ACTUAL_TREATMENT_DISTANCE')
        await medic.refresh('owned-medical');uid = owned_item(medic, template)['id'];before = quantity(medic, template)
        await action(medic, 'Hands', uid, 'medical-hands')
        await action(medic, action_name, uid, 'medical-'+action_name, target, part)
        await medic.refresh('medical-consumed');need(quantity(medic, template) == before-1, 'OWNED_MEDICAL_CONSUMED_ONCE');medic_inventory_after(uid)
        await target_core();return await snap(patient, 'after-'+action_name)
    async def corrected_aim(shot_index):
        first = None;last = None;aim = None
        for observed in range(3):
            sample = await snap(medic,'corrected-aim-'+str(shot_index)+'-'+str(observed))
            p = sample['current_position'];npc = mutant(sample);a = sample.get('owner_aim_projection', {})
            need(sample.get('metrics_only') is False and a.get('kind') == 'client_derived_own_avatar_pose'
                 and a.get('remote_authoritative') is False and a.get('derivation') == 'local_capsule_plus_replicated_stance_yaw_lean', 'FULL_CLIENT_DERIVED_AIM_OBSERVATION')
            need(a.get('stance') == 0 and a.get('lean') == 0 and a.get('player_local_scale') == {'x':1,'y':1,'z':1}
                 and type(a.get('yaw_degrees')) in (int,float) and math.isfinite(a['yaw_degrees'])
                 and type(a.get('capsule_height')) in (int,float) and abs(a['capsule_height']-1.8) <= .005
                 and distance(a.get('capsule_center',{}),{'x':0,'y':.9,'z':0}) <= .005, 'STANDING_LEAN0_SCALE1_CAPSULE18')
            eye = a.get('server_eye_position',{});expected_eye = dict(p,y=p['y']+1.6)
            need(distance(eye,expected_eye) <= .005 and distance(a.get('player_position',{}),p) <= .005
                 and -.1 <= p['y'] <= .45 and distance(p,npc['position']) > 18.5 and npc['health'] > 0, 'ACTUAL_EYE_GROUND_SAFE_LIVE_TARGET')
            if first is not None:
                need(distance(p,first['current_position']) <= .05 and sample['sequence'] > last['sequence']
                     and sample['frame'] > last['frame'] and abs(a['yaw_degrees']-first['owner_aim_projection']['yaw_degrees']) <= .005
                     and distance(npc['position'],mutant(first)['position']) <= .05 and npc['health'] == mutant(first)['health'], 'THREE_STATIONARY_AGREED_PUBLIC_NPC_SAMPLES')
            yaw = math.radians(a['yaw_degrees']);base = {k:eye[k] for k in ('x','y','z')}
            base['x'] += math.cos(yaw)*.22;base['y'] -= .205;base['z'] -= math.sin(yaw)*.22
            target = dict(npc['position'],y=npc['position']['y']+.65);reach = distance(base,target)
            need(reach > 1.37,'CORRECTED_MUZZLE_REACH')
            aim = {k:(target[k]-base[k])/reach for k in ('x','y','z')};origin = {k:base[k]+aim[k]*1.37 for k in ('x','y','z')}
            ray = a.get('ray_diagnostic',{})
            need(ray.get('ready') is True and ray.get('clear') is True and ray.get('hit') is None
                 and ray.get('geometry_only') is True and ray.get('remote_authoritative') is False
                 and distance(ray.get('base_muzzle',{}),base) <= .005 and distance(ray.get('from',{}),origin) <= .005
                 and distance(ray.get('target',{}),target) <= .005 and type(ray.get('distance')) in (int,float)
                 and math.isfinite(ray['distance']) and abs(ray['distance']-(reach-1.37)) <= .005, 'DEFAULT_CLIENT_CORRECTED_RAY_SOURCE_MATH_CLEAR')
            proof.append({'corrected_aim_snapshot':sample['sequence'],'frame':sample['frame'],'unix_seconds':sample['unix_seconds'],
                          'owner_aim_projection':a,'public_mutant_projection':npc,'server_packet_receive_age_observed':False})
            first = first or sample;last = sample
            if observed < 2:await asyncio.sleep(.25)
        return last,aim
    async def fire_owner_commit(payload, shot_index):
        baseline=await snap(medic,'plain-fire-before-'+str(shot_index));before_shots=baseline['shots']
        need(type(before_shots) is int,'ACTUAL_SHOT_COUNTER')
        committed=await medic.command(payload,'plain-fire-commit-'+str(shot_index));route.live();reply=committed.get('response',{})
        need(committed.get('status') == 'fire_commit_observed' and committed.get('complete') is True
             and reply.get('operation') == payload['operation'] and reply.get('shot_commit_observed') is True
             and reply.get('owner_NV_observed') is True and reply.get('owner_NV_result') == 1
             and reply.get('ack_observed') is False and reply.get('shots_delta') == 1
             and committed.get('last_weapon_operation') == payload['operation'] and committed.get('last_weapon_result') == 1
             and committed.get('shots') == before_shots+1, 'PLAIN_FIRE_COMPLETE_FRESH_OWNER_NV_NO_RAW_TRACE')
        after=await snap(medic,'plain-fire-higher-sequence-'+str(shot_index))
        need(after['sequence'] > committed['sequence'] and after['last_weapon_operation'] == payload['operation']
             and after['last_weapon_result'] == 1 and after['shots'] == before_shots+1, 'FRESH_HIGHER_SEQUENCE_NV_SHOT_COMMIT')
        proof.append({'operation':payload['operation'],'observed_owner_NV_commit':True,'ack_observed':False,'raw_wire_trace_claimed':False,
                      'before_shots':before_shots,'after_shots':after['shots'],'commit_sequence':committed['sequence'],'higher_sequence':after['sequence']})
        return after
    try:
        route.max_online = 1;await medic.boot();initial = await snap(medic, 'healthy48-boot')
        before = checkpoints[48]['result']['snapshot'];need(e.money(medic.view) == before['money'] and e.ids(medic.view) == {r['uid'] for r in before['items']} and all(next(x['quantity'] for x in e.inventory(medic.view) if x['id'] == r['uid']) == r['quantity'] for r in before['items']), 'MEDIC_INITIAL_UID_MONEY')
        need(distance(initial['current_position'],before['position']) <= .5 and -.1 <= initial['current_position']['y'] <= .45, 'ADDRESSED_OPEN_YARD_CURRENT_POSE')
        need(quantity(medic,11) >= 1 and quantity(medic,12) >= 1 and quantity(medic,21) == 3 and e.money(medic.view) == 9985, 'PRIOR_MEDICAL_PURCHASE_PRESERVED_NO_REPEAT')
        prior_mutant=n.read_private(ROOT/own['prior_mutant_checkpoint'])
        need(prior_mutant['readonly'] == 'on' and uuid.UUID(prior_mutant['run']) == uuid.UUID(values['run_id'])
             and len(prior_mutant['rows']) == 1 and prior_mutant['rows'][0]['version'] == 1
             and 0 < prior_mutant['health'] < 90 and abs(mutant(initial)['health']-prior_mutant['health']) <= .0001, 'PRIOR_FIRST_REAL_SHOT_PERSISTED_HEALTH')
        proof.append({'historical_shots_spent':6,'historical_cap_status':'FAILED_EXHAUSTED','separate_new_budget_max':2,
                      'linked_prior_spent':15,'new_spent':0,'prior_mutant_health':prior_mutant['health'],
                      'raw_wire_trace_claimed':False,'public_NPC_packet_receive_age_observed':False})
        expected48.update({r['id']:r['quantity'] for r in e.inventory(medic.view)})
        rifle = next(x['id'] for x in e.inventory(medic.view) if x['template'] == 1);await action(medic,'Hands',rifle,'rifle-hands')
        until = time.monotonic()+20;limit = 1 if args.stop_after_one_shot else 2
        while True:
            need(shots < limit and time.monotonic() < until,'SEPARATE_MAX2_NEW_SHOTS_20S_NO_49_WITHOUT_DEAD')
            observed,aim = await asyncio.wait_for(corrected_aim(shots),max(.01,until-time.monotonic()))
            hp = mutant(observed)['health'];op = str(uuid.uuid4())
            payload = {'kind':'fire','owner_nv_commit':True,'operation':op,'aim':aim}
            request_name = 'raw-operation-aim-'+str(shots+1)+'.json';save(request_name,{'operation':op,'aim':aim})
            proof.append({'prepared_before_submit':request_name,'sha256':sha(output/request_name),'operation':op,
                          'separate_diagnostic':True,'aim_hypothesis':'center-muzzle-correction','client_ray_is_server_LOS':False})
            fired = await asyncio.wait_for(fire_owner_commit(payload,shots),max(.01,until-time.monotonic()));shots+=1
            need(fired['last_weapon_operation'] == op and fired['last_weapon_result'] == 1, 'OBSERVED_OWNER_NV_COMMIT_NO_TRACE')
            newhp = mutant(fired)['health'];impact_until = min(until,time.monotonic()+2)
            need(newhp <= hp,'MUTANT_HEALTH_INCREASE_OR_CHANGED_STATE')
            while newhp == hp and time.monotonic() < impact_until:
                after = await asyncio.wait_for(snap(medic,'impact-readback'),max(.01,impact_until-time.monotonic()))
                newhp = mutant(after)['health'];need(newhp <= hp,'MUTANT_HEALTH_INCREASE_OR_CHANGED_STATE')
                if newhp == hp:await asyncio.sleep(min(.2,max(0,impact_until-time.monotonic())))
            await asyncio.wait_for(medic.refresh('post-shot-ammo'),max(.01,until-time.monotonic()));medic_inventory_after(ammo=True)
            need(newhp <= hp and time.monotonic() <= until,'SEPARATE_COMMIT_AMMO_NONINCREASING_HP_20S')
            proof.append({'action':'Fire','operation':op,'before_hp':hp,'after_hp':newhp,'actual_hit_observed':newhp < hp,
                          'client_observed_derived_eye':True,'remote_authoritative_eye':False})
            if newhp == 0:break
        for _ in range(3):mutant(await snap(medic,'dead-stability'),True);await asyncio.sleep(.3)
        route.max_online = 2;await patient.boot();target = await snap(patient,'patient49-full')
        for i,p in enumerate([(.5,0),(9,0),(9,-3)]):await move(medic,*p,'rescue-south-'+str(i))
        goal = target['current_position'];need(abs(goal['x']-9) <= .5 and -24 <= goal['z'] <= -22,'SEALED_SOUTH_PATIENT_ANCHOR')
        mutant(await snap(medic,'before-south'),True);z=-3
        while z > goal['z']+2:z=max(goal['z']+2,z-5);await move(medic,9,z,'south-corridor-'+str(z))
        await move(medic,goal['x']+1.7,goal['z']+2,'patient-side-clear');await move(medic,goal['x']+1.7,goal['z'],'medical-stance')
        for part in range(7):
            target = await snap(patient,'bleed-'+str(part))
            if medical(target)['body_bleeding'][part]:target=await treatment(11,'Aid',part);need(medical(target)['body_bleeding'][part] == 0,'ACTUAL_BLEED_STOPPED')
        for dose in range(3):
            target=await snap(patient,'shock-'+str(dose));shock=medical(target)['shock']
            if shock < 40:break
            target=await treatment(21,'Aid',1);need(medical(target)['shock'] <= shock-30,'ACTUAL_SEDATIVE_SHOCK_RELIEF')
        target=await snap(patient,'revive-critical-guards');m=medical(target)
        need(target['life'] == 1 and target['blood'] >= 3000 and m['body_health'][0] > 0 and m['body_health'][1] > 0 and not any(m['body_bleeding']) and m['shock'] < 40,'REVIVE_CRITICAL_GUARDS')
        target=await treatment(12,'Revive',1);need(target['life'] == 0,'ACTUAL49_CONSCIOUS')
        z=goal['z']
        while z < 0:
            z=min(0,z+5);await move(medic,10.7,z,'medic-retreat-'+str(z));await move(patient,9,z,'patient-retreat-'+str(z))
        await move(medic,7,2.5,'medic-safe-final');await move(patient,5.5,1,'patient-safe-final')
        for _ in range(3):
            for actor in (medic,patient):
                s=await snap(actor,'safe-stability');mutant(s,True);m=medical(s)
                need(s['life'] == 0 and not any(m['body_bleeding']) and m['shock'] < 40 and distance(s['current_position'],{'x':0,'y':0,'z':6}) <= 8,'BOTH_STABLE_CONSCIOUS_SAFE_TRADER')
            await asyncio.sleep(.5)
        await target_core();await medic.refresh('medic-final');medic_inventory_after()
        need(e.money(medic.view) == checkpoints[48]['result']['snapshot']['money']-spent, 'MEDIC_ACTUAL_PURCHASE_WALLET_FINAL')
    except Exception as error:failure=e.code(error)
    finally:
        route.interrupted.set();heartbeat.cancel();await asyncio.gather(heartbeat,return_exceptions=True)
        stopped=await asyncio.gather(*(a.stop() for a in route.actors.values() if a.active),return_exceptions=True)
        cleanup=[e.code(x) for x in stopped if isinstance(x,BaseException)]
        for actor in (medic,patient):
            if actor.client and (actor.client.metrics.get('native_exit_code') != 0 or actor.client.metrics.get('lease_cleanup_confirmed') is not True):cleanup.append('OWN_NATIVE_CLEANUP_NOT_CONFIRMED_'+str(actor.ordinal))
        try:verify()
        except Exception:failure=failure or 'FINAL_SOURCE_CLIENT_INPUT_DRIFT'
        if time.monotonic()-started > 600:failure=failure or 'TOTAL600_INCLUDING_CLEANUP'
        save('binding.json',{'inputs':{str(p):h for p,h in pins.items()},'client_sha256':args.client_sha256,'client_build_manifest_sha256':args.client_build_manifest_sha256,'source_manifest_sha256':args.source_manifest_sha256,'helper_sha256':args.helper_sha256,'runtime_sha256':args.runtime_sha256,'driver_sha256':args.driver_sha256,'binding_manifest_sha256':args.binding_manifest_sha256,'full_bundle_files':len(files)})
        save('summary.json',{'status':'NATIVE_RESCUE_TYPED_AFTER_PENDING' if not failure and not cleanup else 'FAILED','failure':failure,'cleanup_errors':cleanup,'elapsed_seconds':time.monotonic()-started,'proof':proof,'actors':[{'ordinal':a.ordinal,'native':a.client.metrics if a.client else None} for a in (medic,patient)],'actual_owner_client_ids':observed_clients,'scope':'SEPARATE_CORRECTED_MUZZLE_DIAGNOSTIC_RESCUE_CONTINUATION','historical_shots_spent':6,'historical_cap_status':'FAILED_EXHAUSTED','new_budget_max':2,'new_shots_committed_observed':shots,'client_observed_derived_eye':True,'remote_authoritative_eye':False,'direct_body_id_observed':False,'typed_after':'ROOT_REQUIRED','t3_go':False})
        fcntl.flock(lock,fcntl.LOCK_UN);os.close(lock)
    print(json.dumps({'status':'FAILED' if failure or cleanup else 'NATIVE_RESCUE_TYPED_AFTER_PENDING','output':str(output),'summary_sha256':sha(output/'summary.json')}))
    return 1 if failure or cleanup else 0


def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--stop-after-one-shot',action='store_true');p.add_argument('--execute-owned-qa',action='store_true');p.add_argument('--run',choices=['t3-r1'],required=True)
    for name in ('driver','client','helper'):p.add_argument('--'+name+'-sha256',required=True)
    p.add_argument('--binding-manifest',type=Path,required=True);p.add_argument('--binding-manifest-sha256',required=True)
    p.add_argument('--client',type=Path,required=True);p.add_argument('--build-key',required=True)
    for name in ('runtime','client-build-manifest','source-manifest','helper-manifest'):p.add_argument('--'+name,type=Path,required=True);p.add_argument('--'+name+'-sha256',required=True)
    args=p.parse_args();return asyncio.run(run(args,time.monotonic()))


if __name__=='__main__':
    try:raise SystemExit(main())
    except Exception as error:print('RESCUE49_REFUSED_'+(str(error) if isinstance(error,ValueError) else type(error).__name__),file=sys.stderr);raise SystemExit(1)
