from pathlib import Path
import hashlib,json,os,subprocess,sys,re,time
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-smoke1/private';C=R/'work/s3-t3-integration/candidate-38-posture-qa';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
pre=C/'before-ordinary-return5-afterwaitfail38-live.json';pv=json.loads(pre.read_text());assert pv['source_manifest_sha256']=='f1ed11f7e58ef50227d9ba7a535d85994c27a0bf16637affe726781ceec07632' and pv['authoritative_online_before_native']==0
cp=P/'retake-capture-5fab51374e964818809fd2e285e09d51';assert sha(cp/'baseline-assessment.json')=='5146bf3fabea19e17cb31f14ec7d4f0aab921fc7cc98b43d11a42bc91c772a6c';decoded=json.loads((cp/'decoded-current-baseline.json').read_text());pop=json.loads((P/'population.json').read_text());wrapper=R/'work/s3-t3-load/precision-posture-staged/Root-native-bootstrap30-both-bounds.py';assert sha(wrapper)=='596629a6e3d8768b769d5725b78b9404ee687963a35db992b93bcf8f18d98a5f'
f=json.loads((C/'FROZEN_BUILD_HASHES.json').read_text())['builds']['Mac38'];client=Path(f['path'])/f['executable'];assert sha(client)==f['executable_sha256'];save(P/'ordinary-return5-afterwaitfail38.once.json',{'preflight_sha256':sha(pre),'baseline_sha256':sha(cp/'baseline-assessment.json'),'ordinals':[0,1,2,3,4],'one_client_at_a_time':True,'no_load_storage_business_credit':True})
results=[]
for ordinal in range(5):
 actor=next(x for x in decoded['characters'] if x['ordinal']==ordinal);row=next(x for x in pop['accounts'] if x['ordinal']==ordinal);tx=row['x']-.3;tz=row['z'];pos=actor['position'];owner=actor['public_id'];common={'ready':True,'owner_public_id':owner,'life':0,'sleeping':False,'arrival_selection_allowed':False,'s3_control_blocked':False,'money':actor['money'],'inventory_count':len(actor['items']),'blood':{'$ref':'initial.blood'},'shots':0};steps=[]
 def add(id,kind,expect=None,**fields):steps.append(dict(id=id,kind=kind,timeout=25,expect=dict(common,**(expect or {})),**fields))
 add('continue-saved','arrival',choice=0);add('close-menu','menu',menu='close');initial={'owner_aim_projection.stance':0}
 for axis in ['x','y','z']:initial['current_position.'+axis]={'$gte':pos[axis]-.08,'$lte':pos[axis]+.08}
 add('sealed-current','snapshot',initial)
 if ordinal==4:
  for i,(x,z) in enumerate([(6,6),(6.5,7),(7.25,6),(7.75,5.5),(7.75,3.25),(9,3.25),(9,-4),(tx,-4)]):add('clear-return-'+str(i),'move',x=x,z=z,tolerance=.08,sprint=False)
  add('neutral-before-slow','wait',seconds=1)
 add('one-prone-final','move',x=tx,z=tz,tolerance=.05,sprint=False,stance=2);add('prone-neutral','wait',seconds=1);add('fresh-prone-settled','snapshot',{'owner_aim_projection.stance':2});add('explicit-standing','move',x={'$ref':'fresh-prone-settled.current_position.x'},z={'$ref':'fresh-prone-settled.current_position.z'},tolerance=.05,sprint=False,stance=0);add('standing-neutral','wait',seconds=1)
 final={'owner_aim_projection.stance':0,'current_position.x':{'$gte':tx-.08,'$lte':tx+.08},'current_position.y':{'$gte':.04-.08,'$lte':.04+.08},'current_position.z':{'$gte':tz-.08,'$lte':tz+.08}}
 add('final-standing-one','snapshot',final);add('final-standing-two','snapshot',final)
 route=P/'load-handoff'/('ordinary-return5-afterwaitfail38-'+str(ordinal)+'.json');save(route,{'purpose':'devgame-s3-qa-v1','run_id':pv['run_id'],'server_id':pv['server_id'],'route_id':'afterwaitfail38-normal-return-'+str(ordinal),'steps':steps});save(P/('ordinary-return5-afterwaitfail38-'+str(ordinal)+'.started.once.json'),{'route_sha256':sha(route),'ordinary_prone_final_no_forced_state':True})
 cmd=[sys.executable,str(wrapper),'--run','t3-load-meshy-smoke1','--ordinal',str(ordinal),'--client',str(client),'--route',str(route),'--seconds','180','--headless','--expected-owner',owner];p=subprocess.run(cmd,capture_output=True,text=True,timeout=215);assert len(p.stdout)<=8192 and len(p.stderr)<=65536;matches=re.findall(r'S3 native: route complete; ([^\n]+/summary.json)',p.stdout)
 if p.returncode!=0 or len(matches)!=1:
  save(D/('actor-'+str(ordinal)+'-failure.json'),{'exit_code':p.returncode,'stdout':p.stdout,'stderr_bytes':len(p.stderr),'no_automatic_retry':True});raise SystemExit('ORDINARY_RETURN_FAILED_RETAINED_'+str(ordinal))
 path=Path(matches[0]);assert path.parent.parent==P;s=json.loads(path.read_text());assert s['route_complete'] and s['client']['native_exit_code']==0 and s['client']['lease_cleanup_confirmed'];results.append({'ordinal':ordinal,'summary':{'path':str(path),'sha256':sha(path)},'elapsed_seconds':s['elapsed_seconds'],'route_sha256':sha(route),'exit0_leaseclean':True});save(D/('actor-'+str(ordinal)+'-complete.json'),results[-1]);print('ORDINARY_RETURN_COMPLETE',ordinal,round(s['elapsed_seconds'],3),flush=True)
save(D/'summary.json',{'status':'ALL5_ORDINARY_RETURN_NATIVE_COMPLETE_POSTRO_PENDING','results':results,'endpoint_tolerance_unchanged':.08,'no_storage_business_or_performance_credit':True,'RO50_required_before_next_load':True});print('ALL5_ORDINARY_RETURN_COMPLETE',flush=True)
