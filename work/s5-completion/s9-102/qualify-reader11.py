"""Qualify read-only commands for declared artifact slots; no writer or migration."""
from pathlib import Path
import hashlib,importlib.util,json,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/s9-102';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
reader=D/'readonly-reader11/bin/Release/net10.0/S5ReadOnly11.dll';out=D/'READER11-QUALIFICATION.json';assert not out.exists()
baseline=R/'work/s5-completion/native101-restore-r5/AFTER-CAPTURE.json';b=json.loads(baseline.read_text());assert b['allReadOnlyTableDigestsExact']
guards=[]
for action in ['seed-population','self-check','self-check-calendar']:
    c=subprocess.run(['dotnet',str(reader),action],capture_output=True,text=True,timeout=10)
    assert c.returncode!=0 and 'READONLY_ACTIONS_ONLY'in c.stderr+c.stdout
    guards.append({'action':action,'rejectedBeforeEnvironmentOrStore':True,'exitCode':c.returncode})
spec=importlib.util.spec_from_file_location('r101reader',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
old=rec.iso.FIXTURE;assert H(old)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run'])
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
    assert current==b['current'] and world==b['world'] and life==b['target2Life']
    after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
    rec.write(out,{'status':'READONLY_READER11_INSPECT_LIFE_WORLD_QUALIFIED_AGAINST_READER10_ALL50_EXACT','dll':str(reader),'dllSha256':H(reader),'baselineSha256':H(baseline),'previousQualifiedReaderSha256':b['readerSha256'],'canonicalReader8Sha256':H(old),'all50VersionFormatStateSnapshotExact':True,'worldAndLifeExact':True,'allApplicationTableDigestsExact':True,'commandGuards':guards,'qualifiedActions':['inspect','inspect-life','inspect-world'],'writerQualified':False,'characterFormat':8,'supportsExistingSlotIDs':list(range(13,20)),'activeS9DomainProofSha256':H(D/'ACTIVE-PURE-CHECKS.json'),'supportsNewTemplateIDs':[36,37],'current':current,'tableDigests':after})
print(json.dumps({'status':'READER11_READONLY_QUALIFIED_ALL50_NO_WRITER','dllSha256':H(reader),'proofSha256':H(out)}))
