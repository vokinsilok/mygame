"""Single owned Linux ARM64 diagnostic, 30s external deadline, no network/world/DB."""
from pathlib import Path
import hashlib,json,os,secrets,subprocess,time
R=Path('/Users/vokinsilok/DevGame');B=R/'work/s4-integration/animation-native73';BUILD=B/'production/actual-001-linux-arm64';OUT=B/'production/actual-001-native';D=['/Applications/Docker.app/Contents/Resources/bin/docker']
OUT.mkdir(exist_ok=False)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def new(p,j):
 with p.open('x') as f:json.dump(j,f,indent=2,ensure_ascii=False);f.write('\n')
r=json.loads((BUILD/'BUILD.json').read_text());assert r['result']=='Succeeded' and r['settingsRestoredExact'] and r['server'] and not r.get('error')
entry=Path(r['entrypoint']);assert entry.parent==BUILD and sha(entry)==r['entrypointSha256'] and entry.read_bytes()[:4]==b'\x7fELF'
image=json.loads((R/'tools/s1/runtime-image.arm64.lock.json').read_text())['image_id'];assert subprocess.run(D+['image','inspect',image,'--format','{{.Id}}'],capture_output=True,text=True,check=True).stdout.strip()==image
owner=secrets.token_hex(12);name='devgame-anim73-'+owner
cmd=D+['run','--rm','--init','--sig-proxy=false','--platform','linux/arm64','--name',name,'--label','devgame.anim73.owner='+owner,'--network','none','--user',str(os.getuid())+':'+str(os.getgid()),'--cap-drop','ALL','--security-opt','no-new-privileges','--read-only','--tmpfs','/tmp:rw,nosuid,size=128m','--env','HOME=/tmp/anim73-home','--mount','type=bind,src='+str(BUILD)+',dst=/app,readonly','--mount','type=bind,src='+str(OUT)+',dst=/proof','--entrypoint','/app/'+entry.name,image,'-batchmode','-nographics','--anim73-proof','/proof/PROOF.json','-logFile','/proof/native.log']
new(OUT/'OWNED.json',{'name':name,'owner':owner,'image':image,'entrypointSHA256':sha(entry),'hardDeadlineSeconds':30,'scope':'NO_NETWORK_NO_GAME_NO_DB_DIAGNOSTIC_ONLY'})
began=time.monotonic();timed=False;code=None
with (OUT/'console.log').open('xb') as output:
 try:code=subprocess.run(cmd,stdout=output,stderr=subprocess.STDOUT,timeout=30).returncode
 except subprocess.TimeoutExpired:timed=True
 finally:
  check=subprocess.run(D+['inspect',name,'--format','{{index .Config.Labels "devgame.anim73.owner"}}'],capture_output=True,text=True,timeout=5)
  if check.returncode==0:
   assert check.stdout.strip()==owner,'OWNED_CONTAINER_LABEL_MISMATCH'
   subprocess.run(D+['stop','--time','3',name],capture_output=True,timeout=8,check=True)
result={'exit_code':code,'timed_out':timed,'seconds':time.monotonic()-began,'proofExists':(OUT/'PROOF.json').is_file(),'scope':'API_OBSERVATION_ONLY_NOT_GAME_PASS'};new(OUT/'ROOT-COMPLETE.json',result);print(json.dumps(result))
assert code==0 and not timed and result['proofExists'],'NATIVE_DIAGNOSTIC_FAILED'
