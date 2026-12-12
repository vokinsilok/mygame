"""One existing actor5, immediate view→Hands using the accepted R5 command scheduler; no Use or capacity claim."""
from pathlib import Path
import argparse,ast,asyncio,fcntl,hashlib,importlib.util,json,math,os,re,time,types,uuid
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';C=R/'work/s3-t3-integration/candidate-58-view-survival-throttle'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(p,h=None):
 if h:assert sha(p)==h,('PIN',p.name)
 assert p.is_absolute() and not any(x.is_symlink() for x in (p,*p.parents))
 return json.loads(p.read_text())
def ref(p):return {'path':str(p),'sha256':sha(p)}
def save(p,d):
 raw=(json.dumps(d,ensure_ascii=False,indent=2,allow_nan=False)+'\n').encode();assert len(raw)<2*1024*1024
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(raw)
def module(name,p):
 spec=importlib.util.spec_from_file_location(name,p);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
p=argparse.ArgumentParser();p.add_argument('--execute-owned-one-hands-trace',action='store_true',required=True)
for k in ['plan','plan-sha256','preflight','preflight-sha256']:p.add_argument('--'+k,required=True)
a=p.parse_args();planpath=Path(a.plan);prepath=Path(a.preflight);plan=read(planpath,a.plan_sha256);pre=read(prepath,a.preflight_sha256);assert planpath.parent==P and plan['actor_ordinal']==5 and plan['purpose']=='devgame-s3-qa-v1' and plan['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and plan['server_id']=='8c602664-a183-4e3e-8b49-37dc65132e67';assert str(uuid.UUID(plan['operation']))==plan['operation']
assert pre['authoritative_online_before_native']==0 and pre['source587_exact'] is True and pre['server958_exact'] is True and pre['qa_survival_trace_plan_sha256']==a.plan_sha256 and pre['qa_survival_trace_operation']==plan['operation'] and pre['qa_survival_trace_actor']==plan['actor_id'];runtime=read(Path(pre['runtime_path']),pre['runtime_sha256']);assert runtime['qa_survival_trace']['sha256']==a.plan_sha256 and runtime['qa_survival_trace']['operation']==plan['operation']
pins=read(C/'source-pins.json','53f7fc1c6bb517a5bc92ee0a3cc4943eb3505f3de0919b0b3d8d1dd2db6773bd');assert len(pins)==587 and all(sha(R/k)==h for k,h in pins.items());f=read(C/'FROZEN_BUILD_HASHES.json');mac=f['builds']['Mac58'];base=Path(mac['path']);assert len(mac['files'])==311 and {str(q.relative_to(base)):sha(q) for q in base.rglob('*') if q.is_file()}==mac['files'];assert pre['source_manifest_sha256']==sha(C/'source-pins.json') and pre['build_manifest_sha256']==sha(C/'FROZEN_BUILD_HASHES.json')
lockfile=open(P.parent/'.load.lock','a');fcntl.flock(lockfile,fcntl.LOCK_EX|fcntl.LOCK_NB)
case=D/('case-'+uuid.uuid4().hex);case.mkdir(mode=0o700);save(P/('survival-trace-'+plan['operation']+'.once.json'),{'plan':ref(planpath),'preflight':ref(prepath),'case':str(case),'one_actor5_no_Use_no_capacitycredit':True})
driver=R/'work/s3-t3-load/paired-callback-rate-v15-staged/load-clients-paired-callback-v15.py';assert sha(driver)=='0dbd3b22d83ccbd2b038d7b08597cbf37bba3bbae67a6d91899228d25a5fb7b8';d=module('root_one_hands_r5_driver',driver)
# Only permit the already validated explicit operation for this item-action, as request already permits. All deadlines, scheduling and R5 drain/cleanup stay exact.
source=driver.read_text();tree=ast.parse(source);node=next(x for x in tree.body if isinstance(x,ast.ClassDef) and x.name=='Actor');original='\n'.join(source.splitlines()[node.lineno-1:node.end_lineno])+'\n';before="if kind == 'request' and 'operation' in payload:";after="if kind in {'request', 'item-action'} and 'operation' in payload:";assert original.count(before)==1;target=original.replace(before,after);poll_before="            await asyncio.sleep(.1)\n        raise ValueError('NATIVE_COMMAND_DEADLINE')";poll_after="            await asyncio.sleep(.01 if kind == 'request' and payload.get('action') == 'view' else .1)\n        raise ValueError('NATIVE_COMMAND_DEADLINE')";assert target.count(poll_before)==1;target=target.replace(poll_before,poll_after);assert target.replace(poll_after,poll_before).replace(after,before)==original;scope=dict(d.__dict__);exec(compile(target,str(driver)+'#explicit-trace-operation-only','exec'),scope);Actor=scope['Actor'];save(case/'actor-source-proof.json',{'driver':ref(driver),'actual_class_source_sha256':hashlib.sha256(original.encode()).hexdigest(),'trace_class_source_sha256':hashlib.sha256(target.encode()).hexdigest(),'explicit_operation_replacement':[before,after],'view_terminal_observation_only_replacement':[poll_before,poll_after],'full_inverse_exact':True,'original_all_native_5s_retries_25TTL_and_nonview_host_poll_unchanged':True,'same_command_deadline25_host_wait_status_interval_and_R5':True})
values=d.native.isolated.load('t3-load-meshy-r1');population=read(P/'population.json','5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f');row=next(x for x in population['accounts'] if x['ordinal']==5);assert row['account_id']==plan['actor_id'];credential=d.native.read_private(P/'client-05.json',2048);args=types.SimpleNamespace(run='t3-load-meshy-r1',client=base/mac['executable'],headless=True,probe_metrics_only=True,probe_command_limit=4096,probe_status_interval=5,status_interval=5,rest_profile=False,min_input_hz=5,cluster=30,cluster_x=0.,cluster_z=0.,trader_x=0.,trader_z=6.)
actor=Actor(args,values,row,credential,case,uuid.uuid4(),d.RestQueue(50),d.ServiceQueue(50));startm=time.monotonic();startw=time.time();failure=None;hands=None;view=None;copies=[]
def seal(path,label):
 if not path.exists():return
 raw=path.read_bytes();assert len(raw)<=d.native.LIMIT;dst=case/label;fd=os.open(dst,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(raw)
 copies.append({'original':str(path),'copy':ref(dst)})
async def scenario():
 global hands,view
 await actor.start();assert actor.owner and actor.latest_full['life']==0 and actor.latest_full['avatar_ready'] is True
 water=next(x for x in actor.latest_full['inventory'] if x['id']=='f7c0bb99-4311-48ce-a544-06785c9a5028');assert water['template']==10
 view=await actor.request('view');viewseq=actor.sequence
 # No sleep, new deadline, retries or artificial server state between the same real view and Hands.
 hands=await actor.command('item-action',action='Hands',item=water['id'],operation=plan['operation'],trace_item_dispatch=True)
 seal(actor.directory/f'step-{viewseq:04}.json','view-terminal.json');seal(actor.directory/f'step-{actor.sequence:04}.json','hands-terminal.json');seal(actor.directory/'control.json','hands-control.json')
 assert hands['last_action_operation']==plan['operation'] and hands['last_action_result']==1
 await actor.park_after_cutoff()
async def main():
 global failure
 try:await asyncio.wait_for(scenario(),120)
 except BaseException as e:
  failure=str(e) if isinstance(e,ValueError) and re.fullmatch('[A-Z0-9_]{3,96}',str(e)) else type(e).__name__
  seal(actor.directory/f'step-{actor.sequence:04}.json','failed-current-terminal.json');seal(actor.directory/'control.json','failed-current-control.json')
 finally:
  try:await asyncio.wait_for(actor.client.stop(),45)
  except BaseException as e:failure=failure or 'OWNED_NATIVE_CLEANUP_'+type(e).__name__
 elapsed=time.monotonic()-startm;wall=time.time()-startw;skew=abs(elapsed-wall)
 if skew>5:failure=failure or 'WALL_MONOTONIC_GAP'
 result={'status':'ONE_HANDS_DIAGNOSTIC_COMPLETE' if failure is None else 'ONE_HANDS_DIAGNOSTIC_FAILED_RETAINED','failure':failure,'plan':ref(planpath),'preflight':ref(prepath),'source':ref(Path(__file__).resolve()),'case_path':str(case),'native_directory':str(actor.directory),'client_sha256':sha(args.client),'elapsed_monotonic_seconds':elapsed,'elapsed_wall_seconds':wall,'skew_seconds':skew,'native_cleanup':actor.client.metrics,'actor':actor.summary(),'immutable_copies':copies,'Hands_only_no_Use_no_purchase_no_storage_business':True,'capacity600_1320_8h_or_T3_PASS':False,'post_RO_and_server_trace_review_pending':True}
 save(case/'summary.json',result);print(json.dumps({'status':result['status'],'failure':failure,'case':str(case),'summary_sha256':sha(case/'summary.json'),'cleanup':actor.client.metrics}))
 return 0 if failure is None else 1
raise SystemExit(asyncio.run(main()))
