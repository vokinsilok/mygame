"""Read only with the qualified P9 reader; requires the owned route to be stopped."""
from pathlib import Path
import argparse,hashlib,importlib.util,json,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
p=argparse.ArgumentParser();p.add_argument('phase',choices=['adoption','native','restored']);a=p.parse_args();out=D/('CAPTURE-'+a.phase+'.json');assert not out.exists()
reader=D/'readonly-reader9/bin/Release/net10.0/P9ReadOnly9.dll';assert H(reader)=='f764e69e0a17306c6a42acd3c1a85e2bdef15dd1bb72c40914e752aa4477740a'
qualification=json.loads((D/'READER9-QUALIFICATION.json').read_text());assert qualification
spec=importlib.util.spec_from_file_location('r100capture',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec)
old=rec.iso.FIXTURE;assert H(old)=='2a039bf6968c10818d005aa846069dfdcb9061eab2949cc199157d900106cfec'
v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);backup=S/'private/s5-pre-p9-100-20261211-r1/BACKUP.json';assert H(backup)=='f0678f2f657d3a43fe0befda01216217faf415fdc27c87203439e2a8efc616fe'
b=json.loads(backup.read_text());assert b['complete'];beforeFile=backup.parent/'typed-before.json';assert H(beforeFile)==b['typedBeforeSha256'];baseline=json.loads(beforeFile.read_text());base=baseline['characters']
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
    rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
    for w in ['common','world']:rec.marker(v,w)
    tablesBefore={w:rec.table_metadata(v,w)for w in ['common','world']}
    try:
        rec.iso.FIXTURE=reader
        current=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30)for x in base]
        docs=rec.fixture(v,['inspect-world'],time.monotonic()+30)['documents']
        life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
    finally:rec.iso.FIXTURE=old
    operations={}
    native=R/'work/s5-completion/native100-p9-r1';route=json.loads((native/'route.json').read_text())
    wanted={x['id']:x['operation']for x in route['steps']if x.get('operation') and (x['kind']=='weapon-action' or x.get('action')=='shop-buy')}
    for key in native.glob('KEYBOARD-*.json'):
        k=json.loads(key.read_text());op=k.get('last_weapon_operation','')
        if op and op!='00000000-0000-0000-0000-000000000000':wanted['keyboard:'+key.stem]=op
    import uuid
    for name,value in wanted.items():
        op=str(uuid.UUID(value));assert value==op
        raw=rec.pg(v,'world',"SELECT COALESCE(json_agg(json_build_object('owner',character_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL)), '[]'::json) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+op+"'")
        operations[name]={'operation':op,'rows':json.loads(raw)}
    tablesAfter={w:rec.table_metadata(v,w)for w in ['common','world']};assert tablesBefore==tablesAfter
    rec.write(out,{'status':'READONLY100_CAPTURE_NOT_SEMANTIC_ACCEPTANCE','phase':a.phase,'readerSha256':H(reader),'previousReader8Unchanged':True,'current':current,'documents':docs,'target2Life':life,'operations':operations,'allReadOnlyTableDigestsExact':True,'tableDigests':tablesAfter,'baselineBackupSha256':H(backup),'DBWritten':False})
print(json.dumps({'status':'READONLY100_CAPTURED','phase':a.phase,'path':str(out),'sha256':H(out)}),flush=True)
