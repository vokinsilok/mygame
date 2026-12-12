"""Combine the conserved two-client carry route with a narrowly timed owner attack continuation."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native99-knife-motion-r2';E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
baseline=E/'s5-native99-knife-carry-miss-restore-conservation50-motion-frame-open.json'
assert H(baseline)=='388b6a5c680ac594b8e1933ad226369b5e553f902a29e7fbc9d0d7fdd068cebe'
prior=read(baseline);case=read(D/'RESULT.json');capture=read(D/'AFTER-CAPTURE.json');review=read(D/'IMAGE-REVIEW.json');base=prior['current'];now=capture['current']
assert prior['summary']['ownerAttackPhaseFrameCaptured']is False and prior['summary']['fourUIItemActionsOneDurableReceiptEach']
assert case['finished']and case['processExitCode']==0 and case['steps']==25 and not case['newShotsPurchasesOrNutritionUse']
assert capture['baselineSha256']==H(baseline)and capture['nativeResultSha256']==H(D/'RESULT.json')and capture['allReadOnlyTableDigestsExact']and capture['priorFourItemReceiptsRereadExact']
assert all(base[n]['state_sha256']==now[n]['state_sha256']and base[n]['snapshot']==now[n]['snapshot']for n in range(50)if n!=1)
a,b=base[1]['snapshot'],now[1]['snapshot'];natural={'position','hunger','thirst','fatigue'}
assert set(a)==set(b)and all(a[k]==b[k]for k in a if k not in natural)
assert 0<b['hunger']<=a['hunger']and 0<b['thirst']<=a['thirst']and a['fatigue']<=b['fatigue']<100
assert all(abs(a['position'][axis]-b['position'][axis])<.1 for axis in ['x','y','z'])
assert b['money']==22827 and b['health']==100 and b['blood_ml']==5000 and b['ammunition']==57
assert len(capture['operations'])==4 and set(capture['operations'])==set(case['uiReceiptSteps'])
for entry in capture['operations'].values():assert len(entry['rows'])==1 and entry['rows'][0]['receipt']and entry['rows'][0]['owner']==b['character_id']
assert set(capture['missOperations'])==set(case['missOperations'])and len(capture['missOperations'])==2 and all(n==0 for n in capture['missOperations'].values())
oldids=[i['uid']for x in base for i in x['snapshot']['items']];ids=[i['uid']for x in now for i in x['snapshot']['items']]
assert sorted(ids)==sorted(oldids)and len(ids)==len(set(ids))
N=Path(case['directory']);assert N.parent==E.parent/'private'and not N.is_symlink();summary=read(N/'summary.json')
assert H(N/'summary.json')==case['summarySha256']and summary['route_complete']and all(s['passed']for s in summary['steps'])
assert summary['client']['lease_cleanup_confirmed']and summary['client']['native_exit_code']==0
frames=[];observations={}
for step in summary['steps']:
    q=N/step['evidence'];assert H(q)==step['observed_sha256'];x=read(q);observations[step['id']]=x;assert x['shots']==0
    if step['kind']=='capture':
        c=x['capture'];q=N/c['file'];assert c['actual_screen_readback']and H(q)==c['sha256'];frames.append({'step':step['id'],'path':str(q),'sha256':c['sha256']})
assert len(frames)==5 and review['frames']==frames and review['allFiveFramesViewed']and review['ownerKnifeAttackMotionVisible']and review['attackFrame']=='secondEarlyView'
assert review['exactPeakTimingOrRemoteAttackPhaseProven']is False
for name in ['carryView','firstEarlyView','secondEarlyView','recoveredView']:
    assert observations[name]['knife_projection']['visible']and observations[name]['knife_projection']['public_held']
assert observations['secondEarlyView']['melee_motion']['style']==2 and observations['secondEarlyView']['melee_motion']['sequence']>=2
assert observations['final']['melee_motion']['style']==0 and not observations['final']['knife_projection']['visible']
life=capture['target2Life'];admin=next(x['typed_state']for x in capture['world']['documents']if x['name']=='administration')
assert admin['Revision']==6 and life['ban']['tombstone']and life['ban']['version']==2 and life['snapshot']['life']=='Dead'and life['snapshot']['money']==85557
operations={'r1:'+k:v for k,v in prior['operations'].items()};operations.update({'r2:'+k:v for k,v in capture['operations'].items()});assert len(operations)==8
proof={'status':'BOUNDED_NATIVE99_OWNER_AND_REMOTE_KNIFE_CARRY_OWNER_ATTACK_MISS_RESTORE_AND_CONSERVATION50_PASS','current':now,
    'priorCarryProofSha256':H(baseline),'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(D/'RESULT.json'),
    'imageReviewSha256':H(D/'IMAGE-REVIEW.json'),'priorEightFrames':prior['frames'],'ownerContinuationFiveFrames':frames,'operations':operations,
    'summary':{'twoClient28And22StepsAndOneOwner25StepContinuation':True,'existingKnifeVisibleOwnerAndRemote':True,
        'ownerAttackPhaseVisibleInActualNativeFrame':True,'initialMissedAttackPhaseFailureRetained':True,
        'allMoneyBodyHealthBloodAmmoExperienceItemsAndWeaponMetadataExactInContinuation':True,'other49SnapshotAndStateExactInContinuation':True,
        'prior48SnapshotAndStateExact':True,'allOldUIDsRetainedGloballyUnique':True,'threeMissesNoNewDamageWearXpAmmoOrMoney':True,
        'eightUIItemActionsOneDurableReceiptEachAcrossBothRoutes':True,'priorFourReceiptsExactAfterWorldRestart':True,
        'knifeSheathAndK1HandsRestored':True,'admin6Ban2DeadActor2Money85557Exact':True,'readOnlyTableDigestsExact':True,
        'exactPeakTimingNativeRemoteAttackOrFullMotionMatrix':False,'newShotsPurchasesNutritionUseResetRefund':False,'fullS5Acceptance':False}}
out=E/'s5-native99-knife-carry-owner-attack-miss-restore-conservation50.json';assert not out.exists();out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary']}))
