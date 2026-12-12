from pathlib import Path
import hashlib,json,os,subprocess,time
R=Path('/Users/vokinsilok/DevGame');H=Path(__file__).resolve().parent;S=H.parent;P=R/'apps/unity/DevGame';Q=P/'Assets/DevGame/S1/Server/S3QaWeaponFault.cs';A=P/'Builds/S1/linux-arm64';B=P/'Builds/S1/.linux-arm64-canonical18-held';F=H/'FrozenBuilds/LinuxARM64shape20'
def sha(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def inv(p):
 assert not any(x.is_symlink() for x in p.rglob('*'))
 return {str(x.relative_to(p)):sha(x) for x in sorted(p.rglob('*')) if x.is_file()}
def save(name,d):
 with (H/name).open('x') as f:json.dump(d,f,ensure_ascii=False,indent=2);f.write('\n')
sources=json.loads((R/'work/s3-t3-integration/candidate-33-remote-equipment/source-pins.json').read_text());builds=json.loads((R/'work/s3-t3-integration/candidate-33-remote-equipment/FROZEN_BUILD_HASHES.json').read_text());m=json.loads((S/'manifest.json').read_text());before=(S/'before/apps/unity/DevGame/Assets/DevGame/S1/Server/S3QaWeaponFault.cs').read_bytes();after=(S/'after/apps/unity/DevGame/Assets/DevGame/S1/Server/S3QaWeaponFault.cs').read_bytes()
def verify():assert len(sources)==459 and all(sha(R/p)==v for p,v in sources.items())
assert sha(Q)=='cc7bef2fac7743a70fa3c8c8a749a72b893af2c9f929689deb3983a2a3cdf802' and hashlib.sha256(after).hexdigest()=='6a68f7a2d93ef72f0dff4bd2946858ba275fd4f8f157e006afd5b4473179807c';assert str(Q.relative_to(R)) not in sources;verify();assert inv(A)==builds['builds']['LinuxARM64r18']['files'];assert not B.exists() and not F.exists();F.parent.mkdir(exist_ok=True)
ps=subprocess.run(['ps','-axo','comm='],capture_output=True,text=True,check=True).stdout.splitlines();assert not any(x.endswith('/Unity.app/Contents/MacOS/Unity') or x.endswith('/MacOS/DevGameS3') for x in ps)
assert not subprocess.run(['docker','ps','--filter','label=devgame.s3.run=4ecfdf74f82b4ea8aef81413cc001ef4','--format','{{.ID}}'],capture_output=True,text=True,check=True).stdout.strip()
save('decision-before.json',{'purpose':'TEMPORARY_NO_FIRE_SHAPE_QUERY_BUILD_NOT_CANONICAL_PERFORMANCE','Root_explicit_build_only_decision':True,'new_fire_authorized':False,'source459_exact':True,'old_canonical18_inventory_exact':True,'active_QA_overlay_before_sha256':sha(Q),'overlay_after_sha256':hashlib.sha256(after).hexdigest(),'original_build_restoration_required':True,'client_Mac33_and_QA9_unchanged':True,'editor_timeout_seconds':900})
os.rename(A,B);Q.write_bytes(after);began=time.monotonic();result=None
try:
 log=H/'LinuxARM64shape20-Editor.log';args=['/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity','-batchmode','-nographics','-quit','-job-worker-count','2','-projectPath',str(P),'-buildTarget','Linux64','-standaloneBuildSubtarget','Server','-executeMethod','DevGame.S1.Editor.S3Builder.BuildLinuxArm64Server','-logFile',str(log)]
 result=subprocess.run(args,timeout=900,capture_output=True,text=True);verify();assert sha(Q)==hashlib.sha256(after).hexdigest();save('compile-result.json',{'exit_code':result.returncode,'elapsed_seconds':time.monotonic()-began,'source459_exact':True,'QA_overlay_sha256':sha(Q),'log_sha256':sha(log),'temporary_diagnostic_only':True});assert result.returncode==0
 assert A.is_dir();os.rename(A,F);files=inv(F);marker=json.loads((F/'s3-build.json').read_text());assert marker['role']=='server' and marker['network_protocol']==204 and marker['profile_revision']=='s3.0.0-dev';assert 900<=len(files)<=1200
 save('server-bundle.json',{'profile':'s3.0.0-dev','protocol':204,'kind':'TEMPORARY_NO_FIRE_SHAPE_QUERY_NOT_CANONICAL_LOAD_IMAGE','build_key':'LinuxARM64shape20','path':str(F),'source_flat_pins_sha256':sha(R/'work/s3-t3-integration/candidate-33-remote-equipment/source-pins.json'),'outside459_QA_overlay_sha256':hashlib.sha256(after).hexdigest(),'files':files,'full_file_count':len(files),'game_assembly_sha256':sha(F/'GameAssembly.so'),'executable_sha256':sha(F/'DevGameS1Server'),'actual_compile_exit_code':0,'new_fire_authorized':False})
 print(json.dumps({'temporary_build':'LinuxARM64shape20','exit_code':0,'files':len(files),'GA':sha(F/'GameAssembly.so'),'elapsed':time.monotonic()-began}),flush=True)
finally:
 Q.write_bytes(before)
 if A.exists():os.rename(A,H/'failed-output')
 if B.exists():os.rename(B,A)
 verify();assert inv(A)==builds['builds']['LinuxARM64r18']['files'] and sha(Q)=='cc7bef2fac7743a70fa3c8c8a749a72b893af2c9f929689deb3983a2a3cdf802'
 save('restoration.json',{'status':'ACTIVE_QA_SOURCE_AND_CANONICAL18_FULL_BUILD_RESTORED','source459_exact':True,'QA_source_preimage_restored':True,'canonical18_all956_files_exact':True,'temporary_build_exists':F.exists()});print('ACTIVE_SOURCE_AND_CANONICAL18_RESTORED',flush=True)
