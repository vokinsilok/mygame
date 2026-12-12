from pathlib import Path
import hashlib,importlib.util,json,time,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('r90final',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);base=rec.read_typed(S/'evidence/s5-format8-cold-migration50.json')['current'];ops=json.loads((D/'OPERATIONS.json').read_text());m=json.loads((R/'work/s5-completion/native90-m700-r3/PREPARED.json').read_text());N=S/'private'
read=lambda p:json.loads(p.read_text());k=N/'native-a4c4cf0a32d141fab6e9e4d062026ba9';b=N/'native-88ddd89822624e519410f6b0cbe018e9';ids={'k1Fault':ops['k1Fault'],'k1Clear':ops['clearCompleted'],'k1Cancelled':ops['clearCancelled'],'m700Fault':ops['m700Fault'],'m700Clear':m['clearOperation'],'buyM700':m['buyOperation'],'buyAmmo':str(uuid.uuid5(uuid.UUID(v['run_id']),'native:1:s5_v90_m700_fault_clear_r1:buyAmmo')),'k1Shot':read(k/'observed-0013.json')['response']['operation'],'m700Shot':read(b/'observed-0007.json')['response']['operation']}
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 tb={w:rec.table_metadata(v,w) for w in ['common','world']};current=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
 receipts={}
 for key,op in ids.items():
  receipts[key]=json.loads(rec.pg(v,'world',"SELECT coalesce(json_agg(json_build_object('id',operation_id,'actor',character_id,'version',version,'result',encode(result,'hex'))),'[]') FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'"))
 ta={w:rec.table_metadata(v,w) for w in ['common','world']};assert ta==tb
 rec.write(D/'FINAL-CAPTURE.json',{'current':current,'world':world,'targetLife':life,'receipts':receipts,'operationIds':ids,'tableDigests':ta,'readonlyTableDigestsExact':True,'canonicalReaderSha256':H(rec.iso.FIXTURE),'portsFree':True,'DBWritten':False});print('FINAL90_CAPTURE50_DOCS7_LIFE_AND9_OPERATION_IDS_READONLY_TABLE_DIGESTS_EXACT')
