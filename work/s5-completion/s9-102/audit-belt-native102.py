"""Bounded installed102 catalog+belt proof. S9 runtime and fullS5 explicitly remain open."""
from pathlib import Path
import hashlib,json,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native102-coordinator-r1';C=R/'work/s5-completion/native102-belt-r1';S=R/'work/s3-t3-stand/stands/t4-world-migration-r1';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
basePath=R/'work/s5-completion/native101-restore-r5/AFTER-CAPTURE.json';b=read(basePath);c=read(D/'AFTER-CAPTURE.json');assert c['baselineSha256']==H(basePath)and c['allReadOnlyTableDigestsExact']and c['allPreviousActor1And5OperationsExact']and not c['DBWritten'];old,now=b['current'],c['current'];assert len(old)==len(now)==50
for i in range(50):
 assert old[i]['account_id']==now[i]['account_id'] and now[i]['format']==8
 if i!=1:assert old[i]['state_sha256']==now[i]['state_sha256']and old[i]['snapshot']==now[i]['snapshot'],i
x,y=old[1]['snapshot'],now[1]['snapshot'];mutable={'position','money','hunger','thirst','fatigue','items','weight_grams','general_xp','skills'}
for k in x:
 if k not in mutable:assert x[k]==y[k],k
assert y['money']==x['money']-565==10147 and y['weight_grams']==x['weight_grams']+450==18115
assert y['general_xp']==x['general_xp']+5 and all(y['skills'][k]==x['skills'][k]+(5 if k=='Trading'else 0)for k in x['skills'])
assert 0<y['hunger']<=x['hunger'] and 0<y['thirst']<=x['thirst'] and x['fatigue']<=y['fatigue']<100 and y['health']==100 and y['blood_ml']==5000
oldItems={i['uid']:i for i in x['items']};items={i['uid']:i for i in y['items']};assert all(items.get(uid)==row for uid,row in oldItems.items())
added=[i for uid,i in items.items()if uid not in oldItems];assert len(added)==1
assert added[0]=={'uid':'fb23b3e8-b89d-931e-349e-366d4929c747','template':'ArtifactBelt','quantity':1,'slot':'Storage','parent_uid':'00000000-0000-0000-0000-000000000000','water_ml':0,'h':100.0,'m':100.0,'bolt':0,'chamber':0,'charge_seconds':0.0,'contaminated':False,'origin':'npc'}
allItems=[i for row in now for i in row['snapshot']['items']];assert len({i['uid']for i in allItems})==len(allItems)and not any(i['template']in ['S9','S9Magazine']for i in allItems)
assert not c['newFireOperations'];assert len(c['newOperations'])==now[1]['version']-old[1]['version']==494 and all(z['owner']==x['character_id']for z in c['newOperations'])
assert sorted(z['version']for z in c['newOperations'])==list(range(old[1]['version']+1,now[1]['version']+1))
result=read(C/'RESULT.json');N=Path(result['directory']);summary=read(N/'summary.json');assert result['finished']and H(N/'summary.json')==result['summarySha256']and len(summary['steps'])==28
rows={z['id']:z for z in summary['steps']}
def observation(id):
 z=rows[id];p=N/z['evidence'];assert z['passed']and H(p)==z['observed_sha256'];return read(p)
q=observation('quoteBelt')['response']['detail']['trade'];assert q['Total']==565 and not q['UsesTreasury']
assert next(i for i in observation('beltEquipped')['inventory']if i['template']==80)['slot']==13
assert next(i for i in observation('beltUnequipped')['inventory']if i['template']==80)['slot']==0
assert observation('final')['weapon_template']==1 and observation('final')['shots']==0
plan=read(C/'route.json');operations={}
for name in ['buyBelt','equipBelt','unequipBelt']:
 request=next(z['operation']for z in plan['steps']if z['id']==name)
 op=request
 if name!='buyBelt':
  role='s4-zone-intent:'+uuid.UUID(x['character_id']).hex+':'+uuid.UUID(request).hex
  op=str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:627b1fae-7420-4177-9128-3ad5e7bab657:'+role).encode()).digest()[:16]))
 matching=[z for z in c['newOperationResults']if z['operation']==op];assert len(matching)==1 and matching[0]['receipt']and matching[0]['owner']==x['character_id']
 if name!='buyBelt':
  binding=json.loads(bytes.fromhex(matching[0]['result']).decode());payload=json.loads(binding['payload'])
  assert binding['kind']=='s4-zone-intent'and binding['RequestId']==request and binding['actor']==x['character_id'] and payload['kind']==4 and payload['item']==added[0]['uid'] and payload['enabled']==(name=='equipBelt')
  response=observation(name)['response'];assert response['accepted']and response['outcome']=='committed'and response['operation']==request
 operations[name]={'request':request,'durableOperation':op}
be=next(z['typed_state']for z in b['world']['documents']if z['name']=='economy');ne=next(z['typed_state']for z in c['world']['documents']if z['name']=='economy');assert be['WeaponContentRevision']==2 and ne['WeaponContentRevision']==3 and len(be['Catalog'])==34 and len(ne['Catalog'])==41
oldRows={z['Id']:z for z in be['Catalog']};newRows={z['Id']:z for z in ne['Catalog']};expected={'S9':36,'S9Magazine':37,'ArtifactBelt':80,'RadiationMedicine':81,'PsiMedicine':82,'EmissionProtection':83,'PsiProtection':84}
assert {z['Id']:z['Template']for z in ne['Catalog']if z['Id']not in oldRows}==expected
for name,row in oldRows.items():
 want=dict(row)
 if name=='Artifact':want.update(Revision=row['Revision']+1,AcceptDestroyed=True)
 assert newRows[name]==want,name
assert be['Settings']==ne['Settings'];stockChanges=[];newStocks=0
for t in ne['Traders']:
 oldTrader=next(z for z in be['Traders']if z['Id']==t['Id']);assert {k:v for k,v in t.items()if k!='Stocks'}=={k:v for k,v in oldTrader.items()if k!='Stocks'}
 previous={z['CatalogId']:z for z in oldTrader['Stocks']};assert len(t['Stocks'])==len(previous)+7
 for z in t['Stocks']:
  name=z['CatalogId']
  if name not in previous:
   assert name in expected;newStocks+=1;assert z['Quantity']==100-(1 if name=='ArtifactBelt'and t['Id']=='5f9635cf-f6c0-2fae-8f1a-0d9d22336238'else 0)and z['ClosedUntilUnixSeconds']==0
  else:
   was=previous[name];changed={k:[was[k],v]for k,v in z.items()if was[k]!=v};assert set(changed)<={'Quantity','Revision','NextMaintenanceUnixSeconds'}
   assert z['Quantity']==was['Quantity']+(1 if name=='Ammo9x19'and t['Id']=='5f9635cf-f6c0-2fae-8f1a-0d9d22336238'else 0)
   assert z['Revision']==was['Revision']+1 and z['NextMaintenanceUnixSeconds']>was['NextMaintenanceUnixSeconds']
   if changed:stockChanges.append({'trader':t['Id'],'catalog':name,'changes':changed})
assert newStocks==28
admin=next(z['typed_state']for z in c['world']['documents']if z['name']=='administration');life=c['target2Life'];assert admin['Revision']==6 and life['ban']['tombstone']and life['ban']['version']==2 and life['snapshot']['life']=='Dead'and life['snapshot']['money']==85557
for f in result['frames']:assert H(Path(f['path']))==f['sha256']
assert read(D/'COORDINATOR.json')['worldControllerExitCode']==0 and not Path('/Users/vokinsilok/Library/Application Support/DevGame/DevGameS4/S2-controls.json').exists()
proof={'status':'BOUNDED_NATIVE102_RESTORED_CATALOG_AND_BELT_CONSERVATION50_PASS_S9_NATIVE_PENDING','baselineSha256':H(basePath),'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(C/'RESULT.json'),'current':now,'operations':operations,'oldStockMaintenance':stockChanges,'frames':result['frames'],'imageReview':{'reviewedCount':2,'beltCardAndFiringK1Visible':True,'beltIconMissingObserved':True,'newBeltArtSourceNotYetInstalled':True,'zoneEquipOwnerRPCSameAsZoneMenu':True,'hardwareClickOrGenericS2EquipProof':False},'summary':{'other49StateAndSnapshotsExact':True,'allOldItemTreesUIDsDurabilityOriginsExact':True,'allUIDsUnique':True,'beltBoughtFor565Equipped13ThenStored0':True,'oneNewBelt450g':True,'noShotsAmmoUseWearOrDamage':True,'oldAdmin6BanTombstone2DeadActor2Money85557Exact':True,'catalog34To41AdditiveAnd28NewStocks':True,'oldArtifactAcceptDestroyedPolicyRevisionOnly':True,'oneOld9x19Stock99To100NaturalMaintenance':True,'threeOrdinaryBeltReceiptsOneEach':True,'all5937PreviousActor1And5OperationHashesExact':True,'all494Actor1VersionIncrementsHaveReceipts':True,'S9PlayerItemPurchaseOrNativeProof':False,'fullS5Acceptance':False},'pauseReason':'Mac explicitly locked by Sky; owned orchestrator deliberately interrupted after belt, before S9 client/controls; world/common stopped0; separate pending user unlock question'}
out=S/'evidence/s5-native102-restored-catalog-belt-conservation50-s9-pending.json';assert not out.exists();out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary']}))
