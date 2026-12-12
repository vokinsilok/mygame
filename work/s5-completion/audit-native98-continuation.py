"""Bounded two-client visual replication and exact typed conservation, allowing only declared nutrition use."""
from pathlib import Path
import argparse,hashlib,json
R=Path('/Users/vokinsilok/DevGame');p=argparse.ArgumentParser();p.add_argument('--attempt',choices=['r2'],default='r2');args=p.parse_args()
D=R/'work/s5-completion'/('native98-held-weapon-'+args.attempt);E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
case=read(D/'RESULT.json');capture=read(D/'AFTER-CAPTURE.json');review=read(D/'IMAGE-REVIEW.json');baseline=E/'s5-native97-connected-detached-physical-body-conservation50.json';base=read(baseline)['current'];now=capture['current'];out=E/'s5-native98-public-held-weapons-nutrition-conservation50.json';assert not out.exists()
assert case['finished'] and not case['newShotsRequested'] and not case['ordinaryNutritionUseRequested'] and case['childExitCodes']==[0,0]
assert capture['allReadOnlyTableDigestsExact'] and capture['baselineSha256']==H(baseline) and capture['nativeResultSha256']==H(D/'RESULT.json')
assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n not in (1,4))
food=next(i for i in base[4]['snapshot']['items']if i['template']=='Food');water=next(i for i in base[4]['snapshot']['items']if i['template']=='Water');assert food['quantity']==1 and water['water_ml']==500
oldids=[i['uid']for x in base for i in x['snapshot']['items']];ids=[i['uid']for x in now for i in x['snapshot']['items']]
assert sorted(ids)==sorted(i for i in oldids if i!=food['uid']) and len(ids)==len(set(ids)) and all(x['format']==8 for x in now)
for n in (1,4):
 a,b=base[n]['snapshot'],now[n]['snapshot']
 for key in ['character_id','body_id','public_id','money','life','health','general_xp','skills','carry_limit_grams','sleeping','ammunition']:assert a[key]==b[key],(n,key)
 assert b['life']=='Conscious'
assert now[1]['snapshot']['items']==base[1]['snapshot']['items'] and now[1]['snapshot']['weight_grams']==base[1]['snapshot']['weight_grams'] and now[1]['snapshot']['blood_ml']==5000
expected=[dict(i)for i in base[4]['snapshot']['items']if i['uid']!=food['uid']]
next(i for i in expected if i['uid']==water['uid'])['water_ml']=250
assert now[4]['snapshot']['items']==expected and now[4]['snapshot']['weight_grams']==base[4]['snapshot']['weight_grams']-650
assert 4800<now[4]['snapshot']['blood_ml']<=base[4]['snapshot']['blood_ml']
priorPath=E/'s5-native98-held-readbacks-nutrition-conservation50-frames-open.json';prior=read(priorPath)
assert prior['status']=='NATIVE98_READBACKS_NUTRITION_CONSERVATION50_PASS_OBSERVER_FRAME_TARGET_OUT_OF_VIEW'
assert prior['summary']['onlyDeclaredFoodUIDConsumedAnd250mlWaterUsed'] and prior['summary']['sevenDeclaredActionsOneDurableReceiptEach']
assert prior['current'][4]['snapshot']['hunger']-5<now[4]['snapshot']['hunger']<=prior['current'][4]['snapshot']['hunger']
assert prior['current'][4]['snapshot']['thirst']-7.5<now[4]['snapshot']['thirst']<=prior['current'][4]['snapshot']['thirst']
observations={};summaries={};frames=[];models=[]
for label,count in [('a',16),('b',21)]:
 N=Path(case[label]['directory']);assert N.parent==E.parent/'private' and not N.is_symlink();summary=read(N/'summary.json')
 assert H(N/'summary.json')==case[label]['summarySha256'] and len(summary['steps'])==count and all(s['passed']for s in summary['steps']) and summary['route_complete']
 assert summary['client']['lease_cleanup_confirmed'] and summary['client']['native_exit_code']==0
 route=read(D/(label+'.json'));assert all(s['kind']in{'arrival','menu','move','snapshot','wait','capture','item-action'}for s in route['steps'])
 assert all(s.get('action')in{'Hands','Use'}for s in route['steps']if s['kind']=='item-action')
 observations[label]={}
 for step in summary['steps']:
  q=N/step['evidence'];assert H(q)==step['observed_sha256'];x=read(q);observations[label][step['id']]=x;assert x['shots']==0
  if step['kind']=='capture':
   c=x['capture'];q=N/c['file'];assert c['actual_screen_readback'] and H(q)==c['sha256'];frames.append({'label':label,'step':step['id'],'path':str(q),'sha256':c['sha256']})
  if step['kind']=='item-action':assert x['response']['ack_observed'] and x['response']['result']==1
 summaries[label]=H(N/'summary.json')
for step,type in [('k1Seen',1),('k1View',1),('m700Seen',30),('m700View',30),('restoredSeen',1),('restoredView',1),('detachedSeen',1),('detachedView',1)]:
 x=observations['b'][step];assert x['owner_aim_projection']['camera_forward']['x']<-.98;peer=next(p for p in x['clothing_projection']['remote_players']if p['public_id']==base[1]['snapshot']['public_id']);weapon=peer['held_weapon'];renders={r['name']:r for r in peer['renderers']}
 assert peer['visual_created'] and peer['physical_body_projection'] and peer['life']==0 and not peer['error'] and peer['presentation_mode']!='Hidden'
 assert peer['equipment_flags']==28+(256 if type==1 else 512) and weapon=={'public_template':type,'shown_template':type,'visible':True}
 assert len(renders)==6 and all(renders[n]['enabled']and renders[n]['active_in_hierarchy']for n in ['MeshyBoots','MeshyJacket','MeshyTrousers']) and all(not renders[n]['enabled']for n in ['BaseBoots','BasePants','BaseTorso'])
 if step.startswith('detached'):assert peer['avatar_ready']is False
 models.append({'step':step,'publicTemplate':type,'visibleModel':True,'clothingVisible':True,'avatarReady':peer['avatar_ready']})
assert len(frames)==7 and review['status']=='SEVEN_ACTUAL_NATIVE98_HELD_WEAPON_AND_DETACHED_BODY_FRAMES_REVIEWED' and review['frames']==frames and review['remoteK1M700AndDetachedWeaponVisible']
exitproof=read(D/'A-PROCESS-EXIT.json');assert H(D/'A-PROCESS-EXIT.json')==case['aExitProofSha256'] and exitproof['processExitCode']==0 and exitproof['leaseCleanupConfirmed'] and exitproof['nativeExitCode']==0
elapsed=observations['b']['detachedView']['capture']['captured_unix_seconds']-exitproof['observedUnixSeconds'];assert 0<elapsed<120
assert len(case['operations'])==2 and len(capture['operations'])==9
for key,value in prior['operations'].items():assert capture['operations']['r1:'+key]==value
for requested in case['operations']:
 entry=capture['operations']['r2:'+str(requested['ownerOrdinal'])+':'+requested['step']];assert entry['requested']==requested
 assert len(entry['rows'])==1 and entry['rows'][0]['receipt'] and entry['rows'][0]['owner']==base[requested['ownerOrdinal']]['snapshot']['character_id']
admin=next(x['typed_state']for x in capture['world']['documents']if x['name']=='administration');life=capture['target2Life'];assert admin['Revision']==6 and life['ban']['tombstone']and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
proof={'status':'BOUNDED_NATIVE98_PUBLIC_K1_M700_SWITCH_DETACHED_WEAPON_AND_NUTRITION_CONSERVATION50_PASS','current':now,'baselineSha256':H(baseline),'priorNutritionProofSha256':H(priorPath),'initialObserverFrameFailureRetained':True,'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(D/'RESULT.json'),'nativeSummaries':summaries,'frames':frames,'imageReviewSha256':H(D/'IMAGE-REVIEW.json'),'modelReadbacks':models,'detachedCaptureSecondsAfterExit':elapsed,'operations':capture['operations'],'summary':{'twoNativeClients16And21ContinuationSteps':True,'priorNutritionRoute16And25StepsPreserved':True,'remoteK1M700K1SwitchAndAliveDetachedModelVisible':True,'allMoneyBodiesHealthXpSkillsAmmoWeaponMetadataExact':True,'other48SnapshotAndStateExact':True,'onlyDeclaredFoodUIDConsumedAnd250mlWaterUsed':True,'expectedNutritionMass650gramsConsumed':True,'allOtherUIDsRetainedGloballyUnique':True,'nutritionRecoveredWithoutFixtureRefillOrHeal':True,'nineDeclaredActionsAcrossBothAttemptsOneDurableReceiptEach':True,'admin6BanTombstone2DeadActor2Money85557Exact':True,'readonlyTableDigestsExact':True,'newShotsOrPurchases':False,'fullMotionAimAnimationCoverage':False,'windowsNativeOrFinalT5':False,'fullS5Acceptance':False},'tableDigests':capture['tableDigests']}
out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary']}))
