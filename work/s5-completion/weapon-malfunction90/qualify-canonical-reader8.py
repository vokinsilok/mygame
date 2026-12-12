from pathlib import Path
import hashlib,importlib.util,json,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';P=D/'reader8'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('rec8',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
v,source=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);dll=R/'tests/s3/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll'
assert v['server']=='627b1fae-7420-4177-9128-3ad5e7bab657' and v['source_run']=='t3-visual-corpse-s3b-r1' and v['run_id']!=source['run_id']
pins=json.loads((P/'SOURCE-PINS.json').read_text());assert dll.is_file() and all(H(R/p)==h for p,h in pins.items())
backup=S/'private/s5-pre-format8-malfunction-20261210-r1';manifest=rec.read_typed(backup/'BACKUP.json');assert manifest['complete'] and H(backup/'typed-before.json')==manifest['typedBeforeSha256']
before=rec.read_typed(backup/'typed-before.json');assert len(before['characters'])==50
def inspect(args):
 raw=rec.process(['dotnet',str(dll)]+args,env=rec.iso.child_environment(v),timeout=30);j=json.loads(raw)
 assert j['purpose']==rec.iso.PURPOSE and j['run_id']==v['run_id'] and j['server_id']==v['server']
 assert j['result']['readonly_inspection'] is True
 return j['result']
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 tb={w:rec.table_metadata(v,w) for w in ['common','world']}
 chars=[inspect(['inspect','--account-id',x['account_id']]) for x in before['characters']]
 assert chars==before['characters'] and all(x['format']==7 for x in chars)
 docs=inspect(['inspect-world'])['documents'];assert docs==before['documents']
 life=[inspect(['inspect-life','--account-id',x['account_id']]) for x in chars[:3]]
 ta={w:rec.table_metadata(v,w) for w in ['common','world']};assert tb==ta==before['tables']
 assert all(H(R/p)==h for p,h in pins.items())
 out={'status':'CANONICAL_FORMAT8_READER_INSPECT_PATH_QUALIFIED_ON_EXISTING_FORMAT7_DATA','readerSha256':H(dll),'sourcePinsSha256':H(P/'SOURCE-PINS.json'),'backupManifestSha256':H(backup/'BACKUP.json'),'characters':chars,'life':life,'documents':docs,'tableDigests':ta,'summary':{'all50ExistingCharactersExact':True,'all7DocumentsExact':True,'threeLifeAndLegacyCorpsesDecoded':True,'allPersistedTableDigestsExact':True,'DBWritten':False,'format8MigrationOrNativeProof':False}}
 rec.write(D/'canonical-reader8/QUALIFIED.json',out);print(json.dumps({'status':out['status'],'readerSha256':out['readerSha256'],'summary':out['summary']}))
