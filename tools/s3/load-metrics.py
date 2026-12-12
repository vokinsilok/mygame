#!/usr/bin/env python3
"""Сводки реального S3 load: ограниченная память, host/process metrics, без DB/сервисов."""
import argparse
from collections import deque
import json
import math
import os
from pathlib import Path
import shutil
import stat
import subprocess
import sys
import time
import re


def finite(value):
    return type(value) in (int, float) and math.isfinite(value)


class Series:
    """Среднее/максимум за весь прогон; p95 только последних4096 samples, явно помеченный."""
    def __init__(self):
        self.count = 0
        self.total = 0.0
        self.low = self.high = None
        self.tail = deque(maxlen=4096)

    def add(self, value):
        if not finite(value):
            return
        self.count += 1
        self.total += value
        self.low = value if self.low is None else min(self.low, value)
        self.high = value if self.high is None else max(self.high, value)
        self.tail.append(value)

    def summary(self):
        rows = sorted(self.tail)
        return {'samples': self.count, 'min': self.low, 'max': self.high,
                'mean': self.total / self.count if self.count else None,
                'tail_p95': rows[min(len(rows) - 1, math.ceil(.95 * len(rows)) - 1)] if rows else None,
                'tail_samples': len(rows)}


def directory_bytes(path, max_entries=30000):
    """Не идёт по symlink; ограничивает и объём обхода, и риск миллиона мелких файлов."""
    total = entries = 0
    pending = [Path(path)]
    while pending:
        current = pending.pop()
        with os.scandir(current) as rows:
            for row in rows:
                entries += 1
                if entries > max_entries:
                    raise ValueError('EVIDENCE_ENTRY_LIMIT')
                if row.is_symlink():
                    raise ValueError('EVIDENCE_SYMLINK_REJECTED')
                try:
                    info = row.stat(follow_symlinks=False)
                except FileNotFoundError:
                    # Atomic replace/pruning успешного собственного step может закончиться между readdir/stat.
                    continue
                if stat.S_ISDIR(info.st_mode):
                    pending.append(Path(row.path))
                elif stat.S_ISREG(info.st_mode):
                    total += info.st_size
    return total


def process_metrics(pids):
    """RSS/CPU: ps текущих собственных PID. Linux I/O, если ОС предоставляет /proc."""
    pids = sorted({int(pid) for pid in pids if type(pid) is int and pid > 0})
    if not pids:
        return {'observed_processes': 0, 'rss_bytes': 0, 'cpu_percent': 0}
    result = subprocess.run(['ps', '-o', 'pid=,rss=,pcpu=', '-p', ','.join(map(str, pids))],
                            capture_output=True, text=True, timeout=3)
    output = {'observed_processes': 0, 'rss_bytes': 0, 'cpu_percent': 0}
    for line in result.stdout.splitlines():
        fields = line.split()
        if len(fields) != 3:
            continue
        try:
            pid, rss, cpu = int(fields[0]), int(fields[1]), float(fields[2])
        except ValueError:
            continue
        if pid not in pids or rss < 0 or not finite(cpu) or cpu < 0:
            continue
        output['observed_processes'] += 1
        output['rss_bytes'] += rss * 1024
        output['cpu_percent'] += cpu
    read = written = observed = 0
    for pid in pids:
        try:
            data = dict(line.split(': ', 1) for line in Path(f'/proc/{pid}/io').read_text().splitlines())
            read += int(data['read_bytes'])
            written += int(data['write_bytes'])
            observed += 1
        except (OSError, ValueError, KeyError):
            continue
    if observed == len(pids):
        output.update(disk_read_bytes=read, disk_write_bytes=written)
    return output


def resource_metrics(path, pids):
    disk = shutil.disk_usage(path)
    available = None
    if sys.platform == 'darwin':
        result = subprocess.run(['memory_pressure', '-Q'], capture_output=True, text=True, timeout=3)
        match = re.search(r'System-wide memory free percentage:\s*(\d+)%', result.stdout)
        if result.returncode == 0 and match:
            available = int(match.group(1))
    else:
        try:
            rows = dict(line.split(':', 1) for line in Path('/proc/meminfo').read_text().splitlines())
            available = 100 * int(rows['MemAvailable'].split()[0]) / int(rows['MemTotal'].split()[0])
        except (OSError, ValueError, KeyError, ZeroDivisionError):
            pass
    return {'unix_seconds': time.time(), 'processes': process_metrics(pids), 'host_memory_available_percent': available,
            'disk_free_bytes': disk.free, 'disk_total_bytes': disk.total,
            'host_load_1m': os.getloadavg()[0] if hasattr(os, 'getloadavg') else None}


class WorldLogMetrics:
    """Bounded tail private Docker log; identity берётся из самого authoritative sample."""
    def __init__(self, path, values, *, require_paired=False, max_tick_age_ms=None):
        if type(require_paired) is not bool or (max_tick_age_ms is not None and (not finite(max_tick_age_ms) or max_tick_age_ms <= 0)) or (require_paired and max_tick_age_ms is None):
            raise ValueError('WORLD_TICK_TIMING_POLICY_INVALID')
        self.require_paired, self.max_tick_age_ms = require_paired, max_tick_age_ms
        self.timing_clock = None
        self.path, self.values = Path(os.path.abspath(path)), values
        self.previous = self.latest = None
        self.offset = 0
        self.identity = None
        self.ready = False
        self.last_progress = time.monotonic()

    _paired_fields = ('frame_unscaled_seconds', 'network_tick_last_realtime_seconds',
                      'network_tick_last_unscaled_seconds', 'network_tick_last_local_seconds',
                      'network_tick_gap_max_ms', 'network_tick_age_ms', 'network_tick_batch_max')

    def _timing_schema(self, row):
        present = set(self._paired_fields).intersection(row)
        if present and len(present) != len(self._paired_fields):
            raise ValueError('WORLD_TICK_TIMING_INCOMPLETE')
        paired = bool(present)
        if self.require_paired and not paired:
            raise ValueError('WORLD_TICK_TIMING_REQUIRED')
        clock = 'observed_tick_callback_realtime' if paired else 'legacy_publication_realtime'
        if self.timing_clock is not None and self.timing_clock != clock:
            raise ValueError('WORLD_TICK_TIMING_SCHEMA_CHANGED')
        self.timing_clock = clock
        if not paired:
            return
        for key in self._paired_fields:
            if not finite(row[key]) or row[key] < 0:
                raise ValueError('WORLD_TICK_TIMING_INVALID')
        if type(row['network_tick_batch_max']) is not int:
            raise ValueError('WORLD_TICK_TIMING_BATCH_INVALID')
        last = row['network_tick_last_realtime_seconds']
        if last > row['elapsed_seconds'] or row['network_tick_last_unscaled_seconds'] > row['frame_unscaled_seconds']:
            raise ValueError('WORLD_TICK_TIMING_FUTURE')
        if row['network_ticks'] == 0:
            if any(row[k] != 0 for k in ('network_tick_last_realtime_seconds', 'network_tick_last_unscaled_seconds',
                                         'network_tick_last_local_seconds', 'network_tick_gap_max_ms', 'network_tick_batch_max')):
                raise ValueError('WORLD_TICK_TIMING_COUNTER_MISMATCH')
            age = 0.0
        else:
            if last <= 0:
                raise ValueError('WORLD_TICK_TIMING_NOT_OBSERVED')
            age = (row['elapsed_seconds'] - last) * 1000
        if abs(age - row['network_tick_age_ms']) > .01:
            raise ValueError('WORLD_TICK_TIMING_AGE_MISMATCH')
        row['network_tick_age_calculated_ms'] = age
        row['network_tick_timing_age_valid'] = (row['network_ticks'] > 0
            and (self.max_tick_age_ms is None or age <= self.max_tick_age_ms))

    def _paired_rate(self, row, previous):
        # Тот же adjacent counter; только независимые REAL отметки его callback вместо позднего конца кадра.
        for key in ('frame_unscaled_seconds', 'network_tick_last_realtime_seconds', 'network_tick_last_unscaled_seconds'):
            if row[key] < previous[key]:
                raise ValueError('WORLD_TICK_TIMING_REGRESSION')
        count = row['network_ticks'] - previous['network_ticks']
        elapsed = row['elapsed_seconds'] - previous['elapsed_seconds']
        row['network_hz_legacy_late'] = count / elapsed if elapsed > 0 else 0.0
        callback_elapsed = row['network_tick_last_realtime_seconds'] - previous['network_tick_last_realtime_seconds']
        if count == 0:
            if callback_elapsed != 0 or row['network_tick_last_unscaled_seconds'] != previous['network_tick_last_unscaled_seconds']:
                raise ValueError('WORLD_TICK_TIMING_COUNTER_MISMATCH')
            rate = 0.0
        elif callback_elapsed <= 0:
            raise ValueError('WORLD_TICK_TIMING_COUNTER_MISMATCH')
        elif previous['network_ticks'] == 0:
            rate = 0.0  # Нет предыдущего наблюдённого callback для честной пары.
        else:
            rate = count / callback_elapsed
        row['network_hz_observed_callback'] = rate
        row['network_tick_progress_observed'] = count > 0 and previous['network_ticks'] > 0
        row['network_hz'] = rate if row['network_tick_timing_age_valid'] else 0.0

    def sample(self, now):
        fresh_publication = False
        if any(path.is_symlink() for path in (self.path, *self.path.parents)):
            raise ValueError('WORLD_LOG_SYMLINK_REJECTED')
        descriptor = os.open(self.path, os.O_RDONLY | os.O_NOFOLLOW)
        with os.fdopen(descriptor, 'rb') as stream:
            info = os.fstat(stream.fileno())
            if (not stat.S_ISREG(info.st_mode) or stat.S_IMODE(info.st_mode) != 0o600
                    or info.st_uid != os.getuid() or info.st_nlink != 1):
                raise ValueError('WORLD_LOG_PRIVATE_REQUIRED')
            identity = (info.st_dev, info.st_ino)
            if self.identity is not None and (identity != self.identity or info.st_size < self.offset):
                raise ValueError('WORLD_LOG_REPLACED_OR_TRUNCATED')
            self.identity = identity
            if self.offset == 0:
                head = stream.read(min(info.st_size, 1024 * 1024))
                self.ready = b'S1_SERVER_READY s3.0.0-dev' in head
                stream.seek(max(0, info.st_size - 1024 * 1024))
            else:
                if info.st_size - self.offset > 1024 * 1024:
                    raise ValueError('WORLD_LOG_RATE_LIMIT')
                stream.seek(self.offset)
            raw = stream.read(1024 * 1024 + 1)
            if len(raw) > 1024 * 1024:
                raise ValueError('WORLD_LOG_RATE_LIMIT')
            # Незавершённая последняя строка остаётся следующему чтению.
            complete = raw.rfind(b'\n') + 1
            self.offset = stream.tell() - len(raw) + complete
        for wire in raw[:complete].splitlines():
            if b'S1_SERVER_BOOT_FAILED' in wire or re.search(rb'\b(?:NullReferenceException|InvalidDataException|OutOfMemoryException|StackOverflowException)\b', wire):
                raise ValueError('WORLD_LOG_FATAL_ERROR')
            marker = b'S2_WORLD_METRICS '
            if marker not in wire:
                continue
            try:
                row = json.loads(wire.split(marker, 1)[1])
            except (ValueError, UnicodeError):
                raise ValueError('WORLD_METRIC_JSON_INVALID') from None
            if (row.get('purpose') != 'devgame-s3-qa-v1' or row.get('run_id') != self.values['run_id']
                    or row.get('server_id') != self.values['server'] or row.get('version') != 's3.0.0-dev'
                    or row.get('protocol', row.get('protocol_revision')) != 204):
                raise ValueError('WORLD_METRIC_IDENTITY_MISMATCH')
            for key in ('connected_sessions', 'simulated_bodies', 'updates', 'network_ticks'):
                if type(row.get(key)) is not int or row[key] < 0:
                    raise ValueError('WORLD_METRIC_COUNTER_INVALID')
            if not finite(row.get('elapsed_seconds')) or not finite(row.get('unix_seconds')):
                raise ValueError('WORLD_METRIC_CLOCK_INVALID')
            self._timing_schema(row)
            if self.previous:
                if any(row[key] < self.previous[key] for key in ('elapsed_seconds', 'updates', 'network_ticks')):
                    raise ValueError('WORLD_COUNTER_REGRESSION')
                delta = row['elapsed_seconds'] - self.previous['elapsed_seconds']
                if delta > 0:
                    row['tick_hz'] = (row['updates'] - self.previous['updates']) / delta
                    row['network_hz'] = (row['network_ticks'] - self.previous['network_ticks']) / delta
                    self.last_progress = now
                if self.timing_clock == 'observed_tick_callback_realtime':
                    self._paired_rate(row, self.previous)
            elif self.timing_clock == 'observed_tick_callback_realtime':
                row['network_hz'] = row['network_hz_observed_callback'] = row['network_hz_legacy_late'] = 0.0
                row['network_tick_progress_observed'] = False
            fresh_publication = True
            self.previous = row
            self.latest = row
        if not self.ready:
            raise ValueError('WORLD_READY_MARKER_MISSING')
        if self.latest is None:
            raise ValueError('WORLD_METRIC_NOT_OBSERVED')
        if not -.5 <= time.time() - self.latest['unix_seconds'] <= 20 or now - self.last_progress > 20:
            raise ValueError('WORLD_METRIC_STALE')
        row = self.latest
        keys = ('elapsed_seconds', 'connected_sessions', 'simulated_bodies', 'updates', 'network_ticks',
                'working_set_bytes', 'managed_bytes', 'gc_collections', 'gc_gen0', 'gc_gen1', 'gc_gen2',
                'update_cpu_ms_p95', 'update_cpu_ms_p99', 'frame_interval_ms_p95', 'frame_interval_ms_p99', 'tick_hz', 'network_hz')
        safe = {key: row[key] for key in keys if finite(row.get(key))}
        safe['network_hz_clock'] = self.timing_clock
        safe['network_rate_sample_fresh'] = fresh_publication
        if self.timing_clock == 'observed_tick_callback_realtime':
            for key in (*self._paired_fields, 'network_hz_observed_callback', 'network_hz_legacy_late', 'network_tick_age_calculated_ms'):
                if finite(row.get(key)):
                    safe[key] = row[key]
            safe['network_tick_timing_age_valid'] = row['network_tick_timing_age_valid']
            safe['network_tick_progress_observed'] = row.get('network_tick_progress_observed', False)
            if self.require_paired and not fresh_publication:
                # Повторный poll не выдаёт прежнюю частоту как новое наблюдение.
                safe['network_hz'] = 0.0
                safe['network_tick_progress_observed'] = False
        for key in ('gc_counter_readable', 'gc_progress_observed'):
            if key in row:
                if type(row[key]) is not bool:
                    raise ValueError('WORLD_GC_VALIDITY_FLAG_INVALID')
                safe[key] = row[key]
        if not (row.get('gc_counter_readable') is True and row.get('gc_progress_observed') is True and type(row.get('gc_collections')) is int and row['gc_collections'] >= 0):
            safe.pop('gc_collections', None)
        safe['authoritative_online'] = row['connected_sessions']
        return safe


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--jsonl', required=True, type=Path, help='Готовый metrics.jsonl; только чтение')
    args = parser.parse_args()
    if args.jsonl.is_symlink() or args.jsonl.stat().st_size > 64 * 1024 * 1024:
        parser.error('metrics file rejected')
    series = {}
    measured_series = {}
    samples = 0
    profiles = set()
    with args.jsonl.open() as stream:
        for line in stream:
            if len(line) > 32768:
                raise ValueError('METRIC_ROW_TOO_LARGE')
            row = json.loads(line)
            samples += 1
            profiles.add(row.get('profile', 'strict-awake'))
            for key in ('active', 'cluster', 'authoritative_online', 'rss_bytes', 'cpu_percent', 'tick_hz', 'network_hz',
                        'awake_active', 'sleeping_connected', 'sleeping_active', 'rest_transition_connected',
                        'cluster_connected', 'cluster_awake_active', 'cluster_sleeping_active',
                        'input_accepted_hz_min', 'awake_input_accepted_hz_min', 'sleeping_input_accepted_hz_min',
                        'fatigue_max', 'fatigue_min'):
                series.setdefault(key, Series()).add(row.get(key))
                if row.get('phase') == 'measured':
                    measured_series.setdefault(key, Series()).add(row.get(key))
    print(json.dumps({'samples': samples, 'profiles': sorted(profiles),
                     'series': {key: value.summary() for key, value in series.items()},
                     'measured_series': {key: value.summary() for key, value in measured_series.items()},
                     'gate_verdict_claimed': False},
                     ensure_ascii=False, indent=2, allow_nan=False))


if __name__ == '__main__':
    main()
