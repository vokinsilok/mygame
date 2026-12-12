"""Immutable no-shot audit: real A exit, B sees its alive physical body with input Ready=false."""
from pathlib import Path
import argparse,hashlib,json
p=argparse.ArgumentParser();p.add_argument('--attempt',choices=['r1','r2'],default='r2');args=p.parse_args()
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion'/('native97-visibility-'+args.attempt);E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
case=read(D/'RESULT.json');capture=read(D/'AFTER-CAPTURE.json');review=read(D/'IMAGE-REVIEW.json');baseline=E/'s5-native96-ground-shot-replay-conservation50-visibility-open.json';base=read(baseline)['current'];now=capture['current'];out=E/'s5-native97-connected-detached-physical-body-conservation50.json';assert not out.exists()
assert case['finished'] and case['newShotsRequested'] is False and case['childExitCodes']==[0,0] and capture['allReadOnlyTableDigestsExact'] and capture['baselineSha256']==H(baseline)
assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n not in (1,4))
oldids=[i['uid'] for row in base for i in row['snapshot']['items']];ids=[i['uid'] for row in now for i in row['snapshot']['items']];assert sorted(oldids)==sorted(ids) and len(ids)==len(set(ids)) and all(x['format']==8 for x in now)
for n in (1,4):
 a,b=base[n]['snapshot'],now[n]['snapshot']
 for key in ['character_id','body_id','public_id','money','life','health','water_ml','general_xp','skills','carry_limit_grams','sleeping','ammunition','weight_grams','items']:assert a[key]==b[key],(n,key)
 assert b['life']=='Conscious'
assert now[1]['snapshot']['blood_ml']==5000 and now[1]['snapshot']['ammunition']==57 and now[1]['snapshot']['money']==22827 and now[4]['snapshot']['money']==100000 and 4800<now[4]['snapshot']['blood_ml']<=base[4]['snapshot']['blood_ml']
observations={};summaries={};frames=[];samples=[]
for label,count in [('a',25),('b',18)]:
 N=Path(case[label]['directory']);assert N.parent==E.parent/'private' and not N.is_symlink();s=read(N/'summary.json');assert H(N/'summary.json')==case[label]['summarySha256'] and s['route_complete'] and len(s['steps'])==count and all(x['passed'] for x in s['steps'])
 assert s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
 route=read(D/(label+'.json'));assert all(x['kind'] in {'arrival','menu','move','snapshot','wait','capture'} for x in route['steps'])
 observations[label]={}
 for step in s['steps']:
  q=N/step['evidence'];assert H(q)==step['observed_sha256'];x=read(q);observations[label][step['id']]=x
  assert x['shots']==0
  if step['kind']=='capture':
   c=x['capture'];q=N/c['file'];assert c['actual_screen_readback'] and H(q)==c['sha256'];frames.append({'label':label,'step':step['id'],'path':str(q),'sha256':c['sha256']})
  if step['id'].startswith('bodySample') or label=='b' and step['id'] in ['afterTurns','view','final']:
   peer=next(p for p in x['clothing_projection']['remote_players'] if p['public_id']==base[4 if label=='a' else 1]['snapshot']['public_id']);renders={r['name']:r for r in peer['renderers']}
   assert peer['visual_created'] and peer['physical_body_projection'] and peer['life']==0 and peer['equipment_flags']==28 and not peer['error'] and len(renders)==6
   for name in ['MeshyBoots','MeshyJacket','MeshyTrousers']:assert renders[name]['enabled'] and renders[name]['active_in_hierarchy'],(label,step['id'],name)
   for name in ['BaseBoots','BasePants','BaseTorso']:assert not renders[name]['enabled']
   assert peer['presentation_mode']!='Hidden'
   if peer['presentation_mode']=='Unsupported':assert peer['holding_unsupported_pose']
   samples.append({'label':label,'step':step['id'],'mode':peer['presentation_mode'],'avatarReady':peer['avatar_ready'],'physicalBodyProjection':peer['physical_body_projection'],'allThreeEquippedBodyMeshesVisible':True})
 summaries[label]=H(N/'summary.json')
assert len(samples)==11 and review['status']=='THREE_ACTUAL_NATIVE97_CONNECTED_AND_DETACHED_BODY_FRAMES_REVIEWED' and review['frames']==frames and review['detachedBodyVisible']
exitProof=read(D/'A-PROCESS-EXIT.json');assert H(D/'A-PROCESS-EXIT.json')==case['aExitProofSha256'] and exitProof['processExitCode']==0 and exitProof['leaseCleanupConfirmed'] and exitProof['nativeExitCode']==0
B=observations['b'];peer=next(p for p in B['view']['clothing_projection']['remote_players'] if p['public_id']==base[1]['snapshot']['public_id']);assert peer['avatar_ready'] is False and peer['physical_body_projection'] and peer['life']==0
secondsAfterExit=B['view']['capture']['captured_unix_seconds']-exitProof['observedUnixSeconds'];assert 0<secondsAfterExit<120
assert B['ready']['medical']['body_health']==B['final']['medical']['body_health'] and B['ready']['inventory']==B['final']['inventory']
admin=next(x['typed_state'] for x in capture['world']['documents'] if x['name']=='administration');life=capture['target2Life'];assert admin['Revision']==6 and life['ban']['tombstone'] and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
proof={'status':'BOUNDED_NATIVE97_CONNECTED_AND_DETACHED_PHYSICAL_BODY_WITHOUT_INPUT_READY_AND_CONSERVATION50_PASS','current':now,'baselineSha256':H(baseline),'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(D/'RESULT.json'),'nativeSummaries':summaries,'frames':frames,'imageReviewSha256':H(D/'IMAGE-REVIEW.json'),'bodySamples':samples,'actualAExitProofSha256':H(D/'A-PROCESS-EXIT.json'),'detachedCaptureSecondsAfterExit':secondsAfterExit,'summary':{'twoNativeClients25And18Steps':True,'allElevenBodyReadbacksThreeEquippedMeshesVisible':True,'actualDetachedAliveBodyVisibleWithReadyFalse':True,'ownerInputAuthorityNotGrantedByProjection':True,'noShotsWeaponActionsPurchasesOrItemMutationsRequested':True,'other48SnapshotAndStateExact':True,'allOldUIDsRetainedGloballyUnique':True,'bodiesHealthMoneyXpSkillsAmmoMassAndAllItemMetadataExactBothOwners':True,'previousTargetInjuryOnlyOrdinaryBleeding':True,'admin6BanTombstone2DeadActor2Money85557Exact':True,'readonlyTableDigestsExact':True,'fullAnimationCoverage':False,'massLoadOrFinalT5':False,'resetReseedRefund':False,'fullS5Acceptance':False},'tableDigests':capture['tableDigests']}
out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'detachedCaptureSecondsAfterExit':secondsAfterExit,'summary':proof['summary']}))
