#!/usr/bin/env python3
"""Явный sequencer отдельного soak50 и перекрывающего resource tail; actual запускает Root."""
import copy
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import signal
import stat
import subprocess
import sys
import time
import uuid

ROOT = Path('/Users/vokinsilok/DevGame')
SELF = Path(__file__).absolute()
RUN = 't3-soak-meshy-r1'
PRIVATE = ROOT / 'work/s3-t3-stand/stands' / RUN / 'private'
TAIL_AT, TAIL_SECONDS, PHASE_CAP = 28500, 1800, 30360
TRAFFIC_CONTRACT = {'count': 50, 'cluster': 30, 'seconds': 28800,
                    'rest_profile': True, 'ramp_cap_seconds': 420, 'drain_cap_seconds': 180}


def need(ok, code):
    if not ok:
        raise ValueError(code)


def path(value):
    p = Path(value)
    need(p.is_absolute() and p.is_relative_to(ROOT / 'work')
         and not any(q.is_symlink() for q in (p, *p.parents)), 'EXACT_LOCAL_WORK_PATH')
    return p


def file_bytes(p, private=False, limit=2 * 1024 * 1024):
    p = path(p)
    info = p.stat()
    need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
         and info.st_size <= limit and not (info.st_mode & 0o022), 'OWN_BOUNDED_INPUT')
    if private:
        need(stat.S_IMODE(info.st_mode) == 0o600, 'PRIVATE600')
    with p.open('rb') as stream:
        raw = stream.read(limit + 1)
    need(len(raw) <= limit, 'INPUT_SIZE_BOUND')
    return raw


def pin(ref, private=False, as_json=True):
    need(type(ref) is dict and set(ref) == {'path', 'sha256'}
         and type(ref['sha256']) is str and re.fullmatch('[0-9a-f]{64}', ref['sha256']), 'EXPLICIT_REF_SHA')
    raw = file_bytes(ref['path'], private)
    need(hashlib.sha256(raw).hexdigest() == ref['sha256'], 'INPUT_DRIFT')
    return json.loads(raw) if as_json else raw


def save(p, value):
    raw = (json.dumps(value, ensure_ascii=False, allow_nan=False, indent=2) + '\n').encode()
    need(len(raw) <= 65536, 'AUDIT64K')
    fd = os.open(p, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as stream:
        stream.write(raw)


def ref_for(p):
    return {'path': str(p), 'sha256': hashlib.sha256(file_bytes(p, True, 65536)).hexdigest()}


def directory(p):
    p = path(p)
    info = p.stat()
    need(stat.S_ISDIR(info.st_mode) and info.st_uid == os.getuid()
         and stat.S_IMODE(info.st_mode) == 0o700, 'OWN_DIRECTORY700')
    return p


def roster(prefix):
    # Ограниченный набор имён одного collector kind, не latest selection.
    found = set()
    with os.scandir(PRIVATE) as entries:
        for index, entry in enumerate(entries):
            need(index < 4096, 'PRIVATE_SCAN4096')
            if not entry.name.startswith(prefix + '-'):
                continue
            p = PRIVATE / entry.name
            need(re.fullmatch(re.escape(prefix) + '-[0-9a-f]{32}', p.name), 'COLLECTOR_STRICT_NAME')
            directory(p)
            found.add(p.name)
            need(len(found) <= 64, 'COLLECTOR_ROSTER64')
    return found


def fingerprint(pid, expected):
    result = subprocess.run(['/bin/ps', '-ww', '-p', str(pid), '-o', 'lstart=', '-o', 'command='],
                            stdin=subprocess.DEVNULL, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            text=True, timeout=3, env={**os.environ, 'LC_ALL': 'C'})
    need(result.returncode == 0 and 0 < len(result.stdout.encode()) <= 16384, 'OWN_PID_AUDIT')
    fields = result.stdout.strip().split(None, 5)
    need(len(fields) == 6, 'OWN_PID_START_AND_ARGS')
    argv = shlex.split(fields[5])
    need(len(argv) == len(expected) and argv[1:] == expected[1:]
         and Path(argv[0]).resolve() == Path(expected[0]).resolve(), 'OWN_PID_EXACT_ARGS')
    return {'pid': pid, 'start_lstart': ' '.join(fields[:5]), 'actual_argv': argv}


def spawn(label, argv, source, audit, owned):
    pin(source, as_json=False) if source is not None else None
    record = {'label': label, 'expected_argv': argv, 'source': source,
              'spawn_monotonic': time.monotonic(), 'spawn_unix_ns': time.time_ns()}
    child = subprocess.Popen(argv, stdin=subprocess.DEVNULL,
                             stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    entry = {'child': child, 'record': record, 'identity': None}
    owned.append(entry)
    record['pid'] = child.pid
    need(child.poll() is None, 'OWN_CHILD_EXITED_AT_START')
    entry['identity'] = fingerprint(child.pid, argv)
    save(audit / (label + '-owned.json'), dict(record, identity=entry['identity']))
    return entry


def same_owned(entry):
    if entry['child'].poll() is not None:
        return False
    need(entry['identity'] is not None, 'OWN_PID_NOT_AUDITED_MANUAL_ROOT')
    record = entry['record']
    if record['source'] is not None:
        pin(record['source'], as_json=False)
    need(fingerprint(entry['child'].pid, record['expected_argv']) == entry['identity'], 'OWN_PID_REPLACED_MANUAL_ROOT')
    return True


def discover(entry, prefix, before, expected, deadline):
    limit = min(deadline, entry['record']['spawn_monotonic'] + 20)
    while time.monotonic() < limit:
        need(entry['child'].poll() is None, 'TAIL_CHILD_EXITED_BEFORE_BINDING')
        fresh = roster(prefix) - before
        need(len(fresh) <= 1, 'TAIL_OUTPUT_AMBIGUOUS')
        if fresh:
            out = PRIVATE / next(iter(fresh))
            binding_file = out / 'binding.json'
            if binding_file.exists():
                info = binding_file.stat()
                need(info.st_mtime_ns >= entry['record']['spawn_unix_ns'], 'TAIL_BINDING_PREDATES_SPAWN')
                # Collector пишет small binding до metrics; один tick исключает частичную запись.
                if time.time_ns() - info.st_mtime_ns >= 250000000:
                    actual = json.loads(file_bytes(binding_file, True, 65536))
                    need(actual == expected, 'TAIL_FULL_BINDING_MISMATCH')
                    return out, ref_for(binding_file)
        time.sleep(.25)
    raise ValueError('TAIL_BINDING20_DEADLINE')


def summary(out, kind, seconds, expected):
    p = out / 'summary.json'
    if not p.exists() or time.time_ns() - p.stat().st_mtime_ns < 1000000000:
        return None
    value = json.loads(file_bytes(p, True, 65536))
    if kind == 'docker':
        need(value.get('status') == 'COLLECTED' and value.get('failure') is None
             and value.get('observation_window_seconds') == seconds
             and value.get('binding') == expected and type(value.get('samples')) is int
             and value['samples'] > 0, 'DOCKER_RESOURCE_FINAL_FAILED')
    else:
        need(value.get('status') == 'RAW_COLLECTED_REVIEW_REQUIRED' and value.get('failure') is None
             and value.get('window_seconds') == seconds and value.get('phase') == expected['phase']
             and type(value.get('raw_lines')) is int and value['raw_lines'] > 0,
             'HOST_RESOURCE_FINAL_FAILED')
        need(json.loads(file_bytes(out / 'binding.json', True, 65536)) == expected, 'HOST_FINAL_BINDING_DRIFT')
    return value


def stop_owned(owned, deadline):
    # Первые Root collectors здесь отсутствуют; никаких PID groups/broad kill.
    report = []
    for entry in reversed(owned):
        item = {'label': entry['record']['label'], 'pid': entry['child'].pid}
        try:
            if same_owned(entry):
                entry['child'].terminate()
                item['own_SIGTERM_sent'] = True
            item['exit_code'] = entry['child'].poll()
        except Exception as error:
            item['manual_Root_cleanup_required'] = True
            item['reason'] = error_code(error)
        report.append(item)
    cleanup_end = min(deadline, time.monotonic() + 180)
    for entry, item in zip(reversed(owned), report):
        if entry['child'].poll() is None and not item.get('manual_Root_cleanup_required'):
            try:
                entry['child'].wait(timeout=max(.001, cleanup_end - time.monotonic()))
            except subprocess.TimeoutExpired:
                item['manual_Root_cleanup_required'] = True
                item['reason'] = 'OWN_TERMINATE_GRACE_EXHAUSTED_NO_KILL'
        item['exit_code'] = entry['child'].poll()
    return report


def error_code(error):
    return str(error) if isinstance(error, (ValueError, RuntimeError)) and re.fullmatch('[A-Z0-9_]{1,96}', str(error)) else type(error).__name__


def main():
    need(len(sys.argv) == 3, 'EXACT_CONFIG_AND_SHA_ARGS')
    config_ref = {'path': sys.argv[1], 'sha256': sys.argv[2]}
    c = pin(config_ref, True)
    need(set(c) == {'purpose', 'source_review_accepted', 'exclusive_tail_collectors', 'phase_source',
         'phase_manifest', 'runtime', 'canonical_source', 'canonical_build', 'game_assembly_sha256',
         'traffic', 'traffic_contract', 'docker_collector', 'host_collector',
         'primary_docker_binding', 'primary_host_binding'}, 'ROOT_CONFIG_SCHEMA')
    need(c['purpose'] == 'ROOT_ONE_SOAK50_WITH_RESOURCE_TAIL_V1'
         and c['source_review_accepted'] is True and c['exclusive_tail_collectors'] is True
         and c['traffic_contract'] == TRAFFIC_CONTRACT
         and all(type(c['traffic_contract'][k]) is type(v) for k, v in TRAFFIC_CONTRACT.items()),
         'REVIEWED_EXCLUSIVE_SOAK_CONTRACT')
    need(c['phase_source']['path'] == str(SELF), 'EXACT_PHASE_SOURCE')
    pin(c['phase_source'], as_json=False)
    pin(c['phase_manifest'])
    runtime = pin(c['runtime'], True)
    need(runtime['run'] == RUN and runtime['profile'] == 's3.0.0-dev'
         and runtime['protocol_revision'] == 204 and re.fullmatch('[0-9a-f]{32}', runtime['run_id'])
         and str(uuid.UUID(runtime['server_id'])) == runtime['server_id']
         and re.fullmatch('devgame-s3-qa-[0-9a-f]{12}', runtime['world_container'])
         and re.fullmatch('[0-9a-f]{24}', runtime['world_owner'])
         and not any(k.startswith('qa_') and v for k, v in runtime.items()), 'EXACT_SOAK_RUNTIME')
    need(path(c['runtime']['path']).parent == PRIVATE.parent
         and re.fullmatch(r'runtime-[0-9]{8}-[0-9]{6}-[0-9a-f]{8}-[0-9]+\.json', Path(c['runtime']['path']).name)
         and re.fullmatch('[0-9a-f]{64}', c['game_assembly_sha256']), 'RUNTIME_AND_GA_PIN')
    directory(PRIVATE)
    need(path(config_ref['path']).parent == PRIVATE, 'CONFIG_IN_OWN_PRIVATE')
    traffic = c['traffic']
    need(type(traffic) is dict and set(traffic) == {'outer', 'manifest', 'binding'}, 'EXPLICIT_TRAFFIC_REFS')
    pin(traffic['outer'], as_json=False)
    pin(traffic['manifest'])
    traffic_binding = pin(traffic['binding'], True)
    need(traffic_binding.get('run') == RUN and traffic_binding.get('run_id') == runtime['run_id']
         and traffic_binding.get('server_id') == runtime['server_id']
         and traffic_binding.get('runtime') == c['runtime'], 'TRAFFIC_EXACT_RUNTIME')
    pd = pin(c['primary_docker_binding'], True)
    ph = pin(c['primary_host_binding'], True)
    identity = pd.get('container_identity')
    need(pd.get('runtime_sha256') == c['runtime']['sha256'] and pd.get('run') == RUN
         and pd.get('game_assembly_sha256') == c['game_assembly_sha256'] and pd.get('seconds') == 28800
         and type(identity) is list and len(identity) == 3
         and re.fullmatch('[0-9a-f]{64}', identity[0]) and type(identity[1]) is str
         and type(identity[2]) is int and identity[2] == 0, 'PRIMARY_DOCKER28800_IDENTITY')
    need(ph.get('execution_ready') is True and ph.get('seconds') == 28800 and ph.get('phase') == 'soak'
         and ph.get('collector_sha256') == c['host_collector']['sha256']
         and ph.get('runtime') == c['runtime'] and ph.get('canonical_source') == c['canonical_source']
         and ph.get('canonical_build') == c['canonical_build']
         and ph.get('docker_observer_binding') == c['primary_docker_binding'], 'PRIMARY_HOST28800_BINDING')
    json_refs = [config_ref, c['phase_manifest'], c['runtime'], c['canonical_source'], c['canonical_build'],
                 traffic['manifest'], traffic['binding'], c['primary_docker_binding'], c['primary_host_binding']]
    source_refs = [c['phase_source'], traffic['outer'], c['docker_collector'], c['host_collector']]
    def pins():
        for r in json_refs:
            pin(r)
        for r in source_refs:
            pin(r, as_json=False)
    pins()
    primary_docker = directory(path(c['primary_docker_binding']['path']).parent)
    primary_host = directory(path(c['primary_host_binding']['path']).parent)
    need(primary_docker.parent == primary_host.parent == PRIVATE
         and re.fullmatch('dockerstats-[0-9a-f]{32}', primary_docker.name)
         and re.fullmatch('host-resource-[0-9a-f]{32}', primary_host.name), 'EXACT_PRIMARY_OUTPUTS')
    for p in (primary_docker / 'metrics.jsonl', primary_host / 'host-iostat.jsonl'):
        info = path(p).stat()
        need(stat.S_ISREG(info.st_mode) and info.st_uid == os.getuid() and info.st_nlink == 1
             and stat.S_IMODE(info.st_mode) == 0o600 and info.st_size > 0, 'PRIMARY_FIRST_ROWS_BEFORE_TRAFFIC')
    out = PRIVATE / ('soak-resource-tail-phase-' + uuid.uuid4().hex)
    save(PRIVATE / 'Root-soak-resource-tail-phase.once.json', {'config': config_ref, 'output': str(out), 'automatic_retry': False})
    out.mkdir(mode=0o700)
    started, wall = time.monotonic(), time.time()
    deadline = started + PHASE_CAP
    owned, resources, finals = [], {}, {}
    failure, result = None, 1
    def interrupted(*_):
        raise RuntimeError('OWN_PHASE_INTERRUPTED')
    signal.signal(signal.SIGTERM, interrupted)
    signal.signal(signal.SIGINT, interrupted)
    try:
        save(out / 'phase-owned.json', {'identity': fingerprint(os.getpid(), [sys.executable, str(SELF), *sys.argv[1:]]),
             'source': c['phase_source'], 'config': config_ref, 'started_monotonic': started,
             'started_unix_seconds': wall, 'phase_cap_seconds': PHASE_CAP, 'tail_at_elapsed_seconds': TAIL_AT,
             'primary_collectors_owned_by_Root_manual_cleanup_on_failure': True,
             'primary_outputs': [str(primary_docker), str(primary_host)]})
        inhibitor = spawn('idle-inhibitor', ['/usr/bin/caffeinate', '-i', '-w', str(os.getpid())], None, out, owned)
        argv = [sys.executable, traffic['outer']['path'], '--execute-owned-qa', '--manifest', traffic['manifest']['path'],
                '--manifest-sha256', traffic['manifest']['sha256'], '--binding', traffic['binding']['path'],
                '--binding-sha256', traffic['binding']['sha256']]
        child = spawn('traffic', argv, traffic['outer'], out, owned)
        resources = {'primary_docker': (primary_docker, 'docker', 28800, pd),
                     'primary_host': (primary_host, 'host', 28800, ph)}
        tail_entries = []
        checked = started
        while True:
            now = time.monotonic()
            need(now < deadline, 'PHASE30360_DEADLINE')
            need(abs((time.time() - wall) - (now - started)) <= 5, 'WALL_CLOCK_JUMP')
            need(inhibitor['child'].poll() is None, 'OWN_IDLE_INHIBITOR_EXITED')
            code = child['child'].poll()
            need(code in (None, 0), 'TRAFFIC_FAILED_EVIDENCE_RETAINED')
            if code == 0:
                need(now - child['record']['spawn_monotonic'] >= 28800, 'TRAFFIC_EXITED_BEFORE_SOAK_NOMINAL')
            if now - checked >= 30:
                pins()
                checked = now
            if not tail_entries and now - started >= TAIL_AT:
                pins()
                expected_docker = copy.deepcopy(pd)
                expected_docker['seconds'] = TAIL_SECONDS
                before_docker = roster('dockerstats')
                da = [sys.executable, c['docker_collector']['path'], '--execute-owned-qa', '--runtime',
                      c['runtime']['path'], '--runtime-sha256', c['runtime']['sha256'],
                      '--game-assembly-sha256', c['game_assembly_sha256'], '--seconds', str(TAIL_SECONDS)]
                td = spawn('tail-docker', da, c['docker_collector'], out, owned)
                tail_docker, tail_docker_ref = discover(td, 'dockerstats', before_docker, expected_docker, deadline)
                tail_host_binding = copy.deepcopy(ph)
                tail_host_binding.update(phase='soak-tail', seconds=TAIL_SECONDS, docker_observer_binding=tail_docker_ref)
                tail_host_file = out / 'tail-host-binding.json'
                save(tail_host_file, tail_host_binding)
                tail_host_ref = ref_for(tail_host_file)
                before_host = roster('host-resource')
                ha = [sys.executable, c['host_collector']['path'], '--execute-owned-readonly',
                      '--binding', tail_host_ref['path'], '--binding-sha256', tail_host_ref['sha256']]
                th = spawn('tail-host', ha, c['host_collector'], out, owned)
                tail_host, tail_host_output_ref = discover(th, 'host-resource', before_host, tail_host_binding, deadline)
                json_refs.extend([tail_docker_ref, tail_host_ref, tail_host_output_ref])
                tail_entries = [td, th]
                resources.update(tail_docker=(tail_docker, 'docker', TAIL_SECONDS, expected_docker),
                                 tail_host=(tail_host, 'host', TAIL_SECONDS, tail_host_binding))
                save(out / 'tail-bindings.json', {'docker': tail_docker_ref, 'host': tail_host_ref,
                     'primary_host_input': c['primary_host_binding'], 'changed_host_fields_only': ['phase', 'seconds', 'docker_observer_binding'],
                     'docker_spawn_elapsed': td['record']['spawn_monotonic'] - started,
                     'host_spawn_elapsed': th['record']['spawn_monotonic'] - started,
                     'discovery': 'OWN_SPAWN_PLUS_NEW_UUID_SET_DIFFERENCE_EXACT_FULL_BINDING_SINGLE_CANDIDATE'})
            for name, args in resources.items():
                if name not in finals:
                    value = summary(*args)
                    if value is not None:
                        finals[name] = {'summary': ref_for(args[0] / 'summary.json'), 'status': value['status']}
            for entry in tail_entries:
                need(entry['child'].poll() in (None, 0), 'OWN_TAIL_COLLECTOR_FAILED')
            if child['child'].poll() == 0 and len(finals) == 4 and all(e['child'].poll() == 0 for e in tail_entries):
                pins()
                result = 0
                break
            time.sleep(.25)
    except BaseException as error:
        failure = error_code(error)
    finally:
        # Повторный signal не заменяет сохранение cleanup audit; handler больше не поднимает исключение.
        signal.signal(signal.SIGTERM, signal.SIG_IGN)
        signal.signal(signal.SIGINT, signal.SIG_IGN)
        cleanup = stop_owned(owned, deadline)
        if any(r.get('manual_Root_cleanup_required') for r in cleanup):
            result = 1
            failure = failure or 'OWN_CHILD_MANUAL_ROOT_CLEANUP_REQUIRED'
        save(out / 'phase-complete.json', {'phase_exit_code': result, 'failure': failure,
             'elapsed_seconds': time.monotonic() - started, 'ended_unix_seconds': time.time(),
             'resource_finals': finals, 'own_child_cleanup': cleanup,
             'primary_Root_collectors_manual_cleanup_on_failure': result != 0,
             'resource_actual_coverage_requires_separate_review': True,
             'host_deadline_minus10_is_not_nominal_data_PASS': True, 'T3_PASS': False})
    print(json.dumps({'output': str(out), 'phase_exit_code': result, 'failure': failure}))
    return result


if __name__ == '__main__':
    try:
        result = main()
    except BaseException as error:
        print(json.dumps({'status': 'REFUSED', 'failure': error_code(error),
                          'primary_Root_collectors_manual_cleanup_required': True, 'T3_PASS': False}))
        result = 1
    raise SystemExit(result)
