"""Read-only all50 and actual committed route operations, with qualified reader10 only."""
from pathlib import Path
import hashlib,importlib.util,json,time,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native101-restore-r5';A=R/'work/s5-completion/artifact-slots101'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
out=D/'AFTER-CAPTURE.json';assert not out.exists()
reader=A/'readonly-reader10/bin/Release/net10.0/S5ReadOnly10.dll';assert H(reader)=='02b7fb1ddd71ae4bcc02adebd9104a04cdfdfae581a4f4e05c9e242893426bf8'
assert read(A/'READER10-QUALIFICATION.json')['all50VersionFormatStateSnapshotExact']
baseline=R/'work/s5-completion/p9-100/CAPTURE-restored.json';b=read(baseline)
wanted={};sources={}
for name in ['native101-belt-p9-r1','native101-p9-r2','native101-p9-r3','native101-p9-r4','native101-restore-r5']:
    C=R/'work/s5-completion'/name;case=read(C/'RESULT.json');N=Path(case['directory']);summary=read(N/'summary.json');assert H(N/'summary.json')==case['summarySha256'];sources[name]={'resultSha256':H(C/'RESULT.json'),'summarySha256':H(N/'summary.json')}
    route={s['id']:s for s in read(C/'route.json')['steps']}
    for step in summary['steps']:
        if not step['passed']or 'observed_sha256'not in step:continue
        p=N/step['evidence'];assert H(p)==step['observed_sha256'];x=read(p);s=route[step['id']];op=None
        if s.get('action')=='shop-buy':op=s['operation']
        elif s['kind']=='ui-button'and s.get('expect_ack'):
            assert x['response']['owner_action_ack'];op=x['response']['operation']
        if op:wanted[name+':'+step['id']]=str(uuid.UUID(op))
    for p in sorted(C.glob('KEYBOARD-*.json')):
        k=read(p);assert k['last_weapon_result']==1;wanted[name+':'+p.stem]=str(uuid.UUID(k['last_weapon_operation']))
spec=importlib.util.spec_from_file_location('r101capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
old=rec.iso.FIXTURE;assert H(old)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);assert N.parent==S/'private'and not N.is_symlink()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
    rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
    for w in ['common','world']:rec.marker(v,w)
    before={w:rec.table_metadata(v,w)for w in ['common','world']}
    try:
        rec.iso.FIXTURE=reader
        current=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in b['current']]
        world=rec.fixture(v,['inspect-world'],time.monotonic()+30)
        life=rec.fixture(v,['inspect-life','--account-id',b['current'][2]['account_id']],time.monotonic()+30)
    finally:rec.iso.FIXTURE=old
    operations={}
    for name,op in wanted.items():
        rows=json.loads(rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'"));operations[name]={'operation':op,'rows':rows}
    after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
    rec.write(out,{'status':'READONLY_NATIVE101_CAPTURE_NOT_SEMANTIC_ACCEPTANCE','current':current,'world':world,'target2Life':life,'operations':operations,'baselineSha256':H(baseline),'nativeResultSha256':H(D/'RESULT.json'),'sources':sources,'readerSha256':H(reader),'allReadOnlyTableDigestsExact':True,'tableDigests':after,'DBWritten':False})
print(json.dumps({'status':'NATIVE101_READONLY_CAPTURED','path':str(out),'sha256':H(out),'operations':len(wanted)}))
