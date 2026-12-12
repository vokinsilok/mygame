# S3 — точки появления и комплекты

30.10.2026. Writer завершён, файл свободен координатору. Новый `Runtime/S3Spawn.cs` и `.meta`; существующие файлы, S2Survival, сцены и Editor не менялись. Server partial не понадобился. Pure C#, Serializable POCO, без UnityEngine/внешнего I/O.

## Состояние и API

`S3SpawnState{Format=1,ServerId,PersonalRights,GroupRights,KitIssues}`. Добавить седьмой typed документ в realm/Copy/Documents/restore/commit. KitIssues — один последний guard на персонажа, не журнал всех body ID. Операционный ledger/аудит/receipt/atomicity остаются общему world commit. Мутации выполняются только на deep clones; исключение отбрасывает всё предложение.

- `CreateState(Guid serverId)`.
- `CreateDefaultSettings(Guid serverId)` возвращает подготовленный каталог и `Society` профиль. Root должен подставить актуальный SocietySettings, если изменяет уровни/лимиты.
- `Available(state,society,actor,now,access,settings)` — единый список `Points/Kits` для входа после рестарта и respawn. Только чтение.
- `ResolveSelection(state,society,actor,now,requestedPoint,requestedKit,access,settings)` — независимо заменяет недоступную точку/комплект базовыми; возвращает копию Point, KitId, PointFallback/KitFallback, BaseAlternatives и русское Message. Ничего не выдаёт, XP/деньги/права не меняет.
- `Purchase(state,society,characters,actor,operation,now,kind,definitionId,access,settings)` — личная покупка/продление, полный платёж личными деньгами. Kind Point/Kit.
- `PurchaseGroupPoint(state,society,characters,actor,operation,now,pointId,access,settings)` — постоянное право группы, из казны.
- `GrantReward(state,actor,operation,now,completedUnix,sourceRunId,kind,definitionId,durationSnapshotSeconds,access,settings)` — trusted эффект завершения задания. Immutable expiration строго `completedUnix+durationSnapshot`, без пересчёта от now/current settings. Повтор существующего SourceRunId с другим end отклоняется.
- `GrantGroupPoint(state,society,issuer,groupId,operation,now,pointId,sourceId,source,access,settings)` — trusted source Administration/GroupQuest/Territory.
- `RevokeGroupSource(state,issuer,groupId,sourceId,operation,now,access,settings)` — отзыв конкретного источника, не всех прав точки. Выход автора ничего не отзывает.
- `Validate(state,settings)`; `PruneExpiredPersonal(state,now)` может удалять только уже истёкшие личные права. Активные ends не переписываются. История выдач и дедупликация старых grant — durable receipts root.

`S3SpawnSettings`: ServerId, Society, BasePointId="camp", BaseKitId="base", GroupPointMinimumLevel=3, GroupPointPrice=10000; bounds PersonalRights256/GroupRights128/KitIssues128; Points<=256, Kits<=128. Эти начальные caps достаточны для 50 активных актёров S3 и защищают размер world document; рост persistent населённости требует планирования хранения, не удаления чужих прав/guard ради passed.

## Trusted access

`S3SpawnAccess`: **ServerId,ActorId**, Level, CurrentGroupId, CurrentGroupLevel, SupplyOperatorNear, CanGrantRights, Reputation(dictionary npcId→int), CompletedQuests(list), AccessibleBunkers(set<Guid>), AvailableTerritories(set<Guid>).

Root заполняет из authority/progression/current membership/lease/геометрии. Клиент ни одно поле access/proof не задаёт. Текущие groupId/уровень сверяются с society; устаревший контекст отклоняется. CanGrantRights — флаг только для серверного эффекта доверенного источника, не UI-разрешение обойти условия.

Выражение доступа: `S3SpawnClause` содержит MinimumLevel, MinimumGroupLevel, RequireMembership, RequiredGroupId, ReputationId/MinimumReputation, RequiredQuests, RequirePersonalRight, RequireGroupRight. Внутри clause AND, список Alternatives OR. При покупке своё ещё отсутствующее право рассматривается как будущий результат, остальные текущие требования сохраняются.

## Баланс и подготовленный каталог

- camp=(0,.09,6), backup=(0,.09,380): две бесплатные бессрочные базовые точки, без условий; coordinates root может привязать к авторской spawnA.
- road=(0,.09,180): личное право1000/7 календарных суток **либо** право текущей группы уровня>=3.
- base: бесплатный полный стартовый комплект S2 (карабин/2 магазина/60 патронов, одежда/рюкзак/нож, питание/вода/бинты/аптечка/детектор/батарея).
- reinforced: личное право2000/7 суток; полный комплект с бронежилетом/шлемом/рацией+батареей,120 патронами,4 бинтами/2 аптечками. Валидные уже существующие templates, слоты, крепления, заряд, вода, качество. Нет денег/XP в комплекте.
- Renewal добавляет текущую новую длительность к `max(now,максимальный ещё действующий end данного личного права)`, включая действующую наградную выдачу. Изменение настроек не сокращает существующие права.
- Group point: групповой уровень>=3, SpawnPoints и финансовое TreasuryServices через существующий `S3SocietyRules.SpendTreasury`; ручное TreasuryWithdraw не нужно. Купленная точка принадлежит группе независимо от покупателя.
- Личные покупки/renew только при SupplyOperatorNear и персонаже в сознании. Групповая покупка доступна через меню из любого места (GRP-004), без требования близости снабженца.

Prepared point поддерживает BunkerId и OutsideX/Y/Z: root проверяет CanEnter, добавляет BunkerId в AccessibleBunkers, после выбора открывает visit через storage RegisterInteriorSpawn. Точки не ограничены бункером. TerritoryId пока только prepared ID; root добавляет в AvailableTerritories лишь текущие владения вне боя. Для territory grant SourceId должен совпасть с TerritoryId. Бои S4 не реализованы.

## Новое тело и защита от бесплатной повторной выдачи

1. Root фиксирует **один now UTC** для всей операции, проверяет задержку смерти, актуальные права и геометрию.
2. Выбирает безопасную точку. При недоступной выбранной пробует BaseAlternatives, включая pending NLR последней смерти, все активные NLR, hitbox/проходимость и ограничения территории. Если безопасной стартовой нет, оставляет в меню с причиной. Domain Resolve проверяет права, но не Unity physics/NLR.
3. Получает `newborn=S2LifeRules.ProposeRespawn(current,newBodyId,DateTimeOffset.FromUnixTimeSeconds(now),x,y,z)`.
4. Сразу создаёт `proof=S3SpawnRules.ProveNewBody(serverId,newborn,operation,now)`. Proof требует новую NLR с DeathOperationId текущей смерти и ActiveUnixSeconds==now; это запрещает произвольную ретровыдачу старому телу. Возвращает ServerId/CharacterId/BodyId/DeathOperationId/OperationId/CreatedUnixSeconds и полный InventoryFingerprint. Proof не отправлять и не принимать от клиента.
5. `ApplyKit(spawnState,society,newborn,actor,operation,now,requestedKit,access,proof,settings)` повторно проверяет актуальный доступ комплекта, независимо делает fallback base, проверяет полный fingerprint и guard. **Заменяет** временный baseline S2, не дописывает второй набор. UID всех новых вещей deterministic по BodyId/KitId/ItemKey, вложения следуют подготовленным parent keys.
6. Новый character, Spawn.KitIssues guard, visits/NLR и operation receipt пишутся **одним** world commit. Base комплект тоже обязательно проходит ApplyKit/guard. Повтор той же operation/body возвращает AlreadyApplied без предметной мутации; другая operation на это тело запрещена. Та же смерть не используется для второго нового body.

**ChooseArrival живого персонажа/послерестартовый вход:** использовать тот же Available/Resolve для точки и актуальных условий, затем только pose/visit commit. Не вызывать ProveNewBody/ApplyKit, не менять вещи/состояние, не выдавать kit заново. Выбор kit можно хранить для следующего нового тела; права в момент respawn проверяются заново. Никакого создания предметов из одного Resolve.

## Проверка и оставшееся

Private compile-only project `/private/tmp/devgame-s3-spawn-compile.Hnqdz3/SpawnCompile.csproj` включает реальный S3Character и pure S1/S2/Society/Storage/Spawn. Финальная версия с guard-правками скомпилирована: 0 ошибок, 0 предупреждений (20,84с). Никакого запуска DLL, тестов, сервисов или Unity не было. Это не T3 и не доказательство gameplay.

Root ещё связывает седьмой документ, UI покупки/общий список, reward access snapshot, единый now/receipt/новое тело, безопасные point reservations/NLR и визиты bunker. Нет отдельного server adapter, боёв территорий и native показа в этом scope.
