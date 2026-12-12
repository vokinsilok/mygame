"""Two existing owners, visible knife and miss; no new damage, resources or item metadata."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native99-knife-r1';E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
case=read(D/'RESULT.json');capture=read(D/'AFTER-CAPTURE.json');review=read(D/'IMAGE-REVIEW.json')
baseline=E/'s5-gui98-login-launch-continue-stop-conservation50.json';base=read(baseline)['current'];now=capture['current'];out=E/'s5-native99-knife-carry-miss-restore-conservation50-motion-frame-open.json';assert not out.exists()
assert case['finished'] and case['childExitCodes']==[0,0] and not case['newShotsRequested'] and not case['ordinaryNutritionUseRequested']
assert capture['allReadOnlyTableDigestsExact'] and capture['baselineSha256']==H(baseline) and capture['nativeResultSha256']==H(D/'RESULT.json')
assert all(base[n]['state_sha256']==now[n]['state_sha256']and base[n]['snapshot']==now[n]['snapshot']for n in range(50)if n not in(1,4))
for n in(1,4):
    a,b=base[n]['snapshot'],now[n]['snapshot']
    for key in ['character_id','body_id','public_id','money','life','health','general_xp','skills','carry_limit_grams','sleeping','ammunition','items','weight_grams','water_ml']:
        assert a[key]==b[key],(n,key)
    assert 0<b['hunger']<=a['hunger']and 0<b['thirst']<=a['thirst']and a['fatigue']<=b['fatigue']<100
assert now[1]['snapshot']['blood_ml']==5000 and now[1]['snapshot']['money']==22827 and now[1]['snapshot']['ammunition']==57
assert 4700<now[4]['snapshot']['blood_ml']<=base[4]['snapshot']['blood_ml']and now[4]['snapshot']['money']==100000
oldids=[i['uid']for x in base for i in x['snapshot']['items']];ids=[i['uid']for x in now for i in x['snapshot']['items']]
assert sorted(ids)==sorted(oldids)and len(ids)==len(set(ids))and all(x['format']==8 for x in now)
for name,value in capture['operations'].items():
    assert name in case['uiReceiptSteps']and len(value['rows'])==1 and value['rows'][0]['receipt']and value['rows'][0]['owner']==base[1]['snapshot']['character_id']
assert len(capture['operations'])==4 and capture['missSourceOperationRows']==0
observations={};frames=[]
for label in ['a','b']:
    N=Path(case[label]['directory']);assert N.parent==E.parent/'private'and not N.is_symlink()
    summary=read(N/'summary.json');assert H(N/'summary.json')==case[label]['summarySha256']and summary['route_complete']and all(s['passed']for s in summary['steps'])
    assert summary['client']['lease_cleanup_confirmed']and summary['client']['native_exit_code']==0
    observations[label]={}
    for step in summary['steps']:
        q=N/step['evidence'];assert H(q)==step['observed_sha256'];x=read(q);observations[label][step['id']]=x;assert x['shots']==0
        if step['kind']=='capture':
            c=x['capture'];q=N/c['file'];assert c['actual_screen_readback']and H(q)==c['sha256'];frames.append({'label':label,'step':step['id'],'path':str(q),'sha256':c['sha256']})
assert len(frames)==8 and review['frames']==frames and review['ownerAndRemoteKnifeVisible']and review['ownerKnifeAttackMotionVisible'] is False
for step in ['knifeReady','knifeOwnerView','airKnife','knifeStrikeView','knifeLateView']:
    x=observations['a'][step];assert x['knife_projection']['visible']and x['knife_projection']['public_held']
assert observations['a']['airKnife']['melee_motion']['style']==2 and observations['a']['airKnife']['response']['result']==2
for step in ['knifeSeen','knifeView']:
    x=observations['b'][step];assert x['owner_aim_projection']['camera_forward']['x']<-.98
    p=next(p for p in x['clothing_projection']['remote_players']if p['public_id']==base[1]['snapshot']['public_id'])
    assert p['equipment_flags']==1052 and p['knife']=={'public_held':True,'visible':True}and not p['held_weapon']['visible']and p['physical_body_projection']and p['life']==0
for step in ['restoredSeen','restoredView','detachedSeen','detachedView']:
    p=next(p for p in observations['b'][step]['clothing_projection']['remote_players']if p['public_id']==base[1]['snapshot']['public_id'])
    assert p['equipment_flags']==284 and not p['knife']['visible']and p['held_weapon']['shown_template']==1 and p['held_weapon']['visible']
    if step.startswith('detached'):assert not p['avatar_ready']
admin=next(x['typed_state']for x in capture['world']['documents']if x['name']=='administration');life=capture['target2Life']
assert admin['Revision']==6 and life['ban']['tombstone']and life['ban']['version']==2 and life['snapshot']['life']=='Dead'and life['snapshot']['money']==85557
proof={'status':'NATIVE99_KNIFE_CARRY_MISS_RESTORE_CONSERVATION50_PASS_OWNER_ATTACK_PHASE_FRAME_OPEN','current':now,
    'baselineSha256':H(baseline),'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(D/'RESULT.json'),'frames':frames,
    'imageReviewSha256':H(D/'IMAGE-REVIEW.json'),'operations':capture['operations'],
    'summary':{'twoNativeClientsOnly':True,'existingKnifeVisibleOwnerAndRemote':True,'ownerAttackPhaseFrameCaptured':False,'missHasNoNewDamageWearXpAmmoOrMoney':True,
        'allItemsRestoredIncludingKnifeSheathAndK1Hands':True,'other48SnapshotAndStateExact':True,'allOldUIDsRetainedGloballyUnique':True,
        'fourUIItemActionsOneDurableReceiptEach':True,'admin6Ban2DeadActor2Money85557Exact':True,'readOnlyTableDigestsExact':True,
        'newShotsPurchasesNutritionUseResetRefund':False,'nativeRemoteStrikePhaseOrFullMotionMatrix':False,'fullS5Acceptance':False}}
out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary']}))
