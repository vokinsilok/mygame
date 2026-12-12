"""Bounded read-only idle-body observation after normal native return/SDK cleanup."""
from pathlib import Path
import hashlib,importlib.util,json,os,time
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;pre=R/'work/s3-t3-load/candidate58-load-adapters-staged/generated58-r1/before-return19-posttight58.json';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();assert sha(pre)=='a74fb5b5fe8fb5b78c0d6adb1f2daa4c22d32514d5c7850553bfa5e9ac72e95d';v=json.loads(pre.read_text());source=R/'tools/s3/load-metrics.py';assert sha(source)=='9b87d287ecdd4fd73832d35f78a46c167fc89481f18332d7bc4f6e8f2bb48ab7';spec=importlib.util.spec_from_file_location('root_body_idle_observation',source);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);reader=m.WorldLogMetrics(v['world_log'],{'run_id':v['run_id'],'server':v['server_id']},require_paired=True,max_tick_age_ms=500);began=time.monotonic();wall=time.time();rows=[];zero=0
while True:
 elapsed=time.monotonic()-began;delta=time.time()-wall;assert elapsed<190 and delta<190 and abs(elapsed-delta)<=5,'BODY0_WAIT_DEADLINE_OR_CLOCK_GAP';s=reader.sample(time.monotonic());assert s['authoritative_online']==0;body=s['simulated_bodies'];assert type(body) is int and body>=0;rows.append({'elapsed_seconds':elapsed,'wall_elapsed_seconds':delta,'body_count':body,'world_elapsed_seconds':s['elapsed_seconds'],'fresh_publication':s['network_rate_sample_fresh']});zero=zero+1 if body==0 and s['network_rate_sample_fresh'] else 0
 if zero>=2:break
 time.sleep(5)
p=D/'actual-body0-before-postreturn-RO.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump({'status':'TWO_FRESH_AUTHORITATIVE_BODY0_ONLINE0_PUBLICATIONS_AFTER_NORMAL_RETURN','runtime_path':v['runtime_path'],'runtime_sha256':v['runtime_sha256'],'reader_source_sha256':sha(source),'source':{'path':str(Path(__file__)),'sha256':sha(Path(__file__))},'samples':rows,'max_wait190s_BOTHclock5':True,'no_SQL_services_or_state_writes':True},f,indent=2);f.write('\n')
print(json.dumps({'body0_proof_sha256':sha(p),'elapsed_seconds':time.monotonic()-began,'samples':len(rows)}))
