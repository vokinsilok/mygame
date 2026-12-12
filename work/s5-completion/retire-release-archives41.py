from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');B=R/'work/s4-integration';H=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
assert json.loads((R/'work/s5-completion/launcher-install101/FILES.json').read_text())['status']=='INSTALLED_FILES_EXACT_FROZEN_MAC101'
audit=R/'work/s3-t3-stand/stands/t4-world-migration-r1/evidence/s5-native100-p9-purchase-reload-shots-replay-detached-restore-conservation50.json';assert H(audit)=='8db4c784e80ed83a0ac1930fbb0e533edff8d09c991a69c411926c1aca773466' and json.loads(audit.read_text())['summary']['other48StateAndSnapshotsExact']
assert (R/'work/s4-integration/local-release42/ACTIVATED.json').is_file()
for n in (41,):
 d=B/f'local-release{n}';out=d/'RETIRED-ARCHIVES.json';assert not out.exists();j=json.loads((d/'PACKAGE.json').read_text());archives=[]
 for name,expected in j['files'].items():
  if not name.endswith('.tar'):continue
  p=d/name;assert p.is_file() and not p.is_symlink() and H(p)==expected
  active=subprocess.run(['lsof','-nP',str(p)],capture_output=True,timeout=30);assert active.returncode==1,'ARCHIVE_IN_USE'
  archives.append({'path':name,'sha256':expected,'bytes':p.stat().st_size})
 assert len(archives)==2
 out.write_text(json.dumps({'status':'UNUSED_OLD_LOCAL_ARCHIVES_RETIRED','release':j['release'],'packageSha256':H(d/'PACKAGE.json'),'archives':archives,'scope':'archives only; signed manifests, proofs, source and author assets retained; current QA42/101 installed exact and bounded native101 audit retained; fallback installed100 kept; current archives42 retained; QA43 not yet packaged; original QA13 and evidence kept'},indent=2)+'\n')
 for a in archives:(d/a['path']).unlink()
 print(json.dumps({'release':j['release'],'bytesRetired':sum(a['bytes'] for a in archives)}),flush=True)
