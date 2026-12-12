"""Проверка настоящего NativeClient.stop с управляемыми HTTP/часами, без ctor/сети."""
from pathlib import Path
from types import SimpleNamespace
import asyncio,hashlib,importlib.util,json,os,sys
sys.dont_write_bytecode=True
D=Path(__file__).resolve().parent
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
source=D/'gameplay-probe-lease-confirmation.py'
assert sha(source)=='9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b'
spec=importlib.util.spec_from_file_location('offline_cleanup_sdk',source);sdk=importlib.util.module_from_spec(spec);spec.loader.exec_module(sdk)
lease={'account_id':'offline-account','server_id':'offline-server','session_id':'offline-session','generation':4}
def state(value,**kw):return dict(lease,state=value,**kw)
async def case(name,replies,confirmed,checks,error=False,mismatch=False,have_lease=True):
    clock=SimpleNamespace(now=100.)
    async def pause(seconds):assert 0<seconds<=1;clock.now+=seconds
    sdk.time=SimpleNamespace(monotonic=lambda:clock.now)
    sdk.asyncio=SimpleNamespace(wait_for=asyncio.wait_for,sleep=pause,gather=asyncio.gather)
    a=sdk.NativeClient.__new__(sdk.NativeClient);a.proc=None;a.reader=None;a.lease=lease if have_lease else None;a.token='offline';a.metrics={'lease_cleanup_confirmed':False};calls=[];pending=list(replies)
    async def http(path,body=None):
        calls.append(path)
        if path=='sessions/current':
            value=pending.pop(0)
            if isinstance(value,Exception):raise value
            return value
        if path=='sessions/revoke':assert body=={'session_id':lease['session_id'],'generation':4}
        else:assert path=='logout' and body=={}
    a.http=http
    await a.stop()
    assert a.metrics['lease_cleanup_confirmed'] is confirmed
    assert calls.count('sessions/revoke')==int(have_lease) and calls.count('logout')==1
    assert calls.count('sessions/current')==checks and checks<=5
    assert bool(a.metrics.get('cleanup_error'))==error and bool(a.metrics.get('lease_cleanup_identity_mismatch'))==mismatch
    assert clock.now-100<=5
    return {'case':name,'confirmed':confirmed,'current_calls':checks,'revoke_calls':int(have_lease),'elapsed_virtual_seconds':clock.now-100,'metrics':a.metrics}
async def main():
    r=[]
    r.append(await case('stopped_immediate',[state('stopped')],True,1))
    r.append(await case('async_revoking_then_stopped',[state('revoking'),state('revoking'),state('stopped')],True,3))
    r.append(await case('bounded_unconfirmed',[state('revoking')]*5,False,5))
    for field in lease:
        wrong=state('stopped');wrong[field]=5 if field=='generation' else 'other'
        r.append(await case('reject_other_'+field,[wrong],False,1,mismatch=True))
    r.append(await case('no_current_lease',[None],True,1))
    r.append(await case('read_timeout_stays_false',[TimeoutError()],False,1,error=True))
    r.append(await case('no_issued_lease',[],False,0,have_lease=False))
    return r
result=asyncio.run(main());assert sha(source)=='9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b'
out=D/'offline-cleanup-result-r1.json';fd=os.open(out,os.O_CREAT|os.O_EXCL|os.O_WRONLY|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as f:json.dump({'status':'OFFLINE_CLEANUP_REGRESSION_PASS','checks':result,'sdk_sha256':sha(source),'runner_sha256':sha(Path(__file__)),'ctor_network_SQL_native_or_capacity_check':False},f,ensure_ascii=False,indent=2);f.write('\n')
print(json.dumps({'checks':len(result),'sha256':sha(out),'output':str(out)}))
