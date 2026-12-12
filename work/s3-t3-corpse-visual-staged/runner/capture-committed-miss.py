from pathlib import Path
import hashlib,importlib.util,json,os,subprocess,sys,uuid
sys.dont_write_bytecode=True
ROOT=Path('/Users/vokinsilok/DevGame');HERE=ROOT/'work/s3-t3-corpse-visual-staged/runner'
def sha(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def ref(p):return {'path':str(p),'sha256':sha(p)}
def load(p):return json.loads(Path(p).read_text())
def save(p,d):
 with Path(p).open('x') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
spec=importlib.util.spec_from_file_location('reject_ro',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso)
v=iso.load('t3-visual-corpse-s3b-r1');assert v['run_id']=='4ecfdf74f82b4ea8aef81413cc001ef4' and v['server']=='627b1fae-7420-4177-9128-3ad5e7bab657'
fire='4fbf5271-2c8b-5d30-a2cd-c8373c7fb321';body='af69074e-e533-4845-9e0c-bd8a1926baad'
damage=str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+fire+':damage:'+body).encode()).digest()[:16]))
q="BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;SET LOCAL statement_timeout='5000ms';SELECT json_build_object('default_transaction_read_only',current_setting('default_transaction_read_only'),'transaction_read_only',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,'captured_at',current_timestamp,'marker',(SELECT row_to_json(m) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)m),'old_fire_operation','"+fire+"','old_damage_operation','"+damage+"','fire_receipts',(SELECT count(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+fire+"'),'damage_receipts',(SELECT count(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+damage+"'),'corpse_entities_count',(SELECT count(*) FROM devgame_world.entities WHERE server_id='"+v['server']+"' AND kind='corpse'));ROLLBACK;"
env=iso.pg_environment(55432,v['world_database'],v['world_database'],v['world']);env['PGOPTIONS']='-c default_transaction_read_only=on -c statement_timeout=5000'
r=subprocess.run([str(iso.PG_BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-Atq'],input=q,capture_output=True,text=True,timeout=15,env=env);assert r.returncode==0 and len(r.stdout)<8192
proof=json.loads(r.stdout);assert proof['default_transaction_read_only']==proof['transaction_read_only']=='on' and proof['isolation']=='repeatable read' and proof['database']==proof['role']=='s3qa_'+v['run_id']+'_world';assert proof['marker']=={'purpose':iso.PURPOSE,'run_id':str(uuid.UUID(v['run_id'])),'server_id':v['server'],'database_kind':'world'};assert proof['fire_receipts']==1 and proof['damage_receipts']==proof['corpse_entities_count']==0
proof.update(query_sha256=hashlib.sha256(q.encode()).hexdigest(),source_sha256=sha(__file__),rollback_completed=True)
ro=HERE/'committed-miss-actual-readonly.json';save(ro,proof)
print(json.dumps({'proof':ref(ro),'fire_receipts':proof['fire_receipts'],'damage_receipts':proof['damage_receipts'],'corpse_entities_count':proof['corpse_entities_count']}))
