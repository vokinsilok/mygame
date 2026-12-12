from pathlib import Path
import hashlib,json,os,subprocess,sys,re,time
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;P=R/'work/s3-t3-stand/stands/t3-load-meshy-r1/private';C=R/'work/s3-t3-integration/candidate-39-working-set';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
pre=R/'work/s3-t3-load/worker-bounded-v9-root-adapters-staged/before-ordinary-return23-afterpartial39-workers2-live.json';pv=json.loads(pre.read_text());assert pv['source_manifest_sha256']=='316ecbf6b0475f977cae111a5b210aae8ce5e054fd2837343c5029da7466b3b8' and pv['authoritative_online_before_native']==0
cp=P/'retake-capture-c254c937039c430c97b2552ecd18bd67';assert sha(cp/'baseline-assessment.json')=='68233d0563854638ce53596d98d5c02de7b559755eb993529ee0b0b9ef340300';decoded=json.loads((cp/'decoded-current-baseline.json').read_text());pop=json.loads((P/'population.json').read_text());wrapper=R/'work/s3-t3-load/precision-posture-staged/Root-native-bootstrap30-both-bounds.py';assert sha(wrapper)=='596629a6e3d8768b769d5725b78b9404ee687963a35db992b93bcf8f18d98a5f'
f=json.loads((C/'FROZEN_BUILD_HASHES.json').read_text())['builds']['Mac39'];client=Path(f['path'])/f['executable'];assert sha(client)==f['executable_sha256'];save(P/'ordinary-return23-afterpartial39.once.json',{'preflight_sha256':sha(pre),'baseline_sha256':sha(cp/'baseline-assessment.json'),'ordinals':list(range(2,25)),'one_client_at_a_time':True,'no_load_storage_business_credit':True})
results=[]
for ordinal in range(2,25):
 actor=next(x for x in decoded['characters'] if x['ordinal']==ordinal);row=next(x for x in pop['accounts'] if x['ordinal']==ordinal);tx=row['x'];tz=row['z'];pos=actor['position'];owner=actor['public_id'];common={'ready':True,'owner_public_id':owner,'life':0,'sleeping':False,'arrival_selection_allowed':False,'s3_control_blocked':False,'money':actor['money'],'inventory_count':len(actor['items']),'blood':{'$ref':'initial.blood'},'shots':0};steps=[]
 def add(id,kind,expect=None,**fields):steps.append(dict(id=id,kind=kind,timeout=25,expect=dict(common,**(expect or {})),**fields))
 initial={'owner_aim_projection.stance':0,'arrival_selection_allowed':{'$ref':'initial.arrival_selection_allowed'}}
 for axis in ['x','y','z']:initial['current_position.'+axis]={'$gte':pos[axis]-.08,'$lte':pos[axis]+.08}
 add('sealed-before-arrival','snapshot',initial)
 add('continue-saved','arrival',choice=0);add('close-menu','menu',menu='close');add('source-specified-arrival-location','snapshot',{'owner_aim_projection.stance':0})
 if ordinal==-1:
  for i,(x,z) in enumerate([(7.75,5.5),(7.75,3.25),(9,3.25),(9,-4),(tx,-4)]):add('clear-return-'+str(i),'move',x=x,z=z,tolerance=.08,sprint=False)
  add('neutral-before-slow','wait',seconds=1)
 add('one-prone-final','move',x=tx,z=tz,tolerance=.05,sprint=False,stance=2);add('prone-neutral','wait',seconds=1);add('fresh-prone-settled','snapshot',{'owner_aim_projection.stance':2});add('explicit-standing','move',x={'$ref':'fresh-prone-settled.current_position.x'},z={'$ref':'fresh-prone-settled.current_position.z'},tolerance=.05,sprint=False,stance=0);add('standing-neutral','wait',seconds=1)
 final={'owner_aim_projection.stance':0,'current_position.x':{'$gte':tx-.08,'$lte':tx+.08},'current_position.y':{'$gte':.04-.08,'$lte':.04+.08},'current_position.z':{'$gte':tz-.08,'$lte':tz+.08}}
 add('final-standing-one','snapshot',final);add('final-standing-two','snapshot',final)
 route=P/'load-handoff'/('ordinary-return23-afterpartial39-'+str(ordinal)+'.json');save(route,{'purpose':'devgame-s3-qa-v1','run_id':pv['run_id'],'server_id':pv['server_id'],'route_id':'afterpartial39-normal-return-'+str(ordinal),'steps':steps});save(P/('ordinary-return23-afterpartial39-'+str(ordinal)+'.started.once.json'),{'route_sha256':sha(route),'ordinary_prone_final_no_forced_state':True})
 cmd=[sys.executable,str(wrapper),'--run','t3-load-meshy-r1','--ordinal',str(ordinal),'--client',str(client),'--route',str(route),'--seconds','180','--headless','--expected-owner',owner];p=subprocess.run(cmd,capture_output=True,text=True,timeout=215);assert len(p.stdout)<=8192 and len(p.stderr)<=65536;matches=re.findall(r'S3 native: route complete; ([^\n]+/summary.json)',p.stdout)
 if p.returncode!=0 or len(matches)!=1:
  save(D/('actor-'+str(ordinal)+'-failure.json'),{'exit_code':p.returncode,'stdout':p.stdout,'stderr_bytes':len(p.stderr),'no_automatic_retry':True});raise SystemExit('ORDINARY_RETURN_FAILED_RETAINED_'+str(ordinal))
 path=Path(matches[0]);assert path.parent.parent==P;s=json.loads(path.read_text());assert s['route_complete'] and s['client']['native_exit_code']==0 and s['client']['lease_cleanup_confirmed'];before=json.loads((path.parent/'step-0001.json').read_text());after=json.loads((path.parent/'step-0004.json').read_text());shifted=any(abs(before['current_position'][a]-after['current_position'][a])>.08 for a in ['x','y','z']);assert not shifted or after['actor_message'].startswith('Вход с прежним телом и имуществом · ');results.append({'source_specified_arrival_fallback':shifted,'ordinal':ordinal,'summary':{'path':str(path),'sha256':sha(path)},'elapsed_seconds':s['elapsed_seconds'],'route_sha256':sha(route),'exit0_leaseclean':True});save(D/('actor-'+str(ordinal)+'-complete.json'),results[-1]);print('ORDINARY_RETURN_COMPLETE',ordinal,round(s['elapsed_seconds'],3),flush=True)
save(D/'summary.json',{'status':'ALL23_ORDINARY_RETURN_NATIVE_COMPLETE_POSTRO_PENDING','results':results,'endpoint_tolerance_unchanged':.08,'no_storage_business_or_performance_credit':True,'RO50_required_before_next_load':True});print('ALL23_ORDINARY_RETURN_COMPLETE',flush=True)
