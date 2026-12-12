"""Один явный QA-прогон: idle inhibitor, обязательный setup gate и обе временные границы."""
from pathlib import Path
import hashlib,json,math,os,re,shlex,signal,subprocess,sys,time,uuid

ROOT=Path('/Users/vokinsilok/DevGame')
HERE=ROOT/'work/s3-t3-load/candidate59-load-adapters-staged/awake-v16-paired-full600-r2'
MAIN_SECONDS=1380
CLEANUP_SECONDS=180
RESOURCE_SECONDS=1320
ONCE='load-material-r4-v16-paired-common-rate2-candidate59-full600-r2-started.once.json'
OUTER={'path':str(ROOT/'work/s3-t3-load/candidate59-load-adapters-staged/awake-v16-paired-full600-r2/load-material-r4-v16-paired-common-rate2-candidate59-full600-r2.py'),'sha256':'3678546ee3f054eea438b53e237142409ff9f8243ad352d9dc7f2ca47957bd25'}
RESOURCE_DIR=ROOT/'work/s3-t3-load/candidate59-load-adapters-staged/generated59-r1'
DOCKER={'path':str(RESOURCE_DIR/'dockerstats-observer-candidate59.py'),'sha256':'40e6a1e1619aa517e03f1a5b929d71454dfa7db4af6fbd94ea8c8e1f13e8c2c2'}
HOST={'path':str(RESOURCE_DIR/'Root-bound-host-resource-candidate59-v2-interrupt.py'),'sha256':'abe8c1e1753c98aaac6b29df20d15f44ff44e07e95560823a351a0f3a4f0f0b9'}
THREAD={'path':str(RESOURCE_DIR/'observe-thread-cpu-candidate59-v2.py'),'sha256':'fc81dbd2335b20652228971dc4ebb4c1d4c9b9d29174d6dfca0c7cf182b19079'}
PYTHON_LAUNCHER={'path':'/Library/Frameworks/Python.framework/Versions/3.14/bin/python3.14','sha256':'50298e5fa54e018a9950794d4625a82ba7f2b04a6ef272dc4d26f89a2176072b'}
PYTHON_IMAGE={'path':'/Library/Frameworks/Python.framework/Versions/3.14/Resources/Python.app/Contents/MacOS/Python','sha256':'7e88b9ef7a5a85fb92d48752d6bcc6d6dba725dd046be8103ecf32010904f583'}

def need(ok,code):
    if not ok:raise ValueError(code)

def safe(path):
    p=Path(path)
    need(p.is_absolute() and '..' not in p.parts and not any(q.is_symlink() for q in (p,*p.parents)),'ABSOLUTE_NO_SYMLINK')
    return p

def sha(path):
    with safe(path).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def private_file(path,limit=1048576):
    p=safe(path);s=p.stat()
    need(s.st_mode&0o777==0o600 and s.st_uid==os.getuid() and s.st_nlink==1 and s.st_size<=limit,'OWN_PRIVATE600_FILE')
    return p

def read(value,private=False):
    p=private_file(value['path']) if private else safe(value['path'])
    need(p.stat().st_size<=1048576,'INPUT1M')
    raw=p.read_bytes();need(len(raw)<=1048576 and hashlib.sha256(raw).hexdigest()==value['sha256'],'EXACT_INPUT_PIN')
    return json.loads(raw)

def ref(path):return {'path':str(path),'sha256':sha(path)}

def save(path,value):
    wire=(json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2)+'\n').encode()
    need(len(wire)<=65536,'AUDIT64K')
    fd=os.open(safe(path),os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(wire)

def identity(pid,argv,python_image=None):
    q=subprocess.run(['/bin/ps','-ww','-p',str(pid),'-o','uid=','-o','lstart=','-o','command='],capture_output=True,text=True,timeout=3)
    need(q.returncode==0 and len(q.stdout)<=32768,'OWN_PROCESS_ALIVE')
    parts=q.stdout.strip().split(None,6);need(len(parts)==7 and parts[0]==str(os.getuid()),'OWN_PROCESS_FIELDS_UID')
    words=shlex.split(parts[6]);need(len(words)==len(argv) and words[1:]==argv[1:],'OWN_PROCESS_ARGS')
    image=str(Path(words[0]).resolve(strict=True))
    need(image==python_image if python_image else image==str(Path(argv[0]).resolve(strict=True)),'OWN_PROCESS_EXECUTABLE')
    return {'pid':pid,'uid':os.getuid(),'lstart':' '.join(parts[1:6]),'executable':image,'argv_tail':words[1:]}

def main():
    started,wall=time.monotonic(),time.time();last_mono=started;max_clock_gap=0.0
    main_end=started+MAIN_SECONDS;main_wall_end=wall+MAIN_SECONDS
    whole_end=main_end+CLEANUP_SECONDS;whole_wall_end=main_wall_end+CLEANUP_SECONDS
    children=[];inhibitor=None;out=None;failure=None;result=1;outputs={};thread_note=None;self_identity=None
    refs=[];python_image=None;manual=[]
    def clock():
        nonlocal last_mono,max_clock_gap
        now,current=time.monotonic(),time.time();gap=abs((current-wall)-(now-started))
        need(all(math.isfinite(x) for x in (now,current,gap)) and now>=last_mono,'HOST_MONOTONIC_INVALID')
        last_mono=now;max_clock_gap=max(max_clock_gap,gap)
        need(gap<=5,'WALL_CLOCK_JUMP');need(now<main_end and current<main_wall_end,'MAIN1380_DEADLINE')
    def pins():
        for value in refs:need(sha(value['path'])==value['sha256'],'INPUT_DRIFT')
    def record(item):
        return {k:v for k,v in item.items() if k!='child'}|{'exit_code':item['child'].poll()}
    def launch(kind,argv,source,is_python=False,stdout=subprocess.DEVNULL):
        clock();need(sha(source['path'])==source['sha256'],'CHILD_SOURCE_DRIFT')
        p=subprocess.Popen(argv,stdout=stdout,stderr=subprocess.DEVNULL)
        item={'kind':kind,'pid':p.pid,'child':p,'source':source,'argv':argv,'python_image':python_image if is_python else None,'identity':None}
        children.append(item)  # Даже ошибка identity оставляет PID в finally; без identity сигнал запрещён.
        item['identity']=identity(p.pid,argv,item['python_image'])
        if out is not None:save(out/(kind+'-owned.json'),record(item))
        return item
    def spawn(kind,source,args,stdout=subprocess.DEVNULL):
        pins();return launch(kind,[PYTHON_IMAGE['path'],source['path'],*args],source,True,stdout)
    def stop(item):
        p=item['child']
        if p.poll() is not None:return
        try:
            need(item['identity'] is not None and sha(item['source']['path'])==item['source']['sha256'],'OWN_IDENTITY_AND_SOURCE_REQUIRED')
            need(identity(p.pid,item['argv'],item['python_image'])==item['identity'],'OWN_IDENTITY_BEFORE_SIGINT')
            p.send_signal(signal.SIGINT)
        except Exception:
            if p.poll() is None:raise
    def interrupted(*_):raise RuntimeError('OWN_PHASE_INTERRUPTED')
    signal.signal(signal.SIGINT,interrupted);signal.signal(signal.SIGTERM,interrupted)
    try:
        need(len(sys.argv)==3 and Path(sys.argv[0])==HERE/'run_atomic_awake_phase_candidate59_v16_full600.py','EXACT_ABSOLUTE_PHASE_CONFIG_SHA')
        config_ref={'path':sys.argv[1],'sha256':sys.argv[2]};c=read(config_ref,True)
        private=ROOT/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';safe(private)
        need(Path(config_ref['path']).parent==private and private.stat().st_mode&0o777==0o700 and private.stat().st_uid==os.getuid(),'OWN_PRIVATE700')
        need(c['purpose']=='ROOT_ONE_AWAKE50_ATOMIC_RESOURCES_V1' and c['source_review_accepted'] is True,'REVIEWED_ROOT_CONFIG')
        need(c['phase_source']=={'path':str(HERE/'run_atomic_awake_phase_candidate59_v16_full600.py'),'sha256':sha(HERE/'run_atomic_awake_phase_candidate59_v16_full600.py')},'REVIEWED_PHASE_SOURCE_PIN')
        need(c['outer']==OUTER and c['docker_source']==DOCKER and c['host_source']==HOST,'EXACT_REVIEWED_V10_AND_COLLECTORS')
        need(c['seconds']==RESOURCE_SECONDS and c['host_binding_purpose']=='devgame-s3-canonical59-host-resource-v1','FIXED_RESOURCE_WINDOW')
        need((c.get('thread_source') is None)==(c.get('thread_binding') is None),'OPTIONAL_THREAD_PAIR')
        need(c.get('thread_source') in (None,THREAD),'EXACT_OPTIONAL_THREAD_SOURCE')
        refs=[config_ref,c['phase_source'],OUTER,c['manifest'],c['material_binding'],DOCKER,HOST,c['host_binding_template'],PYTHON_LAUNCHER,PYTHON_IMAGE]
        if c.get('thread_source'):refs.extend([THREAD,c['thread_binding']])
        pins();need(str(Path(sys.executable).resolve(strict=True))==PYTHON_LAUNCHER['path'],'EXACT_FRAMEWORK_PYTHON_LAUNCHER')
        caffeinate=ref('/usr/bin/caffeinate');refs.append(caffeinate)
        inhibitor=launch('inhibitor',['/usr/bin/caffeinate','-i','-w',str(os.getpid())],caffeinate)
        # Framework launcher и app image различны; дети обязаны иметь ровно наш pinned ps executable.
        own_argv=[sys.executable,*sys.argv]
        for candidate in (PYTHON_IMAGE['path'],PYTHON_LAUNCHER['path']):
            try:self_identity=identity(os.getpid(),own_argv,candidate);python_image=candidate;break
            except ValueError:pass
        need(self_identity is not None,'OWN_PINNED_PYTHON_PS_IMAGE')
        out=private/('atomic-awake-'+uuid.uuid4().hex);out.mkdir(mode=0o700)
        save(out/'phase-owned.json',{'identity':self_identity,'source':c['phase_source'],'inhibitor':record(inhibitor),'started_unix_seconds':wall,'started_monotonic':started,'main_deadline_seconds':MAIN_SECONDS,'cleanup_max_seconds':CLEANUP_SECONDS,'both_wall_and_monotonic_deadlines':True,'clock_jump_threshold_seconds':5,'only_idle_inhibition':True,'caffeinate_target_only_own_phase_pid':True,'config':config_ref})
        # Один explicit private config нельзя повторно использовать даже при setup failure.
        save(private/('atomic-awake-config-'+hashlib.sha256(config_ref['path'].encode()).hexdigest()+'.once.json'),{'config':config_ref,'phase_output':str(out),'phase_pid':os.getpid()})
        material=read(c['material_binding'],True);runtime_ref=material['runtime'];runtime=read(runtime_ref,True)
        need(Path(c['material_binding']['path']).parent==private and Path(runtime_ref['path']).parent==private.parent,'OWN_EXPLICIT_PATHS')
        need(runtime['run']=='t3-load-meshy-r1' and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204,'ONLY_OWN_AWAKE50')
        refs.append(runtime_ref)
        manifest=read(c['manifest']);need(Path(c['manifest']['path']).parent==Path(OUTER['path']).parent and manifest['execution_ready'] is True and manifest['source_review_accepted'] is True and manifest['wrapper_sha256']==OUTER['sha256'],'ROOT_EXPLICIT_READY_V10_MANIFEST')
        need(manifest['worker_experiment']['once_filename']==ONCE and manifest['worker_experiment']['phase_config_purpose']==c['purpose'],'NEW_V10_ONCE_ONLY')
        need(Path(OUTER['path']).read_text().count("save(stand/'private/"+ONCE+"',")==1,'EXACT_OUTER_ONCE_LITERAL')
        once=private/ONCE;need(not once.exists(),'V10_ONCE_ALREADY_EXISTS')
        def entries():
            values=list(private.iterdir());need(len(values)<=4096,'PRIVATE_ENTRY_BOUND');return values
        before={kind:{p.name for p in entries() if p.name.startswith(kind+'-')} for kind in ('dockerstats','host-resource','threadcpu')}
        def discover(kind,expected,item):
            end=min(main_end,time.monotonic()+20)
            while time.monotonic()<end:
                clock();need(item['child'].poll() is None,'COLLECTOR_EXITED_DURING_SETUP')
                dirs=[p for p in entries() if p.name.startswith(kind+'-') and p.name not in before[kind]]
                need(len(dirs)<=1,'AMBIGUOUS_NEW_COLLECTOR')
                if dirs and (dirs[0]/'binding.json').exists():
                    d=safe(dirs[0]);s=d.stat()
                    need(re.fullmatch(re.escape(kind)+'-[0-9a-f]{32}',d.name) and d.is_dir() and s.st_mode&0o777==0o700 and s.st_uid==os.getuid(),'OWN_COLLECTOR_DIR')
                    b=private_file(d/'binding.json',65536);value=json.loads(b.read_bytes())
                    need(expected(value),'EXACT_NEW_COLLECTOR_BINDING');refs.append(ref(b));return d
                time.sleep(.1)
            raise ValueError('COLLECTOR_DISCOVERY20_DEADLINE')
        docker=spawn('docker',DOCKER,['--execute-owned-qa','--runtime',runtime_ref['path'],'--runtime-sha256',runtime_ref['sha256'],'--game-assembly-sha256',c['game_assembly_sha256'],'--seconds','1320'])
        d=discover('dockerstats',lambda b:b['runtime_sha256']==runtime_ref['sha256'] and b['game_assembly_sha256']==c['game_assembly_sha256'] and b['seconds']==1320,docker);outputs['docker']=str(d)
        host=read(c['host_binding_template'],True)
        need(host['runtime']==runtime_ref and host['collector_sha256']==HOST['sha256'] and host['seconds']==1320 and host['phase']=='awake' and host['purpose']==c['host_binding_purpose'],'EXACT_HOST_TEMPLATE')
        host['docker_observer_binding']=ref(d/'binding.json');host_path=private/('atomic-awake-host-binding-'+uuid.uuid4().hex+'.json');save(host_path,host);host_ref=ref(host_path);refs.append(host_ref)
        host_child=spawn('host',HOST,['--execute-owned-readonly','--binding',str(host_path),'--binding-sha256',host_ref['sha256']])
        h=discover('host-resource',lambda b:b==host,host_child);outputs['host']=str(h)
        thread=None
        if c.get('thread_source'):
            tb=read(c['thread_binding'],True);need(tb['runtime']==runtime_ref and tb['seconds']==1320,'EXACT_OPTIONAL_THREAD_BINDING')
            count_before_thread=len(children)
            try:
                thread=spawn('thread',THREAD,['--execute-owned-qa','--binding',c['thread_binding']['path'],'--binding-sha256',c['thread_binding']['sha256']])
            except Exception as error:
                candidate=children[-1]
                if len(children)==count_before_thread and isinstance(error,OSError):thread_note='OPTIONAL_THREAD_LAUNCH_UNAVAILABLE'
                elif candidate['kind']=='thread' and candidate['child'].poll() is not None:thread=candidate;thread_note='OPTIONAL_THREAD_EXITED_DURING_SETUP'
                else:raise
        required=((docker,d,'metrics.jsonl','COLLECTED'),(host_child,h,'host-iostat.jsonl','RAW_COLLECTED_REVIEW_REQUIRED'))
        def first_row(path):
            if not path.exists():return False
            private_file(path,67108864)
            with path.open('rb') as f:row=f.readline(65537)
            need(len(row)<=65536,'FIRST_ROW64K')
            if not row.endswith(b'\n'):return False
            need(isinstance(json.loads(row),dict),'FIRST_ROW_JSON');return True
        def setup_gate():
            clock();need(inhibitor['child'].poll() is None,'IDLE_INHIBITOR_ENDED')
            for child,folder,name,_ in required:
                need(child['child'].poll() is None and not (folder/'summary.json').exists(),'REQUIRED_COLLECTOR_FAILED_SETUP_TRAFFIC_FORBIDDEN')
            return all(first_row(folder/name) for _,folder,name,_ in required)
        end=min(main_end,time.monotonic()+20)
        while not setup_gate():
            need(time.monotonic()<end,'FIRST_ROWS20_DEADLINE');time.sleep(.1)
        pins();need(not once.exists(),'V10_ONCE_ALREADY_EXISTS');need(setup_gate(),'FIRST_ROWS_REQUIRED')
        save(out/'setup-complete.json',{'first_rows_before_traffic':True,'required_collectors_alive_before_traffic':True,'no_required_summary_before_traffic':True,'setup_elapsed_seconds':time.monotonic()-started,'outputs':outputs})
        need(setup_gate(),'LAST_GATE_BEFORE_TRAFFIC')
        traffic=spawn('traffic',OUTER,['--execute-owned-qa','--manifest',c['manifest']['path'],'--manifest-sha256',c['manifest']['sha256'],'--binding',c['material_binding']['path'],'--binding-sha256',c['material_binding']['sha256']],stdout=None)
        def resource_state(child,folder,wanted):
            path=folder/'summary.json'
            if path.exists():need(json.loads(private_file(path,65536).read_bytes())['status']==wanted,'REQUIRED_RESOURCE_COLLECTION_FAILED')
            if child['child'].poll() is not None:need(child['child'].returncode==0 and path.exists(),'REQUIRED_RESOURCE_EXIT_WITHOUT_FINAL')
        while traffic['child'].poll() is None:
            clock();need(inhibitor['child'].poll() is None,'IDLE_INHIBITOR_ENDED')
            for child,folder,_,wanted in required:resource_state(child,folder,wanted)
            time.sleep(.5)
        need(traffic['child'].returncode==0,'TRAFFIC_FAILED_EVIDENCE_RETAINED')
        while any(child['child'].poll() is None for child,_,_,_ in required):
            clock();need(inhibitor['child'].poll() is None,'IDLE_INHIBITOR_ENDED')
            for child,folder,_,wanted in required:resource_state(child,folder,wanted)
            time.sleep(.5)
        for child,folder,_,wanted in required:resource_state(child,folder,wanted)
        if thread is not None:
            thread_note='OPTIONAL_THREAD_RUNNING_AT_REQUIRED_FINALS_SIGINT_PARTIAL' if thread['child'].poll() is None else ('OPTIONAL_THREAD_EXIT0_REVIEW_REQUIRED' if thread['child'].returncode==0 else 'OPTIONAL_THREAD_NONZERO_DIAGNOSTIC')
        pins();clock();result=0
    except BaseException as error:
        failure=str(error) if isinstance(error,(ValueError,RuntimeError)) else type(error).__name__
    finally:
        signal.signal(signal.SIGINT,signal.SIG_IGN);signal.signal(signal.SIGTERM,signal.SIG_IGN)
        cleanup_mono,cleanup_wall=time.monotonic(),time.time()
        cleanup_end=min(whole_end,cleanup_mono+CLEANUP_SECONDS);cleanup_wall_end=min(whole_wall_end,cleanup_wall+CLEANUP_SECONDS)
        workers=[x for x in children if x['kind']!='inhibitor']
        for item in reversed(workers):
            if item['child'].poll() is None:
                try:stop(item)
                except Exception:manual.append({'kind':item['kind'],'pid':item['pid'],'reason':'IDENTITY_OR_SOURCE_UNVERIFIED_NO_SIGNAL'})
        while any(x['child'].poll() is None for x in workers) and time.monotonic()<cleanup_end and time.time()<cleanup_wall_end and abs((time.time()-wall)-(time.monotonic()-started))<=5:time.sleep(.2)
        # Inhibitor остаётся до конца child cleanup; только audited SIGINT, без SIGTERM/KILL.
        if inhibitor is None:inhibitor=next((x for x in children if x['kind']=='inhibitor'),None)
        if inhibitor is not None and inhibitor['child'].poll() is None:
            try:stop(inhibitor)
            except Exception:manual.append({'kind':'inhibitor','pid':inhibitor['pid'],'reason':'IDENTITY_OR_SOURCE_UNVERIFIED_NO_SIGNAL_RELEASE_ON_OWN_PHASE_EXIT'})
            inhibitor_end=min(cleanup_end,time.monotonic()+5);inhibitor_wall_end=min(cleanup_wall_end,time.time()+5)
            while inhibitor['child'].poll() is None and time.monotonic()<inhibitor_end and time.time()<inhibitor_wall_end and abs((time.time()-wall)-(time.monotonic()-started))<=5:time.sleep(.1)
        remaining=[{'kind':x['kind'],'pid':x['pid']} for x in children if x['child'].poll() is None]
        if remaining or manual:result=1;failure=(failure+';' if failure else '')+'OWN_CHILDREN_REQUIRE_ROOT_MANUAL_REVIEW'
        finished_mono,finished_wall=time.monotonic(),time.time();final_gap=abs((finished_wall-wall)-(finished_mono-started));max_clock_gap=max(max_clock_gap,final_gap)
        if not all(math.isfinite(x) for x in (finished_mono,finished_wall,final_gap)) or finished_mono<last_mono or final_gap>5:
            result=1;failure=(failure+';' if failure else '')+'FINAL_HOST_CLOCK_AUDIT_FAILED'
        if finished_mono>whole_end or finished_wall>whole_wall_end or finished_mono-cleanup_mono>CLEANUP_SECONDS or finished_wall-cleanup_wall>CLEANUP_SECONDS:
            result=1;failure=(failure+';' if failure else '')+'FINAL_BOTH_CLOCK_DEADLINE_FAILED'
        summary={'status':'ATOMIC_PHASE_COMPLETE_REVIEW_REQUIRED' if result==0 else 'FAILED_OR_UNVERIFIED','failure':failure,'exit_code':result,'elapsed_monotonic_seconds':time.monotonic()-started,'elapsed_wall_seconds':time.time()-wall,'max_observed_wall_monotonic_gap_seconds':max_clock_gap,'outputs':outputs,'children':[record(x) for x in children],'manual_root_cleanup':manual,'remaining_owned_pids':remaining,'optional_thread_diagnostic':thread_note,'required_resource_profile_verdict_separate':True,'game50_or_T3_PASS':False}
        if out is not None:
            try:save(out/'summary.json',summary)
            except Exception:result=1;failure=(failure+';' if failure else '')+'SUMMARY_WRITE_FAILED'
    print(json.dumps({'phase_output':str(out) if out else None,'exit_code':result,'failure':failure,'remaining_owned_pids':remaining,'manual_root_cleanup':manual}));return result

if __name__=='__main__':raise SystemExit(main())
