"""Один owned LinuxARM64 diagnostic, network=none, внешний deadline45s."""
from pathlib import Path
import argparse,hashlib,json,os,re,secrets,subprocess,time
S=Path(__file__).resolve().parent;B=S.parent;R=S.parents[3]
p=argparse.ArgumentParser();p.add_argument('--attempt',default='actual-003',choices=['actual-003']);a=p.parse_args();assert re.fullmatch(r'actual-\d{3}',a.attempt)
BUILD=B/'production'/f'{a.attempt}-linux-arm64';OUT=B/'production'/f'{a.attempt}-native';D=['/Applications/Docker.app/Contents/Resources/bin/docker']
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def new(p,v):
 with p.open('x') as f:json.dump(v,f,indent=2,ensure_ascii=False);f.write('\n')
packet=json.loads((S/'PINS.json').read_text())
for n,h in packet['helpersSha256'].items():assert sha(S/n)==h,'HELPER_PIN'
build=json.loads((BUILD/'BUILD.json').read_text());complete=json.loads((B/'production'/f'{a.attempt}-logs/ROOT-COMPLETE.json').read_text())
assert build['result']=='Succeeded' and build['settingsRestoredExact'] and build['server'] and not build.get('errorType') and not build.get('restoreErrorType')
assert complete['exit_code']==0 and not complete['timed_out'] and not complete['changes']
assert complete['runtimeFiles'] and all((BUILD/n).is_file() and sha(BUILD/n)==h for n,h in complete['runtimeFiles'].items()),'RUNTIME_PIN'
entry=Path(build['entrypoint']);assert entry.parent==BUILD and sha(entry)==build['entrypointSha256']
with entry.open('rb') as f:head=f.read(20)
assert head[:4]==b'\x7fELF' and head[18:20]==bytes([183,0]),'ARM64_ELF'
image=json.loads((R/'tools/s1/runtime-image.arm64.lock.json').read_text())['image_id']
assert subprocess.run(D+['image','inspect',image,'--format','{{.Id}}'],capture_output=True,text=True,check=True).stdout.strip()==image
OUT.mkdir(exist_ok=False);owner=secrets.token_hex(12);name='devgame-vehicle78-'+owner
cmd=D+['run','--rm','--init','--sig-proxy=false','--platform','linux/arm64','--name',name,'--label','devgame.vehicle78.owner='+owner,'--network','none','--user',str(os.getuid())+':'+str(os.getgid()),'--cap-drop','ALL','--security-opt','no-new-privileges','--read-only','--tmpfs','/tmp:rw,nosuid,size=128m','--env','HOME=/tmp/vehicle78-home','--mount','type=bind,src='+str(BUILD)+',dst=/app,readonly','--mount','type=bind,src='+str(OUT)+',dst=/proof','--entrypoint','/app/'+entry.name,image,'-batchmode','-nographics','--vehicle78-proof','/proof/PROOF.json','-logFile','/proof/native.log']
new(OUT/'OWNED.json',{'name':name,'owner':owner,'image':image,'entrypointSha256':sha(entry),'hardDeadlineSeconds':45,'scope':'NO_NETWORK_NO_GAME_NO_DB_DIAGNOSTIC_ONLY'})
began=time.monotonic();code=None;timed=False
try:
 with (OUT/'console.log').open('xb') as log:
  try:code=subprocess.run(cmd,stdout=log,stderr=subprocess.STDOUT,timeout=45).returncode
  except subprocess.TimeoutExpired:timed=True
finally:
 check=subprocess.run(D+['inspect',name,'--format','{{index .Config.Labels "devgame.vehicle78.owner"}}'],capture_output=True,text=True,timeout=5)
 if check.returncode==0:
  assert check.stdout.strip()==owner,'OWNERSHIP_LABEL'
  subprocess.run(D+['stop','--time','3',name],capture_output=True,timeout=8,check=True)
 result={'exit_code':code,'timed_out':timed,'seconds':time.monotonic()-began,'proofExists':(OUT/'PROOF.json').is_file(),'gamePass':False}
 new(OUT/'ROOT-COMPLETE.json',result);print(json.dumps(result))
assert code==0 and not timed and result['proofExists'],'NATIVE_DIAGNOSTIC_FAILED'
proof=json.loads((OUT/'PROOF.json').read_text());assert proof['diagnosticValid'] and proof['inputPinsSha256']==build['inputPinsSha256'] and len(proof['vehicles'])==9 and proof['gamePass'] is False and proof['ownedInstancesDestroyed'] and proof['regressionAccepted']
rows=[]
for v in proof['vehicles']:
 stages=v['normalInstantiate']+v['wheelEnabledControl']+v['inactiveParentLifecycleControl']
 for s in stages:
  rows.append({'category':v['category'],'stage':s['stage'],'equipment':s['actualValidateEquipment'],'intact':s['actualEquipmentIntact'],'wheelAttached':[w.get('attachedRigidbodyMatchesBody') for w in (s.get('wheels') or [])]})
new(OUT/'PREDICATES-SUMMARY.json',rows)
negative=[{'category':v['category'],'control':c['control'],'contractAccepted':c['contractAccepted'],'restoredExact':c['restoredExact']} for v in proof['vehicles'] for c in v['negativeControls']]
assert len(negative)==23 and all(c['contractAccepted'] and c['restoredExact'] for c in negative),'NEGATIVE_CONTRACTS_REQUIRED'
new(OUT/'NEGATIVE-CONTROLS-SUMMARY.json',negative)
print(json.dumps({'diagnosticValid':True,'vehicles':9,'samples':len(rows),'negativeControls':sum(len(v['negativeControls']) for v in proof['vehicles']),'regressionAccepted':proof['regressionAccepted'],'gamePass':False}))
