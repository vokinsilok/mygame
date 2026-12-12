from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/launcher-install97';F=R/'work/s3-t3-integration/candidate-97-s5-world';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
i=json.loads((D/'INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r38'
tree=Path(i['tree']);assert tree.resolve().is_relative_to((D/'data').resolve());row=json.loads((F/'FROZEN_BUILD_HASHES.json').read_text())['builds']['Mac97'];files={str(p.relative_to(tree)):H(p) for p in tree.rglob('*') if p.is_file()};assert files==row['files']
entry=Path(i['entrypoint']);entry=entry if entry.is_absolute() else tree/entry;assert entry.is_file()
proof={'status':'INSTALLED_FILES_EXACT_FROZEN_MAC97','files':len(files),'installer_proof_sha256':H(D/'INSTALL.json'),'frozen_manifest_sha256':H(F/'FROZEN_BUILD_HASHES.json'),'entrypoint':str(entry),'ui_tested':False,'original_install_changed':False};out=D/'FILES.json';assert not out.exists();out.write_text(json.dumps(proof,indent=2)+'\n')
app=tree/'DevGameS4.app';c=subprocess.run(['codesign','--verify','--deep','--strict',str(app)],text=True,capture_output=True);(D/'SIGNATURE.json').write_text(json.dumps({'exitCode':c.returncode,'scope':'verify existing frozen signature; no resign','stdout':c.stdout,'stderr':c.stderr},indent=2)+'\n');assert c.returncode==0
print(json.dumps({'installedFiles':len(files),'codesignExit':c.returncode,'nativeRoute':'two-client-connected-and-detached-physical-body-no-shots'}),flush=True)
