from pathlib import Path
import json,hashlib,subprocess,time,os
R=Path('/Users/vokinsilok/DevGame');D=Path(__file__).parent;A=R/'apps/common-server';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,v):
 fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
 with os.fdopen(fd,'w') as f:json.dump(v,f,ensure_ascii=False,indent=2);f.write('\n')
pins=json.loads((D/'source-pins.json').read_text());approval=json.loads((D/'applied-source-review.json').read_text());assert approval['independent_source_review_accepted'] is True and approval['product_manifest_sha256']=='29952e00742c994a8f70234cf72b65eb3b98347e7fcbdb4a8c9ae5eb61b5fffe';assert sha(R/'work/s3-t3-common-rate-staged/product/manifest-v2-alias-classification.json')==approval['product_manifest_sha256'];assert all(sha(R/p)==h for p,h in pins.items())
u=json.loads((R/'work/s3-t3-integration/candidate-40-arrival-restore/source-pins.json').read_text());assert len(u)==587 and all(sha(R/p)==h for p,h in u.items())
start=time.monotonic();q=subprocess.run(['/Users/vokinsilok/.dotnet/dotnet','build',str(A/'CommonServer.csproj'),'-c','Release','--no-restore','--nologo'],capture_output=True,timeout=180);assert len(q.stdout)+len(q.stderr)<=1048576
log=D/'common-build.log';fd=os.open(log,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
with os.fdopen(fd,'wb') as f:f.write(q.stdout+q.stderr)
assert all(sha(R/p)==h for p,h in pins.items()) and all(sha(R/p)==h for p,h in u.items())
save(D/'build-result.json',{'exit_code':q.returncode,'elapsed_seconds':time.monotonic()-start,'source6_exact_after':True,'unity_source587_exact_after':True,'source_manifest_sha256':sha(D/'source-pins.json'),'build_log_sha256':sha(log),'source_review_accepted':True})
assert q.returncode==0,'COMMON_BUILD_FAILED_RETAINED'
src=A/'bin/Release/net10.0';dest=D/'FrozenBundle';assert not dest.exists();subprocess.run(['/bin/cp','-cR',str(src),str(dest)],check=True,timeout=30)
files={str(p.relative_to(dest)):sha(p) for p in dest.rglob('*') if p.is_file()};assert len(files)==9 and files=={str(p.relative_to(src)):sha(p) for p in src.rglob('*') if p.is_file()}
manifest={'purpose':'devgame-common-s3-rate-alias-stamina-r2','profile':'s3.0.0-dev','protocol':'s1-v1','source_manifest':{'path':str(D/'source-pins.json'),'sha256':sha(D/'source-pins.json')},'source_files':pins,'product_source_manifest_sha256':approval['product_manifest_sha256'],'bundle_path':str(dest),'files':files,'full_file_count':len(files),'entrypoint':'CommonServer.dll','dll_sha256':files['CommonServer.dll'],'active_bundle_path':str(src),'build_exit_code':0,'source_and_unity587_exact_after':True,'source_review_accepted':True,'runtime_tested':False,'credentials_limit_preserved':120,'per_validated_account_limit':120,'coarse_ip_limit':1024,'trusted_world_limit':4096,'window_seconds':60,'max_stamina':125,'previous_bundle_preserved':str(D.parent/'Root-common-build-r1/BeforeActiveBundle')}
save(D/'FROZEN_COMMON_HASHES.json',manifest);print(json.dumps({'exit_code':0,'files':len(files),'DLL_SHA256':files['CommonServer.dll'],'MANIFEST_SHA256':sha(D/'FROZEN_COMMON_HASHES.json'),'elapsed_seconds':time.monotonic()-start}))
