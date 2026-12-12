"""Read immutable captures96 after an explicit image review; no game writes."""
from pathlib import Path
import hashlib,json,math,struct,uuid
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native96-visibility-r1';E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
case=read(D/'RESULT.json');capture=read(D/'AFTER-CAPTURE.json');review=read(D/'IMAGE-REVIEW.json');baseline=E/'s5-native94-moving-hit-replay-conservation50.json';base=read(baseline)['current'];now=capture['current'];out=E/'s5-native96-ground-shot-replay-conservation50-visibility-open.json';assert not out.exists()
assert case['finished'] and case['childExitCodes']==[0,0] and capture['allReadOnlyTableDigestsExact'] and capture['baselineSha256']==H(baseline)
assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n not in (1,4))
oldids=[i['uid'] for row in base for i in row['snapshot']['items']];ids=[i['uid'] for row in now for i in row['snapshot']['items']];assert sorted(oldids)==sorted(ids) and len(ids)==len(set(ids)) and all(x['format']==8 for x in now)
for n in (1,4):
 a,b=base[n]['snapshot'],now[n]['snapshot']
 for k in ['character_id','body_id','public_id','money','life','health','water_ml','general_xp','skills','carry_limit_grams','sleeping']:assert a[k]==b[k],(n,k)
 assert b['life']=='Conscious'
a,b=base[1]['snapshot'],now[1]['snapshot'];assert a['blood_ml']==b['blood_ml']==5000 and b['money']==22827 and b['ammunition']==a['ammunition']-1==57 and b['weight_grams']==a['weight_grams']-11
old={i['uid']:i for i in a['items']};current={i['uid']:i for i in b['items']};changes={uid:{k:(prev[k],current[uid][k]) for k in prev if prev[k]!=current[uid][k]} for uid,prev in old.items() if prev!=current[uid]}
assert set(changes)=={'2ee50bd0-ab81-3df9-fc1c-d6f274bc3b04','6a26be1e-85dc-c565-fbde-01609e3e7880','704b0216-04c5-40f0-8445-3297c5cd75a8'}
f32=lambda x:struct.unpack('<f',struct.pack('<f',x))[0]
for uid,cost in [('2ee50bd0-ab81-3df9-fc1c-d6f274bc3b04',.02),('704b0216-04c5-40f0-8445-3297c5cd75a8',.05)]:
 assert set(changes[uid])=={'h'} and math.isclose(current[uid]['h'],f32(f32(old[uid]['h'])-f32(cost)),abs_tol=1e-5)
assert changes['6a26be1e-85dc-c565-fbde-01609e3e7880']=={'quantity':(26,25)}
a,b=base[4]['snapshot'],now[4]['snapshot'];assert a['items']==b['items'] and a['ammunition']==b['ammunition'] and a['weight_grams']==b['weight_grams'] and b['money']==100000 and 4900<b['blood_ml']<=a['blood_ml']
observations={};summaries={};frames=[];samples=[]
for label,count in [('a',30),('b',17)]:
 N=Path(case[label]['directory']);assert N.parent==E.parent/'private' and not N.is_symlink();s=read(N/'summary.json');assert H(N/'summary.json')==case[label]['summarySha256'] and s['route_complete'] and len(s['steps'])==count and all(x['passed'] for x in s['steps'])
 assert s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
 observations[label]={}
 for step in s['steps']:
  q=N/step['evidence'];assert H(q)==step['observed_sha256'];x=read(q);observations[label][step['id']]=x
  if step['kind']=='capture':
   c=x['capture'];q=N/c['file'];assert c['actual_screen_readback'] and H(q)==c['sha256'];frames.append({'label':label,'step':step['id'],'path':str(q),'sha256':c['sha256']})
  if step['id'].startswith('bodySample') or label=='b' and step['id'] in ['afterTurns','view','final']:
   peer=next(p for p in x['clothing_projection']['remote_players'] if p['public_id']==base[4 if label=='a' else 1]['snapshot']['public_id']);renders={r['name']:r for r in peer['renderers']}
   assert peer['visual_created'] and peer['equipment_flags']==28 and not peer['error'] and len(renders)==6
   bodyVisible=all(renders[name]['enabled'] and renders[name]['active_in_hierarchy'] for name in ['MeshyBoots','MeshyJacket','MeshyTrousers'])
   for name in ['BaseBoots','BasePants','BaseTorso']:assert not renders[name]['enabled']
   if peer['presentation_mode']=='Unsupported':assert peer['holding_unsupported_pose']
   samples.append({'label':label,'step':step['id'],'mode':peer['presentation_mode'],'holdingUnsupportedPose':peer['holding_unsupported_pose'],'allThreeEquippedBodyMeshesVisible':bodyVisible})
 summaries[label]=H(N/'summary.json')
assert len(samples)==11 and review['status']=='THREE_ACTUAL_NATIVE_METAL_FRAMES_REVIEWED' and review['frames']==frames
assert sum(x['allThreeEquippedBodyMeshesVisible'] for x in samples)==8 and all(x['label']=='b' and x['mode']=='Hidden' for x in samples if not x['allThreeEquippedBodyMeshesVisible']) and review['visibilityOverallPassed'] is False
A=observations['a'];B=observations['b'];fire=A['groundShot']['response'];replay=A['sameFireReplay']['response']
for x,delta in [(fire,1),(replay,0)]:assert x['operation']==case['shotOperation'] and x['result']==1 and x['fresh_owner_nv'] and x['shots_delta']==delta
assert fire['sent_aim']==replay['sent_aim'] and A['healthyClearRejected']['response']['result']==2
for k in ['inventory','money','shots']:assert A['afterShot'][k]==A['afterReplay'][k]
assert B['ready']['medical']['body_health']==B['final']['medical']['body_health'] and B['ready']['inventory']==B['final']['inventory'] and B['final']['shots']==0
shot=case['shotOperation'];rows=capture['operations']['fire']['rows'];assert len(rows)==1 and rows[0]['receipt'] and rows[0]['owner']==base[1]['snapshot']['character_id'] and not capture['operations']['rejectedHealthyClear']['rows'] and capture['derivedCharacterImpactReceipts']==0
bw=lambda text:bytes([len(text.encode())])+text.encode();aim=fire['sent_aim'];expected=struct.pack('<ifff',4,aim['x'],aim['y'],aim['z'])+bw('Выстрел');assert bytes.fromhex(rows[0]['result'])==expected
manifest=R/'work/s3-t3-integration/candidate-96-s5-world/FROZEN_BUILD_HASHES.json';runtime=[]
for p in E.glob('s4-runtime-*.json'):
 x=read(p)
 if x.get('frozen_manifest_sha256')==H(manifest):
  log=Path(x['world_log']);trace=[]
  for line in log.read_text(errors='replace').splitlines():
   if line.startswith('S5_BALLISTIC_TRACE '):
    row=json.loads(line.split(' ',1)[1])
    if row['operation']==shot:trace.append(row)
  if trace:runtime.append((p,log,trace))
assert len(runtime)==1;p,log,trace=runtime[0];assert sum(r['kind']=='launch' for r in trace)==1 and all(not r.get('target') for r in trace if r['kind']=='query')
admin=next(x['typed_state'] for x in capture['world']['documents'] if x['name']=='administration');life=capture['target2Life'];assert admin['Revision']==6 and life['ban']['tombstone'] and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
proof={'status':'NATIVE96_SHOT_REPLAY_CONSERVATION50_PASS_DETACHED_BODY_VISIBILITY_FAILED','current':now,'baselineSha256':H(baseline),'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(D/'RESULT.json'),'nativeSummaries':summaries,'frames':frames,'imageReviewSha256':H(D/'IMAGE-REVIEW.json'),'bodySamples':samples,'nativeUnsupportedSamplesObserved':sum(x['mode']=='Unsupported' for x in samples),'trace':trace,'serverLogSha256':H(log),'runtimeEvidenceSha256':H(p),'fireOperation':shot,'fireReceiptSha256':hashlib.sha256(expected).hexdigest(),'summary':{'twoNativeClients30And17Steps':True,'elevenBodyReadbacksAllThreeEquippedMeshesVisible':False,'detachedBodyVisibilityFailed':True,'oneOrdinaryGroundShotAndExactReplayNoSecondLaunchAmmoWear':True,'other48SnapshotAndStateExact':True,'allOldUIDsRetainedGloballyUnique':True,'bodiesMoneyXpAndSkillsPreserved':True,'oneRound11gAndGunMagazineWearOnce':True,'noNewCharacterImpactReceipt':True,'previousTargetInjuryOnlyOrdinaryBleedingNoNewHealthDamage':True,'admin6BanTombstone2DeadActor2Money85557Exact':True,'readonlyTableDigestsExact':True,'measured1000CombatCapacity':False,'fullAnimationCoverage':False,'massLoadOrFinalT5':False,'resetReseedRefund':False,'fullS5Acceptance':False},'tableDigests':capture['tableDigests']}
out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'nativeUnsupportedSamplesObserved':proof['nativeUnsupportedSamplesObserved'],'summary':proof['summary']}))
