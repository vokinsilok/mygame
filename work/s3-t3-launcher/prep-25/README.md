# Mac25: signed TEST_ONLY → fresh installer → GUI → admission

Подготовка по исходникам и публичным файлам, без упаковки/установки/HTTP/GUI. Выполняет root **после завершения full calendar и review этого пакета**. Windows runtime исключён владельцем для S3. Исторический launcher-handoff содержит NGO203/Format5; актуальная база здесь — candidate25, NGO204, CharacterFormat6, Corpse3. Build manifest SHA `49bc554648637dc6898c54f9fdd0192162a5f178ba75761b84fa9ca9af052840`, executable SHA `f6c1cdb61d2451068e24cdd0400fedfbce52cd09adb209046a32378182e4b052`.

| Назначение | Точный путь / значение |
| --- | --- |
| Python для publisher | `/private/tmp/devgame-s3-release-py312/bin/python` — 3.12.13, cryptography50.0.2/cffi2.1.1/pycparser3.12 |
| Новый QA release | `/Users/vokinsilok/DevGame-local-s3-qa/releases/s3.0.0-dev-qa-macos-r4`, sequence4 |
| QA selected до упаковки | r3/sequence3; TEST_ONLY public key ID `s1-local-dev-01cf683821f6223e` |
| Existing local test signer | `/Users/vokinsilok/DevGame-local-s1/signing.pem`; metadata regular0600/own UID/no symlink/nlink1; содержимое при подготовке не читалось |
| Fresh data root | `/Users/vokinsilok/DevGame-local-s3-qa/launcher-mac25-r1`; сейчас отсутствует; installer добавляет `installed-client` |
| Обычный S2 | `/Users/vokinsilok/DevGame-local-s1/releases`, r6/sequence29; trust/selected/immutable release и обычная установка сохраняются |
| Coordinator | существующий `tools/s3/run-isolated.py up --run t3-r1`, common loopback5280, world loopback7977 |
| GUI | `/Users/vokinsilok/DevGame/apps/launcher/Builds/S3/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher` |

Sequence независимы: новый QA4 > QA3, normal29 не переключается. QA и normal публичные trust исторически содержат один local TEST_ONLY public key; существующий signer используется только для чтения/подписи нового QA release, не генерируется и не перезаписывается. Public PEM SHA `671177bdd8203ab81b94f128bda2a931995ba7815538417dd08b5d337b690040`. Его соответствие private signer root проверяет перед publisher, поскольку publisher сам создаёт ключ, если путь отсутствует. Новый путь/ключ/trust автоматически не выбирать.

## Root: guards и упаковка

Все команды из `/Users/vokinsilok/DevGame`. Перед первым publisher проверить SHA `immutable_public_inputs`, `qa_public_before` и `normal_preservation` из manifest. Обычный installer marker witness до сих пор exact историческому `work/s3-start/launcher-normal-witness-before-qa.json`. Проверить также все311 файлов Mac25 по `builds.Mac25.files` и launcher bundle inventory digest. Любой mismatch требует отдельного review/rebind; исходный manifest не обновлять автоматически. Mac25 executable — FAT arm64+x86_64, поэтому **universal2**; installer native arm64 выбирает universal2 variant. Source macOS содержит ровно `.app` и `s3-build.json`; marker включается в signed inventory. После упаковки executable/marker не подписывать заново и не изменять.

Публичный preflight не открывает credentials/private signer:

```sh
python3 -B - <<'PY'
from pathlib import Path
import hashlib, json
m = json.loads(Path('work/s3-t3-launcher/prep-25/manifest.json').read_text())
def sha(p):
    h = hashlib.sha256()
    with Path(p).open('rb') as f:
        for block in iter(lambda:f.read(1048576),b''): h.update(block)
    return h.hexdigest()
for group in ('immutable_public_inputs','qa_public_before','normal_preservation'):
    assert all(sha(p)==h for p,h in m[group].items())
for p,v in m['normal_install_marker_witness'].items():
    assert not Path(p).is_symlink() and Path(p).exists()==v['exists']
    assert not v['exists'] or sha(p)==v['sha256']
build = json.loads(Path('work/s3-t3-integration/candidate-25/BUILD_HASHES.json').read_text())['builds']['Mac25']
app = Path(build['path'])
assert {str(p.relative_to(app)):sha(p) for p in app.rglob('*') if p.is_file()}==build['files']
app = Path(m['launcher_bundle']['path'])
inventory = {str(p.relative_to(app)):sha(p) for p in app.rglob('*') if p.is_file()}
assert hashlib.sha256(json.dumps(inventory,sort_keys=True,separators=(',',':')).encode()).hexdigest()==m['launcher_bundle']['inventory_sha256']
assert json.loads(Path('/Users/vokinsilok/DevGame-local-s3-qa/releases/selected.json').read_text())['sequence']==3
assert json.loads(Path('/Users/vokinsilok/DevGame-local-s1/releases/selected.json').read_text())['sequence']==29
print('PUBLIC_PINS_BUILD_AND_NORMAL_WITNESS_MATCH')
PY
```

Предохранитель от создания нового signer/замены доверия (только root, после review; выводит лишь результат сравнения):

```sh
/private/tmp/devgame-s3-release-py312/bin/python -B - <<'PY'
from pathlib import Path
import hashlib, json, os, stat
from cryptography.hazmat.primitives import serialization
p = Path('/Users/vokinsilok/DevGame-local-s1/signing.pem')
s = p.lstat()
assert not any(x.is_symlink() for x in (p, *p.parents))
assert stat.S_ISREG(s.st_mode) and stat.S_IMODE(s.st_mode) == 0o600
assert s.st_uid == os.getuid() and s.st_nlink == 1
trust = json.loads(Path('/Users/vokinsilok/DevGame-local-s3-qa/releases/dev-trust.json').read_text())
assert trust['channel'] == 'TEST_ONLY' and set(trust['keys']) == {'s1-local-dev-01cf683821f6223e'}
public = serialization.load_pem_private_key(p.read_bytes(), password=None).public_key()
pem = public.public_bytes(serialization.Encoding.PEM, serialization.PublicFormat.SubjectPublicKeyInfo)
assert hashlib.sha256(pem).hexdigest() == '671177bdd8203ab81b94f128bda2a931995ba7815538417dd08b5d337b690040'
assert pem.decode() == trust['keys']['s1-local-dev-01cf683821f6223e']
assert not Path('/Users/vokinsilok/DevGame-local-s3-qa/releases/s3.0.0-dev-qa-macos-r4').exists()
assert not Path('/Users/vokinsilok/DevGame-local-s3-qa/launcher-mac25-r1').exists()
print('EXISTING_TEST_SIGNER_PUBLIC_MATCH_AND_FRESH_PATHS')
PY
```

Не запускать publisher при failed guards. Точная разрешённая команда изменяет только QA root selected/trust и создаёт новый immutable QA r4:

```sh
/private/tmp/devgame-s3-release-py312/bin/python -B apps/common-server/package-s1.py \
  --source /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macOS \
  --entrypoint DevGameS1.app/Contents/MacOS/DevGameS3 \
  --os macos --arch universal2 \
  --release-id s3.0.0-dev-qa-macos-r4 --sequence 4 \
  --root /Users/vokinsilok/DevGame-local-s3-qa/releases \
  --private-key /Users/vokinsilok/DevGame-local-s1/signing.pem
```

После publisher проверить actual selected r4/4; manifest signature через существующий `release_delivery.verify_manifest`, expected compatibility из selected, variant target macos/arm64/client, minimum_sequence4, только прежний public key и revoked list. `SHA256(canonical(payload)) == selected.payload_sha256`, payload.sequence4, channel TEST_ONLY, trust.minimum_sequence4, now<trust_until и issued_at≤now<expires_at≤issued_at+7days. В signed variant проверить entrypoint и marker/executable hashes; tar SHA/size сверить с signed artifact. Сохранить новые public selected/trust/manifest hashes как **новое actual evidence**, прежние before pins сохранить. Повторить normal_preservation и marker witness: всё exact, включая normal selected29 и signer metadata (без чтения/вывода private bytes).

Публичная signature/artifact проверка после упаковки (не запускает installer):

```sh
/private/tmp/devgame-s3-release-py312/bin/python -B - <<'PY'
from pathlib import Path
import hashlib, json, sys, time
sys.path.insert(0,'tools/release-delivery')
import release_delivery as d
r = Path('/Users/vokinsilok/DevGame-local-s3-qa/releases')
s = d.load((r/'selected.json').read_bytes()); t = d.load((r/'dev-trust.json').read_bytes())
assert s['release_id']=='s3.0.0-dev-qa-macos-r4' and s['sequence']==4
assert t['channel']=='TEST_ONLY' and t['minimum_sequence']==4 and t['revoked']==[]
assert set(t['keys'])=={'s1-local-dev-01cf683821f6223e'}
assert hashlib.sha256(t['keys']['s1-local-dev-01cf683821f6223e'].encode()).hexdigest()=='671177bdd8203ab81b94f128bda2a931995ba7815538417dd08b5d337b690040'
target = {'os':'macos','arch':'arm64','role':'client'}
p = d.verify_manifest((r/s['release_id']/'manifest.json').read_bytes(), {k:v.encode() for k,v in t['keys'].items()}, now=int(time.time()), minimum_sequence=4, expected={'release_id':s['release_id'],'compatibility':s['compatibility'],'variant_target':target})
assert p['sequence']==4 and hashlib.sha256(d.canonical(p)).hexdigest()==s['payload_sha256']
assert t['trust_until']==p['expires_at'] and int(time.time())<t['trust_until']
v = d.select_variant(p,target)
assert v['target']['arch']=='universal2' and v['entrypoint']=='DevGameS1.app/Contents/MacOS/DevGameS3'
assert next(f['sha256'] for f in v['files'] if f['path']==v['entrypoint'])=='f6c1cdb61d2451068e24cdd0400fedfbce52cd09adb209046a32378182e4b052'
assert next(f['sha256'] for f in v['files'] if f['path']=='s3-build.json')==hashlib.sha256(Path('apps/unity/DevGame/Builds/S1/macOS/s3-build.json').read_bytes()).hexdigest()
artifact = r/s['release_id']/v['artifact']['name']; h = hashlib.sha256()
with artifact.open('rb') as f:
    for block in iter(lambda:f.read(1048576),b''): h.update(block)
assert artifact.stat().st_size==v['artifact']['size'] and h.hexdigest()==v['artifact']['sha256']
print('NEW_QA_SIGNATURE_PAYLOAD_MARKER_EXECUTABLE_AND_TAR_MATCH')
PY
```

## Root: существующий QA coordinator и GUI

После остановки прежнего calendar/controller и cleanup leases использовать готовый seeded t3-r1. Если root уже держит matching owned controller t3-r1, продолжить его; второй controller не запускать. При свободных QA портах обычный старт без prepare/reset/fault/trace:

```sh
python3 tools/s3/run-isolated.py up --run t3-r1
```

Сохранить actual runtime session SHA/PID/world_log, дождаться `S3_QA_COMMON_READY` / `S1_SERVER_READY s3.0.0-dev` / `S3_QA_ROUTE_READY`. Root проверяет actual `/s1/v1/releases/current` **только** по `http://127.0.0.1:5280`: descriptor exact newly signed r4/4/hash/profile. Controller уже передаёт отдельный QA release root и namespace, не требует новых сервисных API. `tools/s1/run-local.py` здесь не использовать: у него normal root/порт5080. Release root из внешнего env в controller не подменять.

Прямой запуск GUI с изолированным data root и чистым env (не `open -a`, который может выбрать старый процесс/env). Terminal/PTY сохранить до закрытия GUI; эта команда не должна быть оторванным фоновым заданием:

```sh
python3 -B - <<'PY'
from pathlib import Path
import os, subprocess
data = Path('/Users/vokinsilok/DevGame-local-s3-qa/launcher-mac25-r1')
assert not data.exists() and not data.is_symlink()
data.mkdir(mode=0o700)
env = {k:v for k,v in os.environ.items() if k in {'PATH','HOME','USER','LOGNAME','TMPDIR','LANG'} or k.startswith('LC_')}
env.update(DOTNET_ROOT='/Users/vokinsilok/.dotnet',
           DEVGAME_COMMON_URL='http://127.0.0.1:5280',
           DEVGAME_RELEASE_TRUST='/Users/vokinsilok/DevGame-local-s3-qa/releases/dev-trust.json',
           DEVGAME_LAUNCHER_DATA_ROOT=str(data))
fd = os.open(data/'launcher.log', os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW, 0o600)
with os.fdopen(fd,'w') as log:
    child = subprocess.Popen(['/Users/vokinsilok/DevGame/apps/launcher/Builds/S3/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher'], env=env, stdout=log, stderr=log)
    print('QA launcher PID', child.pid, flush=True)
    try: code = child.wait(timeout=600)
    except (KeyboardInterrupt, subprocess.TimeoutExpired):
        child.terminate()
        try: child.wait(timeout=10)
        except subprocess.TimeoutExpired: child.kill(); child.wait()
        raise SystemExit(124)
raise SystemExit(code)
PY
```

В GUI: «Установить / проверить / восстановить» → дождаться «Подписанный S3 клиент установлен и проверен» → обычный «Войти» существующим synthetic ordinal49 t3-r1 → «Запустить игру». Root вводит существующий credential из `work/s3-t3-stand/stands/t3-r1/private/client-49.json`, в отчёт/командную строку/кадр credential не помещать; этот prep его не читает. Регистрация/prepare/kit не нужны. В игре выбрать единственный соответствующий QA world из реального catalog → normal arrival/Continue, если предложено → дождаться фактического spawned owner/avatar/world. Admission status одной строки launcher недостаточен: нужен actual игровой кадр и наблюдение успешного владельца/мира. Снять версии/sequence/installed executable SHA и кадры launcher→game, без credentials/tickets/lease nonce.

Ограничения actual root прогона: packaging≤180с, install≤180с, UI после login≤30с, native admission/spawn≤60с, normal child stop≤10с, общий GUI процесс≤600с. Истечение любого срока — отказ/диагностика, не увеличение лимита для PASS. stdout/log не публиковать целиком, оставить bounded tail≤64KiB в private evidence.

S1Window вызывает Install→StartVerified; bridge повторно revalidate и удерживает install use lease до выхода child, передаёт bootstrap/admission только stdin/stdout с nonce. `DEVGAME_ENABLE_UNVERIFIED_CLIENT`/`DEVGAME_CLIENT_EXECUTABLE` отсутствуют; Development-кнопку не использовать. Из GUI environment исключены DB/server keys, proxy overrides и probe/fault flags. Это обычный native admission, не запуск gameplay-probe и не текстовый DiagnosticTextEnabled: bridge не передаёт эти CLI flags. Микрофон не включать: не нажимать V/B и не включать Vox; текущий S2Microphone до device capture требует PTT либо UserEnabled&&Vox. Голос этим маршрутом не проверяется.

После install `state.json == committed.json == ready.json` в fresh `installed-client`, ReleaseId r4, Sequence4, PayloadSha256/ArtifactSha256/ManifestSha256 совпадают с actual signed release, pending.json отсутствует. Файл `versions/<Version>/tree/DevGameS1.app/Contents/MacOS/DevGameS3` должен иметь exact Mac25 SHA; запущенный child должен происходить из этого дерева. Один PNG или metadata state без фактического GUI/native не означает install/admission PASS.

Завершение: «Завершить игру» → observed child exit и собственный lease revoked/stopped → «Выйти» → закрыть launcher → `quit` своему controller при отсутствии других root маршрутов. Повторить normal preservation, сохранить приватную bounded summary с release/sequence/hash/runtime/client-exit/cleanup и кадрами без токенов. При kill/IPC/revoke timeout не заявлять clean lease: нужен fresh server ACK/state либо ожидание реального expiry. Данная поставка не закрывает repair/cancel/rollback/concurrent update/disconnect матрицу, Windows runtime, source/gameplay T3 или production signing.

`apps/launcher/tools/package-macos.py` нужен только для отдельной пересборки launcher с root разрешением: текущий Release bundle уже существует, его не перепаковывать этим маршрутом. Подготовка проверила публичную старую QA подпись, pins candidate/all311 files, normal marker witness, source contracts и runtime imports; actual release/install/GUI/admission **не запускались**.
