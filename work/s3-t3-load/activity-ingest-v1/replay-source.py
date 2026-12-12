#!/usr/bin/env python3
"""Root-only OFFLINE replay of sealed actor3 rows; no SDK import/constructor, DB or project writes."""
import argparse
import ast
from collections import Counter, deque
import copy
import hashlib
import json
import math
from pathlib import Path
import sys
from types import SimpleNamespace

sys.dont_write_bytecode=True
ROOT=Path('/Users/vokinsilok/DevGame');HERE=Path(__file__).absolute().parent

def need(ok,code):
    if not ok:raise ValueError(code)

def read(ref,decode=True):
    p=Path(ref['path']);need(p.is_absolute() and not any(q.is_symlink() for q in (p,*p.parents)) and p.stat().st_size<=2*1024*1024,'PINNED_SMALL_INPUT')
    raw=p.read_bytes();need(hashlib.sha256(raw).hexdigest()==ref['sha256'],'INPUT_SHA');return json.loads(raw) if decode else raw

class Clock:
    now=0.0
    def time(self):return self.now

def actor_class(source,metrics_source,clock,status):
    # Only definitions are compiled in this test process; top-level driver imports/main are excluded.
    tree=ast.parse(source);klass=next(n for n in tree.body if isinstance(n,ast.ClassDef) and n.name=='Actor')
    number=next(n for n in tree.body if isinstance(n,ast.FunctionDef) and n.name=='number')
    finite=next(n for n in ast.parse(metrics_source).body if isinstance(n,ast.FunctionDef) and n.name=='finite')
    mg={'math':math};exec(compile(ast.fix_missing_locations(ast.Module(body=[finite],type_ignores=[])),'<source-finite>','exec'),mg)
    native=SimpleNamespace(PROFILE='s3.0.0-dev',read_private=lambda _:copy.deepcopy(status))
    env={'math':math,'time':clock,'metrics':SimpleNamespace(finite=mg['finite']),'native':native,'PURPOSE':'devgame-s3-qa-v1'}
    exec(compile(ast.fix_missing_locations(ast.Module(body=[number,klass],type_ignores=[])),'<source-Actor>','exec'),env)
    return env['Actor'],klass

def make(klass,summary,directory):
    a=klass.__new__(klass)  # Deliberately no Actor.__init__/NativeClient/session construction.
    a.args=SimpleNamespace(status_interval=5,rest_profile=False,min_input_hz=5,cluster_x=0,cluster_z=0)
    a.values={'run_id':summary['run_id'],'server':summary['server_id']};a.ordinal=3
    a.owner=next(c['owner_public_id'] for c in summary['clients'] if c['ordinal']==3)
    a.latest=a.last_step=a.last_activity=None;a.history=deque(maxlen=128);a.movement_metres=0
    a.counts=Counter(next(c['actions'] for c in summary['clients'] if c['ordinal']==3));a.directory=directory
    return a

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-offline-replay',action='store_true');p.add_argument('--manifest-sha256',required=True);args=p.parse_args()
    need(args.execute_offline_replay,'EXPLICIT_ROOT_OFFLINE_REPLAY')
    m=read({'path':str(HERE/'manifest.json'),'sha256':args.manifest_sha256})
    need(m['offline_replay_source_ready'] is True and hashlib.sha256(Path(__file__).read_bytes()).hexdigest()==m['files_sha256']['replay-source.py'],'REVIEWED_REPLAY_SOURCE')
    spec=m['replay'];summary=read(spec['summary']);need(summary['failure']=='ACTIVE_OR_CLUSTER_INTERVAL_BROKEN' and summary['complete'] is False,'OLD_FAILURE_RETAINED')
    old_source=read(m['preimage'],False);new_source=read(m['external_driver'],False);metrics_source=read(spec['metrics_source'],False)
    rows=[read(r) for r in spec['actual_rows']];need(len(rows)==6 and [r['sequence'] for r in rows]==[7,8,9,10,11,12] and all(a['unix_seconds']<b['unix_seconds'] for a,b in zip(rows,rows[1:])),'ACTUAL_ORDERED_RETAINED_ROWS')
    clock=Clock();new_type,_=actor_class(new_source,metrics_source,clock,rows[-1]);old_type,old_ast=actor_class(old_source,metrics_source,clock,rows[-1])
    directory=Path(spec['actual_rows'][-1]['path']).parent;new=make(new_type,summary,directory);old=make(old_type,summary,directory)
    command=next(n for n in old_ast.body if isinstance(n,ast.AsyncFunctionDef) and n.name=='command')
    branches=[n for n in ast.walk(command) if isinstance(n,ast.If) and len(n.body)==1 and isinstance(n.body[0],ast.Assign)
              and ast.dump(n.body[0].targets[0])==ast.dump(ast.Attribute(value=ast.Name(id='self',ctx=ast.Load()),attr='latest',ctx=ast.Store()))
              and isinstance(n.body[0].value,ast.Name) and n.body[0].value.id=='full']
    need(len(branches)==1,'EXACT_OLD_SOURCE_COMPLETED_STEP_LATEST_BRANCH')
    old_branch=compile(ast.fix_missing_locations(ast.Module(body=branches,type_ignores=[])),'<old-command-latest-branch>','exec')
    for index,row in enumerate(rows):
        clock.now=row['unix_seconds']+.001;new.ingest(copy.deepcopy(row))
        if index<len(rows)-1:exec(old_branch,{'self':old,'full':copy.deepcopy(row)})
        else:old.observe()  # Only authentic final status is retained; no invented periodic history.
        if row['sequence']==10:
            size,distance=len(new.history),new.movement_metres
            new.ingest(copy.deepcopy(rows[2]))  # Authentic older seq9 is still fresh (<8s) here.
            need(len(new.history)==size and new.movement_metres==distance,'OLD_FRESH_TIMESTAMP_NOT_DOUBLE_COUNTED')
    distance=new.movement_metres;need(distance>=2.009601 and len(new.history)==6 and new.active(0),'ACTUAL_RETAINED_PATH_AND_ACTIVE_PREDICATES')
    old_reported=next(c['movement_metres'] for c in summary['clients'] if c['ordinal']==3)
    need(old_reported==.742 and old_reported<distance and old.movement_metres==0 and len(old.history)==1,'OLD_REPORTED_UNDERCOUNT_AND_RETAINED_SOURCE_PATH')
    size=len(new.history);new.ingest(copy.deepcopy(rows[-1]));need(len(new.history)==size and new.movement_metres==distance,'DUPLICATE_TIMESTAMP_NOT_DOUBLE_COUNTED')
    rejected=[]
    for name,code in [('regression','NATIVE_COUNTER_REGRESSION'),('jump','AUTHORITATIVE_POSITION_JUMP'),('owner','NATIVE_OWNER_CHANGED'),('stale','NATIVE_STATUS_IDENTITY_OR_FRESHNESS')]:
        bad=copy.deepcopy(rows[-1]);bad['unix_seconds']+=.01;clock.now=bad['unix_seconds']+.001
        if name=='regression':bad['network_input']['accepted']-=1
        elif name=='jump':bad['current_position']['x']+=5
        elif name=='owner':bad['owner_public_id']='deliberate-negative-owner'
        else:bad['unix_seconds']=clock.now-9
        try:new.ingest(bad)
        except ValueError as error:need(str(error)==code,'EXACT_NEGATIVE_GUARD');rejected.append(code)
        else:raise ValueError('NEGATIVE_GUARD_NOT_REJECTED')
    print(json.dumps({'status':'OFFLINE_REPLAY_CHECKS_COMPLETED_NO_RUNTIME_CLAIM','actual_retained_path_metres':distance,'historical_summary_movement_metres':old_reported,
        'old_retained_only_replay_motion':old.movement_metres,'old_periodic_history_not_reconstructed':True,'actual_rows':6,'duplicate_and_fresh_old_timestamp_ignored':True,
        'deliberately_corrupted_negative_rows_rejected':rejected,'SDK_constructed':False,'project_files_written':False,'runtime_hardware_or_T3_PASS':False},allow_nan=False))

if __name__=='__main__':main()
