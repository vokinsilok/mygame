import asyncio,importlib.util,json,pathlib,secrets,shutil,time,types
ROOT=pathlib.Path('/Users/vokinsilok/DevGame')
spec=importlib.util.spec_from_file_location('s2_final_capture',ROOT/'tools/s2/gameplay-probe.py');g=importlib.util.module_from_spec(spec);spec.loader.exec_module(g)
async def run():
 base=g.isolated.run_path('completion-20261030-r1');private=base/('capture-'+secrets.token_hex(6));g.isolated.private_directory(private,True)
 credentials=base/'native-workshop-8fdf660fd0d6/workshop'
 args=types.SimpleNamespace(run='completion-20261030-r1',common='http://127.0.0.1:5180',client=str(ROOT/'apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS2'),fixture_dll=ROOT/'tests/s2/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll',scenario='workshop',window=True,reuse_private=True,control=str(private/'control.json'))
 values=g.isolated.load(args.run);args.server_id=values['server'];await asyncio.to_thread(g.owned_common_preflight,values)
 record=g.load.read_credentials(credentials,0);login=await asyncio.to_thread(g.qa_api,args.common,'login',None,{'login':record['login'],'password':record['password']});args.account_id=login['account_id'];await asyncio.to_thread(g.qa_api,args.common,'logout',login['access_token'],{})
 before,_=await g.fixture(args,'inspect',args.account_id,label='capture-before-'+private.name);owner=before['snapshot']['public_id']
 seq=1;phase='hold'
 def control():g.write_json(pathlib.Path(args.control),{'phase':phase,'sequence':seq,'expected_owner':owner,'expires_unix_seconds':time.time()+12},replace=True)
 control();client=g.ProbeClient(args,0,credentials);result={'release':'s2.0.2-dev-macos-r6','sequence':29,'client_build':'Macr32','server_build':'LinuxARM64r20','synthetic_initial_state':True,'fixture_is_gameplay_progress':False,'passed':False,'failure':None};fallback=False;captured=None
 async def wait(predicate,seconds):
  until=time.monotonic()+seconds
  while time.monotonic()<until:
   if client.proc.returncode is not None or client.reader.done() or client.metrics['errors']:raise ValueError('CAPTURE_NATIVE_ERROR')
   control();await client.send(kind='ping');r=getattr(client,'latest',{})
   if r.get('projection_ready'):
    if r.get('owner_public_id')!=owner or r.get('life')!=0 or r.get('bleeding_total')!=0:raise ValueError('CAPTURE_OWNER_OR_LIFE')
    if time.monotonic()-getattr(client,'sample_time',0)>1.5:raise ValueError('CAPTURE_STALE')
    if predicate(r):return r
   await asyncio.sleep(.1)
  raise ValueError('CAPTURE_TIMEOUT')
 try:
  await client.start();await wait(lambda r:r.get('avatar_ready') and r.get('streaming_ready') and not r.get('arrival_selection_allowed'),40)
  seq=2;phase='capture';control();row=await wait(lambda r:r.get('phase_status')=='capture_written' and bool(r.get('capture_path')),8);captured=pathlib.Path(row['capture_path'])
  if not captured.is_file() or captured.stat().st_size>10*1024*1024 or captured.read_bytes()[:8]!=b'\x89PNG\r\n\x1a\n':raise ValueError('CAPTURE_PNG_INVALID')
 except Exception as e:result['failure']=str(e) if isinstance(e,ValueError) else type(e).__name__
 finally:
  if client.proc and client.proc.returncode is None:
   try:await client.send(kind='stop');await asyncio.wait_for(client.proc.wait(),5)
   except Exception:fallback=True
  await client.stop()
 after,_=await g.fixture(args,'inspect',args.account_id,label='capture-after-'+private.name);a,b=before['snapshot'],after['snapshot'];same=all(a[k]==b[k] for k in ('items','money','ammunition','loaded_ammo','skills'))
 result.update(inventory_money_ammo_skills_preserved=same,cleanup_fallback=fallback,client={k:client.metrics.get(k) for k in ('samples','errors','lease_cleanup_confirmed')},native_exit=client.proc.returncode if client.proc else None)
 result['passed']=result['failure'] is None and same and not fallback and result['native_exit']==0 and result['client']['errors']==0 and result['client']['lease_cleanup_confirmed'] is True
 if result['passed']:
  output=ROOT/'docs/slices/S2/evidence/workshop-native-r6.png';shutil.copyfile(captured,output);result['image']='workshop-native-r6.png'
 g.write_json(private/'summary.json',result)
 if result['passed']:(ROOT/'docs/slices/S2/evidence/native-showcase-r6.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
 print(json.dumps(result,ensure_ascii=False));return 0 if result['passed'] else 1
if __name__=='__main__':raise SystemExit(asyncio.run(run()))
