"""Bounded ADS and conservation result; explicitly retains incomplete reload and Zone catalogue."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/native101-restore-r5';S=R/'work/s3-t3-stand/stands/t4-world-migration-r1'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
basePath=R/'work/s5-completion/p9-100/CAPTURE-restored.json';base=read(basePath)['current'];capture=read(D/'AFTER-CAPTURE.json');now=capture['current'];assert capture['baselineSha256']==H(basePath)and capture['allReadOnlyTableDigestsExact']and not capture['DBWritten']
assert len(base)==len(now)==50
for n in range(50):
    assert base[n]['account_id']==now[n]['account_id'] and now[n]['format']==8
    if n!=1:assert base[n]['state_sha256']==now[n]['state_sha256']and base[n]['snapshot']==now[n]['snapshot'],n
a,b=base[1]['snapshot'],now[1]['snapshot'];mutable={'position','money','hunger','thirst','fatigue','items','weight_grams','general_xp','skills'}
for k in a:
    if k not in mutable:assert a[k]==b[k],k
assert b['money']==a['money']-24==10712 and b['general_xp']==a['general_xp']+5
assert all(b['skills'][k]==a['skills'][k]+(5 if k=='Trading'else 0)for k in a['skills'])
assert 0<b['hunger']<=a['hunger']and 0<b['thirst']<=a['thirst']and a['fatigue']<=b['fatigue']<100
assert b['weight_grams']==a['weight_grams']+12==17665 and b['health']==100 and b['blood_ml']==5000 and b['ammunition']==57
old={i['uid']:i for i in a['items']};items={i['uid']:i for i in b['items']};assert all(items.get(uid)==row for uid,row in old.items())
added=[row for uid,row in items.items()if uid not in old];assert len(added)==1
assert added[0]=={'uid':'5b44b2f8-9687-fc48-cf22-4de204df44ef','template':'Ammo9x19','quantity':1,'slot':'Storage','parent_uid':'00000000-0000-0000-0000-000000000000','water_ml':0,'h':100.0,'m':100.0,'bolt':0,'chamber':0,'charge_seconds':0.0,'contaminated':False,'origin':'npc'}
assert len({i['uid']for x in now for i in x['snapshot']['items']})==sum(len(x['snapshot']['items'])for x in now)
ops=capture['operations'];assert set(ops)=={'native101-p9-r2:buyRound','native101-p9-r2:takeP9','native101-restore-r5:restoreK1'}
for name,value in ops.items():assert len(value['rows'])==1 and value['rows'][0]['receipt']and value['rows'][0]['owner']==a['character_id'],name
frames=[]
for case,stepId in [('native101-p9-r2','ownerP9Ads101'),('native101-restore-r5','finalView101')]:
    C=R/'work/s5-completion'/case;result=read(C/'RESULT.json');N=Path(result['directory']);summary=read(N/'summary.json');assert H(N/'summary.json')==result['summarySha256'];row=next(s for s in summary['steps']if s['id']==stepId);assert row['passed'];p=N/row['evidence'];assert H(p)==row['observed_sha256'];x=read(p)
    if stepId=='ownerP9Ads101':assert x['p9_projection']['owner_ready']and x['p9_projection']['aiming']and x['owner_aim_projection']['camera_forward']['y']>.4
    else:assert x['weapon_template']==1 and x['shots']==0
    c=x['capture'];image=N/c['file'];assert c['actual_screen_readback']and H(image)==c['sha256'];frames.append({'case':case,'step':stepId,'path':str(image),'sha256':H(image)})
for case in capture['sources']:
    c=read(R/'work/s5-completion'/case/'COORDINATOR.json');assert c['worldControllerExitCode']==0 and c['temporaryControlsRestoredExact']
admin=next(x['typed_state']for x in capture['world']['documents']if x['name']=='administration');life=capture['target2Life'];assert admin['Revision']==6 and life['ban']['tombstone']and life['ban']['version']==2 and life['snapshot']['life']=='Dead'and life['snapshot']['money']==85557
economy=next(x['typed_state']for x in capture['world']['documents']if x['name']=='economy');assert len(economy['Catalog'])==34 and not any(80<=r['Template']<=84 for r in economy['Catalog'])
proof={'status':'BOUNDED_NATIVE101_ADS_AND_CONSERVATION50_PASS_RELOAD_AND_RESTORED_ZONE_CATALOG_OPEN','current':now,'baselineSha256':H(basePath),'captureSha256':H(D/'AFTER-CAPTURE.json'),'operations':ops,'frames':frames,'imageReview':{'reviewedCount':2,'actualOwnerIronSightADSVisible':True,'K1RestoredVisible':True,'nativeReloadHandAnimationVerified':False},'summary':{'other49StateAndSnapshotsExact':True,'allOldItemTreesUIDsDurabilityOriginsExact':True,'oneOrdinaryUnspentCartridgeBoughtFor24':True,'noNewShotsAmmoUseWearOrDamage':True,'threeCommittedOperationsOneReceiptEach':True,'oldAdmin6BanTombstone2DeadActor2Money85557Exact':True,'ordinaryGameControlsRestoredExact':True,'newBeltPurchaseOrGrant':False,'native101ReloadAnimation':False,'ZoneCatalog80To84Available':False,'fullS5Acceptance':False},'retainedFailures':['R1 Zone equipment quote rejected before purchase: restored economy lacks5Zone rows; active102 restoration fix pending delivery','R2 diagnostic capture/release guard missed lower key-up; ADS frame valid','R3 held key ended before scheduled ADS capture; negative frame retained','R4 T produced no accepted ACK/effect; stopped repeating manual tests; one bought round remains loose']}
out=S/'evidence/s5-native101-ads-conservation50-reload-zone-catalog-open.json';assert not out.exists();out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary']}))
