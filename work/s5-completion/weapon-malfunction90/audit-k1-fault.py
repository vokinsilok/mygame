from pathlib import Path
import copy,hashlib,importlib.util,json,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
spec=importlib.util.spec_from_file_location('recfault',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';baseline=E/'s5-format8-cold-migration50.json';base=rec.read_typed(baseline)['current'];ops=json.loads((D/'OPERATIONS.json').read_text());out=E/'s5-native90-k1-fault-persistence50.json';assert not out.exists()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 tb={w:rec.table_metadata(v,w) for w in ['common','world']};current=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];ta={w:rec.table_metadata(v,w) for w in ['common','world']};assert ta==tb
 assert all(base[n]['state_sha256']==current[n]['state_sha256'] and base[n]['snapshot']==current[n]['snapshot'] for n in range(50) if n!=1)
 a,b=base[1]['snapshot'],current[1]['snapshot'];items=copy.deepcopy(a['items']);gun=next(x for x in items if x['template']=='Rifle');assert gun['slot']=='Weapon' and gun['bolt']==1 and gun['chamber']==2;gun.update(slot='Hands',bolt=3)
 assert sorted(items,key=lambda i:i['uid'])==sorted(b['items'],key=lambda i:i['uid'])
 for key in ['body_id','money','general_xp','skills','ammunition','weight_grams','life']:assert a[key]==b[key]
 assert b['money']==100007 and b['life']=='Conscious' and all(x['format']==8 for x in current)
 count=int(rec.pg(v,'world',"SELECT count(*) FROM devgame_world.operations WHERE server_id='"+v['server']+"' AND operation_id='"+ops['k1Fault']+"' AND character_id='"+ops['account']+"'"));assert count==1
 proof={'status':'NATIVE90_K1_JAM_PERSISTED_WITHOUT_SHOT_OR_ITEM_LOSS','current':current,'baselineSha256':H(baseline),'operation':ops['k1Fault'],'summary':{'all49OtherSnapshotsAndStateExact':True,'allOldLivingUIDsAndItemPropertiesRetained':True,'actor1OnlyItemChangesRifleWeaponToHandsAndClosedToJammed':True,'actor1BodyMoneyXPAmmoMassExact':True,'oneOwnedDurableFaultReceipt':True,'allReadonlyTableDigestsExact':True,'DBWritten':False,'nativeNaturalProbabilityProof':False},'tableDigests':ta};rec.write(out,proof);rec.write(D/'K1-FAULT.json',{'status':proof['status'],'proofSha256':H(out),'proofPath':str(out),'summary':proof['summary']});print(json.dumps({'status':proof['status'],'proofSha256':H(out),'summary':proof['summary']}))
