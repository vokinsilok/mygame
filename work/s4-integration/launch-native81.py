from pathlib import Path
import hashlib,json,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s4-integration/launcher-install81';F=R/'work/s3-t3-integration/candidate-81-s4-world';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
i=json.loads((D/'INSTALL.json').read_text());assert i['release']=='s4.0.0-dev-qa-r24'
tree=Path(i['tree']);assert tree.resolve().is_relative_to((D/'data').resolve());row=json.loads((F/'FROZEN_BUILD_HASHES.json').read_text())['builds']['Mac81'];files={str(p.relative_to(tree)):H(p) for p in tree.rglob('*') if p.is_file()};assert files==row['files']
entry=Path(i['entrypoint']);entry=entry if entry.is_absolute() else tree/entry;assert entry.is_file()
proof={'status':'INSTALLED_FILES_EXACT_FROZEN_MAC81','files':len(files),'installer_proof_sha256':H(D/'INSTALL.json'),'frozen_manifest_sha256':H(F/'FROZEN_BUILD_HASHES.json'),'entrypoint':str(entry),'ui_tested':False,'original_install_changed':False};out=D/'FILES.json';assert not out.exists();out.write_text(json.dumps(proof,indent=2)+'\n')
app=tree/'DevGameS4.app';c=subprocess.run(['codesign','--verify','--deep','--strict',str(app)],text=True,capture_output=True);(D/'SIGNATURE.json').write_text(json.dumps({'exitCode':c.returncode,'scope':'verify existing frozen signature; no resign','stdout':c.stdout,'stderr':c.stderr},indent=2)+'\n');assert c.returncode==0
print(json.dumps({'installedFiles':len(files),'codesignExit':c.returncode,'nativeRoute':'recovery-ground-views'}),flush=True)
subprocess.run(['python3',str(R/'tools/s4/gameplay-probe.py'),'--run','t4-world-migration-r1','--ordinal','0','--client',str(entry),'--route',str(R/'work/s4-integration/t4-native/routes81/repair-ground-gameplay.json'),'--seconds','240'],check=True,cwd=R)
