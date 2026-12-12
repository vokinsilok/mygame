#!/usr/bin/env python3
"""Ограниченный запуск S4 только на подтверждённой копии прежнего мира."""
from pathlib import Path
import argparse,base64,contextlib,hashlib,importlib.util,json,os,secrets,select,signal,socket,sys,time

sys.dont_write_bytecode=True
ROOT=Path('/Users/vokinsilok/DevGame')
spec=importlib.util.spec_from_file_location('s4_existing_recovery',ROOT/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
FROZEN=ROOT/'work/s3-t3-integration/candidate-66-s4-world'
RELEASES=ROOT/'work/s4-integration/local-release'
PROFILE='s4.0.0-dev';PROFILE_SHA=hashlib.sha256(PROFILE.encode()).hexdigest()
RUN='t4-world-migration-r1';WORLD='627b1fae-7420-4177-9128-3ad5e7bab657'
def profile_env(values,container=False):
 env=rec.environment(values,container);env['DEVGAME_PROFILE_REVISION']=PROFILE;return env
def child_env(values):
 env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','PG','ASPNETCORE_','UNITY_'))};env.update(profile_env(values));return env
def frozen_server():
 proof=rec.iso.read_json(FROZEN/'FROZEN_BUILD_HASHES.json');rec.require(proof['profile']==PROFILE and proof['network_protocol']==205,'S4_FROZEN_PROFILE')
 row=proof['builds']['LinuxARM64r51'];root=Path(row['path']);rec.require(root==FROZEN/'FrozenBuilds/LinuxARM64r51' and row['executable']=='DevGameS4Server','S4_FROZEN_SERVER_PATH')
 for path,expected in row['files'].items():rec.require(rec.file_hash(root/path)==expected,'S4_FROZEN_SERVER_DRIFT')
 rec.require(row['marker']['world_manifest_sha256']==json.loads((FROZEN/'READINESS.json').read_text())['manifestSha256'],'S4_SERVER_WORLD_CONTENT')
 return root

class Route(rec.Route):
 def __init__(self,values):
  super().__init__(values);self.build=frozen_server();self.name='devgame-s3-recovery-'+secrets.token_hex(6)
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
  transport=ROOT.parent/'DevGame-local-s2/transport';rec.iso.private_directory(transport)
  for file,key in (('server-cert.pem','DEVGAME_S2_TLS_CERTIFICATE_BASE64'),('server-key.pem','DEVGAME_S2_TLS_PRIVATE_KEY_BASE64')):
   p=rec.private_file(transport/file,65536);env[key]=base64.b64encode(p.read_bytes()).decode('ascii')
  private=self.directory/'private'/('.s4-env-'+secrets.token_hex(8));rec.require(not any('\n' in str(v) or '\r' in str(v) for v in env.values()),'S4_ENV_MULTILINE');rec.iso.private_write(private,''.join(k+'='+str(v)+'\n' for k,v in env.items()))
  command=rec.DOCKER+['run','--rm','--init','--sig-proxy=false','--platform','linux/arm64','--name',self.name,
   '--label','devgame.s3.recovery='+rec.PURPOSE,'--label','devgame.s3.run='+self.values['run_id'],'--label','devgame.s3.owner='+self.owner,
   '--cap-drop','ALL','--security-opt','no-new-privileges','--read-only','--tmpfs','/tmp:rw,nosuid,size=256m',
   '--publish',f"127.0.0.1:{self.values['world_port']}:7777/udp",'--env-file',str(private),'--mount','type=bind,src='+str(self.build)+',dst=/game,readonly',
   '--entrypoint','/game/DevGameS4Server',self.image,'--s1-server','--s4-world']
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
      'world_pid':self.world.pid,'frozen_manifest_sha256':rec.file_hash(FROZEN/'FROZEN_BUILD_HASHES.json'),'runtime_ready':True,'native_login_checked':False,'source_data_deleted':False})
     print('S4_WORLD_READY '+PROFILE+'; native admission/game not yet verified',flush=True);return
    time.sleep(.2)
   raise RuntimeError('S4_WORLD_READY_TIMEOUT')
  finally:private.unlink(missing_ok=True)

def main():
 parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--seconds',type=int,default=1800);args=parser.parse_args();rec.require(60<=args.seconds<=7200,'S4_RUNTIME_BOUNDED_DEADLINE')
 values,source=rec.load_recovery(RUN);rec.require(values['server']==WORLD and values['source_run']=='t3-visual-corpse-s3b-r1' and values['run_id']!=source['run_id'] and values['reuse_source_ports'] is False and (values['common_port'],values['world_port'])==(5380,8077),'S4_ONLY_VERIFIED_CLONE')
 equality=rec.iso.read_json(rec.iso.run_path(RUN)/'evidence/restore-equality.json',private=True);rec.require(equality['typed_equality'] and equality['all_persisted_table_digests_equal'] and equality['source_data_deleted'] is False,'S4_RESTORED_EQUALITY_REQUIRED')
 with contextlib.ExitStack() as stack:
  stack.enter_context(rec.lock(rec.iso.run_path(RUN)/'.route.lock'));rec.ports_free(5380,8077)
  for which in ('common','world'):rec.marker(values,which)
  route=Route(values);deadline=time.monotonic()+args.seconds
  try:
   route.start_common();route.start_world();print('S4_ROUTE_READY; stdin world-restart/world-stop/world-start/status/quit',flush=True)
   while time.monotonic()<deadline:
    ready,_,_=select.select([sys.stdin],[],[],.2)
    if ready:
     line=sys.stdin.readline()
     if not line or line.strip()=='quit':break
     rec.require(line.strip() in {'world-restart','world-stop','world-start','status'},'S4_RUNTIME_COMMAND');route.command(line.strip())
   else:print('S4_RUNTIME_DEADLINE; stopping owned processes',flush=True)
  finally:route.close()
if __name__=='__main__':
 for sig in (signal.SIGTERM,signal.SIGHUP):signal.signal(sig,lambda *_:(_ for _ in ()).throw(KeyboardInterrupt()))
 main()
