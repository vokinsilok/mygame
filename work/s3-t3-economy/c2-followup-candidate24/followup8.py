#!/usr/bin/env python3
"""STAGED: только сохранённый C2 actor8 и незавершённый workshop; запуск отдельно разрешает root."""
import argparse
import asyncio
from datetime import datetime, timezone
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import signal
import stat
import sys
import time
import uuid

sys.dont_write_bytecode = True
BASE = Path(__file__).resolve().parent
ROOT = BASE.parents[2]
OLD_ROUTE = 'provenance-native-r1'
DEDICATED = 'apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs'
FIXED_SHA = '652bd1bb9aec55a76fd99812147fc4f91b6a7ae75015a44b0bc9f6ec9b4f3224'


def require(condition, code):
    if not condition:
        raise ValueError(code)


def digest(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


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
    return json.loads(raw)


def utc(value):
    result = datetime.fromisoformat(value.replace('Z', '+00:00'))
    require(result.tzinfo is not None, 'BUILD_TIME_WITHOUT_ZONE')
    return result.timestamp()


def old_operation(run_id, label):
    return str(uuid.uuid5(uuid.UUID(run_id), f'personal-provenance:{OLD_ROUTE}:8:{label}'))


def setup(args):
    require(args.run == 't3-r1', 'CANONICAL_T3_R1_REQUIRED_BEFORE_LOAD')
    linked = read_json(BASE / 'linked-inputs.json', True)
    for name, expected in linked['old_artifacts_sha256'].items():
        path = ROOT / name
        read_json(path, True)
        require(digest(path) == expected, 'IMMUTABLE_PARTIAL_CHANGED')
    partial = read_json(ROOT / linked['partial_summary'], True)
    require(partial['checks'] == linked['expected_checks'] and len(partial['checks']) == 31
            and sum(partial['checks'].values()) == 164 and partial['failure'] == 'NATIVE_PROBE_FAILED'
            and partial['failure_step'] == '8:C2-reservation-only-replay-reject'
            and partial['native_sessions'] == 2 and partial['all_own_leases_cleaned'] is True
            and partial['lease_cleanup_confirmed'] is True and partial['cleanup_error'] is None
            and partial['C1_sale_actual_total'] == 1 and partial['craft_replay_fresh_ack_gap'] is False,
            'PARTIAL_PREFIX_NOT_EXACT')
    transports = read_json(ROOT / linked['transports'], True)
    require(len(transports) == 2 and all(t['metrics'].get('lease_cleanup_confirmed') is True
            and t['metrics'].get('native_exit_code') == 0 for t in transports), 'PARTIAL_CLEANUP')
    require(read_json(ROOT / linked['old_sources_before'], True)
            == read_json(ROOT / linked['old_sources_after'], True), 'PARTIAL_SOURCE_DRIFT')
    for name, expected in linked['approved_runtime_sources_sha256'].items():
        require(digest(ROOT / name) == expected, 'REVIEWED_RUNTIME_SOURCE_CHANGED')
    require(digest(ROOT / DEDICATED) == FIXED_SHA, 'CLOSE_FIX_NOT_APPLIED')
    for key in ('build_manifest', 'source_manifest', 'world_runtime'):
        require(digest(getattr(args, key)) == getattr(args, key + '_sha256'), 'COHERENT_ARTIFACT_SHA')
    build, sources = read_json(args.build_manifest), read_json(args.source_manifest)
    require(build.get('ngo') == 204 and build.get('character_format') == 6 and build.get('corpse_format') == 3
            and build.get('source_snapshot_sha256') == args.source_manifest_sha256
            and sources.get('files', {}).get(DEDICATED) == FIXED_SHA, 'FIXED_BUILD_SOURCE_BINDING')
    for name, expected in sources['files'].items():
        require(not Path(name).is_absolute() and '..' not in Path(name).parts
                and digest(ROOT / name) == expected, 'BUILD_SOURCE_DRIFT')
    require(re.fullmatch(r'Mac[0-9]+', args.client_build) and int(args.client_build[3:]) > 23
            and re.fullmatch(r'LinuxARM64r[0-9]+', args.server_build)
            and int(args.server_build[11:]) > 10, 'NEW_COHERENT_BUILD_REQUIRED')
    client, server = build['builds'][args.client_build], build['builds'][args.server_build]
    require(client.get('compile_pass') is True and server.get('compile_pass') is True, 'BUILD_NOT_COMPILED')
    require(Path(client['path']) / client['executable'] == args.client.absolute()
            and client['executable_sha256'] == args.client_sha256, 'CLIENT_BUILD_BINDING')
    selected = ((client, (client['executable'], 'Contents/Resources/Data/Managed/Assembly-CSharp.dll')),
                (server, (server['executable'], 'GameAssembly.so', 'DevGameS1Server_Data/il2cpp_data/Metadata/global-metadata.dat')))
    for entry, paths in selected:
        for name in paths:
            path = Path(entry['path']) / name
            require(not any(p.is_symlink() for p in (path, *path.parents)) and path.is_file()
                    and entry['files'].get(name) == digest(path), 'COHERENT_BUNDLE_CHANGED')
    require(Path(server['path']) == ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64', 'CONTROLLER_MOUNT_PATH')
    require(args.client.name == 'DevGameS3' and os.access(args.client, os.X_OK)
            and digest(args.client) == args.client_sha256, 'CLIENT_EXECUTABLE_SHA')
    # Runtime imports occur only after the frozen source/bundle guards, never for --help.
    spec = importlib.util.spec_from_file_location('c2_followup_provenance', ROOT / 'tools/s3/provenance-route.py')
    provenance = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(provenance)
    native = provenance.native
    values = native.isolated.load(args.run)
    require(args.run == 't3-r1' and values['run_id'] == linked['run_id']
            and values['server'] == linked['server_id'] and values['purpose'] == provenance.PURPOSE,
            'CANONICAL_OLD_ACTOR8_SCOPE')
    runtime = native.read_private(args.world_runtime, 16384)
    stand = native.isolated.run_path(args.run)
    match = re.fullmatch(r'runtime-([0-9]{8}-[0-9]{6}-[0-9a-f]{8})-([1-9][0-9]{0,3})\.json', args.world_runtime.name)
    require(args.world_runtime.absolute().parent == stand and match is not None
            and runtime.get('run') == 't3-r1' and runtime.get('run_id') == values['run_id']
            and runtime.get('server_id') == values['server'] and runtime.get('profile') == native.PROFILE
            and runtime.get('protocol_revision') == 204
            and re.fullmatch(r'devgame-s3-qa-[0-9a-f]{12}', runtime.get('world_container', ''))
            and re.fullmatch(r'[0-9a-f]{24}', runtime.get('world_owner', ''))
            and type(runtime.get('world_pid')) is int and runtime['world_pid'] > 1,
            'OWNED_CURRENT_WORLD_BINDING')
    require(args.world_runtime.stat().st_mtime >= utc(build['captured_utc'])
            > linked['failure_unix_seconds'], 'OLD_WORLD_OR_BUILD_REJECTED')
    os.kill(runtime['world_pid'], 0)  # Read-only liveness; does not launch/stop the controller.
    log = stand / 'logs' / f'{match[1]}-{match[2]}-world.log'
    require(runtime.get('world_log') == str(log) and not log.is_symlink(), 'WORLD_LOG_BINDING')
    with os.fdopen(os.open(log, os.O_RDONLY | os.O_NOFOLLOW), 'rb') as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and stat.S_IMODE(info.st_mode) == 0o600,
                'WORLD_LOG_PRIVACY')
        stream.seek(max(0, info.st_size - 131072))
        require(b'S1_SERVER_READY s3.0.0-dev' in stream.read(131072), 'FIXED_WORLD_READY_NOT_OBSERVED')
    population = native.read_private(stand / 'private/population.json')
    require(population.get('purpose') == provenance.PURPOSE and population.get('run_id') == values['run_id']
            and population.get('server_id') == values['server'] and population.get('seeded') is True,
            'OWNED_POPULATION')
    row = provenance.economy.find(population['accounts'], lambda r: r.get('ordinal') == 8, 'OLD_ACTOR8_MISSING')
    require(row.get('kind') == 'economy-basic' and row.get('world_owner') is False
            and row.get('account_id') == linked['actor_account_id']
            and str(uuid.UUID(row['account_id'])) == row['account_id']
            and row['account_id'] != values['owner_account'], 'OLD_ORDINARY_ACTOR8_ONLY')
    credential = native.read_private(stand / 'private/client-08.json', 2048)
    require(set(credential) == {'login', 'email', 'password'}
            and re.fullmatch(r's3_[0-9a-f]{20}', credential.get('login', ''))
            and credential.get('email') == credential['login'] + '@invalid'
            and re.fullmatch(r'[A-Za-z0-9_-]{43}', credential.get('password', '')), 'PRIVATE_CREDENTIAL_SCHEMA')
    return provenance, values, row, credential, linked


async def run(args):
    provenance, values, row, credential, linked = setup(args)
    economy, native = provenance.economy, provenance.native
    args.ordinal, args.route_id = 8, OLD_ROUTE
    args.headless, args.probe_command_limit, args.probe_status_interval, args.probe_metrics_only = True, 160, .2, False
    lock = os.open(native.isolated.run_path('t3-r1') / 'private/.provenance-route.lock', os.O_RDONLY | os.O_NOFOLLOW)
    info = os.fstat(lock)
    require(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
            and stat.S_IMODE(info.st_mode) == 0o600, 'EXISTING_PRIVATE_ROUTE_LOCK')
    try:
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        await asyncio.to_thread(native.owned_common_preflight, values)
        evidence = BASE / 'runs' / ('followup8-' + uuid.uuid4().hex)
        native.isolated.private_directory(evidence.parent, create=True)
        native.isolated.private_directory(evidence, create=True)
        attempt = evidence.name

        class FollowupActor(economy.Actor):
            async def refresh(self, label='view'):
                return await super().refresh(attempt + '-' + label)

        class Followup(provenance.ProvenanceRoute):
            async def execute_followup(self):
                a = self.actor
                baseline = linked['last_core']
                self.phase = 'same-old-C2'
                self.check(provenance.core(a.view) == baseline, 'CURRENT_CORE_EQUALS_LINKED_PARTIAL')
                run = economy.find(a.view['runs'], lambda r: r['id'] == linked['workshop']['id'], 'OLD_WORKSHOP_MISSING')
                self.check(run == linked['workshop'] and run['status'] == 0 and not run['group'], 'OLD_WORKSHOP_UNCHANGED')
                ready = await a.command({'kind': 'snapshot'}, 'followup8-pre-C2-timer')
                self.check(ready.get('action_ends') == 0 and ready.get('weapon_action') == -1
                           and ready.get('owner_public_id') == linked['owner_public_id'], 'ACTUAL_CANCELLED_TIMER_ZERO')
                c2 = linked['C2']
                self.check((ready.get('last_action_operation'), ready.get('last_action_result'))
                           != (c2['operation'], 2), 'C2_FRESH_ACK_BASELINE_AVAILABLE')
                rejected = await self.intent('CraftBandage', 'C2-reservation-only-replay-reject', uid=c2['cloth_uid'],
                                             operation=c2['operation'], replay=True, result=2)
                await a.refresh('C2-fresh-reject')
                timer = await a.command({'kind': 'snapshot'}, 'followup8-post-C2-timer')
                self.check(provenance.core(a.view) == baseline and provenance.quantity(a.view, c2['cloth_uid']) == 2
                           and timer.get('action_ends') == 0 and rejected['response'].get('timer_cycle_observed') is False,
                           'OLD_C2_REJECT_NO_TIMER_ITEM_OR_MONEY_DELTA')
                native.write_private(evidence / 'private-C2-outcome.json', {'baseline': baseline,
                    'request': c2, 'response': rejected['response'], 'after': provenance.core(a.view), 'timer': timer})
                self.phase = 'old-workshop-completion'
                await self.services('followup8-workshop-return')
                await self.submit(run['id'], 'metal', linked['metal_a'], 2, 'submit-workshop-metal-a')
                await self.submit(run['id'], 'metal', linked['metal_b'], 1, 'submit-workshop-metal-b')
                self.check(provenance.quantity(a.view, linked['metal_b']) == 1
                           and provenance.quantity(a.view, linked['seed_metal']) == 6, 'OLD_METAL_REMAINDER_AND_SEED_PRESERVED')
                await self.complete(run['id'], 250, 'complete-workshop')
                self.check(provenance.core(a.view) == linked['expected_final_core'] and economy.money(a.view) == 10401
                           and not a.view.get('rewards')
                           and any(q['id'] == 'zastava-supply-repeat' for q in a.view.get('questDefinitions', [])),
                           'FOLLOWUP_EXACT_FINAL_CORE_AND_ACCESS')
                final = await a.command({'kind': 'snapshot'}, 'followup8-final-NV')
                native.write_private(evidence / 'native-final.json', {'core': provenance.core(a.view), 'owner_snapshot': final})
                native.write_private(evidence / 'root-typed-readback-required.json', {
                    'purpose': provenance.PURPOSE, 'run_id': values['run_id'], 'server_id': values['server'],
                    'actor_ordinal': 8, 'actor_id': row['account_id'], 'linked_inputs_sha256': digest(BASE / 'linked-inputs.json'),
                    'partial_summary': linked['partial_summary'], 'partial_summary_sha256': linked['old_artifacts_sha256'][linked['partial_summary']],
                    'linked_before': linked['before44'], 'C2': c2, 'C2_response': rejected['response'],
                    'initial_core': baseline, 'expected_final_core': provenance.core(a.view), 'quest_requests': self.requests,
                    'new_gather_or_craft_events': [], 'cold_C2_outcome_only': True, 'warm_close_fix_verified': False,
                    'required': ['Decode persisted Format6; exact UID/template/parent/H/M/qty/money against linked original before and native final',
                        'Link five old Gather events/receipts/provenance and C1 reservation/completion/sale/history from immutable partial artifacts',
                        'C2 reservation once, deterministic complete/event/result absent, material Cloth2 unchanged, current Craft null',
                        'New submit2+1 and complete250 receipts once each; operation fingerprints/actor/run/item/count from production typed records',
                        'Exact XP from original before44; no extra XP from C2 reject or request replays; no owner-NV XP estimate',
                        'No warm-close/C3/stock/AI damage/recovery/load/soak claim']})

        route = Followup(args, values, evidence, row, credential, time.monotonic())
        route.actor = FollowupActor(route, 8, row, credential)
        route.actor.owner = linked['owner_public_id']
        route.actors = {8: route.actor}
        sources = {p: digest(ROOT / p) for p in linked['approved_runtime_sources_sha256']}
        native.write_private(evidence / 'sources-before.json', sources)
        native.write_private(evidence / 'linked-inputs.json', linked)
        for sig in (signal.SIGINT, signal.SIGTERM):
            asyncio.get_running_loop().add_signal_handler(sig, route.interrupted.set)
        heartbeat = asyncio.create_task(route.heartbeat())
        failure = cleanup = None
        try:
            await route.actor.boot()
            await route.execute_followup()
        except Exception as error:
            failure = economy.code(error)
        finally:
            route.interrupted.set()
            heartbeat.cancel()
            await asyncio.gather(heartbeat, return_exceptions=True)
            try:
                if route.actor.active:
                    await route.actor.stop()
            except Exception as error:
                cleanup = economy.code(error)
        current = {p: digest(ROOT / p) for p in sources}
        native.write_private(evidence / 'sources-after.json', current)
        if not all(digest(ROOT / p) == sha for p, sha in linked['old_artifacts_sha256'].items()):
            failure = failure or 'LINKED_PARTIAL_CHANGED_DURING_RUN'
        failure = failure or ('SOURCE_CHANGED_DURING_FOLLOWUP' if sources != current else None)
        clean = len(route.actor.transports) == 1 and all(t['metrics'].get('lease_cleanup_confirmed') is True
            and t['metrics'].get('native_exit_code') == 0 for t in route.actor.transports)
        summary = {'purpose': provenance.PURPOSE, 'profile': native.PROFILE, 'protocol': 204, 'actor_ordinal': 8,
            'followup_complete': failure is None and cleanup is None and clean, 'failure': failure,
            'failure_step': route.step if failure else None, 'cleanup_error': cleanup, 'all_own_leases_cleaned': clean,
            'client_sha256': args.client_sha256, 'build_manifest_sha256': args.build_manifest_sha256,
            'world_runtime_sha256': args.world_runtime_sha256, 'elapsed_seconds': round(time.monotonic()-route.started, 3),
            'linked_partial_sha256': linked['old_artifacts_sha256'][linked['partial_summary']],
            'checks': dict(route.checks), 'quest_operations': self_requests(route), 'commands': route.actor.commands,
            'money': economy.money(route.actor.view) if route.actor.view else None,
            'uid_hash': economy.uid_hash(economy.inventory(route.actor.view)) if route.actor.view else None,
            'source_unchanged': sources == current, 'only_C2_and_workshop_continuation': True,
            'warm_close_fix_verified': False, 'durable_typed_readback_pending': True, 't3_go': False}
        native.write_private(evidence / 'summary.json', summary)
        native.write_private(evidence / 'private-transports.json', route.actor.transports)
        print('C2 followup8: ' + ('complete; typed readback pending' if summary['followup_complete'] else 'not verified')
              + '; ' + str(evidence / 'summary.json'))
        return 0 if summary['followup_complete'] else 1
    finally:
        os.close(lock)


def self_requests(route):
    return [{'action': r['action'], 'operation': r['operation']} for r in route.requests]


def main():
    parser = argparse.ArgumentParser(description=__doc__, epilog='Никаких запусков без отдельного разрешённого root окна. --help не импортирует runner.')
    parser.add_argument('--execute', action='store_true', help='Явное включение только после разрешения runtime окна')
    parser.add_argument('--run', required=True, choices=('t3-r1',))
    parser.add_argument('--client', type=Path, required=True)
    parser.add_argument('--client-sha256', required=True)
    parser.add_argument('--client-build', required=True, help='Новый MacN, N>23 в coherent manifest')
    parser.add_argument('--server-build', required=True, help='Новый LinuxARM64rN, N>10 в coherent manifest')
    for label in ('build-manifest', 'source-manifest', 'world-runtime'):
        parser.add_argument('--' + label, type=Path, required=True)
        parser.add_argument('--' + label + '-sha256', required=True)
    parser.add_argument('--seconds', type=int, default=300)
    args = parser.parse_args()
    if not args.execute or not 120 <= args.seconds <= 600 or any(not re.fullmatch(r'[0-9a-f]{64}', getattr(args, name))
            for name in ('client_sha256', 'build_manifest_sha256', 'source_manifest_sha256', 'world_runtime_sha256')):
        parser.error('Требуются явный --execute, SHA64hex, deadline120..600; runtime разрешает root отдельно')
    try:
        return asyncio.run(run(args))
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch(r'[A-Z][A-Z0-9_]{2,95}', str(error)) else 'FOLLOWUP_SETUP_REJECTED'
        print('C2 followup8: ' + code, file=sys.stderr)
        return 1


if __name__ == '__main__':
    raise SystemExit(main())
