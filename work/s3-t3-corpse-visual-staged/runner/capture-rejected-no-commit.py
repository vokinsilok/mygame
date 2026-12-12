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
fire='8f07a50b-a72a-5b05-8d69-97756eecd76b';body='af69074e-e533-4845-9e0c-bd8a1926baad'
damage=str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+fire+':damage:'+body).encode()).digest()[:16]))
q="BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;SET LOCAL statement_timeout='5000ms';SELECT json_build_object('default_transaction_read_only',current_setting('default_transaction_read_only'),'transaction_read_only',current_setting('transaction_read_only'),'isolation',current_setting('transaction_isolation'),'database',current_database(),'role',current_user,'captured_at',current_timestamp,'marker',(SELECT row_to_json(m) FROM (SELECT purpose,run_id::text,server_id::text,database_kind FROM devgame_s3_qa.isolation WHERE singleton=true)m),'old_fire_operation','"+fire+"','old_damage_operation','"+damage+"','matching_receipts',(SELECT count(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id IN ('"+fire+"','"+damage+"')),'corpse_entities_count',(SELECT count(*) FROM devgame_world.entities WHERE server_id='"+v['server']+"' AND kind='corpse'));ROLLBACK;"
env=iso.pg_environment(55432,v['world_database'],v['world_database'],v['world']);env['PGOPTIONS']='-c default_transaction_read_only=on -c statement_timeout=5000'
r=subprocess.run([str(iso.PG_BIN/'psql'),'-X','-v','ON_ERROR_STOP=1','-Atq'],input=q,capture_output=True,text=True,timeout=15,env=env);assert r.returncode==0 and len(r.stdout)<8192
proof=json.loads(r.stdout);assert proof['default_transaction_read_only']==proof['transaction_read_only']=='on' and proof['isolation']=='repeatable read' and proof['database']==proof['role']=='s3qa_'+v['run_id']+'_world';assert proof['marker']=={'purpose':iso.PURPOSE,'run_id':str(uuid.UUID(v['run_id'])),'server_id':v['server'],'database_kind':'world'};assert proof['matching_receipts']==proof['corpse_entities_count']==0
proof.update(query_sha256=hashlib.sha256(q.encode()).hexdigest(),source_sha256=sha(__file__),rollback_completed=True)
ro=HERE/'rejected-fire-actual-readonly-no-commit.json';save(ro,proof)
oldlink=load(HERE/'current-preshoot-saved-link.json');base=iso.run_path('t3-visual-corpse-s3b-r1');actors=[]
for row,role in zip(oldlink['actors'],('shooter2','victim3')):
 old=load(row['current_checkpoint']['path'])['result']['snapshot'];p=base/'evidence'/(old['character_id']+'-inspect-after-rejected-shot-'+role+'.json');now=load(p)['result']['snapshot'];diff={k:{'before':old[k],'after':now[k]} for k in old if old[k]!=now[k]};assert set(diff)=={'position','hunger','thirst','fatigue'};assert now['health']==100 and now['blood_ml']==5000 and now['life']=='Conscious' and now['ammunition']==60 and now['money']==100000 and len(now['items'])==18
 actors.append({'ordinal':row['ordinal'],'old_checkpoint':row['current_checkpoint'],'current_checkpoint':ref(p),'all_other_snapshot_fields_deep_equal':True,'exact_observed_drift':diff})
case=HERE/'runs/corpse-two-d21b8eb827174420b29735a8025985b1';step=base/'private/native-c48affa9abea4ea4aca7af8268d9a2e5/step-0026.json';s=load(step);assert s['status']=='fire_commit_rejected' and s['shots']==0 and s['last_weapon_result']==2 and s['last_weapon_operation']==fire
link={'purpose':'devgame-s3-root-corpse-explicit-rejected-fire-current-saved-link-v1','prior_preshoot_link':ref(HERE/'current-preshoot-saved-link.json'),'old_failure':ref(case/'summary.json'),'old_index':ref(case/'private-steps.json'),'old_progress':ref(case/'corpse-progress.json'),'old_binding':ref(case/'binding.json'),'old_rejected_fire_step':ref(step),'preserved_old_fire_marker':ref(base/'private/corpse-single-fire-v1.json'),'actual_no_commit_readonly':ref(ro),'actors':actors,'opening_typed_before':oldlink['opening_typed_before'],'new_world_inspect':ref(base/'evidence/inspect-world-after-rejected-shot-world.json'),'old_fire_operation':fire,'old_damage_operation':damage,'old_intent_explicitly_rejected_no_commit':True,'actual_accepted_shots_so_far':0,'reset_seed_heal_position_force':False}
out=HERE/'current-rejected-fire-saved-link.json';save(out,link);print(json.dumps({'link':ref(out),'readonly':ref(ro),'actors':actors}))
