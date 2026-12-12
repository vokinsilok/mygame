"""Запускает own loopback SFU и реальные A/B/C пробы без микрофона."""
from __future__ import annotations
import asyncio,base64,contextlib,hashlib,hmac,http.client,json,os,secrets,signal,subprocess,time
from pathlib import Path
ROOT=Path(__file__).resolve().parent
PYTHON=str(ROOT/'venv/bin/python')

class Experiment:
    def __init__(self) -> None:
        self.key='voice-rnd-'+secrets.token_hex(6);self.secret=secrets.token_hex(32)
        self.peers={};self.pending={};self.counter=0;self.tasks=[];self.server=None;self.logs=[]
        self.phase='init';self.runid=str(int(time.time()));self.room='';self.results=[]
        self.events=(ROOT/'evidence/controller-events.jsonl').open('a');self.tokens={};self.claims={}
    def emit(self,event: str,**data) -> None:
        def redact(value):
            if isinstance(value,dict):return {k:('[REDACTED]' if k in ['turn_password','turnPassword','token','access_token'] else redact(v)) for k,v in value.items()}
            if isinstance(value,list):return [redact(v) for v in value]
            return value
        row=redact({'event':event,'phase':self.phase,'monotonic_ns':time.monotonic_ns(),**data})
        self.events.write(json.dumps(row)+'\n');self.events.flush();print(json.dumps(row),flush=True)
    def jwt(self,identity: str,room: str,subscribe: bool=True,admin: bool=False,ttl: int=30,issued_ago: int=0) -> str:
        now=int(time.time())-issued_ago;grant={'room':room,'roomAdmin':admin,'roomCreate':admin,'roomJoin':not admin,'canPublish':True,'canSubscribe':subscribe,'canPublishData':False,'canUpdateOwnMetadata':False}
        claims={'iss':self.key,'sub':identity,'nbf':now-1,'exp':now+ttl,'video':grant}
        encode=lambda d:base64.urlsafe_b64encode(json.dumps(d,separators=(',',':')).encode()).rstrip(b'=')
        message=encode({'alg':'HS256','typ':'JWT'})+b'.'+encode(claims)
        token=(message+b'.'+base64.urlsafe_b64encode(hmac.new(self.secret.encode(),message,hashlib.sha256).digest()).rstrip(b'=')).decode()
        if not admin:self.claims[token]={'exp':claims['exp'],'identity':identity,'room':room}
        return token
    def api(self,method: str,body: dict,untrusted_token: str|None=None) -> dict:
        conn=http.client.HTTPConnection('127.0.0.1',19780,timeout=3)
        t=time.monotonic_ns()
        try:
            conn.request('POST','/twirp/livekit.RoomService/'+method,body=json.dumps(body),headers={'Authorization':'Bearer '+(untrusted_token or self.jwt('controller',body.get('room',body.get('name',self.room)),admin=True,ttl=60)),'Content-Type':'application/json'})
            response=conn.getresponse();raw=response.read();result=json.loads(raw) if raw else {};status=response.status
            self.emit('api',method=method,request=body,status=status,response=result,t_request=t,t_ack=time.monotonic_ns())
            return {'status':status,'body':result,'t_request':t,'t_ack':time.monotonic_ns()}
        finally:conn.close()
    async def read_peer(self,who: str,proc) -> None:
        while line:=await proc.stdout.readline():
            try:data=json.loads(line)
            except json.JSONDecodeError:continue
            if data.get('event')=='reply':
                future=self.pending.pop((who,data['id']),None)
                if future and not future.done():future.set_result(data)
    async def cmd(self,who: str,op: str,**kw) -> dict:
        self.counter+=1;ident=self.counter;future=asyncio.get_running_loop().create_future();self.pending[(who,ident)]=future
        proc=self.peers[who];proc.stdin.write((json.dumps({'id':ident,'op':op,**kw})+'\n').encode());await proc.stdin.drain()
        result=await asyncio.wait_for(future,15)
        self.emit('command_result',identity=who,operation=op,result=result)
        return result
    async def phase_set(self,name: str) -> None:
        self.phase=name;self.emit('phase_start');await asyncio.gather(*(self.cmd(w,'phase',name=name) for w in self.peers))
    async def attack(self,duration: float,who: str='C') -> None:
        end=time.monotonic()+duration
        while time.monotonic()<end:
            await self.cmd(who,'subscribe');await asyncio.sleep(.5)
    async def summary(self) -> dict:
        return {who:(await self.cmd(who,'summary')) for who in self.peers}
    @staticmethod
    def matches(summary: dict,receiver: str,publisher: str) -> int:
        return sum(c['matches'] for c in summary.get(receiver,{}).get('result',{}).get('counts',{}).values() if c['publisher']==publisher)
    async def fresh(self,label: str,subscribe: bool=True) -> dict:
        old=self.room
        for who in self.peers:await self.cmd(who,'disconnect')
        if old:self.api('DeleteRoom',{'room':old})
        self.room=f'v01-zone:{self.runid}:{label}'
        create=self.api('CreateRoom',{'name':self.room,'empty_timeout':30,'max_participants':3});assert create['status']==200,create
        connected={}
        for who in self.peers:
            token=self.jwt(who,self.room,subscribe);self.tokens[who]=token
            connected[who]=await self.cmd(who,'connect',token=token,auto_subscribe=subscribe)
            if not connected[who]['ok']:
                if subscribe:raise RuntimeError('CONNECT_FAILED_'+who)
                break
        return connected
    async def startup(self) -> None:
        config=ROOT/'secrets/server.yaml'
        config.write_text('port: 19780\nbind_addresses: [127.0.0.1]\nrtc:\n  tcp_port: 0\n  udp_port: 19782\n  port_range_start: 0\n  port_range_end: 0\n  node_ip: 127.0.0.1\n  use_external_ip: false\n  enable_loopback_candidate: true\n  interfaces:\n    includes: [lo0]\n  ips:\n    includes: [127.0.0.1/32]\n  stun_servers: [127.0.0.1:9]\nturn:\n  enabled: false\nlogging:\n  level: warn\nkeys:\n  '+self.key+': '+self.secret+'\n');config.chmod(0o600)
        log=(ROOT/'evidence/server.log').open('w');self.logs.append(log)
        env=os.environ.copy();env.update(GOMAXPROCS='2',GOMEMLIMIT='1536MiB')
        self.server=await asyncio.create_subprocess_exec('/usr/bin/nice','-n','15',str(ROOT/'bin/livekit-server'),'--config',str(config),stdout=log,stderr=log,env=env)
        for attempt in range(10):
            await asyncio.sleep(.5)
            if self.server.returncode is not None:raise RuntimeError('SERVER_EXITED')
            try:r=self.api('CreateRoom',{'name':'v01-zone:'+self.runid+':readiness','empty_timeout':1})
            except OSError:continue
            if r['status']==200:break
        else:raise RuntimeError('READINESS_TIMEOUT')
        bind=subprocess.run(['/usr/sbin/lsof','-nP','-a','-p',str(self.server.pid),'-i'],capture_output=True,text=True)
        (ROOT/'evidence/server-bind.txt').write_text(bind.stdout+bind.stderr)
        if any(('*:' in line or '[::]:' in line) for line in bind.stdout.splitlines()):raise RuntimeError('NON_LOOPBACK_BIND')
        for who in ['A','B','C']:
            f=(ROOT/'evidence'/f'peer-{who}.stderr.log').open('w');self.logs.append(f)
            proc=await asyncio.create_subprocess_exec(PYTHON,str(ROOT/'peer.py'),who,stdin=asyncio.subprocess.PIPE,stdout=asyncio.subprocess.PIPE,stderr=f)
            self.peers[who]=proc;self.tasks.append(asyncio.create_task(self.read_peer(who,proc)))
    async def execute(self) -> None:
        await self.startup();await self.phase_set('S0');await self.fresh('S0');await asyncio.sleep(5)
        summary=await self.summary();positive=all(self.matches(summary,x,y)>20 for x,y in [('A','B'),('B','A'),('C','A'),('C','B')])
        self.results.append({'phase':'S0','positive_pcm':positive,'summary':summary});self.emit('S0_positive',positive=positive)
        if not positive:raise RuntimeError('POSITIVE_PCM_REQUIRED')
        await self.phase_set('S1');initial=await self.fresh('S1',False)
        self.results.append({'phase':'S1-join-false','connections':initial,'status':'inconclusive_if_no_publisher'})
        await self.phase_set('S1b-revoke-before-admin');connected=await self.fresh('S1b',True)
        for who in self.peers:self.api('UpdateParticipant',{'room':self.room,'identity':who,'permission':{'can_publish':True,'can_subscribe':False,'can_publish_data':False,'can_update_metadata':False}})
        await asyncio.sleep(2);h1_baseline=await self.summary()
        a=connected['A']['result']['sid'];b=connected['B']['result']['sid']
        self.api('UpdateSubscriptions',{'room':self.room,'identity':'A','track_sids':[b],'subscribe':True})
        self.api('UpdateSubscriptions',{'room':self.room,'identity':'B','track_sids':[a],'subscribe':True})
        await asyncio.sleep(10);summary=await self.summary();ab=self.matches(summary,'A','B')>self.matches(h1_baseline,'A','B')+20 and self.matches(summary,'B','A')>self.matches(h1_baseline,'B','A')+20
        self.results.append({'phase':'S1b','h1_functional_positive':ab,'baseline':h1_baseline,'summary':summary});self.emit('H1_FUNCTIONAL',ab_media=ab)
        await self.phase_set('S2');await self.attack(5)
        metadata=await self.cmd('C','metadata');self.api('ListParticipants',{'room':self.room});before=await self.summary();token=self.jwt('C',self.room,False)
        reconnect=await self.cmd('C','connect',token=token,auto_subscribe=True);await self.attack(5);after=await self.summary()
        self.results.append({'phase':'S2','metadata':metadata,'before_reconnect':before,'reconnect':reconnect,'after_reconnect':after,'negative_transport_oracle':'room.get_rtc_stats subscriber_stats plus PCM; exact join-false reconnect timed out'})
        await self.phase_set('S3');await self.fresh('S3');await asyncio.sleep(3);before=await self.summary()
        sids=[v['result']['sid'] for w,v in (await self.published()).items() if w!='C']
        self.api('UpdateSubscriptions',{'room':self.room,'identity':'C','track_sids':sids,'subscribe':False});await asyncio.sleep(1)
        baseline=await self.summary();await self.attack(5);after=await self.summary()
        self.results.append({'phase':'S3','before':before,'baseline':baseline,'after':after,'resubscribe_recovered_pcm':self.matches(after,'C','A')>self.matches(baseline,'C','A')+20})
        for name in ['permission','unsubscribe','remove']:
            await self.phase_set('S4-'+name);conn=await self.fresh('S4-'+name);await asyncio.sleep(3);before=await self.summary();sid_a=conn['A']['result']['sid']
            if name=='permission':action=self.api('UpdateParticipant',{'room':self.room,'identity':'B','permission':{'can_publish':True,'can_subscribe':False,'can_publish_data':False,'can_update_metadata':False}})
            elif name=='unsubscribe':action=self.api('UpdateSubscriptions',{'room':self.room,'identity':'B','track_sids':[sid_a],'subscribe':False})
            else:action=self.api('RemoveParticipant',{'room':self.room,'identity':'B'})
            await self.attack(10,'B');after=await self.summary()
            self.results.append({'phase':'S4-'+name,'before':before,'after':after,'action':action})
            await self.phase_set('S5-'+name+'-replay');old=self.tokens['B'];replay=await self.cmd('B','connect',token=old,auto_subscribe=True);await asyncio.sleep(3);replay_summary=await self.summary()
            self.results.append({'phase':'S5-'+name+'-replay','replay':replay,'summary':replay_summary,'original_token_claims':self.claims[old]})
        await self.phase_set('S5-expiry');old=self.tokens['B'];await self.cmd('B','disconnect')
        wait=max(0,self.claims[old]['exp']+2-time.time());self.emit('expiry_wait',seconds=wait);await asyncio.sleep(wait)
        expired=await self.cmd('B','connect',token=old,auto_subscribe=True)
        altered=old.split('.');payload=json.loads(base64.urlsafe_b64decode(altered[1]+'='*(-len(altered[1])%4)));payload['sub']='A';payload['exp']=int(time.time())+30;altered[1]=base64.urlsafe_b64encode(json.dumps(payload).encode()).rstrip(b'=').decode()
        forged=await self.cmd('B','connect',token='.'.join(altered),auto_subscribe=True)
        expired_beyond_leeway=await self.cmd('B','connect',token=self.jwt('B',self.room,True,issued_ago=92),auto_subscribe=True)
        self.results.append({'phase':'S5-expiry','expired_at_plus_2s':expired,'expired_beyond_60s_leeway':expired_beyond_leeway,'forged_identity_A':forged})
        await self.phase_set('S6');isolation='v01-isolation:'+self.runid;self.api('CreateRoom',{'name':isolation,'max_participants':3,'empty_timeout':30})
        # Смена room claim без подписи проверяет scope tamper, а не valid cross-room join.
        good=self.jwt('C',self.room,True);parts=good.split('.');payload=json.loads(base64.urlsafe_b64decode(parts[1]+'='*(-len(parts[1])%4)));payload['video']['room']=isolation;parts[1]=base64.urlsafe_b64encode(json.dumps(payload).encode()).rstrip(b'=').decode()
        denied=await self.cmd('C','connect',token='.'.join(parts),auto_subscribe=True)
        isolation_token=self.jwt('C',isolation)
        valid=await self.cmd('C','connect',token=isolation_token,auto_subscribe=True)
        zone_tracks=await self.published();zone_a_sid=zone_tracks['A']['result']['sid']
        await self.cmd('B','connect',token=self.jwt('B',isolation),auto_subscribe=True)
        await asyncio.sleep(3)
        denied_admin=self.api('UpdateSubscriptions',{'room':isolation,'identity':'C','track_sids':[zone_a_sid],'subscribe':True},untrusted_token=isolation_token)
        denied_cross_admin=self.api('UpdateSubscriptions',{'room':self.room,'identity':'C','track_sids':[zone_a_sid],'subscribe':True},untrusted_token=isolation_token)
        await self.attack(3);summary=await self.summary()
        self.results.append({'phase':'S6','tampered_room_claim':denied,'valid_isolation_join':valid,'untrusted_isolation_subscription_to_zone_sid':denied_admin,'untrusted_zone_subscription':denied_cross_admin,'summary':summary,'known_zone_sid_attempt':'SDK exposes publications in current room only; raw cross-room SID injection not implemented'})
        self.api('DeleteRoom',{'room':isolation})
    async def published(self) -> dict:
        r=self.api('ListParticipants',{'room':self.room});out={}
        for p in r['body'].get('participants',[]):
            if p.get('tracks'):out[p['identity']]={'result':{'sid':p['tracks'][0]['sid']}}
        return out
    async def shutdown(self) -> None:
        for who,proc in self.peers.items():
            if proc.returncode is None:
                with contextlib.suppress(Exception):await asyncio.wait_for(self.cmd(who,'shutdown'),7)
                try:await asyncio.wait_for(proc.wait(),5)
                except asyncio.TimeoutError:proc.terminate();await proc.wait()
        for task in self.tasks:task.cancel()
        await asyncio.gather(*self.tasks,return_exceptions=True)
        if self.server and self.server.returncode is None:
            self.server.terminate()
            try:await asyncio.wait_for(self.server.wait(),10)
            except asyncio.TimeoutError:self.server.kill();await self.server.wait()
        for f in self.logs:f.close()
        # Только собственные ephemeral secrets; evidence остаётся без JWT.
        (ROOT/'secrets/server.yaml').unlink(missing_ok=True)
        self.emit('shutdown_complete',peers={w:p.returncode for w,p in self.peers.items()},server_returncode=self.server.returncode if self.server else None)
    async def run(self) -> None:
        error=None
        try:await self.execute()
        except Exception as exc:error={'type':type(exc).__name__,'message':str(exc)};self.emit('experiment_error',**error)
        finally:
            await self.shutdown()
            (ROOT/'evidence/results.json').write_text(json.dumps({'run_id':self.runid,'results':self.results,'error':error,'production_provider_selected':False},indent=2)+'\n');self.events.close()
        if error:raise SystemExit(1)
if __name__=='__main__':asyncio.run(Experiment().run())
