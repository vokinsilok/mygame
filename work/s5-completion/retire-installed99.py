from pathlib import Path
import hashlib,json,os,shutil,subprocess
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/launcher-install99';C=R/'work/s3-t3-integration/candidate-99-s5-world';K=R/'work/s5-completion/launcher-install101';H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
i=json.loads((D/'INSTALL.json').read_text());keep=json.loads((K/'INSTALL.json').read_text());assert i['release']=='s5.0.0-dev-qa-r40' and keep['release']=='s5.0.0-dev-qa-r42';tree=Path(i['tree']);assert tree.is_relative_to(D/'data/installed-client/versions') and tree.name=='tree' and not tree.is_symlink();keep_tree=Path(keep['tree']);assert keep_tree.exists() and not keep_tree.is_relative_to(tree)
assert not (D/'RETIRED-RUNTIME.json').exists();row=json.loads((C/'frozen-Mac99.json').read_text());files={str(p.relative_to(tree)):H(p) for p in sorted(tree.rglob('*')) if p.is_file()};assert files==row['files'] and len(files)==5437
processes=subprocess.run(['ps','-axo','command='],capture_output=True,text=True,check=True).stdout.splitlines();assert not any(str(tree) in p for p in processes),'OLD_INSTALL_PROCESS_ACTIVE'
opened=subprocess.run(['lsof','-nP','-Fpn'],capture_output=True,text=True,timeout=30);assert opened.returncode in [0,1] and not any(line.startswith('n'+str(tree)) for line in opened.stdout.splitlines()),'OLD_INSTALL_OPEN_FILES'
meta=D/'retired-runtime-metadata';meta.mkdir(exist_ok=False);retained=[];total=0
for p in tree.rglob('*'):
 assert not p.is_symlink()
 if not p.is_file():continue
 total+=p.stat().st_size
 if p.suffix.lower() in ['.json','.meta']:
  q=meta/p.relative_to(tree);q.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(p,q);assert H(q)==H(p);retained.append(str(q.relative_to(D)))
receipt={'status':'UNUSED_INSTALLED_QA40_RUNTIME_RETIRED','scope':'only isolated launcher-install99 runtime tree; current QA42/101 and fallback QA41/100 installed exact; native101 audit retained; original QA13 retained','tree':str(tree),'fileCount':len(files),'logicalBytes':total,'filesExactFrozenMac99':True,'frozenInventorySha256':H(C/'frozen-Mac99.json'),'currentInstallProofSha256':H(K/'INSTALL.json'),'metadataRetained':retained,'openFilesOrProcesses':False}
(D/'RETIRED-RUNTIME.json').write_text(json.dumps(receipt,indent=2)+'\n');shutil.rmtree(tree);assert keep_tree.exists();print(json.dumps({k:v for k,v in receipt.items() if k not in ['tree','metadataRetained']},ensure_ascii=False))
