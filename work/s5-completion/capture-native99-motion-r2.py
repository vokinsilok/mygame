"""Read-only50 and four actual GUI-adapter item receipts after the bounded knife route."""
from pathlib import Path
import hashlib,importlib.util,json,time,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native99-knife-motion-r2';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('r99capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence'
baseline=E/'s5-native99-knife-carry-miss-restore-conservation50-motion-frame-open.json';base=json.loads(baseline.read_text())['current']
case=json.loads((D/'RESULT.json').read_text());assert case['finished'] and not case['newShotsPurchasesOrNutritionUse'] and case['processExitCode']==0
N=Path(case['directory']);assert N.parent==S/'private' and not N.is_symlink()
summary=json.loads((N/'summary.json').read_text());assert H(N/'summary.json')==case['summarySha256']
requested={}
route=json.loads((D/'route.json').read_text());assert case['uiReceiptSteps']==['unsheathKnife','takeKnife','restoreK1','sheathKnife']
for step in summary['steps']:
    if step['id'] not in case['uiReceiptSteps']:continue
    observed=N/step['evidence'];assert H(observed)==step['observed_sha256']
    response=json.loads(observed.read_text())['response'];assert step['passed'] and response['owner_action_ack']
    op=str(uuid.UUID(response['operation']));assert op==response['operation']
    requested[step['id']]={'operation':op,'routeStep':next(s for s in route['steps'] if s['id']==step['id'])}
assert len(requested)==4 and len({x['operation']for x in requested.values()})==4
out=D/'AFTER-CAPTURE.json';assert not out.exists()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
    rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
    for w in ['common','world']:rec.marker(v,w)
    before={w:rec.table_metadata(v,w) for w in ['common','world']}
    now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in base]
    world=rec.fixture(v,['inspect-world'],time.monotonic()+30)
    life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
    for entry in requested.values():
        op=entry['operation'];raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
        entry['rows']=json.loads(raw)
    misses={}
    for value in case['missOperations']:
        miss=str(uuid.UUID(value));raw=rec.pg(v,'world',"SELECT COUNT(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+miss+"'");misses[miss]=int(raw)
    prior=json.loads(baseline.read_text())['operations']
    for key,entry in prior.items():
        op=str(uuid.UUID(entry['operation']));raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
        assert json.loads(raw)==entry['rows']
    after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
    rec.write(out,{'status':'READONLY_NATIVE99_AFTER_CAPTURE_NOT_SEMANTIC_PASS','current':now,'operations':requested,
        'missOperations':misses,'priorFourItemReceiptsRereadExact':True,'world':world,'target2Life':life,
        'baselineSha256':H(baseline),'nativeResultSha256':H(D/'RESULT.json'),'allReadOnlyTableDigestsExact':True,'tableDigests':after})
print(json.dumps({'status':'NATIVE99_READONLY_CAPTURED','path':str(out),'sha256':H(out)}))
