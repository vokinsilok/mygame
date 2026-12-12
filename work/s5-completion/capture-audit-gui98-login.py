"""Read-only inspection after one normal signed launcher login and world continuation."""
from pathlib import Path
import hashlib, importlib.util, json, time

R=Path('/Users/vokinsilok/DevGame')
D=R/'work/s5-completion/launcher-gui98-login-r1'
H=lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
read=lambda p: json.loads(p.read_text())
E=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence'
baseline=E/'s5-native98-public-held-weapons-nutrition-conservation50.json'
assert H(baseline)=='f476ec0d667c8ca659f9a246694c853cbb3cdb62c6e0d8edd456038d419bee42'
base=read(baseline)['current']
assert read(D/'PROCESS.json')['exitCode']==0
game=read(D/'GAME-PROCESS.json')
assert len(game['children'])==1 and game['children'][0]['pid']==18420
assert game['children'][0]['ppid']==18066 and game['noSyntheticProbeOrQAAdapterFlags']
for name in ['login-complete.png','arrival.png','in-world-confirmed.png','launcher-stopped.png','logout.png']:
    assert (D/name).is_file()
out=D/'AFTER-CAPTURE.json'
assert not out.exists()
spec=importlib.util.spec_from_file_location('gui98capture',R/'tools/s3/backup-restore.py')
rec=importlib.util.module_from_spec(spec); spec.loader.exec_module(rec)
v,_=rec.load_recovery('t4-world-migration-r1'); S=rec.iso.run_path(v['run'])
with rec.lock(S/'.route.lock'), rec.lock(S/'.fixture.lock'):
    rec.ports_free(5380,8077); rec.no_connections(v,rec.iso.existing_cluster())
    for w in ['common','world']: rec.marker(v,w)
    before={w:rec.table_metadata(v,w) for w in ['common','world']}
    now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base]
    world=rec.fixture(v,['inspect-world'],time.monotonic()+30)
    life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30)
    after={w:rec.table_metadata(v,w) for w in ['common','world']}
    assert before==after
    rec.write(out,{'status':'READONLY_GUI98_AFTER_CAPTURE_NOT_SEMANTIC_PASS','current':now,
        'world':world,'target2Life':life,'baselineSha256':H(baseline),
        'allReadOnlyTableDigestsExact':True,'tableDigests':after})

assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n!=1)
a,b=base[1]['snapshot'],now[1]['snapshot']
natural={'position','hunger','thirst','fatigue'}
assert set(a)==set(b)
assert all(a[k]==b[k] for k in a if k not in natural),[(k,a[k],b[k]) for k in a if k not in natural and a[k]!=b[k]]
assert 0<b['hunger']<=a['hunger'] and 0<b['thirst']<=a['thirst']
assert a['fatigue']<=b['fatigue']<100
assert abs(a['position']['x']-b['position']['x'])<.1 and abs(a['position']['z']-b['position']['z'])<.1
assert abs(a['position']['y']-b['position']['y'])<.1
assert b['money']==22827 and b['health']==100 and b['blood_ml']==5000 and b['ammunition']==57
oldids=[i['uid'] for x in base for i in x['snapshot']['items']]
newids=[i['uid'] for x in now for i in x['snapshot']['items']]
assert sorted(oldids)==sorted(newids) and len(newids)==len(set(newids))
admin=next(x['typed_state'] for x in world['documents'] if x['name']=='administration')
assert admin['Revision']==6 and life['ban']['tombstone'] and life['ban']['version']==2
assert life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
proof={'status':'NORMAL_GUI40_SIGNED_QA39_LOGIN_LAUNCH_WORLD_CONTINUE_STOP_LOGOUT_CONSERVATION50_PASS',
    'current':now,'baselineSha256':H(baseline),'captureSha256':H(out),
    'screenshots':{name:H(D/name) for name in ['login-complete.png','arrival.png','in-world-confirmed.png','launcher-stopped.png','logout.png']},
    'guiProcessExitCode':0,'gameProcessProofSha256':H(D/'GAME-PROCESS.json'),
    'summary':{'normalLauncherLoginSignedGameWorldContinuationAndStopObserved':True,
        'ownerBodyMoneyHealthBloodExperienceAmmoAllItemsExact':True,
        'other49SnapshotAndStateExact':True,'allUIDsRetainedGloballyUnique':True,
        'onlyNaturalNutritionFatigueAndGroundPoseWithin10cmAllowed':True,
        'admin6BanTombstone2DeadActor2Money85557Exact':True,'readOnlyTableDigestsExact':True,
        'newShotsItemsPurchasesNutritionUseOrReset':False,'fullS5Acceptance':False}}
target=E/'s5-gui98-login-launch-continue-stop-conservation50.json'
assert not target.exists();rec.write(target,proof)
rec.write(D/'RESULT.json',{'status':proof['status'],'proof':str(target),'sha256':H(target),'summary':proof['summary']})
print(json.dumps(read(D/'RESULT.json'),ensure_ascii=False))
