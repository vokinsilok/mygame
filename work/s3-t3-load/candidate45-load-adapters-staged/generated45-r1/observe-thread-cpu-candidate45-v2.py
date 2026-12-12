#!/usr/bin/env python3
"""Ограниченный observer потоков собственного Unity server; actual запускает Root."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import selectors
import stat
import subprocess
import time
import uuid

ROOT = Path(__file__).absolute().parents[4]
PURPOSE = 'devgame-s3-qa-v1'
BINDING_PURPOSE = 'devgame-s3-thread-cpu-observer-binding-candidate45-v1'
DOCKER = ['docker', '--context', 'desktop-linux']
EXE = '/game/DevGameS1Server'
SOURCE45 = '0092f01d1663d95421b3b63eee701e577b20ce03ee5aadd760d2af6e57b829eb'
BUILD45 = '227101fb42095ab9cc992f5dd94eb297dd67a43c34ef44192a763b86bf3573ca'
GA45 = 'cd50c1d59f9a6f4ebf3ff102406eec8e9609487d50cca29079cd666f46e0740d'
IMAGE = 'sha256:f33867efabcc568bcfc7d2631a99cb85e91b5dcce1bbddddab98cef500acb7f3'
WORKERS2_READER_SHA = '84514c8f67f7513de8789c2eff9caad948be7e3e9a37874d4a84975b76fee1be'
WORKERS2_ARGV = ['-batchmode', '-nographics', '-logFile', '-', '--s1-server', '-job-worker-count', '2']
MAX_THREADS, MAX_RAW, MAX_ROW = 256, 131072, 131072
MAX_EVIDENCE, MAX_SAMPLES = 32 * 1024 * 1024, 661
MAX_METRICS = MAX_EVIDENCE - 3 * 65536
INTERVAL, TAIL_RESERVE = 2.0, 3.0
INSPECT = ('{{json .Id}} {{json .Name}} {{json .Config.Image}} '
           '{{json (index .Config.Labels "devgame.s3.qa")}} '
           '{{json (index .Config.Labels "devgame.s3.run")}} '
           '{{json (index .Config.Labels "devgame.s3.owner")}} '
           '{{json .State.Running}} {{json .State.StartedAt}} {{json .RestartCount}}')

# Один конечный проход. Нет polling, файлов, сигналов, argv/env/log reads внутри container.
# Читаются только children init, exe выбранного child, init/server stat и server tasks stat.
SHELL = r'''set -eu
LC_ALL=C; export LC_ALL
children=$(cat /proc/1/task/1/children)
set -- $children
[ "$#" -eq 1 ] || exit 71
pid=$1
case "$pid" in ''|*[!0-9]*) exit 72;; esac
[ "$pid" -gt 1 ] || exit 72
[ "$(readlink /proc/"$pid"/exe)" = /game/DevGameS1Server ] || exit 73
hz=$(getconf CLK_TCK)
printf 'H\t%s\t%s\n' "$pid" "$hz"
awk -v target="$pid" '
function bad() { failed=1; exit 74 }
FNR != 1 || length($0)>4096 { bad() }
{
  tail=$0
  if (tail !~ /^[0-9]+ \(.*\) /) bad()
  sub(/^[0-9]+ \(.*\) /,"",tail)
  count=split(tail,a," ")
  if (count<20 || a[1] !~ /^[A-Za-z]$/ || a[2] !~ /^[0-9]+$/ ||
      a[12] !~ /^[0-9]+$/ || a[13] !~ /^[0-9]+$/ ||
      a[18] !~ /^[0-9]+$/ || a[20] !~ /^[0-9]+$/) bad()
  open=index($0,"(")
  comm=substr($0,open+1,length($0)-length(tail)-open-2)
  if (length(comm)>64) bad()
  gsub(/[^ -~]/,"?",comm)
  id=$0; sub(/ .*/,"",id)
  if (FILENAME=="/proc/1/stat") {
    if (id!="1" || ++inits>2) bad()
    tag=inits==1?"I":"J"
  } else if (FILENAME=="/proc/" target "/stat") {
    if (id!=target || a[2]!="1" || ++mains>2) bad()
    tag=mains==1?"P":"Z"
  } else {
    if (split(FILENAME,path,"/")!=6 || path[2]!="proc" ||
        path[3]!=target || path[4]!="task" || path[5]!=id ||
        path[6]!="stat" || ++tasks>256) bad()
    tag="T"
  }
  printf "%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n",tag,id,a[2],a[12],a[13],a[20],a[18],comm
}
END { if (failed || inits!=2 || mains!=2 || tasks<1) exit 74 }
' /proc/1/stat /proc/"$pid"/stat /proc/"$pid"/task/*/stat /proc/"$pid"/stat /proc/1/stat
[ "$(cat /proc/1/task/1/children)" = "$children" ] || exit 75
[ "$(readlink /proc/"$pid"/exe)" = /game/DevGameS1Server ] || exit 76
'''


def need(ok, code):
    if not ok:
        raise ValueError(code)


def safe_path(value):
    p = Path(value)
    need(p.is_absolute() and not any(q.is_symlink() for q in (p, *p.parents)), 'ABSOLUTE_NO_SYMLINK')
    need(p.is_relative_to(ROOT / 'work'), 'LOCAL_WORK_ONLY')
    return p


def pinned(ref, private=False, limit=65536):
    need(type(ref) is dict and set(ref) == {'path', 'sha256'}, 'PIN_SCHEMA')
    need(type(ref['sha256']) is str and re.fullmatch('[0-9a-f]{64}', ref['sha256']), 'PIN_SHA256')
    p = safe_path(ref['path'])
    info = p.stat()
    need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
         and info.st_size <= limit, 'PIN_FILE_BOUND')
    if private:
        need(stat.S_IMODE(info.st_mode) == 0o600, 'PRIVATE600')
    with p.open('rb') as stream:
        raw = stream.read(limit + 1)
    need(len(raw) <= limit and hashlib.sha256(raw).hexdigest() == ref['sha256'], 'PIN_CHANGED')
    return raw


def write_new(path, value):
    raw = (json.dumps(value, ensure_ascii=False, allow_nan=False, separators=(',', ':')) + '\n').encode()
    need(len(raw) <= 65536, 'METADATA64K')
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)


def command(argv, deadline, cap):
    # Ограничение stdout действует во время чтения, не после communicate().
    budget = min(2.5, deadline - time.monotonic())
    need(budget > 0, 'COMMAND_DEADLINE')
    child = subprocess.Popen(DOCKER + argv, stdin=subprocess.DEVNULL,
                             stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
    end, data = time.monotonic() + budget, bytearray()
    try:
        with selectors.DefaultSelector() as selector:
            selector.register(child.stdout, selectors.EVENT_READ)
            while selector.get_map():
                left = end - time.monotonic()
                need(left > 0, 'COMMAND_TIMEOUT')
                for key, _ in selector.select(min(left, .25)):
                    chunk = os.read(key.fd, min(16384, cap + 1 - len(data)))
                    if not chunk:
                        selector.unregister(key.fileobj)
                    else:
                        data.extend(chunk)
                        need(len(data) <= cap, 'COMMAND_OUTPUT_BOUND')
            need(child.wait(timeout=max(.001, end - time.monotonic())) == 0, 'COMMAND_FAILED')
        return bytes(data)
    finally:
        if child.poll() is None:
            child.kill()  # Только собственный host Docker CLI child; без signal/kill внутри container.
            child.wait(timeout=1)
        child.stdout.close()


def inspected(binding, runtime, deadline):
    raw = command(['inspect', '--type', 'container', '--format', INSPECT,
                   binding['container_id']], deadline, 8192).decode('utf-8', 'strict').strip()
    decoder, values = json.JSONDecoder(), []
    while raw:
        value, end = decoder.raw_decode(raw)
        values.append(value)
        raw = raw[end:].lstrip()
    need(values == [binding['container_id'], '/' + runtime['world_container'], runtime['world_image'],
                    PURPOSE, runtime['run_id'], runtime['world_owner'], True,
                    binding['container_started_at'], 0], 'CONTAINER_IDENTITY_CHANGED')


def parse_sample(raw):
    rows = raw.decode('ascii', 'strict').splitlines()
    need(5 <= len(rows) <= MAX_THREADS + 5, 'SAMPLE_ROW_BOUND')
    header = rows[0].split('\t')
    need(len(header) == 3 and header[0] == 'H' and all(re.fullmatch('[0-9]+', x) for x in header[1:]), 'SAMPLE_HEADER')
    pid, hz = map(int, header[1:])
    need(1 < pid < 2 ** 31 and 1 <= hz <= 1000000, 'PID_CLK_TCK')
    fixed, threads = {}, {}
    for line in rows[1:]:
        fields = line.split('\t')
        need(len(fields) == 8 and all(re.fullmatch('[0-9]{1,20}', x) for x in fields[1:7]), 'STAT_FIELDS')
        tag, comm = fields[0], fields[7]
        tid, parent, user, system, start, count = map(int, fields[1:7])
        need(0 < tid < 2 ** 31 and start > 0 and len(comm) <= 64
             and all(32 <= ord(c) <= 126 for c in comm), 'STAT_VALUES')
        item = {'tid': tid, 'parent_pid': parent, 'utime_ticks': user, 'stime_ticks': system,
                'start_ticks': start, 'reported_num_threads': count, 'comm': comm}
        if tag == 'T':
            need(tid not in threads and len(threads) < MAX_THREADS, 'THREAD_IDENTITY_BOUND')
            threads[tid] = item
        else:
            need(tag in ('I', 'J', 'P', 'Z') and tag not in fixed, 'FIXED_RECORD')
            fixed[tag] = item
    need(set(fixed) == {'I', 'J', 'P', 'Z'} and threads, 'FIXED_RECORDS_COMPLETE')
    need(fixed['I']['tid'] == fixed['J']['tid'] == 1
         and fixed['I']['start_ticks'] == fixed['J']['start_ticks'], 'INIT_REPLACED')
    need(fixed['P']['tid'] == fixed['Z']['tid'] == pid
         and fixed['P']['parent_pid'] == fixed['Z']['parent_pid'] == 1
         and fixed['P']['start_ticks'] == fixed['Z']['start_ticks'], 'SERVER_REPLACED')
    need(pid in threads and threads[pid]['start_ticks'] == fixed['Z']['start_ticks'], 'MAIN_THREAD_IDENTITY')
    need(all(fixed['Z'][k] >= fixed['P'][k] for k in ('utime_ticks', 'stime_ticks')), 'PROCESS_COUNTER_REGRESSION')
    return {'pid': pid, 'clock_ticks_per_second': hz, 'init_start_ticks': fixed['J']['start_ticks'],
            'process': fixed['Z'], 'threads': threads}


def delta(current, previous, hz, elapsed):
    if previous is None or current['start_ticks'] != previous['start_ticks']:
        return {'delta_available': False, 'reason': 'FIRST_SAMPLE_OR_NEW_THREAD'}
    du, ds = current['utime_ticks'] - previous['utime_ticks'], current['stime_ticks'] - previous['stime_ticks']
    need(du >= 0 and ds >= 0 and elapsed > 0, 'CPU_COUNTER_REGRESSION')
    return {'delta_available': True, 'user_ticks_delta': du, 'system_ticks_delta': ds,
            'cpu_seconds_delta': (du + ds) / hz, 'cpu_percent_one_core_100': 100 * (du + ds) / hz / elapsed}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--execute-owned-qa', action='store_true')
    parser.add_argument('--binding', required=True)
    parser.add_argument('--binding-sha256', required=True)
    args = parser.parse_args()
    need(args.execute_owned_qa, 'EXPLICIT_ROOT_EXECUTION')
    ref = {'path': args.binding, 'sha256': args.binding_sha256}
    binding = json.loads(pinned(ref, private=True))
    need(set(binding) == {'purpose', 'run', 'runtime', 'root_preflight', 'root_preflight_reader',
                         'container_id', 'container_started_at', 'expected_executable', 'seconds'}, 'BINDING_SCHEMA')
    need(binding['purpose'] == BINDING_PURPOSE and binding['run'] == 't3-load-meshy-r1', 'ONLY_FRESH50_OWN_QA')
    need(type(binding['seconds']) is int and 10 <= binding['seconds'] <= 1320, 'WINDOW10_TO1320')
    need(type(binding['container_id']) is str and re.fullmatch('[0-9a-f]{64}', binding['container_id'])
         and binding['expected_executable'] == EXE
         and type(binding['container_started_at']) is str
         and re.fullmatch(r'20[0-9]{2}-[0-9]{2}-[0-9]{2}T[0-9:.]+Z', binding['container_started_at']), 'EXPLICIT_CONTAINER_AND_EXE')
    runtime = json.loads(pinned(binding['runtime'], private=True))
    proof = json.loads(pinned(binding['root_preflight']))
    pinned(binding['root_preflight_reader'], limit=524288)
    need(runtime['run'] == binding['run'] and runtime['profile'] == 's3.0.0-dev' and runtime['world_image'] == IMAGE
         and runtime['protocol_revision'] == 204 and re.fullmatch('[0-9a-f]{32}', runtime['run_id'])
         and str(uuid.UUID(runtime['server_id'])) == runtime['server_id']
         and re.fullmatch('devgame-s3-qa-[0-9a-f]{12}', runtime['world_container'])
         and re.fullmatch('[0-9a-f]{24}', runtime['world_owner'])
         and not any(k.startswith('qa_') and v for k, v in runtime.items()), 'RUNTIME_QA_IDENTITY')
    stand = ROOT / 'work/s3-t3-stand/stands' / binding['run']
    need(safe_path(binding['runtime']['path']).parent == stand
         and re.fullmatch(r'runtime-[0-9]{8}-[0-9]{6}-[0-9a-f]{8}-[0-9]+\.json', Path(binding['runtime']['path']).name), 'EXACT_RUNTIME_PATH')
    need(all(proof.get(k) is True for k in ('source587_exact', 'server957_exact',
         'actual_world_mount_matches_canonical_server', 'actual_readonly_canonical_mount_verified',
         'actual_binary_arguments_verified', 'actual_explicit_environment_flags_verified', 'fault_flags_off')), 'ROOT_STRONG_PREFLIGHT_REQUIRED')
    need(type(proof.get('server_job_worker_count')) is int and proof['server_job_worker_count'] == 2
         and proof.get('actual_server_argv') == WORKERS2_ARGV
         and binding['root_preflight_reader']['sha256'] == WORKERS2_READER_SHA, 'PREFLIGHT_WORKERS2_EXACT_ARGV')
    need(proof['runtime_path'] == binding['runtime']['path']
         and proof['runtime_sha256'] == binding['runtime']['sha256']
         and proof['reader_source_sha256'] == binding['root_preflight_reader']['sha256']
         and proof['live_container_id'] == binding['container_id']
         and proof['started_at'] == binding['container_started_at']
         and proof['run_id'] == runtime['run_id'] and proof['server_id'] == runtime['server_id'], 'PREFLIGHT_EXACT_BINDING')
    need(proof['source_manifest_sha256'] == SOURCE45 and proof['build_manifest_sha256'] == BUILD45
         and proof['server_game_assembly_sha256'] == GA45
         and proof['canonical_server_build_key'] == 'LinuxARM64r30'
         and proof['authoritative_online_before_native'] == 0, 'PREFLIGHT_CANDIDATE40_BEFORE_LOAD')
    private = safe_path(str(stand / 'private'))
    need(stat.S_IMODE(private.stat().st_mode) == 0o700 and private.stat().st_uid == os.getuid(), 'PRIVATE_DIRECTORY700')
    need(safe_path(args.binding).parent == private, 'BINDING_IN_OWN_PRIVATE')
    out = private / ('threadcpu-' + uuid.uuid4().hex)
    out.mkdir(mode=0o700)
    started, wall = time.monotonic(), time.time()
    deadline, samples, total = started + binding['seconds'], 0, 0
    previous = identity = None
    first = last = failure = None
    stream = None
    try:
        write_new(out / 'binding.json', dict(binding, binding_input_sha256=args.binding_sha256,
                  observer_sha256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),
                  interval_seconds=INTERVAL, tail_reserve_seconds=TAIL_RESERVE,
                  max_threads=MAX_THREADS, max_evidence_bytes=MAX_EVIDENCE,
                  started_monotonic=started, started_unix_seconds=wall))
        fd = os.open(out / 'metrics.jsonl', os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
        stream = os.fdopen(fd, 'wb')
        next_sample = started
        while time.monotonic() < deadline - TAIL_RESERVE:
            time.sleep(max(0, min(next_sample - time.monotonic(), deadline - TAIL_RESERVE - time.monotonic())))
            if time.monotonic() >= deadline - TAIL_RESERVE:
                break
            need(samples < MAX_SAMPLES, 'SAMPLE_COUNT_BOUND')
            pinned(ref, private=True)
            pinned(binding['runtime'], private=True)
            pinned(binding['root_preflight'])
            pinned(binding['root_preflight_reader'], limit=524288)
            inspected(binding, runtime, deadline - TAIL_RESERVE)
            began, utc_began = time.monotonic(), time.time()
            parsed = parse_sample(command(['exec', '--user', '10001:10001', '--workdir', '/game',
                       binding['container_id'], '/bin/sh', '-c', SHELL], deadline - TAIL_RESERVE, MAX_RAW))
            ended, utc_ended = time.monotonic(), time.time()
            need(abs((utc_ended - wall) - (ended - started)) <= 5, 'WALL_CLOCK_JUMP')
            current_identity = (parsed['init_start_ticks'], parsed['pid'],
                                parsed['process']['start_ticks'], parsed['clock_ticks_per_second'])
            need(identity is None or identity == current_identity, 'PINNED_SERVER_OR_INIT_REPLACED')
            if identity is None:
                identity = current_identity
                write_new(out / 'selected-process.json', {'container_id': binding['container_id'],
                          'container_started_at': binding['container_started_at'],
                          'expected_executable': EXE, 'init_start_ticks': identity[0],
                          'server_pid': identity[1], 'server_start_ticks': identity[2],
                          'clock_ticks_per_second': identity[3], 'direct_child_count': 1})
            midpoint = (began + ended) / 2
            elapsed = None if previous is None else midpoint - previous['midpoint']
            hz = parsed['clock_ticks_per_second']
            threads = [dict(item, **delta(item, None if previous is None else previous['parsed']['threads'].get(tid), hz, elapsed))
                       for tid, item in sorted(parsed['threads'].items())]
            row = {'sample': samples, 'unix_seconds_began': utc_began, 'unix_seconds_ended': utc_ended,
                   'utc_began': datetime.datetime.fromtimestamp(utc_began, datetime.timezone.utc).isoformat(),
                   'utc_ended': datetime.datetime.fromtimestamp(utc_ended, datetime.timezone.utc).isoformat(),
                   'monotonic_began': began, 'monotonic_ended': ended, 'monotonic_midpoint': midpoint,
                   'sample_read_span_seconds': ended - began, 'delta_elapsed_seconds': elapsed,
                   'server_pid': parsed['pid'], 'server_start_ticks': identity[2],
                   'clock_ticks_per_second': hz, 'thread_samples': len(threads),
                   'process': dict(parsed['process'], **delta(parsed['process'], None if previous is None else previous['parsed']['process'], hz, elapsed)),
                   'threads': threads,
                   'no_longer_observed_tids': [] if previous is None else sorted(set(previous['parsed']['threads']) - set(parsed['threads']))}
            wire = (json.dumps(row, allow_nan=False, separators=(',', ':')) + '\n').encode()
            need(len(wire) <= MAX_ROW and total + len(wire) <= MAX_METRICS, 'EVIDENCE_SIZE_BOUND')
            stream.write(wire)
            stream.flush()
            samples, total = samples + 1, total + len(wire)
            first = midpoint if first is None else first
            last = midpoint
            previous = {'midpoint': midpoint, 'parsed': parsed}
            next_sample = max(next_sample + INTERVAL, time.monotonic())
        need(samples >= 2, 'DELTA_NOT_OBSERVED')
        pinned(ref, private=True)
        pinned(binding['runtime'], private=True)
        pinned(binding['root_preflight'])
        pinned(binding['root_preflight_reader'], limit=524288)
        inspected(binding, runtime, deadline)
    except Exception as error:
        failure = str(error) if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]{1,80}', str(error)) else type(error).__name__
    finally:
        if stream is not None:
            stream.close()
    write_new(out / 'summary.json', {'status': 'COLLECTED_REVIEW_REQUIRED' if failure is None else 'FAILED',
              'failure': failure, 'samples': samples, 'metrics_bytes': total,
              'declared_seconds': binding['seconds'], 'elapsed_seconds': time.monotonic() - started,
              'sample_span_seconds': None if first is None or last is None else last - first,
              'selected_identity': identity, 'source_sampling_interval_seconds': INTERVAL,
              'bounded_collection_finished': failure is None,
              'declared_seconds_not_continuous_sample_span': True, 'cpu_cap_or_improvement_claimed': False,
              'hot_function_identified': False, 'performance_or_T3_PASS': False,
              'raw_argv_env_logs_collected': False, 'thread_exit_cpu_not_fully_attributed': True})
    print(json.dumps({'output': str(out), 'samples': samples, 'status': 'COLLECTED_REVIEW_REQUIRED' if failure is None else 'FAILED', 'failure': failure}))
    return int(failure is not None)


if __name__ == '__main__':
    try:
        result = main()
    except Exception as error:
        code = str(error) if isinstance(error, ValueError) and re.fullmatch('[A-Z0-9_]{1,80}', str(error)) else type(error).__name__
        print(json.dumps({'status': 'REFUSED', 'failure': code, 'actual_cpu_profile_claimed': False}))
        result = 1
    raise SystemExit(result)
