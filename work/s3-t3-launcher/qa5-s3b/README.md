QA5 offline ACTUAL: purpose-built release_delivery package_variant/sign/verify_manifest/verify_artifact выполнены с canonical Frozen Mac29,312files=311app+genuine s3-build.json. Existing TEST_ONLY RSA3072 signer прочитан только для подписи и public-match, не создан/не переписан/не выведен. Итог в offline-summary.json; весь шаг10,145с, deadline360с/nice10, Python3.12.13/cryptography50.0.2. GUI/install/admission/Metal не запускались и не считаются PASS.

Release `release/s3.0.0-dev-qa-macos-r5`: tar SHA91a3c289a7658031ea1426baf306d63a66321897effa5c68afce44be6ca062e3; signed manifest SHA5160b726b742fca71d7363828cac5166e4c2cb9b670a1d1a470ba34f40e3dc90. Signature PUBLIC verify, tar members/inventory/modes/hash, macos/arm64→universal2 variant и все312 source hashes exact. New source chain: signed evidence=e77b2e2c… FROZEN_BUILD_HASHES→source456cc07c7d7…; executable1b6845c3…/real markerb2bc77c8…/com.devgame.s3/3.0.0.

НЕ опубликовано: shared QA5 directory отсутствует, shared QA4 selected4/trust4 и immutable QA4 exact, normal S2 selected29/trust/release/install markers exact; отчёт хранит before/after public hashes. package-s1.main/publish не вызывались. Old meshy-prep2b97… остаётся historical plan; прежние preview/builder gates разрешены данным настоящим frozen candidate, не изготовлением marker.

`config/selected-proposal.json` — готовое canonical public тело localQA descriptor5. `config/dev-trust.json` — отдельный TEST_ONLY trust5 с тем же public key и revocations, срок совпадает с подписанным payload; shared trust не заменяется. `config/launcher-environment.json` содержит только loopback5280, отдельный trust, DOTNET_ROOT и fresh data root внутри qa5-s3b. Fresh data root ещё не существует; installer создаст его у root. Нет токенов, паролей, bootstrap, DB/secret keys, Development/probe/bypass env.

Следующая мутация — только root после того же review, ниже команда **не выполнялась**. Она копирует immutable bytes без re-sign/repack, атомарно выбирает localQA5, оставляет shared trust/QA4/normal S2. Сначала проверить SHA promotion-plan и итогового packet manifest из handoff; если destination уже есть/selected не4/guards изменились — stop и inspect, не bump sequence/не перезаписывать.

```sh
python3 -B - <<'PY'
from pathlib import Path
import hashlib,json,os,shutil,uuid
root=Path('/Users/vokinsilok/DevGame/work/s3-t3-launcher/qa5-s3b')
def sha(p):
    with Path(p).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
plan=root/'promotion-plan.json';assert sha(plan)==os.environ['S3_QA5_PROMOTION_PLAN_SHA256']
p=json.loads(plan.read_text());qa=Path(p['destination_root']);dest=qa/p['release_id']
assert not dest.exists() and not dest.is_symlink()
assert all(sha(q)==h for q,h in p['guard_before_sha256'].items())
assert sha(p['selected_body_path'])==p['selected_body_sha256']
incoming=qa/('.qa5-reviewed-'+uuid.uuid4().hex);incoming.mkdir(mode=0o700)
for name,h in p['release_files'].items():
    source=Path(p['stage_release'])/name;assert sha(source)==h
    fd=os.open(incoming/name,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
    with source.open('rb') as src,os.fdopen(fd,'wb') as out:shutil.copyfileobj(src,out,1048576);out.flush();os.fsync(out.fileno())
    assert sha(incoming/name)==h
assert all(sha(q)==h for q,h in p['guard_before_sha256'].items())
os.rename(incoming,dest)
temporary=qa/('selected.json.'+uuid.uuid4().hex+'.pending')
fd=os.open(temporary,os.O_WRONLY|os.O_CREAT|os.O_EXCL|os.O_NOFOLLOW,0o600)
with os.fdopen(fd,'wb') as f:f.write(Path(p['selected_body_path']).read_bytes());f.flush();os.fsync(f.fileno())
assert sha(qa/'selected.json')==p['guard_before_sha256'][str(qa/'selected.json')]
os.replace(temporary,qa/'selected.json')
assert all(sha(q)==h for q,h in p['guard_before_sha256'].items() if q!=str(qa/'selected.json'))
assert sha(qa/'selected.json')==p['selected_body_sha256']
print('LOCAL_QA5_SELECTED_EXACT_BYTES_TRUST_QA4_NORMAL29_PRESERVED_GUI_PENDING')
PY
```

После actual root promotion — fresh loopback descriptor5/hash check. До него trust5 правильно отклоняет current descriptor4; GUI преждевременно не запускать. Ready archive/payload истекает через7дней от issued_at из offline-summary, при expiry нужен новый reviewed immutable sequence, не переподписывать r5 на месте.

Root ordinary GUI маршрут после clinical/rescue/foreground handoff: чистый env из config → новый launcher process (не Development) → установить/проверить → existing synthetic обычный account по root выбору → login → StartVerified installed child → catalog world/t3-r1 → Continue/admission actual owner/avatar → кадры/Metal. Install180с/loginUI30/admission60/childStop10/GUI600. Проверить state=committed=ready/release5/hashes/нетpending и child path из fresh installed tree/executable1b6845c3…; staged archive не запускать напрямую. Credentials вводятся приватно, сюда не читались.

Завершение: Stop→actual child exit→fresh sessions/current stopped/null/expired (не смешивать с подтверждённым revoke ACK)→logout→закрыть GUI. Own lease clean подтверждает root, затем повторить normal29/QA4 preservation. No PTT/Vox; Windows runtime исключён владельцем. Public signature/package PASS здесь не означает actual installer/GUI/native/visual/performance или общий T3 PASS.
