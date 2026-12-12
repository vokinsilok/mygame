"""Read-only capture after owned world/common stop; preserves evidence before semantic assertions."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,time,uuid
R=Path('/Users/vokinsilok/DevGame');parser=argparse.ArgumentParser();parser.add_argument('--attempt',default='r1');args=parser.parse_args();D=R/'work/s5-completion'/('native94-rewind-'+args.attempt);assert D.is_dir() and not D.is_symlink()
spec=importlib.util.spec_from_file_location('r94capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
basePath=E/'s5-native93-workshop-and-conservation50.json';base=json.loads(basePath.read_text())['current'];case=json.loads((D/'RESULT.json').read_text());shot=str(uuid.UUID(case['shotOperation']));impact=str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+shot+':damage:'+base[4]['snapshot']['body_id']).encode()).digest()[:16]));out=D/'AFTER-CAPTURE.json';assert not out.exists()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 before={w:rec.table_metadata(v,w) for w in ['common','world']};now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
 operations={}
 for name,op in [('fire',shot),('impact',impact)]:
  raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
  operations[name]={'operation':op,'rows':json.loads(raw)}
 after={w:rec.table_metadata(v,w) for w in ['common','world']};assert before==after
 capture={'status':'READONLY_NATIVE94_AFTER_CAPTURE_NOT_SEMANTIC_PASS','current':now,'world':world,'target2Life':life,'operations':operations,'baselineSha256':H(basePath),'nativeResultSha256':H(D/'RESULT.json'),'tableDigests':after,'allReadOnlyTableDigestsExact':True,'resetReseedRefund':False}
 rec.write(out,capture)
print(json.dumps({'status':capture['status'],'path':str(out),'sha256':H(out),'changedOrdinals':[n for n in range(50) if base[n]['state_sha256']!=now[n]['state_sha256']],'ownedFireReceiptRows':len(operations['fire']['rows']),'ownedImpactReceiptRows':len(operations['impact']['rows'])}))
