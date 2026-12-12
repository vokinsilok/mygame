#!/usr/bin/env python3
import importlib.util,json,os,secrets,subprocess,time,uuid
from pathlib import Path
root=Path(__file__).resolve().parents[3];out=root/'work/s1-t1-review/lifecycle';out.mkdir(exist_ok=True)
spec=importlib.util.spec_from_file_location('local',root/'tools/s1/local.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);v=m.config();prefix='s1qa_life_'+uuid.uuid4().hex[:8];world=str(uuid.uuid4());key=secrets.token_hex(32);dbs={}
for kind in ('common','world'):
 name=prefix+'_'+kind;password=secrets.token_hex(32);m.sql(v,f"CREATE ROLE {name} LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION");m.sql(v,f'CREATE DATABASE {name} OWNER {name}');m.sql(v,f'REVOKE ALL ON DATABASE {name} FROM PUBLIC;GRANT CONNECT ON DATABASE {name} TO {name}');dbs[kind]=f"Host=127.0.0.1;Port={v['port']};Database={name};Username={name};Password={password}"
 if kind=='world':
  pe=os.environ.copy();pe.update(PGHOST='127.0.0.1',PGPORT=str(v['port']),PGUSER=name,PGDATABASE=name,PGPASSWORD=password)
  for p in sorted((root/'packages/com.devgame.world/Schema').glob('[0-9]*.sql')):
   r=subprocess.run([str(m.BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-q'],input=p.read_text(),env=pe,text=True,capture_output=True);assert r.returncode==0
release='/Users/vokinsilok/DevGame-local-s1/releases';env=os.environ.copy();env.update(DEVGAME_PLATFORM_DB=dbs['common'],DEVGAME_WORLD_ID=world,DEVGAME_WORLD_KEY=key,DEVGAME_RELEASE_ROOT=release,ASPNETCORE_URLS='http://0.0.0.0:5082',DOTNET_ENVIRONMENT='Development')
log=(out/'common.log').open('w');common=subprocess.Popen(['dotnet',str(root/'apps/common-server/bin/Debug/net10.0/CommonServer.dll')],env=env,stdout=log,stderr=log);docker=['docker','--context','desktop-linux'];name=prefix;created=False;results={}
def call(args,**kw):return subprocess.run(args,capture_output=True,text=True,timeout=kw.pop('timeout',15),**kw)
try:
 time.sleep(1)
 probe=call(['dotnet','run','--project',str(Path(__file__).parent/'NativeLifecycleProbe.csproj'),'--',release,str(out/'install')],timeout=300);(out/'compat.log').write_text(probe.stdout+probe.stderr);results['compat_exit']=probe.returncode;assert probe.returncode==0,'compat'
 lock=json.loads((root/'tools/s1/runtime-image.arm64.lock.json').read_text());image=lock['image_id'];assert call(docker+['image','inspect',lock['image'],'--format','{{.Id}}']).stdout.strip()==image
 private=out/'.private-env';values={'DEVGAME_SERVER_ID':world,'DEVGAME_SERVER_KEY':key,'DEVGAME_WORLD_DATABASE':dbs['world'].replace('Host=127.0.0.1;','Host=host.docker.internal;'),'DEVGAME_COMMON_URL':'http://host.docker.internal:5082','DEVGAME_GAME_PORT':'7777','DEVGAME_GAME_BIND':'0.0.0.0','DEVGAME_LOCAL_CONTAINER':'1'}
 fd=os.open(private,os.O_WRONLY|os.O_CREAT|os.O_TRUNC,0o600)
 with os.fdopen(fd,'w') as stream:stream.write(''.join(k+'='+v+'\n' for k,v in values.items()))
 build=root/'apps/unity/DevGame/Builds/S1/linux-arm64'
 launch=call(docker+['run','-d','--init','--platform','linux/arm64','--name',name,'--label','devgame.s1.qa='+prefix,'--user','10001:10001','--cap-drop','ALL','--security-opt','no-new-privileges','--read-only','--tmpfs','/tmp:rw,nosuid,size=256m','--publish','127.0.0.1:17778:7777/udp','--env-file',str(private),'--mount','type=bind,src='+str(build)+',dst=/game,readonly',image,'--s1-server']);private.unlink();assert launch.returncode==0,'container launch';created=True
 deadline=time.monotonic()+40
 while time.monotonic()<deadline:
  logs=call(docker+['logs',name]).stdout
  if 'S1_SERVER_READY' in logs:break
  time.sleep(.5)
 assert 'S1_SERVER_READY' in logs,'ready'
 time.sleep(7)
 assert call(docker+['exec',name,'/bin/sh','-c','touch /tmp/devgame-s1.stop']).returncode==0
 deadline=time.monotonic()+15
 while time.monotonic()<deadline:
  state=json.loads(call(docker+['inspect','--format','{{json .State}}',name]).stdout)
  if not state['Running']:break
  time.sleep(.25)
 logs=call(docker+['logs',name]).stdout;(out/'dedicated.log').write_text(logs)
 results.update(ready=True,stopped='S1_SERVER_STOPPED' in logs,exit_code=state['ExitCode'],running=state['Running'],metrics=[json.JSONDecoder().raw_decode(logs.split('S1_METRICS ',1)[1])[0]] if 'S1_METRICS ' in logs else [],image=image,architecture='native linux/arm64',databases=prefix,players=0)
 assert not state['Running'] and state['ExitCode']==0 and results['stopped'],'graceful stop'
finally:
 if created:
  state=call(docker+['inspect','--format','{{.State.Running}}',name]).stdout.strip()
  if state=='true':results['cleanup_force_stop']=True;call(docker+['stop','--timeout','10',name])
  call(docker+['rm',name])
 common.terminate();common.wait(timeout=10);log.close();(out/'.private-env').unlink(missing_ok=True);(out/'result.json').write_text(json.dumps(results,indent=2))
print(json.dumps(results))
