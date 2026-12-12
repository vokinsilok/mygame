#!/usr/bin/env python3
"""Ограниченный запуск S4 только на подтверждённой копии прежнего мира."""
from pathlib import Path
import argparse,base64,contextlib,hashlib,importlib.util,json,os,secrets,select,signal,socket,sys,time,uuid

sys.dont_write_bytecode=True
ROOT=Path('/Users/vokinsilok/DevGame')
spec=importlib.util.spec_from_file_location('s4_existing_recovery',ROOT/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
FROZEN=ROOT/'work/s3-t3-integration/candidate-101-s5-world'
RELEASES=ROOT/'work/s4-integration/local-release42'
PROFILE='s5.0.0-dev';PROFILE_SHA=hashlib.sha256(PROFILE.encode()).hexdigest()
RUN='t4-world-migration-r1';WORLD='627b1fae-7420-4177-9128-3ad5e7bab657'
def profile_env(values,container=False):
 env=rec.environment(values,container);env['DEVGAME_PROFILE_REVISION']=PROFILE;return env
def child_env(values):
 env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','PG','ASPNETCORE_','UNITY_'))};env.update(profile_env(values));return env
def frozen_server():
 witness=rec.iso.read_json(FROZEN/'compile-witness.json')
 manifest=FROZEN/'FROZEN_BUILD_HASHES.json'
 rec.require(witness.get('candidate')==101 and witness.get('all_three_compiled_from_same_sources') is True and
  witness.get('build_manifest_sha256')=='334f96ca8fec48afbc54e13a7fd8c6098eb582e2ca58d3f03c9cdb7ce9724c44' and
  not manifest.is_symlink() and manifest.is_file() and 2<=manifest.stat().st_size<=8*1024*1024 and
  rec.file_hash(manifest)==witness['build_manifest_sha256'],'S4_FROZEN_INVENTORY_PROOF')
 # Three complete public runtime inventories exceed the private config reader's1MiB bound.
 proof=json.loads(manifest.read_text());rec.require(proof['profile']==PROFILE and proof['network_protocol']==210,'S4_FROZEN_PROFILE')
 row=proof['builds']['LinuxARM64r84'];root=Path(row['path']);rec.require(root==FROZEN/'FrozenBuilds/LinuxARM64r84' and row['executable']=='DevGameS4Server','S4_FROZEN_SERVER_PATH')
 for path,expected in row['files'].items():rec.require(rec.file_hash(root/path)==expected,'S4_FROZEN_SERVER_DRIFT')
 rec.require(row['marker']['world_manifest_sha256']==json.loads((FROZEN/'READINESS.json').read_text())['manifestSha256'],'S4_SERVER_WORLD_CONTENT')
 return root

class Route(rec.Route):
 def __init__(self,values,ack_fault=None,trace_operation=None,malfunction=None):
  super().__init__(values);self.build=frozen_server();self.name='devgame-s3-recovery-'+secrets.token_hex(6);self.ack_fault=ack_fault;self.trace_operation=trace_operation;self.malfunction=malfunction
 def start_common(self):
  if self.common and self.common.poll() is None:return
  with socket.socket() as probe:rec.require(probe.connect_ex(('127.0.0.1',self.values['common_port']))!=0,'S4_COMMON_PORT_BUSY')
  bundle=ROOT/'work/s5-completion/common40/BUNDLE.json';rec.require(rec.file_hash(bundle)=='ccd0436cf4d7f466e639dbb9725dec0c80445ba72dbf97fb1ebff8621b81f718','S5_COMMON40_BUNDLE_PIN');compiled=rec.iso.read_json(bundle);rec.require(compiled['exitCode']==0,'S5_COMMON40_COMPILE');base=Path(compiled['path'])
  for file,expected in compiled['files'].items():rec.require(rec.file_hash(base/file)==expected,'S5_COMMON40_BINARY_DRIFT')
  rec.require(rec.file_hash(ROOT/'work/s5-completion/artifact-slots101/PROTOCOL-BINARIES.json')=='17674a91959c1ae9a6d50357d95e928d163d811d83aeb6edbb37e013fa6adc52','S5_PROTOCOL210_BINARY_PROOF')
  selected=rec.iso.read_json(RELEASES/'selected.json');rec.require(selected['compatibility']['profile_revision']==PROFILE and selected['compatibility']['profile_id']=='s5' and selected['compatibility']['profile_sha256']==PROFILE_SHA,'S4_LOCAL_RELEASE_REQUIRED')
  env=child_env(self.values);env['DEVGAME_RELEASE_ROOT']=str(RELEASES)
  self.common,_=self.spawn(['dotnet',str(ROOT/'work/s5-completion/common40/bin/CommonServer.dll')],env,'s4-common')
  deadline=time.monotonic()+30
  while time.monotonic()<deadline:
   rec.require(self.common.poll() is None,'S4_COMMON_EXITED')
   try:
    actual=rec.api(self.values,'releases/current')
    if actual==selected:
     rec.common_owned(self.values);print('S4_COMMON_READY '+PROFILE,flush=True);return
   except Exception:pass
   time.sleep(.2)
  raise RuntimeError('S4_COMMON_READY_TIMEOUT')
 def start_world(self):
  if self.world and self.world.poll() is None:return
  self.build=frozen_server()
  with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as probe:probe.bind(('127.0.0.1',self.values['world_port']))
  env=profile_env(self.values,True)
  for key in ('DEVGAME_PLATFORM_DB','ASPNETCORE_URLS'):env.pop(key,None)
  env.update(DEVGAME_GAME_BIND='0.0.0.0',DEVGAME_GAME_PORT='7777',DEVGAME_LOCAL_CONTAINER='1')
  if self.trace_operation:env['DEVGAME_S5_TRACE_OPERATION']=self.trace_operation # one bounded owned QA operation; never ACK/fault proof
  fault_args=[]
  if self.malfunction:
   account,operations=self.malfunction
   env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S5_QA_WEAPON_MALFUNCTION='1',DEVGAME_S5_QA_MALFUNCTION_ACTOR=account,DEVGAME_S5_QA_MALFUNCTION_OPERATIONS=','.join(operations))
   fault_args+=['--s5-qa-weapon-malfunction',','.join(operations)]
  if self.ack_fault:
   operation,phase=self.ack_fault
   env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S4_T4_ACK_FAULT='1',DEVGAME_S4_T4_ACK_FAULT_OPERATION=operation,DEVGAME_S4_T4_ACK_FAULT_PHASE=phase)
   fault_args+=['--s4-t4-ack-fault-operation',operation,'--s4-t4-ack-fault-phase',phase]
  transport=ROOT.parent/'DevGame-local-s4/transport-20261209';rec.iso.private_directory(transport)
  for file,key in (('server-cert.pem','DEVGAME_S2_TLS_CERTIFICATE_BASE64'),('server-key.pem','DEVGAME_S2_TLS_PRIVATE_KEY_BASE64')):
   p=rec.private_file(transport/file,65536);env[key]=base64.b64encode(p.read_bytes()).decode('ascii')
  private=self.directory/'private'/('.s4-env-'+secrets.token_hex(8));rec.require(not any('\n' in str(v) or '\r' in str(v) for v in env.values()),'S4_ENV_MULTILINE');rec.iso.private_write(private,''.join(k+'='+str(v)+'\n' for k,v in env.items()))
  command=rec.DOCKER+['run','--rm','--init','--sig-proxy=false','--platform','linux/arm64','--name',self.name,
   '--label','devgame.s3.recovery='+rec.PURPOSE,'--label','devgame.s3.run='+self.values['run_id'],'--label','devgame.s3.owner='+self.owner,
   '--cap-drop','ALL','--security-opt','no-new-privileges','--read-only','--tmpfs','/tmp:rw,nosuid,size=256m',
   '--publish',f"127.0.0.1:{self.values['world_port']}:7777/udp",'--env-file',str(private),'--mount','type=bind,src='+str(self.build)+',dst=/game,readonly',
   '--entrypoint','/game/DevGameS4Server',self.image,'--s1-server','--s4-world']+fault_args
  try:
   self.world,path=self.spawn(command,child_env(self.values),'s4-world');deadline=time.monotonic()+240
   while time.monotonic()<deadline:
    rec.require(self.world.poll() is None,'S4_WORLD_EXITED')
    with path.open('rb') as f:f.seek(max(0,path.stat().st_size-131072));tail=f.read().decode(errors='replace')
    rec.require('S1_SERVER_BOOT_FAILED' not in tail,'S4_WORLD_BOOT_FAILED')
    if 'S1_SERVER_READY '+PROFILE in tail:
     rec.write(self.directory/'evidence'/('s4-runtime-'+self.session+'-'+str(self.count)+'.json'),{
      'purpose':'devgame-s4-runtime-copy-v1','run_id':self.values['run_id'],'server_id':WORLD,'profile':PROFILE,'network_protocol':210,
      'world_container':self.name,'world_owner':self.owner,'world_image':self.image,'world_log':str(path),'common_pid':self.common.pid if self.common else None,
      'world_pid':self.world.pid,'frozen_manifest_sha256':rec.file_hash(FROZEN/'FROZEN_BUILD_HASHES.json'),'runtime_ready':True,'native_login_checked':False,'source_data_deleted':False,
      'ack_fault':None if not self.ack_fault else {'operation':self.ack_fault[0],'phase':self.ack_fault[1],'injection_observed':False}})
     print('S4_WORLD_READY '+PROFILE+'; native admission/game not yet verified',flush=True);return
    time.sleep(.2)
   raise RuntimeError('S4_WORLD_READY_TIMEOUT')
  finally:private.unlink(missing_ok=True)

def main():
 parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--seconds',type=int,default=1800)
 parser.add_argument('--malfunction-case',action='store_true',help='Two pinned Fire operations of one owned local QA actor only; controlled fault, not sampled probability proof')
 parser.add_argument('--defer-world',action='store_true',help='Start only common; install the signed client before world-start/migration')
 parser.add_argument('--trace-operation',help='One canonical owned QA operation; bounded debug server trace only')
 parser.add_argument('--ack-fault-operation');parser.add_argument('--ack-fault-phase',choices=['event','work','direct'])
 args=parser.parse_args();rec.require(60<=args.seconds<=7200,'S4_RUNTIME_BOUNDED_DEADLINE')
 rec.require(bool(args.ack_fault_operation)==bool(args.ack_fault_phase),'S4_ACK_FAULT_PAIR_REQUIRED')
 trace_operation=None
 if args.trace_operation:
  trace=uuid.UUID(args.trace_operation);rec.require(trace.int!=0 and str(trace)==args.trace_operation,'S5_TRACE_CANONICAL_OPERATION');trace_operation=str(trace)
 ack_fault=None
 if args.ack_fault_operation:
  operation=uuid.UUID(args.ack_fault_operation);rec.require(operation.int!=0 and str(operation)==args.ack_fault_operation,'S4_ACK_FAULT_CANONICAL_OPERATION')
  ack_fault=(str(operation),args.ack_fault_phase)
 values,source=rec.load_recovery(RUN);rec.require(values['server']==WORLD and values['source_run']=='t3-visual-corpse-s3b-r1' and values['run_id']!=source['run_id'] and values['reuse_source_ports'] is False and (values['common_port'],values['world_port'])==(5380,8077),'S4_ONLY_VERIFIED_CLONE')
 equality=rec.iso.read_json(rec.iso.run_path(RUN)/'evidence/restore-equality.json',private=True);rec.require(equality['typed_equality'] and equality['all_persisted_table_digests_equal'] and equality['source_data_deleted'] is False,'S4_RESTORED_EQUALITY_REQUIRED')
 with contextlib.ExitStack() as stack:
  stack.enter_context(rec.lock(rec.iso.run_path(RUN)/'.route.lock'));rec.ports_free(5380,8077)
  for which in ('common','world'):rec.marker(values,which)
  # Ограниченный idle assertion принадлежит только этому QA-процессу.
  inhibitor=rec.subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(os.getpid())],stdout=rec.subprocess.DEVNULL,stderr=rec.subprocess.DEVNULL)
  def stop_inhibitor():
   if inhibitor.poll() is None:inhibitor.terminate()
   try:inhibitor.wait(timeout=5)
   except rec.subprocess.TimeoutExpired:inhibitor.kill();inhibitor.wait(timeout=5)
  stack.callback(stop_inhibitor)
  rec.require(not args.malfunction_case or ack_fault is None,'S5_SEPARATE_FAULT_CASES')
  malfunction=('30ef6886-39ac-4c25-a75a-687bf4df6706',['415a46ad-deb5-5d78-b612-dcff2b43af60', '43dc459c-b4e4-53bb-aba2-13650a31cb66']) if args.malfunction_case else None
  route=Route(values,ack_fault,trace_operation,malfunction);deadline=time.monotonic()+args.seconds
  rec.write(route.directory/'evidence'/('s4-idle-assertion-'+route.session+'.json'),{'purpose':'devgame-s4-bounded-idle-assertion-v1','candidate':101,'owner_pid':os.getpid(),'inhibitor_pid':inhibitor.pid,'deadline_seconds':args.seconds,'scope':'only this owned bounded process; display/auth/power settings unchanged'})
  try:
   route.start_common()
   if not args.defer_world:route.start_world()
   print('S5_ROUTE_READY; world deferred='+str(args.defer_world)+'; stdin world-restart/world-stop/world-start/status/quit',flush=True)
   while time.monotonic()<deadline:
    ready,_,_=select.select([sys.stdin],[],[],.2)
    if ready:
     line=sys.stdin.readline()
     if not line or line.strip()=='quit':break
     rec.require(line.strip() in {'world-restart','world-stop','world-start','status'},'S4_RUNTIME_COMMAND');route.command(line.strip())
   else:print('S4_RUNTIME_DEADLINE; stopping owned processes',flush=True)
  finally:
   route.close()
   rec.write(route.directory/'evidence'/('s4-route-stopped-'+route.session+'.json'),{'purpose':'devgame-s4-owned-route-stop-v1','candidate':101,'session':route.session,'owner_pid':os.getpid(),'route_close_returned':True,'world_child_returncode':route.world.poll() if route.world else None,'common_child_returncode':route.common.poll() if route.common else None,'source_data_deleted':False,'scope':'owned route stop observed; not parent exit code or gameplay PASS'})
if __name__=='__main__':
 for sig in (signal.SIGTERM,signal.SIGHUP):signal.signal(sig,lambda *_:(_ for _ in ()).throw(KeyboardInterrupt()))
 main()
