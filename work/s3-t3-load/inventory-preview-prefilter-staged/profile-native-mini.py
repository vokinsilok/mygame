"""Сводка raw elapsed агрегатов: окно mini и первая публикация после cleanup, не CPU/capacity."""
from pathlib import Path
import argparse,hashlib,json,math,os

ROOT=Path('/Users/vokinsilok/DevGame');PRIVATE=ROOT/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
p=argparse.ArgumentParser();p.add_argument('--summary',type=Path,required=True);p.add_argument('--preflight',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
assert a.summary.is_absolute() and a.summary.parent.parent==PRIVATE and a.summary.name=='summary.json'
assert a.output.is_absolute() and a.output.parent==PRIVATE and not a.output.exists()
for path in (a.summary,a.preflight,a.output):assert not any(x.is_symlink() for x in (path,*path.parents))
s=json.loads(a.summary.read_text());pre=json.loads(a.preflight.read_text());log=Path(pre['world_log']);assert log.stat().st_size<32*1024*1024
assert s['purpose']=='TRANSPORT_IDLE_VIEW_MINI_NOT_CAPACITY'
samples=[json.loads(x.read_text()) for x in sorted(a.summary.parent.glob('sample-*.json'))];assert samples
start=samples[0]['unix_seconds']-samples[0]['elapsed'];end=start+s['elapsed_seconds']
raw=log.read_text();all_rows=[json.loads(x.split('S2_WORLD_METRICS ',1)[1]) for x in raw.splitlines() if 'S2_WORLD_METRICS ' in x]
post=next(x for x in all_rows if x['unix_seconds']>=end);assert post['connected_sessions']==0
rows=[x for x in all_rows if start<=x['unix_seconds']<=post['unix_seconds']];assert rows
assert all(x['run_id']==pre['run_id'] and x['server_id']==pre['server_id'] and x['s3']['valid'] is True and len(x['s3']['parts'])==23 for x in rows)
names=[x['name'] for x in rows[0]['s3']['parts']];assert len(set(names))==23
parts={};by_online={}
def add(target,name,part,row):
    assert type(part['count']) is int and part['count']>=0 and all(math.isfinite(part[k]) and part[k]>=0 for k in ['elapsed_ms_total','elapsed_ms_max'])
    entry=target.setdefault(name,{'count':0,'elapsed_ms_total':0.,'elapsed_ms_max':0.,'max_at_unix':None,'max_at_online':None})
    entry['count']+=part['count'];entry['elapsed_ms_total']+=part['elapsed_ms_total']
    if part['elapsed_ms_max']>entry['elapsed_ms_max']:
        entry.update(elapsed_ms_max=part['elapsed_ms_max'],max_at_unix=row['unix_seconds'],max_at_online=row['connected_sessions'])
for row in rows:
    assert [x['name'] for x in row['s3']['parts']]==names
    bucket=by_online.setdefault(str(row['connected_sessions']),{})
    for part in row['s3']['parts']:add(parts,part['name'],part,row);add(bucket,part['name'],part,row)
for target in [parts,*by_online.values()]:
    for part in target.values():part['elapsed_ms_mean']=part['elapsed_ms_total']/part['count'] if part['count'] else None
report={'purpose':'ROOT44_RAW_ELAPSED_DIAGNOSTIC_PROFILE_NOT_CAPACITY','mini_summary':ref(a.summary),'preflight':ref(a.preflight),'analyser':ref(Path(__file__).resolve()),'raw_stopped_world_log':ref(log),'raw_metrics_rows':len(rows),'window_start_unix':start,'window_end_unix':end,'all_s3_valid_and23_rows':True,'parts':parts,'by_online_publication_window':by_online,'queue_max':max(x['s3']['queue_max'] for x in rows),'queue_rejections':sum(x['s3']['queue_rejected'] for x in rows),'max_rolling_frame_p99_ms':max(x['frame_interval_ms_p99'] for x in rows),'serialized_json_utf8_bytes':sum(x['s3']['serialized_json_utf8_bytes'] for x in rows),'serialized_json_chars':sum(x['s3']['serialized_json_chars'] for x in rows),'full_log_send_queue_full':raw.count('send queue full (need to increase'),'full_log_pipeline_minus5':raw.count('error code: -5'),'latest_udp_sample':{k:samples[-1][k] for k in ['elapsed','stage','connected_owner_count','network']},'first_post_cleanup_publication_unix':post['unix_seconds'],'first_post_cleanup_publication_online':0,'selection':'all rows from mini wall-monotonic anchor through first publication after cleanup; includes online0 to flush counters','limitations':['Elapsed shared Mac/Docker/headless, not OS CPU; nested spans overlap','Completed spans belong to completion window; async spans include scheduling','Empty lane_owner does not prove semaphore free; waiter can be reserved before continuation','JSON counters are not wire packet bytes','by_online is publication occupancy, not stable per-client attribution','44 completes extra30idle+2viewwaves unlike failed43; totals not identical workload comparison','First postcleanup may include idle/calendar work outside native window','No50/600/resource1320/8h/GPU PASS']}
fd=os.open(a.output,os.O_CREAT|os.O_EXCL|os.O_WRONLY|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(report,f,ensure_ascii=False,allow_nan=False,indent=2);f.write('\n')
print(json.dumps({'output':str(a.output),'sha256':sha(a.output),'rows':len(rows),'queue_max':report['queue_max'],'queue_rejections':report['queue_rejections'],'frame_p99_rolling_max_ms':report['max_rolling_frame_p99_ms'],'Inventory':parts['Inventory'],'Projection':parts['Projection'],'RequestWait':parts['RequestWait']}))
