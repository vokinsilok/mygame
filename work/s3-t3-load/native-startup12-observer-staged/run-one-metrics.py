"""Один native route: observer IPC/HTTP timings, исходные heartbeat12/start25 не меняются."""
from pathlib import Path
import hashlib,importlib.util,json,sys,time
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
source=R/'work/s3-t3-load/lease-confirmation-v12-staged/gameplay-probe-lease-confirmation.py'
assert hashlib.sha256(source.read_bytes()).hexdigest()=='9e4ab176b2e72fba6aeb216460d0d7455c7ea4eeaeaf9af32f49c31c4273b99b'
spec=importlib.util.spec_from_file_location('startup_observed_original_sdk',source);n=importlib.util.module_from_spec(spec);spec.loader.exec_module(n)
events=[];t0=time.monotonic();trace=P/'Root42-startup12-one-metrics-events.json'
assert not trace.exists()
def note(client,kind,**fields):
    assert len(events)<300
    events.append({'elapsed_seconds':time.monotonic()-t0,'kind':kind,**fields})
    value={'purpose':'ROOT_ONE_NATIVE_STARTUP_TIMING_NO_DEADLINE_CHANGE','source_sha256':hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),'sdk_sha256':hashlib.sha256(source.read_bytes()).hexdigest(),'events':events,'packet_bodies_credentials_or_session_ids_recorded':False}
    assert len(json.dumps(value).encode())<=65536;n.write_private(trace,value)
class Observed(n.NativeClient):
    async def start(self):
        self.args.probe_command_limit=4096
        self.args.probe_status_interval=5
        self.args.probe_metrics_only=True
        return await super().start()
    async def http(self,path,body=None):
        begin=time.monotonic();note(self,'http-begin',path=path)
        try:return await super().http(path,body)
        finally:note(self,'http-end',path=path,seconds=time.monotonic()-begin)
    async def send(self,**packet):
        note(self,'send',packet_kind=packet.get('kind'));return await super().send(**packet)
    async def read(self):
        original=self.proc.stdout.readline
        async def line():
            value=await original()
            if value.startswith(b'{') and len(value)<=n.LIMIT:
                try:packet=json.loads(value,object_pairs_hook=n.unique)
                except (ValueError,UnicodeError):packet=None
                if isinstance(packet,dict) and packet.get('nonce')==self.nonce and packet.get('kind') in ('ping','pong','catalog','select'):
                    note(self,'receive',packet_kind=packet['kind'])
            return value
        self.proc.stdout.readline=line
        return await super().read()
    async def tick(self):
        try:return await super().tick()
        except ValueError as error:
            note(self,'tick-failure',code=str(error),pongs=self.metrics.get('pongs'),last_pong_age=time.monotonic()-self.last_pong,known_lease=self.lease is not None,reader_done=self.reader.done() if self.reader else None,reader_error=self.error,process_exit=self.proc.returncode if self.proc else None)
            raise
    async def stop(self):
        note(self,'stop-begin',pongs=self.metrics.get('pongs'),last_pong_age=time.monotonic()-self.last_pong,known_lease=self.lease is not None)
        await super().stop();note(self,'stop-end',pongs=self.metrics.get('pongs'),native_exit=self.metrics.get('native_exit_code'),lease_cleanup=self.metrics.get('lease_cleanup_confirmed'))
n.NativeClient=Observed
raise SystemExit(n.main())
