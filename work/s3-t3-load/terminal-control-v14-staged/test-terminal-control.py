"""Actual extracted command/storage finally: cancel-after-dispatch, terminal/fatal/missing terminal."""
from pathlib import Path
import ast,asyncio,collections,hashlib,json,math,os,tempfile,time,types,uuid

R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent
OLD=R/'work/s3-t3-load/native-first-response30-staged/load-clients-first-response30-v13.py'
NEW=D/'load-clients-terminal-drain-v14.py'
def need(ok,code):
    if not ok:raise ValueError(code)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
need(sha(OLD)=='13c7d65c95fdc2111ae0f7edbcf164121ce1c1c2e7aeb1f17abcf3f4e5334876','OLD_SOURCE')
need(sha(NEW)=='c1458e038bf6cc064fb3bff1b73f083c90c19b117714028f2291d25fdb7dcd7c','NEW_SOURCE')
PROOFS=[]
def source_class(path,native):
    raw=path.read_text();tree=ast.parse(raw);actor=next(x for x in tree.body if isinstance(x,ast.ClassDef) and x.name=='Actor')
    wanted={'command','_await_control_terminal','_bounded_control_terminal','check_inventory','storage_roundtrip','request','pin_request_busy_step'}
    members=[x for x in actor.body if isinstance(x,(ast.FunctionDef,ast.AsyncFunctionDef)) and x.name in wanted]
    need({'command','check_inventory','storage_roundtrip','request','pin_request_busy_step'}<={x.name for x in members},'EXTRACT_COMPLETE_METHODS')
    cls=ast.ClassDef(name='ExtractedActor',bases=[],keywords=[],body=members,decorator_list=[])
    ns={'asyncio':asyncio,'time':time,'uuid':uuid,'native':native,'hashlib':hashlib,'json':json,'os':os,
        'REQUEST_LOGICAL_TIMEOUT_SECONDS':25,'REQUEST_ATTEMPT_LIMIT':4,'REQUEST_RETRY_DELAY_SECONDS':.25,
        'PARTICIPANT_BUSY_ERROR':'participant-busy','WORLD_VIEW_BUSY_ERROR':'world-busy','PURPOSE':'devgame-s3-qa-v1',
        'number':lambda value,*a:float(value),'safe_error':lambda error:type(error).__name__,
        'STORAGE_PERIMETER_POSES':{0:(-7.5,-3.0)},'STORAGE_EAST_APPROACH':((7.75,3.25),)}
    exec(compile(ast.fix_missing_locations(ast.Module(body=[cls],type_ignores=[])),str(path)+'::actual-extracted','exec'),ns)
    PROOFS.append({'source':str(path),'sha256':sha(path),'members':[x.name for x in members],
                   'complete_ast_method_bodies_unmodified':True})
    return ns['ExtractedActor']

class Native:
    LIMIT=600*1024
    PROFILE='s3.0.0-dev'
    def __init__(self,directory,automatic_reverse=True):
        self.directory=directory;self.active=None;self.writes=[];self.events={};self.dispatched=asyncio.Event()
        self.overlaps=[];self.terminal=[];self.automatic_reverse=automatic_reverse;self.stops=0
    def write_private(self,path,value):
        seq=value['sequence'];self.writes.append(seq);self.events[seq]=asyncio.Event()
        if self.active is not None:self.overlaps.append((self.active,seq))
        self.active=seq;path.write_text(json.dumps(value));self.dispatched.set()
        if seq>0 and self.automatic_reverse:asyncio.get_running_loop().call_soon(self.complete,seq)
    def read_private(self,path):return json.loads(path.read_text())
    def complete(self,seq,fatal=False):
        control=json.loads((self.directory/'control.json').read_text())
        row=dict(control,complete=True,version=self.PROFILE,protocol=204,ready=True,owner_public_id='DG-test',
                 status='CONTROL_OVERLAPPED' if fatal else 'movement_arrived',failure='CONTROL_OVERLAPPED' if fatal else None,
                 inventory=[],inventory_count=0)
        row['sequence']=seq;(self.directory/f'step-{seq:04}.json').write_text(json.dumps(row))
        self.terminal.append(seq)
        if self.active==seq:self.active=None
        self.events[seq].set()
    async def tick(self):
        if self.active is not None:await self.events[self.active].wait()
        else:await asyncio.sleep(0)
    async def stop(self):self.stops+=1;self.active=None

class Queue:
    def __init__(self):self.releases=[];self.owner=0;self.failed_closed=False
    def release(self,ordinal,returned):
        need(self.owner==ordinal,'ONE_OWNER');self.releases.append(returned);self.owner=None
        self.failed_closed=not returned

def actor_instance(cls,native,timeout_seconds=25):
    a=cls.__new__(cls);a.args=types.SimpleNamespace(status_interval=1);a.values={'run_id':'test-run','server':'test-world'}
    a.row={'x':-7.5,'z':-3.0};a.ordinal=0;a.owner='DG-test';a.sequence=-1;a.directory=native.directory;a.client=native
    a.namespace=uuid.UUID('00000000-0000-0000-0000-000000000001');a.steps=collections.deque(maxlen=8)
    a.counts=collections.Counter();a.completed_commands=0;a.latest={'current_position':{'x':-7.5,'z':-3.0}}
    a.latest_full=None;a.last_step=None;a._native_terminal_task=None;a._native_control_unusable=False
    a.storage_wait_started=time.monotonic();a.storage_wait_seconds=a.storage_max_wait_seconds=0
    a.cancelled_terminal_proof=None;a.request_busy_counts=collections.Counter();a.request_busy_actions={k:collections.Counter() for k in ('rejections','retry_attempts','successful_requests')};a.request_busy_first_rejection=a.request_busy_first_success=a.request_terminal_error=None
    a.storage_actual_returned=False;a.storage_phase='queued';a.storage_failure=None;a.storage_deposits=a.storage_withdrawals=0
    a.initial_material='unused';a.initial_material_quantity=1;a.service_queue=Queue()
    a.started=True;a.failure=None;a.final_snapshot=None
    a.observe=lambda:None;a.ingest=lambda value:None
    async def anchor_move(turn):a.latest={'current_position':{'x':-7.5,'z':-3.0}}
    a.move=anchor_move
    if timeout_seconds!=25:
        original=a.command
        async def shortened(*args,**kwargs):return await original(*args,timeout=timeout_seconds,**kwargs)
        a.command=shortened
    return a

async def spin_until(predicate,seconds=1):
    end=time.monotonic()+seconds
    while not predicate():
        need(time.monotonic()<end,'TEST_CONTROL_BARRIER_DEADLINE');await asyncio.sleep(.001)

async def cancellation(path,expect_overlap):
    with tempfile.TemporaryDirectory(prefix='cancel-',dir=D) as tmp:
        native=Native(Path(tmp));cls=source_class(path,native);actor=actor_instance(cls,native)
        worker=asyncio.create_task(actor.storage_roundtrip(0));await native.dispatched.wait();worker.cancel()
        await asyncio.sleep(.03)
        if expect_overlap:
            need(native.overlaps==[(0,1)] and native.writes==[0,1],'OLD_NEGATIVE_MUST_REPRODUCE_OVERLAP')
        else:
            need(native.writes==[0] and not native.overlaps and not actor.service_queue.releases,'NO_NEXT_CONTROL_OR_RELEASE_BEFORE_TERMINAL')
            native.complete(0);await spin_until(lambda:len(native.writes)==2)
            need(native.writes==[0,1] and not native.overlaps,'EXACT_ONE_REVERSE_AFTER_TERMINAL')
        await asyncio.gather(worker,return_exceptions=True)
        need(actor.service_queue.releases==[True],'RELEASE_ONCE_ONLY_AFTER_ACTUAL_REVERSE')
        need(not getattr(actor,'storage_first_completed_at',None),'CANCELED_TRANSIT_NO_COVERAGE_CREDIT')
        return {'writes':native.writes,'overlaps':native.overlaps,'releases':actor.service_queue.releases}

async def fatal_terminal():
    with tempfile.TemporaryDirectory(prefix='fatal-',dir=D) as tmp:
        native=Native(Path(tmp));cls=source_class(NEW,native);actor=actor_instance(cls,native)
        worker=asyncio.create_task(actor.storage_roundtrip(0));await native.dispatched.wait();worker.cancel()
        native.complete(0,True);result=(await asyncio.gather(worker,return_exceptions=True))[0]
        need(isinstance(result,BaseException) and native.writes==[0] and actor._native_control_unusable,'FATAL_MUST_BLOCK_REVERSE')
        need(actor.service_queue.failed_closed and actor.service_queue.releases==[False],'FATAL_FAIL_CLOSED_NO_NEXT_GRANT')
        return {'writes':native.writes,'failed_closed':True}

async def missing_terminal():
    with tempfile.TemporaryDirectory(prefix='missing-',dir=D) as tmp:
        native=Native(Path(tmp));cls=source_class(NEW,native);actor=actor_instance(cls,native,.01)
        worker=asyncio.create_task(actor.storage_roundtrip(0));await native.dispatched.wait();worker.cancel()
        result=(await asyncio.wait_for(asyncio.gather(worker,return_exceptions=True),3))[0]
        need(isinstance(result,BaseException) and native.writes==[0] and actor._native_control_unusable,'NO_TERMINAL_BLOCKS_NEXT_WRITE')
        need(actor.service_queue.failed_closed and actor.service_queue.releases==[False],'NO_TERMINAL_FAIL_CLOSED')
        # SDK stop вызывается actual main finally. Исполняем его AST, не копию алгоритма.
        raw=NEW.read_text();tree=ast.parse(raw);candidates=[n for n in ast.walk(tree) if isinstance(n,ast.Try)
            and any(isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='cleanup_started' for t in x.targets) for x in n.finalbody)]
        need(len(candidates)==1,'EXTRACT_ACTUAL_MAIN_FINALLY')
        final=candidates[0].finalbody
        clock=types.SimpleNamespace(monotonic=lambda:time.monotonic())
        class Closed:
            def close(self):pass
        native.lease=None;native.metrics={'lease_cleanup_confirmed':True}
        ns={'asyncio':asyncio,'time':clock,'actors':[actor],'workers':[worker],'start_tasks':[],
            'live':[actor],'stop':asyncio.Event(),'measured_at':1,'measured_end':None,'failure':'STORAGE_ROLE_CYCLE_NOT_OBSERVED',
            'stream':Closed(),'lock':Closed(),'summary':lambda final:{'complete':False},'safe_error':lambda e:type(e).__name__}
        actor.failure='NATIVE_COMMAND_DEADLINE'
        fn=ast.AsyncFunctionDef(name='actual_cleanup',args=ast.arguments(posonlyargs=[],args=[],kwonlyargs=[],kw_defaults=[],defaults=[]),
            body=final+[ast.Return(value=ast.Name(id='failure',ctx=ast.Load()))],decorator_list=[])
        # Assignment-local failure/measured_end get exact input values at function entry.
        prefix=ast.parse("failure='STORAGE_ROLE_CYCLE_NOT_OBSERVED'\nmeasured_at=1\nmeasured_end=None").body
        fn.body=prefix+fn.body
        exec(compile(ast.fix_missing_locations(ast.Module(body=[fn],type_ignores=[])),str(NEW)+'::actual-finally','exec'),ns)
        failure=await asyncio.wait_for(ns['actual_cleanup'](),2)
        need(failure=='STORAGE_ROLE_CYCLE_NOT_OBSERVED' and native.stops==1,'ORIGINAL_FAILURE_FROZEN_OWN_NATIVE_STOP_ONCE')
        return {'writes':native.writes,'failed_closed':True,'stop_count':native.stops,'failure':failure}


async def late_valid_terminal():
    with tempfile.TemporaryDirectory(prefix='late-',dir=D) as tmp:
        clock=[100.0]
        class Late(Native):
            async def tick(self):
                # Реальный valid terminal существует, но tick/receipt пересёк ИСХОДНЫЙ until.
                self.complete(0);clock[0]+=3.0;await asyncio.sleep(0)
        native=Late(Path(tmp));cls=source_class(NEW,native)
        for method in ('command','_await_control_terminal','_bounded_control_terminal','storage_roundtrip'):
            getattr(cls,method).__globals__['time']=types.SimpleNamespace(monotonic=lambda:clock[0],time=time.time)
        actor=actor_instance(cls,native,.01)
        result=(await asyncio.gather(actor.storage_roundtrip(0),return_exceptions=True))[0]
        need(isinstance(result,BaseException) and native.writes==[0] and actor._native_control_unusable,'LATE_VALID_TERMINAL_MUST_BLOCK_REVERSE')
        need(native.terminal==[0] and actor.service_queue.failed_closed and actor.completed_commands==0,'LATE_VALID_TERMINAL_NO_INGEST_CREDIT')
        return {'valid_step_exists':True,'crossed_original_until':True,'writes':native.writes,'failed_closed':True,'completed_commands':0}


async def cancelled_request_retention(status):
    with tempfile.TemporaryDirectory(prefix='receipt-',dir=D) as tmp:
        class RequestNative(Native):
            def complete(self,seq,fatal=False):
                super().complete(seq,fatal)
                if seq==0:
                    path=self.directory/'step-0000.json';row=json.loads(path.read_text())
                    row['status']=status;row['response']={'operation':row['operation'],'error':'participant-busy' if status=='response_error' else None}
                    path.write_text(json.dumps(row))
        native=RequestNative(Path(tmp));cls=source_class(NEW,native);actor=actor_instance(cls,native)
        worker=asyncio.create_task(actor.request('storage',command='DepositPersonal'))
        await native.dispatched.wait();worker.cancel();await asyncio.sleep(.02)
        need(native.writes==[0] and not native.overlaps,'CANCELLED_REQUEST_ONE_INITIAL_WRITE')
        native.complete(0);outcome=(await asyncio.gather(worker,return_exceptions=True))[0]
        need(isinstance(outcome,asyncio.CancelledError),'CALLER_REMAINS_CANCELLED_NO_RETURNED_SUCCESS')
        proof=actor.cancelled_terminal_proof;original=native.directory/'step-0000.json';raw=Path(proof['path']);digest=sha(original)
        need(raw.read_bytes()==original.read_bytes() and raw!=original,'CREATE_NEW_BYTEEXACT_COPY')
        need(proof is not None and proof['sha256']==digest and proof['status']==status and proof['kind']=='request','EXACT_CANCELLED_RECEIPT_PIN')
        need(raw not in actor.steps,'COPY_OUTSIDE_DEQUE8')
        for _ in range(9):await actor.command('move',x=-7.5,z=-3,tolerance=.08,sprint=False)
        need(raw.exists() and sha(raw)==digest and len(actor.steps)==8,'RAW_PIN_SURVIVES_NINE_CLEANUP_CONTROLS')
        original.write_text(json.dumps({'failure':'CONTROL_SEQUENCE_OR_DEADLINE','sequence':0}))
        need(sha(raw)==digest,'COPY_UNCHANGED_AFTER_MODELED_CURRENT_STEP_EXPIRY')
        need(len(native.writes)==10 and not native.overlaps and actor.request_busy_counts['retry_attempts']==0 and actor.request_busy_counts['successful_requests']==0,'NO_REQUEST_RETRY_OR_CALLER_SUCCESS_CREDIT')
        need(actor.storage_deposits==0 and actor.storage_withdrawals==0,'NO_STORAGE_CALLER_BUSINESS_COUNTER_CREDIT')
        need(actor.counts['storage']==(status=='response_received'),'NATIVE_ACK_FACT_COUNTER_PRESERVED')
        return {'status':status,'raw_retained_after_cleanup_moves':9,'caller_cancelled':True,'retry_attempts':0,'caller_success':0,'native_storage_ack_fact':actor.counts['storage']}


async def early_native_stop_before_slow_peer():
    with tempfile.TemporaryDirectory(prefix='early-stop-',dir=D) as tmp:
        event=asyncio.Event();ordered=[]
        class Early(Native):
            async def stop(self):
                await super().stop();ordered.append('early-stop');event.set()
        class Slow(Native):
            async def stop(self):await super().stop();ordered.append('slow-stop')
        natives=[Early(Path(tmp)/'early'),Slow(Path(tmp)/'slow')]
        cls=source_class(NEW,natives[0]);actors=[actor_instance(cls,n) for n in natives]
        for i,a in enumerate(actors):
            a.ordinal=i;a.final_snapshot={};a.client.lease=None;a.client.metrics={'lease_cleanup_confirmed':True}
        async def early_worker():
            try:await asyncio.Future()
            except asyncio.CancelledError:ordered.append('early-terminal');return
        async def slow_worker():
            try:await asyncio.Future()
            except asyncio.CancelledError:
                # This must finish only AFTER early client's own stop, before global all-worker completion.
                await event.wait();ordered.append('slow-terminal');return
        workers=[asyncio.create_task(early_worker()),asyncio.create_task(slow_worker())];await asyncio.sleep(0)
        tree=ast.parse(NEW.read_text());final=next(n.finalbody for n in ast.walk(tree) if isinstance(n,ast.Try) and any(isinstance(x,ast.Assign) and any(isinstance(t,ast.Name) and t.id=='cleanup_started' for t in x.targets) for x in n.finalbody))
        class Closed:
            def close(self):pass
        ns={'asyncio':asyncio,'time':time,'actors':actors,'workers':workers,'start_tasks':[],'live':actors,'stop':asyncio.Event(),'stream':Closed(),'lock':Closed(),'summary':lambda final:{'complete':False},'safe_error':lambda e:type(e).__name__}
        fn=ast.AsyncFunctionDef(name='actual_cleanup',args=ast.arguments(posonlyargs=[],args=[],kwonlyargs=[],kw_defaults=[],defaults=[]),body=ast.parse("failure='STORAGE_ROLE_CYCLE_NOT_OBSERVED'\nmeasured_at=1\nmeasured_end=None").body+final+[ast.Return(value=ast.Name(id='failure',ctx=ast.Load()))],decorator_list=[])
        exec(compile(ast.fix_missing_locations(ast.Module(body=[fn],type_ignores=[])),str(NEW)+'::two-actor-actual-finally','exec'),ns)
        failure=await asyncio.wait_for(ns['actual_cleanup'](),2)
        need(failure=='STORAGE_ROLE_CYCLE_NOT_OBSERVED' and all(n.stops==1 for n in natives),'BOTH_OWN_NATIVE_STOP_EXACTLY_ONCE')
        need(ordered==['early-terminal','early-stop','slow-terminal','slow-stop'],'EARLY_STOP_BEFORE_SLOW_PEER_TERMINAL')
        return {'order':ordered,'own_stop_counts':[n.stops for n in natives],'original_failure_preserved':True}

async def main():
    results={'old_cancel_before_terminal_negative':await cancellation(OLD,True),
             'new_cancel_before_terminal':await cancellation(NEW,False),
             'new_fatal_terminal':await fatal_terminal(),
             'new_missing_terminal_and_actual_finally_stop':await missing_terminal(),
             'new_late_valid_terminal':await late_valid_terminal(),
             'cancelled_response_error_retained':await cancelled_request_retention('response_error'),
             'cancelled_committed_ACK_retained':await cancelled_request_retention('response_received'),
             'early_native_stop_before_slow_peer':await early_native_stop_before_slow_peer()}
    report={'status':'ACTUAL_EXTRACTED_CANCEL_TERMINAL_BARRIER_SCOPED_PASS_NOT_RUNTIME_OR_COVERAGE_PASS',
            'sources':PROOFS,'cases':results,'all_actual_method_bodies_unmodified':True,
            'test_native_is_controlled_barrier_not_game_or_SQL':True,'no_deadline_or_coverage_relaxation':True}
    with (D/'terminal-control-tests-result-r4.json').open('x') as f:json.dump(report,f,indent=2);f.write('\n')
    print(json.dumps({'status':report['status'],'cases':len(results)}))
asyncio.run(main())
