#!/usr/bin/env python3
"""Root-only in-memory source eligibility checks; no SDK imports, project writes or runtime claims."""
import argparse
import ast
from collections import deque
import hashlib
import json
from pathlib import Path
import sys
from types import SimpleNamespace

sys.dont_write_bytecode=True
HERE=Path(__file__).absolute().parent

def need(ok,code):
    if not ok:raise ValueError(code)

def read(ref,decode=True):
    p=Path(ref['path']);need(p.is_absolute() and not any(q.is_symlink() for q in (p,*p.parents)) and p.stat().st_size<=2*1024*1024,'PINNED_SMALL_INPUT')
    raw=p.read_bytes();need(hashlib.sha256(raw).hexdigest()==ref['sha256'],'EXACT_INPUT_SHA');return json.loads(raw) if decode else raw

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-offline-eligibility',action='store_true');p.add_argument('--manifest-sha256',required=True);a=p.parse_args()
    need(a.execute_offline_eligibility,'EXPLICIT_ROOT_SOURCE_REVIEWED_OFFLINE_FLAG')
    m=read({'path':str(HERE/'manifest.json'),'sha256':a.manifest_sha256});need(m['offline_eligibility_source_ready'] is True and hashlib.sha256(Path(__file__).read_bytes()).hexdigest()==m['files_sha256']['replay-eligibility.py'],'REVIEWED_SOURCE_HARNESS')
    old=ast.parse(read(m['preimage'],False));tree=ast.parse(read(m['external_driver'],False))
    actor=next(n for n in tree.body if isinstance(n,ast.ClassDef) and n.name=='Actor');cycle=next(n for n in actor.body if isinstance(n,ast.AsyncFunctionDef) and n.name=='cycle')
    nodes=[n for n in cycle.body if isinstance(n,ast.If) and any(isinstance(s,ast.Expr) and isinstance(s.value,ast.Call) and isinstance(s.value.func,ast.Attribute) and s.value.func.attr=='enqueue' for s in n.body)]
    need(len(nodes)==1,'ONE_SOURCE_ELIGIBILITY_BLOCK');block=compile(ast.fix_missing_locations(ast.Module(body=nodes,type_ignores=[])),'<source-storage-eligibility>','exec')
    queue=next(n for n in tree.body if isinstance(n,ast.ClassDef) and n.name=='ServiceQueue');env={'deque':deque}
    exec(compile(ast.fix_missing_locations(ast.Module(body=[queue],type_ignores=[])),'<source-ServiceQueue>','exec'),env)
    def make(first=None):return SimpleNamespace(ordinal=2,storage_role=True,storage_first_completed_at=first,initial_material=object(),storage_pending=False,storage_wait_started=None,storage_phase='idle',service_queue=env['ServiceQueue'](5))
    def trigger(state,measured,turn):exec(block,{'self':state,'measured':measured,'turn':turn,'time':SimpleNamespace(monotonic=lambda:1.0)})
    state=make();trigger(state,False,2);need(not state.storage_pending and not state.service_queue.waiting,'NO_PREMEASURED_ENQUEUE')
    trigger(state,True,3);need(state.storage_pending and list(state.service_queue.waiting)==[2] and state.storage_phase=='queued','FIRST_MEASURED_CYCLE_LATCHES_DESPITE_CADENCE_MISMATCH')
    trigger(state,True,4);need(list(state.service_queue.waiting)==[2] and state.service_queue.max_pending==1 and state.service_queue.grants==0,'PENDING_PREVENTS_DUPLICATE')
    # Opaque non-null branch sentinel only: NOT an observed/forged completion timestamp.
    after_first=make(object());trigger(after_first,True,3);need(not after_first.storage_pending and not after_first.service_queue.waiting,'POST_FIRST_NONMATCHING_TURN_WAITS')
    trigger(after_first,True,18);need(list(after_first.service_queue.waiting)==[2] and after_first.storage_pending,'POST_FIRST_RETURNS_TO_ORIGINAL16_CADENCE')
    closed=make();closed.service_queue.failed_closed=True
    try:trigger(closed,True,3)
    except ValueError as error:need(str(error)=='SERVICE_QUEUE_UNAVAILABLE','FAILED_CLOSED_ENQUEUE_ERROR')
    else:raise ValueError('FAILED_CLOSED_ENQUEUE_NOT_REJECTED')
    try:closed.service_queue.claim(2)
    except ValueError as error:need(str(error)=='SERVICE_QUEUE_RETURN_FAILED','FAILED_CLOSED_CLAIM_ERROR')
    else:raise ValueError('FAILED_CLOSED_CLAIM_NOT_REJECTED')
    need(closed.service_queue.grants==0 and not closed.service_queue.waiting and not closed.storage_pending,'FAILED_CLOSED_NO_GRANTS_OR_QUEUE')
    oldactor=next(n for n in old.body if isinstance(n,ast.ClassDef) and n.name=='Actor')
    previous=next(n for n in oldactor.body if isinstance(n,ast.AsyncFunctionDef) and n.name=='storage_roundtrip')
    current=next(n for n in actor.body if isinstance(n,ast.AsyncFunctionDef) and n.name=='storage_roundtrip')
    need(ast.dump(previous,include_attributes=False)==ast.dump(current,include_attributes=False),'ACTUAL_RETURN_AND_COMPLETION_TIMESTAMP_SOURCE_UNCHANGED')
    print(json.dumps({'status':'OFFLINE_ELIGIBILITY_SOURCE_CASES_COMPLETED_NOT_RUNTIME','premeasured_enqueues':0,'first_measured_queued_once':True,'pending_deduplicated':True,'post_first_cadence16':True,'failed_closed_grants':0,'first_completion_timestamp_fabricated':False,'post_completion_case_uses_opaque_branch_sentinel_not_timestamp':True,'SDK_imported':False,'project_writes':False,'actual_storage_roundtrip_or_T3_PASS':False}))

if __name__=='__main__':main()
