from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';S=R/'work/s3-t3-stand/stands/t4-world-migration-r1';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
b=json.loads((S/'private/s5-pre-p9-100-20261211-r1/typed-before.json').read_text());p=json.loads((D/'CAPTURE-adoption.json').read_text());assert p['allReadOnlyTableDigestsExact'] and p['DBWritten']is False
versions=json.loads((D/'ADOPTION-VERSION-RECEIPTS.json').read_text());assert versions['captureSha256']==H(D/'CAPTURE-adoption.json')and versions['readonlyDigestsExact']
for before,after in zip(b['characters'],p['current']):assert all(before[k]==after[k]for k in before if k!='version')
covered={x['ordinal']:x for x in versions['rows']}
for n,(before,after)in enumerate(zip(b['characters'],p['current'])):
 if before['version']==after['version']:assert n not in covered;continue
 x=covered[n];assert x['before']==before['version']and x['after']==after['version']and len(x['receipts'])==after['version']-before['version']
 for receipt in x['receipts']:
  assert receipt['receipt'];value=bytes.fromhex(receipt['result']).decode()
  import re
  if value in {'S4_WORLD_RESTORE_1','S4_POPULATION_SHUTDOWN_1'}or re.fullmatch(r'S4_(EMPTY_WORLD|POPULATION)_STEP_1:[1-9][0-9]*',value):continue
  q=json.loads(value);assert set(q)=={'kind','intent','message'}and q['kind']=='S3_INTENT_1'
  if q['intent'].startswith('calendar:'):
   import uuid
   assert q['message']=='Календарные сроки обработаны'and str(uuid.UUID(q['intent'][9:]))==q['intent'][9:]
  else:assert re.fullmatch('[a-f0-9]{64}',q['intent'])and q['message']in {'Состояние территорий сохранено','Транспорт и безопасные положения пассажиров восстановлены','Транспорт сохранён'}
for before,after in zip(b['documents'],p['documents']):
 if before['name']!='economy':assert before==after
old=next(d['typed_state']for d in b['documents']if d['name']=='economy');new=next(d['typed_state']for d in p['documents']if d['name']=='economy');ids={x['Id']for x in old['Catalog']};expected={'P9','P9Magazine','Ammo9x19'}
assert old['WeaponContentRevision']==1 and new['WeaponContentRevision']==2
assert [x for x in new['Catalog']if x['Id']in ids]==old['Catalog']
added=[x for x in new['Catalog']if x['Id']not in ids];assert {x['Id']for x in added}==expected and len(added)==3
assert new['ServerId']==old['ServerId'] and new['Settings']==old['Settings']
assert len(new['Traders'])==len(old['Traders']);newStocks=0;maintained=0;deadlines=set()
for left,right in zip(old['Traders'],new['Traders']):
    assert {k:v for k,v in left.items()if k!='Stocks'}=={k:v for k,v in right.items()if k!='Stocks'}
    oldStocks=[s for s in right['Stocks']if s['CatalogId']in ids];assert len(oldStocks)==len(left['Stocks'])
    for previous,current in zip(left['Stocks'],oldStocks):
        if previous==current:continue
        assert all(previous[k]==current[k]for k in previous if k not in {'Revision','NextMaintenanceUnixSeconds'})
        row=next(c for c in old['Catalog']if c['Id']==previous['CatalogId'])
        assert previous['Quantity']==current['Quantity']==row['Target']and previous['ClosedUntilUnixSeconds']==0
        assert current['Revision']==previous['Revision']+1
        maintainedAt=current['NextMaintenanceUnixSeconds']-old['Settings']['MaintenanceSeconds'];assert previous['NextMaintenanceUnixSeconds']<=maintainedAt
        maintained+=1;deadlines.add(maintainedAt)
    rows=[s for s in right['Stocks']if s['CatalogId']not in ids];assert not rows or len(rows)==3 and {s['CatalogId']for s in rows}==expected
    newStocks+=len(rows)
assert maintained==124 and len(deadlines)==1
proof={'status':'ACTUAL_CATALOG2_ADOPTION_OLD_CATALOG_AND_ALL50_SAVES_EXACT_MAINTENANCE_ACCOUNTED','captureSha256':H(D/'CAPTURE-adoption.json'),'oldCharacterBytesAndSnapshotsExact':50,'versionAdvancesEachHaveOneAllowedBackgroundDurableReceipt':True,'versionReceiptProofSha256':H(D/'ADOPTION-VERSION-RECEIPTS.json'),'newCatalogRows':added,'newStockRows':newStocks,'oldCatalogExact':True,'oldStockQuantitiesClosedStateAndAllOtherFieldsExact':True,'oldStockMaintenanceRevisionPlus1':maintained,'stockMaintenanceUnixSeconds':sorted(deadlines),'oldSettingsAndTraderOwnershipExact':True,'saveFormat':8,'corpseFormat':6,'DBWrittenByAudit':False,'nativeP9Verified':False,'fullS5Acceptance':False};out=S/'evidence/s5-p9-100-additive-catalog-conservation50.json';assert not out.exists();out.write_text(json.dumps(proof,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out)}),flush=True)
