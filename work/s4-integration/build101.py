#!/usr/bin/env python3
"""Одна согласованная тройка S5; запускать только после actual scene/nav census."""
from pathlib import Path
import argparse,hashlib,json,os,plistlib,re,shutil,struct,subprocess,time

R=Path('/Users/vokinsilok/DevGame'); P=R/'apps/unity/DevGame'
C=R/'work/s3-t3-integration/candidate-101-s5-world'
UNITY=Path('/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity')
READINESS=R/'work/s4-integration/build-inputs/READINESS101.json'
TARGETS={
 'Mac101':('osxuniversal','BuildMacClient','macOS','DevGameS4.app','DevGameS4.app/Contents/MacOS/DevGameS4','StandaloneOSX','client'),
 'Windows77':('win64','BuildWindowsClient','windows',None,'DevGameS4.exe','StandaloneWindows64','client'),
 'LinuxARM64r84':('Linux64','BuildLinuxArm64Server','linux-arm64',None,'DevGameS4Server','StandaloneLinux64','server')}
def sha(p):
 with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def new(name,value):
 with (C/name).open('x') as f:json.dump(value,f,ensure_ascii=False,indent=2);f.write('\n')
def no_editor():
 rows=subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines()
 assert not any(x.endswith(('/Unity.app/Contents/MacOS/Unity','/MacOS/DevGameS4','/DevGameS4Server')) for x in rows),'ACTIVE_EDITOR_OR_S4'
def prune():
 subprocess.run(['python3',str(R/'tools/maintenance/prune-builds.py'),'--keep-candidate','100','--keep-candidate','101','--execute'],check=True)
def inventory(root):
 result={}
 for p in sorted(root.rglob('*')):
  assert not p.is_symlink(),'FROZEN_SYMLINK'
  if p.is_file():result[str(p.relative_to(root))]=sha(p)
 return result
def verify():
 pins=json.loads((C/'source-pins.json').read_text());bad=[p for p,h in pins.items() if not (R/p).is_file() or sha(R/p)!=h]
 assert not bad,('FROZEN_SOURCE_DRIFT',bad[:20]);return pins
def freeze():
 no_editor();assert READINESS.is_file() and not C.exists(),'CENSUS_REQUIRED_OR_CANDIDATE_EXISTS'
 ready=json.loads(READINESS.read_text());assert ready['profile']=='s5.0.0-dev' and ready['networkProtocol']==210 and len(ready['buildScenes'])==2049
 resolution=R/'work/s4-integration/build-inputs/PACKAGE-ROOTS101.json';package_rows=json.loads(resolution.read_text());assert package_rows['readinessSha256']==sha(READINESS),'PACKAGE_ROOT_CENSUS_MISMATCH'
 package_roots={x['assetPath']:Path(x['resolvedPath']) for x in package_rows['packages']}
 assert sha(P/ready['scene'])==ready['sceneSha256'] and sha(P/ready['manifest'])==ready['manifestSha256'] and sha(P/ready['evidence'])==ready['evidenceSha256']
 paths=set()
 def add(p):
  p=Path(p);assert p.is_file();assert p.resolve().is_relative_to(R.resolve()),'INPUT_OUTSIDE_PROJECT';paths.add(p)
  m=Path(str(p)+'.meta')
  if m.is_file():paths.add(m)
 def resolve_input(name):
  if name.startswith('repo:'):return R/name[5:]
  if name.startswith('Packages/') and len(name.split('/'))>2:
   prefix='/'.join(name.split('/')[:2]);assert prefix in package_roots,'UNRESOLVED_PACKAGE_INPUT:'+prefix
   return package_roots[prefix]/name[len(prefix)+1:]
  return P/name
 for p in ready['dependencies']+ready['evidenceInputs']+[ready['scene'],ready['manifest'],ready['evidence'],'Assets/DefaultNetworkPrefabs.asset']:add(resolve_input(p))
 add(resolution)
 add(R/'work/s4-integration/build-inputs/SDK-RESOLVED68.json')
 add(R/'apps/common-server/schema.sql')
 # Resources.Load uses this public CA at runtime; include its exact bytes and .meta in the common freeze.
 add(P/'Assets/DevGame/S2/Resources/DevGameS2CA.txt')
 # Unity компилирует исходники независимо от reachability сцен; cache/bin/obj здесь не читаются.
 for root in (P/'Assets',R/'packages'):
  for directory,dirs,files in os.walk(root):
   dirs[:]=[d for d in dirs if d not in {'Library','bin','obj','vendor','node_modules','.git'}]
   for name in files:
    if Path(name).suffix in {'.cs','.asmdef','.asmref','.shader','.cginc','.hlsl'}:add(Path(directory)/name)
 for folder in ('ProjectSettings','Packages'):
  for p in (P/folder).iterdir():
   if p.is_file():add(p)
 # Профиль доставки и общий protocol compatibility входят в ту же опубликованную пару.
 for root in (R/'contracts/platform',R/'apps/common-server',R/'apps/launcher'):
  if not root.is_dir():continue
  for directory,dirs,files in os.walk(root):
   dirs[:]=[d for d in dirs if d not in {'bin','obj','Builds','publish','node_modules','.git'}]
   for name in files:
    if Path(name).suffix in {'.cs','.csproj','.props','.targets'}:add(Path(directory)/name)
 pins={str(p.relative_to(R)):sha(p) for p in sorted(paths)}
 prune();C.mkdir();(C/'FrozenBuilds').mkdir();shutil.copyfile(READINESS,C/'READINESS.json');new('source-pins.json',pins)
 new('FREEZE.json',{'schema':'devgame-s4-source-freeze-v1','source_sha256':sha(C/'source-pins.json'),'files':len(pins),'readiness_sha256':sha(C/'READINESS.json'),'world_manifest_sha256':ready['manifestSha256'],'candidate':101,'status':'inputs frozen; no runtime/game PASS'})
 print(json.dumps({'candidate':101,'frozen_sources':len(pins),'source':sha(C/'source-pins.json')}),flush=True)
def trim_compiler(root,label):
 removed=[]
 for child in list(root.iterdir()):
  if child.is_dir() and ('BackUpThisFolder_ButDontShipItWithYourGame' in child.name or child.name.endswith('_BurstDebugInformation_DoNotShip')):
   assert not child.is_symlink()
   for p in child.rglob('*'):
    assert not p.is_symlink()
    if p.is_file() and p.suffix.lower() in {'.json','.meta'}:
     dest=C/'retired-metadata'/label/child.name/p.relative_to(child);dest.parent.mkdir(parents=True,exist_ok=True);assert not dest.exists();shutil.copyfile(p,dest);assert sha(p)==sha(dest)
   removed.append(str(child.relative_to(P)));shutil.rmtree(child)
 return removed
def build(label,attempt=1):
 no_editor();pins=verify();prune();target,method,folder,app,entry,marker_target,role=TARGETS[label]
 evidence=label+(('-r'+str(attempt)) if attempt>1 else '')
 out=P/'Builds/S4'/folder;dest=C/'FrozenBuilds'/label;log=C/(evidence+'-Editor.log');assert not dest.exists() and not log.exists(),'BUILD_REFUSE_OVERWRITE'
 assert not out.exists(),'UNREVIEWED_ACTIVE_BUILD_OUTPUT'
 args=[str(UNITY),'-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(P),'-buildTarget',target]
 if role=='server':args+=['-standaloneBuildSubtarget','Server']
 args+=['-executeMethod','DevGame.S4.Editor.S4Builder.'+method,'-logFile',str(log)]
 env={k:v for k,v in os.environ.items() if not k.startswith(('DEVGAME_','UNITY_'))};began=time.monotonic();timedout=False
 with (C/(evidence+'-console.log')).open('xb') as console:
  child=subprocess.Popen(args,stdout=console,stderr=subprocess.STDOUT,env=env)
  inhibitor=subprocess.Popen(['/usr/bin/caffeinate','-i','-w',str(child.pid)],stdout=subprocess.DEVNULL,stderr=subprocess.DEVNULL)
  new('owned-'+evidence+'.json',{'pid':child.pid,'args':args,'deadline_seconds':2400,'started_unix':time.time(),'idle_sleep_inhibitor_pid':inhibitor.pid,'inhibitor_scope':'only while this Editor PID exists; no display/auth/power setting changes'});print(json.dumps({'build':label,'pid':child.pid,'state':'RUNNING'}),flush=True)
  try:code=child.wait(timeout=2400)
  except subprocess.TimeoutExpired:
   timedout=True;child.terminate()
   try:code=child.wait(timeout=20)
   except subprocess.TimeoutExpired:child.kill();code=child.wait()
  try:inhibitor.wait(timeout=5)
  except subprocess.TimeoutExpired:inhibitor.terminate();inhibitor.wait(timeout=5)
 drift=[]
 try:verify()
 except AssertionError as e:drift=[str(e)]
 stage={'build':label,'exit_code':code,'timed_out':timedout,'elapsed_seconds':time.monotonic()-began,'source_files':len(pins),'sources_unchanged':not drift,'source_drift':drift,'log_sha256':sha(log)}
 stage['attempt']=attempt
 new('build-'+evidence+'.json',stage);print(json.dumps(stage),flush=True);assert code==0 and not drift,'BUILD_OR_SOURCE_FAILED'
 if attempt>1:new('build-'+label+'.json',stage)
 removed=trim_compiler(out,label);marker=json.loads((out/'s4-build.json').read_text());ready=json.loads((C/'READINESS.json').read_text())
 assert marker['profile_revision']=='s5.0.0-dev' and marker['network_protocol']==210 and marker['target']==marker_target and marker['role']==role and marker['world_manifest_sha256']==ready['manifestSha256']
 assert marker['entrypoint_sha256']==sha(out/entry)
 # Move вместо лишней полной копии: в active Build output остаётся только пустой родитель.
 shutil.move(out,dest);files=inventory(dest);assert files
 row={'path':str(dest),'files':files,'full_file_count':len(files),'executable':entry,'executable_sha256':sha(dest/entry),'marker':marker,'marker_sha256':sha(dest/'s4-build.json'),'compiler_outputs_removed':removed}
 if app:
  with (dest/app/'Contents/Info.plist').open('rb') as f:info=plistlib.load(f)
  assert info['CFBundleIdentifier']=='com.devgame.s4' and info['CFBundleShortVersionString']=='5.0.0'
  with (dest/entry).open('rb') as f:h=f.read(4097)
  assert h[:4]==bytes.fromhex('cafebabe');count=struct.unpack_from('>I',h,4)[0];assert {struct.unpack_from('>I',h,8+i*20)[0] for i in range(count)}=={0x01000007,0x0100000c};row['architectures']=['x86_64','arm64']
 if role=='server':
  with (dest/entry).open('rb') as f:h=f.read(20)
  assert h[:4]==b'\x7fELF' and h[18:20]==bytes([183,0]);row['game_assembly_sha256']=sha(dest/'GameAssembly.so')
 new('frozen-'+label+'.json',row);verify();prune();print(json.dumps({'frozen':label,'runtime_files':len(files)}),flush=True)
def finish():
 no_editor();verify();rows={label:json.loads((C/('frozen-'+label+'.json')).read_text()) for label in TARGETS}
 for label,row in rows.items():assert inventory(Path(row['path']))==row['files'],label
 new('FROZEN_BUILD_HASHES.json',{'schema':'devgame-s4-frozen-builds-v1','candidate':101,'profile':'s5.0.0-dev','network_protocol':210,'source_flat_pins_sha256':sha(C/'source-pins.json'),'builds':rows,'runtime_only':True,'native_runtime_verified':False})
 new('compile-witness.json',{'candidate':101,'all_three_compiled_from_same_sources':True,'source_flat_pins_sha256':sha(C/'source-pins.json'),'build_manifest_sha256':sha(C/'FROZEN_BUILD_HASHES.json'),'runtime_game_T4_verified':False})
 prune();print(json.dumps({'status':'S5_TRIPLE_COMPILED_FROZEN_NOT_GAME_PASS','freeze':sha(C/'FROZEN_BUILD_HASHES.json'),'witness':sha(C/'compile-witness.json')}),flush=True)
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('phase',choices=['freeze',*TARGETS,'finish']);p.add_argument('--attempt',type=int,default=1);a=p.parse_args();assert 1<=a.attempt<=9
 if a.phase=='freeze':freeze()
 elif a.phase=='finish':finish()
 else:build(a.phase,a.attempt)
