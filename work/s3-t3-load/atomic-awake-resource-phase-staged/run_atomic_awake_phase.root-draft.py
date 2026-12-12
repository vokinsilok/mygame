"""Один явный QA-прогон: ранний idle inhibitor, атомарная подготовка collectors, gated traffic."""
from pathlib import Path
import hashlib,json,os,re,shlex,signal,subprocess,sys,time,uuid

ROOT=Path('/Users/vokinsilok/DevGame')
MAIN_SECONDS=1380
CLEANUP_SECONDS=180

def need(ok,code):
    if not ok:raise ValueError(code)

def sha(path):
    p=Path(path)
    need(p.is_absolute() and not any(q.is_symlink() for q in (p,*p.parents)), 'ABSOLUTE_NO_SYMLINK')
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()

def read(ref):
    p=Path(ref['path']);need(p.stat().st_size<=1048576 and sha(p)==ref['sha256'],'EXACT_INPUT_PIN')
    return json.loads(p.read_bytes())

def ref(path):return {'path':str(path),'sha256':sha(path)}

def save(path,value):
    wire=(json.dumps(value,ensure_ascii=False,allow_nan=False,indent=2)+'\n').encode()
    need(len(wire)<=65536,'AUDIT64K')
    fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(wire)

def identity(pid,argv):
    q=subprocess.run(['ps','-ww','-p',str(pid),'-o','lstart=','-o','command='],capture_output=True,text=True,timeout=3)
    need(q.returncode==0 and len(q.stdout)<=32768,'OWN_PROCESS_ALIVE')
    parts=q.stdout.strip().split(None,5);need(len(parts)==6,'OWN_PROCESS_FIELDS')
    words=shlex.split(parts[5]);need(len(words)==len(argv) and words[1:]==argv[1:] and Path(words[0]).resolve()==Path(argv[0]).resolve(),'OWN_PROCESS_ARGS')
    return {'pid':pid,'lstart':' '.join(parts[:5]),'argv':words}

def main():
    need(len(sys.argv)==3,'EXACT_CONFIG_SHA')
    config_ref={'path':sys.argv[1],'sha256':sys.argv[2]};c=read(config_ref)
    need(c['purpose']=='ROOT_ONE_AWAKE50_ATOMIC_RESOURCES_V1' and c['source_review_accepted'] is True,'REVIEWED_ROOT_CONFIG')
    material=read(c['material_binding']);runtime_ref=material['runtime'];runtime=read(runtime_ref)
    need(runtime['run']=='t3-load-meshy-r1' and runtime['profile']=='s3.0.0-dev' and runtime['protocol_revision']==204,'ONLY_OWN_AWAKE50')
    private=ROOT/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
    need(Path(config_ref['path']).parent==private and Path(runtime_ref['path']).parent==private.parent,'OWN_EXPLICIT_PATHS')
    need(private.stat().st_mode&0o777==0o700 and private.stat().st_uid==os.getuid(),'OWN_PRIVATE700')
    need(c['seconds']==1320 and c['host_binding_purpose']=='devgame-s3-canonical40-host-resource-v1','FIXED_RESOURCE_WINDOW')
    refs=[config_ref,c['outer'],c['manifest'],c['material_binding'],c['docker_source'],c['host_source'],c['host_binding_template'],c['thread_source'],c['thread_binding'],runtime_ref]
    started,wall=time.monotonic(),time.time();main_end=started+MAIN_SECONDS;whole_end=started+MAIN_SECONDS+CLEANUP_SECONDS
    wall_end=wall+MAIN_SECONDS+CLEANUP_SECONDS
    inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(os.getpid())])
    children=[];traffic=None;failure=None;result=1;out=private/('atomic-awake-'+uuid.uuid4().hex);out.mkdir(mode=0o700)
    outputs={};thread_failure=None
    def clock():
        now=time.monotonic();current=time.time()
        need(now>=started and abs((current-wall)-(now-started))<=5,'WALL_CLOCK_JUMP')
        need(now<main_end and current<wall+MAIN_SECONDS,'MAIN1380_DEADLINE')
    def pins():
        for value in refs:need(sha(value['path'])==value['sha256'],'INPUT_DRIFT')
    def spawn(kind,source,args,stdout=subprocess.DEVNULL):
        need(sha(source['path'])==source['sha256'],'CHILD_SOURCE_DRIFT')
        argv=[sys.executable,source['path'],*args]
        p=subprocess.Popen(argv,stdout=stdout,stderr=subprocess.DEVNULL)
        item={'kind':kind,'child':p,'source':source,'argv':argv,'identity':None}
        children.append(item)
        item['identity']=identity(p.pid,argv)
        save(out/(kind+'-owned.json'),{k:v for k,v in item.items() if k!='child'})
        return item
    def discover(kind,before,expected,field):
        end=min(main_end,time.monotonic()+20)
        while time.monotonic()<end:
            clock();need(field['child'].poll() is None,'COLLECTOR_EXITED_DURING_SETUP')
            entries=list(private.iterdir());need(len(entries)<=4096,'PRIVATE_ENTRY_BOUND')
            dirs=[p for p in entries if p.name.startswith(kind+'-') and p.name not in before]
            need(len(dirs)<=1,'AMBIGUOUS_NEW_COLLECTOR')
            if dirs and (dirs[0]/'binding.json').exists():
                d=dirs[0];need(re.fullmatch(re.escape(kind)+'-[0-9a-f]{32}',d.name) is not None and d.is_dir() and not d.is_symlink() and d.stat().st_mode&0o777==0o700,'OWN_COLLECTOR_DIR')
                b=d/'binding.json';need(b.stat().st_mode&0o777==0o600 and b.stat().st_uid==os.getuid() and b.stat().st_nlink==1 and b.stat().st_size<=65536,'OWN_COLLECTOR_BINDING')
                value=json.loads(b.read_bytes());need(expected(value),'EXACT_NEW_COLLECTOR_BINDING');return d
            time.sleep(.1)
        raise ValueError('COLLECTOR_DISCOVERY20_DEADLINE')
    def stop(item):
        p=item['child']
        if p.poll() is not None:return
        need(sha(item['source']['path'])==item['source']['sha256'] and identity(p.pid,item['argv'])==item['identity'],'OWN_IDENTITY_BEFORE_SIGNAL')
        p.send_signal(signal.SIGINT)
    def interrupted(*_):raise RuntimeError('OWN_PHASE_INTERRUPTED')
    signal.signal(signal.SIGINT,interrupted);signal.signal(signal.SIGTERM,interrupted)
    try:
        pins();save(out/'phase-owned.json',{'pid':os.getpid(),'caffeinate_pid':inhibitor.pid,'started_unix_seconds':wall,'started_monotonic':started,'main_deadline_seconds':MAIN_SECONDS,'cleanup_max_seconds':CLEANUP_SECONDS,'both_wall_and_monotonic_deadlines':True,'only_idle_inhibition':True,'caffeinate_target_only_own_phase_pid':True,'config':config_ref})
        before={kind:{p.name for p in private.glob(kind+'-*')} for kind in ('dockerstats','host-resource','threadcpu')}
        docker=spawn('docker',c['docker_source'],['--execute-owned-qa','--runtime',runtime_ref['path'],'--runtime-sha256',runtime_ref['sha256'],'--game-assembly-sha256',c['game_assembly_sha256'],'--seconds','1320'])
        d=discover('dockerstats',before['dockerstats'],lambda b:b['runtime_sha256']==runtime_ref['sha256'] and b['game_assembly_sha256']==c['game_assembly_sha256'] and b['seconds']==1320,docker);outputs['docker']=str(d)
        host=read(c['host_binding_template']);need(host['runtime']==runtime_ref and host['collector_sha256']==c['host_source']['sha256'] and host['seconds']==1320 and host['phase']=='awake' and host['purpose']==c['host_binding_purpose'],'EXACT_HOST_TEMPLATE')
        host['docker_observer_binding']=ref(d/'binding.json');host_path=private/('atomic-awake-host-binding-'+uuid.uuid4().hex+'.json');save(host_path,host)
        host_child=spawn('host',c['host_source'],['--execute-owned-readonly','--binding',str(host_path),'--binding-sha256',sha(host_path)])
        h=discover('host-resource',before['host-resource'],lambda b:b==host,host_child);outputs['host']=str(h)
        thread_binding=read(c['thread_binding']);need(thread_binding['runtime']==runtime_ref and thread_binding['seconds']==1320,'EXACT_OPTIONAL_THREAD_BINDING')
        thread=spawn('thread',c['thread_source'],['--execute-owned-qa','--binding',c['thread_binding']['path'],'--binding-sha256',c['thread_binding']['sha256']])
        end=min(main_end,time.monotonic()+20)
        while not ((d/'metrics.jsonl').exists() and (d/'metrics.jsonl').stat().st_size>0 and (h/'host-iostat.jsonl').exists() and (h/'host-iostat.jsonl').stat().st_size>0):
            clock();need(time.monotonic()<end,'FIRST_ROWS20_DEADLINE');need(all(x['child'].poll() is None for x in (docker,host_child)),'REQUIRED_COLLECTOR_ENDED_BEFORE_TRAFFIC');time.sleep(.1)
        for x,folder in ((docker,d),(host_child,h)):
            need(x['child'].poll() is None and not (folder/'summary.json').exists(),'REQUIRED_COLLECTOR_FAILED_SETUP_TRAFFIC_FORBIDDEN')
        pins();clock();save(out/'setup-complete.json',{'first_rows_before_traffic':True,'required_collectors_alive_before_traffic':True,'setup_elapsed_seconds':time.monotonic()-started,'outputs':outputs})
        traffic=spawn('traffic',c['outer'],['--execute-owned-qa','--manifest',c['manifest']['path'],'--manifest-sha256',c['manifest']['sha256'],'--binding',c['material_binding']['path'],'--binding-sha256',c['material_binding']['sha256']],stdout=None)
        while traffic['child'].poll() is None:
            clock()
            for child,folder,wanted in ((docker,d,'COLLECTED'),(host_child,h,'RAW_COLLECTED_REVIEW_REQUIRED')):
                if child['child'].poll() is not None:need((folder/'summary.json').exists() and json.loads((folder/'summary.json').read_bytes())['status']==wanted,'REQUIRED_RESOURCE_COLLECTION_FAILED')
            time.sleep(.5)
        need(traffic['child'].returncode==0,'TRAFFIC_FAILED_EVIDENCE_RETAINED')
        for child,folder,wanted in ((docker,d,'COLLECTED'),(host_child,h,'RAW_COLLECTED_REVIEW_REQUIRED')):
            while child['child'].poll() is None:clock();time.sleep(.5)
            need(child['child'].returncode==0 and (folder/'summary.json').exists() and json.loads((folder/'summary.json').read_bytes())['status']==wanted,'REQUIRED_RESOURCE_COLLECTION_FAILED')
        while thread['child'].poll() is None:clock();time.sleep(.5)
        thread_failure=thread['child'].returncode if thread['child'].returncode else None
        pins();result=0
    except BaseException as error:
        failure=str(error) if isinstance(error,(ValueError,RuntimeError)) else type(error).__name__
    finally:
        signal.signal(signal.SIGINT,signal.SIG_IGN);signal.signal(signal.SIGTERM,signal.SIG_IGN)
        if result:
            for item in reversed(children):
                try:stop(item)
                except Exception:failure=(failure or '')+';OWN_CHILD_MANUAL_CLEANUP_REQUIRED'
            while any(x['child'].poll() is None for x in children) and time.monotonic()<whole_end and time.time()<wall_end:time.sleep(.2)
        remaining=[x['kind'] for x in children if x['child'].poll() is None]
        if remaining:result=1;failure=(failure or '')+';OWN_CHILDREN_STILL_RUNNING_REQUIRES_ROOT'
        if inhibitor.poll() is None:inhibitor.terminate();inhibitor.wait(timeout=5)
        save(out/'summary.json',{'status':'ATOMIC_PHASE_COMPLETE_REVIEW_REQUIRED' if result==0 else 'FAILED_OR_UNVERIFIED','failure':failure,'exit_code':result,'elapsed_monotonic_seconds':time.monotonic()-started,'elapsed_wall_seconds':time.time()-wall,'outputs':outputs,'children':[{k:v for k,v in x.items() if k!='child'}|{'exit_code':x['child'].returncode} for x in children],'manual_root_cleanup_kinds':remaining,'optional_thread_exit_failure':thread_failure,'required_resource_profile_verdict_separate':True,'game50_or_T3_PASS':False})
    print(json.dumps({'phase_output':str(out),'exit_code':result,'failure':failure}));return result

if __name__=='__main__':raise SystemExit(main())
