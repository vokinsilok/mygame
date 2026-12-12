"""Read-only50 capture after the no-shot physical-body97 route and owned shutdown."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,time
p=argparse.ArgumentParser();p.add_argument('--attempt',choices=['r2'],default='r2');args=p.parse_args()
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion'/('native98-held-weapon-'+args.attempt);H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('r98capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';baseline=E/'s5-native97-connected-detached-physical-body-conservation50.json';base=json.loads(baseline.read_text())['current'];case=json.loads((D/'RESULT.json').read_text());assert case['finished'] and case['newShotsRequested'] is False
out=D/'AFTER-CAPTURE.json';assert not out.exists()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 before={w:rec.table_metadata(v,w) for w in ['common','world']};now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
 prior=rec.iso.read_json(E/'s5-native98-held-readbacks-nutrition-conservation50-frames-open.json');operations={'r1:'+k:value for k,value in prior['operations'].items()}
 for operation in case['operations']:
  import uuid
  op=str(uuid.UUID(operation['operation']))
  raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
  operations['r2:'+str(operation['ownerOrdinal'])+':'+operation['step']]={'requested':operation,'rows':json.loads(raw)}
 for key,value in operations.items():
  if not key.startswith('r1:'):continue
  import uuid
  op=str(uuid.UUID(value['requested']['operation']))
  raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
  assert json.loads(raw)==value['rows']
 after={w:rec.table_metadata(v,w) for w in ['common','world']};assert before==after
 capture={'status':'READONLY_NATIVE98_AFTER_CAPTURE_NOT_SEMANTIC_PASS','current':now,'operations':operations,'world':world,'target2Life':life,'baselineSha256':H(baseline),'nativeResultSha256':H(D/'RESULT.json'),'allReadOnlyTableDigestsExact':True,'tableDigests':after,'resetReseedRefund':False};rec.write(out,capture)
print(json.dumps({'status':capture['status'],'path':str(out),'sha256':H(out),'changedOrdinals':[n for n in range(50) if base[n]['state_sha256']!=now[n]['state_sha256']]}))
