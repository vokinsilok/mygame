"""Скачивает закреплённые Go modules без исполнения внешних генераторов."""
from __future__ import annotations
import subprocess,json,hashlib
from go_env import ROOT,build_env

def main() -> None:
    src=ROOT/'src';e=ROOT/'evidence';env=build_env();go=str(ROOT/'toolchain/go/bin/go')
    before={n:hashlib.sha256((src/n).read_bytes()).hexdigest() for n in ['go.mod','go.sum']}
    pinned=json.loads((ROOT.parent/'r1b/SOURCES.json').read_text())
    for n,h in before.items():assert h==next(x['sha256'] for x in pinned if x['file']=='server-'+n+'.txt')
    for label,cmd in [('go-version',[go,'version']),('go-env',[go,'env','-json']),('module-download',[go,'mod','download','-json','all']),('module-verify',[go,'mod','verify']),('module-graph',[go,'list','-m','-json','all'])]:
        with (e/(label+'.txt')).open('w') as f:
            r=subprocess.run(cmd,cwd=src,env=env,stdout=f,stderr=subprocess.STDOUT)
        if r.returncode:raise SystemExit(f'{label}: returncode={r.returncode}')
    after={n:hashlib.sha256((src/n).read_bytes()).hexdigest() for n in before}
    assert before==after,(before,after)
    (e/'source-prebuild.json').write_text(json.dumps({'before':before,'after':after,'commit':subprocess.check_output(['git','rev-parse','HEAD'],cwd=src,text=True).strip(),'tree':subprocess.check_output(['git','rev-parse','HEAD^{tree}'],cwd=src,text=True).strip(),'status':subprocess.check_output(['git','status','--porcelain'],cwd=src,text=True)},indent=2)+'\n')
if __name__=='__main__':main()
