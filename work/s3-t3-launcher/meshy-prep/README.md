Подготовка QA5: новая immutable TEST_ONLY поставка → fresh installer → обычный launcher49 → installed native → cleanup/logout. Здесь только source/metadata/hash проверки; подпись, publisher, HTTP, GUI, install, Unity, SQL и процессы не запускались. Windows runtime исключён владельцем.

Текущий selected **QA4/sequence4** и trust minimum4 совпали с actual-25/packaging200adbe6…. Normal S2/r6/sequence29, его release/trust/installer markers exact прежнему witness. QA5 планируется отдельно: `s3.0.0-dev-qa-macos-r5`, sequence5, root `/Users/vokinsilok/DevGame-local-s3-qa/releases`; QA4 immutable release не перезаписывается. Fresh data root `/Users/vokinsilok/DevGame-local-s3-qa/launcher-meshy-r1` сейчас отсутствует.

Meshy-r2 BUILD_HASHES6cdbc36… содержит312 файлов, executable90dc4876…, FAT x86_64+arm64. Это preview с `DevGameS3.app`, BundleID `com.devgame.s3.meshypreview`, ShortVersion `s3.0.0-dev`, **без s3-build.json**. Publisher32–67 требует `DevGameS1.app/Contents/MacOS/DevGameS3`, настоящий marker, ID `com.devgame.s3`, version3.0.0. Переименование preview или изготовление marker вручную не заменяет законный build.

Есть ещё builder gate: PROMOTION-r2 (78files, staged/not applied) не меняет routing. S3Builder.BuildMacClient сейчас берёт ZastavaRoleplay_VIS_v1, а accepted derivative должна быть S3_Meshy. До publisher root/main должны: закончить actual49 view/clean lease; принять presentation/review; применить promotion с preimages; отдельно привязать builder к принятой сцене; получить настоящий versioned client artifact с marker/full inventory и compatibility Linux13 (NGO204/Format6/Corpse3/GameAssemblyd24a5cc5…). Source/client rebind не должен переписать frozen Mac25/Linux13/QA4. Launcher/publisher source менять не требуется.

В requirements.json будущие candidate/executable/marker SHA оставлены null. План payload source — `/Users/vokinsilok/DevGame/work/meshy-integration/Builds/MacMeshy-launcher-r1`, только `.app`+marker; candidate manifest/evidence хранятся отдельно, например `work/s3-t3-integration/candidate-meshy-launcher-r1/BUILD_HASHES.json`. Этот путь ещё не готов. Root фиксирует reviewed `actual-meshy-qa5/ready-binding.json`: `root_reviewed_ready:true`, `source`, `arch:'universal2'`, `files`=полный relative-path→SHA map source, `entrypoint_sha256`, `marker_sha256`, `links`=absolute-evidence-path→SHA для actual native49/promotion/builder/candidate/server witness. SHA binding задаётся явно после review; автоперепривязки нет. При иных actual output/архитектуре нужен адресный reviewed rebind, а не угадывание SHA.

После gates root из `/Users/vokinsilok/DevGame` выполняет следующий bounded publisher. Это локальная подпись **только QA5** существующим test signer. Код signer читает приватно лишь у root, не выводит bytes; prep проверил только stat0600/own UID/nlink1. Python — прежний `/private/tmp/devgame-s3-release-py312/bin/python` (venv symlink ожидаем), новый ключ не создаётся. Если selected уже не4, QA5/source/data root заняты либо guards не прошли — остановиться и проверить actual evidence; sequence автоматически не повышать.

```sh
python3 -B - <<'PY'
from pathlib import Path
import hashlib,json,os,stat,struct,subprocess
root=Path('/Users/vokinsilok/DevGame'); prep=root/'work/s3-t3-launcher/meshy-prep'
m=json.loads((prep/'requirements.json').read_text()); plan=m['planned']; qa=Path(plan['release_root'])
def sha(p):
    with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
for group in ('public_input_sha256','unchanged_launcher_delivery_control_sha256','qa_public_before','normal_preservation'):
    assert all(sha(p)==h for p,h in m[group].items())
for p,w in m['normal_install_marker_witness'].items():
    f=Path(p);assert not f.is_symlink() and f.exists()==w['exists'];assert not w['exists'] or sha(f)==w['sha256']
assert json.loads((qa/'selected.json').read_text())['sequence']==4
actual=root/'work/s3-t3-launcher/actual-meshy-qa5'; binding=actual/'ready-binding.json'
assert sha(binding)==os.environ['S3_MESHY_BINDING_SHA256']
b=json.loads(binding.read_text());source=Path(plan['packaging_source_future'])
assert b['root_reviewed_ready'] is True and b['source']==str(source) and b['arch']=='universal2'
assert b['links'] and all(sha(p)==h for p,h in b['links'].items())
assert not any(p.is_symlink() for p in (source,*source.parents)) and not any(p.is_symlink() for p in source.rglob('*'))
assert {str(p.relative_to(source)):sha(p) for p in source.rglob('*') if p.is_file()}==b['files']
assert sha(source/plan['entrypoint_required'])==b['entrypoint_sha256'] and sha(source/'s3-build.json')==b['marker_sha256']
with (source/plan['entrypoint_required']).open('rb') as f:header=f.read(1024)
magic,count=struct.unpack('>II',header[:8]);assert magic in (0xcafebabe,0xcafebabf) and count==2
stride=20 if magic==0xcafebabe else 32
assert {struct.unpack('>I',header[8+i*stride:12+i*stride])[0] for i in range(count)}=={0x01000007,0x0100000c}
assert not (qa/plan['release_id']).exists() and not Path(plan['fresh_data_root']).exists()
old=qa/m['current_qa']['release_id'];assert sha(old/'manifest.json')==m['current_qa']['immutable_release_manifest_sha256'] and sha(old/'macos-universal2-client.tar')==m['current_qa']['immutable_artifact_sha256']
for name in ('selected.json','dev-trust.json'):
    fd=os.open(actual/('before-'+name),os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with os.fdopen(fd,'wb') as f:f.write((qa/name).read_bytes())
env={k:v for k,v in os.environ.items() if k in {'PATH','HOME','USER','LOGNAME','TMPDIR','LANG'} or k.startswith('LC_')}
# Root-only existing signer/public-match guard; no private bytes in output.
guard="""from pathlib import Path
import hashlib,json,os,stat
from cryptography.hazmat.primitives import serialization
p=Path('/Users/vokinsilok/DevGame-local-s1/signing.pem');s=p.lstat()
assert not any(q.is_symlink() for q in (p,*p.parents)) and stat.S_ISREG(s.st_mode) and stat.S_IMODE(s.st_mode)==0o600 and s.st_uid==os.getuid() and s.st_nlink==1
t=json.loads(Path('/Users/vokinsilok/DevGame-local-s3-qa/releases/dev-trust.json').read_text());assert t['channel']=='TEST_ONLY' and t['minimum_sequence']==4 and set(t['keys'])=={'s1-local-dev-01cf683821f6223e'}
pem=serialization.load_pem_private_key(p.read_bytes(),password=None).public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)
assert hashlib.sha256(pem).hexdigest()=='671177bdd8203ab81b94f128bda2a931995ba7815538417dd08b5d337b690040' and pem.decode()==t['keys']['s1-local-dev-01cf683821f6223e']
"""
subprocess.run([plan['python'],'-B','-c',guard],check=True,timeout=15,env=env)
subprocess.run([plan['python'],'-B',str(root/'apps/common-server/package-s1.py'),'--source',str(source),'--entrypoint',plan['entrypoint_required'],'--os','macos','--arch','universal2','--release-id',plan['release_id'],'--sequence','5','--root',str(qa),'--private-key',plan['private_signer_path_metadata_only']],check=True,timeout=180,env=env)
assert all(sha(p)==h for p,h in m['normal_preservation'].items())
for p,w in m['normal_install_marker_witness'].items():
    f=Path(p);assert not f.is_symlink() and f.exists()==w['exists'];assert not w['exists'] or sha(f)==w['sha256']
assert sha(old/'manifest.json')==m['current_qa']['immutable_release_manifest_sha256'] and sha(old/'macos-universal2-client.tar')==m['current_qa']['immutable_artifact_sha256']
assert json.loads((qa/'selected.json').read_text())['sequence']==5
print('QA5_PUBLISHER_EXIT0_NORMAL29_QA4_PRESERVED_PUBLIC_POSTCHECK_PENDING')
PY
```

Далее root публично проверяет `release_delivery.verify_manifest` (tools/release-delivery): existing public key/public PEM SHA671177…, TEST_ONLY, selected/release5, minimum_sequence5, trust_until==expires_at, valid issued/expiry≤7days, descriptor payload hash canonical. macos/arm64 select_variant должен выбрать universal2, exact entrypoint/new executable SHA/new marker SHA из reviewed binding, все inventory files и tar size/SHA. Сохранить actual packaging record и post selected/trust/manifest/artifact hashes. Повторить normal29/marker witness и **старый QA4 manifest+tar SHA из requirements**; before-selected/trust4 сохраняются как исторические. Упаковка сама не означает install/native PASS. Timeout/partial publisher — retained evidence, без слепого повторения.

Runtime координирует root. Пока main49 работает на controller41656, второй не запускать. После его actual cleanup/promotion/build использовать ровно один matching owned t3-r1 common5280/world7977; при необходимости обычный `python3 tools/s3/run-isolated.py up --run t3-r1`, без prepare/reset/trace/fault. Controller уже задаёт QA release root; endpoint current читает selected с диска на каждый запрос. Root проверяет loopback descriptor именно QA5/5/new payload hash и real runtime SHA/PID/log/full Linux13 binding. `tools/s1/run-local.py`/normal5080 не использовать; внешний HTTP не расширять.

GUI запускать напрямую с fresh data root и чистым env, после публичной проверки QA5. Не `open -a`/не повторный старый процесс:

```sh
python3 -B - <<'PY'
from pathlib import Path
import os,subprocess
data=Path('/Users/vokinsilok/DevGame-local-s3-qa/launcher-meshy-r1');assert not data.exists() and not data.is_symlink();data.mkdir(mode=0o700)
env={k:v for k,v in os.environ.items() if k in {'PATH','HOME','USER','LOGNAME','TMPDIR','LANG'} or k.startswith('LC_')}
env.update(DOTNET_ROOT='/Users/vokinsilok/.dotnet',DEVGAME_COMMON_URL='http://127.0.0.1:5280',DEVGAME_RELEASE_TRUST='/Users/vokinsilok/DevGame-local-s3-qa/releases/dev-trust.json',DEVGAME_LAUNCHER_DATA_ROOT=str(data))
fd=os.open(data/'launcher.log',os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'w') as log:
    child=subprocess.Popen(['/Users/vokinsilok/DevGame/apps/launcher/Builds/S3/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher'],env=env,stdout=log,stderr=log)
    print('QA launcher PID',child.pid,flush=True)
    try:code=child.wait(timeout=600)
    except (KeyboardInterrupt,subprocess.TimeoutExpired):
        child.terminate()
        try:child.wait(timeout=10)
        except subprocess.TimeoutExpired:child.kill();child.wait()
        raise SystemExit(124)
raise SystemExit(code)
PY
```

Обычный маршрут: «Установить / проверить / восстановить» → signed installed status → «Войти» существующим synthetic49 → «Запустить игру» → реальный QA world catalog → normal Continue → actual spawned owner/avatar и игровой кадр Meshy. Credential root вводит приватно из client-49.json, без командной строки/логов/кадров пароля. Main49 lease к этому моменту clean; worldowner0 не используется. Development-кнопку/env/bypass не включать, seed/kit не выдавать, V/B/PTT/Vox не нажимать. Текущий microphone source перед capture требует PTT или UserEnabled&&Vox; голос не проверяется.

Install≤180с/login UI≤30с/admission≤60с/child stop≤10с/GUI≤600с. Истечение — FAIL/диагностика, не увеличение лимита. `installed-client/{state,committed,ready}.json` exact между собой, release5/sequence5 и hashes signed payload/artifact/manifest; pending отсутствует. `versions/<Version>/tree/DevGameS1.app/Contents/MacOS/DevGameS3` и фактический запущенный child — exact новый executable, не old Mac25/preview binary. StartVerified делает revalidate и держит install use lease до exit; ticket/bootstrap идут через nonce stdin/stdout, не env/argv. Подтверждать по настоящим кадрам и child path/exit, а не одной status строке.

«Завершить игру» → actual child exit → «Завершить прежнюю сессию»: этот UI делает fresh authenticated sessions/current; ожидается «Активной игровой сессии нет». Если появился dialog об активной сессии — Cancel/FAIL clean, а не объявление cleanup. Источник UI объединяет null/stopped/expired: отдельно записать точный root-observed server state, если нужен claim именно revoked; bridge гасит ошибки revoke. Затем «Выйти» → закрыть GUI. Лишь root останавливает свой controller, если другим маршрутам он не нужен. Повторить normal29/QA4 preservation; private0700/0600 evidence, bounded log tail≤64KiB, hashes/версии/кадры/lease/exit без tokens. Forced kill/timeout не равен clean. Этот маршрут не закрывает весь repair/cancel/rollback/concurrent update/disconnect matrix или полный T3.
