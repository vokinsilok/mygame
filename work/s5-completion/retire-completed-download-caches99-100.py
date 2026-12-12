from pathlib import Path
import hashlib,json,shutil,subprocess
R=Path('/Users/vokinsilok/DevGame');H=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
assert json.loads((R/'work/s5-completion/launcher-install101/FILES.json').read_text())['status']=='INSTALLED_FILES_EXACT_FROZEN_MAC101'
for n,release in [(99,40),(100,41)]:
 D=R/f'work/s5-completion/launcher-install{n}';out=D/'RETIRED-DOWNLOAD-CACHE.json';assert not out.exists();P=R/f'work/s4-integration/local-release{release}/PACKAGE.json';package=json.loads(P.read_text());allowed={h for name,h in package['files'].items()if name.endswith('macos-universal2-client.tar')};assert len(allowed)==1
 rows=[]
 for meta in (D/'data/installed-client/partials').glob('*.part.json'):
  assert not meta.is_symlink();x=json.loads(meta.read_text());part=meta.with_suffix('');assert part.is_file()and not part.is_symlink()and x['ArtifactSha256']in allowed and part.name==x['ArtifactSha256']+'.part' and part.stat().st_size==x['Size']and H(part)==x['ArtifactSha256']
  opened=subprocess.run(['lsof','-nP',str(part)],capture_output=True,timeout=30);assert opened.returncode==1,'COMPLETED_CACHE_IN_USE'
  target=D/('retired-cache-metadata/'+meta.name);target.parent.mkdir(exist_ok=True);shutil.copyfile(meta,target);assert H(target)==H(meta)
  rows.append({'file':part.name,'sha256':x['ArtifactSha256'],'bytes':part.stat().st_size,'sidecarSha256':H(meta),'metadata':str(target.relative_to(D))})
 assert len(rows)==1
 out.write_text(json.dumps({'status':'UNUSED_COMPLETE_SIGNED_DOWNLOAD_CACHE_RETIRED','releaseSequence':release,'packageSha256':H(P),'parts':rows,'scope':'complete download cache only; current101 and fallback100 installed trees, identity/ready/committed/manifest files and all saved game data retained','cachedArchivesWereExactSignedPackage':True,'openFiles':False},indent=2)+'\n')
 for meta in (D/'data/installed-client/partials').glob('*.part.json'):
  meta.with_suffix('').unlink();meta.unlink()
 print(json.dumps({'installedCandidate':n,'bytesRetired':sum(x['bytes']for x in rows)}),flush=True)
