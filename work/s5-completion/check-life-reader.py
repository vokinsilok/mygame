from pathlib import Path
import hashlib,importlib.util,json,time,xml.etree.ElementTree as ET
R=Path('/Users/vokinsilok/DevGame');spec=importlib.util.spec_from_file_location('life_read',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');E=rec.iso.run_path(v['run'])/'evidence';b=E/'s5-native83-failed-owner-ack-conservation50.json';base=json.loads(b.read_text())['current'];before={k:rec.table_metadata(v,k) for k in ['common','world']};rows=[]
for ordinal in [0,1]:
 old=base[ordinal];now=rec.fixture(v,['inspect-life','--account-id',old['account_id']],time.monotonic()+30);assert now['readonly_inspection'] and now['snapshot']==old['snapshot'] and now['state_sha256']==old['state_sha256'] and now['version']==old['version'];assert now['death'] is None and not now['nlr_zones'] and not now['corpses'] and now['warning'] is None and now['ban'] is None;rows.append({'ordinal':ordinal,'record':now})
after={k:rec.table_metadata(v,k) for k in ['common','world']};assert before==after
D=R/'work/s5-completion/life-reader';project=R/'tests/s3/ScenarioFixture/ScenarioFixture.csproj';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();pins={str(project.relative_to(R)):H(project)}
for row in ET.parse(project).findall('.//Compile'):
 for p in project.parent.glob(row.attrib['Include']):pins[str(p.resolve().relative_to(R))]=H(p)
for p in project.parent.rglob('*.cs'):
 if not any(x in ['bin','obj'] for x in p.relative_to(project.parent).parts):pins[str(p.relative_to(R))]=H(p)
for p in [project.parent/'verify-source-fragments.py',project.parent/'SourceFragments/SCOPE.json']:pins[str(p.relative_to(R))]=H(p)
proof={'status':'READONLY_INSPECT_LIFE_CHECKED_ON_UNCHANGED_TWO_EXISTING_FORMAT7_CHARACTERS','baselineSha256':H(b),'current':rows,'beforeTables':before,'afterTables':after,'allPersistedTableDigestsExact':True,'oldInspectSnapshotUnchanged':True,'sourcePins':pins,'fixtureDllSha256':H(rec.iso.FIXTURE),'buildLogSha256':H(D/'build-r2.log'),'sourceFrozen84Changed':False,'fixtureWritesS5Qualified':False};p=E/'s5-life-reader-qualified2.json';rec.write(p,proof);print({'proofSha256':H(p),'sourceFiles':len(pins),'readOnlyRecords':2,'allPersistedTableDigestsExact':True})
