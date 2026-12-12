"""Readonly bounded phase37 elapsed profile; noCPU/capacity verdict, include first postcleanup publication."""
from pathlib import Path
import argparse,hashlib,json,math,os
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
def sha(p):
 with p.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
ref=lambda p:{'path':str(p),'sha256':sha(p)}
names='RequestWait RequestHold Lookup Resolve LockWork Apply Commit CalendarWait CalendarHold CalendarMaintain PlayedCheckpoint EventsWait EventsHold Projection Spawns Inventory Availability SendSerialize SendDispatch Navigation PoseSave Survival StepS3 ProjectionRequestView ProjectionRequestReply ProjectionAdmission ProjectionCalendar ProjectionOther LaneHandoff ProjectionSetup ProjectionSociety ProjectionStorage ProjectionTrade ProjectionProgress ProjectionAdministration ProjectionDataEditors ProjectionFinalBudget'.split();assert len(names)==37
def pinned_json(r):
 assert set(r)=={'path','sha256'} and isinstance(r['path'],str) and isinstance(r['sha256'],str) and len(r['sha256'])==64
 path=Path(r['path']);assert path.is_absolute() and path.is_relative_to(P.parent) and not any(x.is_symlink() for x in (path,*path.parents)) and path.stat().st_size<2*1024*1024 and sha(path)==r['sha256']
 return json.loads(path.read_text())
def assert_phase_anchor(own,config,material,runtime,pre,pre_ref):
 assert own['source']==config['phase_source'],'PHASE_SOURCE_MISMATCH'
 assert material['live_outer_preflight']==pre_ref,'MATERIAL_PREFLIGHT_MISMATCH'
 assert material['runtime']=={'path':pre['runtime_path'],'sha256':pre['runtime_sha256']},'MATERIAL_RUNTIME_MISMATCH'
 assert runtime['world_log']==material['world_log']==pre['world_log'],'RUNTIME_LOG_MISMATCH'
 assert runtime['run_id']==pre['run_id'] and runtime['server_id']==pre['server_id'],'RUNTIME_NAMESPACE_MISMATCH'
p=argparse.ArgumentParser();p.add_argument('--phase-summary',type=Path,required=True);p.add_argument('--preflight',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args()
assert a.phase_summary.is_absolute() and a.phase_summary.parent.parent==P and a.phase_summary.name=='summary.json' and a.phase_summary.parent.name.startswith('atomic-awake-')
assert a.output.is_absolute() and a.output.parent==P and not a.output.exists()
for path in (a.phase_summary,a.preflight,a.output):assert not any(x.is_symlink() for x in (path,*path.parents))
s=json.loads(a.phase_summary.read_text());own=json.loads((a.phase_summary.parent/'phase-owned.json').read_text());pre=json.loads(a.preflight.read_text())
config=pinned_json(own['config']);material=pinned_json(config['material_binding']);runtime=pinned_json(material['runtime'])
assert_phase_anchor(own,config,material,runtime,pre,ref(a.preflight))
log=Path(pre['world_log']);assert log.parent==P.parent/'logs' and 0<log.stat().st_size<512*1024*1024
assert pre['source_manifest_sha256']=='1bc7e0f8ad48aa9c90cd40c2b8133b88b563f4a0492f1f69885fa378fad36ced' and pre['canonical_server_build_key']=='LinuxARM64r39'
start=own['started_unix_seconds'];end=start+s['elapsed_wall_seconds'];allrows=[];prefix=[];prefix_bytes=0;found_first_post=False
# Поздний idle tail не входит в фазу; читается только bounded32MiB prefix до ПЕРВОЙ post-публикации.
with log.open('rb') as stream:
 while True:
  wire=stream.readline(min(131073,32*1024*1024-prefix_bytes+1))
  if not wire:break
  prefix_bytes+=len(wire);assert len(wire)<=131072 and prefix_bytes<=32*1024*1024,'BOUNDED_PHASE_PREFIX'
  line=wire.decode('utf-8');prefix.append(line)
  if 'S2_WORLD_METRICS ' not in line:continue
  row=json.loads(line.split('S2_WORLD_METRICS ',1)[1]);allrows.append(row)
  if row['unix_seconds']>=end:found_first_post=True;break
assert found_first_post,'FIRST_POST_PUBLICATION_REQUIRED'
raw=''.join(prefix)
post=next(x for x in allrows if x['unix_seconds']>=end);assert post['connected_sessions']==0
rows=[x for x in allrows if start<=x['unix_seconds']<=post['unix_seconds']];assert rows
parts={};by_online={}
def add(target,part,row):
 assert type(part['count']) is int and part['count']>=0 and all(type(part[k]) in (int,float) and math.isfinite(part[k]) and part[k]>=0 for k in ('elapsed_ms_total','elapsed_ms_max'))
 e=target.setdefault(part['name'],{'count':0,'elapsed_ms_total':0.,'elapsed_ms_max':0.,'max_at_unix':None,'max_at_online':None});e['count']+=part['count'];e['elapsed_ms_total']+=part['elapsed_ms_total']
 if part['elapsed_ms_max']>e['elapsed_ms_max']:e.update(elapsed_ms_max=part['elapsed_ms_max'],max_at_unix=row['unix_seconds'],max_at_online=row['connected_sessions'])
for row in rows:
 assert row['run_id']==pre['run_id'] and row['server_id']==pre['server_id'] and row['s3']['valid'] is True and [v['name'] for v in row['s3']['parts']]==names
 t=row['s3'];assert all(type(t[k]) is int and t[k]>=0 for k in ('waiters_current','synchronous_waits','asynchronous_waits','handoff_frame_gaps_total','handoff_frame_gap_max')) and type(t['handoff_pending']) is bool
 bucket=by_online.setdefault(str(row['connected_sessions']),{})
 for part in t['parts']:add(parts,part,row);add(bucket,part,row)
for target in (parts,*by_online.values()):
 for e in target.values():e['elapsed_ms_mean']=e['elapsed_ms_total']/e['count'] if e['count'] else None
report={'purpose':'ROOT54_PHASE37_CALLER_HANDOFF_RAW_ELAPSED_DIAGNOSTIC_NOT_CPU_OR_CAPACITY','phase_summary':ref(a.phase_summary),'phase_owned':ref(a.phase_summary.parent/'phase-owned.json'),'preflight':ref(a.preflight),'phase_config':own['config'],'phase_material':config['material_binding'],'phase_runtime':material['runtime'],'phase_material_runtime_preflight_log_exact':True,'analyser':ref(Path(__file__).resolve()),'raw_stopped_world_log':ref(log),'raw_metrics_rows':len(rows),'window_start_unix':start,'window_end_unix':end,'all_s3_valid_and37_exact_rows':True,'parts':parts,'by_online_publication_window':by_online,'queue_max':max(x['s3']['queue_max'] for x in rows),'queue_rejections':sum(x['s3']['queue_rejected'] for x in rows),'max_rolling_frame_p99_ms':max(x['frame_interval_ms_p99'] for x in rows),'synchronous_completed_at_enqueue':sum(x['s3']['synchronous_waits'] for x in rows),'not_synchronously_completed_at_enqueue':sum(x['s3']['asynchronous_waits'] for x in rows),'waiters_observed_max':max(x['s3']['waiters_current'] for x in rows),'handoff_frame_gaps_total':sum(x['s3']['handoff_frame_gaps_total'] for x in rows),'handoff_frame_gap_max':max(x['s3']['handoff_frame_gap_max'] for x in rows),'bounded_prefix_send_queue_full':raw.count('send queue full (need to increase'),'bounded_prefix_pipeline_minus5':raw.count('error code: -5'),'first_post_cleanup_publication_unix':post['unix_seconds'],'first_post_cleanup_publication_online':0,'limitations':['Elapsed includes scheduling; nested caller/whole/section spans overlap, not OSCPU','LaneHandoff begins immediately BEFORE Release, only when observed tasks waiting; not idle or semaphore-free proof','Sync counts IsCompletedSuccessfully at enqueue, not eventual outcome; interval counts differ from completions','Cancellation waiter cleanup unchanged; select publication before server shutdown, not postcancel pressure','8 section rows success-path only; early errors omit incomplete section and small envelope/auctionTerms gaps remain','by_online is publication occupancy, not stable per-client/caller attribution','Whole phase includes setup/cleanup/resource-tail idle/calendar time; not just measured active600 window','No independent50/600/resource1320/8h/GPU/T3PASS verdict']}
fd=os.open(a.output,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump(report,f,ensure_ascii=False,allow_nan=False,indent=2);f.write('\n')
print(json.dumps({'output':str(a.output),'sha256':sha(a.output),'rows':len(rows),'queue_max':report['queue_max'],'rejected':report['queue_rejections'],'handoff':parts['LaneHandoff'],'callers':{k:parts[k] for k in names[23:28]},'section_totals':{k:parts[k]['elapsed_ms_total'] for k in names[29:]}}))
