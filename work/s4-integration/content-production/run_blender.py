"""One visible bounded authoring worker; never launches Unity or services."""
import subprocess, time, os, signal, sys, json
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
HERE=Path(__file__).resolve().parent
EXE=ROOT/'work/tools/blender-visual/Blender.app/Contents/MacOS/Blender'
SCRIPT=Path(os.environ.get('DG_CONTENT_SCRIPT',str(ROOT/'assets-source/s4/actors-and-vehicles/create_content.py')))
tag=os.environ.get('DG_CONTENT_RUN_LABEL','blender-production')
log=HERE/(tag+'.log')
env=dict(os.environ,OMP_NUM_THREADS='2',OPENBLAS_NUM_THREADS='2',VECLIB_MAXIMUM_THREADS='2')
start=time.monotonic();peak=0;reason='completed'
with log.open('w') as output:
    p=subprocess.Popen([str(EXE),'--background','--factory-startup','--threads','2','--python-exit-code','1','--python',str(SCRIPT),'--',*sys.argv[1:]],cwd=ROOT,env=env,stdout=output,stderr=subprocess.STDOUT,start_new_session=True)
    (HERE/'process.json').write_text(json.dumps({'pid':p.pid,'threads':2,'rss_limit_mib':4096,'deadline_seconds':1200,'models':sys.argv[1:] or 'all25'},indent=2))
    while p.poll() is None:
        try:
            rss=int(subprocess.check_output(['ps','-o','rss=','-p',str(p.pid)],text=True).strip() or 0);peak=max(peak,rss)
        except (subprocess.CalledProcessError,ValueError):rss=0
        if rss>4096*1024 or time.monotonic()-start>1200:
            reason='rss_limit' if rss>4096*1024 else 'deadline';os.killpg(p.pid,signal.SIGTERM)
            try:p.wait(timeout=15)
            except subprocess.TimeoutExpired:os.killpg(p.pid,signal.SIGKILL)
            break
        time.sleep(2)
    code=p.wait()
proof={'exit_code':code,'reason':reason,'elapsed_seconds':round(time.monotonic()-start,2),'peak_rss_mib':round(peak/1024,1),'threads':2,'log':str(log)}
(HERE/(tag+'-proof.json')).write_text(json.dumps(proof,indent=2)+'\n')
(HERE/'run-proof.json').write_text(json.dumps(proof,indent=2)+'\n')
print(json.dumps(proof));sys.exit(code or (1 if reason!='completed' else 0))
