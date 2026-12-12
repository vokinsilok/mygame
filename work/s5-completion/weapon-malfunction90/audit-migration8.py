from pathlib import Path
import hashlib,importlib.util,json,struct
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('rec8audit',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);reader=D/'reader8/bin/Release/net10.0/ScenarioReadOnly8.dll';q=json.loads((D/'READER8-QUALIFIED.json').read_text());assert H(reader)==q['readerSha256'];out=S/'evidence/s5-format8-cold-migration50.json';assert not out.exists()
def inspect(args):
 j=json.loads(rec.process(['dotnet',str(reader)]+args,env=rec.iso.child_environment(v),timeout=30));assert j['purpose']==rec.iso.PURPOSE and j['run_id']==v['run_id'] and j['server_id']==v['server'];return j['result']
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 tb={w:rec.table_metadata(v,w) for w in ['common','world']};current=[inspect(['inspect','--account-id',x['account_id']]) for x in q['characters']]
 raw=json.loads(rec.pg(v,'world',"SELECT json_agg(json_build_object('id',character_id,'format',format_version,'bytes',encode(state,'hex'))) FROM devgame_world.characters WHERE server_id='"+v['server']+"'"));byid={x['id']:x for x in raw};assert len(byid)==50
 rec.write(D/'MIGRATION8-CAPTURE-r2.json',{'current':current,'raw':raw,'tablesBefore':tb})
 diffs=[{'ordinal':n,'oldFormat':a['format'],'newFormat':b['format'],'oldVersion':a['version'],'newVersion':b['version'],'snapshotDifferences':{k:{'old':a['snapshot'].get(k),'new':b['snapshot'].get(k)} for k in set(a['snapshot'])|set(b['snapshot']) if a['snapshot'].get(k)!=b['snapshot'].get(k)}} for n,(a,b) in enumerate(zip(q['characters'],current)) if a['snapshot']!=b['snapshot'] or b['format']!=8]
 print(json.dumps({'migrationDifferences':diffs},ensure_ascii=False),flush=True)
 for a,b in zip(q['characters'],current):
  assert a['account_id']==b['account_id'] and a['snapshot']==b['snapshot'] and b['format']==8 and b['version']>a['version']
  row=byid[b['account_id']];data=bytes.fromhex(row['bytes']);assert row['format']==8 and data[:4]==struct.pack('<i',8)
  assert hashlib.sha256(struct.pack('<i',7)+data[4:]).hexdigest()==a['state_sha256']
 versionReceipts=[]
 for a,b in zip(q['characters'],current):
  rows=json.loads(rec.pg(v,'world',"SELECT coalesce(json_agg(json_build_object('version',version,'operation',operation_id,'resultSha256',encode(sha256(result),'hex')) ORDER BY version),'[]') FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND character_id='"+a['account_id']+"' AND version>"+str(a['version'])))
  assert [x['version'] for x in rows]==list(range(a['version']+1,b['version']+1))
  versionReceipts.append({'account_id':a['account_id'],'before':a['version'],'after':b['version'],'receipts':rows})
 docs=inspect(['inspect-world'])['documents'];ta={w:rec.table_metadata(v,w) for w in ['common','world']};assert ta==tb
 proof={'status':'ACTUAL_COLD_BOOT_FORMAT7_TO8_ALL50_HEADER_ONLY_CONSERVATION','current':current,'documents':docs,'versionReceipts':versionReceipts,'readerSha256':H(reader),'baselineSha256':H(D/'READER8-QUALIFIED.json'),'summary':{'all50Format8AllVersionAdvancesAccountedByDurableReceipts':True,'all50BytesExactExceptFormatTag':True,'all50SnapshotsBodyMoneyXPAmmoMassHAndUIDsExact':True,'allReadOnlyTableDigestsExact':True,'resetReseedRefund':False,'nativeMalfunctionProof':False,'firstAuditIncorrectlyAssumedExactlyOneVersionAdvancePerCharacter':True,'ordinaryCorpseExpiryCalendarAndEmptyWorldStepsRetained':True},'tableDigests':ta};rec.write(out,proof);rec.write(D/'MIGRATION8.json',{'status':proof['status'],'proofSha256':H(out),'proofPath':str(out),'summary':proof['summary']});print(json.dumps({'status':proof['status'],'proofSha256':H(out),'summary':proof['summary']}))
