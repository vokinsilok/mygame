from pathlib import Path
import copy,hashlib,importlib.util,json,struct,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/weapon-malfunction90';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
spec=importlib.util.spec_from_file_location('r90audit',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';basefile=E/'s5-format8-cold-migration50.json';base=read(basefile)['current'];C=read(D/'FINAL-CAPTURE.json');now=C['current'];ops=read(D/'OPERATIONS.json');N=S/'private'
assert C['readonlyTableDigestsExact'] and C['DBWritten'] is False and all(x['format']==8 for x in now)
assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n!=1)
a,b=base[1]['snapshot'],now[1]['snapshot'];original=copy.deepcopy(a['items']);gun=next(x for x in original if x['template']=='Rifle');mag=next(x for x in original if x['template']=='Magazine' and x['parent_uid']==gun['uid']);ammo=next(x for x in original if x['template']=='Ammo' and x['parent_uid']==mag['uid']);gun['h']-=.05;mag['h']-=.02;ammo['quantity']-=2
oldids={x['uid'] for x in original};actualold=[x for x in b['items'] if x['uid'] in oldids];assert sorted(original,key=lambda x:x['uid'])==sorted(actualold,key=lambda x:x['uid'])
uid=lambda op,role:str(uuid.UUID(bytes_le=hashlib.sha256(('devgame-s1-inventory-v2:'+op+':'+role).encode()).digest()[:16]));ids=C['operationIds'];m700=uid(ids['buyM700'],'s3-npc:M700:0');fixed=uid(m700,'fixed-magazine');expectedNew={uid(ids['k1Clear'],'m700-ejected-round'),m700,fixed,uid(m700,'magazine-ammo'),uid(m700,'chamber-ammo'),uid(ids['buyAmmo'],'s3-npc:Ammo308:0')};new=[x for x in b['items'] if x['uid'] not in oldids];assert {x['uid'] for x in new}==expectedNew and len(new)==6
assert sum(x['quantity'] for x in b['items'] if x['template']=='Ammo')==59 and sum(x['quantity'] for x in b['items'] if x['template']=='Ammo308')==4
m=next(x for x in new if x['uid']==m700);assert m['template']=='M700' and m['slot']=='Hands' and m['bolt']==1 and m['chamber']==3 and m['h']==99.95 and m['m']==100
assert next(x for x in new if x['uid']==fixed)['h']==99.98 and all(x['origin']=='npc' and x['m']==100 for x in new if x['uid']!=uid(ids['k1Clear'],'m700-ejected-round'))
ejected=next(x for x in new if x['uid']==uid(ids['k1Clear'],'m700-ejected-round'));assert ejected['template']=='Ammo' and ejected['quantity']==1 and ejected['h']==ejected['m']==100 and ejected['origin']=='ordinary'
assert a['body_id']==b['body_id'] and a['public_id']==b['public_id'] and b['life']=='Conscious' and a['health']==b['health']==100 and a['blood_ml']==b['blood_ml']==5000
assert b['money']==a['money']-76800-380==22827 and b['weight_grams']==a['weight_grams']+4200+5*24-11-24==16695
skills=copy.deepcopy(a['skills']);skills['Trading']+=10;assert b['skills']==skills and b['general_xp']==a['general_xp']+10
allold=[x['uid'] for row in base for x in row['snapshot']['items']];allnow=[x['uid'] for row in now for x in row['snapshot']['items']];assert set(allold).issubset(set(allnow)) and len(allnow)==len(set(allnow)) and set(allnow)-set(allold)==expectedNew
receipts=C['receipts'];assert receipts['k1Cancelled']==[] and all(len(rows)==1 and rows[0]['actor']==ops['account'] for key,rows in receipts.items() if key!='k1Cancelled')
def action_result(key,action,message):
 data=bytes.fromhex(receipts[key][0]['result']);assert struct.unpack_from('<i',data)[0]==action
 pos=16;length=0;shift=0
 while True:
  x=data[pos];pos+=1;length|=(x&127)<<shift;shift+=7
  if x<128:break
 assert data[pos:pos+length].decode()==message and pos+length==len(data)
for key in ['k1Fault','m700Fault']:action_result(key,4,'Задержка оружия')
for key in ['k1Clear','m700Clear']:action_result(key,13,'Задержка устранена')
for key in ['k1Shot','m700Shot']:action_result(key,4,'Выстрел')
cases={'fault':N/'native-a8f4d3c16dc64ade8c24c3585944778f','k1':N/'native-a4c4cf0a32d141fab6e9e4d062026ba9','m700partial':N/'native-53f1f8b7e3c145b6ba972f559f45a7df','m700continuation':N/'native-88ddd89822624e519410f6b0cbe018e9'}
for key,count in [('fault',7),('k1',15),('m700continuation',9)]:
 s=read(cases[key]/'summary.json');assert s['route_complete'] and len(s['steps'])==count and all(x['passed'] for x in s['steps']) and s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
partial=read(cases['m700partial']/'summary.json');assert not partial['route_complete'] and partial['failure']=='EXPECT_MISMATCH' and all(x['passed'] for x in partial['steps'][:22])
obs=lambda name,n:read(cases[name]/f'observed-{n:04}.json')
assert obs('k1',3)['weapon_bolt']==3 and obs('k1',5)['response']['terminal_ack_observed'] is False and obs('k1',8)['last_weapon_result']==2 and obs('k1',9)['response']['new_timer_observed'] and obs('k1',13)['response']['shots_delta']==1
assert obs('m700partial',20)['response']['shots_delta']==0 and obs('m700partial',22)['response']['shots_delta']==0 and obs('m700partial',22)['weapon_bolt']==2 and obs('m700partial',22)['weapon_chamber']==1
assert obs('m700continuation',7)['response']['shots_delta']==1 and obs('m700continuation',8)['shots']==2
frames=[]
for name,n in [('fault',7),('k1',15),('m700partial',21),('m700continuation',9)]:
 cap=obs(name,n)['capture'];assert cap['actual_screen_readback'] and H(cases[name]/cap['file'])==cap['sha256'];frames.append({'path':str(cases[name]/cap['file']),'sha256':cap['sha256'],'visuallyReviewed':True})
admin=next(x['typed_state'] for x in C['world']['documents'] if x['name']=='administration');life=C['targetLife'];assert admin['Revision']==6 and life['ban']['tombstone'] and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
summary={'all49OtherSnapshotsAndStateExact':True,'allOldLivingUIDsRetainedAndUnique':True,'exactly6LegitimateNewUIDsFromNpcPurchaseAndK1Ejection':True,'bodyHealthBloodUnchanged':True,'exactTwoQuotesMoney100007To22827NoRefund':True,'exactTwoNormalRoundsConsumedAndWearOnlyOnceEach':True,'xpAndTradingPlus10FromTwoPurchasesNoExtraFiringOrJamReward':True,'k1JamPersistsThroughTrueWorldRestart':True,'movementCancelsClearAndHasNoDurableMutationReceipt':True,'k1ClearClosedFedM700ClearOpenEmpty':True,'faultAndClearReplayNoNewTimerOrSecondMutation':True,'oneOwnedReceiptPerSuccessfulOperation':True,'fourActualFramesVisuallyReviewed':True,'allReadonlyTableDigestsExact':True,'admin6BanTombstone2DeadTarget85557Unchanged':True,'controlledFaultNotNaturalFrequencyProof':True,'hardwareJKeyOrFullAnimationContextsVerified':False,'S5OrFinalT5Complete':False,'resetReseedRefund':False}
proof={'status':'BOUNDED_NATIVE90_K1_M700_FAULT_CLEAR_REPLAY_NORMAL_FIRE_AND_CONSERVATION50_PASS','current':now,'summary':summary,'baselineSha256':H(basefile),'finalCaptureSha256':H(D/'FINAL-CAPTURE.json'),'nativeSummaryPins':{k:H(p/'summary.json') for k,p in cases.items()},'frames':frames,'operationIds':ids,'tableDigests':C['tableDigests']};out=E/'s5-native90-weapons-conservation50.json';rec.write(out,proof);rec.write(D/'RESULT.json',{'status':proof['status'],'proofSha256':H(out),'proofPath':str(out),'summary':summary,'frames':frames});print(json.dumps({'status':proof['status'],'proofSha256':H(out),'summary':summary}))
