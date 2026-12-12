#!/usr/bin/env python3
"""Явный локальный lifecycle только собственного изолированного QA-мира S2."""
import argparse,base64,fcntl,importlib.util,json,os,pathlib,re,select,signal,socket,subprocess,sys,time,urllib.request
ROOT=pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/'tools/s1'))
def module(name,path):
    spec=importlib.util.spec_from_file_location(name,path);value=importlib.util.module_from_spec(spec);spec.loader.exec_module(value);return value
isolated=module('isolated',ROOT/'tools/s2/isolated-world.py')
native=module('native',ROOT/'tools/s1/run-linux-server.py')
DOCKER=['docker','--context','desktop-linux']
class Route:
    def __init__(self,name,phases):
        self.values=isolated.load(name);self.run=name;self.directory=isolated.run_path(name);self.phases=phases
        self.lock=os.open(self.directory/'.route.lock',os.O_WRONLY|os.O_CREAT|os.O_NOFOLLOW,0o600)
        fcntl.flock(self.lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
        self.common=None;self.world=None;self.count=0;self.handled=set();self.session=time.strftime("%Y%m%d-%H%M%S")+"-"+os.urandom(4).hex()
        self.owner=os.urandom(12).hex();self.name='devgame-s2-qa-'+os.urandom(5).hex()
        self.image=json.loads((ROOT/'tools/s1/runtime-image.arm64.lock.json').read_text())['image_id']
        result=subprocess.run(DOCKER+['image','inspect',self.image,'--format','{{.Id}}'],capture_output=True,text=True)
        if result.returncode or result.stdout.strip()!=self.image:raise RuntimeError('QA_IMAGE_UNAVAILABLE')
    def spawn(self,command,env,label):
        self.count+=1;path=self.directory/(self.session+'-'+str(self.count)+'-'+label+'.log')
        fd=os.open(path,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
        with os.fdopen(fd,'w') as log:process=subprocess.Popen(command,env=env,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
        return process,path
    def common_ready(self):
        try:
            opener=urllib.request.build_opener(urllib.request.ProxyHandler({}))
            with opener.open('http://127.0.0.1:5180/s1/v1/releases/current',timeout=2) as response:return json.load(response)['compatibility']['profile_revision']=='s2.0.2-dev'
        except Exception:return False
    def start_common(self):
        if self.common and self.common.poll() is None:return
        with socket.socket() as probe:
            if probe.connect_ex(('127.0.0.1',5180))==0:raise RuntimeError('QA_COMMON_PORT_BUSY')
        env=isolated.child_environment(self.values);env['DEVGAME_RELEASE_ROOT']=str(ROOT.parent/'DevGame-local-s1/releases')
        self.common,_=self.spawn(['dotnet',str(ROOT/'apps/common-server/bin/Release/net10.0/CommonServer.dll')],env,'common')
        deadline=time.monotonic()+30
        while time.monotonic()<deadline:
            if self.common.poll() is not None:raise RuntimeError('QA_COMMON_EXITED')
            if self.common_ready():print('QA_COMMON_READY',flush=True);return
            time.sleep(.2)
        raise RuntimeError('QA_COMMON_TIMEOUT')
    def start_world(self):
        if self.world and self.world.poll() is None:return
        with socket.socket(socket.AF_INET,socket.SOCK_DGRAM) as probe:probe.bind(('127.0.0.1',7877))
        env=isolated.environment(self.values,container=True)
        for key in ('DEVGAME_PLATFORM_DB','ASPNETCORE_URLS'):env.pop(key,None)
        env.update(DEVGAME_GAME_BIND='0.0.0.0',DEVGAME_GAME_PORT='7777',DEVGAME_LOCAL_CONTAINER='1')
        transport=ROOT.parent/'DevGame-local-s2/transport'
        if transport.is_symlink() or transport.stat().st_mode&0o077:raise RuntimeError('QA_TLS_DIRECTORY_REJECTED')
        for file,key in [('server-cert.pem','DEVGAME_S2_TLS_CERTIFICATE_BASE64'),('server-key.pem','DEVGAME_S2_TLS_PRIVATE_KEY_BASE64')]:
            source=transport/file
            if source.is_symlink() or source.stat().st_mode&0o077:raise RuntimeError('QA_TLS_FILE_REJECTED')
            env[key]=base64.b64encode(source.read_bytes()).decode('ascii')
        private=self.directory/('.docker-env-'+os.urandom(6).hex())
        if any('\n' in str(v) or '\r' in str(v) for v in env.values()):raise RuntimeError('QA_ENV_REJECTED')
        isolated.private_write(private,''.join(k+'='+str(v)+'\n' for k,v in env.items()))
        command=DOCKER+['run','--rm','--init','--sig-proxy=false','--platform','linux/arm64','--name',self.name,'--label','devgame.s1.local=true','--label','devgame.s1.owner='+self.owner,'--label','devgame.s2.qa=true','--cap-drop','ALL','--security-opt','no-new-privileges','--read-only','--tmpfs','/tmp:rw,nosuid,size=256m','--publish','127.0.0.1:7877:7777/udp','--env-file',str(private),'--mount','type=bind,src='+str(ROOT/'apps/unity/DevGame/Builds/S1/linux-arm64')+',dst=/game,readonly',self.image,'--s1-server']
        try:self.world,log=self.spawn(command,isolated.child_environment(self.values),'world')
        except Exception:private.unlink(missing_ok=True);raise
        deadline=time.monotonic()+60
        try:
            while time.monotonic()<deadline:
                if self.world.poll() is not None:raise RuntimeError('QA_WORLD_EXITED')
                with log.open('rb') as f:f.seek(max(0,log.stat().st_size-131072));tail=f.read().decode(errors='replace')
                if 'S1_SERVER_BOOT_FAILED' in tail:raise RuntimeError('QA_WORLD_BOOT_FAILED')
                if 'S1_SERVER_READY s2.0.2-dev' in tail:
                    isolated.private_write(self.directory/('runtime-'+self.session+'-'+str(self.count)+'.json'),json.dumps({'world_container':self.name,'world_owner':self.owner,'world_image':self.image,'world_log':str(log),'world_pid':self.world.pid,'common_pid':self.common.pid if self.common else None,'server_id':self.values['server'],'run':self.run,'profile':'s2.0.2-dev','protocol_revision':202}))
                    print('QA_WORLD_READY',flush=True);return
                time.sleep(.2)
            raise RuntimeError('QA_WORLD_TIMEOUT')
        finally:private.unlink(missing_ok=True)
    def stop_world(self):
        native.graceful_stop(self.name,self.owner,self.image)
        if self.world and self.world.poll() is None:self.world.wait(timeout=20)
        state=subprocess.run(DOCKER+['inspect','--format','{{.State.Running}}',self.name],capture_output=True,text=True,timeout=5)
        if state.returncode==0 and state.stdout.strip()!='false':raise RuntimeError('QA_WORLD_STILL_RUNNING')
        if state.returncode and 'no such object:' not in (state.stderr+state.stdout).lower() and 'no such container:' not in (state.stderr+state.stdout).lower():raise RuntimeError('QA_WORLD_STOP_UNCONFIRMED')
        print('QA_WORLD_STOPPED',flush=True)
    def stop_common(self):
        if self.common and self.common.poll() is None:self.common.terminate();self.common.wait(timeout=15)
        print('QA_COMMON_STOPPED',flush=True)
    def command(self,command):
        if command=='world-restart':self.stop_world();self.start_world()
        elif command=='world-stop':self.stop_world()
        elif command=='world-start':self.start_world()
        elif command=='common-stop':self.stop_common()
        elif command=='common-start':self.start_common()
        elif command=='status':print('QA_STATUS common='+str(bool(self.common and self.common.poll() is None))+' world='+str(bool(self.world and self.world.poll() is None)),flush=True)
        else:raise RuntimeError('QA_COMMAND_REJECTED')
    def phase(self):
        if not self.phases:return
        path=self.phases/'request.json'
        if not path.exists():return
        request=isolated.read_json(path,private=True);nonce=request.get('nonce');number=request.get('number')
        if not isinstance(nonce,str) or len(nonce)>128 or not isinstance(number,int):raise RuntimeError('QA_PHASE_REJECTED')
        key=(nonce,number)
        if key in self.handled:return
        if request.get('phase') not in ('world-restart','world-stop','world-start','common-stop','common-start'):raise RuntimeError('QA_PHASE_REJECTED')
        self.command(request['phase']);self.handled.add(key)
        response=self.phases/'response.json';temp=self.phases/('.response-'+os.urandom(6).hex())
        isolated.private_write(temp,json.dumps({'phase':request['phase'],'nonce':nonce,'completed':True}));os.replace(temp,response)
    def close(self):
        try:self.stop_world()
        finally:
            try:self.stop_common()
            finally:os.close(self.lock)
def main():
    parser=argparse.ArgumentParser(description=__doc__);parser.add_argument('--run',required=True);parser.add_argument('--phases',type=pathlib.Path);args=parser.parse_args()
    if args.phases:isolated.private_directory(args.phases)
    route=Route(args.run,args.phases)
    try:
        route.start_common();route.start_world();print('QA_ROUTE_READY; stdin: world/common-stop/start, world-restart, status, quit',flush=True)
        while True:
            route.phase()
            ready,_,_=select.select([sys.stdin],[],[],.2)
            if ready:
                line=sys.stdin.readline()
                if not line or line.strip()=='quit':break
                route.command(line.strip())
    finally:route.close()
if __name__=='__main__':
    signal.signal(signal.SIGTERM,lambda *_:(_ for _ in ()).throw(KeyboardInterrupt()))
    try:main()
    except KeyboardInterrupt:print('QA_ROUTE_STOPPED; PostgreSQL и сохранения сохранены',flush=True)
    except Exception as error:print('QA_ROUTE_FAILED '+type(error).__name__,file=sys.stderr);raise SystemExit(1)
