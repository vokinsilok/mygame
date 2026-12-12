"""Загрузка выбранных публичных карт с проверкой опубликованных размера и MD5."""
from pathlib import Path
import concurrent.futures
import hashlib
import json
import subprocess

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
plan = json.loads((HERE/'material-download-1k-plan.json').read_text())
def fetch(row):
    dest = ROOT / row['path']
    assert row['url'].startswith('https://dl.polyhaven.org/file/ph-assets/Textures/')
    def matches(p):
        return p.is_file() and p.stat().st_size == row['bytes'] and hashlib.md5(p.read_bytes()).hexdigest() == row['md5']
    result = dict(row)
    if not matches(dest):
        temp = dest.with_suffix(dest.suffix+'.download')
        try:
            r = subprocess.run(['/usr/bin/curl','--ipv4','--http1.1','--fail','--silent','--show-error',
                '--location','--connect-timeout','5','--max-time','120',row['url'],'-o',str(temp)],
                capture_output=True,text=True,timeout=125)
            result.update(exit_code=r.returncode,error=r.stderr[:200])
            if r.returncode == 0 and matches(temp):
                temp.replace(dest)
        except subprocess.TimeoutExpired:
            result.update(exit_code=None,error='DOWNLOAD_PROCESS_DEADLINE')
        finally:
            temp.unlink(missing_ok=True)
    ok = matches(dest)
    result.update(status='VERIFIED' if ok else 'NOT_DOWNLOADED',
                  sha256=hashlib.sha256(dest.read_bytes()).hexdigest() if ok else None)
    (HERE/(row['asset']+'-'+row['channel']+'-1k-result.json')).write_text(json.dumps(result,indent=2)+'\n')
    print(row['asset'],row['channel'],result['status'],flush=True)
    return result
with concurrent.futures.ThreadPoolExecutor(max_workers=2) as pool:
    results=list(pool.map(fetch,plan))
(HERE/'material-download-1k-results.json').write_text(json.dumps(results,indent=2)+'\n')
