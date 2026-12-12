# E01-R1 / combat-readback69 — RELEASE source only

Узкий followup того же T4. Writer освобождён после freeze. Исполнитель не менял active, не запускал Editor/Unity, compile/tests/services/PG. Mac68 compiled не является deliverable/PASS R1; actual compile/native/PG replay после этого пакета — Root.

## Scope и baseline

Только3 существующих C# targets и narrow patches; существующие3 `.meta` byte-exact, новых Unity assets/meta нет:

- `S1/Server/S3AcknowledgementServer.cs` — добавлен один приватный trusted character readback helper и using Tasks.
- `S2CombatServer.cs` — ReloadCombatParticipants, его один prior caller, typed recovery catch и quarantine-safe finally.
- `S4PopulationCombatServer.cs` — два существующих prior paths и их finally guards.

Preimages взяты с **actual ACK68 + Root ack-cleanup70**. `PINS.json` содержит exact before/after/patch/meta SHA. Root5380 fault-port correction, strict IsS3AcknowledgedAcceptance, quarantine и весь остальной helper сохранены дословно. S3Events/World/SavePose/lane corrections не пишутся. Не применять исторические released68 полные копии.

## Исправление

`ReadbackS3AcknowledgedCharacters(operation, actor, binding, prior, retained)` не принимает caller State/Version. Два population callers передают actual prior из уже выполненного PG lookup; для S2, где прежний lookup давал только PersistedOperation envelope, helper сам загружает соответствующий WorldTransactionResult. Actor/result binding и exact receipt-written IDs/positive unique minimum versions проверяются. Если world receipt отсутствует/не того типа — recovery, а не разрешение произвольного snapshot.

Helper сам выполняет реальные `store.LoadAsync(worldId, character)` по receipt-written IDs. Проверяет saved version≥receipt minimum, encoded CharacterId, BodyId, текущий format6 exact decode→encode bytes; note fingerprint сравнивается с canonical hash. Более новая saved version допустима как current DB readback; более новая live/note версия не откатывается.

До первого RAM assignment для всех online targets проверяются current/retained session character/body/version и hash across await. Same-version different body/bytes, изменившаяся необъяснимая generation или несовпадающий существующий ACK proof закрывают операцию quarantine. Новый session может только совпасть с уже проверенными stored bytes/version/body; offline session не создаётся. Нет yield между финальной проверкой и присваиванием State/Version/new exact-reference ACK note.

**Это отдельный DB-verified reconciliation путь**, а не ослабление AcceptSurvivor. Произвольный caller clone по-прежнему не проходит неизменённый reference/hash guard. Загруженный самим helper stateB получает собственный доказанный noteB, поэтому реальный тот же version/hash теперь принимается без ложной quarantine.

Никакого full realm reload, изменения document/entity-version cache, lane acquisition, geometry/space/vehicle reconciliation, нового Apply, damage/HP/XP/ammo/выстрела или store write нет. Transient Zone settings берутся из текущего realm только для нового частного decoded state. Это важно для population prior path без s3Lane.

## Три существующих callers

1. `S2CombatServer.ReloadCombatParticipants`: проверенный старый combat envelope/owner передаёт operation+receipt bytes; helper получает World receipt и actual latest chars. Accept/corpse/mutant refresh происходит только после trusted adoption. Nonwritten actor из прежнего participant read-cache не публикуется.
2. `S4PopulationCombatServer.DeliverS4PopulationImpact` prior branch: actual prior + victim/impact binding. Trusted adoption предшествует прежнему ReloadS4Population/Accept.
3. `S4PopulationCombatServer.ApplyS4PopulationHit` prior branch: actual prior + shooter/hit binding. Trusted adoption предшествует прежнему ReloadS4Population/Accept/ProjectS4Population.

Последующая fallible publication ошибка переводится в существующий общий quarantine + typed committed recovery. Успешный replay не проходит повторно через Apply/damage/XP. S2Combat typed committed recovery отмечает hit completed и удаляет очередь вместо Failures++/pending retry. Все названные finally сохраняют Busy/offline ownership при ACK quarantine; `s4WorldGate.Release()` остаётся безусловным. Другие ordinary cleanup/retry пути сохранены.

## Интеграция / пределы

Root применяет3 narrow patches после exact before/meta guards, сверяет after hashes, затем одна согласованная compile/census69. Обязательные зависимости уже active: ACK68/Root70 helper types и текущий S3Events result/Session note. Новых asmdef/контрактов/SQL нет. Поддерживаются текущий format6 и существующий legacy decode с canonical hash; helper не проводит migrations/запись сохранений.

Здесь проверены только source/diff/byte guards, включая дословную сохранность строгого clone guard и Root-corrected остального ACK helper. C# не компилировался; actual same-version combat replay и owned PG/fault evidence нужны Root. Адресный retest — существующие3 prior branches после обычного успешного combat ACK, те же bytes/version без повторного damage/XP и без ложной quarantine. Реально большая live version/body не должна откатиться. Произвольная свежая caller Copy/Decode вне этого helper по-прежнему должна отвергаться. Новая широкая QA матрица не назначается; E01/R1 не объявляется закрытым этим source-пакетом.
