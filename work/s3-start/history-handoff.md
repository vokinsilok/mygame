# S3 bounded history — передача координатору

30.10.2026. Реализовано; исходники освобождены. Компиляция, тесты, Unity и сервисы этим пакетом не запускались. T3/нагрузка не подтверждены.

## Файлы

Новый `apps/unity/DevGame/Assets/DevGame/S1/Server/S3HistoryServer.cs` + meta GUID `8f1208f55a3d409ca5463de8a19f8fd2`. Изменены только разрешённые `Server/S3EventsServer.cs`, `Runtime/S3Progress.cs`. Root `State.Definitions`, PreparedDefinitions/ApplyPreparedDefinition и их API сохранены. Root pipeline/Commands/Calendar не правились.

## Подключение root

1. В CommitS3Work: **`await PrepareS3History(work);` до сериализации/сравнения Realm.Documents**, затем существующий `entities.AddRange(work.AdditionalEntities)`. Method уже подключён в CommitS3EventsAsync с `raw.Entities.Count` как reservedEntitySlots.
2. Для каждого trusted event root shop/другого механизма под s3Lane: **`await VerifyS3EventUnclaimedAsync(eventId)` до ApplyEvent/ApplyProgress**, затем `AddS3EventReceipt(work,authoritativeEvent)` (Unix уже задан work.Now), затем доменное применение. Main legacy eventhelper уже выполняет этот порядок. PrepareS3History отвергает новый ProcessedEvent без staged event receipt: `S3_EVENT_RECEIPT_REQUIRED`.
3. Clock может заменить50 доменных вызовов одним **ReportPlayedSecondsBatch(state, characters, actor, operation, now, IDictionary<Guid,long> elapsed, access, settings)**. Один Begin/Copy/Done, каждый интервал1..3600 и загруженный character проверяются; один parent operation. Никакого XP/ретро-времени.

## Архив и транзакция

`PrepareS3History(S3Work,int reservedEntitySlots=0)` работает только над work.Realm и work.AdditionalEntities. До32 дополнительных history/legacy-claim writes за вызов, учитывается общий лимит128 entities и число core documents. Все history entities добавляются в **тот же WorldTransaction**, в котором runtime cache сокращён. SQL delete/tombstone для истории отсутствует. Failed/replayed proposal не устанавливается сверх существующего commit/readback контракта.

ID batch: DeterministicId(work.Operation, `s3-history:<kind>:<chunk>`), kind `s3-history-*`, format1. Envelope содержит world/operation/time/kind и полные исходные DTO/source IDs. Обычный chunk≤256KiB; один крупный цельный record допускается отдельным chunk до4MiB, выше — явный отказ. Ничего не усекалось ради passed.

Архивируются старые записи сверх последних200:

- terminal auction lots только Issued/Deleted; Active/Pending/escrow не трогаются;
- Completed runs только с полностью полученными всеми предметными наградами, вместе с полными RewardRights и связанными provenance snapshots;
- Society.Audit, Storage.Audit, Progress.ReputationEvents.

При lot.Item→null дополнительный `auction-custody` архив сохраняет прежнее полное UID-дерево сразу, даже пока terminal lot остаётся среди200 последних. Иначе к поздней архивации lot исходные UID уже отсутствовали бы. У старых terminal lots, чей Item был обнулён до данного кода, несуществующие исторические данные не выдумываются.

Полностью выданное право переносится в archive, не уничтожается в SQL. Любые невыданные права/предметы/активные условия/сроки остаются runtime и сохраняют семантику. Profiles.CompletedQuestIds и earned access не удаляются. После staged полного run archive убирается **только этот run ID** из EligibleRunIds; ItemId/ProducerId/EventId/ObtainedUnix/Quantity не обнуляются. Public RemoveArchivedCompletedRuns проверяет terminal/full claim и foreign references до/после; вызывать отдельно без полного archive в той же транзакции нельзя.

Новый CompletedGroupQuestIds хранит уникальные выполненные quest IDs группы без списка всех прохождений. Личное разовое задание запрещается по неизменяемому CompletedQuestIds, общее — по group map; удаление старого runtime Run не позволяет получить разовую награду заново. Старые group completions добавляются в map при архивации, новые — при Complete.

## Дедупликация и bounded cache

Каждый новый trusted event имеет entity ID **DeterministicId(event.Id, `s3-event-receipt`)**, kind `s3-event-receipt`, ExpectedVersion0, format1. Receipt содержит actor, operation, event ID и полный trusted event. ReadEntity перед применением отвергает уже известный ID; ExpectedVersion0 защищает также от concurrent writer. Основной durable operation ledger сохраняет защиту original operation даже после eviction cache.

ProcessedOperations сокращается до4096 только после записи удалённых ID в history. ProcessedEvents — до4096, кроме обязательных pins: live provenance EventId, все retained RoleEventId и текущие reputation log refs. PinnedProcessedEvents/ValidateForPersistence сохраняют строгие foreign refs. Прежние cache-only event IDs перед eviction получают отдельный durable legacy claim либо проверяют существующий; claim+архив ID+runtime removal фиксируются совместно. Legacy claim не выдумывает отсутствующий actor/event payload, а помечает LegacyCache.

Bootstrap bounded: максимум128 candidate lookups и32 дополнительных writes за одну операцию; очень большой прежний cache очищается последовательными commits. Пока claim/archive не помещаются в бюджет, ID остаётся в cache. Новые normal операции добавляют немного events и укладываются в этот бюджет. Никакой потери durable дедупа при частичном bootstrap нет. Pure engine для retained IDs продолжает явно отвергать повтор.

## Допуск после live data edit

Submit и Complete повторно проверяют текущие MinimumLevel/MinimumNpcReputation активного run.Definition. В group Complete проверяются также потенциальные получатели. ApplyEvent при несовпадении требований пропускает только quest contribution/eligible run provenance данного квеста, сохраняя сам законный S2 результат/XP/репутацию/другие задания. Уже полученные права неизменны. Структура data-editor API не менялась.

## Опасные границы / непроверенное

- Active/pending runs, невыданные награды, retained proof, completed quest/access profiles не сжимаются и не очищаются. Если сами protected данные превышают4MiB, явный S3_HISTORY_PINNED_OR_ACTIVE_DOCUMENT_SIZE. Нормализация расходуемых/уничтоженных UID за пределами подключённых действий — отдельная задача, здесь доказательства не уничтожались.
- Failed runs не архивируются этим пакетом: поручение ограничено Completed/fullyclaimed. Многократно создаваемые failed runs/custom definitions и новые runtime виды истории требуют отдельного явного правила.
- Слишком крупный отдельный archive record (>4MiB с envelope), custody transitions сверх доступного write budget, либо общий entity limit завершаются явным отказом без частичного commit.
- Recent200 поддерживается в пределах32write chunk budget; при очень большом исходном backlog старые строки остаются до следующих commits. SQL история/claims намеренно растут.
- RestoreSurvivalWorld сейчас читает все generic entities с payload. После50active8h большой history/receipt объём может замедлить startup: filtered-kind paging для harvest/npc-stock/corpse/world-ban — root/store scope и отдельная performance проверка.
- Новые типы core documents автоматически проверяются по Documents/S3DocumentNames, но semantic archive для будущих Spawn/других журналов не выдумывается. Administration.RecentAudit уже bounded200 и полные audit entities создаёт root pipeline.
- Обязательны общий compile и T3 сценарии: archive+crash/replay атомарность; >4096 events/operations и ancient duplicate; legacy claim backfill; pinned provenance/role refs; частичные награды/неповторяемая цепочка; custody UID; live requirements; batch clock;50active8h/размеры/restart. Пока не проверено.
