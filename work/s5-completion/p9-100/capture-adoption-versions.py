from pathlib import Path
import hashlib,importlib.util,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';S=R/'work/s3-t3-stand/stands/t4-world-migration-r1';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
base=json.loads((S/'private/s5-pre-p9-100-20261211-r1/typed-before.json').read_text())['characters'];now=json.loads((D/'CAPTURE-adoption.json').read_text())['current']
spec=importlib.util.spec_from_file_location('r100versions',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1')
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster());before={w:rec.table_metadata(v,w)for w in ['common','world']};rows=[]
 for n,(a,b)in enumerate(zip(base,now)):
  assert all(a[k]==b[k]for k in a if k!='version') and b['version']>=a['version']
  if a['version']==b['version']:continue
  q="SELECT coalesce(json_agg(json_build_object('version',version,'operation',operation_id,'result',encode(result,'hex'),'receipt',world_receipt IS NOT NULL) ORDER BY version),'[]') FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND character_id='"+a['account_id']+"' AND version>"+str(a['version'])+" AND version<="+str(b['version'])
  receipts=json.loads(rec.pg(v,'world',q));assert [x['version']for x in receipts]==list(range(a['version']+1,b['version']+1))and all(x['receipt']for x in receipts)
  rows.append({'ordinal':n,'account':a['account_id'],'before':a['version'],'after':b['version'],'receipts':receipts})
 after={w:rec.table_metadata(v,w)for w in ['common','world']};assert before==after
 out=D/'ADOPTION-VERSION-RECEIPTS.json';assert not out.exists();rec.write(out,{'status':'ALL50_BYTES_AND_SNAPSHOTS_EXACT_EACH_VERSION_ADVANCE_HAS_ONE_DURABLE_RECEIPT','rows':rows,'readonlyDigestsExact':True,'tables':after,'captureSha256':H(D/'CAPTURE-adoption.json')})
print(json.dumps({'status':'CAPTURED_VERSION_RECEIPTS_NOT_YET_SEMANTICALLY_CLASSIFIED','rows':[{'ordinal':x['ordinal'],'count':len(x['receipts']),'firstResult':bytes.fromhex(x['receipts'][0]['result']).decode(errors='replace')[:160]}for x in rows]}),flush=True)
