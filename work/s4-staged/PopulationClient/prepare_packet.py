from pathlib import Path
import hashlib,json,difflib,uuid
ROOT=Path(__file__).resolve().parents[3]; HERE=Path(__file__).resolve().parent
BASE=ROOT/'work/s4-staged/composed/source-03/source-overlay'
def sha(b):return hashlib.sha256(b).hexdigest()
def apply(text,patch,target):
 lines=text.splitlines(True);out=[];pos=0;active=False
 for line in patch.splitlines(True):
  if line.startswith('--- a/'):
   active=line.rstrip()=='--- a/'+target;continue
  if not active or line.startswith('+++'):continue
  if line.startswith('@@'):
   import re
   start=int(re.match(r'@@ -(\d+)',line).group(1))-1
   out+=lines[pos:start];pos=start
  elif line.startswith(' '):
   assert lines[pos]==line[1:],(target,pos);out.append(lines[pos]);pos+=1
  elif line.startswith('-'):assert lines[pos]==line[1:],(target,pos);pos+=1
  elif line.startswith('+'):out.append(line[1:])
 out+=lines[pos:];return ''.join(out)
origins={}
for name in ['S4PopulationReplica','S4PopulationCommandsServer','S4PopulationHostServer']:
 area='Runtime' if name.endswith('Replica') else 'Server';p=f'apps/unity/DevGame/Assets/DevGame/S1/{area}/{name}.cs';origins[p]=('S4_POPULATION_HOST_1',ROOT/'work/s4-staged/PopulationHost/source'/p,False)
p='apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs';origins[p]=('S4_POPULATION_HOST_1',ROOT/'work/s4-staged/PopulationHost/proposed'/p,False)
for p in ['apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs','apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Hud.cs','apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs']:
 origins[p]=('S4_VEHICLE_CLIENT_1',BASE/p if (BASE/p).exists() else ROOT/p,True)
p='apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Player.cs';origins[p]=('S4_SOURCE_03',BASE/p,False)
if not (HERE/'BASELINE_ORIGINS.json').exists():
 records=[]
 for p,(parent,origin,vehicle) in origins.items():
  b=origin.read_bytes()
  if p.endswith('S3Hud.cs'):assert sha(b)=='82111810f73bbde1ef823d5b32b0b8a7eeee02270260288bcf13ebde0b8b9f4a'
  if vehicle:b=apply(b.decode(),(ROOT/'work/s4-staged/VehicleClient/integration.patch').read_text(),p).encode()
  dest=HERE/'baselines'/p;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(b)
  meta=Path(str(origin)+'.meta')
  if not meta.exists():meta=ROOT/(p+'.meta')
  assert meta.exists(),str(meta)
  Path(str(dest)+'.meta').write_bytes(meta.read_bytes())
  proposed=HERE/'proposed'/p;proposed.parent.mkdir(parents=True,exist_ok=True);proposed.write_bytes(b)
  records.append(dict(path=p,parent=parent,origin=str(origin.relative_to(ROOT)),vehicle_patch=vehicle,before_sha256=sha(b),meta_sha256=sha(meta.read_bytes())))
 (HERE/'BASELINE_ORIGINS.json').write_text(json.dumps(records,ensure_ascii=False,indent=2)+'\n')
if __name__=='__main__':
 records=json.loads((HERE/'BASELINE_ORIGINS.json').read_text());targets=[];patch=''
 for r in records:
  p=r['path'];b=(HERE/'baselines'/p).read_bytes();a=(HERE/'proposed'/p).read_bytes();assert sha(b)==r['before_sha256']
  parent_manifests={'S4_POPULATION_HOST_1':'40e32d6f017acaf091775c7e85813c4f806396fae4ac95ceceac85e65ced42dd','S4_VEHICLE_CLIENT_1':sha((ROOT/'work/s4-staged/VehicleClient/MANIFEST.json').read_bytes()),'S4_SOURCE_03':'5f410462120670f13653de8e6cd35d858d772aa19be3c4470b8ec9aab4f19213'}
  targets.append(dict(r,parent_manifest_sha256=parent_manifests[r['parent']],baseline_file='baselines/'+p,proposed_file='proposed/'+p,after_sha256=sha(a)))
  patch+=''.join(difflib.unified_diff(b.decode().splitlines(True),a.decode().splitlines(True),fromfile='a/'+p,tofile='b/'+p))
 (HERE/'integration.patch').write_text(patch)
 (HERE/'COMPOSE_BASELINES.json').write_text(json.dumps(dict(format='devgame-s4-source-patch-v1',applied=False,parent='per-target',targets=targets),ensure_ascii=False,indent=2)+'\n')
 mapping={}
 for p in sorted((HERE/'source').rglob('*.cs')):
  t=p.relative_to(HERE/'source').as_posix();m=Path(str(p)+'.meta')
  if not m.exists():m.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid5(uuid.NAMESPACE_URL,'devgame-s4-population-client/'+t).hex+'\nMonoImporter:\n  externalObjects: {}\n  serializedVersion: 2\n  defaultReferences: []\n  executionOrder: 0\n  icon: {instanceID: 0}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n')
  mapping[str(p.relative_to(HERE))]=t;mapping[str(m.relative_to(HERE))]=t+'.meta'
 manifest=dict(format='devgame-s4-population-client-v1',mode='source-only',parent_population_host_manifest_sha256='40e32d6f017acaf091775c7e85813c4f806396fae4ac95ceceac85e65ced42dd',written=True,compiled=False,tested=False,game_verified=False,independent_review=False,active_applied=False,copy_mapping=mapping,outputs={str(p.relative_to(HERE)):sha(p.read_bytes()) for p in sorted(HERE.rglob('*')) if p.is_file() and p.name!='MANIFEST.json'})
 (HERE/'MANIFEST.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
 print('Сохранены собственные frozen baselines и source-only пакет; active не менялся.')
