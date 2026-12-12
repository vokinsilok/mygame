"""Existing committed Use28 replay on coherent62; no new consumption/capacity credit."""
from pathlib import Path
import argparse,ast,asyncio,fcntl,hashlib,importlib.util,json,os,re,time,types,uuid
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';C=R/'work/s3-t3-integration/candidate-62-ui-boot-status-r2'
OP='b844af38-36f0-5278-8bb0-7c4c9a47a3a7';UID='30c2bfa0-7934-4423-93b4-87be93b21d5b'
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
p=argparse.ArgumentParser();p.add_argument('--execute-owned-committed-replay',action='store_true',required=True)
for k in ['preflight','preflight-sha256']:p.add_argument('--'+k,required=True)
a=p.parse_args();prepath=Path(a.preflight);pre=read(prepath,a.preflight_sha256)
assert pre['authoritative_online_before_native']==0 and pre['source589_exact'] is True and pre['server958_exact'] is True and pre['default_fault_trace_off'] is True
runtime=read(Path(pre['runtime_path']),pre['runtime_sha256']);assert not any(k.startswith('qa_') and v for k,v in runtime.items())
pins=read(C/'source-pins.json');assert len(pins)==589 and all(sha(R/k)==h for k,h in pins.items())
assert pre['source_manifest_sha256']==sha(C/'source-pins.json') and pre['build_manifest_sha256']==sha(C/'FROZEN_BUILD_HASHES.json')
f=read(C/'FROZEN_BUILD_HASHES.json');mac=f['builds']['Mac62'];base=Path(mac['path']);assert len(mac['files'])==311 and {str(q.relative_to(base)):sha(q) for q in base.rglob('*') if q.is_file()}==mac['files']
receipt=read(P/'retake-capture-44adccd491594e82bdec94538f320fde/failed-use-committed-receipt.json','641b1e7881d6bdc3209f035ff1e22898920ca1c6ffe6a814cfc12f72fd036d85')
assert receipt['operation']==OP and receipt['item']==UID and receipt['action']==1 and receipt['target']==18446744073709551615 and receipt['body_part']==1
lockfile=open(P.parent/'.load.lock','a');fcntl.flock(lockfile,fcntl.LOCK_EX|fcntl.LOCK_NB)
case=D/('case-'+uuid.uuid4().hex);case.mkdir(mode=0o700)
save(P/('item-replay62-tlsrenew-'+OP+'.once.json'),{'operation':OP,'item':UID,'preflight':ref(prepath),'case':str(case),'existing_committed_receipt_only':True})
driver=R/'work/s3-t3-load/terminal-error-retention-v16-staged/load-clients-terminal-error-v16.py';assert sha(driver)=='d2e80afc7bf1b82de5885df88ab33dabaf856c404b9cb474ccf0ce469e34b8c6'
d=module('root_one_committed_replay_v16',driver);source=driver.read_text();tree=ast.parse(source);node=next(x for x in tree.body if isinstance(x,ast.ClassDef) and x.name=='Actor');original='\n'.join(source.splitlines()[node.lineno-1:node.end_lineno])+'\n'
before="if kind == 'request' and 'operation' in payload:";after="if kind in {'request', 'item-action'} and 'operation' in payload:"
assert original.count(before)==1;target=original.replace(before,after);assert target.replace(after,before)==original
scope=dict(d.__dict__);exec(compile(target,str(driver)+'#explicit-committed-replay-operation-only','exec'),scope);Actor=scope['Actor']
save(case/'actor-source-proof.json',{'driver':ref(driver),'actual_class_source_sha256':hashlib.sha256(original.encode()).hexdigest(),'replay_class_source_sha256':hashlib.sha256(target.encode()).hexdigest(),'one_replacement':[before,after],'full_inverse_exact':True,'same25second_deadline_status_interval_R5drain':True})
values=d.native.isolated.load('t3-load-meshy-r1');assert values['run_id']=='bc9ee4be9d0d45328050e01786dadb67' and values['server']=='8c602664-a183-4e3e-8b49-37dc65132e67'
population=read(P/'population.json','5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f');row=next(x for x in population['accounts'] if x['ordinal']==28)
credential=d.native.read_private(P/'client-28.json',2048)
args=types.SimpleNamespace(run='t3-load-meshy-r1',client=base/mac['executable'],headless=True,probe_metrics_only=True,probe_command_limit=4096,probe_status_interval=5,status_interval=5,rest_profile=False,min_input_hz=5,cluster=30,cluster_x=0.,cluster_z=0.,trader_x=0.,trader_z=6.)
actor=Actor(args,values,row,credential,case,uuid.uuid4(),d.RestQueue(50),d.ServiceQueue(50));startm=time.monotonic();startw=time.time();failure=None;copies=[];replayed=None
def seal(label):
 path=actor.directory/f'step-{actor.sequence:04}.json'
 if not path.exists():return
 raw=path.read_bytes();assert len(raw)<=d.native.LIMIT;dst=case/label
 fd=os.open(dst,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'wb') as f:f.write(raw)
 copies.append({'original':str(path),'copy':ref(dst)})
async def scenario():
 global replayed
 await actor.start();assert actor.owner and actor.latest_full['life']==0 and actor.latest_full['avatar_ready'] is True
 initial=await actor.command('snapshot');seal('before-replay.json')
 assert UID not in {x['id'] for x in initial['inventory']}
 assert initial.get('last_action_operation')!=OP
 replayed=await actor.command('item-action',action='Use',item=UID,operation=OP,trace_item_dispatch=True)
 seal('replay-terminal.json')
 assert replayed['last_action_operation']==OP and replayed['last_action_result']==1
 final=await actor.command('snapshot');seal('after-replay.json')
 assert sorted(initial['inventory'],key=lambda x:x['id'])==sorted(final['inventory'],key=lambda x:x['id'])
 assert UID not in {x['id'] for x in final['inventory']}
 await actor.park_after_cutoff()
async def main():
 global failure
 try:await asyncio.wait_for(scenario(),120)
 except BaseException as e:
  failure=str(e) if isinstance(e,ValueError) and re.fullmatch('[A-Z0-9_]{3,96}',str(e)) else type(e).__name__
  seal('failed-current-terminal.json')
 finally:
  if failure is not None and (actor.directory/'status.json').is_file():
   try:
    descriptor=os.open(actor.directory/'status.json',os.O_RDONLY|os.O_NOFOLLOW)
    with os.fdopen(descriptor,'rb') as stream:raw=stream.read(d.native.LIMIT+1)
    if len(raw)>d.native.LIMIT:raise ValueError('STATUS_DIAGNOSTIC_LIMIT')
    json.loads(raw)
    descriptor=os.open(case/'failed-last-status.json',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(descriptor,'wb') as stream:stream.write(raw)
    copies.append({'original':str(actor.directory/'status.json'),'copy':ref(case/'failed-last-status.json')})
   except (OSError,ValueError):pass
  try:
   await asyncio.wait_for(actor.client.stop(),45)
   if actor.client.metrics.get('native_exit_code')!=0:failure=failure or 'OWNED_NATIVE_EXIT_NOT_ZERO'
   if actor.client.metrics.get('lease_cleanup_confirmed') is not True:failure=failure or 'OWNED_NATIVE_LEASE_CLEANUP_NOT_CONFIRMED'
  except BaseException as e:failure=failure or 'OWNED_NATIVE_CLEANUP_'+type(e).__name__
 elapsed=time.monotonic()-startm;wall=time.time()-startw;skew=abs(elapsed-wall)
 if skew>5:failure=failure or 'WALL_MONOTONIC_GAP'
 result={'status':'COMMITTED_USE_REPLAY_NATIVE_COMPLETE' if failure is None else 'COMMITTED_USE_REPLAY_NATIVE_FAILED_RETAINED','failure':failure,'operation':OP,'item':UID,'preflight':ref(prepath),'source':ref(Path(__file__).resolve()),'case_path':str(case),'native_directory':str(actor.directory),'client_sha256':sha(args.client),'elapsed_monotonic_seconds':elapsed,'elapsed_wall_seconds':wall,'skew_seconds':skew,'native_cleanup':actor.client.metrics,'native_ipc_error':actor.client.error,'actor':actor.summary(),'immutable_copies':copies,'same_saved_operation_no_new_Use_no_purchase_no_storage_business':True,'capacity600_1320_8h_or_T3_PASS':False,'post_RO_review_pending':True}
 save(case/'summary.json',result);print(json.dumps({'status':result['status'],'failure':failure,'case':str(case),'summary_sha256':sha(case/'summary.json'),'cleanup':actor.client.metrics}))
 return 0 if failure is None else 1
raise SystemExit(asyncio.run(main()))
