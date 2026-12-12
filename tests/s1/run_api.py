#!/usr/bin/env python3
"""T1: реальный isolated PostgreSQL/common; секреты только в памяти/env, fixtures сохраняются."""
import concurrent.futures as cf
import importlib.util, json, os, secrets, socket, subprocess, time, urllib.request, urllib.error, uuid
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]; E=ROOT/'work/s1-t1-review'; E.mkdir(exist_ok=True)
spec=importlib.util.spec_from_file_location('local',ROOT/'tools/s1/local.py'); local=importlib.util.module_from_spec(spec); spec.loader.exec_module(local)
v=local.config(); name='s1qa_'+uuid.uuid4().hex[:12]; password=secrets.token_hex(32); key=secrets.token_hex(32)
local.sql(v,f"CREATE ROLE {name} LOGIN PASSWORD '{password}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION")
local.sql(v,f'CREATE DATABASE {name} OWNER {name}')
local.sql(v,f'REVOKE ALL ON DATABASE {name} FROM PUBLIC; GRANT CONNECT ON DATABASE {name} TO {name}')
env=os.environ.copy(); db=f"Host=127.0.0.1;Port={v['port']};Database={name};Username={name};Password={password};Timeout=5"
env.update(DEVGAME_RELEASE_ROOT=os.environ.get('S1_QA_RELEASE_ROOT',''),DEVGAME_PLATFORM_DB=db,DEVGAME_WORLD_DATABASE=db,DEVGAME_WORLD_KEY=key,DEVGAME_WORLD_ID=local.SERVER,ASPNETCORE_URLS='http://127.0.0.1:5081',DOTNET_ENVIRONMENT='Development')
# Dedicated store schema is applied only to the new synthetic database.
pe=os.environ.copy(); pe.update(PGHOST='127.0.0.1',PGPORT=str(v['port']),PGUSER=name,PGDATABASE=name,PGPASSWORD=password)
r=subprocess.run([str(local.BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-q'],input='\n'.join(p.read_text() for p in sorted((ROOT/'packages/com.devgame.world/Schema').glob('[0-9]*.sql'))),text=True,env=pe,capture_output=True); assert r.returncode==0,'schema'
results=[]
def check(label,condition):
 results.append({'check':label,'passed':bool(condition)}); assert condition,label

def request(path,body=None,token=None,server=False):
 headers={'Content-Type':'application/json'}
 if token: headers['Authorization']='Bearer '+token
 if server: headers['X-Server-Key']=key
 req=urllib.request.Request('http://127.0.0.1:5081/s1/v1/'+path,data=None if body is None else json.dumps(body).encode(),headers=headers)
 try:
  with urllib.request.urlopen(req,timeout=8) as response: return response.status,json.loads(response.read() or b'null')
 except urllib.error.HTTPError as ex:
  raw=ex.read()
  try: data=json.loads(raw or b'null')
  except json.JSONDecodeError: data={'non_json_error':True}
  return ex.code,data

with socket.socket() as probe:
 probe.setsockopt(socket.SOL_SOCKET,socket.SO_REUSEADDR,1); probe.bind(('127.0.0.1',5081))
log=(E/'common.log').open('w'); process=subprocess.Popen(['dotnet',str(ROOT/'apps/common-server/bin/Debug/net10.0/CommonServer.dll')],env=env,stdout=log,stderr=log)
try:
 for _ in range(100):
  try: request('catalog'); break
  except OSError: time.sleep(.1)
 if not os.environ.get('S1_QA_INSTALL_ONLY'):
  accounts=[]
  for n in range(2):
   creds={'login':f'qa{uuid.uuid4().hex[:15]}','email':f'q{uuid.uuid4().hex}@example.invalid','password':secrets.token_hex(16)}
   check('registration '+str(n),request('accounts',creds)[0]==201)
   code,login=request('login',creds); check('login '+str(n),code==200); accounts.append(login)
  a,b=accounts; token=a['access_token']
  with cf.ThreadPoolExecutor(max_workers=8) as pool: issues=list(pool.map(lambda _:request('sessions/issue',{'server_id':local.SERVER},token),range(8)))
  check('8 concurrent issue: one lease',sorted(x[0] for x in issues)==[200]+[409]*7)
  lease=next(x[1] for x in issues if x[0]==200); ticket={k:lease[k] for k in ('server_id','account_id','session_id','generation','ticket')}
  check('validate true tuple',request('server/validate',ticket,server=True)[0]==200)
  altered=dict(ticket,ticket='invalid'); check('reject wrong ticket',request('server/validate',altered,server=True)[0]==401)
  check('reject client on private endpoint',request('server/renew',ticket,token)[0]==401)
  check('login does not replace lease',request('sessions/current',token=token)[1]['session_id']==lease['session_id'])
  revoke={k:lease[k] for k in ('session_id','generation')}
  check('foreign revoke fenced',request('sessions/revoke',revoke,b['access_token'])[0]==409)
  check('revoke',request('sessions/revoke',revoke,token)[1]['state']=='revoking')
  check('issue waits ACK/expiry',request('sessions/issue',{'server_id':local.SERVER},token)[0]==409)
  check('renew denied revoked',request('server/renew',ticket,server=True)[0]==401)
  check('stopped ACK',request('server/stopped',ticket,server=True)[0]==200)
  code,new=request('sessions/issue',{'server_id':local.SERVER},token); check('generation increases',code==200 and new['generation']==lease['generation']+1)
  check('old stopped cannot stop new',request('server/stopped',ticket,server=True)[0]==401)
  import datetime
  snapshot={'server_id':local.SERVER,'account_id':a['account_id'],'character_id':str(uuid.uuid4()),'revision':1,'captured_at':datetime.datetime.now(datetime.timezone.utc).isoformat(),'view':{'health':100,'money':1500,'ammunition':24,'quest':'done','rifle_id':str(uuid.uuid4()),'detector_id':None,'artifact_id':None}}
  check('snapshot first',request('server/snapshots',snapshot,server=True)[0]==200)
  check('snapshot repeat',request('server/snapshots',snapshot,server=True)[0]==200)
  changed=json.loads(json.dumps(snapshot)); changed['view']['money']=3000
  check('snapshot equal revision different bytes',request('server/snapshots',changed,server=True)[0]==409)
  newer=dict(snapshot,revision=2)
  check('snapshot newer',request('server/snapshots',newer,server=True)[0]==200)
  check('snapshot stale',request('server/snapshots',snapshot,server=True)[0]==409)
  invalid=dict(newer,hidden_world_state='secret'); invalid_result=request('server/snapshots',invalid,server=True); check('snapshot unknown field rejected',invalid_result[0]==400); check('malformed binding JSON error contract',invalid_result[1].get('error')=='INVALID_REQUEST')
  check('snapshot ownership',len(request('snapshots',token=token)[1]['snapshots'])==1 and request('snapshots',token=b['access_token'])[1]['snapshots']==[])
  check('snapshot unauthenticated',request('snapshots')[0]==401)
  # Probe directly links actual world store/rules sources; no fake database.
  build=subprocess.run(['dotnet','run','--project',str(ROOT/'tests/s1/StoreProbe/StoreProbe.csproj')],env=env,text=True,capture_output=True)
  (E/'store.log').write_text(build.stdout+build.stderr); check('world store/rules integration',build.returncode==0)
 if os.environ.get('S1_QA_RELEASE_ROOT'):
  release=Path(os.environ['S1_QA_RELEASE_ROOT']); install=subprocess.run(['dotnet','run','--project',str(ROOT/'tests/s1/InstallProbe/InstallProbe.csproj'),'--',str(release/'selected.json'),str(release/'dev-trust.json'),str(E/('install-'+uuid.uuid4().hex[:8]))],env=env,text=True,capture_output=True,timeout=360)
  (E/'install.log').write_text(install.stdout+install.stderr); check('signed release install/tamper/repair integration',install.returncode==0)
 for _ in range(125):
  limited=request('catalog')
  if limited[0]==429: break
 check('rate limit uses handled JSON error',limited==(429,{'error':'RATE_LIMITED'}))
 if os.environ.get('S1_QA_RELEASE_ROOT'):
  error_probe=subprocess.run(['dotnet','run','--no-restore','--project',str(ROOT/'tests/s1/InstallProbe/InstallProbe.csproj'),'--','--rate-limit'],env=env,text=True,capture_output=True,timeout=60)
  (E/'launcher-error.log').write_text(error_probe.stdout+error_probe.stderr); check('actual launcher client handles common429',error_probe.returncode==0)
finally:
 process.terminate()
 try: process.wait(timeout=10)
 except subprocess.TimeoutExpired: process.kill(); process.wait()
 log.close()
 (E/'api-results.json').write_text(json.dumps({'database':name,'port':5081,'results':results,'common_stopped':process.poll() is not None},indent=2))
print(json.dumps({'passed':sum(x['passed'] for x in results),'checks':len(results),'evidence':str(E),'database':name}))
