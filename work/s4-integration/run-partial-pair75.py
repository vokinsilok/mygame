#!/usr/bin/env python3
"""Адресный native retest пары Mac75/ARM58; source/role/inventory строгие, общий QA18."""
from pathlib import Path
import argparse,base64,contextlib,hashlib,importlib.util,json,os,secrets,select,signal,socket,sys,time,uuid

sys.dont_write_bytecode=True
ROOT=Path('/Users/vokinsilok/DevGame')
spec=importlib.util.spec_from_file_location('s4_existing_recovery',ROOT/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
FROZEN=ROOT/'work/s3-t3-integration/candidate-75-s4-world'
RELEASES=ROOT/'work/s4-integration/local-release18'
PROFILE='s4.0.0-dev';PROFILE_SHA=hashlib.sha256(PROFILE.encode()).hexdigest()
RUN='t4-world-migration-r1';WORLD='627b1fae-7420-4177-9128-3ad5e7bab657'
def profile_env(values,container=False):
 env=rec.environment(values,container);env['DEVGAME_PROFILE_REVISION']=PROFILE;return env
def child_env(values):
 env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','PG','ASPNETCORE_','UNITY_'))};env.update(profile_env(values));return env
FROZEN_SERVER_SHA=None
FROZEN_CLIENT_SHA=None
def frozen_server():
 manifest=FROZEN/'frozen-LinuxARM64r58.json'
 rec.require(FROZEN_SERVER_SHA and not manifest.is_symlink() and manifest.is_file() and 2<=manifest.stat().st_size<=8*1024*1024 and rec.file_hash(manifest)==FROZEN_SERVER_SHA,'S4_BOOT_SINGLE_SERVER_PROOF_SHA')
 freeze=json.loads((FROZEN/'FREEZE.json').read_text());pins_path=FROZEN/'source-pins.json';pins=json.loads(pins_path.read_text())
 rec.require(freeze['candidate']==75 and rec.file_hash(pins_path)==freeze['source_sha256'] and len(pins)==freeze['files'],'S4_BOOT_SOURCE_FREEZE')
 for path,expected in pins.items():
  target=ROOT/path;rec.require(target.resolve().is_relative_to(ROOT.resolve()) and rec.file_hash(target)==expected,'S4_BOOT_SOURCE_DRIFT')
 build=json.loads((FROZEN/'build-LinuxARM64r58.json').read_text())
 rec.require(build['exit_code']==0 and build['sources_unchanged'] is True and build['timed_out'] is False,'S4_BOOT_REAL_SERVER_BUILD_REQUIRED')
 row=json.loads(manifest.read_text());root=Path(row['path']);rec.require(root==FROZEN/'FrozenBuilds/LinuxARM64r58' and row['executable']=='DevGameS4Server','S4_BOOT_SERVER_PATH')
 rec.require(row['marker']['role']=='server' and row['marker']['network_protocol']==205 and row['marker']['profile_revision']==PROFILE,'S4_BOOT_SERVER_PROFILE')
 for path,expected in row['files'].items():rec.require(rec.file_hash(root/path)==expected,'S4_BOOT_SERVER_DRIFT')
 rec.require(row['marker']['world_manifest_sha256']==json.loads((FROZEN/'READINESS.json').read_text())['manifestSha256'],'S4_BOOT_SERVER_WORLD_CONTENT')
 client_manifest=FROZEN/'frozen-Mac75.json';rec.require(FROZEN_CLIENT_SHA and client_manifest.is_file() and not client_manifest.is_symlink() and rec.file_hash(client_manifest)==FROZEN_CLIENT_SHA,'S4_PAIR_CLIENT_PROOF_SHA')
 client=json.loads(client_manifest.read_text());client_root=Path(client['path']);rec.require(client_root==FROZEN/'FrozenBuilds/Mac75' and client['executable']=='DevGameS4.app/Contents/MacOS/DevGameS4','S4_PAIR_CLIENT_PATH')
 client_build=json.loads((FROZEN/'build-Mac75.json').read_text());rec.require(client_build['exit_code']==0 and client_build['sources_unchanged'] and not client_build['timed_out'],'S4_PAIR_REAL_CLIENT_BUILD')
 rec.require(client['marker']['role']=='client' and client['marker']['network_protocol']==205 and client['marker']['profile_revision']==PROFILE and client['marker']['world_manifest_sha256']==row['marker']['world_manifest_sha256'],'S4_PAIR_SAME_SOURCE_PROFILE_CONTENT')
 for path,expected in client['files'].items():rec.require(rec.file_hash(client_root/path)==expected,'S4_PAIR_CLIENT_DRIFT')
 return root

class Route(rec.Route):
 def __init__(self,values,ack_fault=None):
  super().__init__(values);self.build=frozen_server();self.name='devgame-s3-recovery-'+secrets.token_hex(6);self.ack_fault=ack_fault
 def start_common(self):
  if self.common and self.common.poll() is None:return
  with socket.socket() as probe:rec.require(probe.connect_ex(('127.0.0.1',self.values['common_port']))!=0,'S4_COMMON_PORT_BUSY')
  selected=rec.iso.read_json(RELEASES/'selected.json');rec.require(selected['compatibility']['profile_revision']==PROFILE and selected['compatibility']['profile_id']=='s4' and selected['compatibility']['profile_sha256']==PROFILE_SHA,'S4_LOCAL_RELEASE_REQUIRED')
  env=child_env(self.values);env['DEVGAME_RELEASE_ROOT']=str(RELEASES)
  self.common,_=self.spawn(['dotnet',str(ROOT/'apps/common-server/bin/Release/net10.0/CommonServer.dll')],env,'s4-common')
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
  fault_args=[]
  if self.ack_fault:
   operation,phase=self.ack_fault
   env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S4_T4_ACK_FAULT='1',DEVGAME_S4_T4_ACK_FAULT_OPERATION=operation,DEVGAME_S4_T4_ACK_FAULT_PHASE=phase)
   fault_args=['--s4-t4-ack-fault-operation',operation,'--s4-t4-ack-fault-phase',phase]
  transport=ROOT.parent/'DevGame-local-s2/transport';rec.iso.private_directory(transport)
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
      'purpose':'devgame-s4-runtime-copy-v1','run_id':self.values['run_id'],'server_id':WORLD,'profile':PROFILE,'network_protocol':205,
      'world_container':self.name,'world_owner':self.owner,'world_image':self.image,'world_log':str(path),'common_pid':self.common.pid if self.common else None,
      'world_pid':self.world.pid,'server_only_manifest_sha256':rec.file_hash(FROZEN/'frozen-LinuxARM64r58.json'),'client_manifest_sha256':rec.file_hash(FROZEN/'frozen-Mac75.json'),'source_flat_pins_sha256':rec.file_hash(FROZEN/'source-pins.json'),'runtime_ready':True,'native_login_checked':False,'all_three_coherent_verified':False,'scope':'PARTIAL_SAME_SOURCE_PAIR_DISCONNECT_RETEST_NOT_FULL_GATE_PASS','source_data_deleted':False,
      'ack_fault':None if not self.ack_fault else {'operation':self.ack_fault[0],'phase':self.ack_fault[1],'injection_observed':False}})
     print('S4_WORLD_READY '+PROFILE+'; native admission/game not yet verified',flush=True);return
    time.sleep(.2)
   raise RuntimeError('S4_WORLD_READY_TIMEOUT')
  finally:private.unlink(missing_ok=True)

def main():
 global FROZEN_SERVER_SHA,FROZEN_CLIENT_SHA
 parser=argparse.ArgumentParser(description='Адресный disconnect/reconnect на согласованной паре Mac75/ARM58; без Windows/полного T4 PASS.')
 parser.add_argument('--server-proof-sha256',required=True);parser.add_argument('--client-proof-sha256',required=True);parser.add_argument('--seconds',type=int,default=600);args=parser.parse_args()
 rec.require(len(args.server_proof_sha256)==64 and all(c in '0123456789abcdef' for c in args.server_proof_sha256),'S4_BOOT_CANONICAL_SHA')
 FROZEN_SERVER_SHA=args.server_proof_sha256
 rec.require(len(args.client_proof_sha256)==64 and all(c in '0123456789abcdef' for c in args.client_proof_sha256) and 60<=args.seconds<=900,'S4_PAIR_ARGS');FROZEN_CLIENT_SHA=args.client_proof_sha256
 values,source=rec.load_recovery(RUN);rec.require(values['server']==WORLD and values['source_run']=='t3-visual-corpse-s3b-r1' and values['run_id']!=source['run_id'] and values['reuse_source_ports'] is False and (values['common_port'],values['world_port'])==(5380,8077),'S4_ONLY_VERIFIED_CLONE')
 equality=rec.iso.read_json(rec.iso.run_path(RUN)/'evidence/restore-equality.json',private=True);rec.require(equality['typed_equality'] and equality['all_persisted_table_digests_equal'] and equality['source_data_deleted'] is False,'S4_RESTORED_EQUALITY_REQUIRED')
 with contextlib.ExitStack() as stack:
  stack.enter_context(rec.lock(rec.iso.run_path(RUN)/'.route.lock'));rec.ports_free(5380,8077)
  for which in ('common','world'):rec.marker(values,which)
  # Только idle-sleep assertion на срок этого процесса; display/auth/power settings не меняются.
  inhibitor=rec.subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(os.getpid())],stdout=rec.subprocess.DEVNULL,stderr=rec.subprocess.DEVNULL)
  def stop_inhibitor():
   if inhibitor.poll() is None:inhibitor.terminate()
   try:inhibitor.wait(timeout=5)
   except rec.subprocess.TimeoutExpired:inhibitor.kill();inhibitor.wait(timeout=5)
  stack.callback(stop_inhibitor)
  route=Route(values,None)
  rec.write(route.directory/'evidence'/('s4-idle-assertion-'+route.session+'.json'),{'purpose':'devgame-s4-bounded-idle-assertion-v1','owner_pid':os.getpid(),'inhibitor_pid':inhibitor.pid,'candidate':75,'scope':'only while this bounded partial-pair process runs; display/auth/power settings unchanged','deadline_seconds':args.seconds})
  try:
   route.start_common();route.start_world();print('S4_PARTIAL_PAIR_READY; same-source Mac75/ARM58, Windows/fullgate notverified; stdinstatus/world-restart/quit',flush=True)
   deadline=time.monotonic()+args.seconds
   while time.monotonic()<deadline:
    ready,_,_=select.select([sys.stdin],[],[],.2)
    if ready:
     line=sys.stdin.readline()
     if not line or line.strip()=='quit':break
     rec.require(line.strip() in {'status','world-restart','world-stop','world-start'},'S4_PAIR_COMMAND');route.command(line.strip())
   else:print('S4_PAIR_DEADLINE_STOP',flush=True)
  finally:route.close()
if __name__=='__main__':
 for sig in (signal.SIGTERM,signal.SIGHUP):signal.signal(sig,lambda *_:(_ for _ in ()).throw(KeyboardInterrupt()))
 main()
