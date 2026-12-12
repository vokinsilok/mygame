"""Retire только actual owned диагностический linker после завершения native прогона."""
from pathlib import Path
import argparse,hashlib,json,re,subprocess
S=Path(__file__).resolve().parent;B=S.parent;R=S.parents[3];P=R/'apps/unity/DevGame'
p=argparse.ArgumentParser();p.add_argument('--attempt',default='actual-003',choices=['actual-003']);p.add_argument('--execute',action='store_true');a=p.parse_args();assert re.fullmatch(r'actual-\d{3}',a.attempt)
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
packet=json.loads((S/'PINS.json').read_text())
for n,h in packet['helpersSha256'].items():assert sha(S/n)==h,'HELPER_PIN'
assert not any(line.strip().endswith('/Unity.app/Contents/MacOS/Unity') for line in subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()),'EDITOR_ACTIVE'
build=json.loads((B/'production'/f'{a.attempt}-linux-arm64/BUILD.json').read_text())
folder=P/'Assets/DevGame/S4/Diagnostics/vehicle-motor-078-r3';files=[(folder/'link.xml',build['linkXmlSha256']),(folder/'link.xml.meta',build['linkXmlMetaSha256'])]
for f,h in files:assert f.is_file() and sha(f)==h,'OWNED_LINKER_EXACT'
evidence=B/'production'/f'{a.attempt}-retired-linker';assert not evidence.exists(),'CREATE_ONLY_RETIREMENT_EVIDENCE'
print(json.dumps({'checkedOwnedFiles':2,'executed':a.execute,'productBuildMustFollowRetirement':True}))
if a.execute:
 evidence.mkdir(exist_ok=False);rows=[]
 for f,h in files:
  dst=evidence/f.name
  with dst.open('xb') as out:out.write(f.read_bytes())
  assert sha(dst)==h;rows.append({'source':str(f.relative_to(R)),'evidence':str(dst.relative_to(R)),'sha256':h})
 # Только оба исходных exact-owned файла; сцены, census, FAIL, остальные sources не трогаются.
 for f,h in files:assert sha(f)==h;f.unlink()
 with (evidence/'RETIRED.json').open('x') as out:json.dump({'schema':'devgame-vehicle78-linker-retirement-v1','files':rows,'allOwnedOriginalsAbsent':all(not f.exists() for f,h in files),'gamePass':False},out,indent=2);out.write('\n')
