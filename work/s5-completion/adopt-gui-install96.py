"""Adopt a completed real GUI installation, retaining independent signature and pointer checks."""
from pathlib import Path
import hashlib,importlib.util,json,re,stat,time
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/launcher-install96';G=R/'work/s5-completion/launcher-gui96-r1';F=R/'work/s4-integration/local-release37';RELEASE='s5.0.0-dev-qa-r37'
H=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def read(p):
 assert p.is_file() and not p.is_symlink() and p.stat().st_size<=2*1024*1024
 return json.loads(p.read_text())
gui=read(G/'RESULT.json');assert gui['status']=='ACTUAL_LAUNCHER39_GUI_QA37_INSTALL_COMPLETED' and gui['visibleResult'] in {'Подписанная игра установлена и проверена','Подписанный клиент установлен'} and gui['completionButtonsReenabled'] and gui['worldNotStarted']
root=D/'data/installed-client';state=read(root/'state.json');assert state==read(root/'committed.json') and not (root/'pending.json').exists() and (root/'initialized').read_bytes()==b'\1'
assert state['ReleaseId']==RELEASE and state['Sequence']==37 and re.fullmatch(r'v-[0-9a-f]{64}-[0-9a-f]{32}',state['Version'])
selected=read(F/'selected.json');assert selected['release_id']==RELEASE and selected['sequence']==37 and selected['payload_sha256']==state['PayloadSha256']
folder=root/'versions'/state['Version'];tree=folder/'tree';assert folder.is_dir() and tree.is_dir() and not folder.is_symlink() and not tree.is_symlink()
for p in (tree,*tree.parents):assert not p.is_symlink()
manifest=folder/'manifest.json';assert H(manifest)==state['ManifestSha256']==H(F/RELEASE/'manifest.json')
spec=importlib.util.spec_from_file_location('d96gui',R/'tools/release-delivery/release_delivery.py');delivery=importlib.util.module_from_spec(spec);spec.loader.exec_module(delivery)
trust=read(F/'dev-trust.json');assert trust['channel']=='TEST_ONLY' and trust['minimum_sequence']==37
payload=delivery.verify_manifest(manifest.read_bytes(),{key:value.encode() for key,value in trust['keys'].items()},now=int(time.time()),minimum_sequence=37,expected={'release_id':RELEASE,'compatibility':selected['compatibility'],'variant_target':{'os':'macos','arch':'arm64','role':'client'}},revoked=frozenset(trust['revoked']))
variant=next(x for x in payload['variants'] if x['target']=={'os':'macos','arch':'universal2','role':'client'});assert variant['artifact']['sha256']==state['ArtifactSha256']
entry=tree/variant['entrypoint'];assert entry.resolve().is_relative_to(tree.resolve()) and entry.is_file() and not entry.is_symlink()
result={'status':'REAL_GUI39_INSTALL_CURRENT_POINTER_ADOPTED_SIGNATURE_VERIFIED_FILES_AUDIT_PENDING','release':RELEASE,'tree':str(tree),'entrypoint':str(entry),'ui_tested':True,'original_install_changed':False,'guiProofSha256':H(G/'RESULT.json'),'bundle_proof_sha256':H(R/'work/s5-completion/launcher-ui39/BUNDLE.json'),'stateSha256':H(root/'state.json'),'committedSha256':H(root/'committed.json'),'installedManifestSha256':H(manifest),'publicTrustSha256':H(F/'dev-trust.json'),'scope':'actual GUI install + independent signature/current-pointer check; no fabricated live handle or game-launch proof'}
out=D/'INSTALL.json';assert not out.exists();out.write_text(json.dumps(result,indent=2)+'\n');print(json.dumps({'status':result['status'],'release':RELEASE,'installProofSha256':H(out)}))
