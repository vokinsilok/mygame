"""Qualify three read-only commands against reader8 and all50 existing saves; never seeds or writes."""
from pathlib import Path
import hashlib,importlib.util,json,subprocess,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';DLL=D/'readonly-reader9/bin/Release/net10.0/P9ReadOnly9.dll';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
assert DLL.is_file()and not DLL.is_symlink()and not(D/'READER9-QUALIFICATION.json').exists()
stage=json.loads((D/'STAGED.json').read_text())
for name,value in stage['proposed'].items():assert H(D/'proposed'/name)==value
for name,value in stage['before'].items():assert H(R/'apps/unity/DevGame/Assets/DevGame/S1/Runtime'/name)==value
guards=[]
for action in ['seed-population','self-check','self-check-calendar']:
    c=subprocess.run(['dotnet',str(DLL),action],capture_output=True,text=True,timeout=10)
    assert c.returncode!=0 and 'READONLY_ACTIONS_ONLY'in c.stderr+c.stdout
    guards.append({'action':action,'rejectedBeforeEnvironmentOrStore':True,'exitCode':c.returncode})
spec=importlib.util.spec_from_file_location('p9readonly',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
old=rec.iso.FIXTURE;assert H(old)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);basePath=S/'evidence/s5-native99-knife-carry-owner-attack-miss-restore-conservation50.json';base=json.loads(basePath.read_text())['current']
assert H(basePath)=='4daa559967ad06a8d45c28e817f7f86cd11bb3214b2953b7fbf3dbb369e1ba46'
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
    rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
    for w in ['common','world']:rec.marker(v,w)
    before={w:rec.table_metadata(v,w)for w in ['common','world']}
    oldRows=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in base]
    oldWorld=rec.fixture(v,['inspect-world'],time.monotonic()+30);oldLife=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
    assert oldRows==base
    try:
        rec.iso.FIXTURE=DLL
        rows=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in base]
        world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
    finally:rec.iso.FIXTURE=old
    assert rows==oldRows and world==oldWorld and life==oldLife
    after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
    report={'status':'READONLY_READER9_INSPECT_LIFE_WORLD_QUALIFIED_AGAINST_READER8_ALL50_EXACT_NO_WRITER',
        'dll':str(DLL),'dllSha256':H(DLL),'canonicalReader8Sha256':H(old),'baselineSha256':H(basePath),
        'all50VersionFormatStateSnapshotExact':True,'worldAndLifeExact':True,'allApplicationTableDigestsExact':True,
        'commandGuards':guards,'qualifiedActions':['inspect','inspect-life','inspect-world'],'writerQualified':False,
        'characterFormat':8,'supportsAdditionalTemplateIDs':[33,34,35],'activeCanonicalReader8Replaced':False,
        'current':rows,'tableDigests':after,'stagedSourceProofSha256':H(D/'STAGED.json')}
    rec.write(D/'READER9-QUALIFICATION.json',report)
print(json.dumps({k:v for k,v in report.items()if k not in ['dll','current','tableDigests','commandGuards']}))
