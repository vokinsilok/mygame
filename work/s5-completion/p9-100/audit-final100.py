"""Conservation proof for the bounded installed100 P9 routes, including retained failures."""
from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';S=R/'work/s3-t3-stand/stands/t4-world-migration-r1'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
base=read(D/'CAPTURE-adoption.json')['current'];capture=read(D/'CAPTURE-restored.json');now=capture['current']
assert capture['allReadOnlyTableDigestsExact'] and not capture['DBWritten'] and capture['rateRejectedDurableRows']==0
assert capture['baselineCaptureSha256']==H(D/'CAPTURE-adoption.json')
assert len(base)==len(now)==50
for n in range(50):
    assert base[n]['account_id']==now[n]['account_id'] and now[n]['format']==8
    if n not in (1,4):assert base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'],n
for n in (1,4):
    a,b=base[n]['snapshot'],now[n]['snapshot']
    changed={'position','hunger','thirst','fatigue','combat_until_unix_seconds'}|({'money','items','weight_grams','general_xp','skills'}if n==1 else {'blood_ml'})
    for k in a:
        if k not in changed:assert a[k]==b[k],(n,k)
    assert 0<b['hunger']<=a['hunger'] and 0<b['thirst']<=a['thirst'] and a['fatigue']<=b['fatigue']<100
    if n==4:assert 4800<b['blood_ml']<=a['blood_ml'] and b['money']==100000
a,b=base[1]['snapshot'],now[1]['snapshot'];old={i['uid']:i for i in a['items']};items={i['uid']:i for i in b['items']}
assert all(items.get(uid)==row for uid,row in old.items())
plan=read(R/'work/s5-completion/native100-p9-r8/PLAN.json');gun=plan['p9Uid'];mags=plan['magazineUids']
new={uid:row for uid,row in items.items()if uid not in old};assert len(new)==6
assert sum(i['quantity']for i in new.values()if i['template']=='Ammo9x19')==0
assert b['money']==10736==a['money']-11335-660-96 and b['general_xp']==a['general_xp']+15
assert all(b['skills'][k]==a['skills'][k]+(15 if k=='Trading'else 0)for k in a['skills'])
assert b['weight_grams']==a['weight_grams']+800+90*2==17653 and b['ammunition']==57 and b['blood_ml']==5000 and b['health']==100
g=new[gun];assert g['template']=='P9' and g['slot']=='Storage' and g['bolt']==2 and g['chamber']==1 and abs(g['h']-99.8)<.0001 and g['m']==100 and g['origin']=='npc'
for uid in mags:
    m=new[uid];assert m['template']=='P9Magazine' and abs(m['h']-99.96)<.0001 and m['m']==100 and m['origin']=='npc'
assert sorted(new[uid]['slot']for uid in mags)==['Attachment','Storage']
assert len({i['uid']for x in now for i in x['snapshot']['items']})==sum(len(x['snapshot']['items'])for x in now)
ops=capture['operations'];assert len(ops)==19 and len({x['operation']for x in ops.values()})==18
for name,value in ops.items():
    assert len(value['rows'])==1 and value['rows'][0]['receipt'] and value['rows'][0]['owner']==a['character_id'],name
assert ops['native100-p9-r11:shot1']==ops['native100-p9-r11:replayShot1']
def observations(case):
    C=R/'work/s5-completion'/case;result=read(C/'RESULT.json');N=Path(result['directory']);summary=read(N/'summary.json');assert H(N/'summary.json')==result['summarySha256']
    x={}
    for row in summary['steps']:
        if not row['passed']or 'observed_sha256'not in row:continue
        p=N/row['evidence'];assert H(p)==row['observed_sha256'];x[row['id']]=read(p)
    return result,N,x
r11,n11,x11=observations('native100-p9-r11');r12,n12,x12=observations('native100-p9-r12')
assert not r11['finished'] and r12['finished'] and x11['shot3']['shots']==3 and x12['lastShot']['shots']==1
assert x11['replayShot1']['shots']==2 and x11['replayShot1']['response']['shots_delta']==0
assert x11['shot2']['weapon_bolt']==2 and x12['lastShot']['weapon_bolt']==2
for name in ['shot1','shot2','shot3']:assert x11[name]['response']['sent_aim']['y']>.4
assert x12['lastShot']['response']['sent_aim']['y']>=.79
rb,nb,xb=observations('native100-p9-observer-r1');rr,nr,xr=observations('native100-p9-restore-r3');assert rb['finished'] and rr['finished']
peer=next(p for p in xb['detachedP9']['clothing_projection']['remote_players']if p['public_id']==a['public_id'])
assert peer['p9']=={'public_held':True,'visible':True} and not peer['avatar_ready'] and peer['physical_body_projection'] and peer['life']==0
assert xr['restored']['weapon_template']==1 and not xr['restored']['p9_projection']['owner_ready']
frames=[]
for case,N,x,key in [('r11',n11,x11,'ownerP9Upward'),('r11',n11,x11,'ownerP9SlideOpen'),('r12',n12,x12,'ownerP9Final'),('observer',nb,xb,'detachedP9View'),('restore',nr,xr,'restoredView')]:
    c=x[key]['capture'];p=N/c['file'];assert c['actual_screen_readback'] and H(p)==c['sha256'];frames.append({'case':case,'step':key,'path':str(p),'sha256':H(p)})
review={'frames':frames,'reviewedImages':5,'ownerP9CarryAndOpenSlideVisible':True,'detachedP9AndPhysicalBodyVisible':True,'K1RestoredVisible':True,'nativeADSProved':False,'nativeReloadHandAnimation101Proved':False}
reviewPath=D/'NATIVE-IMAGE-REVIEW.json';assert not reviewPath.exists();reviewPath.write_text(json.dumps(review,indent=2)+'\n')
admin=next(x['typed_state']for x in capture['world']['documents']if x['name']=='administration');life=capture['target2Life']
assert admin['Revision']==6 and life['ban']['tombstone']and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
proof={'status':'BOUNDED_NATIVE100_P9_PURCHASE_LOAD_RELOAD_FOUR_SHOTS_REPLAY_DETACHED_AND_RESTORE_CONSERVATION50_PASS','current':now,'captureSha256':H(D/'CAPTURE-restored.json'),'baselineSha256':H(D/'CAPTURE-adoption.json'),'operations':ops,'frames':frames,'imageReviewSha256':H(reviewPath),'summary':{'other48StateAndSnapshotsExact':True,'allOldItemTreesAndUIDsExact':True,'threeOrdinaryPurchasesTotal':12091,'moneyAfter':10736,'cartridgesPurchasedLoadedAndFired':4,'twoMagazinesRetained':True,'oneReceiptPer18DistinctCommittedOperations':True,'shotReplayNoExtraCostWearAmmoOrXP':True,'rateRejectedShotDurableRows':0,'old545Ammo':57,'old308Ammo':4,'gunWear':.2,'eachMagazineWear':.04,'oldAdmin6BanTombstone2DeadActor2Money85557Exact':True,'noResetReseedRefundNewFoundActivation':True,'nativeHardwareADS':False,'nativeReloadAnimation101':False,'fullS5Acceptance':False},'retainedFailures':['r8,r9,r10 tool input/capture incomplete','r11 fourth shot refused after ~.21s; minimum .22s; exact runtime cause not traced','restore-r1 expected reset shot counter within same server; actual remained1','restore-r2 wrong literal selection label; fixed to existing Карабин К-1']}
out=S/'evidence/s5-native100-p9-purchase-reload-shots-replay-detached-restore-conservation50.json';assert not out.exists();out.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'status':proof['status'],'path':str(out),'sha256':H(out),'summary':proof['summary']}))
