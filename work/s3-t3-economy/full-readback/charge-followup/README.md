# Actor0: ordinary Hands → detector off → свежий charge readback

**STAGED, не выполнено.** Здесь только новый route JSON0600 и offline/source evidence. Продукт, active helper/runner, исходный ECON capture и `verify` не изменялись. Заряд не refill/reset, текущее меньшее значение не повышается. Исходный `OFFLINE_MISMATCH` остаётся temporal nonmatch, а не доказанным дефектом потери данных.

Из frozen captures actor0 выбрана существующая root Rifle в Weapon; её UID/template/parent совпадают в production-decoded typed snapshot и actual native inventory. В том же инвентаре Detector находится в Hands, Battery принадлежит этому Detector. Идентификаторы — только в `actor0-hands-route.json` и `selection-private.json` (0600, каталог0700); stdout их не печатать.

## Почему возможен расход после final native ответа

[S1Dedicated.cs:347](/Users/vokinsilok/DevGame/apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs:347): `Capture` при `s.Detector` вычитает реальное elapsed со времени `DetectorChargedAt`. `SavePose` копирует состояние, вызывает Capture, коммитит и сдвигает эту временную базу. Final owner `view` проецирует текущий committed inventory и сам не фиксирует будущий disconnect. `Close` (строка641) отзывает authority, но оставляет detached тело на120с и делает SavePose. `StepSurvival` продолжает тики detached тела до VulnerableUntil; `S2PersistenceServer.FreezeDetached` делает ещё один финальный SavePose перед despawn. Lease cleanup не означает, что detached simulation уже закончилась.

[S2SurvivalServer.cs:184](/Users/vokinsilok/DevGame/apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs:184): новый обычный Hands сначала Capture текущего состояния, затем `S2Rules.ProposeHands` (строка199), устойчивый WriteSurvivor и `AcceptSurvivor` (строка289). AcceptSurvivor вычисляет `s.Detector = HandsId!=empty && HandsId==DetectorId && charge>0` и проецирует `DetectorActive`. Rifle в Hands даёт false без прямой записи заряда. `ProposeHands` переставляет только slots: прежний Detector в Storage, выбранная Rifle в Hands; задержка `S2Catalog.HandsSeconds=.6` и серверные проверки сохраняются.

Разница исходных зарядов ≈121.76041с согласуется с таким временным окном; runtime timing/DetectorActive для исходной точки не захвачен. Поэтому причина считается source-supported hypothesis, не окончательным runtime доказательством. PG версия выше native у всех четырёх, captures сделаны в разное время.

## Что потребует route

Всего10 шагов: snapshot precondition conscious/awake/no pending action → ordinary arrival continue → close menus → fresh view before → `S2Action.Hands` на existing Rifle UID с новым заранее сохранённым operation → fresh view after → snapshot ACK → bounded6s wait → fresh stable view → final owner snapshot. Per command5–20с, total120с; existing launcher выполняет свой bounded stop/revoke/logout cleanup.

Перед Hands проверяются тот же owner publicId, wallet и все21 UID с template/parent/quantity/H/M/WaterMl/bolt/chamber/contamination/slots;22-го item нет. Nonbattery charges точные. Current Battery charge разрешён только ≤ уже сохранённого меньшего PG1741.7994, затем after≤before. После Hands Rifle slot=Hands, Detector slot=Storage. Для actual Hands требуется совпавший owner LastActionOperation/result1 и настоящий ACK `ack_observed=true`. Новый operation ещё не использовался этим пакетом; первый actual запуск должен иметь before LastActionOperation≠Hands operation. Повтор с тем же routeId/operation — replay, не fresh retest.

Через6с Battery charge обязан точно равняться fresh after view, а final owner inventory snapshot — stable view. Это bounded native стабильность заряда, не durable PG proof. Immediate snapshot сохраняет ACK без преждевременного требования уже доставленного NetworkList; slots проверяются в actual after wire DTO и в final snapshot после ожидания.

Текущий helper не пишет `player.DetectorActive.Value` и HandsId/DetectorId отдельными полями. Поэтому прямой runtime NV detector-off **не проверен**. Реальное сочетание ACK + actual Rifle/Detector slots, вместе с указанной production формулой, даёт source-backed conclusion. При требовании прямого NV proof минимальное дополнительное QA observation — readonly owner `DetectorActive.Value` в существующем Snapshot под нынешними synthetic guards; оно здесь не добавлялось и требует нового client build. Fake ACK/commit не создаются.

Arrival сначала заблокирован при Dead/Unconscious, поэтому маршрут не должен respawn/выдавать kit. В реальном server `spawn-select continue` у живого владельца сохраняет original тело/items; даже safe fallback у живого берёт original.Copy, ApplyKit находится только в ветке dead. В route нет seed/reset/выдачи/repair/charge writes и нет выстрела.

## Команда владельца после review

**Только headless**. Existing `gameplay-probe.py` CLI не имеет text-only opt-in и не передаёт `--s3-comms-text-only`; route JSON не может подменить этот факт. `--headless` добавляет `-batchmode -nographics`; текущий `S2Microphone.Update` сначала проверяет `Application.isBatchMode` и возвращает до `Microphone.Start`. В текущем source PTT/VOX guard также расположен до Start. Это source proof; отдельного binary instrumented microphone proof нет. Rendered запуск этим пакетом не разрешён; при необходимости text-only запуска нужен отдельный узкий launcher opt-in, active здесь не менялся.

Следующий блок **не выполнялся**. Он откажет при изменении staged route, runner/helper/прочитанных source pins или Mac23 executable и передаст publicId из private route без печати:

```sh
python3 - <<'PY'
from pathlib import Path
import hashlib, json, subprocess, sys
root = Path('/Users/vokinsilok/DevGame')
base = root / 'work/s3-t3-economy/full-readback/charge-followup'
manifest = json.loads((base / 'manifest.json').read_text())
for group in ('staged_pins', 'source_pins', 'binary_pins'):
    for name, expected in manifest[group].items():
        actual = hashlib.sha256((root / name).read_bytes()).hexdigest()
        if actual != expected:
            raise SystemExit('CHARGE_FOLLOWUP_PIN_CHANGED')
route = base / 'actor0-hands-route.json'
data = json.loads(route.read_text())
if data['qa_ordinal'] != 0 or data['headless_required'] is not True:
    raise SystemExit('CHARGE_FOLLOWUP_SCOPE_CHANGED')
client = root / manifest['client_executable']
raise SystemExit(subprocess.run([
    sys.executable, str(root / 'tools/s3/gameplay-probe.py'),
    '--run', 't3-r1', '--ordinal', '0', '--client', str(client),
    '--route', str(route), '--expected-owner', data['expected_owner'],
    '--headless', '--seconds', '120',
], cwd=root).returncode)
PY
```

Не объявлять route complete закрытием charge mismatch. После successful actual root проверяет before ACK≠new operation, actual after/final slots и источник/evidence timestamps, затем делает **новый отдельный readonly actor0 PG capture** после device-off/cleanup. Требуется exact fresh final native ↔ новый PG charge, wallet и все UID/item fields, без подмены первоначальных capture/verify. Отдельно сохранить новый summary/входныеSHA и связь с original temporal nonmatch. Полный T3/полный exact charge PASS до адресного retest не заявлять.

## Выполненная проверка

Только JSON schema/private modes, AST существующего runner и offline binding выбранного item к обоим actual captures; source inspection указанных веток. Новые ACK samples не фабриковались. PG/native/apps/Unity/сервисы не запускались. `manifest.json` фиксирует source/binary/input SHA и staged status. Raw verify/capture остаются исходными.
