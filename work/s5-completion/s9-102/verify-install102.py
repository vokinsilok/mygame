from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/launcher-install102';C=R/'work/s3-t3-integration/candidate-102-s5-world';H=lambda p:hashlib.file_digest(p.open('rb'),'sha256').hexdigest()
i=json.loads((D/'INSTALL.json').read_text());tree=Path(i['tree']);assert tree.is_relative_to(D/'data/installed-client/versions')and i['release']=='s5.0.0-dev-qa-r43'
m=json.loads((C/'FROZEN_BUILD_HASHES.json').read_text());want=m['builds']['Mac102']['files'];got={str(p.relative_to(tree)):H(p)for p in tree.rglob('*')if p.is_file()};assert got==want
out=D/'FILES.json';assert not out.exists();out.write_text(json.dumps({'status':'INSTALLED_FILES_EXACT_FROZEN_MAC102','files':len(got),'installer_proof_sha256':H(D/'INSTALL.json'),'frozen_manifest_sha256':H(C/'FROZEN_BUILD_HASHES.json'),'entrypoint':i['entrypoint'],'ui_tested':False,'original_install_changed':False},indent=2)+'\n')
sig=subprocess.run(['/usr/bin/codesign','--verify','--deep','--strict',str(tree/'DevGameS4.app')],capture_output=True);p=D/'SIGNATURE.json';assert not p.exists();p.write_text(json.dumps({'exitCode':sig.returncode,'scope':'actual installed local adhoc mac bundle strict deep verification','filesProofSha256':H(out)},indent=2)+'\n');assert sig.returncode==0
print(json.dumps({'status':'QA43_INSTALLED102_ALL_FILES_EXACT_CODESIGN0','files':len(got),'entrypoint':i['entrypoint']}))
