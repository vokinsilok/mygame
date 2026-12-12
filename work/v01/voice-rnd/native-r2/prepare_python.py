"""Готовит только собственный venv из проверенных native wheels."""
from __future__ import annotations
import hashlib,json,subprocess,zipfile
from pathlib import Path
ROOT=Path(__file__).resolve().parent

def main() -> None:
    items=json.loads((ROOT.parent/'r1b/NATIVE_WHEELS.json').read_text());report=[]
    for item in items:
        a=item['artifacts'][0];wheel=ROOT/'wheelhouse'/a['filename'];assert hashlib.sha256(wheel.read_bytes()).hexdigest()==a['sha256']
        files=list((ROOT/'evidence/wheel-licenses'/item['package']).glob('*'));assert files
        report.append({'package':item['package'],'license_files':[str(f.relative_to(ROOT)) for f in files],'license_sha256':[hashlib.sha256(f.read_bytes()).hexdigest() for f in files],'local_rnd_only':True})
        with zipfile.ZipFile(wheel) as z:
            for name in z.namelist():
                if name.endswith('.dylib'):
                    target=ROOT/'evidence/native-inspect'/Path(name).name;target.parent.mkdir(exist_ok=True);target.write_bytes(z.read(name))
                    with (target.with_suffix('.otool.txt')).open('w') as out:subprocess.run(['/usr/bin/otool','-L',str(target)],stdout=out,stderr=subprocess.STDOUT,check=True)
    (ROOT/'evidence/wheel-license-audit.json').write_text(json.dumps(report,indent=2)+'\n')
    subprocess.run(['/opt/homebrew/bin/python3.12','-m','venv',str(ROOT/'venv')],check=True)
    requirements='\n'.join(str(ROOT/'wheelhouse'/d['artifacts'][0]['filename'])+' --hash=sha256:'+d['artifacts'][0]['sha256'] for d in items)+'\n';(ROOT/'requirements.lock').write_text(requirements)
    py=str(ROOT/'venv/bin/python')
    subprocess.run([py,'-m','pip','install','--no-index','--no-deps','--require-hashes','--only-binary=:all:','-r',str(ROOT/'requirements.lock')],check=True)
    for label,cmd in [('pip-check',[py,'-m','pip','check']),('pip-freeze',[py,'-m','pip','freeze']),('rtc-smoke',[py,'-c','from livekit import rtc; print("RTC_IMPORT_OK"); print(rtc.AudioSource); print(rtc.AudioStream)'])]:
        with (ROOT/'evidence'/f'{label}.txt').open('w') as out:r=subprocess.run(cmd,stdout=out,stderr=subprocess.STDOUT)
        if r.returncode:raise SystemExit(label+' failed')
if __name__=='__main__':main()
