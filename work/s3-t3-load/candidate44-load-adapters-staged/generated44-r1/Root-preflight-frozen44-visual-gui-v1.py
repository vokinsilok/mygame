#!/usr/bin/env python3
"""Readonly Root proof for the explicit Mac44/Linux29 JobQueue workers2 experiment; no performance verdict."""
from pathlib import Path
import argparse
import hashlib
import importlib.util
import json
import os
import shlex
import re
import subprocess
import time

ROOT=Path(__file__).resolve().parents[4];OUT=Path(__file__).resolve().parent
def sha(path):
 with Path(path).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def mod(name,path):
 s=importlib.util.spec_from_file_location(name,path);m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m
p=argparse.ArgumentParser();p.add_argument('name');p.add_argument('--phase',choices=('t3-visual-corpse-s3b-r1',),default='t3-visual-corpse-s3b-r1');a=p.parse_args();assert re.fullmatch(r'[a-z0-9-]{1,64}',a.name)
iso=mod('pre33_iso',ROOT/'tools/s3/isolated-world.py');met=mod('pre33_met',ROOT/'tools/s3/load-metrics.py');v=iso.load(a.phase)
ids=subprocess.run(['docker','ps','--filter','label=devgame.s3.run='+v['run_id'],'--filter','label=devgame.s3.qa='+iso.PURPOSE,'--format','{{.ID}}'],check=True,capture_output=True,text=True,timeout=5).stdout.split();assert len(ids)==1
raw=subprocess.run(['docker','inspect','--format','{{json .Id}} {{json .Name}} {{json .Config.Image}} {{json .Config.Labels}} {{json .State}}',ids[0]],check=True,capture_output=True,text=True,timeout=5).stdout.strip();dec=json.JSONDecoder();parts=[]
while raw:
 x,end=dec.raw_decode(raw);parts.append(x);raw=raw[end:].lstrip()
cid,name,image,labels,state=parts
extra=subprocess.run(['docker','inspect','--format','{{json .Mounts}} {{json .Args}}',cid],check=True,capture_output=True,text=True,timeout=5).stdout.strip(); mounts,end=dec.raw_decode(extra);argv=json.loads(extra[end:].strip())
active_path=str(ROOT/'work/s3-t3-integration/candidate-44-inventory-preview/FrozenBuilds/LinuxARM64r29')
assert len(mounts)==1 and mounts[0]['Source']==active_path and mounts[0]['Destination']=='/game' and mounts[0]['RW'] is False
assert argv==['-batchmode','-nographics','-logFile','-','--s1-server','-job-worker-count','2']
for flag in ('DEVGAME_S3_QA_WEAPON_FAULT','DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC','DEVGAME_S3_QA_SHAPE_QUERY'):
 query=subprocess.run(['docker','exec',cid,'/usr/bin/printenv',flag],capture_output=True,text=True,timeout=5)
 assert query.returncode in (0,1) and query.stdout.strip() in ('','0')

assert state['Running'] and labels['devgame.s3.qa']==iso.PURPOSE and labels['devgame.s3.run']==v['run_id']
matches=[]
for path in iso.run_path(a.phase).glob('runtime-*.json'):
 r=json.loads(path.read_text())
 if not (r['world_container']==name.lstrip('/') and r['world_owner']==labels['devgame.s3.owner'] and r['world_image']==image and r['run_id']==v['run_id']):continue
 try:os.kill(r['world_pid'],0);os.kill(r['common_pid'],0)
 except ProcessLookupError:continue
 process=subprocess.run(['ps','-ww','-p',str(r['world_pid']),'-o','comm=','-o','command='],capture_output=True,text=True,timeout=3,check=True).stdout
 assert 0<len(process.encode())<=32768
 words=shlex.split(process);assert '--name' in words and words[words.index('--name')+1]==name.lstrip('/') and image in words
 stdout=subprocess.run(['/usr/sbin/lsof','-a','-p',str(r['world_pid']),'-d','1','-Fn'],capture_output=True,text=True,timeout=3,check=True).stdout
 assert len(stdout.encode())<=4096 and [line[1:] for line in stdout.splitlines() if line.startswith('n')]==[r['world_log']]
 matches.append((path,r))
assert len(matches)==1;rp,r=matches[0]
assert r['server_id']==v['server'] and r['profile']=='s3.0.0-dev' and r['protocol_revision']==204 and not any(k.startswith('qa_') and val for k,val in r.items())
sp=ROOT/'work/s3-t3-integration/candidate-44-inventory-preview/source-pins.json';bp=ROOT/'work/s3-t3-integration/candidate-44-inventory-preview/FROZEN_BUILD_HASHES.json'
assert sha(sp)=='8f4fab2795933bad4f7941faa9f628159018e357a7e8397d5fd5d9a004d29bf5'
assert sha(bp)=='f913e4f6a23b5fe84a35cab83364ad7c48674cda84daedcd18ef435ffca35194'
sources=json.loads(sp.read_text());assert len(sources)==587
cp=ROOT/'work/s3-t3-integration/candidate-45-caller-handoff-timing/source-pins.json';assert sha(cp)=='0092f01d1663d95421b3b63eee701e577b20ce03ee5aadd760d2af6e57b829eb'
current=json.loads(cp.read_text());assert len(current)==587 and all(sha(ROOT/k)==h for k,h in current.items())
deltas={k for k in sources if sources[k]!=current[k]};assert len(deltas)==5
for key,value in sources.items():
    witness=ROOT/'work/s3-t3-load/request-caller-timing-staged'/(Path(key).name+'.before') if key in deltas else ROOT/key
    assert sha(witness)==value
assert r['world_bundle_path']==str(ROOT/'work/s3-t3-integration/candidate-44-inventory-preview/FrozenBuilds/LinuxARM64r29') and r['world_bundle_manifest']=={'path':str(bp),'sha256':sha(bp)}
server=json.loads(bp.read_text())['builds']['LinuxARM64r29'];active=ROOT/'work/s3-t3-integration/candidate-44-inventory-preview/FrozenBuilds/LinuxARM64r29'
assert not any(p.is_symlink() for p in active.rglob('*'))
files={str(p.relative_to(active)):sha(p) for p in sorted(active.rglob('*')) if p.is_file()}
assert len(files)==957 and files==server['files']
sample=met.WorldLogMetrics(Path(r['world_log']),v).sample(time.monotonic());assert sample['authoritative_online']==0
d={'status':'ACTUAL_LINUX29_WORKERS2_ROOT_PREFLIGHT','runtime_path':str(rp),'runtime_sha256':sha(rp),'world_pid':r['world_pid'],'common_pid':r['common_pid'],
 'world_log':r['world_log'],'live_container_id':cid,'started_at':state['StartedAt'],'run_id':r['run_id'],'server_id':r['server_id'],
 'selected_by':'exact live container label+name+owner+image+run, not latest filename','canonical_server_build_key':'LinuxARM64r29','actual_world_mount_matches_canonical_server':True,'default_fault_trace_off':True,'fault_flags_off':True,'actual_readonly_canonical_mount_verified':True,'actual_binary_arguments_verified':True,'actual_explicit_environment_flags_verified':True,'canonical44_source587_before_witness_exact':True,'current45_active_source587_exact':True,'historical_GUI44_not_current45_gameplay_proof':True,'server957_exact':True,
 'source_manifest_sha256':sha(sp),'server_game_assembly_sha256':server['game_assembly_sha256'],'build_manifest_sha256':sha(bp),'authoritative_online_before_native':0,'reader_source_sha256':sha(Path(__file__)),'server_job_worker_count':2,'actual_server_argv':argv,'expected_client_job_worker_count':1,'actual_client_worker_argv_verified':False}
dest=OUT/(a.name+'.json')
with dest.open('x') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'proof':str(dest),'sha256':sha(dest),**{k:d[k] for k in ['runtime_path','runtime_sha256','world_pid','common_pid','live_container_id']}}))
