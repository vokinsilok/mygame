"""P2: actual callback + accepted stop + real SDK.stop; controlled HTTP, без native/SQL."""
from pathlib import Path
from types import SimpleNamespace
import ast,asyncio,hashlib,importlib.util,json,os,sys
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent
SOURCE=D/'run-mini-r3-startup30-v2.py';FACTORY=R/'work/s3-t3-load/native-first-response30-staged/bind-startup30.py';SDK=R/'work/s3-t3-load/lease-confirmation-v12-staged/gameplay-probe-lease-confirmation.py'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
pins={SOURCE:'a1308c9e9fbad8d1c1d573473094abbbb50446835559cde6a4246b50136996c4',FACTORY:'b758431c5175e355c6a707302405424717dde38e5c7236f2941a12e4d53f6b57',SDK:'9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b'}
assert all(sha(p)==h for p,h in pins.items())
def module(name,p):
    s=importlib.util.spec_from_file_location(name,p);m=importlib.util.module_from_spec(s);s.loader.exec_module(m);return m
sdk=module('offline_real_sdk_cleanup',SDK);factory=module('offline_accepted_startup_factory',FACTORY);tree=ast.parse(SOURCE.read_text());callback=next(x for x in ast.walk(tree) if isinstance(x,ast.FunctionDef) and x.name=='startup_note')
post=next(x for x in ast.walk(tree) if isinstance(x,ast.If) and any(isinstance(t,ast.Assign) and any(isinstance(k,ast.Name) and k.id=='failure' for k in t.targets) for t in x.body) and 'MINI_STARTUP_OBSERVER_FAILED' in ast.unparse(x))
async def case(mode):
    events={0:[{}]*2048} if mode=='event_bound' else {};writes=[]
    def write(path,value):
        assert len(json.dumps(value).encode())<=600*1024
        if mode=='early_write_error' or (mode=='stop_end_write_error' and value['events'][-1]['kind']=='stop-end'):raise OSError('CONTROLLED_LOCAL_WRITE_REFUSAL')
        writes.append(str(path))
    scope={'time':SimpleNamespace(monotonic=lambda:100.),'t0':0.,'n':SimpleNamespace(write_private=write),'out':Path('/offline-not-written'),'account_ordinals':{'offline':0},'startup_events':events,'startup_flushed':{}}
    exec(compile(ast.Module(body=[callback],type_ignores=[]),str(SOURCE),'exec'),scope)
    cls=factory.bind(sdk,scope['startup_note']);c=cls(SimpleNamespace(),{},Path('/offline-not-written'),{},'offline');c.metrics['native_exit_code']='NOT_CALLED';c.token='offline';c.lease={'account_id':'offline','server_id':'offline-world','session_id':'offline-session','generation':1};calls=[]
    async def http(path,body=None):
        calls.append(path)
        if path=='sessions/revoke':assert body=={'session_id':'offline-session','generation':1}
        elif path=='sessions/current':return dict(c.lease,state='stopped')
        else:assert path=='logout' and body=={}
    c.http=http
    await c.stop()
    assert c.stopping and c.metrics['native_exit_code'] is None and c.metrics['lease_cleanup_confirmed'] is True
    assert calls==['sessions/revoke','sessions/current','logout']
    assert c.metrics['startup_observer_failed'] is True
    assert c.metrics['startup_observer_error_type']==('AssertionError' if mode=='event_bound' else 'OSError')
    assert len(events[0])<=2048
    final={'actors':[SimpleNamespace(client=c)],'failure':None}
    exec(compile(ast.Module(body=[post],type_ignores=[]),str(SOURCE),'exec'),final)
    assert final['failure']=='MINI_STARTUP_OBSERVER_FAILED'
    return {'case':mode,'real_sdk_stop_reached':True,'controlled_http_calls':calls,'event_count':len(events[0]),'error_type':c.metrics['startup_observer_error_type'],'postcleanup_marks_run_failed':True}
async def main():return [await case(x) for x in ('early_write_error','event_bound','stop_end_write_error')]
results=asyncio.run(main());assert all(sha(p)==h for p,h in pins.items())
out=D/'offline-observer-cleanup-result-r1.json';fd=os.open(out,os.O_CREAT|os.O_EXCL|os.O_WRONLY|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump({'status':'OFFLINE_OBSERVER_P2_CLEANUP_REGRESSION_PASS','source_pins':{str(p):h for p,h in pins.items()},'runner_sha256':sha(Path(__file__)),'cases':results,'ctor_native_network_SQL_or_real_session_actions':False},f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'checks':len(results),'output':str(out),'sha256':sha(out)}))
