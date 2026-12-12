from pathlib import Path
import argparse,hashlib,importlib.util,json,time
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();read=lambda p:json.loads(p.read_text())
parser=argparse.ArgumentParser();parser.add_argument('--native-dir',required=True,type=Path);args=parser.parse_args()
spec=importlib.util.spec_from_file_location('r92audit',R/'tools/s3/backup-restore.py');rec=importlib.util.module_from_spec(spec);spec.loader.exec_module(rec);v,_=rec.load_recovery('t4-world-migration-r1');S=rec.iso.run_path(v['run']);E=S/'evidence';N=args.native_dir.resolve();assert N.parent==(S/'private').resolve() and N.name.startswith('native-')
summary=read(N/'summary.json');assert summary['route_complete'] and len(summary['steps'])==12 and all(x['passed'] for x in summary['steps']) and summary['client']['lease_cleanup_confirmed'] and summary['client']['native_exit_code']==0
obs=lambda n:read(N/f'observed-{n:04}.json')
for n in [3,7,12]:
 x=obs(n);assert x['workshop_scene']=='ZoneWorld_S4' and x['game_root_scene']=='DontDestroyOnLoad';lights={l['name']:l for l in x['workshop_lights']};assert set(lights)=={'Workshop light','Door daylight bounce'}
 for name,intensity in [('Workshop light',2.2),('Door daylight bounce',1.15)]:
  l=lights[name];assert l['shadow_bias']==(.025 if name=='Workshop light' else .03) and l['shadow_normal_bias']==.4 and l['enabled'] and l['active'] and l['intensity']==intensity and l['shadows']==2
 assert x['workshop_wall_repair_count']==10
 assert x['money']==22827 and x['weapon_template']==30 and x['weapon_bolt']==1 and x['weapon_chamber']==3 and x['shots']==0
frames=[]
for n in [8,11]:
 c=obs(n)['capture'];assert c['actual_screen_readback'] and H(N/c['file'])==c['sha256'];frames.append({'path':str(N/c['file']),'sha256':c['sha256']})
baseline=E/'s5-native92-workshop-and-conservation50.json';base=read(baseline)['current'];out=E/'s5-native93-workshop-and-conservation50.json';assert not out.exists()
with rec.lock(S/'.route.lock'),rec.lock(S/'.fixture.lock'):
 rec.ports_free(5380,8077);rec.no_connections(v,rec.iso.existing_cluster())
 for w in ['common','world']:rec.marker(v,w)
 tb={w:rec.table_metadata(v,w) for w in ['common','world']};now=[rec.fixture(v,['inspect','--account-id',x['account_id']],time.monotonic()+30) for x in base];world=rec.fixture(v,['inspect-world'],time.monotonic()+30);life=rec.fixture(v,['inspect-life','--account-id',base[2]['account_id']],time.monotonic()+30);ta={w:rec.table_metadata(v,w) for w in ['common','world']};assert ta==tb
 assert all(base[n]['state_sha256']==now[n]['state_sha256'] and base[n]['snapshot']==now[n]['snapshot'] for n in range(50) if n!=1)
 a,b=base[1]['snapshot'],now[1]['snapshot'];assert sorted(a['items'],key=lambda x:x['uid'])==sorted(b['items'],key=lambda x:x['uid'])
 for key in ['body_id','public_id','money','general_xp','skills','ammunition','water_ml','weight_grams','carry_limit_grams','health','blood_ml','sleeping','life']:assert a[key]==b[key],key
 oldids=[x['uid'] for row in base for x in row['snapshot']['items']];ids=[x['uid'] for row in now for x in row['snapshot']['items']];assert sorted(oldids)==sorted(ids) and len(ids)==len(set(ids)) and all(x['format']==8 for x in now)
 admin=next(x['typed_state'] for x in world['documents'] if x['name']=='administration');assert admin['Revision']==6 and life['ban']['tombstone'] and life['ban']['version']==2 and life['snapshot']['life']=='Dead' and life['snapshot']['money']==85557
 facts={'oneNativeClient12StepsPassed':True,'actualCapturedSourceSceneSurvivesPersistentGameRoot':True,'bothPointLightsOriginalAuthorBias025And03':True,'lightsAndMaterialsUnchangedWith10BakedVisualRepairs':True,'noShotsPurchasesNewBodyOrItemChanges':True,'all49OtherSnapshotsAndStateExact':True,'allLivingUIDsRetainedAndUnique':True,'actor1BodyHealthBloodMoney22827XPAmmoHAndMExact':True,'admin6BanTombstone2DeadTarget85557Unchanged':True,'allReadonlyTableDigestsExact':True,'nativeImagesRequireSeparateVisualReview':True,'resetReseedRefund':False,'S5OrFinalT5Complete':False}
 proof={'status':'BOUNDED_NATIVE93_PRE_BATCH_WALL_REPAIR_AND_CONSERVATION50_PASS_VISUAL_REVIEW_REQUIRED','current':now,'summary':facts,'frames':frames,'nativeSummarySha256':H(N/'summary.json'),'baselineSha256':H(baseline),'tableDigests':ta,'actualPreBatchPlayProofSha256':H(D/'runtime-lifecycle93.json')};rec.write(out,proof);rec.write(D/'NATIVE93-STATE.json',{'status':proof['status'],'proofSha256':H(out),'proofPath':str(out),'summary':facts,'frames':frames});print(json.dumps({'status':proof['status'],'proofSha256':H(out),'summary':facts,'frames':frames}))
