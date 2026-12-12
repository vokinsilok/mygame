# S4 CorpseSpace — исходное пространство тела

07.11.2026. **Написано source-only. Не интегрировано, не компилировалось, не тестировалось, не проверено в игре; независимого review нет.** Изменения только в `CorpseSpace/`. Active apps/packages/scenes/CURRENT, БД, сохранения и runtime не менялись. Unity/compiler/тесты/сервисы/UI/download не запускались. Это source packet, не завершённый игровой S4.

## Путь данных

`S2Corpse.Format=4` сохраняет прежний binary inventory codec3 и дописывает `Space: Unknown/Surface/Room`, server-authoritative `WorldId`, точный `RoomId`. Форматы1…3 читаются как **Unknown**, без выдуманной поверхности. Некорректные комбинации world/room/space отклоняются. UID, граф предметов, quantity/Origin/bolt/chamber/charge/H/M/water, BodyId, death operation, внешность, поза и исходный часовой TTL сохраняются. Loot и перенос позы копируют scope; expiry пишет tombstone с исходным `record.FormatVersion`, не помечает старый payload как4.

Единственный central helper `PrepareCorpseScopes(raw, beforeStorage, poststates)` вызывается на окончательно собранном request:

- `DurableWorldFrames.PrepareS3EventCommit`: после vehicle pose preparation, истории и AdditionalEntities; **до** возврата prepared.Request и immutable frame seal. `beforeStorage=baseline.Storage`, тот же world snapshot, из которого подготовлена смерть. Попадают ballistics/melee, S2 physiology/Zone/durable world frames и NPC→player impact. NPCwriter согласовал этот seam; PopulationHost не менялся и не создаёт второй corpse/ownership helper.
- `CommitS3Work`: после vehicle collision/AdditionalEntities и до первой durable отправки. Исходный `s3Realm.Storage` ещё удерживается под той же s3Lane. Это покрывает collision death и carried-part custody.
- `RegisterDeathLocked`, только startup до s3Ready: читает durable storage document до первого corpse commit. Отсутствующий document в S4 — явный отказ, а не Surface. Доказанно прежний S2 без storage document допускает Surface. Recovery родителей выполняется раньше этого writer.

Для нового corpse expectedVersion0 проверяются связка EntityId/owner/body/death-operation/timestamp/death-pose, dead poststate с пустым inventory, участие того же персонажа в request и исходный TTL. Затем scope берётся из **исходных** authoritative Visits: отсутствие посещения — Surface; единственный визит — конкретный существующий room, включая bounded closed-room grace. Дубликат/пустой/missing room и mismatch закрывают подготовку. Позднее место владельца после respawn не читается. Уже существующие legacy bodies не обогащаются по владельцу.

**Никакой отдельной scope-транзакции/ACK для новой смерти нет.** Тело/items/dead character/progress/cursor идут в исходном общем request. `CommitWorldDurableAsync`, sealed frame pages и recovery не пересобирают scope и не выполняют новые mutable проверки. Исторический sealed request также не переписывается ради нового формата; неизвестные тела из него остаются закрытыми до штатного разрешения.

## Показ, обыск и повтор

Вместо широких S4 `[]`/MIGRATION_REQUIRED guards стоят точные gates: record format/id/TTL/WorldId, известный scope, точный authoritative visit, только затем дистанция. Surface/Room и два разных Room никогда не совпадают при одинаковом XYZ. Unknown и отсутствующий room не показывают shell или inventory. `SendItemInspection` для тела повторно получает canonical cached corpse и проверяет scope/range, а бессознательный target-path не менялся. Health/голос не затронуты.

Loot берёт s3Lane и busyEntities, перечитывает durable corpse, повторно проверяет same-space/TTL/range/session/body непосредственно перед первой отправкой. Новый request неизменяем на uncertain retry. Ранний маршрут `LootCorpse` передаёт повтор в `FinishSurvival`, который **сначала** читает и связывает старый successful receipt, до arrival/control/new-scope/life gates и до Capture. Изменённый item/target/part отвергается прежним receipt binding; после успешного повтора предмет не выдаётся повторно.

## Legacy: настоящий игровой admin resolve

Автоматической миграции нет: в payload1…3 нет доказанного исходного пространства. Не используются owner/current visit/nearXYZ. Unknown body/items не удаляются и не переиздаются ради миграции; обычный исходный TTL продолжает действовать.

Маршрут после интеграции: **Мир / RP → Управление → Исходное пространство старого тела → Загрузить первые страницы**. Только локальное право **Мир**, не глобальное право лаунчера. Read-only `admin-corpse-scope-view` выдаёт private страницы максимум32 unknown bodies и32 существующих rooms с курсорами. В списке нет inventory, чужого health/голоса, биографии или raw owner identity. Администратор выбирает тело и Surface/существующий room, указывает установленное основание и подтверждает конкретные corpse version/admin revision/destination. Это уже исходник работающей формы S3Hud и серверных handlers, не CLI и не обещание будущей кнопки.

`admin-corpse-scope-resolve` принимает только полный набор corpse/version/revision/space/room/reason; проверяет право мира, ревизию, текущую durable версию, Unknown, исходный TTL, существование room; держит entity lock до завершения. Только scope меняется через `WithSpace`. Тот же CommitS3Work пишет corpse, администрационный revision, operation receipt и отдельный durable audit с основанием и before/after scope. ACK-loss повтор обрабатывает прежний intent receipt до новых прав/версии/Unknown gates и обновляет corpse cache без нового изменения. Неуспех CAS требует обновления и нового подтверждения; права/позу/новый death-space игровой клиент не задаёт.

## Композиция и ограничения

`COMPOSE_BASELINES.json` — точный per-target parent и frozen before/after SHA; активный fallback `S2Life` захвачен один раз, повторных чтений fallback не было. Parents: WorldLifecycle manifest **ce5ae8b7…**, DurableWorldFrames **c1c41187…**, WorldHost **63860b35…**, VehicleAuthority **43c19113…**. Existing meta/GUID сохранены. `copy_mapping` содержит **только** новый `S2CorpseSpaceServer.cs` и его `.meta`; остальные10 targets меняются `integration.patch`. VehicleTransactions — target после первоначальной установки родительского нового файла VehicleAuthority. Предложения/shared hunks нельзя применять целыми файлами поверх Root timing43 или PopulationHost WIP: Main объединяет точные hunks, сохраняя queue/timing, lifecycle, NPC и durable preparation. `prepare_sources.py` пишет лишь локальные proposed из frozen bytes; `finalize_packet.py` формирует diff/пины.

**Применять пакет целиком:** снятие временных guards без format4/helper/restore/loot/admin частей недопустимо. Packet не разрешает promotion во время T3 HOLD. До T4 прочитаны адресные API/пути и вручную просмотрены исходники; выполнена упаковка хешей/diff, без компиляционной, структурной или игровой проверки.

В единых T4 обязательны compile client+dedicated, независимое review и реальные routes: две комнаты/Surface с совпадающим XYZ; все death paths (ballistics/melee/physiology/Zone/NPC/vehicle collision); death→restart до/после seal и каждого batch, unknown ACK; restore→respawn→другая комната с прежним corpse; UID/item-state/TTL/XP/custody audit; known/unknown/missing/mismatch rooms; приватность inspection; legacy1/2/3 и invalid format4; локальные права/admin pagination/version/CAS/replay/audit; loot старого successful receipt после room change/respawn/expiry/admin resolve без дубля. Старые прямые domain fixtures для ProposeLoot должны явно задать known scope через WithSpace. Общие нагрузки100→250→500/8h и остальные T4 остаются у Main; результатов здесь нет.
