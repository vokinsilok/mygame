"""Read-only snapshot and receipts after actual P9 use; no fixture writes."""
from pathlib import Path
import hashlib, importlib.util, json, time, uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
read=lambda p:json.loads(p.read_text())
out=D/'CAPTURE-restored.json';assert not out.exists()
reader=D/'readonly-reader9/bin/Release/net10.0/P9ReadOnly9.dll'
assert H(reader)=='f764e69e0a17306c6a42acd3c1a85e2bdef15dd1bb72c40914e752aa4477740a'
spec=importlib.util.spec_from_file_location('r100final',R/'tools/s3/backup-restore.py')
rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
old=rec.iso.FIXTURE;assert H(old)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run'])
base=read(D/'CAPTURE-adoption.json')['current'];wanted={};sources={}
cases=['native100-p9-r8','native100-p9-r9','native100-p9-r11','native100-p9-r12','native100-p9-observer-r1','native100-p9-restore-r1','native100-p9-restore-r2','native100-p9-restore-r3']
for case in cases:
    C=R/'work/s5-completion'/case
    result=read(C/'RESULT.json');N=Path(result['directory']);assert N.parent==S/'private' and not N.is_symlink()
    summary=read(N/'summary.json');assert H(N/'summary.json')==result['summarySha256']
    sources[case]={'resultSha256':H(C/'RESULT.json'),'summarySha256':H(N/'summary.json')}
    route={s['id']:s for s in read(C/'route.json')['steps']}
    for step in summary['steps']:
        if not step['passed'] or 'observed_sha256' not in step:continue
        p=N/step['evidence'];assert H(p)==step['observed_sha256'];x=read(p);s=route[step['id']]
        op=None
        if s['kind']=='weapon-action' or s.get('action')=='shop-buy':op=s['operation']
        elif s['kind']=='ui-button' and s.get('expect_ack'):
            assert x['response']['owner_action_ack'];op=x['response']['operation']
        if op:wanted[case+':'+step['id']]=str(uuid.UUID(op))
    for p in sorted(C.glob('KEYBOARD-*.json')):
        k=read(p);assert k['last_weapon_result']==1
        wanted[case+':'+p.stem]=str(uuid.UUID(k['last_weapon_operation']))
failed=read(R/'work/s5-completion/native100-p9-r11/PLAN.json')['operations']['shot4']
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
    rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
    for w in ['common','world']:rec.marker(v,w)
    before={w:rec.table_metadata(v,w)for w in ['common','world']}
    try:
        rec.iso.FIXTURE=reader
        now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in base]
        world=rec.fixture(v,['inspect-world'],time.monotonic()+30)
        life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
    finally:rec.iso.FIXTURE=old
    operations={}
    for name,op in wanted.items():
        rows=json.loads(rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'"))
        operations[name]={'operation':op,'rows':rows}
    rejected=int(rec.pg(v,'world',"SELECT COUNT(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+str(uuid.UUID(failed))+"'"))
    after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
    rec.write(out,{'status':'READONLY_FINAL100_CAPTURE_NOT_SEMANTIC_ACCEPTANCE','current':now,'world':world,'target2Life':life,'operations':operations,'sources':sources,'rateRejectedOperation':failed,'rateRejectedDurableRows':rejected,'readerSha256':H(reader),'previousReader8Unchanged':True,'baselineCaptureSha256':H(D/'CAPTURE-adoption.json'),'allReadOnlyTableDigestsExact':True,'tableDigests':after,'DBWritten':False})
print(json.dumps({'status':'FINAL100_CAPTURED','path':str(out),'sha256':H(out),'receiptNames':len(wanted)}))
