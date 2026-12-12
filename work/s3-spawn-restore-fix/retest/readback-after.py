#!/usr/bin/env python3
"""Readonly typed restore retest; consumes existing actor3 baseline, never changes game state."""
import hashlib,importlib.util,json,os,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[3]
spec=importlib.util.spec_from_file_location('iso',ROOT/'tools/s3/isolated-world.py');iso=importlib.util.module_from_spec(spec);spec.loader.exec_module(iso)
values=iso.load('t3-r1');private=iso.run_path('t3-r1')/'private'
rows=iso.read_json(private/'population.json',private=True)['accounts'];actor=next(r for r in rows if r['ordinal']==3)
env=iso.child_environment(values)
for key in ('DEVGAME_PLATFORM_DB','DEVGAME_WORLD_DATABASE'):
 env[key]+=';Options=-c default_transaction_read_only=on -c statement_timeout=15000'
result=subprocess.run(['/Users/vokinsilok/.dotnet/dotnet',str(iso.FIXTURE),'inspect','--account-id',actor['account_id']],env=env,capture_output=True,text=True,timeout=60)
if result.returncode: raise SystemExit('READ_ONLY_INSPECTION_FAILED')
report=json.loads(result.stdout)
assert report['action']=='inspect' and report['run_id']==values['run_id'] and report['server_id']==values['server']
assert report['result']['readonly_inspection'] is True
out=Path(__file__).parent/'actor3-after.json';assert not out.exists()
fd=os.open(out,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600)
with os.fdopen(fd,'w') as f: json.dump(report,f,ensure_ascii=False,indent=2);f.write('\n')
before=json.loads((ROOT/'work/s3-spawn-restore-fix/runtime-before/actor3.json').read_text())['result']['snapshot'];after=report['result']['snapshot']
keys=('character_id','body_id','public_id','money','general_xp','skills','items')
checks={key:before[key]==after[key] for key in keys}
summary={'read_only_inspection':True,'format':report['result']['format'],'checks':checks,'item_count':len(after['items']),'money':after['money'],'all_passed':all(checks.values()),'before_position':before['position'],'after_position':after['position'],'after_sha256':hashlib.sha256(out.read_bytes()).hexdigest(),'runtime_movement_requires_separate_native_evidence':True}
(Path(__file__).parent/'readback-summary.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(summary,ensure_ascii=False))
raise SystemExit(0 if all(checks.values()) else 1)
