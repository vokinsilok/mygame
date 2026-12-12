# S2 WORLD — checkpoint

28.10.2026. Реализован server-only generic atomic persistence в существующем `PostgreSqlCharacterStore`; игровой домен не импортируется. Область: packages/com.devgame.world. Сервисы/БД/живые сохранения не изменялись.

## Контракт

`CharacterWrite(characterId, expectedVersion, formatVersion, state)`; `EntityWrite(entityId, kind, expectedVersion, formatVersion, payload, tombstone=false, expiresAt=null)`; `WorldTransaction(serverId, actorCharacterId, operationId, characters, entities, result)`; `CommitWorldAsync(request, token)` → `WorldTransactionResult(ActorCharacterId, Characters, Entities, Result, Replayed)`. Элемент версий — `CommittedWorldVersion(Id, Version)`.

1..2 разных персонажа, actor включён в записи; 0..2 разных сущности. Версия 0 означает создание, иначе CAS; следующий номер +1. State/payload 1..4 MiB, result ≤1 MiB. Kind — 1..64 печатных ASCII без пробела, неизменяемый при update. DTO копируют bytes/списки. UTC expiry нормализован до микросекунд PostgreSQL. Tombstone сохраняет opaque payload, строка не удаляется; payload после истечения определяет домен. Журнал сохраняет fingerprint предложенного состояния, версии и result, а не полную историю предыдущих payload.

`ReadEntityAsync(serverId, entityId, token)`; `ReadEntitiesPageAsync(serverId, afterEntityId, limit, token)` (limit 1..256, UUID cursor) возвращают также истёкшие строки/tombstones. Автоматического удаления нет: корень домена обязан обработать календарное истечение до admission. `LoadWorldOperationAsync(serverId, operationId, token)` возвращает сохранённый `WorldTransactionResult` с Replayed=true; старый одиночный receipt в этом API вызывает явную ошибку. Старый `LoadOperationAsync` сохраняет совместимость и видит actor/result новых операций.

## Атомарность и совместимость

SQL `003-world-transaction.sql` добавляет entities и nullable operations.world_receipt без сброса данных; SQL001/002 и старые fingerprints не изменены. Existing loader `tools/s1/local.py:133` уже читает sorted `NNN-*.sql`, правка не потребовалась. Миграция к живой БД не применялась.

Namespace operations(server,operation) и operation advisory lock общие с прежним CommitAsync. Новый marker fingerprint отделяет тип запроса; actor и весь semantic request (канонический порядок ID, CAS, format, bytes, kind, tombstone, expiry, result) хешируются. Повтор изменённого запроса отвергается; сохранённый receipt возвращает те же версии/result даже после следующих изменений строк. OperationId задаёт ключ, поэтому не входит в fingerprint отдельно.

Порядок записи/блокировок: characters UUID canonical N ordinal ASC (совпадает с PostgreSQL UUID ordering), затем entities ASC. Создания также в этом порядке; kind сменить нельзя. Старый resource commit блокирует character перед resource, новый generic commit resources не блокирует. Любой CAS/ошибка до commit откатывает все writes/receipt; synchronous_commit=on установлен локально. Неопределённый исход Commit требует повторить тот же request/operationId. Deadlock/retry framework не добавлен.

## Проверка и далее

`dotnet build packages/com.devgame.world/Build~/World.Compile.csproj --no-restore -v:q` и Provider.Compile.csproj: 0 предупреждений/ошибок. Это neutral compile, не T2. Не проверены: реальный PostgreSQL migration/replay/CAS/concurrency/restart и Unity gameplay. Значимые интеграционные проверки — в T2. Следующий шаг координатора — death/aid/loot orchestration через согласованные pure proposals game_s2, затем общий T2. Новым .cs/.sql добавлены Unity .meta; существующие GUID не менялись.

## Добавление transfer для corpse loot

`WorldResourceMutation.TransferOwnership(string key, long expectedGeneration, Guid itemUID, Guid expectedOwnerCharacterId, Guid newOwnerCharacterId)` добавлен последним enum kind без перенумерации прежних. В `WorldTransaction(..., byte[] result, WorldResourceMutation optionalResourceMutation = null)` последний аргумент/свойство поддерживает именно TransferOwnership; новый владелец обязательно включён в character writes, оба владельца разные/nonempty. Legacy CharacterCommit явно отвергает transfer, сохраняя прежние Claim/ConsumeAndReform.

При null fingerprint не меняется. При transfer в fingerprint добавлены marker/kind/key/gen/UID/оба владельца. Внутри общей транзакции после characters/entities и до journal выполняется resource CAS: exact current+Owned+generation+UID+oldOwner → newOwner. Generation/UID/state/events неизменны; current и history представлены одной resource_generations row, поэтому их owner согласован. Receipt и transfer атомарны, конфликт откатывает всё. Порядок locks — characters → entities → resource, совместимый с legacy characters → resource. Смерть owner не меняет; перенос выполняется при loot. SQL/миграции/живые процессы не менялись. Provider neutral compile после изменения: 0 предупреждений/ошибок; реальная DB проверка остаётся T2.

## Identity и retirement

Добавлен `WorldIdentityWrite(Guid characterId, string callsign, string publicId)` и последний optional аргумент `WorldTransaction(..., optionalResourceMutation=null, WorldIdentityWrite optionalIdentityWrite=null)`. Identity разрешён только actor из Characters. Callsign хранится с исходным регистром после Trim; NormalizedName=ToUpperInvariant для unique. Допустимы латиница, русский алфавит/Ё, цифры, пробел, дефис, подчёркивание, длина 3..24; legacy `Игрок-16hex` проходит. Public ID — строго `DG-` +32 lowercase hex, immutable после first bind. `ReadIdentityByCharacterAsync(serverId, characterId, token)` / `ReadIdentityByPublicIdAsync(serverId, publicId, token)` возвращают server-only `WorldIdentityRecord(CharacterId, Callsign, PublicId)` без account ID.

Schema004 добавляет identity directory с unique(server,normalized_name/public_id). Каждый identity writer берёт per-server advisory lock до записи characters/entities/resources, проверяет занятую нормализованную строку до обновления: WORLD_CALLSIGN_TAKEN, public conflict/изменение → WORLD_PUBLIC_ID_TAKEN/IMMUTABLE (DBConcurrencyException). Имя/state/journal атомарны. Null identity не меняет прежний fingerprint; nonnull включает display/normalized/public/character.

`WorldResourceMutation.RetireOwned(key, expectedGeneration, itemUID, ownerCharacterId, eventID)` требует владельца среди Characters. В общей транзакции exact Owned/current/gen/item/owner CAS меняет state на Consumed с prepared_event_id и consumed_operation_id, сохраняя current/gen/UID/owner/formed-event. Новое поколение/UID не создаётся, таймера respawn нет. LoadResourceAsync понимает current Consumed. Старый CharacterCommit явно отвергает RetireOwned. Fingerprint retire включает событие/владельца/UID/gen/key/kind.

Важно: исходный SQL002 table-level lifecycle CHECK запрещал consumed/current. SQL004 заменяет `resource_generations_check` на idempotent named v2, допускающий retired current Consumed и прежний consumed noncurrent. SQL002 не изменён; история сохраняется. Применение к БД не выполнялось. World+Provider neutral compile после этого пакета — 0 warnings/errors. DB migration/rename race/rollback/retire/restart и gameplay остаются непроверенными до T2.
