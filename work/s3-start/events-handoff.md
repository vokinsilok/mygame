# S3 authoritative server events — передача

30.10.2026. Реализация передана координатору; назначенные исходники свободны. Самостоятельные компиляции, Unity, сервисы и тесты не запускались. T3 не объявлен пройденным.

## Изменённые файлы

Новый `Server/S3EventsServer.cs` + `.meta` GUID `a0ef5f58f3904722b578d1b80b9fe2dd9`. Изменены только назначенные `Server/S2PersistenceServer.cs`, `S2SurvivalServer.cs`, `S2WorkshopServer.cs`, `S2CombatServer.cs`, `S1Dedicated.cs`. Runtime/нейтральные packages/S3 root-файлы не менялись. Путь Server относительно `apps/unity/DevGame/Assets/DevGame/S1/`. Сохранены root S3ControlBlocked guards и нынешние две базовые точки появления.

## Контракт commit

`CommitS3EventsAsync(WorldTransaction raw, IDictionary<Guid,ExpeditionState> poststates, IList<S3AuthoritativeEvent> events, IDictionary<Guid,ExpeditionState> consumedBefore=null, Action<S3Realm> edit=null)` возвращает `S3EventCommitResult { Replayed, Characters, Versions }`.

Вызывающий уже удерживает Busy online участников. Helper сам берёт s3Lane, копирует typed realm/poststates, снимает provenance потраченных единиц (если явно передан consumedBefore), применяет trusted events через существующий ApplyProgress, включает изменившиеся JSON documents/GroupXp/storage obligations вместе с исходными writes/entities/receipt/resource mutation в **один WorldTransaction**. Единственный immutable request передаётся существующему durable retry helper. Fingerprint при неопределённых повторах не пересчитывается.

После подтверждения устанавливается realm + версии записанных documents. Failed proposal не устанавливается. Replay заново читает все `S3DocumentNames` и актуальные characters, строит realm центральным `CreateS3Realm(records,now)` и только после полного readback меняет cache/versions. Подготовленные локальные poststates при replay не принимаются. Добавление root 7-го document не требует отдельной ветки helper.

Raw CommitWorldDurableAsync остаётся raw: скрытого augmentation/cache override нет. `WriteSurvivor` теперь возвращает `Task<ExpeditionState>`; FinishSurvival явно получает `next=await WriteSurvivor(...)`. Gather/pair interactions/combat/S1 Execute также явно принимают `result.Characters[id]` и версии, прежде чем обновить Session/Project.

До переходов остались прежние operation/intent checks. Root подтвердил: LoadOperationAsync видит общую operations-таблицу и новые WorldTransaction receipts, поэтому S1 binary Receipt/ReadReceipt и прежние операции совместимы. Расширение OptionalResourceMutation Claim/ConsumeAndReform сделал root в нейтральном WorldTransaction/PG package; этот исполнитель packages не менял.

## Подключённые результаты

- S2 gather: новый предмет и уменьшение harvest stock коммитятся с GeneralXP5 + GatheringXP5, provenance UID/template/count/producer, quest event и GroupXp. Обычная продолжительность сбора умножается на Gathering time helper один раз. Целый дополнительный выход не выдумывается без рецепта.
- S1 artifact recovery: atomic Claim ресурса + предмет + GeneralXP5/ArtifactSearchXP5 + Gather event/provenance/GroupXp. Stash recovery аналогично GeneralXP5/GatheringXP5.
- Завершённые бинт/меднабор/профессиональный и полевой ремонт/обработка питания дают events, provenance нового результата и GroupXp. General/skill XP этих S2 действий уже начисляет домен; `AwardSimpleActionXp=false` исключает двойную награду. Processing не переопределяет происхождение старого UID.
- Результативные use/aid/station treatment/stop bleeding/rescue определяются по фактической разнице состояния. Self-heal не становится помощью другому. Rescue — действительное Unconscious→Conscious. Existing S2 XP не дублируется.
- Успешный fire сохраняет CombatUntilUnixSeconds≥now+120 и `WorldAction/fire`; выстрел сам по себе XP не выдаёт. Нереализованный/noop/replayed fire не даёт дополнительных наград.
- Player/knife/mutant hit: урон берётся из действительного уменьшения Parts HP либо persistent mutant HP; GeneralXP5 + WeaponsXP5 только за положительный результат другому/мутанту. Shooter и victim сохраняются совместно, CombatUntil обновляется обоим; при смерти corpse входит в тот же commit.
- Reputation snapshot формирования жертвы берётся при enqueue и сохраняется в CombatHit, учитывается только Faction. Damage milliHP и дополнительный kill находятся в одном event ID; HP округляется один раз до milliHP. Величина AttackPenalty по умолчанию0, отдельной неподтверждённой базовой штрафной константы не добавлено. Помощь не удаляет историю.
- Атака мутанта на персонажа фиксирует CombatUntil и `WorldAction/mutant-damage-taken`, включая смерть. До готовности S3 startup восстановление незарегистрированной старой смерти остаётся прежним raw commit.
- SharesChannel читает актуальное authoritative membership и kind Squad/Faction. Local/Anonymous маршруты и содержимое peer projection не изменялись.

Стабильные event actions: `gather`, `artifact-recovered`, `stash-recovered`, `craft`, `repair`, `process-nutrition`, `heal`, `stop-bleeding`, `rescue`, `fire`, `player-damage`, `mutant-damage`, `mutant-damage-taken`. Event IDs детерминированы от durable operation, client-supplied events отсутствуют.

## Оплаченный стол и обязательства

`S3RepairTableAvailable` проверяет current visit, конкретный equipment UID/bunker, дистанцию и ServiceAvailable на подготовке/окончании. Обычный мировой верстак сохранён. Paid jobs не переключаются незаметно на иной стол. В S2ActionJob сохранены `BunkerEquipment`, `BunkerId`; craft recipe/бинт/paid professional repair/processing фиксируют job.Request в ProductionOperations до продолжительного действия. Ремонт также записан в RepairOperations. Runtime PrepareDissolve уже отвергает непустые ProductionOperations — это общий барьер обязательств для обоих видов.

Награда/расход и снятие reservation завершаются совместно. Отмена/уход/закрытие окна/другая команда/disconnect/повреждение/смерть освобождают reservation, материалы при отмене не расходуются. Проверены адресным чтением async close/start races; игрового подтверждения нет.

Root требуется вызвать **`await RecoverS3EventReservations();` после `s3Ready=true` в RestoreS3World, до допуска игроков**. Startup PrepareCharacter уже отменяет прежние session crafts, job timers не восстанавливаются. Helper одним commit очищает прежние session ProductionOperations/RepairOperations без XP/материалов. Сейчас эти списки использует только данный session production; при появлении других долговечных видов производства recovery нужно сузить по типу/производителю. При обычном reconnect cleanup выполняет Close.

## Остаток для root / T3

Unity/C# компиляция всех изменённых server partials ещё не выполнялась этим исполнителем. Нужны единый integration build и T3: durable uncertain commit/replay, offline/close/start, concurrent shooter/victim/world stock, доли reputation, source provenance, группа/частичная награда, оплаченный стол/lease/visit/cancel/dissolve/restart. Корневой fix LockS3Work failfast при Busy устраняет прежнее lane→Busy ожидание; helper LockS3Work не вызывает.

Playtime checkpoint60s, новые spawn routes и клиентское отображение остаются root. Реальная игра/визуальный показ/нагрузка пока не проверены.
