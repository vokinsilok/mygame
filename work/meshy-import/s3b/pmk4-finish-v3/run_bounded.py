"""Runs only the local PMK4 background Blender; terminates this child above 2 GiB."""
import subprocess,time,json,sys
from pathlib import Path
OUT=Path(__file__).resolve().parent
ROOT=OUT.parents[3]
mode=sys.argv[1]
cmd=[str(ROOT/'work/tools/blender-visual/Blender.app/Contents/MacOS/Blender'),'-b','-t','2','--python-exit-code','1','--python',str(OUT/'finish_pmk4.py'),'--',mode]
log=OUT/(mode+'.log');start=time.monotonic();peak=0;stopped=None
with log.open('w') as stream:
 p=subprocess.Popen(cmd,cwd=ROOT,stdout=stream,stderr=subprocess.STDOUT)
 while p.poll() is None:
  rss=subprocess.run(['ps','-o','rss=','-p',str(p.pid)],capture_output=True,text=True).stdout.strip()
  if rss:peak=max(peak,int(rss)*1024)
  if rss and int(rss)*1024>2*1024**3:stopped='RSS exceeded 2 GiB';p.terminate();break
  time.sleep(.4)
 code=p.wait()
(OUT/(mode+'-PROCESS.json')).write_text(json.dumps({'pid':p.pid,'exitCode':code,'elapsedSeconds':time.monotonic()-start,'peakObservedGiB':peak/1024**3,'guardStopped':stopped,'threads':2,'processActive':False},indent=2)+'\n')
print(json.dumps({'mode':mode,'exitCode':code,'peakGiB':peak/1024**3,'stopped':stopped}))
sys.exit(code)
