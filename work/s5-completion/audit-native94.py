"""Semantic audit of immutable native94 captures; never writes game data."""
from pathlib import Path
import argparse,hashlib,json,math,struct,uuid

R=Path('/Users/vokinsilok/DevGame')
parser=argparse.ArgumentParser();parser.add_argument('--attempt',default='r3');args=parser.parse_args()
assert args.attempt=='r3'
D=R/'work/s5-completion'/('native94-rewind-'+args.attempt)
E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
read=lambda p:json.loads(p.read_text())
case=read(D/'RESULT.json');capture=read(D/'AFTER-CAPTURE.json');review=read(D/'IMAGE-REVIEW.json')
baseline=E/'s5-native93-workshop-and-conservation50.json';base=read(baseline)['current'];now=capture['current']
assert case['finished'] and case['childExitCodes']==[0,0] and capture['baselineSha256']==H(baseline) and capture['allReadOnlyTableDigestsExact']
assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n not in (1,4))
oldids=[i['uid'] for row in base for i in row['snapshot']['items']];ids=[i['uid'] for row in now for i in row['snapshot']['items']]
assert sorted(oldids)==sorted(ids) and len(ids)==len(set(ids)) and all(x['format']==8 for x in now)
for n in (1,4):
 a,b=base[n]['snapshot'],now[n]['snapshot']
 for key in ['character_id','body_id','public_id','money','life','water_ml','carry_limit_grams','sleeping']:assert a[key]==b[key],(n,key)
 assert b['life']=='Conscious'
a,b=base[1]['snapshot'],now[1]['snapshot']
assert b['money']==22827 and a['health']==b['health']==100 and a['blood_ml']==b['blood_ml']==5000
assert b['ammunition']==a['ammunition']-1==58 and b['weight_grams']==a['weight_grams']-11 and b['general_xp']==a['general_xp']+5
skills=dict(a['skills']);skills['Weapons']+=5;assert b['skills']==skills
old={i['uid']:i for i in a['items']};current={i['uid']:i for i in b['items']}
changes={uid:{k:(prev[k],current[uid][k]) for k in prev if prev[k]!=current[uid][k]} for uid,prev in old.items() if prev!=current[uid]}
expected={
 '2ee50bd0-ab81-3df9-fc1c-d6f274bc3b04':{'h':(99.98,99.96001)},
 '6a26be1e-85dc-c565-fbde-01609e3e7880':{'quantity':(27,26)},
 '704b0216-04c5-40f0-8445-3297c5cd75a8':{'slot':('Weapon','Hands'),'h':(99.95,99.899994)},
 'efc0e131-2f14-c725-be7c-ccd1627891b7':{'slot':('Hands','Weapon')}}
assert changes==expected,changes
a,b=base[4]['snapshot'],now[4]['snapshot']
for key in ['items','general_xp','skills','ammunition','weight_grams']:assert a[key]==b[key],key
assert b['money']==100000 and math.isclose(a['health']-b['health'],11,abs_tol=1e-4) and 4990<b['blood_ml']<5000

observations={};summaries={};frames=[]
for label,count in [('a',26),('b',10)]:
 N=Path(case[label]['directory']);assert N.parent==E.parent/'private' and not N.is_symlink()
 s=read(N/'summary.json');assert H(N/'summary.json')==case[label]['summarySha256'] and s['route_complete'] and len(s['steps'])==count and all(x['passed'] for x in s['steps'])
 assert s['client']['lease_cleanup_confirmed'] and s['client']['native_exit_code']==0
 observations[label]={}
 for step in s['steps']:
  p=N/step['evidence'];assert H(p)==step['observed_sha256'];x=read(p);observations[label][step['id']]=x
  if step['kind']=='capture':
   c=x['capture'];p=N/c['file'];assert c['actual_screen_readback'] and H(p)==c['sha256'];frames.append({'label':label,'path':str(p),'sha256':c['sha256']})
 summaries[label]=H(N/'summary.json')
assert review['status']=='TWO_ACTUAL_NATIVE_METAL_FRAMES_REVIEWED' and review['frames']==frames
A=observations['a'];B=observations['b'];fire=A['movingHit']['response'];replay=A['sameFireReplay']['response']
for response,delta in [(fire,1),(replay,0)]:
 assert response['operation']==case['shotOperation'] and response['result']==1 and response['fresh_owner_nv'] and response['shots_delta']==delta
assert fire['sent_aim']==replay['sent_aim'] and A['healthyWeaponClearRejected']['response']['result']==2
for label,first,last in [('a','afterShot','afterReplay'),('b','afterHit','afterReplay')]:
 x,y=observations[label][first],observations[label][last]
 assert x['inventory']==y['inventory'] and x['money']==y['money'] and x['medical']['body_health']==y['medical']['body_health'] and x['shots']==y['shots']
parts_before=B['ready']['medical']['body_health'];parts_after=B['afterHit']['medical']['body_health'];deltas=[x-y for x,y in zip(parts_before,parts_after)]
assert len(deltas)==7 and [n for n,d in enumerate(deltas) if abs(d)>.001]==[2] and math.isclose(deltas[2],55,abs_tol=.001)
moving=read(D/'MOVING-TARGET.json');assert H(D/'MOVING-TARGET.json')==case['movementSnapshotSha256'] and 117<moving['current_position']['x']<119.9
assert B['ready']['current_position']['x']>119.8 and B['advance']['current_position']['x']<110.2

shot=case['shotOperation'];fire_rows=capture['operations']['fire']['rows'];hit_rows=capture['operations']['impact']['rows']
assert len(fire_rows)==len(hit_rows)==1 and fire_rows[0]['receipt'] and hit_rows[0]['receipt']
assert fire_rows[0]['owner']==base[1]['snapshot']['character_id'] and hit_rows[0]['owner']==base[4]['snapshot']['character_id']
bw=lambda text:bytes([len(text.encode())])+text.encode()
sent=fire['sent_aim'];expected_fire=struct.pack('<ifff',4,sent['x'],sent['y'],sent['z'])+bw('Выстрел');assert bytes.fromhex(fire_rows[0]['result'])==expected_fire
raw=bytes.fromhex(hit_rows[0]['result']);prefix=bw('S2_COMBAT_V1')+b''.join(uuid.UUID(x).bytes_le for x in [shot,base[1]['snapshot']['character_id'],base[4]['snapshot']['character_id'],base[4]['snapshot']['body_id'],base[1]['snapshot']['body_id'],str(uuid.UUID(int=0))])
assert raw.startswith(prefix) and len(raw)==len(prefix)+14
part,damage,penetration,cos,mutant=struct.unpack('<Bfff?',raw[len(prefix):]);assert part==2 and not mutant and math.isclose(damage,55,abs_tol=.001) and math.isclose(penetration,30,abs_tol=.001) and 0<cos<=1
runtime=[]
for p in E.glob('s4-runtime-*.json'):
 x=read(p)
 if x.get('frozen_manifest_sha256')=='39c10e981ce9f096c9e9affdba54f388fbb6f372c7b9d418945b2c649ce8607e':
  log=Path(x['world_log']);rows=[]
  for line in log.read_text(errors='replace').splitlines():
   if line.startswith('S5_BALLISTIC_TRACE '):
    row=json.loads(line.split(' ',1)[1])
    if row['operation']==shot:rows.append(row)
  if rows:runtime.append((p,log,rows))
assert len(runtime)==1
runtime_path,log,trace=runtime[0];assert [x['kind'] for x in trace]==['launch','query']
launch,query=trace;assert query['target']==base[4]['snapshot']['character_id'] and query['body']==base[4]['snapshot']['body_id'] and query['historical_target'] and not query['historical_protected'] and not query['targetProtected'] and not query['shooterProtected']
assert 0<launch['rewind_seconds']==query['rewind_seconds']<=.15 and query['queryBodies']==2
admin=next(x['typed_state'] for x in capture['world']['documents'] if x['name']=='administration');life=capture['target2Life']
assert admin['Revision']==6 and life['ban']['tombstone'] and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
proof={'status':'BOUNDED_NATIVE94_MOVING_TARGET_HISTORICAL_HIT_EXACT_REPLAY_AND_CONSERVATION50_PASS',
 'current':now,'baselineSha256':H(baseline),'captureSha256':H(D/'AFTER-CAPTURE.json'),'nativeResultSha256':H(D/'RESULT.json'),
 'nativeSummaries':summaries,'frames':frames,'imageReviewSha256':H(D/'IMAGE-REVIEW.json'),'trace':trace,'serverLogSha256':H(log),'runtimeEvidenceSha256':H(runtime_path),
 'operations':{'fire':shot,'impact':capture['operations']['impact']['operation'],'fireReceiptSha256':hashlib.sha256(expected_fire).hexdigest(),'impactReceiptSha256':hashlib.sha256(raw).hexdigest(),'part':part,'damage':damage,'penetration':penetration,'cos':cos},
 'summary':{'twoNativeClients26And10Steps':True,'oneOrdinaryFireAndOneNonfatalHistoricalImpact':True,'exactReplayFreshOwnerAckNoSecondLaunchAmmoWearDamageXp':True,'other48SnapshotAndStateExact':True,'allOldUIDsRetainedGloballyUnique':True,'money22827And100000BodiesPreserved':True,'oneRound11gAndGunMagazineWearOnce':True,'shooterGeneralAndWeaponsXpPlus5Once':True,'targetItemTreeAmmoXpExact':True,'admin6BanTombstone2DeadActor2Money85557Exact':True,'readonlyTableDigestsExact':True,'nativeArtificialNetworkLatencyProof':False,'targetFrameRemoteBodyVisibilityRequiresInvestigation':True,'massLoadOrFinalT5':False,'resetReseedRefund':False,'fullS5Acceptance':False},'tableDigests':capture['tableDigests']}
out=E/'s5-native94-moving-hit-replay-conservation50.json';assert not out.exists();out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary'],'rewindSeconds':query['rewind_seconds']}))
