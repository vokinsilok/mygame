#!/usr/bin/env python3
"""Bounded readonly macOS host I/O/CPU raw capture; optional shared-PG footprint, no gate verdict."""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import re
import selectors
import signal
import stat
import subprocess
import time
import uuid

ROOT=Path('/Users/vokinsilok/DevGame')
SOURCE=Path('/Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-63-final-visual-budget/runtime-recovery-20261121/source-pins.json')
SOURCE_SHA='2dac0717ae14243d43aa16e31bec51001394b8c40ec28b57f0f249eb4773031e'
BUILD_SHA='751bee3cbfc590d0a2e5bbff8382bdea607f40aac9d301fdcb3277f1d9512fa7'
GA='26df577ff57f3453652fe03016d7bdc2fe2156778d32de889f4e4f6afb4e76da'

def need(ok,code):
    if not ok:raise ValueError(code)

def digest(p):
    p=Path(p);need(p.is_absolute() and not any(q.is_symlink() for q in (p,*p.parents)),'ABSOLUTE_NO_SYMLINK')
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def read(ref):
    p=Path(ref['path']);need(p.stat().st_size<=2*1024*1024 and re.fullmatch('[0-9a-f]{64}',ref['sha256']) and digest(p)==ref['sha256'],'EXACT_SMALL_INPUT');return json.loads(p.read_bytes())

def private(p,value):
    raw=json.dumps(value,ensure_ascii=False,allow_nan=False).encode();need(len(raw)<=65536,'JSON64K')
    fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw)

def footprint(paths,deadline):
    rows={}
    for name,p in paths.items():
        if p is None:rows[name]={'observed':False,'reason':'NOT_BOUND'};continue
        path=Path(p);need(path.is_absolute() and path.is_dir() and not any(q.is_symlink() for q in (path,*path.parents)),'EXPLICIT_PG_DIRECTORY')
        budget=min(3,deadline-time.monotonic())
        if budget<=0:rows[name]={'observed':False,'reason':'DEADLINE'};continue
        try:
            r=subprocess.run(['/usr/bin/du','-sk',str(path)],stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,text=True,timeout=budget)
            need(r.returncode==0 and len(r.stdout.encode())<=4096,'DU_READ_FAILED');n,text=r.stdout.strip().split(None,1)
            need(n.isdecimal() and text==str(path),'DU_EXACT_PATH');rows[name]={'observed':True,'allocated_KiB':int(n),'unix_seconds':time.time()}
        except (OSError,subprocess.TimeoutExpired,ValueError) as e:rows[name]={'observed':False,'reason':str(e) if isinstance(e,ValueError) else type(e).__name__}
    return rows

def main():
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--execute-owned-readonly',action='store_true')
    for name in ('binding','binding-sha256'):p.add_argument('--'+name,required=True)
    a=p.parse_args();need(a.execute_owned_readonly,'EXPLICIT_ROOT_READONLY')
    bref={'path':str(Path(a.binding).absolute()),'sha256':a.binding_sha256};b=read(bref)
    need(set(b)=={'purpose','execution_ready','collector_sha256','canonical_source','canonical_build','runtime','docker_observer_binding','seconds','phase','host_disk','pg_directories'},'BOUND_SCHEMA_NO_CREDENTIAL_FIELDS')
    need(b['purpose']=='devgame-s3-canonical63-host-resource-v1' and b['execution_ready'] is True and digest(Path(__file__).absolute())==b['collector_sha256'],'REVIEWED_BINDING_PENDING')
    need(b['canonical_source']=={'path':str(SOURCE),'sha256':SOURCE_SHA} and len(read(b['canonical_source']))==587,'CANONICAL_SOURCE587')
    need(b['canonical_build']=={'path':str(SOURCE.parent/'FROZEN_BUILD_HASHES.json'),'sha256':BUILD_SHA},'CANONICAL_BUILD63');read(b['canonical_build'])
    runtime=read(b['runtime']);rp=Path(b['runtime']['path']);info=rp.stat()
    need(stat.S_IMODE(info.st_mode)==0o600 and info.st_uid==os.getuid() and info.st_nlink==1,'OWN_PRIVATE_RUNTIME')
    need(re.fullmatch('t3-(?:load|soak)-[a-z0-9-]{1,32}',runtime['run']) and re.fullmatch('[0-9a-f]{32}',runtime['run_id']) and str(uuid.UUID(runtime['server_id']))==runtime['server_id'],'LOAD_SOAK_NAMESPACE')
    need(rp.parent==ROOT/'work/s3-t3-stand/stands'/runtime['run'] and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204 and not any(k.startswith('qa_') and v for k,v in runtime.items()),'DEFAULT_PHASE_RUNTIME')
    observer=read(b['docker_observer_binding']);identity=observer['container_identity']
    need(observer['runtime_sha256']==b['runtime']['sha256'] and observer['run']==runtime['run'] and observer['game_assembly_sha256']==GA and len(identity)==3 and re.fullmatch('[0-9a-f]{64}',identity[0]),'EXISTING_OBSERVER_SAME_PHASE_IDENTITY')
    need(Path(b['docker_observer_binding']['path']).parent.parent==rp.parent/'private','OWN_OBSERVER_BINDING')
    seconds=b['seconds'];need(type(seconds) is int and 30<=seconds<=28800 and b['phase'] in ('smoke','awake','soak','soak-tail'),'FIXED_BOUNDED_WINDOW')
    device=b['host_disk'];need(type(device) is str and re.fullmatch('disk[0-9]+(?:s[0-9]+)*',device),'EXPLICIT_ROOT_DEVICE_NOT_GUESSED')
    pg=b['pg_directories'];need(set(pg)=={'data','wal'} and all(v is None or type(v) is str for v in pg.values()),'OPTIONAL_PG_SHARED_CLUSTER_SCOPE')
    refs=[bref,{'path':str(Path(__file__).absolute()),'sha256':b['collector_sha256']},b['runtime'],b['canonical_source'],b['canonical_build'],b['docker_observer_binding']]
    def pins():need(all(digest(Path(r['path']))==r['sha256'] for r in refs),'INPUT_DRIFT')
    pins();folder=rp.parent/'private';need(not any(q.is_symlink() for q in (folder,*folder.parents)) and stat.S_IMODE(folder.stat().st_mode)==0o700 and folder.stat().st_uid==os.getuid(),'OWN_PRIVATE_OUTPUT')
    out=folder/('host-resource-'+uuid.uuid4().hex);out.mkdir(mode=0o700);private(out/'binding.json',b)
    start,wall=time.monotonic(),time.time();deadline=start+seconds;failure=None;child=selector=None;rows=total=0;first=last=None
    before=after={};fd=None
    def interrupted(*_):raise RuntimeError('OWN_CAPTURE_INTERRUPTED')
    signal.signal(signal.SIGTERM,interrupted);signal.signal(signal.SIGINT,interrupted)
    try:
        before=footprint(pg,deadline)
        fd=os.open(out/'host-iostat.jsonl',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
        child=subprocess.Popen(['/usr/sbin/iostat','-w','10','-c',str(math.ceil(seconds/10)+1),device],stdout=subprocess.PIPE,stderr=subprocess.STDOUT)
        selector=selectors.DefaultSelector();selector.register(child.stdout,selectors.EVENT_READ);buffer=b'';checked=start
        with os.fdopen(fd,'wb') as stream:
            fd=None
            while time.monotonic()<deadline-10:
                now=time.monotonic();need(abs((time.time()-wall)-(now-start))<=5,'WALL_CLOCK_JUMP')
                if now-checked>=10:pins();checked=now
                events=selector.select(min(1,max(0,deadline-10-now)))
                for key,_ in events:
                    raw=os.read(key.fd,8192)
                    if not raw:raise ValueError('IOSTAT_ENDED_BEFORE_WINDOW')
                    buffer+=raw;need(len(buffer)<=16384,'RAW_BUFFER16K')
                    while b'\n' in buffer:
                        line,buffer=buffer.split(b'\n',1);need(len(line)<=4096,'RAW_LINE4K')
                        t=time.monotonic();row={'unix_seconds':time.time(),'elapsed_seconds':t-start,'raw_iostat':line.decode('utf-8','strict')}
                        wire=(json.dumps(row,allow_nan=False)+'\n').encode();total+=len(wire);need(total<=8*1024*1024,'RAW_OUTPUT8M');stream.write(wire);stream.flush();rows+=1
                        first=t-start if first is None else first;last=t-start
                need(len(buffer)<=4096,'INCOMPLETE_LINE4K')
            selector.close()
        need(rows>0,'RAW_IOSTAT_NOT_OBSERVED');after=footprint(pg,deadline-4);pins()
    except (Exception,KeyboardInterrupt) as e:failure=type(e).__name__+(':'+str(e) if isinstance(e,ValueError) else '')
    finally:
        if selector is not None:selector.close()
        if fd is not None:os.close(fd)
        if child is not None:
            if child.poll() is None:child.terminate()
            try:child.wait(timeout=2)
            except subprocess.TimeoutExpired:child.kill();child.wait(timeout=2)
            if child.stdout is not None:child.stdout.close()
    private(out/'summary.json',{'status':'RAW_COLLECTED_REVIEW_REQUIRED' if failure is None else 'FAILED','failure':failure,'raw_lines':rows,'raw_bytes':total,'raw_first_elapsed':first,'raw_last_elapsed':last,'elapsed_seconds':time.monotonic()-start,'window_seconds':seconds,'phase':b['phase'],'own_iostat_exit_code':None if child is None else child.returncode,'host_global_not_per_game':True,'first_iostat_report_may_be_since_boot':True,'raw_header_units_unverified':True,'PG_scope':'shared-cluster allocated footprint; not per-database or physical I/O','PG_before':before,'PG_after':after,'container_liveness_checked_here':False,'gate_verdict_claimed':False,'gpu_verified':False,'leak_absence_verified':False})
    print(json.dumps({'output':str(out),'status':'RAW_COLLECTED_REVIEW_REQUIRED' if failure is None else 'FAILED'}));return int(failure is not None)

if __name__=='__main__':raise SystemExit(main())
