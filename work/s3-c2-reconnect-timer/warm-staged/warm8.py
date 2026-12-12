#!/usr/bin/env python3
"""STAGED: actor8, только новая C3 reservation/cancel/warm-reconnect; без fresh chain/SQL."""
import argparse
import asyncio
from datetime import datetime
import fcntl
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import signal
import stat
import subprocess
import sys
import time
import uuid

sys.dont_write_bytecode = True
BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]
PURPOSE = 'devgame-s3-qa-v1'
DEDICATED = 'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs'
HELPER = 'apps/unity/DevGame/Assets/DevGame/S3/Verification/S3GameplayProbe.cs'
FIXED_SHA = '652bd1bb9aec55a76fd99812147fc4f91b6a7ae75015a44b0bc9f6ec9b4f3224'
HELPER_SHA = '57174c3e25d0e422f1199af7036d874b3cd4503543ad09c34f9ac6c5b60730db'
BASELINE_SHA = '3c99ff520220967ead01caac9c9e608b2f4656ce52e2312a7bb00dee6af07f2b'
ROUTE_ID = 'warm8-close-c3-r1'


def require(ok, code):
    if not ok:
        raise ValueError(code)


def digest(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def unique(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, 'DUPLICATE_JSON_KEY')
        result[key] = value
    return result


def read_json(path, private=False, maximum=4194304):
    path = Path(path).absolute()
    require(not any(p.is_symlink() for p in (path, *path.parents)), 'INPUT_SYMLINK')
    with os.fdopen(os.open(path, os.O_RDONLY | os.O_NOFOLLOW), 'rb') as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_nlink == 1 and 2 <= info.st_size <= maximum, 'INPUT_FILE')
        if private:
            require(info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) == 0o600, 'INPUT_PRIVACY')
        raw = stream.read(maximum + 1)
    require(len(raw) <= maximum, 'INPUT_LIMIT')
    return json.loads(raw, object_pairs_hook=unique)


def utc(value):
    parsed = datetime.fromisoformat(value.replace('Z', '+00:00'))
    require(parsed.tzinfo is not None, 'TIME_ZONE_REQUIRED')
    return parsed.timestamp()


def finite(value):
    return type(value) in (int, float) and math.isfinite(value)


def context(sample, actor):
    require(sample.get('purpose') == PURPOSE and sample.get('run_id') == actor.route.values['run_id']
            and sample.get('server_id') == actor.route.values['server'] and sample.get('protocol') == 204
            and sample.get('owner_public_id') == actor.owner and sample.get('metrics_only') is False,
            'FRESH_FULL_OWNER_SNAPSHOT')
    wrapper = sample.get('owner_profile')
    require(isinstance(wrapper, dict) and wrapper.get('loaded') is True
            and wrapper.get('publicId') == actor.owner and isinstance(wrapper.get('data'), dict),
            'VALIDATED_OWNER_PROFILE_NOT_READY')
    profile = wrapper['data']
    require(set(profile) == {'clientContext', 'callsign', 'biography', 'appearance', 'skin', 'hair'},
            'VALIDATED_OWNER_PROFILE_SCHEMA')
    nonce = profile.get('clientContext')
    require(isinstance(nonce, str) and re.fullmatch(r'[0-9a-f]{32}', nonce)
            and uuid.UUID(hex=nonce).int != 0
            and wrapper.get('scope') == actor.route.values['server'] + ':' + nonce + ':' + actor.owner
            and sample.get('owner_view', {}).get('navigation', {}).get('clientContext') == nonce
            and actor.view.get('self', {}).get('publicId') == actor.owner
            and profile.get('callsign') == actor.view['self'].get('callsign'), 'OWNER_PROJECTION_CONTEXT')
    return nonce


def observed_ids(sample):
    keys = ('owner_network_object_id', 'avatar_network_object_id')
    require(all(type(sample.get(k)) is int and 0 <= sample[k] <= (1 << 64)-1 for k in keys), 'READONLY_NETWORK_IDS')
    require(type(sample.get('detector_active')) is bool, 'READONLY_DETECTOR_OBSERVATION')
    # NetworkObjectId may change on Despawn(false)/SpawnAsPlayerObject; zero is valid.
    return {k: sample[k] for k in (*keys, 'detector_active')}


def world_identity(args, runtime, log):
    require(digest(args.world_runtime) == args.world_runtime_sha256, 'WORLD_RUNTIME_CHANGED')
    os.kill(runtime['world_pid'], 0)  # Only readonly liveness of the already owned world process.
    started = subprocess.run(['/bin/ps', '-p', str(runtime['world_pid']), '-o', 'lstart='],
        capture_output=True, timeout=2, check=False, env=dict(os.environ, LC_ALL='C'))
    require(started.returncode == 0 and 8 <= len(started.stdout.strip()) <= 128, 'OWN_WORLD_PID_START')
    with os.fdopen(os.open(log, os.O_RDONLY | os.O_NOFOLLOW), 'rb') as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) == 0o600,
                'WORLD_LOG_PRIVACY')
    artifact = args.world_runtime.stat()
    return {'runtime_sha256': args.world_runtime_sha256, 'pid': runtime['world_pid'],
        'process_start': started.stdout.decode('ascii', errors='strict').strip(),
        'runtime_file': [artifact.st_dev, artifact.st_ino, artifact.st_size, artifact.st_mtime_ns],
        'log_file': [info.st_dev, info.st_ino], 'log_size': info.st_size,
        'world_container': runtime['world_container'], 'world_owner': runtime['world_owner']}


def same_world(before, after):
    require(all(before[k] == after[k] for k in before if k != 'log_size')
            and after['log_size'] >= before['log_size'], 'OWNED_WORLD_RESTART_OR_LOG_REPLACEMENT')


def setup(args):
    require(args.run == 't3-r1', 'FIXED_T3_R1_BEFORE_IMPORT')
    require(digest(BASE / 'linked-baseline.json') == BASELINE_SHA, 'FROZEN_BASELINE_CHANGED')
    linked = read_json(BASE / 'linked-baseline.json', True)
    for label in ('build_manifest', 'source_manifest', 'world_runtime', 'thin_summary'):
        require(digest(getattr(args, label)) == getattr(args, label + '_sha256'), 'EXPLICIT_ARTIFACT_SHA')
    thin = read_json(args.thin_summary, True)
    thin_root = args.thin_summary.absolute().parent
    require(args.thin_summary.name == 'summary.json'
            and thin.get('purpose') == PURPOSE and thin.get('profile') == 's3.0.0-dev'
            and thin.get('protocol') == 204 and thin.get('actor_ordinal') == 8
            and thin.get('followup_complete') is True and thin.get('failure') is None
            and thin.get('cleanup_error') is None and thin.get('all_own_leases_cleaned') is True
            and thin.get('only_C2_and_workshop_continuation') is True and thin.get('source_unchanged') is True
            and thin.get('warm_close_fix_verified') is False and thin.get('money') == 10401
            and thin.get('linked_partial_sha256') == linked['old_artifacts_sha256'][linked['partial_summary']]
            and all(thin.get('checks', {}).get(k) == 1 for k in linked['expected_thin_checks']),
            'REVIEWED_THIN8_MUST_COMPLETE_FIRST')
    thin_link_path = thin_root / 'linked-inputs.json'
    require(digest(thin_link_path) == args.thin_linked_sha256, 'EXPLICIT_REVIEWED_THIN_LINKED_SHA')
    thin_link = read_json(thin_link_path, True)
    require(all(thin_link.get(k) == linked[k] for k in ('run_id', 'server_id', 'owner_public_id',
            'actor_account_id', 'expected_final_core', 'C2', 'old_artifacts_sha256', 'partial_summary', 'before44', 'gathers')),
            'THIN8_IMMUTABLE_LINKAGE')
    runtime_pins = thin_link.get('approved_runtime_sources_sha256', {})
    require(set(runtime_pins) == set(linked['runtime_pin_paths'])
            and runtime_pins.get(DEDICATED) == FIXED_SHA and runtime_pins.get(HELPER) == HELPER_SHA,
            'THIN8_ADDRESSED_NEW_HELPER_FIX_REBIND_REQUIRED')
    for name, expected in runtime_pins.items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts
                and re.fullmatch(r'[0-9a-f]{64}', expected) and digest(ROOT / name) == expected, 'REVIEWED_RUNTIME_SOURCE_CHANGED')
    require(read_json(thin_root / 'sources-before.json', True) == runtime_pins
            == read_json(thin_root / 'sources-after.json', True), 'THIN_SOURCE_BINDING')
    for name, expected in linked['old_artifacts_sha256'].items():
        read_json(ROOT / name, True)
        require(digest(ROOT / name) == expected, 'OLD_PARTIAL_ARTIFACT_CHANGED')
    final = read_json(thin_root / 'native-final.json', True)
    require(final.get('core') == linked['expected_final_core']
            and final.get('owner_snapshot', {}).get('owner_public_id') == linked['owner_public_id']
            and final['owner_snapshot'].get('ready') is True, 'EXACT_THIN8_NATIVE_FINAL')
    transports = read_json(thin_root / 'private-transports.json', True)
    require(len(transports) == 1 and transports[0]['metrics'].get('native_exit_code') == 0
            and transports[0]['metrics'].get('lease_cleanup_confirmed') is True, 'THIN8_OWN_LEASE_CLEANUP')
    build, sources = read_json(args.build_manifest), read_json(args.source_manifest)
    require(build.get('ngo') == 204 and build.get('character_format') == 6 and build.get('corpse_format') == 3
            and build.get('source_snapshot_sha256') == args.source_manifest_sha256
            and sources.get('files', {}).get(DEDICATED) == FIXED_SHA
            and sources['files'].get(HELPER) == HELPER_SHA, 'COHERENT_NEW_HELPER_FIX_SOURCE')
    for name, expected in sources['files'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts
                and digest(ROOT / name) == expected, 'BUILD_SOURCE_DRIFT')
    require(re.fullmatch(r'Mac[0-9]+', args.client_build) and int(args.client_build[3:]) >= 24
            and re.fullmatch(r'LinuxARM64r[0-9]+', args.server_build) and int(args.server_build[11:]) >= 11,
            'COHERENT_MAC24_LINUX11_OR_NEWER_REQUIRED')
    client, server = build['builds'][args.client_build], build['builds'][args.server_build]
    require(client.get('compile_pass') is True and server.get('compile_pass') is True
            and Path(client['path']) / client['executable'] == args.client.absolute()
            and client['executable_sha256'] == args.client_sha256, 'COHERENT_COMPILED_CLIENT')
    for entry, names in ((client, (client['executable'], 'Contents/Resources/Data/Managed/Assembly-CSharp.dll')),
            (server, (server['executable'], 'GameAssembly.so', 'DevGameS1Server_Data/il2cpp_data/Metadata/global-metadata.dat'))):
        for name in names:
            path = Path(entry['path']) / name
            require(not any(p.is_symlink() for p in (path, *path.parents)) and path.is_file()
                    and entry['files'].get(name) == digest(path), 'COHERENT_BUNDLE_CHANGED')
    require(Path(server['path']) == ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64'
            and args.client.name == 'DevGameS3' and os.access(args.client, os.X_OK)
            and digest(args.client) == args.client_sha256, 'COHERENT_EXECUTABLE_PATH_SHA')
    require(thin.get('client_sha256') == args.client_sha256
            and thin.get('build_manifest_sha256') == args.build_manifest_sha256
            and thin.get('world_runtime_sha256') == args.world_runtime_sha256, 'SAME_THIN8_COHERENT_WORLD')
    spec = importlib.util.spec_from_file_location('warm8_provenance', ROOT / 'tools/s3/provenance-route.py')
    provenance = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(provenance)  # No imports for --help or CLI refusal.
    native = provenance.native
    values = native.isolated.load(args.run)
    require(values['purpose'] == PURPOSE and values['run_id'] == linked['run_id']
            and values['server'] == linked['server_id'], 'CANONICAL_OLD_ACTOR8_WORLD')
    stand = native.isolated.run_path(args.run)
    runtime = read_json(args.world_runtime, True, 16384)
    match = re.fullmatch(r'runtime-([0-9]{8}-[0-9]{6}-[0-9a-f]{8})-([1-9][0-9]{0,3})\.json', args.world_runtime.name)
    require(args.world_runtime.absolute().parent == stand and match is not None
            and runtime.get('run') == 't3-r1' and runtime.get('run_id') == values['run_id']
            and runtime.get('server_id') == values['server'] and runtime.get('profile') == native.PROFILE
            and runtime.get('protocol_revision') == 204
            and re.fullmatch(r'devgame-s3-qa-[0-9a-f]{12}', runtime.get('world_container', ''))
            and re.fullmatch(r'[0-9a-f]{24}', runtime.get('world_owner', ''))
            and type(runtime.get('world_pid')) is int and runtime['world_pid'] > 1
            and args.world_runtime.stat().st_mtime >= utc(build['captured_utc']), 'OWNED_NEW_WORLD_RUNTIME')
    log = stand / 'logs' / f'{match[1]}-{match[2]}-world.log'
    require(runtime.get('world_log') == str(log) and not log.is_symlink(), 'OWNED_WORLD_LOG_PATH')
    world = world_identity(args, runtime, log)
    with open(log, 'rb') as stream:
        stream.seek(max(0, world['log_size'] - 131072))
        require(b'S1_SERVER_READY s3.0.0-dev' in stream.read(131072), 'COHERENT_WORLD_READY_REQUIRED')
    population = native.read_private(stand / 'private/population.json')
    require(population.get('purpose') == PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True, 'OWNED_POPULATION')
    row = provenance.economy.find(population['accounts'], lambda r: r.get('ordinal') == 8, 'OLD_ACTOR8_REQUIRED')
    require(row.get('kind') == 'economy-basic' and row.get('world_owner') is False
            and row.get('account_id') == linked['actor_account_id']
            and str(uuid.UUID(row['account_id'])) == row['account_id']
            and row['account_id'] != values['owner_account'], 'ORDINARY_OWN_ACTOR8_ONLY')
    credential = native.read_private(stand / 'private/client-08.json', 2048)
    require(set(credential) == {'login', 'email', 'password'}
            and re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
            and credential.get('email') == credential['login'] + '@invalid'
            and re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', '')), 'OWNED_PRIVATE_CREDENTIALS')
    inputs = [BASE / 'linked-baseline.json', args.thin_summary, thin_link_path,
        thin_root / 'sources-before.json', thin_root / 'sources-after.json', thin_root / 'native-final.json',
        thin_root / 'private-transports.json', args.build_manifest, args.source_manifest, args.world_runtime]
    return provenance, values, row, credential, linked, runtime_pins, runtime, log, world, {str(p): digest(p) for p in inputs}


async def run(args):
    provenance, values, row, credential, linked, pins, runtime, log, world, inputs = setup(args)
    economy, native = provenance.economy, provenance.native
    args.ordinal, args.route_id = 8, ROUTE_ID
    args.headless, args.probe_command_limit, args.probe_status_interval, args.probe_metrics_only = True, 160, .2, False
    lock = os.open(native.isolated.run_path('t3-r1') / 'private/.provenance-route.lock', os.O_RDONLY | os.O_NOFOLLOW)
    info = os.fstat(lock)
    require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
            and stat.S_IMODE(info.st_mode) == 0o600, 'EXISTING_OWN_ROUTE_LOCK')
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        await asyncio.to_thread(native.owned_common_preflight, values)
        evidence = BASE / 'runs' / ('warm8-' + uuid.uuid4().hex)
        native.isolated.private_directory(evidence.parent, create=True)
        native.isolated.private_directory(evidence, create=True)
        attempt = evidence.name

        class WarmNative(economy.GuardedNative):
            async def http(self, path, body=None):
                if path == 'sessions/revoke':
                    require(self.lease is not None and body == {k: self.lease[k] for k in ('session_id', 'generation')},
                            'ONLY_OWN_EXACT_LEASE_REVOKE')
                result = await super().http(path, body)
                if path == 'sessions/revoke':
                    self.metrics['own_revoke_ack_observed'] = True
                if path == 'logout':
                    self.metrics['own_logout_ack_observed'] = True
                return result

        class WarmActor(economy.Actor):
            async def boot(self, reconnect=False):
                # Same ordinary admission/arrival path as Actor.boot; only the readonly HTTP ACK recorder differs.
                self.directory = native.isolated.run_path(args.run) / 'private' / ('native-' + uuid.uuid4().hex)
                self.directory.mkdir(mode=0o700)
                native.isolated.private_directory(self.directory)
                self.sequence, self.idle_ready = 0, False
                self.client = WarmNative(args, values, self.directory, credential, row['account_id'])
                native.write_private(self.directory / 'control.json', self.envelope(0, {'kind': 'snapshot'}, 30, owner=''))
                self.active = True
                await asyncio.wait_for(self.client.start(), min(25, self.route.remaining()))
                sample = await self.command({'kind': 'snapshot'}, 'boot', sequence=0, existing=True)
                require(sample.get('owner_public_id') and sample['owner_public_id'] == self.owner, 'NATIVE_OWNER_IDENTITY_MISMATCH')
                arrival = await self.command({'kind': 'arrival', 'choice': 0}, 'arrival-continue')
                require(arrival.get('status') == 'arrival_complete' and arrival.get('arrival_selection_allowed') is False,
                        'ACTUAL_ARRIVAL_NOT_CONFIRMED')
                ready_until = time.monotonic() + min(20, self.route.remaining())
                ready = False
                while time.monotonic() < ready_until:
                    check = await self.command({'kind': 'snapshot'}, 'arrival-avatar-ready-' + str(self.sequence+1))
                    if (check.get('avatar_ready') is True and check.get('life') == 0
                            and check.get('arrival_selection_allowed') is False and check.get('s3_control_blocked') is False):
                        ready = True
                        break
                    await asyncio.sleep(.1)
                require(ready, 'ARRIVAL_AVATAR_NOT_READY')
                closed = await self.command({'kind': 'menu', 'menu': 'close'}, 'close-initial-menu')
                require(closed.get('status') == 'presentation_hook_invoked', 'INITIAL_MENU_NOT_CLOSED')
                await self.refresh('initial' if not reconnect else 'reconnected')
                if self.initial is None:
                    self.initial = {'money': economy.money(self.view), 'uid_hash': economy.uid_hash(economy.inventory(self.view)),
                                    'inventory_count': len(economy.inventory(self.view))}
                self.route.check(self.view['self'].get('publicId') == self.owner, 'OWNER_PUBLIC_ID_BOUND')
                self.idle_ready = True

            async def command(self, *positional, **keywords):
                sample = await super().command(*positional, **keywords)
                # Await may return after a deadline; never count that as an in-window observation.
                self.route.live()
                return sample

            async def refresh(self, label='view'):
                return await super().refresh(attempt + '-' + label)

        class WarmRoute(provenance.ProvenanceRoute):
            warm_until = None
            stop_started = None
            window_proved = False

            def remaining(self):
                remaining = super().remaining()
                return min(remaining, max(0, self.warm_until-time.monotonic())) if self.warm_until is not None else remaining

            async def execute_warm(self):
                a = self.actor
                baseline = linked['expected_final_core']
                self.phase = 'actual-thin8-current-baseline'
                self.check(provenance.core(a.view) == baseline and a.owner == linked['owner_public_id']
                           and economy.money(a.view) == 10401, 'CURRENT_CORE_EQUALS_THIN8_FINAL_NO_REPAIR')
                self.check(provenance.quantity(a.view, linked['C2']['cloth_uid']) == 2, 'EXISTING_G5_CLOTH2_UID_ONLY')
                context_sample = await a.command({'kind': 'snapshot'}, 'C3-linked-thin-owner-context')
                before_context = context(context_sample, a)
                await a.walk(economy.SURFACE_TRADER_BENCH, 'C3-existing-north-bench')
                await a.refresh('C3-before-reservation')
                before = await a.command({'kind': 'snapshot'}, 'C3-before-owner-NV')
                self.check(provenance.core(a.view) == baseline and context(before, a) == before_context,
                           'ORDINARY_MOVEMENT_CORE_PRESERVED')
                before_ids = observed_ids(before)
                self.check(before.get('action_ends') == 0 and before.get('weapon_action') == -1, 'C3_PRE_TIMER_ZERO')
                c3 = self.operation(8, 'C3-interrupted-bandage')
                c1 = str(uuid.uuid5(uuid.UUID(values['run_id']), 'personal-provenance:provenance-native-r1:8:craft-bandage'))
                self.check(c3 not in (linked['C2']['operation'], c1)
                           and before.get('last_action_operation') != c3, 'NEW_STABLE_C3_DISTINCT_FROM_OLD_C1_C2_ACK')
                requested = time.monotonic()
                pending = await a.command({'kind': 'item-action', 'action': 'CraftBandage', 'item': linked['C2']['cloth_uid'],
                    'operation': c3, 'stop_after_pending': True}, 'C3-real-pending')
                response = pending.get('response', {})
                due, server_time = pending.get('action_ends'), pending.get('network_input', {}).get('server_time')
                remaining = response.get('remaining_seconds')
                self.check(pending.get('status') == 'production_pending_observed'
                    and response.get('operation') == c3 and response.get('terminal') is False
                    and response.get('pending_timer_observed') is True and response.get('terminal_success_ack_observed') is False
                    and all(finite(v) for v in (due, server_time, remaining)) and due-server_time >= 8 and remaining >= 8,
                    'C3_REAL_PENDING_AT_LEAST_EIGHT_SECONDS_NO_SUCCESS_ACK')
                self.warm_until = requested + min(remaining, due-server_time)
                self.stop_started = time.monotonic()
                self.live()
                native.write_private(evidence / 'private-C3-pending.json', pending)
                await a.stop()
                self.check(a.transports[-1]['metrics'].get('lease_cleanup_confirmed') is True
                           and a.transports[-1]['metrics'].get('own_revoke_ack_observed') is True
                           and a.transports[-1]['metrics'].get('own_logout_ack_observed') is True
                           and a.transports[-1]['metrics'].get('native_exit_code') == 0, 'FIRST_OWN_NATIVE_LEASE_CLEANED')
                self.live()
                await a.boot(reconnect=True)
                warm = await a.command({'kind': 'snapshot'}, 'C3-warm-owner-NV')
                self.live()
                after_ids = observed_ids(warm)
                current_server_time = warm.get('network_input', {}).get('server_time')
                elapsed = time.monotonic()-self.stop_started
                self.check(finite(current_server_time) and server_time <= current_server_time < due
                           and elapsed < 120 and time.monotonic() <= self.warm_until,
                           'ACTUAL_WARM_TIMER_ZERO_OBSERVED_BEFORE_OLD_DUE_AND_DETACHED_FREEZE')
                self.check(warm.get('action_ends') == 0 and warm.get('weapon_action') == -1
                           and a.owner == linked['owner_public_id']
                           and provenance.core(a.view) == baseline and provenance.quantity(a.view, linked['C2']['cloth_uid']) == 2,
                           'WARM_SAME_OWNER_CORE_CLOTH_TIMER_ZERO')
                after_context = context(warm, a)
                self.check(after_context != before_context, 'FRESH_OWNER_PROJECTION_CLIENT_CONTEXT')
                same_world(world, world_identity(args, runtime, log))
                self.live()
                self.window_proved = True
                native.write_private(evidence / 'private-warm-window.json', {'before': before, 'pending': pending,
                    'after': warm, 'before_ids_observation': before_ids, 'after_ids_observation': after_ids,
                    'before_client_context': before_context, 'after_client_context': after_context,
                    'old_due': due, 'before_server_time': server_time, 'after_server_time': current_server_time,
                    'elapsed_after_stop_seconds': elapsed, 'same_network_id_required': False,
                    'direct_server_instance_identity_proved': False, 'persisted_body_id_checked': False})
                self.warm_until = None  # Warm-window proof is complete; replay may follow ordinary movement.
                self.phase = 'same-C3-fresh-negative'
                await self.outside('C3-replay-away-from-workbench', from_workbench=True)
                replay_before = await a.command({'kind': 'snapshot'}, 'C3-fresh-reject-baseline')
                self.check((replay_before.get('last_action_operation'), replay_before.get('last_action_result')) != (c3, 2)
                           and replay_before.get('action_ends') == 0, 'C3_OLD_ACK_CANNOT_SATISFY_NEW_REJECTION')
                rejected = await self.intent('CraftBandage', 'C3-reservation-replay-reject', uid=linked['C2']['cloth_uid'],
                    operation=c3, replay=True, result=2)
                self.check(rejected['response'].get('owner_nv_before') != rejected['response'].get('owner_nv_after')
                           and rejected['response'].get('timer_cycle_observed') is False, 'C3_FRESH_REJECT_TWO_NO_NEW_TIMER')
                await a.refresh('C3-final-readback')
                final = await a.command({'kind': 'snapshot'}, 'C3-final-NV')
                self.check(provenance.core(a.view) == baseline and provenance.quantity(a.view, linked['C2']['cloth_uid']) == 2
                           and final.get('action_ends') == 0 and final.get('last_action_operation') == c3
                           and final.get('last_action_result') == 2 and context(final, a) == after_context,
                           'C3_EXACT_CORE_MONEY_MATERIAL_PRESERVED_AFTER_FRESH_REJECT')
                same_world(world, world_identity(args, runtime, log))
                native.write_private(evidence / 'native-final.json', {'core': provenance.core(a.view), 'owner_snapshot': final})
                native.write_private(evidence / 'root-typed-C3-readback-required.json', {
                    'purpose': PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
                    'actor_ordinal': 8, 'actor_id': row['account_id'], 'thin_summary_sha256': args.thin_summary_sha256,
                    'request': {'operation': c3, 'action': 'CraftBandage', 'item': linked['C2']['cloth_uid'],
                        'target_wire': (1 << 64)-1, 'body_part_wire': 0}, 'fresh_reject': rejected['response'],
                    'core': baseline, 'actual_durable_readback_performed': False,
                    'required': ['C3 reservation exactly once, cancelled Craft null, same Cloth2/money/core; no new XP or items',
                        'Production DeterministicId(C3,"complete"), result and completion event absent',
                        'Persisted BodyID against prior typed before; no direct server GameObject-instance proof',
                        'Keep old C2 and new C3 operations/outcomes separate; immutable old artifacts unchanged']})

        route = WarmRoute(args, values, evidence, row, credential, time.monotonic())
        route.actor = WarmActor(route, 8, row, credential)
        route.actor.owner = linked['owner_public_id']
        route.actors = {8: route.actor}
        for sig in (signal.SIGINT, signal.SIGTERM):
            asyncio.get_running_loop().add_signal_handler(sig, route.interrupted.set)
        native.write_private(evidence / 'sources-before.json', pins)
        native.write_private(evidence / 'input-sha256.json', inputs)
        heartbeat = asyncio.create_task(route.heartbeat())
        failure = cleanup = None
        try:
            await route.actor.boot()
            await route.execute_warm()
        except Exception as error:
            failure = economy.code(error)
        finally:
            route.warm_until = None  # Cleanup must finish even when the short proof window expires.
            route.interrupted.set()
            heartbeat.cancel()
            await asyncio.gather(heartbeat, return_exceptions=True)
            try:
                if route.actor.active:
                    await route.actor.stop()
            except Exception as error:
                cleanup = economy.code(error)
        current = {p: digest(ROOT / p) for p in pins}
        native.write_private(evidence / 'sources-after.json', current)
        changed = any(digest(Path(p)) != sha for p, sha in inputs.items()) or any(
            digest(ROOT / p) != sha for p, sha in linked['old_artifacts_sha256'].items())
        failure = failure or ('FROZEN_INPUT_CHANGED' if changed else None) or ('SOURCE_CHANGED_DURING_WARM8' if current != pins else None)
        clean = len(route.actor.transports) == 2 and all(t['metrics'].get('lease_cleanup_confirmed') is True
            and t['metrics'].get('own_revoke_ack_observed') is True and t['metrics'].get('own_logout_ack_observed') is True
            and t['metrics'].get('native_exit_code') == 0 for t in route.actor.transports)
        complete = failure is None and cleanup is None and clean and route.window_proved
        summary = {'purpose': PURPOSE, 'profile': native.PROFILE, 'protocol': 204, 'actor_ordinal': 8,
            'warm8_native_window_complete': complete, 'failure': failure, 'cleanup_error': cleanup,
            'failure_step': route.step if failure else None, 'checks': dict(route.checks),
            'native_sessions': len(route.actor.transports), 'all_two_own_leases_cleaned': clean,
            'client_sha256': args.client_sha256, 'build_manifest_sha256': args.build_manifest_sha256,
            'world_runtime_sha256': args.world_runtime_sha256, 'thin_summary_sha256': args.thin_summary_sha256,
            'elapsed_seconds': round(time.monotonic()-route.started, 3), 'source_unchanged': current == pins,
            'inputs_unchanged': not changed, 'durable_typed_C3_readback_pending': True,
            'same_persisted_body_verified': False, 'direct_server_instance_identity_proved': False,
            'network_ids_only_observations': True, 'no_new_Gather_or_quest_requests': True,
            'craft_completion_absence_durable_verified': False, 'requested_only_C3_reservation_and_replay': True, 't3_go': False}
        native.write_private(evidence / 'summary.json', summary)
        native.write_private(evidence / 'private-transports.json', route.actor.transports)
        print('Warm8: ' + ('native warm window complete; typed C3 pending' if complete else 'not verified')
              + '; ' + str(evidence / 'summary.json'))
        return 0 if complete else 1
    finally:
        os.close(lock)


def main():
    parser = argparse.ArgumentParser(description=__doc__, epilog='--help/отказ без --execute не импортирует runtime и ничего не подключает.')
    parser.add_argument('--execute', action='store_true', help='Только в разрешённом root runtime окне после successful thin8')
    parser.add_argument('--run', required=True, choices=('t3-r1',))
    parser.add_argument('--client', required=True, type=Path)
    parser.add_argument('--client-sha256', required=True)
    parser.add_argument('--client-build', required=True)
    parser.add_argument('--server-build', required=True)
    for label in ('build-manifest', 'source-manifest', 'world-runtime', 'thin-summary'):
        parser.add_argument('--' + label, required=True, type=Path)
        parser.add_argument('--' + label + '-sha256', required=True)
    parser.add_argument('--thin-linked-sha256', required=True, help='Exact reviewed addressed linked-inputs.json из successful thin8; не auto-rebind')
    parser.add_argument('--seconds', type=int, default=240)
    args = parser.parse_args()
    sha_names = ('client_sha256', 'build_manifest_sha256', 'source_manifest_sha256', 'world_runtime_sha256',
                 'thin_summary_sha256', 'thin_linked_sha256')
    if not args.execute or not 120 <= args.seconds <= 600 or any(not re.fullmatch(r'[0-9a-f]{64}', getattr(args, k)) for k in sha_names):
        parser.error('Нужны явный --execute, SHA64hex, deadline120..600; runtime после отдельного reviewed thin8')
    try:
        return asyncio.run(run(args))
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z][A-Z0-9_]{2,95}', str(error)) else 'WARM8_SETUP_REJECTED'
        print('Warm8: ' + code, file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
