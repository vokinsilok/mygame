"""До30 клиентов: обычный вход/idle, затем две readonly view волны. Не capacity gate."""
from pathlib import Path
from types import SimpleNamespace
import argparse,asyncio,fcntl,hashlib,importlib.util,json,os,signal,subprocess,sys,time,uuid
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
DRIVER=R/'work/s3-t3-load/lease-confirmation-v12-staged/load-clients-lease-confirmation-v12.py'
SDK=R/'work/s3-t3-load/lease-confirmation-v12-staged/gameplay-probe-lease-confirmation.py'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def save(p,v):
    raw=(json.dumps(v,ensure_ascii=False,allow_nan=False,indent=2)+'\n').encode();assert len(raw)<=2*1024*1024
    fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw)
def module(name,p):
    spec=importlib.util.spec_from_file_location(name,p);m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);return m
async def run(a):
    assert sha(DRIVER)=='744bbcdeeed8ff2f7bae6b1ea25adc58fdc1240492c3e183762294a533b4735b' and sha(SDK)=='9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b'
    assert a.execute_owned_mini and a.binding.is_absolute() and a.binding.parent==P and sha(a.binding)==a.binding_sha256
    b=json.loads(a.binding.read_text());assert b['purpose']=='ROOT_TRANSPORT_IDLE_THEN_VIEW30_MINI42_STARTUP30' and b['source_review_accepted'] is True
    for x in b['refs'].values():assert sha(Path(x['path']))==x['sha256']
    rt=json.loads(Path(b['refs']['runtime']['path']).read_text());pre=json.loads(Path(b['refs']['preflight']['path']).read_text());base=json.loads(Path(b['refs']['baseline']['path']).read_text())
    assert rt['run']=='t3-load-meshy-r1' and pre['runtime_sha256']==b['refs']['runtime']['sha256'] and pre['authoritative_online_before_native']==0 and base['status']=='CORE_DATA_PRESERVED_ORDINARY_MINI_NO_PARKING_CREDIT'
    assert b['refs']['source']['sha256']=='a53fe7a39e85d2d251e1360e43602ab1c898b1e0005e03f67a19f88b4f0dd53f'
    sources=json.loads(Path(b['refs']['source']['path']).read_text());assert len(sources)==587 and all(sha(R/k)==v for k,v in sources.items())
    build=json.loads(Path(b['refs']['build']['path']).read_text());client=build['builds']['Mac42']
    assert build['ngo']==204 and build['character_format']==6 and build['corpse_format']==3 and build['source_flat_pins_sha256']==b['refs']['source']['sha256']
    assert b['client']==str(Path(client['path'])/client['executable']) and sha(Path(b['client']))==client['executable_sha256']
    lock=(P.parent/'.load.lock').open('a');fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    out=P/('transport-mini-'+uuid.uuid4().hex);out.mkdir(mode=0o700)
    save(P/'transport-idle-view-mini42-r3-startup30.once.json',{'binding':ref(a.binding),'source':ref(Path(__file__).resolve()),'output':str(out),'no_capacity_credit':True})
    d=module('transport_mini_original_v12',DRIVER);n=d.native;values=n.isolated.load('t3-load-meshy-r1');assert values['run_id']==rt['run_id'] and values['server']==rt['server_id']
    pop=n.read_private(P/'population.json');assert sha(P/'population.json')=='5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f'
    args=SimpleNamespace(run='t3-load-meshy-r1',client=Path(b['client']),headless=True,probe_metrics_only=True,probe_command_limit=4096,probe_status_interval=5,status_interval=5,rest_profile=False)
    namespace=uuid.uuid4();rq=d.RestQueue(30);sq=d.ServiceQueue(30);actors=[];connected=[];tasks=[];stage='setup';failure=None;stop=asyncio.Event();t0=time.monotonic();w0=time.time();samples=[];last_log=0;keepers={};locks={}
    factory_path=R/'work/s3-t3-load/native-first-response30-staged/bind-startup30.py'
    assert sha(factory_path)=='b758431c5175e355c6a707302405424717dde38e5c7236f2941a12e4d53f6b57'
    policy=module('mini_existing_accepted_startup30',factory_path)
    startup_events={};startup_flushed={};account_ordinals={row['account_id']:row['ordinal'] for row in pop['accounts']}
    def startup_note(client,kind,**fields):
        try:
            if client.metrics.get('startup_observer_failed'):return
            ordinal=account_ordinals[client.account];events=startup_events.setdefault(ordinal,[])
            assert len(events)<2048
            now=time.monotonic();events.append(dict(elapsed_seconds=now-t0,kind=kind,**fields))
            if kind in {'first-valid-response','tick-failure','stop-end'} or kind.startswith('http-') or now-startup_flushed.get(ordinal,0)>=5:
                n.write_private(out/f'startup-{ordinal:02}.json',{'ordinal':ordinal,'events':events,'packet_bodies_or_credentials_recorded':False})
                startup_flushed[ordinal]=now
        except Exception as error:
            client.metrics['startup_observer_failed']=True
            client.metrics['startup_observer_error_type']=type(error).__name__
    n.NativeClient=policy.bind(n,startup_note)
    world_log=Path(rt['world_log']);cid=pre['live_container_id']
    def check():
        elapsed=time.monotonic()-t0
        if any(x.client.metrics.get('startup_observer_failed') for x in actors):raise ValueError('MINI_STARTUP_OBSERVER_FAILED')
        for task in keepers.values():
            if task.done():task.result();raise ValueError('MINI_NEUTRAL_KEEPER_STOPPED')
        if stop.is_set() or elapsed>420 or time.time()-w0>420 or abs((time.time()-w0)-elapsed)>5:raise ValueError('MINI_INTERRUPTED_CLOCK_OR_420_DEADLINE')
    for sig in (signal.SIGINT,signal.SIGTERM):asyncio.get_running_loop().add_signal_handler(sig,lambda:stop.set())
    async def keep_neutral(x):
        while not stop.is_set():
            async with locks[x.ordinal]:
                await x.command('wait',seconds=5,timeout=25)
            await asyncio.sleep(.05)
    async def view_serial(x):
        # Wait for this actor's current neutral command, then resume its keeper immediately after ACK.
        async with locks[x.ordinal]:
            return await x.request('view')
    async def pump():
        while not stop.is_set():
            check()
            for x in list(connected):await x.client.tick();x.observe()
            await asyncio.sleep(.1)
    def counters():
        p=subprocess.run(['docker','--context','desktop-linux','exec',cid,'cat','/proc/net/snmp','/proc/net/dev'],capture_output=True,text=True,timeout=5)
        assert p.returncode==0 and len(p.stdout)<16384 and len(p.stderr)<16384
        lines=p.stdout.splitlines();udp=[x.split()[1:] for x in lines if x.startswith('Udp:')];assert len(udp)==2
        network={}
        for line in lines:
            if ':' in line and line.split(':')[0].strip()=='eth0':
                v=line.split(':')[1].split();network={'rx_bytes':int(v[0]),'rx_packets':int(v[1]),'tx_bytes':int(v[8]),'tx_packets':int(v[9])}
        return {'udp':dict(zip(udp[0],map(int,udp[1]))),'eth0':network}
    async def sample():
        nonlocal last_log
        check();network=await asyncio.to_thread(counters)
        with world_log.open('rb') as f:
            f.seek(last_log);data=f.read(1024*1024+1);assert len(data)<=1024*1024;last_log=f.tell()
        text=data.decode(errors='replace');v={'elapsed':time.monotonic()-t0,'unix_seconds':time.time(),'stage':stage,'connected_owner_count':len(connected),'network':network,'world_log_new_bytes':len(data),'packet_queue_full_lines':text.count('send queue full (need to increase'),'pipeline_minus5_lines':text.count('error code: -5')}
        samples.append(v);save(out/f'sample-{len(samples):04}.json',v)
    async def hold(seconds):
        end=time.monotonic()+seconds
        while time.monotonic()<end:
            check()
            if heartbeat.done():await heartbeat
            await sample();await asyncio.sleep(min(5,max(0,end-time.monotonic())))
    async def start(x):
        x.client.last_pong=time.monotonic()
        n.write_private(x.directory/'control.json',dict(purpose=n.PURPOSE,run_id=values['run_id'],server_id=values['server'],sequence=0,expected_owner='',kind='snapshot',expires_unix_seconds=time.time()+29))
        await asyncio.wait_for(x.client.start(),25);x.started=True
        initial=await x.command('snapshot',existing=True);x.owner=initial['owner_public_id'];assert x.owner
        if initial.get('arrival_selection_allowed'):await x.request('spawn-select',point='continue',kit='base')
        assert not initial.get('sleeping')
        locks[x.ordinal]=asyncio.Lock();connected.append(x);save(out/f'actor-{x.ordinal:02}-connected.json',{'ordinal':x.ordinal,'native_directory':str(x.directory),'initial_owner_confirmed':True,'normal_arrival_only':True,'commands':x.completed_commands})
        keepers[x.ordinal]=asyncio.create_task(keep_neutral(x))
    heartbeat=asyncio.create_task(pump())
    async def scenario():
        nonlocal stage
        for target in (5,10,25,30):
            stage='idle-join-'+str(target)
            while len(actors)<target:
                batch=[]
                for ordinal in range(len(actors),min(len(actors)+5,target)):
                    row=dict(pop['accounts'][ordinal]);credential=n.read_private(P/f'client-{ordinal:02}.json',2048)
                    x=d.Actor(args,values,row,credential,out,namespace,rq,sq);actors.append(x);task=asyncio.create_task(start(x));batch.append(task);tasks.append(task)
                results=await asyncio.gather(*batch,return_exceptions=True)
                if any(isinstance(x,BaseException) for x in results):
                    for x in results:
                        if isinstance(x,BaseException):raise x
                await sample()
            await hold(30 if target==30 else 20);print('MINI_IDLE',target,flush=True)
        for wave in (1,2):
            stage='view-wave-'+str(wave);await sample()
            results=await asyncio.gather(*(view_serial(x) for x in connected),return_exceptions=True)
            for value in results:
                if isinstance(value,BaseException):raise value
            await hold(15);print('MINI_VIEW_WAVE_ACK',wave,flush=True)
        stage='final-idle';await hold(10)
    try:
        await asyncio.wait_for(scenario(),max(.001,420-(time.monotonic()-t0)))
    except BaseException as e:
        failure=d.safe_error(e);print('MINI_FAILURE',failure,flush=True)
    finally:
        stop.set();heartbeat.cancel()
        for task in keepers.values():task.cancel()
        await asyncio.gather(heartbeat,*keepers.values(),return_exceptions=True)
        for task in tasks:
            if not task.done():task.cancel()
        await asyncio.gather(*tasks,return_exceptions=True)
        cleanup=await asyncio.gather(*(asyncio.wait_for(x.client.stop(),28) for x in actors),return_exceptions=True)
        status=[]
        for x,c in zip(actors,cleanup):
            terminal=x.directory/'status.json';v=n.read_private(terminal) if terminal.exists() else {}
            status.append({'ordinal':x.ordinal,'native_directory':str(x.directory),'commands':x.completed_commands,'owner_confirmed':bool(x.owner),'cleanup':x.client.metrics,'cleanup_exception':type(c).__name__ if isinstance(c,BaseException) else None,'terminal':{k:v.get(k) for k in ('status','sequence','ready','game_found','network_connected','player_found','avatar_ready','body_count')}})
        if any(x.client.metrics.get('startup_observer_failed') for x in actors):failure=failure or 'MINI_STARTUP_OBSERVER_FAILED'
        result={'purpose':'TRANSPORT_IDLE_VIEW_MINI_NOT_CAPACITY','failure':failure,'binding':ref(a.binding),'source':ref(Path(__file__).resolve()),'elapsed_seconds':time.monotonic()-t0,'stage_reached':stage,'started':len(actors),'owner_confirmed':sum(bool(x.owner) for x in actors),'normal_arrival_complete':len(connected),'actors':status,'startup30_runtime12_policy':ref(factory_path),'local_neutral_wait5_per_actor_serial_control':True,'sample_count':len(samples),'packet_queue_full_lines':sum(x['packet_queue_full_lines'] for x in samples),'pipeline_minus5_lines':sum(x['pipeline_minus5_lines'] for x in samples),'no_gameplay_business_move_supply_or_forced_state':True,'capacity_50_or_T3_PASS':False}
        save(out/'summary.json',result);print(json.dumps({'output':str(out),'failure':failure,'started':len(actors),'owners':len(connected),'summary_sha256':sha(out/'summary.json')}))
    return 1 if failure else 0
def main():
    p=argparse.ArgumentParser();p.add_argument('--execute-owned-mini',action='store_true');p.add_argument('--binding',type=Path,required=True);p.add_argument('--binding-sha256',required=True);return asyncio.run(run(p.parse_args()))
if __name__=='__main__':raise SystemExit(main())
