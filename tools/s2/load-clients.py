#!/usr/bin/env python3
"""Реальные локальные Unity клиенты; только TEST_ONLY, без хранения stdout/секретов в отчёте."""
import argparse, re, stat, asyncio, base64, hashlib, json, math, os, pathlib, secrets, signal, time, urllib.request, urllib.parse

def api(base, path, token=None, body=None):
    headers={'Content-Type':'application/json'}
    if token: headers['Authorization']='Bearer '+token
    request=urllib.request.Request(base+(path if path.startswith('/') else '/s1/v1/'+path), data=None if body is None else json.dumps(body).encode(),headers=headers)
    with urllib.request.urlopen(request, timeout=8) as response:
        raw=response.read(1024*1024)
        return json.loads(raw) if raw else None

def private_directory(path, reuse):
    directory=pathlib.Path(os.path.abspath(path))
    if any(part.is_symlink() for part in (directory,*directory.parents)):
        raise ValueError('PRIVATE_SYMLINK_REJECTED')
    if not reuse: directory.mkdir(parents=True,exist_ok=True,mode=0o700)
    info=directory.lstat()
    if not stat.S_ISDIR(info.st_mode) or stat.S_IMODE(info.st_mode)!=0o700 or info.st_uid!=os.getuid():
        raise ValueError('PRIVATE_DIRECTORY_PERMISSIONS')
    return directory

def read_credentials(directory,index):
    # dirfd + NOFOLLOW связывают проверку с тем же открытым каталогом/файлом.
    parent=os.open(directory,os.O_RDONLY|os.O_DIRECTORY|os.O_NOFOLLOW)
    try:
        info=os.fstat(parent)
        if stat.S_IMODE(info.st_mode)!=0o700 or info.st_uid!=os.getuid(): raise ValueError('PRIVATE_DIRECTORY_PERMISSIONS')
        descriptor=os.open(f'client-{index:02}.json',os.O_RDONLY|os.O_NOFOLLOW,dir_fd=parent)
        with os.fdopen(descriptor,'rb') as stream:
            info=os.fstat(stream.fileno())
            if not stat.S_ISREG(info.st_mode) or stat.S_IMODE(info.st_mode)!=0o600 or info.st_uid!=os.getuid() or info.st_nlink!=1 or not 1<=info.st_size<=2048:
                raise ValueError('PRIVATE_CREDENTIAL_FILE_REJECTED')
            raw=stream.read(2049)
    finally: os.close(parent)
    if len(raw)>2048: raise ValueError('PRIVATE_CREDENTIAL_FILE_REJECTED')
    def unique(pairs):
        result={}
        for key,value in pairs:
            if key in result: raise ValueError('PRIVATE_CREDENTIAL_DUPLICATE_FIELD')
            result[key]=value
        return result
    record=json.loads(raw,object_pairs_hook=unique)
    if not isinstance(record,dict) or set(record)!= {'login','email','password'}: raise ValueError('PRIVATE_CREDENTIAL_SCHEMA')
    if not isinstance(record['login'],str) or re.fullmatch(r's2_[0-9a-f]{20}',record['login']) is None: raise ValueError('PRIVATE_CREDENTIAL_LOGIN')
    if record['email']!=record['login']+'@invalid' or not isinstance(record['password'],str) or re.fullmatch(r'[A-Za-z0-9_-]{43}',record['password']) is None:
        raise ValueError('PRIVATE_CREDENTIAL_SCHEMA')
    return record

class Client:
    def __init__(self,args,index,private):
        self.args=args; self.index=index; self.private=private; self.proc=None; self.token=None; self.lease=None
        self.nonce=secrets.token_hex(32); self.metrics={'samples':0,'max_frames':0,'replication_changes':0,'movement_metres':0,'action_attempts':0,'elapsed_connected':0,'diagnostic_samples':[],'driver_connected':False,'tls_handshake_failure_steps':[],'tls_authentication_failure_count':0,'transport_disconnect_codes':[],'pongs':0,'errors':0}; self.last_pong=time.monotonic(); self.stopping=False
    async def http(self,path,body=None): return await asyncio.to_thread(api,self.args.common,path,self.token,body)
    async def send(self,**packet):
        self.proc.stdin.write((json.dumps(dict(packet,nonce=self.nonce))+'\n').encode()); await self.proc.stdin.drain()
    async def start(self):
        if self.args.reuse_private:
            record=read_credentials(self.private,self.index)
        else:
            login='s2_'+secrets.token_hex(10); password=secrets.token_urlsafe(32)
            record={'login':login,'email':login+'@invalid','password':password}
            file=self.private/f'client-{self.index:02}.json'
            with open(file,'x',opener=lambda p,f:os.open(p,f|os.O_NOFOLLOW,0o600)) as stream: json.dump(record,stream)
            await self.http('accounts',record)
        self.token=(await self.http('login',{'login':record['login'],'password':record['password']}))['access_token']
        if self.args.scenario in ('survival-pair','gui-rescue','use-interruption'):
            catalog=(await self.http('catalog'))['servers']
            online=sum(server.get('online') or 0 for server in catalog if server.get('profile_version')=='s2.0.2-dev')
            if self.args.scenario=='gui-rescue' and online!=1: raise ValueError('RESCUE_REQUIRES_ONE_GUI_PEER')
            if self.args.scenario in ('survival-pair','use-interruption') and online>self.index and not getattr(self.args,'scenario_reconnecting',False): raise ValueError('SCENARIO_WORLD_NOT_ISOLATED')
        env={k:v for k,v in os.environ.items() if not (k.startswith('DEVGAME_') and any(x in k for x in ('KEY','DB','DATABASE','TOKEN')))}
        env['DEVGAME_SYNTHETIC_TEST']='1'
        command=[self.args.client,'--s1-client','--s2-synthetic-driver','-logFile','-']
        if self.args.scenario is None: command+=['--s2-load-ordinal',str(self.index)]
        if self.args.scenario in ('survival-pair','use-interruption'): command+=['--s2-scenario-control',self.args.scenario_control,'--s2-scenario-role','attacker' if self.index==0 else 'patient']
        if self.args.scenario=='use-interruption': command+=['--s2-scenario-kind','use-interruption']
        if self.args.scenario=='gui-rescue': command+=['--s2-scenario-control',self.args.scenario_control,'--s2-scenario-role','medic','--s2-peer-public-id',self.args.peer_public_id]
        if self.args.headless: command+=['-batchmode','-nographics']
        self.proc=await asyncio.create_subprocess_exec(*command,stdin=asyncio.subprocess.PIPE,stdout=asyncio.subprocess.PIPE,stderr=asyncio.subprocess.DEVNULL,env=env,cwd=str(pathlib.Path(self.args.client).parent),limit=1024*1024)
        await self.send(kind='bootstrap',common_url=self.args.common)
        self.reader=asyncio.create_task(self.read())
    async def read(self):
        while line:=await self.proc.stdout.readline():
            if len(line)>16384: continue
            try:
                text=line.decode(errors='replace').strip()
                code=re.search(r'S2_TLS_PROBE_DISCONNECT_CODE=([0-9]{1,2})\b',text)
                if code:
                    codes=self.metrics['transport_disconnect_codes'];codes.append(int(code.group(1)));del codes[:-8]
                    continue
                if 'S2_TLS_PROBE_DISCONNECT=AuthenticationFailure;CODE=6' in text:
                    self.metrics['tls_authentication_failure_count']+=1
                    continue
                tls=re.search(r'DTLS handshake failed at step ([0-9]{1,3}) \([^\r\n]{0,256}\)\. Closing connection\.',text)
                if tls:
                    steps=self.metrics['tls_handshake_failure_steps']; steps.append(int(tls.group(1))); del steps[:-8]
                    continue
                if 'S2DRIVER ' in text:
                    sample=json.loads(text.split('S2DRIVER ',1)[1])
                    self.latest=sample
                    self.sample_time=time.monotonic()
                    counters={}
                    for key in ('max_frames','replication_changes','movement_metres','action_attempts','elapsed_connected'):
                        value=sample.get(key,0)
                        if type(value) not in (int,float) or not math.isfinite(value) or value<0: raise ValueError('INVALID_DRIVER_COUNTER')
                        counters[key]=max(self.metrics[key],value)
                    diagnostic={}
                    for key in ('avatar_ready','sent_sequence','accepted_sequence','rejected_inputs','current_position','desired','last_sent_move','input_source','streaming_ready','waiting','route_index','life','load_ordinal','load_waypoint_index','load_waypoint_count','stuck_detours','load_stage'):
                        value=sample.get(key)
                        if type(value) in (bool,int,float) and (not isinstance(value,float) or math.isfinite(value)): diagnostic[key]=value
                        elif key=='input_source' and value in ('not-client','gated','diagnostic','native','raw-diagnostic'): diagnostic[key]=value
                        elif key=='load_stage' and value in ('scenario','spawn-work','transit','lanes','work-timeout'): diagnostic[key]=value
                        elif key in ('current_position','desired','last_sent_move') and isinstance(value,dict):
                            diagnostic[key]={axis:value[axis] for axis in ('x','y','z') if type(value.get(axis)) in (int,float) and math.isfinite(value[axis])}
                    self.metrics.update(counters); self.metrics['samples']+=1
                    self.metrics['driver_connected']=sample.get('connected') is True
                    self.metrics['diagnostic_samples'].append(diagnostic)
                    del self.metrics['diagnostic_samples'][:-16]
                    continue
                if not text.startswith('{'): continue
                try: packet=json.loads(text)
                except json.JSONDecodeError: continue
                if packet.get('nonce')!=self.nonce: continue
                kind=packet.get('kind')
                if kind=='ping': await self.send(kind='pong')
                elif kind=='pong': self.metrics['pongs']+=1; self.last_pong=time.monotonic()
                elif kind=='catalog': await self.send(kind='catalog',servers=(await self.http('catalog'))['servers'])
                elif kind=='select' and not self.stopping:
                    servers=(await self.http('catalog'))['servers']; server=next(s for s in servers if s['server_id']==packet['server_id'])
                    if server['profile_version']!='s2.0.2-dev' or server['protocol_version']!='s1-v1': raise ValueError('PROFILE_INCOMPATIBLE')
                    if server['host'] not in ('localhost','127.0.0.1','::1'): raise ValueError('REMOTE_WORLD_REJECTED')
                    if self.lease: raise ValueError('SESSION_ALREADY_ISSUED')
                    self.lease=await self.http('sessions/issue',{'server_id':server['server_id']})
                    await self.send(kind='admission',**{k:self.lease[k] for k in ('account_id','server_id','session_id','generation','expires_at','ticket')},**{k:server[k] for k in ('host','port','profile_version')})
            except (ValueError,KeyError,StopIteration): self.metrics['errors']+=1
            except Exception:
                self.metrics['errors']+=1
                if not self.stopping:
                    try: await self.send(kind='error',error='HARNESS_REQUEST_FAILED')
                    except (BrokenPipeError,ConnectionResetError): pass
    async def stop(self):
        self.stopping=True
        if self.proc and self.proc.returncode is None:
            try: await self.send(kind='stop'); await asyncio.wait_for(self.proc.wait(),5)
            except (TimeoutError,BrokenPipeError,ConnectionResetError):
                if self.proc.returncode is None:
                    self.proc.terminate()
                    try: await asyncio.wait_for(self.proc.wait(),5)
                    except TimeoutError: self.proc.kill(); await self.proc.wait()
        if self.lease:
            try: await self.http('sessions/revoke',{k:self.lease[k] for k in ('session_id','generation')})
            except Exception: self.metrics['cleanup_error']=True
        if self.lease:
            self.metrics['lease_cleanup_confirmed']=False
            for attempt in range(17):
                try:
                    current=await self.http('sessions/current')
                    if not current or current.get('state')=='stopped':
                        self.metrics['lease_cleanup_confirmed']=True; break
                except Exception: break
                await asyncio.sleep(2)
        if self.token:
            try: await self.http('logout',{})
            except Exception: self.metrics['logout_error']=True
        if hasattr(self,'reader'): await asyncio.gather(self.reader,return_exceptions=True)

async def survival_pair(args,clients,attempts,interrupted):
    result={'observed':{},'attempted_phases':[],'not_verified':[]}
    identities={}
    def phase(name):
        descriptor=os.open(args.scenario_control,os.O_WRONLY|os.O_TRUNC|os.O_NOFOLLOW)
        with os.fdopen(descriptor,'w') as stream: json.dump(dict(phase=name,**identities),stream)
        result['attempted_phases'].append(name)
    def sample(index): return getattr(clients[index],'latest',{})
    async def wait(predicate,seconds):
        end=min(deadline,time.monotonic()+seconds)
        while time.monotonic()<end and not interrupted.is_set():
            if predicate(): return True
            for client in clients:
                if client.proc.returncode is not None: return False
                await client.send(kind='ping')
            await asyncio.sleep(.5)
        return False
    def at(index,z):
        p=sample(index).get('current_position',{})
        return abs(p.get('x',1000)+8)<.6 and abs(p.get('z',1000)-z)<.6 and sample(index).get('avatar_ready') is True
    deadline=time.monotonic()+args.seconds
    try:
        if not await wait(lambda:all(isinstance(sample(i).get('owner_public_id'),str) and re.fullmatch(r'[A-Za-z0-9_-]{1,24}-[0-9a-f]{32}',sample(i)['owner_public_id']) for i in (0,1)),45): raise ValueError('owner_identity_unobserved')
        identities.update(attacker=sample(0)['owner_public_id'],patient=sample(1)['owner_public_id'])
        if identities['attacker']==identities['patient']: raise ValueError('owner_identity_collision')
        phase('rendezvous')
        if not await wait(lambda:at(0,-12) and at(1,-19),90): raise ValueError('rendezvous')
        initial_health=sample(1).get('chest_health',-1); initial_shots=sample(0).get('shots',0); initial_bandages=sample(0).get('bandages',0)
        if sample(1).get('chest_bleeding')!=0 or initial_health<=50 or initial_bandages<1 or sample(0).get('loaded_ammo',0)<4: raise ValueError('preconditions_without_refill')
        phase('wound')
        if not await wait(lambda:sample(1).get('chest_bleeding',0)>0 and sample(1).get('chest_health',initial_health)<initial_health and sample(1).get('life')==0 and sample(0).get('shots',0)==initial_shots+1,25): raise ValueError('single_chest_hit')
        result['observed']['single_chest_hit']={'before_health':initial_health,'after_health':sample(1)['chest_health'],'bleeding':sample(1)['chest_bleeding'],'actual_shots':1}
        phase('aid')
        if not await wait(lambda:sample(1).get('chest_bleeding')==0 and sample(0).get('bandages',initial_bandages)==initial_bandages-1 and sample(1).get('life')==0,45): raise ValueError('bandage_aid')
        result['observed']['bandage_aid']={'bleeding':0,'consumed_bandages':1}
        phase('kill')
        if not await wait(lambda:sample(1).get('life')==2 and sample(1).get('respawn_at',0)>0,60): raise ValueError('death')
        respawn_at=sample(1)['respawn_at'];death_observed=time.time()
        result['observed']['death']={'life':2,'respawn_wait_remaining_seconds':round(respawn_at-death_observed,2),'actual_shots_since_start':sample(0).get('shots',0)-initial_shots}
        phase('dead')
        old=clients[1];await old.stop()
        if not old.metrics.get('lease_cleanup_confirmed'): raise ValueError('reconnect_cleanup')
        result['observed']['pre_reconnect_cleanup']=True
        args.scenario_reconnecting=True
        replacement=Client(args,1,old.private);clients[1]=replacement;attempts.append(replacement);await replacement.start()
        if not await wait(lambda:sample(1).get('life')==2 and sample(1).get('respawn_at')==respawn_at and sample(1).get('owner_public_id')==identities['patient'],40): raise ValueError('dead_reconnect')
        result['observed']['dead_reconnect']={'life':2,'respawn_timer_preserved':True}
        if time.time()>=respawn_at-8: raise ValueError('early_respawn_window')
        phase('early_respawn')
        if not await wait(lambda:sample(1).get('scenario_phase')=='early_respawn' and sample(1).get('scenario_step')==1,10): raise ValueError('early_respawn_attempt')
        await asyncio.sleep(5)
        if sample(1).get('life')!=2 or sample(1).get('respawn_denied') is not True: raise ValueError('early_respawn_rejection_unobserved')
        result['observed']['early_respawn_remained_dead']=True
        phase('wait_respawn')
        if not await wait(lambda:time.time()>=respawn_at+1,190): raise ValueError('respawn_wait')
        phase('respawn')
        if not await wait(lambda:sample(1).get('life')==0 and sample(1).get('current_position',{}).get('z',0)>375,25): raise ValueError('camp_respawn')
        result['observed']['camp_respawn']={'life':0,'position':sample(1)['current_position'],'observed_seconds_since_death':round(time.time()-death_observed,2)}
        phase('done')
    except ValueError as error:
        result['not_verified'].append(str(error));phase('done')
    return result

async def use_interruption(args,clients,interrupted):
    result={'observed':{},'attempted_phases':[],'not_verified':[],'observations':[]}
    identities={}; deadline=time.monotonic()+args.seconds; next_ping=0; last_rows={}; aid_completed=False; fire_permitted=False
    fields=('server_time','scenario_phase','scenario_step','scenario_shots','use_status','use_pair_ready','use_attempts','aid_attempts','life','health','chest_health','chest_bleeding','bleeding_total','blood','hunger','thirst','action_ends','action_duration','water_ml','selected_water_ml','weight_grams','water_in_hands','rifle_in_hands','bandages','loaded_ammo','shots','mutant_ready','mutant_health','current_position')
    def sample(index): return getattr(clients[index],'latest',{})
    def number(row,key):
        value=row.get(key)
        if type(value) not in (int,float) or not math.isfinite(value): raise ValueError('use_invalid_owner_sample')
        return value
    def snapshot(index): return {key:sample(index).get(key) for key in fields}
    def fresh(index): return time.monotonic()-getattr(clients[index],'sample_time',0)<1
    def phase(name,due=0):
        descriptor=os.open(args.scenario_control,os.O_WRONLY|os.O_TRUNC|os.O_NOFOLLOW)
        with os.fdopen(descriptor,'w') as stream: json.dump(dict(phase=name,use_due=due,**identities),stream)
        result['attempted_phases'].append(name)
    def at(index,z):
        p=sample(index).get('current_position',{})
        return abs(p.get('x',1000)+8)<.6 and abs(p.get('z',1000)-z)<.6 and sample(index).get('avatar_ready') is True
    def stationary(before,after):
        a=before.get('current_position',{});b=after.get('current_position',{})
        return all(type(p.get(axis)) in (int,float) for p in (a,b) for axis in ('x','y','z')) and sum((a[axis]-b[axis])**2 for axis in ('x','y','z'))<=.15**2
    def no_use_effect(before,after):
        return all(number(before,key)==number(after,key) for key in ('water_ml','selected_water_ml','weight_grams')) and number(before,'thirst')-.5<=number(after,'thirst')<=number(before,'thirst')+.1
    def safe_pair(): return all(fresh(i) and sample(i).get('use_pair_ready') is True and sample(i).get('life')==0 and sample(i).get('mutant_ready') is True and sample(i).get('mutant_health')==0 for i in (0,1))
    async def wait(predicate,seconds):
        nonlocal next_ping
        end=min(deadline,time.monotonic()+seconds)
        while time.monotonic()<end and not interrupted.is_set():
            now=time.monotonic()
            for index,client in enumerate(clients):
                if client.proc is None or client.proc.returncode is not None: raise ValueError('use_native_exited')
                row=sample(index)
                status=row.get('use_status','')
                if isinstance(status,str) and status.endswith('_abort'): raise ValueError(status)
                if row.get('connected'):
                    if now-getattr(client,'sample_time',0)>3: raise ValueError('use_owner_sample_stale')
                    if row.get('mutant_ready') is True and row.get('mutant_health',1)!=0: raise ValueError('use_npc_alive_abort')
                    if row.get('life')!=0: raise ValueError('use_life_precondition_abort')
                    owner=identities.get('attacker' if index==0 else 'patient')
                    if owner and row.get('owner_public_id')!=owner: raise ValueError('use_owner_identity_changed_abort')
                    observation=dict(index=index,**snapshot(index))
                    if last_rows.get(index)!=observation:
                        result['observations'].append(observation);del result['observations'][:-128];last_rows[index]=observation
                if now>=next_ping:
                    if now-client.last_pong>15: raise ValueError('use_client_heartbeat_timeout')
                    await client.send(kind='ping')
            if now>=next_ping: next_ping=now+1
            if predicate(): return True
            await asyncio.sleep(.1)
        return False
    async def require(predicate,seconds,label):
        if not await wait(predicate,seconds): raise ValueError(label)
    async def aid_patient(cleanup=False):
        nonlocal aid_completed
        initial_bandages=result['observed']['initial_attacker']['bandages']
        phase('use_aid')
        if not cleanup:
            await require(lambda:safe_pair() and sample(0).get('aid_attempts')==1 and abs(number(sample(0),'action_duration')-5)<.05 and number(sample(0),'action_ends')-number(sample(0),'server_time')>.25,25,'use_bandage_start_unobserved')
            result['observed']['bandage_started']=snapshot(0)
        await require(lambda:safe_pair() and sample(1).get('bleeding_total')==0 and sample(1).get('chest_bleeding')==0 and sample(0).get('bandages')==initial_bandages-1 and sample(0).get('aid_attempts')==1 and sample(0).get('action_ends')==0,30 if cleanup else 12,'use_bandage_aid_unconfirmed')
        aid_completed=True
        result['observed']['cleanup_bandage_aid' if cleanup else 'bandage_aid']={'consumed_bandages':1,'attacker':snapshot(0),'patient':snapshot(1)}
    try:
        await require(lambda:all(fresh(i) and isinstance(sample(i).get('owner_public_id'),str) and re.fullmatch(r'[A-Za-z0-9_-]{1,24}-[0-9a-f]{32}',sample(i)['owner_public_id']) for i in (0,1)),45,'use_owner_identity_unobserved')
        identities.update(attacker=sample(0)['owner_public_id'],patient=sample(1)['owner_public_id'])
        if identities['attacker']==identities['patient']: raise ValueError('use_owner_identity_collision')
        result['observed']['distinct_bound_pair']=True
        phase('rendezvous')
        await require(lambda:safe_pair() and at(0,-12) and at(1,-19),90,'use_rendezvous_unconfirmed')
        if not all(number(sample(i),'chest_health')>=90 and number(sample(i),'blood')>=4500 and sample(i).get('bleeding_total')==0 for i in (0,1)) or number(sample(0),'loaded_ammo')<1 or number(sample(0),'bandages')<1 or number(sample(1),'water_ml')<250:
            raise ValueError('use_preconditions_without_refill')
        phase('use_prepare')
        await require(lambda:safe_pair() and all(sample(i).get('use_status')=='use_prepared' and sample(i).get('action_ends')==0 for i in (0,1)) and sample(0).get('rifle_in_hands') is True and sample(1).get('water_in_hands') is True and number(sample(1),'selected_water_ml')>=250,20,'use_hands_unconfirmed')
        before=snapshot(1);attacker=snapshot(0)
        result['observed'].update(initial_attacker=attacker,initial_patient=before)
        phase('use_start')
        await require(lambda:safe_pair() and sample(1).get('use_attempts')==1 and abs(number(sample(1),'action_duration')-5)<.05 and number(sample(1),'action_ends')-number(sample(1),'server_time')>=3.25,10,'use_first_action_window_unobserved')
        active=snapshot(1);due=number(active,'action_ends');result['observed']['use_started']=active
        if deadline-time.monotonic()<45: raise ValueError('use_insufficient_aid_cleanup_budget')
        if not stationary(before,active) or not no_use_effect(before,active): raise ValueError('use_first_action_baseline_changed')
        phase('use_fire',due);fire_permitted=True
        def interrupted_use():
            a=sample(0);p=sample(1)
            return safe_pair() and a.get('shots')==attacker['shots']+1 and a.get('loaded_ammo')==attacker['loaded_ammo']-1 and a.get('scenario_shots')==1 and number(p,'chest_health')<before['chest_health']-10 and p.get('chest_bleeding',0)>0 and p.get('use_attempts')==1 and p.get('action_ends')==0 and number(p,'server_time')<due-.2
        await require(interrupted_use,8,'use_new_hit_and_early_cancel_unobserved')
        cancelled=snapshot(1)
        if not stationary(before,cancelled) or not no_use_effect(before,cancelled): raise ValueError('use_cancel_consumed_or_moved')
        result['observed']['external_hit_cancel']={'original_due':due,'cancel_before_due_seconds':round(due-cancelled['server_time'],3),'actual_shots':1,'attacker':snapshot(0),'patient':cancelled}
        phase('use_observe')
        await require(lambda:safe_pair() and number(sample(1),'server_time')>=due+.4,8,'use_original_due_not_observed')
        if sample(1).get('action_ends')!=0 or not no_use_effect(before,sample(1)) or not stationary(before,sample(1)): raise ValueError('use_cancel_late_effect_or_movement')
        result['observed']['no_delayed_use_effect']=snapshot(1)
        await aid_patient()
        retry_before=snapshot(1)
        phase('use_retry')
        await require(lambda:safe_pair() and sample(1).get('use_attempts')==2 and abs(number(sample(1),'action_duration')-5)<.05 and number(sample(1),'action_ends')-number(sample(1),'server_time')>3,10,'use_retry_start_unobserved')
        retry_active=snapshot(1);retry_due=number(retry_active,'action_ends');result['observed']['retry_started']=retry_active
        def retry_completed():
            p=sample(1)
            expected_thirst=min(100,retry_before['thirst']+25)
            return safe_pair() and p.get('action_ends')==0 and number(p,'server_time')>=retry_due-.15 and p.get('use_attempts')==2 and p.get('bleeding_total')==0 and number(p,'water_ml')==retry_before['water_ml']-250 and number(p,'selected_water_ml')==retry_before['selected_water_ml']-250 and number(p,'weight_grams')==retry_before['weight_grams']-250 and abs(number(p,'thirst')-expected_thirst)<=.5
        await require(retry_completed,10,'use_retry_effect_unconfirmed')
        if not stationary(retry_before,sample(1)) or sample(0).get('shots')!=attacker['shots']+1: raise ValueError('use_retry_movement_or_extra_shot')
        result['observed']['retry_completed']={'consumed_water_ml':250,'mass_delta_grams':-250,'expected_thirst_clamped':min(100,retry_before['thirst']+25),'patient':snapshot(1)}
    except ValueError as error:
        result['not_verified'].append(str(error))
        # Принятый выстрел может требовать обычной помощи даже при неполном evidence отмены.
        if fire_permitted and not aid_completed and 'initial_attacker' in result['observed'] and sample(1).get('life')==0 and sample(1).get('chest_bleeding',0)>0 and deadline-time.monotonic()>12:
            try: await aid_patient(cleanup=True)
            except ValueError as cleanup_error: result['not_verified'].append('cleanup_'+str(cleanup_error))
    finally:
        phase('done')
    result['not_verified_native_coverage']=['hunger_thirst_zero_physiological_drift','craft_external_hit_in_safe_workbench','GUI_render_and_owner_interaction']
    return result

async def gui_rescue(args,client,interrupted):
    result={'observed':{},'not_verified':[],'observations':[]}
    deadline=time.monotonic()+args.seconds;initial=None
    while time.monotonic()<deadline and not interrupted.is_set():
        if client.proc.returncode is not None: result['not_verified'].append('native_exited');break
        await client.send(kind='ping')
        sample=getattr(client,'latest',{})
        if sample.get('connected'):
            row={key:sample.get(key) for key in ('rescue_status','rescue_stage','rescue_step','peer_life','mutant_ready','mutant_health','money','bandages','sedatives','medkits','shots','scenario_shots','life','action_attempts')}
            if initial is None: initial=row.copy();result['observed']['initial']=initial
            if not result['observations'] or result['observations'][-1]!=row: result['observations'].append(row);del result['observations'][:-64]
            result['observed']['latest']=row
            if row['rescue_status']=='rescued':
                result['observed']['public_peer_conscious']=row['peer_life']==0
                result['observed']['npc_projected_dead']=row['mutant_ready'] is True and row['mutant_health']==0
                result['observed']['spent_money']=initial['money']-row['money']
                result['observed']['actual_shots']=row['shots']-initial['shots']
                break
            if row['rescue_status'] in ('life_precondition_failed','npc_alive_abort','npc_shot_budget_exhausted'):result['not_verified'].append(row['rescue_status']);break
        await asyncio.sleep(1)
    if not result['observed'].get('public_peer_conscious'): result['not_verified'].append('rescue_completion_unobserved')
    result['not_verified'].extend(['patient_owner_bleeding_shock_and_hp_require_GUI_confirmation'])
    return result

async def run(args):
    private=private_directory(args.private,args.reuse_private)
    if args.reuse_private:
        for index in range(args.count): read_credentials(private,index)
    clients=[]; attempts=[]; started=time.monotonic(); peak=0; online_peak=0; unique=set(); native_min=None; online_min=None; observations=0; steady_started=None; steady_online_min=None; steady_native_min=None; steady_connected_min=None; steady_observations=0; steady_last=None; interrupted=asyncio.Event()
    for sig in (signal.SIGTERM,signal.SIGINT): asyncio.get_running_loop().add_signal_handler(sig,interrupted.set)
    failure=None; scenario_result=None
    if args.scenario in ('survival-pair','gui-rescue','use-interruption'):
        args.scenario_control=str(private/('scenario-'+secrets.token_hex(8)+'.json'))
        with open(args.scenario_control,'x',opener=lambda p,f:os.open(p,f|os.O_NOFOLLOW,0o600)) as stream: json.dump({'phase':'rendezvous'},stream)
    try:
        descriptor=await asyncio.to_thread(api,args.common,'releases/current')
        if descriptor['compatibility']['profile_id']!='s2' or descriptor['compatibility'].get('profile_revision')!='s2.0.2-dev': raise ValueError('PROFILE_INCOMPATIBLE')
        envelope=await asyncio.to_thread(api,args.common,'/releases/'+descriptor['release_id']+'/manifest.json')
        encoded=envelope['payload']; payload=base64.urlsafe_b64decode(encoded+'='*((4-len(encoded)%4)%4))
        if hashlib.sha256(payload).hexdigest()!=descriptor['payload_sha256'] or json.loads(payload)['channel']!='TEST_ONLY': raise ValueError('TEST_CHANNEL_REQUIRED')
        for index in range(args.count):
            if interrupted.is_set(): break
            client=Client(args,index,private); clients.append(client); attempts.append(client); await client.start()
        if args.scenario=='survival-pair':
            scenario_result=await survival_pair(args,clients,attempts,interrupted)
        elif args.scenario=='use-interruption':
            scenario_result=await use_interruption(args,clients,interrupted)
        elif args.scenario=='gui-rescue':
            scenario_result=await gui_rescue(args,clients[0],interrupted)
        deadline=time.monotonic()+(args.seconds if args.scenario is None else 0)
        while time.monotonic()<deadline and not interrupted.is_set():
            alive=sum(c.proc is not None and c.proc.returncode is None for c in clients)
            peak=max(peak,alive); native_min=alive if native_min is None else min(native_min,alive); observations+=1
            if alive!=args.count: raise RuntimeError('CLIENT_EXITED_EARLY')
            for c in clients:
                if c.proc.returncode is None:
                    if time.monotonic()-c.last_pong>15: raise RuntimeError('CLIENT_HEARTBEAT_TIMEOUT')
                    await c.send(kind='ping')
                if c.lease: unique.add((c.lease['session_id'],c.lease['generation']))
            catalog=await clients[0].http('catalog')
            online=max([0]+[s.get('online') or 0 for s in catalog['servers'] if s['profile_version']=='s2.0.2-dev'])
            online_peak=max(online_peak,online); online_min=online if online_min is None else min(online_min,online)
            if steady_started is None and len(clients)==args.count and online==args.count and all(c.lease and c.metrics['driver_connected'] for c in clients): steady_started=time.monotonic()
            if steady_started is not None:
                steady_last=time.monotonic(); steady_observations+=1
                steady_online_min=online if steady_online_min is None else min(steady_online_min,online)
                steady_native_min=alive if steady_native_min is None else min(steady_native_min,alive)
                connected=sum(c.metrics['driver_connected'] for c in clients)
                steady_connected_min=connected if steady_connected_min is None else min(steady_connected_min,connected)
            try: await asyncio.wait_for(interrupted.wait(),2)
            except TimeoutError: pass
    except Exception as error: failure=type(error).__name__
    finally: await asyncio.gather(*(c.stop() for c in attempts if not c.stopping),return_exceptions=True)
    summary={'scenario':scenario_result,'profile':'s2.0.2-dev','channel':'TEST_ONLY','elapsed_seconds':round(time.monotonic()-started,2),'requested_seconds':args.seconds,'requested_clients':args.count,'native_pid_peak':peak,'native_pid_min':native_min,'catalog_online_min':online_min,'observations':observations,'warmup_seconds':None if steady_started is None else round(steady_started-started,2),'steady_observed_seconds':0 if steady_started is None else round(steady_last-steady_started,2),'steady_observations':steady_observations,'steady_catalog_online_min':steady_online_min,'steady_native_pid_min':steady_native_min,'steady_driver_connected_min':steady_connected_min,'server_catalog_online_peak':online_peak,'unique_issued_leases':len(unique),'interrupted':interrupted.is_set(),'failure':failure,'clients':[dict(index=c.index,attempt=attempt,**c.metrics,exit_code=c.proc.returncode if c.proc else None) for attempt,c in enumerate(attempts)]}
    pathlib.Path(args.summary).write_text(json.dumps(summary,indent=2)+'\n')
    print(json.dumps(summary))
    return 1 if (scenario_result is not None and scenario_result['not_verified']) or failure or interrupted.is_set() or len(clients)!=args.count or any(c.metrics['errors']>0 or not c.metrics['driver_connected'] or c.metrics['samples']<2 or c.metrics['replication_changes']==0 or (args.scenario is None and c.metrics['movement_metres']<1) or c.metrics.get('lease_cleanup_confirmed') is not True for c in attempts) else 0

if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__); parser.add_argument('--client',required=True); parser.add_argument('--common',required=True); parser.add_argument('--count',type=int,default=10); parser.add_argument('--seconds',type=int,default=60); parser.add_argument('--headless',action='store_true'); parser.add_argument('--private',required=True); parser.add_argument('--reuse-private',action='store_true',help='Войти существующими synthetic accounts из private; не создавать аккаунты'); parser.add_argument('--summary',required=True); parser.add_argument('--scenario',choices=['survival-pair','gui-rescue','use-interruption']); parser.add_argument('--peer-public-id')
    args=parser.parse_args(); url=urllib.parse.urlsplit(args.common)
    if url.scheme!='http' or url.hostname not in ('localhost','127.0.0.1','::1') or url.username or url.password or url.path not in ('','/') or url.query or url.fragment: parser.error('--common: только loopback HTTP origin')
    args.common=args.common.rstrip('/')
    if not 1<=args.count<=10 or not 1<=args.seconds<=7200: parser.error('count 1..10; seconds 1..7200')
    if args.scenario=='survival-pair' and (args.count!=2 or not args.reuse_private or args.seconds<360): parser.error('survival-pair требует count2/reuse-private/seconds>=360')
    if args.scenario=='use-interruption' and (args.count!=2 or not args.reuse_private or not 120<=args.seconds<=300): parser.error('use-interruption требует count2/reuse-private/seconds120..300')
    if args.scenario=='gui-rescue' and (args.count!=1 or not args.reuse_private or args.seconds<180 or args.peer_public_id!='DG-d4ff7badb440127930ae9f1162534a51'): parser.error('gui-rescue требует count1/reuse-private/seconds>=180/exact authorized peer-public-id')
    if not pathlib.Path(args.client).is_absolute() or not os.access(args.client,os.X_OK): parser.error('--client: полный путь к проверенному executable')
    raise SystemExit(asyncio.run(run(args)))
