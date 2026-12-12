"""Explicitly run only after loadfinished; SELECT only; no private identities emitted."""
import importlib.util,json,subprocess,re,hashlib,argparse
from pathlib import Path
ROOT=Path('/Users/vokinsilok/DevGame')
spec=importlib.util.spec_from_file_location('s1local',ROOT/'tools/s1/local.py');local=importlib.util.module_from_spec(spec);spec.loader.exec_module(local);values=local.config()
def select(query,user,database):
 r=subprocess.run([str(local.BIN/'psql'),'-X','-Atq','-v','ON_ERROR_STOP=1'],env=local.pg_env(values,user=user,database=database,tcp=True),input='BEGIN READ ONLY; '+query+'; COMMIT;',text=True,capture_output=True,timeout=15)
 if r.returncode:raise RuntimeError('readonly select failed')
 return r.stdout.splitlines()
parser=argparse.ArgumentParser();parser.add_argument('--run',default='ten-5min');parser.add_argument('--output',default='ten-load-persisted.json');args=parser.parse_args();
if not re.fullmatch('[a-zA-Z0-9_.-]+',args.run) or not re.fullmatch('[a-zA-Z0-9_.-]+',args.output):raise RuntimeError('invalid evidence label')
packet={'characters':[],'stocks':[]}
for f in sorted((ROOT/'work/s1-local/s2-load'/args.run).glob('client-*.json')):
 conf=json.loads(f.read_text());login=conf['login']
 if not re.fullmatch('[a-z0-9_]{3,32}',login):raise RuntimeError('unexpected login format')
 ids=select("SELECT id::text FROM platform_accounts WHERE login='"+login+"'",'s1_common','s1_common')
 if len(ids)!=1 or not re.fullmatch('[0-9a-f-]{36}',ids[0]):raise RuntimeError('account mapping not unique')
 cid=ids[0];where="server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904' AND character_id='"+cid+"'"
 states=select("SELECT encode(state,'hex') FROM devgame_world.characters WHERE "+where,'s1_world','s1_world')
 if len(states)!=1:raise RuntimeError('character aggregate missing')
 ops=select("SELECT encode(result,'hex') FROM devgame_world.operations WHERE "+where,'s1_world','s1_world')
 packet['characters'].append({'label':f.stem,'state':states[0],'operations':ops})
rows=select("SELECT kind||'|'||format_version::text||'|'||encode(payload,'hex') FROM devgame_world.entities WHERE server_id='75e6925e-44e7-4786-9a25-6cb21ff6f904' AND NOT tombstone AND kind IN ('harvest','npc-stock') ORDER BY kind,entity_id",'s1_world','s1_world')
for row in rows:
 kind,fmt,payload=row.split('|');packet['stocks'].append({'kind':kind,'format':int(fmt),'payload':payload})
r=subprocess.run(['dotnet',str(ROOT/'work/s2-t2-review/LoadProbe/bin/Debug/net10.0/LoadProbe.dll')],input=json.dumps(packet),text=True,capture_output=True,timeout=20)
if r.returncode:raise RuntimeError('pure decoder inspection failed')
summary=json.loads(r.stdout);p=ROOT/'work/s2-t2-review'/args.output;p.write_text(json.dumps(summary,ensure_ascii=False,indent=2));print('aggregate count',len(summary['characters']),'report SHA256',hashlib.sha256(p.read_bytes()).hexdigest())
