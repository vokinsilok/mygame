"""Собирает неизменённый cmd/server под Darwin с ограниченными ресурсами."""
from __future__ import annotations
import json,subprocess,hashlib
from go_env import ROOT,build_env

def main() -> None:
    src=ROOT/'src-build';e=ROOT/'evidence';env=build_env();go=str(ROOT/'toolchain/go/bin/go')
    before={n:hashlib.sha256((src/n).read_bytes()).hexdigest() for n in ['go.mod','go.sum']}
    assert subprocess.check_output(['git','status','--porcelain'],cwd=src)==b''
    assert before['go.sum']=='1a9eb4a8b0745b53d80195a84a3fd99fcb6878534ad96af06bba5297b64c50a2'
    for label,cmd in [('target-deps',[go,'list','-deps','-json','./cmd/server']),('native-build',['/usr/bin/nice','-n','15',go,'build','-trimpath','-buildvcs=false','-o',str(ROOT/'bin/livekit-server'),'./cmd/server'])]:
        with (e/(label+'.txt')).open('w') as out:r=subprocess.run(cmd,cwd=src,env=env,stdout=out,stderr=subprocess.STDOUT)
        after={n:hashlib.sha256((src/n).read_bytes()).hexdigest() for n in before};assert before==after,(before,after)
        if r.returncode:raise SystemExit(f'{label}: {r.returncode}')
    data={'source_hashes':before,'binary_sha256':hashlib.sha256((ROOT/'bin/livekit-server').read_bytes()).hexdigest(),'git_status':subprocess.check_output(['git','status','--porcelain'],cwd=src,text=True)}
    for label,cmd in [('binary-go-version',[go,'version','-m',str(ROOT/'bin/livekit-server')]),('binary-file',['/usr/bin/file',str(ROOT/'bin/livekit-server')]),('binary-otool',['/usr/bin/otool','-L',str(ROOT/'bin/livekit-server')])]:
        with (e/(label+'.txt')).open('w') as out:subprocess.run(cmd,stdout=out,stderr=subprocess.STDOUT,check=True)
    (e/'build-manifest.json').write_text(json.dumps(data,indent=2)+'\n')
if __name__=='__main__':main()
