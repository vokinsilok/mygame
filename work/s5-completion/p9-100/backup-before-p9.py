#!/usr/bin/env python3
"""Read-only checkpoint of the verified recovery world before the first additive P9 catalog adoption; save format stays8."""
from pathlib import Path
import contextlib,hashlib,importlib.util,json,os,subprocess,sys,time
sys.dont_write_bytecode=True
R=Path('/Users/vokinsilok/DevGame');spec=importlib.util.spec_from_file_location('s5_checkpoint',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
values,source=rec.load_recovery('t4-world-migration-r1');rec.require(values['server']=='627b1fae-7420-4177-9128-3ad5e7bab657' and values['source_run']=='t3-visual-corpse-s3b-r1' and values['run_id']!=source['run_id'] and (values['common_port'],values['world_port'])==(5380,8077),'S5_CHECKPOINT_VERIFIED_COPY_ONLY')
D=rec.iso.run_path(values['run']);baseline=D/'evidence/s5-native99-knife-carry-owner-attack-miss-restore-conservation50.json';rec.require(not baseline.is_symlink() and rec.file_hash(baseline)=='4daa559967ad06a8d45c28e817f7f86cd11bb3214b2953b7fbf3dbb369e1ba46','S5_PUBLIC_BASELINE_PIN');B=json.loads(baseline.read_text());accounts=B['current'];rec.require(len(accounts)==50 and all(x['format']==8 for x in accounts),'S5_CHECKPOINT_FORMAT8_50')
O=D/'private/s5-pre-p9-100-20261211-r1';rec.require(not O.exists() and not O.is_symlink(),'S5_CHECKPOINT_CREATE_ONLY')
def capture():
 deadline=time.monotonic()+240;characters=[]
 for old in accounts:
  x=rec.fixture(values,['inspect','--account-id',old['account_id']],deadline);rec.require(x.get('readonly_inspection') is True and x['format']==8 and x==old,'S5_CHECKPOINT_BASELINE_DRIFT');characters.append(x)
 doc=rec.fixture(values,['inspect-world'],deadline);rec.require(doc.get('readonly_inspection') is True and len(doc['documents'])==7 and all(x.get('persisted') is True and x['FormatVersion']==1 for x in doc['documents']),'S5_CHECKPOINT_TYPED_DOCUMENTS')
 return {'characters':characters,'documents':doc['documents'],'tables':{which:rec.table_metadata(values,which) for which in ['common','world']}}
with rec.lock(D/'.route.lock'),rec.lock(D/'.fixture.lock'):
 rec.ports_free(5380,8077);cluster=rec.iso.existing_cluster();rec.no_connections(values,cluster)
 for which in ['common','world']:rec.marker(values,which)
 rec.iso.private_directory(O,True);before=capture();rec.write(O/'typed-before.json',before);print('S5_CHECKPOINT_TYPED50_AND_DOCUMENTS7_CAPTURED_READONLY',flush=True)
 manifest={'purpose':'devgame-s5-pre-p9-100-checkpoint-v1','run':values['run'],'run_id':values['run_id'],'world':values['server'],'complete':False,'baselineSha256':rec.file_hash(baseline),'typedBeforeSha256':rec.file_hash(O/'typed-before.json'),'sourceStopped':True,'sourceDeletedOrReset':False,'dumps':{}}
 rec.write(O/'BACKUP.json',manifest)
 for which in ['common','world']:
  rec.no_connections(values,cluster);out=O/(which+'.dump');fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
  with os.fdopen(fd,'wb') as stream:rec.process([str(rec.iso.PG_BIN/'pg_dump'),'--format=custom','--no-owner','--no-privileges','--lock-wait-timeout=10s'],env=rec.iso.pg_environment(55432,values[which+'_database'],values[which+'_database'],values[which]),stdout=stream,timeout=60)
  toc=rec.process([str(rec.iso.PG_BIN/'pg_restore'),'--list',str(out)],timeout=30);rec.require(b'TABLE DATA' in toc,'S5_CHECKPOINT_ARCHIVE_TOC')
  manifest['dumps'][which]={'bytes':out.stat().st_size,'sha256':rec.file_hash(out),'tocSha256':hashlib.sha256(toc).hexdigest(),'archiveListVerified':True};print('S5_CHECKPOINT_DUMP_VERIFIED '+which,flush=True)
 after=capture();rec.write(O/'typed-after.json',after);rec.require(before==after,'S5_CHECKPOINT_SOURCE_CHANGED');rec.no_connections(values,cluster);rec.ports_free(5380,8077)
 manifest.update(complete=True,typedAfterSha256=rec.file_hash(O/'typed-after.json'),typed50Documents7AndAllPersistedTableDigestsExact=True);rec.iso.replace_private(O/'BACKUP.json',manifest)
 public={'purpose':manifest['purpose'],'run':values['run'],'world':values['server'],'complete':True,'backupManifestPath':str(O/'BACKUP.json'),'backupManifestSha256':rec.file_hash(O/'BACKUP.json'),'typed50Documents7AndAllPersistedTableDigestsExact':True,'dumps':manifest['dumps'],'DBWritten':False,'sourceDeletedOrReset':False};rec.write(D/'evidence/s5-pre-p9-100-checkpoint-20261211.json',public);print(json.dumps({'status':'S5_PRE_P9_100_BACKUP_COMPLETE_SOURCE_UNCHANGED','proof':str(D/'evidence/s5-pre-p9-100-checkpoint-20261211.json')}),flush=True)
