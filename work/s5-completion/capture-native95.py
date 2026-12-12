"""Read-only capture after owned world/common95 shutdown."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,re,time,uuid
R=Path('/Users/vokinsilok/DevGame');p=argparse.ArgumentParser();p.add_argument('--attempt',default='r1');args=p.parse_args();assert re.fullmatch('[a-z0-9-]{1,16}',args.attempt)
D=R/'work/s5-completion'/('native95-visibility-'+args.attempt);assert D.is_dir() and not D.is_symlink()
spec=importlib.util.spec_from_file_location('r95capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
basePath=E/'s5-native94-moving-hit-replay-conservation50.json';base=json.loads(basePath.read_text())['current'];case=json.loads((D/'RESULT.json').read_text());shot=str(uuid.UUID(case['shotOperation']));out=D/'AFTER-CAPTURE.json';assert not out.exists()
N=Path(case['a']['directory']);assert N.parent==S/'private';summary=json.loads((N/'summary.json').read_text());step=next(s for s in summary['steps'] if s['id']=='healthyClearRejected');clear=json.loads((N/step['evidence']).read_text())['response']['operation'];clear=str(uuid.UUID(clear))
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 before={w:rec.table_metadata(v,w) for w in ['common','world']};now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
 operations={}
 for name,op in [('fire',shot),('rejectedHealthyClear',clear)]:
  raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
  operations[name]={'operation':op,'rows':json.loads(raw)}
 derived=[str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+shot+':damage:'+row['snapshot']['body_id']).encode()).digest()[:16])) for row in base]
 count=int(rec.pg(v,'world',"SELECT count(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id IN ("+','.join("'"+x+"'" for x in derived)+")"))
 after={w:rec.table_metadata(v,w) for w in ['common','world']};assert before==after
 capture={'status':'READONLY_NATIVE95_AFTER_CAPTURE_NOT_SEMANTIC_PASS','current':now,'world':world,'target2Life':life,'operations':operations,'derivedCharacterImpactReceipts':count,'baselineSha256':H(basePath),'nativeResultSha256':H(D/'RESULT.json'),'tableDigests':after,'allReadOnlyTableDigestsExact':True,'resetReseedRefund':False}
 rec.write(out,capture)
print(json.dumps({'status':capture['status'],'path':str(out),'sha256':H(out),'changedOrdinals':[n for n in range(50) if base[n]['state_sha256']!=now[n]['state_sha256']],'fireReceipts':len(operations['fire']['rows']),'characterImpactReceipts':count,'clearReceipts':len(operations['rejectedHealthyClear']['rows'])}))
