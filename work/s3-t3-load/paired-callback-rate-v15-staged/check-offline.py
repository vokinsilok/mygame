"""Offline: actual diagnostic publications + adversarial clock/schema cases; no services or SQL."""
from pathlib import Path
import ast,copy,hashlib,json,math,os,re,stat,tempfile,types
D=Path(__file__).resolve().parent;R=D.parents[2]
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
manifest=json.loads((D/'manifest-source-only.json').read_text())
old=Path(manifest['sampler_old']['path']);new=Path(manifest['sampler_new']['path'])
assert sha(old)==manifest['sampler_old']['sha256'] and sha(new)==manifest['sampler_new']['sha256']
s=new.read_text()
for before,after in reversed(manifest['sampler_replacements']):
 assert s.count(after)==1; s=s.replace(after,before)
assert s==old.read_text()
auditpath=R/'work/s3-t3-load/diag55-paired-clock-audit/paired50-adjacent-diagnostic-r1.json'
assert sha(auditpath)=='dd1cb32a6f060fdcf4448357338cd8ac658682fdcb7fa386879573096e3e7d5a'
audit=json.loads(auditpath.read_text());log=Path(audit['worldlog_path']);assert sha(log)==audit['worldlog_sha256']
wire=[]
for line in log.read_bytes().splitlines():
 if b'S2_WORLD_METRICS ' in line:wire.append(json.loads(line.split(b'S2_WORLD_METRICS ',1)[1]))
pairs=[]
for a,b in zip(wire,wire[1:]):
 if a['connected_sessions']==b['connected_sessions']==50:
  dt=b['elapsed_seconds']-a['elapsed_seconds'];hz=(b['network_ticks']-a['network_ticks'])/dt
  if any(abs(hz-v)<1e-8 for v in [26.8948759186255,26.6135479671137]):pairs.append((a,b))
# Find by bounds as a robustness guard against rounding of the printed audit rate.
if len(pairs)!=2:
 pairs=[]
 for a,b in zip(wire,wire[1:]):
  if a['connected_sessions']==b['connected_sessions']==50:
   dt=b['elapsed_seconds']-a['elapsed_seconds'];hz=(b['network_ticks']-a['network_ticks'])/dt
   if 26.60<hz<26.90:pairs.append((a,b))
assert len(pairs)==2
clock=types.SimpleNamespace(wall=0.0,mono=1000.0)
faketime=types.SimpleNamespace(time=lambda:clock.wall,monotonic=lambda:clock.mono)
def load(path):
 tree=ast.parse(path.read_text());nodes=[n for n in tree.body if isinstance(n,(ast.FunctionDef,ast.ClassDef)) and n.name in {'finite','WorldLogMetrics'}];assert len(nodes)==2
 ns={'Path':Path,'os':os,'stat':stat,'time':faketime,'re':re,'json':json,'math':math};exec(compile(ast.Module(body=nodes,type_ignores=[]),str(path),'exec'),ns);return ns['WorldLogMetrics']
Old,New=load(old),load(new);results=[]
with tempfile.TemporaryDirectory(prefix='offline-private-',dir=D) as tmp:
 tmp=Path(tmp);counter=0
 def exercise(rows,cls=New,opts=None,repeat=False):
  global counter
  counter+=1;p=tmp/(str(counter)+'.log');p.touch(mode=0o600);p.write_bytes(b'S1_SERVER_READY s3.0.0-dev\n');values={'run_id':rows[0]['run_id'],'server':rows[0]['server_id']};m=cls(p,values,**(opts or (dict(require_paired=True,max_tick_age_ms=500) if cls is New else {})));out=[]
  for row in rows:
   clock.wall=row['unix_seconds'];clock.mono+=1
   with p.open('ab') as f:f.write(b'S2_WORLD_METRICS '+json.dumps(row,allow_nan=True,separators=(',',':')).encode()+b'\n')
   out.append(m.sample(clock.mono))
  if repeat:clock.mono+=.01;out.append(m.sample(clock.mono))
  return out
 def record(name,callback):
  detail=callback();results.append({'case':name,'passed':True,'observation':detail})
 def rejected(name,rows,code,opts=None):
  try:exercise(rows,opts=opts)
  except ValueError as e:assert str(e)==code,(name,str(e),code);results.append({'case':name,'passed':True,'rejected':code});return
  raise AssertionError(name+' accepted invalid data')
 for i,(a,b) in enumerate(pairs):
  oo=exercise([a,b],cls=Old)[-1];nn=exercise([a,b])[-1];expected=(b['network_ticks']-a['network_ticks'])/(b['network_tick_last_realtime_seconds']-a['network_tick_last_realtime_seconds'])
  assert oo['network_hz']<27<nn['network_hz'] and nn['network_hz']==expected and nn['network_hz_legacy_late']==oo['network_hz']
  assert nn['network_hz_clock']=='observed_tick_callback_realtime' and nn['network_tick_gap_max_ms']==b['network_tick_gap_max_ms'] and nn['network_tick_batch_max']==b['network_tick_batch_max'] and nn['network_tick_age_ms']==b['network_tick_age_ms']
  results.append({'case':'actual55_adjacent_pair_'+str(i),'passed':True,'old_late_rate':oo['network_hz'],'new_paired_REAL_rate':nn['network_hz'],'real_gap_ms_retained':nn['network_tick_gap_max_ms'],'real_batch_retained':nn['network_tick_batch_max']})
 a,b=copy.deepcopy(pairs[0]);fields=New._paired_fields
 legacy=[{k:v for k,v in x.items() if k not in fields} for x in [a,b]]
 rejected('current_missing_all_paired',legacy,'WORLD_TICK_TIMING_REQUIRED')
 partial=copy.deepcopy(a);partial.pop(fields[0]);rejected('partial_schema',[partial],'WORLD_TICK_TIMING_INCOMPLETE')
 def legacy_case():
  oo=exercise(legacy,cls=Old)[-1];nn=exercise(legacy,opts={'require_paired':False})[-1];assert oo['network_hz']==nn['network_hz'] and nn['network_hz_clock']=='legacy_publication_realtime';return {'old_and_new_rate':nn['network_hz'],'explicit_legacy':True}
 record('legacy_compatibility_labeled',legacy_case)
 rejected('legacy_to_paired_schema_swap',[legacy[0],b],'WORLD_TICK_TIMING_SCHEMA_CHANGED',opts={'require_paired':False})
 repeated=exercise([a,b],repeat=True);assert repeated[-1]['network_hz']==0 and repeated[-1]['network_rate_sample_fresh'] is False and repeated[-1]['network_hz_observed_callback']==repeated[-2]['network_hz_observed_callback'];results.append({'case':'no_new_publication_zero_not_cached_rate','passed':True})
 x=copy.deepcopy(a);x['elapsed_seconds']+=.05;x['unix_seconds']+=.05;x['updates']+=2;x['frame_unscaled_seconds']+=.05;x['network_tick_age_ms']=(x['elapsed_seconds']-x['network_tick_last_realtime_seconds'])*1000
 out=exercise([a,x])[-1];assert out['network_hz']==out['network_hz_observed_callback']==0 and out['network_tick_progress_observed'] is False;results.append({'case':'new_publication_no_tick_progress_zero','passed':True})
 out=exercise([a,a])[-1];assert out['network_hz']==0;results.append({'case':'duplicate_complete_row_zero','passed':True})
 x=copy.deepcopy(b);x['network_tick_last_realtime_seconds']=x['elapsed_seconds']-.501;x['network_tick_age_ms']=501.;out=exercise([a,x])[-1];assert out['network_hz']==0 and out['network_hz_observed_callback']>0 and out['network_tick_timing_age_valid'] is False;results.append({'case':'fresh_publication_stale_callback501ms_zero','passed':True,'observed_rate_retained':out['network_hz_observed_callback']})
 x=copy.deepcopy(b);x['network_tick_age_ms']+=1;rejected('age_lie',[a,x],'WORLD_TICK_TIMING_AGE_MISMATCH')
 x=copy.deepcopy(b);x['network_tick_last_realtime_seconds']=x['elapsed_seconds']+.001;rejected('future_REAL',[a,x],'WORLD_TICK_TIMING_FUTURE')
 x=copy.deepcopy(b);x['network_tick_last_unscaled_seconds']=x['frame_unscaled_seconds']+.001;rejected('future_unscaled',[a,x],'WORLD_TICK_TIMING_FUTURE')
 x=copy.deepcopy(b);x['network_tick_last_realtime_seconds']=a['network_tick_last_realtime_seconds']-.001;x['network_tick_age_ms']=(x['elapsed_seconds']-x['network_tick_last_realtime_seconds'])*1000;rejected('REAL_regression',[a,x],'WORLD_TICK_TIMING_REGRESSION')
 x=copy.deepcopy(b);x['frame_unscaled_seconds']=a['frame_unscaled_seconds']-.001;x['network_tick_last_unscaled_seconds']=x['frame_unscaled_seconds'];rejected('frame_unscaled_regression',[a,x],'WORLD_TICK_TIMING_REGRESSION')
 x=copy.deepcopy(b);x['network_tick_last_unscaled_seconds']=a['network_tick_last_unscaled_seconds']-.001;rejected('last_unscaled_regression',[a,x],'WORLD_TICK_TIMING_REGRESSION')
 x=copy.deepcopy(b);x['network_tick_last_realtime_seconds']=a['network_tick_last_realtime_seconds'];x['network_tick_age_ms']=(x['elapsed_seconds']-x['network_tick_last_realtime_seconds'])*1000;rejected('count_progress_zero_REAL_delta',[a,x],'WORLD_TICK_TIMING_COUNTER_MISMATCH')
 x=copy.deepcopy(b);x['network_ticks']=a['network_ticks'];rejected('no_counter_but_callback_changes',[a,x],'WORLD_TICK_TIMING_COUNTER_MISMATCH')
 for field in fields:
  for label,value in [('bool',True),('nan',float('nan')),('inf',float('inf')),('negative',-1)]:
   x=copy.deepcopy(a);x[field]=value;rejected(field+'_'+label,[x],'WORLD_TICK_TIMING_INVALID')
 x=copy.deepcopy(a);x['network_tick_batch_max']=1.5;rejected('batch_fractional',[x],'WORLD_TICK_TIMING_BATCH_INVALID')
 z=copy.deepcopy(a);z['network_ticks']=0
 for field in fields:z[field]=0
 first=exercise([z])[0];assert first['network_hz']==0 and first['network_tick_timing_age_valid'] is False
 results.append({'case':'initial_zero_no_callback_not_performance_sample','passed':True})
 x=copy.deepcopy(z);x['network_tick_last_local_seconds']=1;rejected('zero_counter_nonzero_tickmarks',[x],'WORLD_TICK_TIMING_COUNTER_MISMATCH')
 x=copy.deepcopy(b);x['network_ticks']=a['network_ticks']-1;rejected('old_counter_regression_guard',[a,x],'WORLD_COUNTER_REGRESSION')
 x=copy.deepcopy(b);x['protocol']=203;rejected('old_identity_guard',[a,x],'WORLD_METRIC_IDENTITY_MISMATCH')
 for opts in [dict(require_paired=True),dict(require_paired=1,max_tick_age_ms=500),dict(require_paired=True,max_tick_age_ms=True),dict(require_paired=True,max_tick_age_ms=0),dict(require_paired=True,max_tick_age_ms=float('nan'))]:rejected('invalid_policy_'+str(len(results)),[a],'WORLD_TICK_TIMING_POLICY_INVALID',opts)
# Driver must change only its sampler opt-in, leaving all traffic/cleanup/caps byte-for-byte.
driver=D/'load-clients-paired-callback-v15.py';base=R/'work/s3-t3-load/terminal-control-v14-staged/load-clients-terminal-drain-v14.py';ds=driver.read_text();after='return metrics.WorldLogMetrics(path, values, require_paired=True, max_tick_age_ms=args.max_frame_ms)';before='return metrics.WorldLogMetrics(path, values)';assert ds.count(after)==1 and ds.replace(after,before)==base.read_text();ast.parse(ds)
proof={'purpose':'ACTUAL_SOURCE_OFFLINE_PAIRED_CALLBACK_RATE_V15','status':'OFFLINE_CASES_PASS_NOT_RUNTIME_CAPACITY_OR_T3_PASS','sampler_sha256':sha(new),'old_sampler_sha256':sha(old),'actual_source_AST_class_and_finite_unmodified':True,'sampler_full_inverse_exact':True,'driver_sha256':sha(driver),'driver_full_inverse_to_R5_one_line_exact':True,'worldlog_sha256':sha(log),'actual55_two_adjacent_pairs':True,'tests':results,'cases':len(results),'no_services_SQL_or_native_clients':True,'capacity600_1320_8h_or_T3_pass':False}
p=D/'offline-cases-r1.json';fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
with os.fdopen(fd,'w') as f:json.dump(proof,f,ensure_ascii=False,indent=2,allow_nan=False);f.write('\n')
print(json.dumps({'status':proof['status'],'cases':len(results),'result_sha256':sha(p),'source_sha256':sha(Path(__file__))}))
