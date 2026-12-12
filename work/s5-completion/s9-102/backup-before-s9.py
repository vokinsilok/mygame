#!/usr/bin/env python3
"""Read-only checkpoint of the verified recovery world before the first additive P9 catalog adoption; save format stays8."""
from pathlib import Path
import contextlib,hashlib,importlib.util,json,os,subprocess,sys,time
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');spec=importlib.util.spec_from_file_location('s5_checkpoint',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
values,source=rec.load_recovery('t4-world-migration-r1');rec.require(values['server']=='627b1fae-7420-4177-9128-3ad5e7bab657' and values['source_run']=='t3-visual-corpse-s3b-r1' and values['run_id']!=source['run_id'] and (values['common_port'],values['world_port'])==(5380,8077),'S5_CHECKPOINT_VERIFIED_COPY_ONLY')
D=rec.iso.run_path(values['run']);baseline=R/'work/s5-completion/native101-restore-r5/AFTER-CAPTURE.json';rec.require(not baseline.is_symlink() and rec.file_hash(baseline)=='045f17d92de48f662d46d37c70f2b39b8245c3aaafd77b6a014586e51f4c4c14','S5_PUBLIC_BASELINE_PIN');B=json.loads(baseline.read_text());accounts=B['current'];rec.require(len(accounts)==50 and all(x['format']==8 for x in accounts),'S5_CHECKPOINT_FORMAT8_50')
reader=R/'work/s5-completion/s9-102/readonly-reader11/bin/Release/net10.0/S5ReadOnly11.dll'
assert rec.file_hash(reader)=='f24a72a7aca60368c6c5f2968b5e6188a4bd85def11b5a936ded313f623114ee'
assert rec.file_hash(R/'work/s5-completion/s9-102/READER11-QUALIFICATION.json')=='6d66370ba455d25c7195c8ec397bc77875f942c5f6b492b4ce7c92fe9378bdf3'
canonical=rec.iso.FIXTURE;assert rec.file_hash(canonical)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
def inspect(args,deadline):
 try:
  rec.iso.FIXTURE=reader
  return rec.fixture(values,args,deadline)
 finally:rec.iso.FIXTURE=canonical
O=D/'private/s5-pre-s9-102-20261211-r1';rec.require(not O.exists() and not O.is_symlink(),'S5_CHECKPOINT_CREATE_ONLY')
def capture():
 deadline=time.monotonic()+240;characters=[]
 for old in accounts:
  x=inspect(['inspect','--account-id',old['account_id']],deadline);rec.require(x.get('readonly_inspection') is True and x['format']==8 and x==old,'S5_CHECKPOINT_BASELINE_DRIFT');characters.append(x)
 doc=inspect(['inspect-world'],deadline);rec.require(doc.get('readonly_inspection') is True and len(doc['documents'])==7 and all(x.get('persisted') is True and x['FormatVersion']==1 for x in doc['documents']),'S5_CHECKPOINT_TYPED_DOCUMENTS')
 return {'characters':characters,'documents':doc['documents'],'tables':{which:rec.table_metadata(values,which) for which in ['common','world']}}
with rec.lock(D/'.route.lock'),rec.lock(D/'.fixture.lock'):
 rec.ports_free(5380,8077);cluster=rec.iso.existing_cluster();rec.no_connections(values,cluster)
 for which in ['common','world']:rec.marker(values,which)
 rec.iso.private_directory(O,True);before=capture();rec.write(O/'typed-before.json',before);print('S5_CHECKPOINT_TYPED50_AND_DOCUMENTS7_CAPTURED_READONLY',flush=True)
 manifest={'purpose':'devgame-s5-pre-s9-102-checkpoint-v1','run':values['run'],'run_id':values['run_id'],'world':values['server'],'complete':False,'baselineSha256':rec.file_hash(baseline),'typedBeforeSha256':rec.file_hash(O/'typed-before.json'),'sourceStopped':True,'sourceDeletedOrReset':False,'dumps':{}}
 rec.write(O/'BACKUP.json',manifest)
 for which in ['common','world']:
  rec.no_connections(values,cluster);out=O/(which+'.dump');fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
  with os.fdopen(fd,'wb') as stream:rec.process([str(rec.iso.PG_BIN/'pg_dump'),'--format=custom','--no-owner','--no-privileges','--lock-wait-timeout=10s'],env=rec.iso.pg_environment(55432,values[which+'_database'],values[which+'_database'],values[which]),stdout=stream,timeout=60)
  toc=rec.process([str(rec.iso.PG_BIN/'pg_restore'),'--list',str(out)],timeout=30);rec.require(b'TABLE DATA' in toc,'S5_CHECKPOINT_ARCHIVE_TOC')
  manifest['dumps'][which]={'bytes':out.stat().st_size,'sha256':rec.file_hash(out),'tocSha256':hashlib.sha256(toc).hexdigest(),'archiveListVerified':True};print('S5_CHECKPOINT_DUMP_VERIFIED '+which,flush=True)
 after=capture();rec.write(O/'typed-after.json',after);rec.require(before==after,'S5_CHECKPOINT_SOURCE_CHANGED');rec.no_connections(values,cluster);rec.ports_free(5380,8077)
 manifest.update(complete=True,typedAfterSha256=rec.file_hash(O/'typed-after.json'),typed50Documents7AndAllPersistedTableDigestsExact=True);rec.iso.replace_private(O/'BACKUP.json',manifest)
 public={'purpose':manifest['purpose'],'run':values['run'],'world':values['server'],'complete':True,'backupManifestPath':str(O/'BACKUP.json'),'backupManifestSha256':rec.file_hash(O/'BACKUP.json'),'typed50Documents7AndAllPersistedTableDigestsExact':True,'dumps':manifest['dumps'],'DBWritten':False,'sourceDeletedOrReset':False};rec.write(D/'evidence/s5-pre-s9-102-checkpoint-20261211.json',public);print(json.dumps({'status':'S5_PRE_S9_102_BACKUP_COMPLETE_SOURCE_UNCHANGED','proof':str(D/'evidence/s5-pre-s9-102-checkpoint-20261211.json')}),flush=True)
