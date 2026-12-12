# Offline readback полного ECON

Проверяющий читает только уже сохранённые JSON и ссылается на собранную production `ScenarioFixture.dll`. Он не вызывает entry point fixture, store, SQL, HTTP, Unity или native клиент. `capture.py`, исходные capture и продукт не менялись.

Фактический результат: **OFFLINE_MISMATCH**, exit1. Последний полный отчёт — `result-20261031T-offline-v2/summary.json`: 4103 успешные проверки, четыре персонажа, 80 предметов, семь документов мира, одно точное расхождение `EXACT_CHARGE_SECONDS`. Идентификаторы и значения расхождения находятся только в private `differences.json`.

У actor0 Battery: PG `ChargeSeconds=1741.7994`, native final `charge=1863.55981`; значения различаются и как production Single. Остальные 76 неводных charge и три WaterMl/charge alias совпали точно. Проверка не добавляет epsilon и не исключает батарею ради PASS. `S1Dedicated.Capture/SavePose` расходует заряд при активном detector; захваты сделаны в разное время и версии PG выше native. Это возможное объяснение, **не доказанная причина** различия. Снимок не объявлен полностью совпавшим. Первая попытка `result-20261031T-offline-v1` остановилась на этом же поле; в v2 проверяющий сохранил mismatch и довёл остальные независимые сравнения до конца. Старый результат не заменён.

## Что сверено

- Capture summary и все девять данных проверены по SHA; native summary закреплён за `11c467dcf999f730debd2fa89dff7c2099b1fdb868a759ede9e0b143fbb93723`. Fixture binary должен совпасть с декодером фактического capture. После сравнения проверяются повторные SHA всех прочитанных входов.
- Для ordinals0..3: purpose/run/world, readonly inspection, foreign namespace missing, row account==snapshot character; каждый реальный final owner operation связан с native summary, response.server и owner publicId. PublicId и money совпали точно у всех четырёх.
- Все 80 UID уникальны и принадлежат соответствующим owner inventory. Точно совпали production template/slot enums, parent, quantity, H, M, WaterMl, contamination, bolt/chamber. Charge сравнивается побитно после чтения как production Single; integer поля — без преобразования в float. Native Water `charge` по реальному projection равен WaterMl; отдельного native Water ChargeSeconds нет.
- Семь typed документов имеют правильные world/EntityId/Kind/format и отсутствие чужой namespace строки. Вызываются production validators economy/auction/society/storage/progress/spawn. Для administration нет public общего validator: проверены world, owner0 и обязательные collections; это не полный аудит всех admin values.
- Состав отряда1/2, leader1, native member publicIds, отсутствие pagination и обе native treasury проекции совпали с persisted society. У0/3 group=null. Обе storage containers прошли production validation/owner check; они пусты. Live auction owned trees отсутствуют. Captured union =80, дубликатов нет.
- Текущие auction escrow reserved/pending credits всех четырёх и pending reward-right ID совпали с native. Конечный R2 lot связан с настоящими listing и technical-cancel operation, persisted status Issued/outcome TechnicalCancellation, seller/recipient1, administrator0, EscrowsReleased, Item=null, исторические bidders2/3, PendingCredits пуст. Native assertions refund/whole-tree-issue/replay присутствуют в закреплённом summary. Это сопоставление конечного состояния и фактических операций, не exact replay ledger/history proof.
- PG GeneralXP и все production S3Skill XP сохранены как типизированные observations с диапазонами. Production GeneralLevel равен native self.level. Точный native XP и XP-изменения не заявлены.

## Входы и повторение

Текущие входы: `../capture-20261031T020151` и `../../t3-r1-economic-native-r2-eae5eb86c03d`. Сохранённые snapshots не отражают будущие R8/COM мутации. Verifier не делает новый capture.

Из корня репозитория, только с локальным SDK/cache:

```sh
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true dotnet restore work/s3-t3-economy/full-readback/verify/Verify.csproj --configfile work/s3-t3-economy/full-readback/verify/NuGet.Config --ignore-failed-sources -p:NuGetAudit=false --nologo
dotnet build work/s3-t3-economy/full-readback/verify/Verify.csproj --no-restore --configuration Release --nologo
dotnet work/s3-t3-economy/full-readback/verify/bin/Release/net10.0/Verify.dll --help
dotnet work/s3-t3-economy/full-readback/verify/bin/Release/net10.0/Verify.dll --capture work/s3-t3-economy/full-readback/capture-20261031T020151 --native work/s3-t3-economy/t3-r1-economic-native-r2-eae5eb86c03d --out work/s3-t3-economy/full-readback/verify/result-NEW-NAME
```

`--out` обязан отсутствовать; существующий результат не перезаписывается. На фактических входах ожидается exit1 с одним charge mismatch, не PASS. Исполнение допускается только macOS/Linux: входные private файлы0600, capture/native dirs0700, новые result dirs0700 и файлы0600. Stdout содержит только статус/counts/path, исключения — безопасный код. `observations.json`, `differences.json` и `input-sha256.json` содержат приватные данные и не публикуются.

Выполнено: cache-only restore, Release build **0 warnings/0 errors**, безопасный help и CLI reject, actual offline compare. Проверяющий не подключался к БД/сервисам и ничего не мутировал. `manifest.json` фиксирует source, verifier/decoder binaries, read decoder sources, inputs и результаты.

## Границы

Native не передаёт Origin и Water ChargeSeconds отдельно. Typed before для доказательства неизменного первоначального body нет: body только наблюдён в PG и хеширован в private observations. Union не включает оставшиеся46 characters, corpses и глобальную историю. Terminal Issued lot отсутствует в final native lots DTO. Нет exact history rehash/replay ledger, полного admin-value audit, exact native XP, полного T3 или приёмки владельцем. Расхождение заряда остаётся открытым до отдельного объяснения/проверки владельцем; текущие данные не заменять новым gameplay состоянием.
