"""Root: повторное использование закреплённого production decoder, без SQL и сборки."""
from pathlib import Path
import hashlib,json,os,subprocess,sys,time

R=Path('/Users/vokinsilok/DevGame')
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def save(p,raw):
    fd=os.open(p,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write(raw)

assert len(sys.argv)==2
out=Path(sys.argv[1]);assert out.is_absolute() and out.parent.name=='private'
stand=out.parent.parent;assert stand.parent==R/'work/s3-t3-stand/stands' and stand.name in ('t3-load-meshy-r1','t3-soak-meshy-r1')
assert not any(p.is_symlink() for p in (out,*out.parents))
c=json.loads((stand/'private/config.json').read_bytes());pop=stand/'private/population.json'
assert c['root']==str(R) and c['purpose']=='devgame-s3-qa-v1' and c['run']==stand.name and c['ready'] is True
proof=R/'work/s3-t3-load/fresh-baseline-decoder-staged/root-compile-proof.json'
assert sha(proof)=='4dc96ef7e51d393f8601b2a81003f0150ca031a08cf9b7ef00477efcfc2517ff'
v=json.loads(proof.read_bytes());cache=Path(v['cache_root']);pins=v['full_cache_files']
assert len(pins)==13 and all(not (cache/k).is_symlink() and sha(cache/k)==h for k,h in pins.items())
raw=(out/'decoder-input.json').read_bytes();assert len(raw)<=2097152
args=['/Users/vokinsilok/.dotnet/dotnet',str(cache/'FreshBaselineDecoder.dll'),'--run',stand.name,'--expected-run-id',c['run_id'],'--expected-server',c['server'],'--population-sha256',sha(pop)]
started=time.monotonic();q=subprocess.run(args,input=raw,capture_output=True,timeout=30)
assert len(q.stdout)<=2097152 and len(q.stderr)<=65536
dest=out/'decoded-current-baseline.json';save(dest,q.stdout) # До последующих Root assertions.
a={'purpose':'ROOT_ACTUAL_PRODUCTION_OFFLINE_DECODE50','coordinator_source_sha256':sha(Path(__file__)),'compile_proof_sha256':sha(proof),'cache13_exact_before':True,'cache13_exact_after':all(sha(cache/k)==h for k,h in pins.items()),'input_sha256':sha(out/'decoder-input.json'),'output_sha256':sha(dest),'exit_code':q.returncode,'elapsed_seconds':time.monotonic()-started,'stdout_bytes':len(q.stdout),'stderr_bytes':len(q.stderr),'SQL_executed_by_decoder':False}
save(out/'Root-decoder-invocation.json',(json.dumps(a,indent=2)+'\n').encode())
print(json.dumps(a));assert q.returncode==0 and a['cache13_exact_after']
