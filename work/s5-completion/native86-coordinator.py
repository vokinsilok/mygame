from pathlib import Path
import argparse,hashlib,json,os,re,signal,subprocess,time
p=argparse.ArgumentParser();p.add_argument('--attempt',default='r2');a=p.parse_args();assert re.fullmatch('r[2-9][0-9]?',a.attempt)
R=Path('/Users/vokinsilok/DevGame');D=R/('work/s5-completion/native86-'+a.attempt);helper=R/'work/s5-completion/gameplay-probe85.py';private=R/'work/s3-t3-stand/stands/t4-world-migration-r1/private';i=json.loads((R/'work/s5-completion/launcher-install86/INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r29' and Path(i['entrypoint']).is_file();H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,value):
 assert not p.exists();fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
 with os.fdopen(fd,'w') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
def path_from_log(log):
 for line in log.read_text(errors='replace').splitlines():
  if line.startswith('S4 native evidence: '):
   q=Path(line.split(': ',1)[1]);assert q.parent==private and re.fullmatch('native-[0-9a-f]{32}',q.name) and q.is_dir() and not q.is_symlink();return q
 return None
def step_from_log(log,name):
 for line in log.read_text(errors='replace').splitlines():
  prefix='S4 native step: '+name+' '
  if line.startswith(prefix):
   tail=line[len(prefix):];assert re.fullmatch(r'observed-[0-9]{4}\.json',tail);return tail
 return None
children=[];handles=[]
def launch(ordinal,route,label,seconds):
 log=D/(label+'.log');fd=os.open(log,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600);stream=os.fdopen(fd,'w');handles.append(stream)
 proc=subprocess.Popen(['python3',str(helper),'--run','t4-world-migration-r1','--ordinal',str(ordinal),'--client',i['entrypoint'],'--route',str(route),'--seconds',str(seconds)],cwd=R,stdout=stream,stderr=subprocess.STDOUT);children.append(proc);return proc,log

result={'scope':'TWO_OWNED_QA_CLIENTS_SAVED_DEATH_RESPAWN_AND_DEAD_REMOTE_VISIBILITY_NOT_LOAD','helperSha256':H(helper),'installProofSha256':H(R/'work/s5-completion/launcher-install86/INSTALL.json'),'finished':False}
try:
 bp,blog=launch(2,D/'route.json','victim',180);until=time.monotonic()+70;N=None
 while time.monotonic()<until:
  N=path_from_log(blog);step=step_from_log(blog,'savedDeathView')
  if N is not None and step:break
  if bp.poll() is not None:raise RuntimeError('SAVED_DEAD_NATIVE_FAILED')
  time.sleep(.05)
 else:raise RuntimeError('SAVED_DEAD_CAPTURE_DEADLINE')
 result['victimDirectory']=str(N)
 route={'purpose':'devgame-s3-qa-v1','route_id':'s5_v86_dead_remote_observer_'+a.attempt,'steps':[{'id':'continue','kind':'arrival','choice':0,'timeout':30},{'id':'closeMenus','kind':'menu','menu':'close','timeout':5},{'id':'faceSavedDeath','kind':'move','x':67.5,'z':-13,'tolerance':.12,'timeout':10},{'id':'deadRemote','kind':'snapshot','timeout':10,'expect':{'life':0,'money':99393}},{'id':'deadRemoteView','kind':'capture','timeout':15}]};afile=D/'observer-route.json';save(afile,route);ap,alog=launch(0,afile,'observer',100);print('S5_NATIVE86_TWO_CLIENTS_STARTED',flush=True)
 ap.wait(timeout=110);result['observerExitCode']=ap.returncode;A=path_from_log(alog);result['observerDirectory']=str(A) if A else None
 if ap.returncode:raise RuntimeError('OBSERVER_NATIVE_FAILED')
 step=step_from_log(alog,'deadRemote');snap=json.loads((A/step).read_text());peers=snap['clothing_projection']['remote_players'];target=next(x for x in peers if x['public_id']=='DG-0dc6e70d3d37f8356f0b02eb03b4e947');assert target['visual_created'] is False and target['matching_renderers']==0;result['deadRemoteVisualSuppressed']=True;result['deadRemoteSnapshotSha256']=H(A/step)
 bp.wait(timeout=180);result['victimExitCode']=bp.returncode
 if bp.returncode:raise RuntimeError('RESPAWN_NATIVE_FAILED')
 step=step_from_log(blog,'newBody');new=json.loads((N/step).read_text());pos=new['current_position'];assert new['life']==0 and new['money']==95000 and abs(pos['x']-2402)<8 and abs(pos['z']-3375)<8;result['newBodyPosition']=pos;result['newBodySnapshotSha256']=H(N/step);result['finished']=True;print('S5_NATIVE86_SAVED_DEAD_RESPAWN_AND_REMOTE_SUPPRESSION_OBSERVED_REVIEW_REQUIRED',flush=True)
except Exception as error:
 result['failure']=str(error) if re.fullmatch('[A-Z0-9_]{3,96}',str(error)) else type(error).__name__;print('S5_NATIVE86_NOT_VERIFIED '+result['failure'],flush=True)
finally:
 for proc in children:
  if proc.poll() is None:
   proc.send_signal(signal.SIGINT)
   try:proc.wait(timeout=45)
   except subprocess.TimeoutExpired:proc.kill();proc.wait(timeout=10)
 for stream in handles:stream.close()
 result['childExitCodes']=[proc.returncode for proc in children];save(D/'RESULT.json',result)
raise SystemExit(0 if result['finished'] else 1)
