"""Ограничивает только собственную группу процессов и сохраняет измерения."""
from __future__ import annotations
import json,os,signal,subprocess,sys,time
from pathlib import Path
ROOT=Path(__file__).resolve().parent

def run(label: str, timeout: float, command: list[str]) -> int:
    start=json.loads((ROOT/'START.json').read_text())['start_epoch']
    deadline=min(start+3600,time.time()+timeout)
    path=ROOT/'evidence'/f'{label}.log'
    with path.open('w') as log, (ROOT/'evidence'/f'{label}.resources.jsonl').open('w') as metrics:
        proc=subprocess.Popen(command,stdout=log,stderr=subprocess.STDOUT,start_new_session=True)
        reason='exited'; peak_rss=0; peak_cpu=0.; peak_disk=0
        while proc.poll() is None:
            rows=subprocess.check_output(['/bin/ps','-axo','pid=,pgid=,rss=,%cpu='],text=True)
            rss=0;cpu=0.;pids=[]
            for row in rows.splitlines():
                fields=row.split()
                if len(fields)==4 and int(fields[1])==proc.pid:
                    pids.append(int(fields[0]));rss+=int(fields[2])*1024;cpu+=float(fields[3])
            disk=int(subprocess.check_output(['/usr/bin/du','-sk',str(ROOT)],text=True).split()[0])*1024
            peak_rss=max(peak_rss,rss);peak_cpu=max(peak_cpu,cpu);peak_disk=max(peak_disk,disk)
            metrics.write(json.dumps({'epoch':time.time(),'monotonic_ns':time.monotonic_ns(),'pids':pids,'rss_bytes':rss,'cpu_percent':cpu,'disk_bytes':disk})+'\n');metrics.flush()
            if rss>4*1024**3:reason='rss_limit'
            elif disk>6*1024**3:reason='disk_limit'
            elif time.time()>deadline:reason='deadline'
            if reason!='exited':
                os.killpg(proc.pid,signal.SIGTERM)
                try:proc.wait(timeout=10)
                except subprocess.TimeoutExpired:os.killpg(proc.pid,signal.SIGKILL);proc.wait()
                break
            time.sleep(1)
        code=proc.wait()
    summary={'label':label,'returncode':code,'reason':reason,'peak_rss_bytes':peak_rss,'peak_cpu_percent':peak_cpu,'peak_disk_bytes':peak_disk,'elapsed_total_seconds':time.time()-start}
    (ROOT/'evidence'/f'{label}.summary.json').write_text(json.dumps(summary,indent=2)+'\n')
    print(json.dumps(summary),flush=True)
    return code if reason=='exited' else 124
if __name__=='__main__':sys.exit(run(sys.argv[1],float(sys.argv[2]),sys.argv[3:]))
