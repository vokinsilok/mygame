"""Осматривает LICENSE загруженных точных модулей до компиляции."""
from __future__ import annotations
import json,hashlib,re
from pathlib import Path
from go_env import ROOT

def objects(text: str) -> list[dict]:
    decoder=json.JSONDecoder();out=[];index=0
    while index<len(text):
        if not text[index:].strip():break
        item,end=decoder.raw_decode(text,index);out.append(item);index=end
        while index<len(text) and text[index].isspace():index+=1
    return out

def main() -> None:
    mods=objects((ROOT/'evidence/module-download.txt').read_text());records=[]
    out=ROOT/'evidence/module-licenses';out.mkdir(exist_ok=True)
    for m in mods:
        if not m.get('Dir'):continue
        folder=Path(m['Dir']);files=[f for f in folder.iterdir() if f.is_file() and any(f.name.lower().startswith(n) for n in ['license','licence','copying','notice','copyright'])]
        notices=[]
        for f in files:
            data=f.read_bytes();sha=hashlib.sha256(data).hexdigest();target=out/(hashlib.sha256(m['Path'].encode()).hexdigest()[:16]+'-'+f.name);target.write_bytes(data)
            notices.append({'path':f.name,'sha256':sha,'evidence':str(target.relative_to(ROOT)),'opening':data.decode(errors='replace')[:160]})
        records.append({'module':m['Path'],'version':m['Version'],'sum':m.get('Sum'),'modsum':m.get('GoModSum'),'notices':notices})
    (ROOT/'evidence/modules-license-inspection.json').write_text(json.dumps(records,indent=2)+'\n')
    print('modules',len(records),'without root notices',[r['module'] for r in records if not r['notices']])
if __name__=='__main__':main()
