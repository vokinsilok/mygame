from pathlib import Path
import hashlib,importlib.util,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/s9-102';p=D/'OPERATIONS-BEFORE.json';assert not p.exists()
spec=importlib.util.spec_from_file_location('r102ops',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);b=R/'work/s5-completion/native101-restore-r5/AFTER-CAPTURE.json';j=json.loads(b.read_text());accounts=[j['current'][i]['account_id']for i in [1,5]]
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster());rec.marker(v,'world');rec.marker(v,'common');before={w:rec.table_metadata(v,w)for w in ['common','world']}
 where="server_id='"+v['server']+"' AND character_id IN ("+','.join("'"+a+"'"for a in accounts)+")"
 rows=json.loads(rec.pg(v,'world',"SELECT COALESCE(json_agg(j ORDER BY j.operation),'[]'::json) FROM (SELECT operation_id::text AS operation,character_id::text AS owner,version,encode(sha256(result),'hex') AS result_hash,encode(sha256(world_receipt),'hex') AS receipt_hash FROM devgame_world.operations WHERE "+where+") j"))
 after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
 rec.write(p,{'status':'READONLY_OPERATIONS_BASELINE_ACTORS1_5','accounts':accounts,'rows':rows,'baselineSha256':hashlib.sha256(b.read_bytes()).hexdigest(),'applicationTableDigestsExact':True,'DBWritten':False})
print(json.dumps({'status':'OPERATIONS_BASELINE_SAVED_NO_WRITES','rows':len(rows)}))
