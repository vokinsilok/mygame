"""Удаляет тестовые токены из экспортируемых логов и фиксирует снимок."""
from __future__ import annotations
import hashlib,json,re,os
from pathlib import Path
ROOT=Path(__file__).resolve().parent

def main() -> None:
    redacted=[];token_pattern=re.compile(r'eyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+')
    for p in (ROOT/'evidence').rglob('*'):
        if not p.is_file():continue
        p.chmod(0o600)
        if p.suffix not in ['.log','.json','.jsonl','.txt']:continue
        s=p.read_text(errors='replace');s,n=token_pattern.subn('[JWT_REDACTED]',s)
        s,m=re.subn(r'("turn_password"\s*:\s*)"(?!\[REDACTED\])[^"\s]+"',r'\1"[REDACTED]"',s)
        if n or m:p.write_text(s);redacted.append({'path':str(p.relative_to(ROOT)),'jwt_count':n,'turn_password_count':m})
    (ROOT/'evidence/sanitization.json').write_text(json.dumps({'test_only':True,'reason':'Upstream warning logs may echo invalid test JWT; export removes exact token patterns. Synthetic room secrets also removed.','redacted':redacted},indent=2)+'\n')
    print(json.dumps({'redacted_files':len(redacted),'secret_files_remaining':len(list((ROOT/'secrets').iterdir()))}))
if __name__=='__main__':main()
