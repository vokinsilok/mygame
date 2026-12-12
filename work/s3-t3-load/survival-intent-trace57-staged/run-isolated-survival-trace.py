#!/usr/bin/env python3
"""Явный lifecycle только собственного изолированного S3 QA-мира."""
import argparse
import base64
import fcntl
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import select
import signal
import socket
import stat
import subprocess
import sys
import time
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[3]
spec = importlib.util.spec_from_file_location('s3_isolated', ROOT / 'tools/s3/isolated-world.py')
isolated = importlib.util.module_from_spec(spec)
spec.loader.exec_module(isolated)
DOCKER = ['docker', '--context', 'desktop-linux']
BUILD = ROOT / 'apps/unity/DevGame/Builds/S1/linux-arm64'
RELEASES = ROOT.parent / 'DevGame-local-s3-qa/releases'


def weapon_fault_plan(values, source):
    if source is None:
        return None
    path = Path(os.path.abspath(source))
    private = isolated.run_path(values['run']) / 'private'
    if (path.parent != private or not re.fullmatch(r'weapon-fault-plan-[0-9a-f]{32}\.json', path.name)
            or any(p.is_symlink() for p in (path, *path.parents))):
        raise RuntimeError('S3_QA_WEAPON_PLAN_PATH')
    plan = isolated.read_json(path, private=True)
    if (set(plan) != {'purpose', 'run_id', 'server_id', 'actor_ordinal', 'actor_id', 'fire_operation', 'load_operation', 'case_id'}
            or plan.get('purpose') != isolated.PURPOSE or plan.get('run_id') != values['run_id']
            or plan.get('server_id') != values['server'] or plan.get('actor_ordinal') != 4
            or not re.fullmatch(r'[a-zA-Z0-9_-]{1,48}', plan.get('case_id', ''))):
        raise RuntimeError('S3_QA_WEAPON_PLAN_IDENTITY')
    population = isolated.read_json(private / 'population.json', private=True)
    rows = [row for row in population.get('accounts', []) if row.get('ordinal') == 4]
    if (population.get('purpose') != isolated.PURPOSE or population.get('run_id') != values['run_id']
            or population.get('server_id') != values['server'] or population.get('seeded') is not True
            or population.get('initial_profile', 'baseline') != 'baseline'
            or population.get('sustain_supplies', False) is not False
            or len(rows) != 1 or rows[0].get('world_owner') is not False or rows[0].get('kind') != 'society-ready'
            or rows[0].get('account_id') != plan['actor_id']):
        raise RuntimeError('S3_QA_WEAPON_ACTOR_NOT_ORDINAL_FOUR')
    for key in ('actor_id', 'fire_operation', 'load_operation'):
        value = uuid.UUID(plan[key])
        if value.int == 0 or str(value) != plan[key]:
            raise RuntimeError('S3_QA_WEAPON_OPERATION_INVALID')
    if plan['fire_operation'] == plan['load_operation']:
        raise RuntimeError('S3_QA_WEAPON_OPERATION_COLLISION')
    return plan


def wrong_world_trace_profile(values, enabled):
    if not enabled:
        return False
    if (type(enabled) is not bool or values.get('purpose') != isolated.PURPOSE or values.get('run') != 't3-r1'
            or values.get('root') != str(ROOT) or values.get('ready') is not True
            or values.get('initial_profile', 'baseline') != 'baseline' or values.get('sustain_supplies', False) is not False
            or not re.fullmatch(r'[0-9a-f]{32}', values.get('run_id', '')) or uuid.UUID(values['run_id']).int == 0
            or not isinstance(values.get('owner_account'), str)):
        raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_REQUIRES_EXISTING_T3_R1')
    for key in ('server', 'foreign_server', 'owner_account'):
        value = uuid.UUID(values[key])
        if value.int == 0 or str(value) != values[key] or values[key] == isolated.DEFAULT_SERVER:
            raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_IDENTITY')
    if values['server'] == values['foreign_server']:
        raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_FOREIGN_NAMESPACE')
    population = isolated.read_json(isolated.run_path('t3-r1') / 'private/population.json', private=True)
    rows = population.get('accounts', [])
    if (population.get('purpose') != isolated.PURPOSE or population.get('run_id') != values['run_id']
            or population.get('server_id') != values['server'] or population.get('seeded') is not True
            or not isinstance(rows, list) or len(rows) != 50
            or not all(isinstance(row, dict) and type(row.get('ordinal')) is int and isinstance(row.get('account_id'), str) for row in rows)
            or {row.get('ordinal') for row in rows} != set(range(50))
            or len({row.get('account_id') for row in rows}) != 50
            or sum(row.get('world_owner') is False for row in rows) != 49
            or not any(row.get('ordinal') == 0 and row.get('world_owner') is True
                       and row.get('account_id') == values['owner_account'] for row in rows)):
        raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_OWNED_POPULATION_REQUIRED')
    for row in rows:
        account = uuid.UUID(row['account_id'])
        if account.int == 0 or str(account) != row['account_id']:
            raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_POPULATION_IDENTITY')
    return True


def auction_race_plan(values, source):
    if source is None:
        return None
    wrong_world_trace_profile(values, True)  # Только existing owned t3-r1/population50; без запуска trace.
    path = Path(os.path.abspath(source))
    isolated.private_directory(path.parent)
    plan = isolated.read_json(path, private=True)
    if (set(plan) != {'purpose', 'run', 'run_id', 'server_id', 'profile', 'protocol', 'actors', 'operations'}
            or plan['purpose'] != 'devgame-s3-finalcases-race-v1' or plan['run'] != 't3-r1'
            or plan['run_id'] != values['run_id'] or plan['server_id'] != values['server']
            or plan['profile'] != isolated.PROFILE or plan['protocol'] != 204
            or not isinstance(plan['actors'], dict) or not isinstance(plan['operations'], dict)
            or set(plan['actors']) != {'11', '12'} or set(plan['operations']) != {'11', '12'}):
        raise RuntimeError('S3_QA_RACE_PLAN_SCHEMA')
    population = isolated.read_json(isolated.run_path('t3-r1') / 'private/population.json', private=True)
    for ordinal in (11, 12):
        row = next(r for r in population['accounts'] if r['ordinal'] == ordinal)
        expected = str(uuid.uuid5(uuid.UUID(values['run_id']), f'finalcases:auction-r1:{ordinal}:buy'))
        if plan['actors'][str(ordinal)] != row['account_id'] or plan['operations'][str(ordinal)] != expected:
            raise RuntimeError('S3_QA_RACE_FIXED_ORDINAL_OPERATION')
    return dict(plan, source=str(path), sha256=hashlib.sha256(path.read_bytes()).hexdigest())


def survival_trace_plan(values, source):
    if source is None:
        return None
    path = Path(os.path.abspath(source))
    private = isolated.run_path(values['run']) / 'private'
    if (values.get('run') != 't3-load-meshy-r1' or values.get('root') != str(ROOT)
            or values.get('run_id') != 'bc9ee4be9d0d45328050e01786dadb67'
            or values.get('server') != '8c602664-a183-4e3e-8b49-37dc65132e67'
            or values.get('ready') is not True or values.get('sustain_supplies') is not True
            or values.get('initial_profile','baseline') != 'baseline' or path.parent != private
            or not re.fullmatch(r'survival-trace-plan-[0-9a-f]{32}[.]json',path.name)
            or any(p.is_symlink() for p in (path,*path.parents))):
        raise RuntimeError('SURVIVAL_TRACE_EXISTING_OWNED_LOAD_ONLY')
    plan = isolated.read_json(path,private=True)
    if (set(plan) != {'purpose','run_id','server_id','actor_ordinal','actor_id','operation','case_id'}
            or plan['purpose'] != isolated.PURPOSE or plan['run_id'] != values['run_id']
            or plan['server_id'] != values['server'] or plan['actor_ordinal'] != 5
            or not re.fullmatch(r'[a-zA-Z0-9_-]{1,48}',plan['case_id'])):
        raise RuntimeError('SURVIVAL_TRACE_FIXED_PLAN')
    for key in ('actor_id','operation'):
        parsed=uuid.UUID(plan[key])
        if parsed.int==0 or str(parsed)!=plan[key]:raise RuntimeError('SURVIVAL_TRACE_CANONICAL_GUID')
    population=isolated.read_json(private/'population.json',private=True)
    if (population.get('run_id')!=values['run_id'] or population.get('server_id')!=values['server']
            or population.get('seeded') is not True or len(population.get('accounts',[]))!=50
            or len([row for row in population['accounts'] if row.get('ordinal')==5 and row.get('account_id')==plan['actor_id']])!=1):
        raise RuntimeError('SURVIVAL_TRACE_EXISTING_ACTOR5')
    raw=path.read_bytes();return dict(plan,source=str(path),sha256=hashlib.sha256(raw).hexdigest())


class Route:
    def __init__(self, name, phases=None, qa_weapon_fault_plan=None, qa_wrong_world_trace=False, qa_auction_race_plan=None, qa_survival_trace_plan=None):
        self.values = isolated.load(name)
        if qa_wrong_world_trace and qa_weapon_fault_plan is not None:
            raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_FORBIDS_WEAPON_FAULT')
        self.wrong_world_trace = wrong_world_trace_profile(self.values, qa_wrong_world_trace)
        self.trace_identity = tuple(self.values[key] for key in ('run_id', 'server', 'foreign_server', 'owner_account')) if self.wrong_world_trace else None
        self.weapon_fault = weapon_fault_plan(self.values, qa_weapon_fault_plan)
        self.auction_race = auction_race_plan(self.values, qa_auction_race_plan)
        self.survival_trace = survival_trace_plan(self.values, qa_survival_trace_plan)
        if self.survival_trace and (self.auction_race or self.weapon_fault or self.wrong_world_trace):raise RuntimeError('SURVIVAL_TRACE_FORBIDS_OTHER_TRACE_FAULT')
        if self.auction_race and (self.weapon_fault or self.wrong_world_trace):
            raise RuntimeError('S3_QA_RACE_FORBIDS_OTHER_FAULT_TRACE')
        self.run, self.directory, self.phases = name, isolated.run_path(name), phases
        self.lock = os.open(self.directory / '.route.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        fcntl.flock(self.lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        self.common = self.world = None
        self.count, self.handled = 0, set()
        self.session = time.strftime('%Y%m%d-%H%M%S') + '-' + os.urandom(4).hex()
        self.owner = os.urandom(12).hex()
        self.name = 'devgame-s3-qa-' + os.urandom(6).hex()
        self.image = json.loads((ROOT / 'tools/s1/runtime-image.arm64.lock.json').read_text())['image_id']
        result = subprocess.run(DOCKER + ['image', 'inspect', self.image, '--format', '{{.Id}}'],
                                capture_output=True, text=True, timeout=10)
        if result.returncode or result.stdout.strip() != self.image:
            raise RuntimeError('S3_QA_IMAGE_UNAVAILABLE')

    def spawn(self, command, env, label):
        self.count += 1
        path = self.directory / 'logs' / (self.session + '-' + str(self.count) + '-' + label + '.log')
        fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as log:
            process = subprocess.Popen(command, env=env, stdout=log, stderr=subprocess.STDOUT, start_new_session=True)
        return process, path

    def common_ready(self):
        try:
            opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
            with opener.open('http://127.0.0.1:5280/s1/v1/releases/current', timeout=2) as response:
                compatibility = json.load(response)['compatibility']
                return (compatibility.get('profile_id') == 's3'
                        and compatibility.get('profile_revision') == isolated.PROFILE
                        and compatibility.get('profile_sha256') == 'fbee582889c3872ac082a4d5416a62d04199d45f51f969b5d4903f1f18128d11')
        except Exception:
            return False

    def start_common(self):
        if self.common and self.common.poll() is None:
            return
        with socket.socket() as probe:
            if probe.connect_ex(('127.0.0.1', 5280)) == 0:
                raise RuntimeError('S3_QA_COMMON_PORT_BUSY')
        env = isolated.child_environment(self.values)
        env['DEVGAME_RELEASE_ROOT'] = str(RELEASES)
        self.common, _ = self.spawn(['dotnet', str(ROOT / 'apps/common-server/bin/Release/net10.0/CommonServer.dll')], env, 'common')
        deadline = time.monotonic() + 30
        while time.monotonic() < deadline:
            if self.common.poll() is not None:
                raise RuntimeError('S3_QA_COMMON_EXITED')
            if self.common_ready():
                print('S3_QA_COMMON_READY s3.0.0-dev', flush=True)
                return
            time.sleep(.2)
        raise RuntimeError('S3_QA_COMMON_TIMEOUT; нужен фактический S3 QA release')

    def start_world(self):
        if self.world and self.world.poll() is None:
            return
        self.values = isolated.load(self.run)
        if self.survival_trace and survival_trace_plan(self.values,self.survival_trace['source']) != self.survival_trace:raise RuntimeError('SURVIVAL_TRACE_PLAN_CHANGED')
        if self.auction_race and auction_race_plan(self.values, self.auction_race['source']) != self.auction_race:
            raise RuntimeError('S3_QA_RACE_RESTART_PLAN_CHANGED')
        if self.wrong_world_trace:
            wrong_world_trace_profile(self.values, True)
            if tuple(self.values[key] for key in ('run_id', 'server', 'foreign_server', 'owner_account')) != self.trace_identity:
                raise RuntimeError('S3_QA_WRONG_WORLD_TRACE_NAMESPACE_CHANGED')
        if not self.values.get('owner_account'):
            raise RuntimeError('S3_QA_OWNER_BOOTSTRAP_MISSING; сначала --prepare-population')
        binary = BUILD / 'DevGameS1Server'
        if binary.is_symlink() or not binary.is_file() or not os.access(binary, os.X_OK):
            raise RuntimeError('S3_QA_LINUX_BUNDLE_MISSING')
        with binary.open('rb') as stream:
            header = stream.read(20)
        if header[:5] != b'\x7fELF\x02' or int.from_bytes(header[18:20], 'little') != 183:
            raise RuntimeError('S3_QA_LINUX_ARCHITECTURE')
        if not (BUILD / 'UnityPlayer.so').is_file() or not (BUILD / 'DevGameS1Server_Data').is_dir():
            raise RuntimeError('S3_QA_LINUX_BUNDLE_INCOMPLETE')
        with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
            probe.bind(('127.0.0.1', 7977))
        env = isolated.environment(self.values, container=True)
        if self.survival_trace:
            env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S3_QA_SURVIVAL_TRACE_OPERATION=self.survival_trace['operation'],DEVGAME_S3_QA_SURVIVAL_TRACE_ACTOR=self.survival_trace['actor_id'])
        if self.auction_race:
            env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S3_QA_AUCTION_RACE_TRACE='1')
            for role in ('11', '12'):
                env['DEVGAME_S3_QA_RACE_OP' + role] = self.auction_race['operations'][role]
                env['DEVGAME_S3_QA_RACE_ACTOR' + role] = self.auction_race['actors'][role]
        if self.wrong_world_trace:
            env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S3_QA_WRONG_WORLD_TRACE='1')
        if self.weapon_fault is not None:
            env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S3_QA_WEAPON_FAULT='1',
                DEVGAME_S3_QA_FAULT_ACTOR=self.weapon_fault['actor_id'],
                DEVGAME_S3_QA_FIRE_FAULT_OPERATION=self.weapon_fault['fire_operation'],
                DEVGAME_S3_QA_LOAD_ACK_DROP_OPERATION=self.weapon_fault['load_operation'])
        for key in ('DEVGAME_PLATFORM_DB', 'ASPNETCORE_URLS'):
            env.pop(key, None)
        env.update(DEVGAME_GAME_BIND='0.0.0.0', DEVGAME_GAME_PORT='7777', DEVGAME_LOCAL_CONTAINER='1')
        transport = ROOT.parent / 'DevGame-local-s2/transport'
        if any(p.is_symlink() for p in (transport, *transport.parents)) or not transport.is_dir() or stat.S_IMODE(transport.stat().st_mode) != 0o700:
            raise RuntimeError('S3_QA_TLS_DIRECTORY_REJECTED')
        for file, key in [('server-cert.pem', 'DEVGAME_S2_TLS_CERTIFICATE_BASE64'), ('server-key.pem', 'DEVGAME_S2_TLS_PRIVATE_KEY_BASE64')]:
            source = transport / file
            info = source.lstat()
            if not stat.S_ISREG(info.st_mode) or stat.S_IMODE(info.st_mode) != 0o600 or info.st_uid != os.getuid() or info.st_nlink != 1:
                raise RuntimeError('S3_QA_TLS_FILE_REJECTED')
            env[key] = base64.b64encode(source.read_bytes()).decode('ascii')
        private = self.directory / 'private' / ('.docker-env-' + os.urandom(6).hex())
        if any('\n' in str(v) or '\r' in str(v) for v in env.values()):
            raise RuntimeError('S3_QA_ENV_REJECTED')
        isolated.private_write(private, ''.join(k + '=' + str(v) + '\n' for k, v in env.items()))
        command = DOCKER + ['run', '--rm', '--init', '--sig-proxy=false', '--platform', 'linux/arm64',
                            '--name', self.name, '--label', 'devgame.s3.qa=' + isolated.PURPOSE,
                            '--label', 'devgame.s3.run=' + self.values['run_id'],
                            '--label', 'devgame.s3.owner=' + self.owner, '--cap-drop', 'ALL',
                            '--security-opt', 'no-new-privileges', '--read-only', '--tmpfs', '/tmp:rw,nosuid,size=256m',
                            '--publish', '127.0.0.1:7977:7777/udp', '--env-file', str(private),
                            '--mount', 'type=bind,src=' + str(BUILD) + ',dst=/game,readonly', self.image, '--s1-server', '-job-worker-count', '2']
        if self.weapon_fault is not None:
            command += ['--s3-qa-weapon-fault', self.weapon_fault['fire_operation']]
        try:
            self.world, log = self.spawn(command, isolated.child_environment(self.values), 'world')
            deadline = time.monotonic() + 60
            while time.monotonic() < deadline:
                if self.world.poll() is not None:
                    raise RuntimeError('S3_QA_WORLD_EXITED')
                with log.open('rb') as stream:
                    stream.seek(max(0, log.stat().st_size - 131072))
                    tail = stream.read().decode(errors='replace')
                if 'S1_SERVER_BOOT_FAILED' in tail:
                    raise RuntimeError('S3_QA_WORLD_BOOT_FAILED')
                if 'S1_SERVER_READY s3.0.0-dev' in tail:
                    state = {'world_container': self.name, 'world_owner': self.owner,
                             'world_image': self.image, 'world_log': str(log), 'world_pid': self.world.pid,
                             'common_pid': self.common.pid if self.common else None,
                             'server_id': self.values['server'], 'run_id': self.values['run_id'],
                             'run': self.run, 'profile': isolated.PROFILE, 'protocol_revision': 204}
                    if self.survival_trace:
                        state['qa_survival_trace'] = {key:self.survival_trace[key] for key in ('purpose','sha256','operation','actor_ordinal','case_id')}
                    if self.wrong_world_trace:
                        state['qa_wrong_world_trace'] = True  # Startup opt-in, не доказательство trace event/ACK.
                    if self.auction_race:
                        state['qa_auction_race_trace'] = {'purpose': self.auction_race['purpose'], 'plan_sha256': self.auction_race['sha256']}
                    if self.weapon_fault is not None:
                        state['qa_weapon_fault'] = {key: self.weapon_fault[key] for key in ('fire_operation', 'load_operation', 'actor_ordinal', 'case_id')}
                    isolated.private_write(self.directory / ('runtime-' + self.session + '-' + str(self.count) + '.json'), json.dumps(state))
                    print('S3_QA_WORLD_READY s3.0.0-dev NGO204', flush=True)
                    return
                time.sleep(.2)
            raise RuntimeError('S3_QA_WORLD_TIMEOUT')
        finally:
            private.unlink(missing_ok=True)

    def owned_world(self):
        result = subprocess.run(DOCKER + ['inspect', self.name], capture_output=True, text=True, timeout=5)
        if result.returncode:
            if re.search(r'no such (object|container)', result.stderr + result.stdout, re.I):
                return None
            raise RuntimeError('S3_QA_WORLD_OWNERSHIP_UNCONFIRMED')
        details = json.loads(result.stdout)[0]
        labels = details.get('Config', {}).get('Labels', {}) or {}
        if (details.get('Name') != '/' + self.name or details.get('Config', {}).get('Image') != self.image
                or labels.get('devgame.s3.qa') != isolated.PURPOSE
                or labels.get('devgame.s3.run') != self.values['run_id']
                or labels.get('devgame.s3.owner') != self.owner):
            raise RuntimeError('S3_QA_WORLD_FOREIGN_CONTAINER_RETAINED')
        return details

    def stop_world(self):
        state = self.owned_world()
        if state and state.get('State', {}).get('Running'):
            target = state['Id']
            subprocess.run(DOCKER + ['exec', target, '/bin/sh', '-c', 'touch /tmp/devgame-s1.stop'],
                           stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=5)
            deadline = time.monotonic() + 15
            while time.monotonic() < deadline:
                state = self.owned_world()
                if not state or not state.get('State', {}).get('Running'):
                    break
                time.sleep(.25)
            else:
                # Повторная проверка меток непосредственно перед fallback только своего ID.
                state = self.owned_world()
                if state and state['Id'] == target:
                    subprocess.run(DOCKER + ['stop', '--timeout', '10', target],
                                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=15, check=True)
        if self.world and self.world.poll() is None:
            self.world.wait(timeout=20)
        state = self.owned_world()
        if state and state.get('State', {}).get('Running'):
            raise RuntimeError('S3_QA_WORLD_STILL_RUNNING')
        print('S3_QA_WORLD_STOPPED; БД сохранены', flush=True)

    def stop_common(self):
        if self.common and self.common.poll() is None:
            self.common.terminate()
            self.common.wait(timeout=15)
        print('S3_QA_COMMON_STOPPED', flush=True)

    def command(self, command):
        if command == 'world-restart':
            self.stop_world()
            self.start_world()
        elif command == 'world-stop':
            self.stop_world()
        elif command == 'world-start':
            self.start_world()
        elif command == 'common-stop':
            self.stop_common()
        elif command == 'common-start':
            self.start_common()
        elif command == 'up':
            self.start_common()
            self.start_world()
        elif command == 'status':
            print('S3_QA_STATUS common=' + str(bool(self.common and self.common.poll() is None))
                  + ' world=' + str(bool(self.world and self.world.poll() is None)), flush=True)
        else:
            raise RuntimeError('S3_QA_COMMAND_REJECTED')

    def phase(self):
        if not self.phases:
            return
        path = self.phases / 'request.json'
        if not path.exists():
            return
        request = isolated.read_json(path, private=True)
        nonce, number = request.get('nonce'), request.get('number')
        if (request.get('purpose') != isolated.PURPOSE or request.get('run_id') != self.values['run_id']
                or not isinstance(nonce, str) or not re.fullmatch(r'[0-9a-f]{32,128}', nonce)
                or type(number) is not int or number < 1):
            raise RuntimeError('S3_QA_PHASE_REJECTED')
        key = (nonce, number)
        if key in self.handled:
            return
        if request.get('phase') not in ('world-restart', 'world-stop', 'world-start', 'common-stop', 'common-start'):
            raise RuntimeError('S3_QA_PHASE_REJECTED')
        self.command(request['phase'])
        self.handled.add(key)
        isolated.replace_private(self.phases / 'response.json', {'phase': request['phase'], 'nonce': nonce,
                                  'number': number, 'purpose': isolated.PURPOSE,
                                  'run_id': self.values['run_id'], 'completed': True})

    def close(self):
        try:
            self.stop_world()
        finally:
            try:
                self.stop_common()
            finally:
                os.close(self.lock)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['up'])
    parser.add_argument('--run', required=True)
    parser.add_argument('--prepare-population', action='store_true')
    parser.add_argument('--sustain-supplies', action='store_true')
    parser.add_argument('--load-sites', type=Path,
                        help='Actual Editor load-sites report; только первый new load/soak prepare+sustain')
    parser.add_argument('--initial-profile', choices=('baseline', 'calendar-offline-v1'), default='baseline')
    parser.add_argument('--common-only', action='store_true')
    parser.add_argument('--phases', type=Path)
    parser.add_argument('--qa-weapon-fault-plan', type=Path, help='Local private ordinal4 Fire/ACK fault plan, default off')
    parser.add_argument('--qa-wrong-world-trace', action='store_true',
                        help='Явный readonly WrongWorld trace только готового owned t3-r1, default off; без weapon fault')
    parser.add_argument('--qa-auction-race-plan', type=Path, help='Private fixed ordinal11/12 readonly trace plan, default off')
    parser.add_argument('--qa-survival-trace-plan',type=Path,required=True,help='Existing owned load actor5 one-operation observation only')
    args = parser.parse_args()
    if (args.run!='t3-load-meshy-r1' or args.prepare_population or args.sustain_supplies or args.load_sites is not None or args.initial_profile!='baseline' or args.common_only or args.qa_weapon_fault_plan or args.qa_wrong_world_trace or args.qa_auction_race_plan):parser.error('survival trace: existing load actor5 only, no seed or other trace/fault')
    if args.qa_auction_race_plan and (args.run != 't3-r1' or args.common_only or args.prepare_population
            or args.sustain_supplies or args.load_sites is not None or args.initial_profile != 'baseline'
            or args.qa_weapon_fault_plan is not None or args.qa_wrong_world_trace):
        parser.error('--qa-auction-race-plan: existing owned t3-r1 only, no prepare/supplies/calendar/fault/other trace')
    if args.load_sites is not None and (not args.prepare_population or not args.sustain_supplies
            or not re.fullmatch(r't3-(load|soak)-[a-z0-9][a-z0-9-]{0,35}', args.run)
            or args.initial_profile != 'baseline' or args.qa_weapon_fault_plan is not None
            or args.qa_wrong_world_trace):
        parser.error('--load-sites: только первый new t3-load-*/t3-soak-* prepare+sustain, без t3-r1/calendar/fault/trace')
    if args.sustain_supplies and args.load_sites is None:
        parser.error('--sustain-supplies требует actual --load-sites report до запуска services')
    if args.qa_wrong_world_trace and (args.run != 't3-r1' or args.common_only or args.prepare_population
            or args.sustain_supplies or args.initial_profile != 'baseline' or args.qa_weapon_fault_plan is not None):
        parser.error('--qa-wrong-world-trace: только готовый owned t3-r1/dedicated, без prepare/supplies/calendar/common-only/weapon-fault')
    if args.initial_profile == 'calendar-offline-v1':
        prepared = isolated.load(args.run)
        if (not args.prepare_population or args.sustain_supplies or args.run not in ('t3-calendar-r1', 't3-calendar-r2')
                or prepared.get('initial_profile') != args.initial_profile or prepared.get('owner_account')
                or (isolated.run_path(args.run) / 'private/population.json').exists()):
            parser.error('calendar-offline-v1: только first --prepare-population нового t3-calendar-r1/t3-calendar-r2')
    if args.prepare_population and isolated.load(args.run).get('initial_profile', 'baseline') != args.initial_profile:
        parser.error('initial-profile не совпадает с новым namespace')
    if args.qa_weapon_fault_plan and (args.common_only or args.prepare_population):
        parser.error('--qa-weapon-fault-plan требует уже готовый stand и dedicated без нового seed')
    if args.sustain_supplies and not args.prepare_population:
        parser.error('--sustain-supplies требует --prepare-population и новый стенд')
    if args.sustain_supplies:
        prepared = isolated.load(args.run)
        if (prepared.get('owner_account') or prepared.get('sustain_supplies')
                or (isolated.run_path(args.run) / 'private/population.json').exists()):
            parser.error('--sustain-supplies разрешён только для нового стенда без population')
    if args.load_sites is not None:
        validate = getattr(isolated, 'load_sites_report', None)
        if not callable(validate):
            parser.error('--load-sites требует reviewed layout-staged isolated-world interface')
        try:
            validate(args.load_sites)  # Только owned report/current scene SHA, до Route/Docker/common.
        except (OSError, ValueError, RuntimeError, KeyError, TypeError):
            parser.error('--load-sites report не подтверждён; services не запускались')
    if args.phases:
        isolated.private_directory(args.phases)
    route = Route(args.run, args.phases, args.qa_weapon_fault_plan, args.qa_wrong_world_trace, args.qa_auction_race_plan, args.qa_survival_trace_plan)
    try:
        route.start_common()
        if args.prepare_population:
            command = [sys.executable, str(ROOT / 'tools/s3/isolated-world.py'), 'population', '--run', args.run]
            if args.sustain_supplies:
                command += ['--prepare-population', '--sustain-supplies']
            if args.load_sites is not None:
                command += ['--load-sites', str(args.load_sites)]
            if args.initial_profile == 'calendar-offline-v1':
                command += ['--prepare-population', '--initial-profile', args.initial_profile]
            subprocess.run(command, check=True)
            route.values = isolated.load(args.run)
        if not args.common_only:
            route.start_world()
        print('S3_QA_ROUTE_READY; stdin: up, world-restart/stop/start, common-stop/start, status, quit', flush=True)
        while True:
            route.phase()
            ready, _, _ = select.select([sys.stdin], [], [], .2)
            if ready:
                line = sys.stdin.readline()
                if not line or line.strip() == 'quit':
                    break
                route.command(line.strip())
    finally:
        route.close()


if __name__ == '__main__':
    signal.signal(signal.SIGTERM, lambda *_: (_ for _ in ()).throw(KeyboardInterrupt()))
    signal.signal(signal.SIGHUP, lambda *_: (_ for _ in ()).throw(KeyboardInterrupt()))
    try:
        main()
    except KeyboardInterrupt:
        print('S3_QA_ROUTE_STOPPED; PostgreSQL и сохранения сохранены', flush=True)
    except Exception as error:
        print('S3_QA_ROUTE_FAILED ' + (str(error) if isinstance(error, RuntimeError) else type(error).__name__), file=sys.stderr)
        raise SystemExit(1)
