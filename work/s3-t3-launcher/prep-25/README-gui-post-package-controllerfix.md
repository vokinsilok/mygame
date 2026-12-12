QA4 уже создан и проверен root: `../actual-25/packaging.json` SHA200adbe672c910adda94496fabc04a3c7010ce9a3b1e762c45e06477bb9e3e84. Publisher/signing не повторять. `qa_public_before` в manifest и копии actual-25 — исторический QA3; их нельзя сравнивать с текущим selected4/trust как before-publisher guard.

Новый `manifest-after-controller-importfix.json` — копия reviewed-trace6d9edbba… с одной заменой абсолютного controller pin на e1842fac…; прежние manifest/README не менялись. До первого GUI root выполняет только этот readonly post-package guard; credentials/signing key он не читает:

```sh
python3 -B - <<'PY'
from pathlib import Path
import hashlib,json
root=Path('/Users/vokinsilok/DevGame'); prep=root/'work/s3-t3-launcher/prep-25'; actual=prep.parent/'actual-25'
def sha(p):
    h=hashlib.sha256()
    with Path(p).open('rb') as f:
        for block in iter(lambda:f.read(1048576),b''): h.update(block)
    return h.hexdigest()
m=json.loads((prep/'manifest-after-controller-importfix.json').read_text())
assert sha(actual/'packaging.json')=='200adbe672c910adda94496fabc04a3c7010ce9a3b1e762c45e06477bb9e3e84'
p=json.loads((actual/'packaging.json').read_text()); q=Path(m['planned']['qa_root'])
assert p['status']=='SIGNED_LOCAL_QA_R4_PAYLOAD_ARTIFACT_MATCH' and p['sequence']==4 and p['release_id']=='s3.0.0-dev-qa-macos-r4'
for name,key in [('selected.json','selected_sha256'),('dev-trust.json','trust_sha256')]: assert sha(q/name)==p[key]
s=json.loads((q/'selected.json').read_text()); trust=json.loads((q/'dev-trust.json').read_text())
assert s['sequence']==4 and s['release_id']==p['release_id'] and trust['channel']=='TEST_ONLY' and trust['minimum_sequence']==4
assert sha(q/p['release_id']/'manifest.json')==p['manifest_sha256']
a=q/p['release_id']/'macos-universal2-client.tar'; assert a.stat().st_size==p['artifact_size'] and sha(a)==p['artifact_sha256']
for path,value in {**m['immutable_public_inputs'],**m['normal_preservation']}.items(): assert sha(path)==value
assert json.loads(Path('/Users/vokinsilok/DevGame-local-s1/releases/selected.json').read_text())['sequence']==29
for path,w in m['normal_install_marker_witness'].items():
    f=Path(path); assert f.exists()==w['exists']
    if w['exists']: assert sha(f)==w['sha256']
for file,key in [('before-selected.json','selected.json'),('before-dev-trust.json','dev-trust.json')]: assert sha(actual/file)==m['qa_public_before'][str(q/key)]
build=json.loads(Path(next(k for k in m['immutable_public_inputs'] if k.endswith('/BUILD_HASHES.json'))).read_text())['builds']['Mac25']; app=Path(build['path'])
files={str(f.relative_to(app)):sha(f) for f in app.rglob('*') if f.is_file()}; assert len(files)==311 and files==build['files']
app=Path(m['launcher_bundle']['path']); files={str(f.relative_to(app)):sha(f) for f in app.rglob('*') if f.is_file()}
assert len(files)==76 and hashlib.sha256(json.dumps(files,sort_keys=True,separators=(',',':')).encode()).hexdigest()==m['launcher_bundle']['inventory_sha256']
data=Path(m['planned']['fresh_data_root']); assert not data.exists() and not data.is_symlink()
print('QA4_POST_PACKAGE_SOURCE_MAC311_LAUNCHER76_NORMAL29_AND_FRESH_GUI_ROOT_MATCH')
PY
```

После guard root использует обычный matching owned t3-r1 runtime, сохраняя actual runtime SHA; второй controller не запускать. Если нужен запуск — только `python3 tools/s3/run-isolated.py up --run t3-r1`, без prepare/reset/fault/trace, когда QA порты свободны после D1/A1 cleanup. Descriptor loopback5280 должен вернуть именно actual QA4/4. Linux13/full bundle pins хранить отдельно; Mac25/launcher bundle прежние.

Затем перейти в исходном `README.md` прямо к блоку **«Прямой запуск GUI с изолированным data root»** и далее installer→обычный49→game→cleanup. Старые public-before3/signer/publisher блоки не выполнять. GUI использует свежий data root, TEST_ONLY trust и loopback5280; логин root вводит приватно, credential не в команды/кадры. Лимиты прежние: install180с/UI30с/admission60с/childstop10с/GUI600с. После install проверить state==committed==ready, pending отсутствует, installed/actual child executable=Mac25 SHA; сохранить кадры/leases/exit и повторить normal29 preservation. Упаковка не означает GUI/install/admission PASS; этот staged текст GUI не запускал.
