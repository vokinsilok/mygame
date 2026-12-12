"""Read-only50 capture after the no-shot physical-body97 route and owned shutdown."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,time
p=argparse.ArgumentParser();p.add_argument('--attempt',choices=['r1','r2'],default='r2');args=p.parse_args()
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion'/('native97-visibility-'+args.attempt);H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('r97capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';baseline=E/'s5-native96-ground-shot-replay-conservation50-visibility-open.json';base=json.loads(baseline.read_text())['current'];case=json.loads((D/'RESULT.json').read_text());assert case['finished'] and case['newShotsRequested'] is False
out=D/'AFTER-CAPTURE.json';assert not out.exists()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 before={w:rec.table_metadata(v,w) for w in ['common','world']};now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
 after={w:rec.table_metadata(v,w) for w in ['common','world']};assert before==after
 capture={'status':'READONLY_NATIVE97_AFTER_CAPTURE_NOT_SEMANTIC_PASS','current':now,'world':world,'target2Life':life,'baselineSha256':H(baseline),'nativeResultSha256':H(D/'RESULT.json'),'allReadOnlyTableDigestsExact':True,'tableDigests':after,'resetReseedRefund':False};rec.write(out,capture)
print(json.dumps({'status':capture['status'],'path':str(out),'sha256':H(out),'changedOrdinals':[n for n in range(50) if base[n]['state_sha256']!=now[n]['state_sha256']]}))
