#!/usr/bin/env python3
"""Readonly Root proof for the explicit Mac58/Linux38 JobQueue workers2 experiment; no performance verdict."""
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
p=argparse.ArgumentParser();p.add_argument('name');p.add_argument('--phase',choices=('t3-r1','t3-load-meshy-smoke1','t3-load-meshy-r1','t3-soak-meshy-r1'),default='t3-r1');p.add_argument('--trace-plan',type=Path,required=True);p.add_argument('--trace-plan-sha256',required=True);a=p.parse_args();assert re.fullmatch(r'[a-z0-9-]{1,64}',a.name)
iso=mod('pre33_iso',ROOT/'tools/s3/isolated-world.py');met=mod('pre33_met',ROOT/'tools/s3/load-metrics.py');v=iso.load(a.phase)
assert a.phase=='t3-load-meshy-r1' and a.trace_plan.parent==iso.run_path(a.phase)/'private' and sha(a.trace_plan)==a.trace_plan_sha256
plan=iso.read_json(a.trace_plan,private=True);assert plan['purpose']==iso.PURPOSE and plan['run_id']==v['run_id'] and plan['server_id']==v['server'] and plan['actor_ordinal']==5
trace_runtime={k:plan[k] for k in ('purpose','operation','actor_ordinal','case_id')};trace_runtime['sha256']=a.trace_plan_sha256
ids=subprocess.run(['docker','ps','--filter','label=devgame.s3.run='+v['run_id'],'--filter','label=devgame.s3.qa='+iso.PURPOSE,'--format','{{.ID}}'],check=True,capture_output=True,text=True,timeout=5).stdout.split();assert len(ids)==1
raw=subprocess.run(['docker','inspect','--format','{{json .Id}} {{json .Name}} {{json .Config.Image}} {{json .Config.Labels}} {{json .State}}',ids[0]],check=True,capture_output=True,text=True,timeout=5).stdout.strip();dec=json.JSONDecoder();parts=[]
while raw:
 x,end=dec.raw_decode(raw);parts.append(x);raw=raw[end:].lstrip()
cid,name,image,labels,state=parts
extra=subprocess.run(['docker','inspect','--format','{{json .Mounts}} {{json .Args}}',cid],check=True,capture_output=True,text=True,timeout=5).stdout.strip(); mounts,end=dec.raw_decode(extra);argv=json.loads(extra[end:].strip())
active_path=str(ROOT/'apps/unity/DevGame/Builds/S1/linux-arm64')
assert len(mounts)==1 and mounts[0]['Source']==active_path and mounts[0]['Destination']=='/game' and mounts[0]['RW'] is False
assert argv==['-batchmode','-nographics','-logFile','-','--s1-server','-job-worker-count','2']
for flag in ('DEVGAME_S3_QA_WEAPON_FAULT','DEVGAME_S3_QA_PHYSICS_DIAGNOSTIC','DEVGAME_S3_QA_SHAPE_QUERY'):
 query=subprocess.run(['docker','exec',cid,'/usr/bin/printenv',flag],capture_output=True,text=True,timeout=5)
 assert query.returncode in (0,1) and query.stdout.strip() in ('','0')

for key,expected in [('DEVGAME_SYNTHETIC_TEST','1'),('DEVGAME_S3_QA_SURVIVAL_TRACE_OPERATION',plan['operation']),('DEVGAME_S3_QA_SURVIVAL_TRACE_ACTOR',plan['actor_id'])]:
 query=subprocess.run(['docker','exec',cid,'/usr/bin/printenv',key],capture_output=True,text=True,timeout=5);assert query.returncode==0 and query.stdout.strip()==expected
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
assert r['server_id']==v['server'] and r['profile']=='s3.0.0-dev' and r['protocol_revision']==204 and r.get('qa_survival_trace')==trace_runtime and not any(k.startswith('qa_') and k!='qa_survival_trace' and val for k,val in r.items())
sp=ROOT/'work/s3-t3-integration/candidate-58-view-survival-throttle/source-pins.json';bp=ROOT/'work/s3-t3-integration/candidate-58-view-survival-throttle/FROZEN_BUILD_HASHES.json'
assert sha(sp)=='53f7fc1c6bb517a5bc92ee0a3cc4943eb3505f3de0919b0b3d8d1dd2db6773bd'
assert sha(bp)=='b25822537cbbb4c2a12ee6e9c0c8acc6b1b623813e30b1b16c4841bccef7f59c'
sources=json.loads(sp.read_text());assert len(sources)==587 and all(sha(ROOT/k)==h for k,h in sources.items())
server=json.loads(bp.read_text())['builds']['LinuxARM64r43'];active=ROOT/'apps/unity/DevGame/Builds/S1/linux-arm64'
assert not any(p.is_symlink() for p in active.rglob('*'))
files={str(p.relative_to(active)):sha(p) for p in sorted(active.rglob('*')) if p.is_file()}
assert len(files)==958 and files==server['files']
sample=met.WorldLogMetrics(Path(r['world_log']),v).sample(time.monotonic());assert sample['authoritative_online']==0
d={'status':'ACTUAL_LINUX33_WORKERS2_ROOT_PREFLIGHT','runtime_path':str(rp),'runtime_sha256':sha(rp),'world_pid':r['world_pid'],'common_pid':r['common_pid'],
 'world_log':r['world_log'],'live_container_id':cid,'started_at':state['StartedAt'],'run_id':r['run_id'],'server_id':r['server_id'],
 'selected_by':'exact live container label+name+owner+image+run, not latest filename','canonical_server_build_key':'LinuxARM64r43','actual_world_mount_matches_canonical_server':True,'default_fault_trace_off':False,'explicit_one_operation_observation_not_default_runtime':True,'qa_survival_trace_plan_sha256':a.trace_plan_sha256,'qa_survival_trace_operation':plan['operation'],'qa_survival_trace_actor':plan['actor_id'],'fault_flags_off':True,'actual_readonly_canonical_mount_verified':True,'actual_binary_arguments_verified':True,'actual_explicit_environment_flags_verified':True,'source587_exact':True,'server958_exact':True,
 'source_manifest_sha256':sha(sp),'server_game_assembly_sha256':server['game_assembly_sha256'],'build_manifest_sha256':sha(bp),'authoritative_online_before_native':0,'reader_source_sha256':sha(Path(__file__)),'server_job_worker_count':2,'actual_server_argv':argv,'expected_client_job_worker_count':1,'actual_client_worker_argv_verified':False}
dest=OUT/(a.name+'.json')
with dest.open('x') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'proof':str(dest),'sha256':sha(dest),**{k:d[k] for k in ['runtime_path','runtime_sha256','world_pid','common_pid','live_container_id']}}))
