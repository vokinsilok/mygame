#!/usr/bin/env python3
"""T2: существующий load helper + независимое наблюдение 10 active × 300с, без lifecycle мира."""
import argparse
import asyncio
import contextlib
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import secrets
import signal
import stat
import subprocess
import sys
import time
import urllib.request
import uuid

ROOT = Path(__file__).resolve().parents[2]
BASE = ROOT / 'work/s2-isolated'
PROFILE = 's2.0.2-dev'
DOCKER = ['docker', '--context', 'desktop-linux']
STALE_SECONDS = 6
ACTIVITY_SECONDS = 45
ERROR_LINE = re.compile(r'\b(?:S2_WORLD_COMMIT_OUTCOME_PENDING|S2_CHARACTER_COMMIT_OUTCOME_PENDING|S2_COMBAT_COMMIT_PENDING)\b|\b[A-Za-z0-9_.]*Exception\b|Assertion failed|Caught fatal signal|(?:^|\s)Error:|\b(?:Shader|Compute shader) error\b|\b(?:COMMIT_UNKNOWN|COMMIT_RESULT_UNKNOWN|commitunknown)\b|\bS[12]_[A-Z0-9_]*(?:FAILED|COMMIT_UNKNOWN|COMMIT_RESULT_UNKNOWN|INVARIANT)\b', re.IGNORECASE)


class Rejected(Exception):
    pass


def require(value, code):
    if not value:
        raise Rejected(code)


def secure_directory(path):
    require(not any(p.is_symlink() for p in (path, *path.parents)), 'PRIVATE_SYMLINK')
    info = path.stat()
    require(stat.S_ISDIR(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o700
            and info.st_uid == os.getuid(), 'PRIVATE_DIRECTORY')


def read_private(path, maximum=4 * 1024 * 1024):
    secure_directory(path.parent)
    fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
    with os.fdopen(fd, 'rb') as stream:
        info = os.fstat(stream.fileno())
        require(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
                and info.st_uid == os.getuid() and info.st_nlink == 1
                and 0 < info.st_size <= maximum, 'PRIVATE_FILE')
        raw = stream.read(maximum + 1)
    require(len(raw) <= maximum, 'PRIVATE_FILE_SIZE')
    def unique(pairs):
        result = {}
        for key, value in pairs:
            require(key not in result, 'JSON_DUPLICATE')
            result[key] = value
        return result
    return json.loads(raw, object_pairs_hook=unique)


def write_private(path, value, replace=False):
    target = path.with_name('.' + path.name + '-' + secrets.token_hex(6)) if replace else path
    fd = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    os.fchmod(fd, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2, allow_nan=False)
        stream.write('\n')
    if replace:
        os.replace(target, path)


def number(value):
    return type(value) in (int, float) and math.isfinite(value) and value >= 0


def load_module(path):
    spec = importlib.util.spec_from_file_location('s2_existing_load', path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def runtime_metadata(run):
    require(re.fullmatch(r'[a-z0-9][a-z0-9-]{0,47}', run), 'RUN_NAME')
    directory = BASE / run
    secure_directory(directory)
    candidates = list(directory.glob('runtime-*.json'))
    require(bool(candidates), 'RUNTIME_METADATA_MISSING')
    path = max(candidates, key=lambda p: p.lstat().st_mtime_ns)
    data = read_private(path, 65536)
    required = {'world_container', 'world_owner', 'world_image', 'world_log', 'server_id',
                'run', 'profile', 'protocol_revision', 'world_pid', 'common_pid'}
    require(required <= data.keys(), 'RUNTIME_METADATA_FIELDS_MISSING')
    require(data['run'] == run and data['profile'] == PROFILE and data['protocol_revision'] == 202, 'RUNTIME_PROFILE')
    require(re.fullmatch(r'devgame-s2-qa-[0-9a-f]{10}', data['world_container']), 'RUNTIME_CONTAINER_NAME')
    require(re.fullmatch(r'[0-9a-f]{24}', data['world_owner']), 'RUNTIME_OWNER')
    require(re.fullmatch(r'sha256:[0-9a-f]{64}', data['world_image']), 'RUNTIME_IMAGE')
    server = uuid.UUID(data['server_id'])
    require(server.int != 0 and str(server) == data['server_id']
            and str(server) != '75e6925e-44e7-4786-9a25-6cb21ff6f904', 'RUNTIME_SERVER')
    for key in ('world_pid', 'common_pid'):
        require(type(data[key]) is int and data[key] > 1, 'RUNTIME_PID')
    match = re.fullmatch(r'runtime-(.+)-([0-9]+)\.json', path.name)
    log = Path(data['world_log'])
    require(match and log.is_absolute() and log.parent == directory
            and log.name == match[1] + '-' + match[2] + '-world.log', 'RUNTIME_LOG_BINDING')
    with (ROOT / 'tools/s1/runtime-image.arm64.lock.json').open() as stream:
        require(json.load(stream)['image_id'] == data['world_image'], 'RUNTIME_IMAGE_LOCK')
    return directory, path, data, log


def docker_call(args, timeout=8):
    result = subprocess.run(DOCKER + args, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            text=True, timeout=timeout)
    require(result.returncode == 0 and len(result.stdout) < 65536, 'DOCKER_READ_FAILED')
    return result.stdout


def container_identity(meta, expected_id=None, timeout=8):
    template = '\n'.join(('{{json .Id}}', '{{json .Name}}', '{{json .Config.Image}}',
        '{{json (index .Config.Labels "devgame.s1.owner")}}',
        '{{json (index .Config.Labels "devgame.s1.local")}}',
        '{{json (index .Config.Labels "devgame.s2.qa")}}', '{{json .State.Running}}'))
    rows = docker_call(['inspect', '--format', template, meta['world_container']], timeout=timeout).splitlines()
    require(len(rows) == 7, 'CONTAINER_INSPECT_FORMAT')
    ident, name, image, owner, local, qa, running = [json.loads(row) for row in rows]
    require(name == '/' + meta['world_container'] and image == meta['world_image'] and running is True
            and owner == meta['world_owner'] and local == 'true' and qa == 'true', 'CONTAINER_NOT_OWNED')
    require(re.fullmatch(r'[0-9a-f]{64}', ident) and (expected_id is None or ident == expected_id), 'CONTAINER_REPLACED')
    return ident


def size_bytes(text):
    match = re.fullmatch(r'\s*([0-9]+(?:\.[0-9]+)?)\s*([kMGT]?B|[KMGT]iB)\s*', text)
    require(match, 'DOCKER_SIZE_FORMAT')
    unit = match[2]
    scale = {'B': 1, 'kB': 1000, 'MB': 1000**2, 'GB': 1000**3, 'TB': 1000**4,
             'KiB': 1024, 'MiB': 1024**2, 'GiB': 1024**3, 'TiB': 1024**4}[unit]
    return round(float(match[1]) * scale)


def docker_sample(meta, ident, deadline=math.inf):
    until = min(time.monotonic() + 8, deadline)
    require(until > time.monotonic(), 'HARD_BUDGET')
    container_identity(meta, ident, timeout=max(.01, until - time.monotonic()))
    require(until > time.monotonic(), 'HARD_BUDGET')
    row = json.loads(docker_call(['stats', '--no-stream', '--no-trunc', '--format', '{{json .}}', ident],
                               timeout=max(.01, until - time.monotonic())))
    require(row.get('Container') == ident and row.get('Name') == meta['world_container'], 'STATS_OTHER_CONTAINER')
    cpu = float(row['CPUPerc'].removesuffix('%'))
    require(number(cpu), 'DOCKER_CPU_FORMAT')
    net = row['NetIO'].split('/')
    require(len(net) == 2, 'DOCKER_NETWORK_FORMAT')
    return {'observed_at': time.monotonic(), 'cpu_percent': cpu,
            'memory_bytes_reported': size_bytes(row['MemUsage'].split('/')[0]),
            'rx_bytes_reported': size_bytes(net[0]), 'tx_bytes_reported': size_bytes(net[1])}


class WorldLog:
    def __init__(self, path):
        secure_directory(path.parent)
        fd = os.open(path, os.O_RDONLY | os.O_NOFOLLOW)
        self.stream = os.fdopen(fd, 'rb')
        info = os.fstat(fd)
        require(stat.S_ISREG(info.st_mode) and stat.S_IMODE(info.st_mode) == 0o600
                and info.st_uid == os.getuid() and info.st_nlink == 1, 'WORLD_LOG_FILE')
        self.path = path
        self.identity = (info.st_dev, info.st_ino)
        self.start = self.offset = info.st_size
        self.stream.seek(self.start)
        self.pending = b''
        self.rows = []
        self.error_lines = 0

    def poll(self):
        info = os.fstat(self.stream.fileno())
        actual = self.path.lstat()
        require(stat.S_ISREG(actual.st_mode) and stat.S_IMODE(actual.st_mode) == 0o600
                and actual.st_uid == os.getuid() and actual.st_nlink == 1
                and (actual.st_dev, actual.st_ino) == self.identity
                and (info.st_dev, info.st_ino) == self.identity and info.st_size >= self.offset, 'WORLD_LOG_REPLACED')
        while True:
            chunk = self.stream.read(65536)
            if not chunk:
                break
            self.offset += len(chunk)
            pieces = (self.pending + chunk).split(b'\n')
            self.pending = pieces.pop()
            require(len(self.pending) <= 65536, 'WORLD_LOG_LINE_LIMIT')
            for line in pieces:
                require(len(line) <= 65536, 'WORLD_LOG_LINE_LIMIT')
                text = line.decode('utf-8', errors='replace')
                if ERROR_LINE.search(text):
                    self.error_lines += 1
                if 'S2_WORLD_METRICS ' not in text:
                    continue
                row = json.loads(text.split('S2_WORLD_METRICS ', 1)[1])
                keys = ('updates', 'network_ticks', 'connected_sessions', 'simulated_bodies', 'elapsed_seconds',
                        'update_cpu_ms_p95', 'update_cpu_ms_p99', 'frame_interval_ms_p95', 'frame_interval_ms_p99', 'working_set_bytes')
                require(all(number(row.get(k)) for k in keys), 'WORLD_METRICS_FORMAT')
                self.rows.append(dict(observed_at=time.monotonic(), **{k: row[k] for k in keys}))
                require(len(self.rows) <= 250, 'WORLD_METRICS_LIMIT')


class Observer:
    def __init__(self, config):
        self.config = config
        self.clients = {}
        self.data = {}
        self.failures = []
        self.steady_start = self.measurement_end = None
        self.cleanup_started = False
        self.concurrency = []

    def fail(self, code):
        if code not in self.failures:
            self.failures.append(code)
        if not self.cleanup_started:
            os.kill(os.getpid(), signal.SIGTERM)  # Собственный worker, штатный handler существующего helper.

    def register(self, client):
        self.clients[client.index] = client
        self.data[client.index] = {'timeline': [], 'unity_error_lines': 0, 'reader_eof_before_stop': False,
                                   'progress': {}, 'max_progress_gap_seconds': {k: 0 for k in ('frames', 'accepted_sequence', 'replication_changes', 'movement_metres', 'action_attempts')}}

    def line(self, client, line):
        if len(line) > 65536:
            self.fail('NATIVE_LINE_LIMIT')
            return
        text = line.decode('utf-8', errors='replace')
        if ERROR_LINE.search(text):
            self.data[client.index]['unity_error_lines'] += 1
            self.fail('UNITY_ERROR_LINE')
        if 'S2DRIVER ' not in text or self.cleanup_started:
            return
        try:
            source = json.loads(text.split('S2DRIVER ', 1)[1])
            require(type(source.get('load_ordinal')) is int and source['load_ordinal']==client.index, 'NATIVE_LOAD_ORDINAL_MISMATCH')
            counters = {'frames': source.get('max_frames'), 'native_seconds': source.get('elapsed_connected'),
                        'accepted_sequence': source.get('accepted_sequence'), 'replication_changes': source.get('replication_changes'),
                        'movement_metres': source.get('movement_metres'), 'action_attempts': source.get('action_attempts')}
            require(all(number(v) for v in counters.values()), 'NATIVE_COUNTER_FORMAT')
            row = dict(observed_at=time.monotonic(), **counters,
                life=source.get('life'), connected=source.get('connected') is True,
                avatar_ready=source.get('avatar_ready') is True, streaming_ready=source.get('streaming_ready') is True,
                waiting=source.get('waiting') is True, npc_ready=source.get('mutant_ready') is True,
                npc_health=source.get('mutant_health'))
            data = self.data[client.index]
            data['timeline'].append(row)
            require(len(data['timeline']) <= 256, 'NATIVE_TIMELINE_LIMIT')
            if row['connected']:
                data['clock_offset'] = min(data.get('clock_offset', math.inf), row['observed_at'] - row['native_seconds'])
                data['last_source_at'] = row['native_seconds'] + data['clock_offset']
                row['estimated_source_age_at_receipt'] = max(0, row['observed_at'] - data['last_source_at'])
                if row['life'] != 0:
                    self.fail('NON_CONSCIOUS_NATIVE')
                if row['npc_ready'] and row['npc_health'] != 0:
                    self.fail('NPC_NOT_CLEARED_BY_GAMEPLAY')
            for key in data['max_progress_gap_seconds']:
                state = data['progress'].setdefault(key, {'value': counters[key], 'at': row['observed_at']})
                require(counters[key] >= state['value'], 'NATIVE_COUNTER_REGRESSED')
                threshold = .5 if key == 'movement_metres' else 1
                if counters[key] - state['value'] >= threshold:
                    state.update(value=counters[key], at=row['observed_at'])
        except (ValueError, KeyError, Rejected):
            self.fail('INVALID_NATIVE_SAMPLE')

    def ready(self, client, now):
        timeline = self.data[client.index]['timeline']
        if len(timeline) < 2 or client.proc is None or client.proc.returncode is not None or not client.lease:
            return False
        first, last = timeline[0], timeline[-1]
        return (now - self.data[client.index].get('last_source_at', -math.inf) <= STALE_SECONDS
                and now - last['observed_at'] <= STALE_SECONDS and last['connected'] and last['avatar_ready']
                and last['streaming_ready'] and last['life'] == 0 and last['npc_ready'] and last['npc_health'] == 0
                and all(last[k] > first[k] for k in ('frames', 'accepted_sequence', 'replication_changes'))
                and last['accepted_sequence'] > 0 and last['native_seconds'] >= 2)

    def stop_began(self):
        if not self.cleanup_started:
            self.cleanup_started = True
            self.measurement_end = time.monotonic()

    async def monitor(self):
        next_record = 0
        while not self.cleanup_started:
            now = time.monotonic()
            if any(c.metrics['errors'] for c in self.clients.values()):
                self.fail('HELPER_CLIENT_ERROR')
            for c in self.clients.values():
                if c.proc is not None and c.proc.returncode is not None:
                    self.fail('EARLY_NATIVE_EXIT')
            leases = [tuple(c.lease.get(k) for k in ('account_id', 'session_id', 'generation')) for c in self.clients.values() if c.lease]
            ready = sum(self.ready(c, now) for c in self.clients.values())
            catalog = getattr(self, 'catalog', None)
            catalog_ready = bool(catalog and now - catalog['at'] <= STALE_SECONDS and catalog['online'] == self.config['count'])
            all_ready = (len(self.clients) == self.config['count'] and ready == self.config['count']
                         and len(leases) == self.config['count'] and len(set(leases)) == self.config['count']
                         and len({lease[0] for lease in leases}) == self.config['count']
                         and len({lease[1] for lease in leases}) == self.config['count'] and catalog_ready)
            if self.steady_start is None and all_ready:
                self.steady_start = now
                for data in self.data.values():
                    data['steady_first'] = dict(data['timeline'][-1])
                    for state in data['progress'].values():
                        state['at'] = now
            if self.steady_start is not None:
                if not all_ready:
                    self.fail('STEADY_UNDER_COUNT_OR_STALE')
                for data in self.data.values():
                    for key, state in data['progress'].items():
                        gap = now - state['at']
                        data['max_progress_gap_seconds'][key] = max(data['max_progress_gap_seconds'][key], gap)
                        limit = ACTIVITY_SECONDS if key in ('movement_metres', 'action_attempts') else STALE_SECONDS
                        if gap > limit:
                            self.fail('STEADY_NO_' + key.upper() + '_PROGRESS')
            if now >= next_record:
                self.concurrency.append({'at': now, 'native_ready': ready,
                    'native_alive': sum(c.proc is not None and c.proc.returncode is None for c in self.clients.values()),
                    'catalog_online': None if not catalog else catalog['online'],
                    'unique_leases': len(set(leases))})
                next_record = now + 1
            await asyncio.sleep(.1)

    def report(self):
        end = self.measurement_end or time.monotonic()
        clients = []
        for index, data in sorted(self.data.items()):
            rows = data['timeline']
            start = data.get('steady_first')
            last = rows[-1] if rows else None
            coverage = None
            if start and last:
                dt = last['native_seconds'] - start['native_seconds']
                coverage = {'native_seconds': dt, 'frames': last['frames'] - start['frames'],
                    'mean_update_fps': (last['frames'] - start['frames']) / dt if dt > 0 else 0,
                    **{k + '_delta': last[k] - start[k] for k in ('accepted_sequence', 'replication_changes', 'movement_metres', 'action_attempts')}}
            clients.append({'index': index, 'coverage': coverage, 'last_live_life': None if not last else last['life'],
                'last_live_age_seconds': None if not last else end - data.get('last_source_at', last['observed_at']),
                'unity_error_lines': data['unity_error_lines'], 'reader_eof_before_stop': data['reader_eof_before_stop'],
                'max_progress_gap_seconds': data['max_progress_gap_seconds'], 'timeline': rows})
        return {'steady_start': self.steady_start, 'measurement_end': end,
            'steady_seconds': 0 if self.steady_start is None else end - self.steady_start,
            'failures': self.failures, 'clients': clients, 'concurrency': self.concurrency}


async def worker(config_path):
    os.umask(0o077)
    config = read_private(config_path, 65536)
    require(config['profile'] == PROFILE and config['count'] == 10 and config['target_seconds'] == 300
            and config['helper_seconds'] == 340 and str(uuid.UUID(config['server_id'])) == config['server_id'], 'WORKER_CONFIG')
    directory = config_path.parent
    helper = load_module(ROOT / 'tools/s2/load-clients.py')
    observer = Observer(config)
    original = helper.Client

    class Stream:
        def __init__(self, stream, client):
            self.stream, self.client = stream, client
        async def readline(self):
            line = await self.stream.readline()
            if line:
                observer.line(self.client, line)
            elif not self.client.stopping:
                observer.data[self.client.index]['reader_eof_before_stop'] = True
                observer.fail('NATIVE_READER_EOF')
            return line

    class WatchedClient(original):
        def __init__(self, *args, **kwargs):
            super().__init__(*args, **kwargs)
            observer.register(self)
        async def read(self):
            self.proc.stdout = Stream(self.proc.stdout, self)
            try:
                await super().read()
            except Exception:
                observer.fail('NATIVE_READER_EXCEPTION')
                raise
        async def http(self, path, body=None):
            response = await super().http(path, body)
            if path == 'catalog':
                servers = response.get('servers', [])
                require(len(servers) == 1, 'CATALOG_NOT_ISOLATED')
                server = servers[0]
                require(server['server_id'] == config['server_id'] and server['host'] == '127.0.0.1'
                    and server['port'] == 7877 and server['profile_version'] == PROFILE and server['protocol_version'] == 's1-v1'
                    and server.get('capacity') == 10 and server.get('available') is True
                    and type(server.get('online')) is int and 0 <= server['online'] <= 10, 'CATALOG_BINDING')
                observer.catalog = {'at': time.monotonic(), 'online': server['online']}
            return response
        async def stop(self):
            observer.stop_began()
            await super().stop()

    helper.Client = WatchedClient
    urllib.request.install_opener(urllib.request.build_opener(urllib.request.ProxyHandler({})))
    args = argparse.Namespace(client=config['client'], common='http://127.0.0.1:5180', count=10,
        seconds=340, headless=True, private=str(directory / 'clients'), reuse_private=False,
        summary=str(directory / 'helper-summary.json'), scenario=None, peer_public_id=None)
    monitor = asyncio.create_task(observer.monitor())
    exit_code = 1
    try:
        with open(os.devnull, 'w') as discard, contextlib.redirect_stdout(discard):
            exit_code = await helper.run(args)
    finally:
        observer.stop_began()
        await monitor
        write_private(directory / 'observer.json', observer.report())
    return exit_code


def percentile(values, p):
    return sorted(values)[min(len(values) - 1, math.ceil(len(values) * p) - 1)]


def summarize(observer, helper, world, docker, worker_exit, fallback):
    failures = list(observer.get('failures', []))
    def check(value, code):
        if not value and code not in failures:
            failures.append(code)
    check(worker_exit == 0 and not fallback, 'WORKER_EXIT_OR_FALLBACK')
    check(helper.get('profile') == PROFILE and helper.get('channel') == 'TEST_ONLY'
          and helper.get('requested_clients') == 10 and not helper.get('failure') and helper.get('interrupted') is False, 'HELPER_SUMMARY')
    check(observer.get('steady_start') is not None and observer.get('steady_seconds', 0) >= 300, 'STEADY_300_INCOMPLETE')
    check(helper.get('steady_observed_seconds', 0) >= 300 and all(helper.get(k) == 10 for k in
          ('steady_catalog_online_min', 'steady_native_pid_min', 'steady_driver_connected_min'))
          and helper.get('unique_issued_leases') == 10, 'HELPER_STEADY_INCOMPLETE')
    clients = []
    helper_clients = helper.get('clients', [])
    check(len(helper_clients) == 10 and len(observer.get('clients', [])) == 10, 'CLIENT_COUNT')
    for data in observer.get('clients', []):
        index = data['index']
        source = next((c for c in helper_clients if c.get('index') == index), {})
        coverage = data.get('coverage') or {}
        check(source.get('exit_code') == 0 and source.get('errors') == 0 and source.get('lease_cleanup_confirmed') is True
              and not source.get('cleanup_error') and not source.get('logout_error'), 'CLIENT_EXIT_ERRORS_CLEANUP')
        check(data.get('last_live_life') == 0 and number(data.get('last_live_age_seconds')) and data['last_live_age_seconds'] <= STALE_SECONDS
              and data.get('unity_error_lines') == 0 and data.get('reader_eof_before_stop') is False, 'CLIENT_FINAL_LIFE_OR_READER')
        check(coverage.get('native_seconds', 0) >= 300 and coverage.get('frames', 0) > 0 and all(coverage.get(k + '_delta', 0) > 0
              for k in ('accepted_sequence', 'replication_changes', 'movement_metres', 'action_attempts')), 'CLIENT_ACTIVITY_COVERAGE')
        clients.append({'ordinal': index + 1, 'exit_code': source.get('exit_code'), 'errors': source.get('errors'),
            'lease_cleanup_confirmed': source.get('lease_cleanup_confirmed') is True, 'last_live_life': data.get('last_live_life'),
            'unity_error_lines': data.get('unity_error_lines'), 'coverage': coverage,
            'max_progress_gap_seconds': data.get('max_progress_gap_seconds')})
    start, end = observer.get('steady_start'), observer.get('measurement_end')
    source_clock_offset = min((r['observed_at']-r['elapsed_seconds'] for r in world.rows), default=None)
    rows = [dict(r, estimated_source_at=r['elapsed_seconds']+source_clock_offset,
                 estimated_delivery_delay=r['observed_at']-(r['elapsed_seconds']+source_clock_offset))
            for r in world.rows if start is not None and source_clock_offset is not None
            and start+5 <= r['elapsed_seconds']+source_clock_offset <= end-5]
    check(all(0 <= r['estimated_delivery_delay'] <= 5 for r in rows), 'WORLD_SOURCE_DELIVERY_DELAY')
    check(world.error_lines == 0, 'WORLD_ERROR_LINES')
    world_summary = {'metric_samples': len(rows), 'error_lines': world.error_lines,
        'native_window_margin_seconds_each_side': 5,
        'source_clock_alignment': 'fixed minimum(receipt_monotonic - source_elapsed); conservative delivery estimate, not UTC',
        'estimated_delivery_delay_seconds_max': max((r['estimated_delivery_delay'] for r in rows), default=None),
        'sync_measurement': 'Stopwatch elapsed time of synchronous WorldUpdate only; excludes async DB completion',
        'percentiles': 'reported rolling windows, capacity1024 updates; maxima below are not whole-run percentiles'}
    if len(rows) >= 2:
        first, last = rows[0], rows[-1]
        dt = last['elapsed_seconds'] - first['elapsed_seconds']
        check(dt >= 300 and all(r['connected_sessions'] == 10 for r in rows), 'WORLD_STEADY_COVERAGE')
        check(all(0 < b['elapsed_seconds'] - a['elapsed_seconds'] <= 5 and b['updates'] > a['updates']
            and b['network_ticks'] > a['network_ticks'] for a, b in zip(rows, rows[1:])), 'WORLD_COUNTER_OR_SAMPLE_GAP')
        updates, ticks = last['updates'] - first['updates'], last['network_ticks'] - first['network_ticks']
        tick_hz = ticks / dt if dt > 0 else 0
        check(29 <= tick_hz <= 31, 'ACTUAL_NETWORK_TICK_RATE')
        world_summary.update(covered_seconds=dt, update_count=updates, mean_world_update_hz=updates / dt if dt > 0 else 0,
            actual_network_ticks=ticks, actual_network_tick_hz=tick_hz, configured_network_tick_hz=30,
            connected_sessions_min=min(r['connected_sessions'] for r in rows),
            update_sync_ms_rolling_p95_max=max(r['update_cpu_ms_p95'] for r in rows),
            update_sync_ms_rolling_p99_max=max(r['update_cpu_ms_p99'] for r in rows),
            frame_interval_ms_rolling_p95_max=max(r['frame_interval_ms_p95'] for r in rows),
            frame_interval_ms_rolling_p99_max=max(r['frame_interval_ms_p99'] for r in rows),
            working_set_bytes_max=max(r['working_set_bytes'] for r in rows))
    else:
        check(False, 'WORLD_METRICS_MISSING')
    traffic = {'scope': 'own dedicated container aggregate: HTTP + PostgreSQL + DTLS and other container network I/O',
               'precision': 'Docker CLI human-unit counters converted to bytes; rounded reported values', 'samples': len(docker)}
    if len(docker) >= 2:
        first, last = docker[0], docker[-1]
        rx, tx = last['rx_bytes_reported'] - first['rx_bytes_reported'], last['tx_bytes_reported'] - first['tx_bytes_reported']
        check(rx > 0 and tx > 0 and all(b['rx_bytes_reported'] >= a['rx_bytes_reported'] and b['tx_bytes_reported'] >= a['tx_bytes_reported'] for a, b in zip(docker, docker[1:])), 'CONTAINER_NETWORK_COUNTERS')
        gaps = [b['observed_at'] - a['observed_at'] for a, b in zip(docker, docker[1:])]
        check(last['observed_at'] - first['observed_at'] >= 300 and max(gaps) <= 8 and len(docker) >= 40, 'DOCKER_STATS_COVERAGE')
        cpu = [r['cpu_percent'] for r in docker]
        traffic.update(rx_before_bytes_reported=first['rx_bytes_reported'], rx_after_bytes_reported=last['rx_bytes_reported'], rx_delta_bytes_reported=rx,
            tx_before_bytes_reported=first['tx_bytes_reported'], tx_after_bytes_reported=last['tx_bytes_reported'], tx_delta_bytes_reported=tx,
            covered_seconds=last['observed_at'] - first['observed_at'], maximum_sample_gap_seconds=max(gaps),
            sampled_container_cpu_percent_p95=percentile(cpu, .95), sampled_container_cpu_percent_p99=percentile(cpu, .99),
            sampled_container_cpu_percent_max=max(cpu), sampled_container_memory_bytes_max=max(r['memory_bytes_reported'] for r in docker))
    else:
        check(False, 'DOCKER_STATS_MISSING')
    return {'schema': 'devgame-s2-load-metrics-v1', 'profile': PROFILE, 'protocol_revision': 202,
        'requested_clients': 10, 'target_steady_seconds': 300, 'passed': not failures, 'failures': failures,
        'steady_seconds': observer.get('steady_seconds', 0), 'activity_window_seconds': ACTIVITY_SECONDS,
        'freshness_seconds': STALE_SECONDS, 'clients': clients, 'world': world_summary, 'container': traffic,
        'limits': ['headless native program input; no rendering/hardware proof',
                   'action_attempts are attempts, not accepted gameplay transactions',
                   'Docker CPU excludes external common/PostgreSQL processes; world synchronous timer is not all CPU']}


def run(args):
    os.umask(0o077)
    require(args.seconds == 300 and args.count == 10, 'T2_REQUIRES_10_X_300')
    started = time.monotonic()
    deadline = started + 400
    directory, metadata_path, meta, log_path = runtime_metadata(args.run)
    binary = Path(args.client)
    require(binary.is_absolute() and not binary.is_symlink() and binary.is_file() and os.access(binary, os.X_OK), 'CLIENT_EXECUTABLE')
    ident = container_identity(meta)
    evidence = directory / ('load-metrics-' + time.strftime('%Y%m%d-%H%M%S') + '-' + secrets.token_hex(6))
    evidence.mkdir(mode=0o700)
    secure_directory(evidence)
    config = {'profile': PROFILE, 'count': 10, 'target_seconds': 300, 'helper_seconds': 340,
              'client': str(binary), 'server_id': meta['server_id']}
    write_private(evidence / 'worker-config.json', config)
    world = WorldLog(log_path)
    docker = [docker_sample(meta, ident, deadline)]
    env = {k: v for k, v in os.environ.items() if not k.startswith(('DEVGAME_', 'PG', 'ASPNETCORE_'))}
    env.update(DEVGAME_COMMON_URL='http://127.0.0.1:5180', NO_PROXY='127.0.0.1,localhost,::1')
    worker_child = None
    interrupted = False
    fallback = False
    failure = None
    def interrupt(*_):
        nonlocal interrupted
        interrupted = True
    for sig in (signal.SIGINT, signal.SIGTERM):
        signal.signal(sig, interrupt)
    try:
        worker_child = subprocess.Popen([sys.executable, str(Path(__file__).resolve()), '--_worker-config', str(evidence / 'worker-config.json')],
            env=env, cwd=ROOT, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, start_new_session=True)
        while worker_child.poll() is None:
            world.poll()
            if world.error_lines:
                raise Rejected('WORLD_ERROR_LINES')
            if interrupted or time.monotonic() >= deadline - 25:
                raise Rejected('INTERRUPTED' if interrupted else 'HARD_BUDGET')
            docker.append(docker_sample(meta, ident, deadline - 23))
            time.sleep(1)
        world.poll()
        docker.append(docker_sample(meta, ident, deadline - 2))
    except (Rejected, OSError, ValueError, KeyError, subprocess.TimeoutExpired) as error:
        failure = str(error) if isinstance(error, Rejected) else 'MEASUREMENT_TOOL_FAILURE'
    finally:
        def group_alive():
            if worker_child is None:
                return False
            worker_child.poll()
            try:
                os.killpg(worker_child.pid, 0)
                return True
            except ProcessLookupError:
                return False
        if group_alive():
            # Native children остаются в нашей отдельной группе даже при раннем exit worker.
            if worker_child.poll() is not None:
                fallback = True
            os.killpg(worker_child.pid, signal.SIGTERM)
            until = min(deadline - 2, time.monotonic() + 20)
            while group_alive() and time.monotonic() < until:
                time.sleep(.1)
            if group_alive():
                fallback = True
                os.killpg(worker_child.pid, signal.SIGKILL)
            try:
                worker_child.wait(timeout=max(.1, min(2, deadline - time.monotonic())))
            except subprocess.TimeoutExpired:
                failure = failure or 'OWN_WORKER_EXIT_UNCONFIRMED'
        if group_alive():
            fallback = True
            failure = failure or 'OWN_PROCESS_GROUP_REMAINS'
        # В пределах собственных offset читается только новый хвост; raw lines не сохраняются.
        try:
            world.poll()
        except (Rejected, ValueError, OSError):
            failure = failure or 'FINAL_WORLD_LOG_READ_FAILED'
        world.stream.close()
    observer_path, helper_path = evidence / 'observer.json', evidence / 'helper-summary.json'
    observer = read_private(observer_path) if observer_path.exists() else {'failures': ['OBSERVER_REPORT_MISSING']}
    helper = read_private(helper_path) if helper_path.exists() else {}
    public = summarize(observer, helper, world, docker, worker_child.returncode if worker_child else None, fallback)
    if failure and failure not in public['failures']:
        public['failures'].append(failure)
    public['passed'] = not public['failures']
    public['elapsed_seconds'] = round(time.monotonic() - started, 3)
    if public['elapsed_seconds'] > 400:
        public['failures'].append('HARD_BUDGET')
        public['passed'] = False
    public['cleanup_fallback_used'] = fallback
    private = {'metadata': str(metadata_path), 'world_log': str(log_path), 'log_start_offset': world.start,
        'log_end_offset': world.offset, 'container_id': ident, 'world_owner': meta['world_owner'],
        'world_image': meta['world_image'], 'docker_samples': docker, 'world_samples': world.rows,
        'worker_exit_code': worker_child.returncode if worker_child else None, 'observer': observer}
    write_private(evidence / 'private-evidence.json', private)
    write_private(evidence / 'public-summary.json', public)
    print(json.dumps(public, ensure_ascii=False, indent=2, allow_nan=False))
    return 0 if public['passed'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run')
    parser.add_argument('--client')
    parser.add_argument('--seconds', type=int, default=300)
    parser.add_argument('--count', type=int, default=10)
    parser.add_argument('--_worker-config', type=Path, help=argparse.SUPPRESS)
    args = parser.parse_args()
    if args._worker_config:
        return asyncio.run(worker(args._worker_config))
    if not args.run or not args.client:
        parser.error('--run и --client обязательны')
    return run(args)


if __name__ == '__main__':
    try:
        raise SystemExit(main())
    except Exception as error:
        code = str(error) if isinstance(error, Rejected) and re.fullmatch(r'[A-Z_0-9]+', str(error)) else 'PREFLIGHT_OR_REPORT_REJECTED'
        print(json.dumps({'schema': 'devgame-s2-load-metrics-v1', 'passed': False,
                          'failures': [code]}))
        raise SystemExit(1)
