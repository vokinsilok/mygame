"""After coherent97 completion: sign local QA37, then integrate only the isolated launcher display fix."""
from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');C=R/'work/s3-t3-integration/candidate-97-s5-world';A=R/'work/s5-completion/active-integration97';L=R/'work/s5-completion/launcher-ui39';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
w=json.loads((C/'compile-witness.json').read_text());m=C/'FROZEN_BUILD_HASHES.json';assert w['candidate']==97 and w['all_three_compiled_from_same_sources'] and w['build_manifest_sha256']==H(m)
freeze=json.loads((C/'FREEZE.json').read_text());assert freeze['candidate']==97 and freeze['files']==26521
rows=[json.loads((C/('build-'+label+'.json')).read_text()) for label in ['LinuxARM64r80','Mac97','Windows73']];assert all(x['exit_code']==0 and x['sources_unchanged'] and not x['source_drift'] for x in rows)
out=A/'BUILD.json';assert not out.exists();out.write_text(json.dumps({'status':'ACTUAL_COHERENT97_TRIPLE_COMPILED_NOT_NATIVE_GAME_PROOF','sourceCount':freeze['files'],'sourceSha256':H(C/'source-pins.json'),'manifestSha256':H(m),'witnessSha256':H(C/'compile-witness.json'),'builds':rows,'networkProtocol':208,'saveFormat':8,'corpseFormat':6},indent=2)+'\n')
p=R/'work/s4-integration/run-s5-world97.py';before=H(p);s=p.read_text();assert s.count('BIND_AFTER_COHERENT97_FINISH')==1;s=s.replace('BIND_AFTER_COHERENT97_FINISH',H(m));p.write_text(s);(A/'RUNNER-BOUND.json').write_text(json.dumps({'path':str(p),'beforeSha256':before,'afterSha256':H(p),'manifestSha256':H(m),'status':'STRICT_RUNNER_BOUND_TO_ACTUAL_COHERENT97'},indent=2)+'\n')
python=R/'work/s4-integration/release-python69/venv/bin/python';package=R/'work/s4-integration/package-local-release38.py'
for phase in ['prepare','activate']:
 print('QA38_DELIVERY '+phase,flush=True);subprocess.run([str(python),str(package),phase],cwd=R,check=True)
print('QA38_SIGNED_SELECTED_ACTUAL_INSTALL_AND_NO_SHOT_BODY_GAMEPLAY_PENDING',flush=True)
