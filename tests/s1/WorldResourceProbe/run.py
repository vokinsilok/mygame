#!/usr/bin/env python3
import importlib.util,json,os,secrets,subprocess,uuid
from pathlib import Path
root=Path(__file__).resolve().parents[3]; evidence=root/'work/s1-t1-review/resources';evidence.mkdir(exist_ok=True)
spec=importlib.util.spec_from_file_location('local',root/'tools/s1/local.py');m=importlib.util.module_from_spec(spec);spec.loader.exec_module(m);v=m.config();name='s1qa_resource_'+uuid.uuid4().hex[:10];password=secrets.token_hex(32)
m.sql(v,f"CREATE ROLE {name} LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION");m.sql(v,f'CREATE DATABASE {name} OWNER {name}');m.sql(v,f'REVOKE ALL ON DATABASE {name} FROM PUBLIC;GRANT CONNECT ON DATABASE {name} TO {name}')
env=os.environ.copy();env.update(PGHOST='127.0.0.1',PGPORT=str(v['port']),PGUSER=name,PGDATABASE=name,PGPASSWORD=password)
for path in sorted((root/'packages/com.devgame.world/Schema').glob('[0-9]*.sql')):
 p=subprocess.run([str(m.BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-q'],input=path.read_text(),env=env,text=True,capture_output=True);assert p.returncode==0,path.name
connection=f"Host=127.0.0.1;Port={v['port']};Database={name};Username={name};Password={password}"
env['DEVGAME_WORLD_DATABASE']=connection
p=subprocess.run(['dotnet','run','--project',str(Path(__file__).parent/'WorldResourceProbe.csproj')],env=env,text=True,capture_output=True,timeout=120)
(evidence/'probe.log').write_text(p.stdout+p.stderr);(evidence/'result.json').write_text(json.dumps({'database':name,'exit_code':p.returncode,'passed_checks':p.stdout.count('PASS ')}));print(json.dumps({'database':name,'exit_code':p.returncode,'passed_checks':p.stdout.count('PASS ')}));raise SystemExit(p.returncode)
