from pathlib import Path
import hashlib,json,os,re,subprocess,sys,time
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).resolve().parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private'
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
pre=R/'work/s3-t3-load/candidate53-load-adapters-staged/generated53-r1/after-return50-postfull53-live.json';assert sha(pre)=='a43fdca8949a375e1fd99ac685b90db031f76b6151f6e8de060e5c499a81f1fd';pv=json.loads(pre.read_text())
B=P/'retake-capture-0fcef98b44924d7f9c5c88d656ebbede';assert sha(B/'baseline-assessment.json')=='16a338f9d3eba5080f1ae601b7f0f817b6d56c8df6498413ce19f97a9602ed7f';assert sha(B/'decoded-current-baseline.json')=='43e26004e0bbb07dc0d4cf321d996a8cb9faef45772b659ef55be590344b5af0'
pop=json.loads((P/'population.json').read_text());assert sha(P/'population.json')=='5df0469ebb082a39f64c68c8d31c1809fa9a175a7746d1b9181390b874f9ae5f';row=next(x for x in pop['accounts'] if x['ordinal']==0);actor=next(x for x in json.loads((B/'decoded-current-baseline.json').read_text())['characters'] if x['ordinal']==0)
C=R/'work/s3-t3-integration/candidate-53-null-graphics-ui';assert sha(C/'source-pins.json')=='e62d14e9ab66aa02478ab898be930e617e9a269c5eeb15d2f4625f0e290d734c';sources=json.loads((C/'source-pins.json').read_text());assert len(sources)==587 and all(sha(R/p)==h for p,h in sources.items())
f=json.loads((C/'FROZEN_BUILD_HASHES.json').read_text())['builds']['Mac53'];base=Path(f['path']);assert len(f['files'])==311 and all(sha(base/p)==h for p,h in f['files'].items());client=base/f['executable']
wrapper=R/'work/s3-t3-load/lease-confirmation-v12-staged/Root-native-bootstrap30-bounds-lease-confirmation.py';assert sha(wrapper)=='f1a2c08684dadcd59e3a65d15ca432b319b63a4f20d255236546dd3d2ec6c802'
owner=actor['public_id'];common={'ready':True,'owner_public_id':owner,'life':0,'sleeping':False,'arrival_selection_allowed':False,'s3_control_blocked':False,'money':actor['money'],'inventory_count':len(actor['items']),'blood':{'$ref':'initial.blood'},'shots':0};steps=[]
def add(id,kind,expect=None,**fields):steps.append(dict(id=id,kind=kind,timeout=25,expect=dict(common,**(expect or {})),**fields))
initial={'owner_aim_projection.stance':0,'arrival_selection_allowed':{'$ref':'initial.arrival_selection_allowed'}}
for axis in ('x','y','z'):initial['current_position.'+axis]={'$gte':row[axis]-.08,'$lte':row[axis]+.08}
add('sealed-before-arrival','snapshot',initial);add('continue-saved','arrival',choice=0);add('close-menu','menu',menu='close');add('neutral','wait',seconds=1);add('fresh-standing','snapshot',{'avatar_ready':True,'owner_aim_projection.stance':0})
# Тот же обычный localmove + путь front-left storage role; без business commands.
anchor=(row['x']-.3,row['z']);add('local-anchor','move',x=anchor[0],z=anchor[1],tolerance=.08,sprint=False)
add('anchor-snapshot','snapshot',{'owner_aim_projection.stance':0})
reached=[({'$ref':'anchor-snapshot.current_position.x'},{'$ref':'anchor-snapshot.current_position.z'})]
perimeter=[({'$ref':'anchor-snapshot.current_position.x'},-4),(9,-4),(9,3.25)]
for i,(x,z) in enumerate(perimeter+[(7.75,3.25),(7.75,5.5),(7.25,6),(6.5,7),(6,6)]):
 add('out-'+str(i),'move',x=x,z=z,tolerance=.08,sprint=False);reached.append((x,z))
for i,(x,z) in enumerate(reversed(reached)):add('return-'+str(i),'move',x=x,z=z,tolerance=.08,sprint=False)
add('one-prone-final','move',x=row['x'],z=row['z'],tolerance=.05,sprint=False,stance=2);add('prone-neutral','wait',seconds=1);add('fresh-prone','snapshot',{'owner_aim_projection.stance':2});add('explicit-standing','move',x={'$ref':'fresh-prone.current_position.x'},z={'$ref':'fresh-prone.current_position.z'},tolerance=.05,sprint=False,stance=0);add('standing-neutral','wait',seconds=1)
final={'owner_aim_projection.stance':0}
for axis in ('x','y','z'):final['current_position.'+axis]={'$gte':row[axis]-.08,'$lte':row[axis]+.08}
add('final-standing-one','snapshot',final);add('final-standing-two','snapshot',final)
route=P/'load-handoff/standing-route-old53-actor0.json';save(route,{'purpose':'devgame-s3-qa-v1','run_id':pv['run_id'],'server_id':pv['server_id'],'route_id':'standing-approach4-route53-no-business','steps':steps});save(P/'standing-route-old53-actor0.once.json',{'helper_sha256':sha(Path(__file__)),'preflight_sha256':sha(pre),'baseline_sha256':sha(B/'baseline-assessment.json'),'route_sha256':sha(route),'no_business_or_load_gate_credit':True})
start=time.monotonic();wall=time.time();q=subprocess.run([sys.executable,str(wrapper),'--run','t3-load-meshy-r1','--ordinal','0','--client',str(client),'--route',str(route),'--seconds','180','--headless','--expected-owner',owner],capture_output=True,text=True,timeout=215)
assert len(q.stdout)<=8192 and len(q.stderr)<=65536
matches=re.findall(r'S3 native: route complete; ([^\n]+/summary.json)',q.stdout)
if q.returncode!=0 or len(matches)!=1:
 save(D/'failed-result.json',{'exit_code':q.returncode,'stdout':q.stdout,'stderr_bytes':len(q.stderr),'no_automatic_retry':True});raise SystemExit('OLD53_ROUTE_FAILED_RETAINED')
p=Path(matches[0]);assert p.parent.parent==P;s=json.loads(p.read_text());assert s['route_complete'] and s['client']['native_exit_code']==0 and s['client']['lease_cleanup_confirmed'];assert abs((time.time()-wall)-(time.monotonic()-start))<=5
rows=[]
for i,step in enumerate(steps,1):
 raw=p.parent/f'step-{i:04}.json';v=json.loads(raw.read_text());rows.append({'id':step['id'],'kind':step['kind'],'sequence':i,'unix_seconds':v['unix_seconds'],'position':v['current_position'],'raw_sha256':sha(raw)})
anchor_time=next(v['unix_seconds'] for v in rows if v['id']=='anchor-snapshot');last_time=next(v['unix_seconds'] for v in rows if v['id']=='return-8')
save(D/'result.json',{'status':'ACTUAL_OLD53_STANDING_APPROACH4_ROUTE_COMPLETE_NOT_CAPACITY','native_summary':{'path':str(p),'sha256':sha(p)},'elapsed_seconds':s['elapsed_seconds'],'storage_geometry_roundtrip_seconds_no_transactions':last_time-anchor_time,'rows':rows,'source587_sha256':sha(C/'source-pins.json'),'all_step_timeout25_tolerance08_speed_physics_unchanged':True,'no_business_requests':True,'postRO50_required':True})
print(json.dumps({'status':'OLD53_ROUTE_COMPLETE','elapsed_seconds':s['elapsed_seconds'],'geometry_roundtrip_seconds':last_time-anchor_time,'result_sha256':sha(D/'result.json')}))
