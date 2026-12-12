#!/usr/bin/env python3
"""Явный offline regression actual ingest: redacted numeric trace, no NativeClient ctor/network/SQL."""
import argparse
from collections import Counter, deque
import hashlib
import importlib.util
import json
import math
import os
from pathlib import Path
import sys
from types import SimpleNamespace

sys.dont_write_bytecode = True
ROOT = Path('/Users/vokinsilok/DevGame')
STAGE = ROOT / 'work/s3-t3-load/capture-clock-v10-staged'
OLD = ROOT / 'work/s3-t3-load/worker-bounded-v9-staged/load-clients-workers-v9.py'
NEW = STAGE / 'load-clients-capture-clock-v10.py'
PINS = {
    str(OLD): 'd481b8d3026ec51f724f45da503b98c44026d8d0ecc375d3a1eb3d902ba9cb73',
    str(NEW): '017c524be71d50f038144868e1480bb0e5f2557cf7986dc0514ab7f70a8880db',
    str(ROOT/'work/s3-t3-load/worker-bounded-v9-staged/gameplay-probe-workers1.py'): 'd1fc259cd91ee6b20e2c7c8556e9051e27010595c408d0c0353062e3553b4c6f',
    str(ROOT/'tools/s3/isolated-world.py'): '308902ce4496fd36ff955df24ac73fc33551a5ed6a2a7f6a8110eb26f3a959c3',
    str(ROOT/'tools/s3/load-metrics.py'): '8183b81d9d292894eeead9702c1dbc00eca2c15e1c556119580b3c2701ed8271',
}
# Только числовые поля из status/step5 actor18; production identities не копируются.
TRACE = (
    {'unix':1793892191.065, 'accepted':260, 'frame':1077, 'server':547.7677374983455, 'x':2.62319922, 'z':-1.5},
    {'unix':1793892191.759, 'accepted':273, 'frame':1115, 'server':547.1498368576355, 'x':2.90479875, 'z':-1.50000012},
)


def need(ok, code):
    if not ok:
        raise ValueError(code)

def sha(path):
    with Path(path).open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()

def module(name, path):
    spec = importlib.util.spec_from_file_location(name, path)
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result

class Clock:
    def __init__(self):
        self.wall, self.mono = TRACE[0]['unix'], 100.0
    def time(self):
        return self.wall
    def monotonic(self):
        return self.mono

def fixture(driver):
    clock = Clock()
    driver.time = clock  # Меняется ссылка только offline module, не global time/SDK.
    actor = driver.Actor.__new__(driver.Actor)  # Не вызывает mkdir/NativeClient из runtime ctor.
    actor.args = SimpleNamespace(status_interval=5, rest_profile=False, min_input_hz=5, cluster_x=0, cluster_z=0)
    actor.values = {'run_id':'offline-numeric-trace', 'server':'offline-server'}
    actor.ordinal, actor.owner = 18, 'offline-redacted-owner'
    actor.latest, actor.last_activity, actor.movement_metres = None, None, 0
    actor.history, actor.counts = deque(maxlen=128), Counter({'view':1})
    actor.clock_wall_anchor, actor.clock_mono_anchor = clock.wall, clock.mono
    actor.clock_last_mono, actor.host_clock_skew_max_seconds = clock.mono, 0
    actor.network_clock_backsteps = actor.network_clock_backstep_max_seconds = 0
    actor.network_clock_backstep_first = actor.network_clock_backstep_last = None
    return actor, clock

def row(driver, data):
    return {'purpose':driver.PURPOSE, 'run_id':'offline-numeric-trace', 'server_id':'offline-server',
            'version':driver.native.PROFILE, 'protocol':204, 'unix_seconds':data['unix'],
            'ready':True, 'failure':'', 'owner_public_id':'offline-redacted-owner', 'frame':data['frame'],
            'life':0, 'sleeping':False, 'arrival_selection_allowed':False, 's3_control_blocked':False,
            'network_input':{'accepted':data['accepted'], 'server_time':data['server']},
            'current_position':{'x':data['x'], 'z':data['z']}}

def pair(driver, **changes):
    actor, clock = fixture(driver)
    actor.ingest(row(driver, dict(TRACE[0])))
    clock.wall, clock.mono = TRACE[1]['unix'], 100.694
    data = dict(TRACE[1]); data.update(changes)
    return actor, clock, data

def expected_fail(name, call, expected):
    try:
        call()
    except ValueError as error:
        need(str(error) == expected, name + '_WRONG_FAILURE')
        return {'case':name, 'status':'EXPECTED_FAIL', 'code':expected}
    need(False, name + '_DID_NOT_FAIL')

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--execute-offline-source-regression', action='store_true')
    parser.add_argument('--output', required=True)
    args = parser.parse_args()
    need(args.execute_offline_source_regression, 'EXPLICIT_OFFLINE_ONLY')
    output = Path(args.output)
    need(output.is_absolute() and output.parent == STAGE and output.name.startswith('offline-result-')
         and output.suffix == '.json' and not output.exists() and not any(p.is_symlink() for p in (output, *output.parents)), 'NEW_STAGE_OUTPUT_ONLY')
    need(all(sha(path) == pin for path, pin in PINS.items()), 'IMMUTABLE_SOURCE_PINS')
    old = module('capture_clock_old_offline', OLD)
    new = module('capture_clock_new_offline', NEW)
    checks = []
    actor, clock, data = pair(old)
    checks.append(expected_fail('old_actual_trace', lambda:actor.ingest(row(old,data)), 'NATIVE_COUNTER_REGRESSION'))
    actor, clock, data = pair(new)
    actor.ingest(row(new,data))
    expected_hz = 13 / (100.694 - 100.0)
    need(math.isclose(actor.input_hz(), expected_hz, rel_tol=1e-12), 'HOST_RECEIPT_HZ_EXACT')
    need(actor.network_clock_backsteps == 1 and math.isclose(actor.network_clock_backstep_max_seconds, TRACE[0]['server']-TRACE[1]['server'], rel_tol=1e-12), 'RAW_CLOCK_DIAGNOSTIC')
    need(actor.history[-1][2] == TRACE[1]['server'] and len(actor.history) == 2 and actor.active(clock.mono), 'ACTUAL_ACTIVE_CODE_MUST_ACCEPT_CORRECTION')
    checks.append({'case':'new_actual_trace_and_active', 'status':'PASS', 'input_hz':actor.input_hz(), 'host_receipt_span':100.694-100.0,
                   'raw_server_delta':TRACE[1]['server']-TRACE[0]['server'], 'backsteps':actor.network_clock_backsteps})
    for name, field, value, code in (
        ('accepted_regression','accepted',259,'NATIVE_COUNTER_REGRESSION'),
        ('frame_regression','frame',1076,'NATIVE_COUNTER_REGRESSION'),
        ('server_nan','server',float('nan'),'NATIVE_SERVER_CLOCK_INVALID'),
        ('server_infinite','server',float('inf'),'NATIVE_SERVER_CLOCK_INVALID'),
        ('server_negative','server',-.01,'NATIVE_SERVER_CLOCK_INVALID')):
        a, c, data = pair(new, **{field:value})
        checks.append(expected_fail(name, lambda a=a,data=data:a.ingest(row(new,data)), code))
    a, c, data = pair(new)
    c.wall += 6  # > existing5s audit; sample age6s is still within ordinary8s freshness.
    checks.append(expected_fail('host_wall_jump_gt5', lambda:a.ingest(row(new,data)), 'HOST_WALL_MONOTONIC_DIVERGENCE'))
    a, c, data = pair(new)
    c.mono = 99.0
    checks.append(expected_fail('host_monotonic_regression', lambda:a.ingest(row(new,data)), 'HOST_CAPTURE_CLOCK_INVALID'))
    a, c, data = pair(new)
    a.ingest(row(new,data)); length, distance, receipt = len(a.history), a.movement_metres, a.history[-1][6]
    for index in range(20):
        c.wall, c.mono = TRACE[1]['unix'] + .01*(index+1), 100.694 + .01*(index+1)
        repeated = dict(TRACE[1], unix=c.wall)
        a.ingest(row(new,repeated))
    need(len(a.history) == length and a.movement_metres == distance and a.history[-1][6] == receipt and a.network_clock_backsteps == 1, 'REPEATED_FRAME_INVENTED_PROGRESS')
    checks.append({'case':'repeated_frame_no_progress_or_backstep_duplicate','status':'PASS','history_points':len(a.history)})
    c.wall, c.mono = TRACE[1]['unix'] + .3, 100.994
    latest = a.latest
    a.ingest(row(new,dict(TRACE[0])))
    need(a.latest is latest and len(a.history) == length and a.history[-1][6] == receipt, 'STALE_STATUS_REPLACED_BASELINE')
    checks.append({'case':'stale_status_no_progress_baseline_preserved','status':'PASS'})
    need(all(sha(path) == pin for path, pin in PINS.items()), 'SOURCES_CHANGED_DURING_OFFLINE_CHECK')
    report = {'status':'OFFLINE_SOURCE_REGRESSION_PASS', 'checks':checks, 'check_count':len(checks),
              'trace':TRACE, 'trace_summary_sha256':'10baed7d8c8d4ed9f35784ec4d1360bf182568587f3c01593f996da055b6d028',
              'host_receipts':'controlled offline clock values; historical receipt times were not retained',
              'imports':'pinned V9/V10 plus immutable SDK/isolated/metrics definitions only',
              'native_ctor_called':False,'runtime_or_network_or_sql_called':False,'gameplay_pass_claimed':False,'actual50_pass':False,
              'input_hz_clock':'host_monotonic_receipt_new_frames','source_pins':PINS}
    raw = (json.dumps(report, ensure_ascii=False, allow_nan=False, indent=2)+'\n').encode()
    need(len(raw) <= 65536, 'OFFLINE_REPORT64K')
    fd = os.open(output, os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd,'wb') as stream:
        stream.write(raw)
    print(json.dumps({'status':report['status'],'checks':len(checks),'output':str(output),'sha256':sha(output),'actual50_pass':False}))

if __name__ == '__main__':
    try:
        main()
    except Exception as error:
        print(json.dumps({'status':'OFFLINE_SOURCE_REGRESSION_FAILED','error_type':type(error).__name__,
                          'code':str(error) if isinstance(error,ValueError) else 'OFFLINE_CHECK_FAILED'}))
        raise SystemExit(1)
