# S3 — передача общества и хранения

30.10.2026. Реализован чистый C#-домен в двух новых файлах Runtime: `S3Society.cs`, `S3Storage.cs`, рядом новые `.meta`. Существующие файлы не менялись. Unity, сборки, тесты и сервисы не запускались; выполнен адресный статический просмотр. T3 и игровая проверка остаются впереди. Writer завершён, файлы свободны координатору.

## Вызов и атомарность

- `S3SocietyRules.Apply(society,storage,IDictionary<Guid,ExpeditionState> characters,actor,operation,now,command,societySettings)` возвращает `S3SocietyResult`.
- `S3StorageRules.Apply(society,storage,characters,actor,operation,now,command,storageSettings)` возвращает `S3StorageResult`.
- `CreateState(serverId)` есть у обоих Rules; `Validate(state)` есть у обоих.
- `S3StorageRules.CreateDefaultSettings(serverId,societySettings)` создаёт каталог/геометрию начального профиля.
- Только **deep clones**, включая все списки внутри state/characters. Исключение отменяет весь proposal, даже если часть копий уже изменилась. Сервер проверяет долговечный receipt **до** Apply и атомарно пишет обе world entities, изменённых персонажей, eventeffects и receipt. Внутри домена самостоятельного журнала идемпотентности нет.
- Сериализуемые состояния имеют публичные поля, `Format=1`, `ServerId`. `S3StorageItem` — полный POCO-снимок всех полей предмета: UID/ParentId/Template/Slot/Quantity/Origin/Charge/H/M/WaterMl/Contaminated. Не использовать сериализацию внутренних setter `S1InventoryItem` как формат хранилища.

## Society commands

`S3SocietyCommand`: `Action`, `GroupId`, `TargetId`, `RankId`, `MarkId`, `SuccessorId`, `Kind(Faction/Squad)`, `Recruitment(Invitation/Application/Open)`, `Permissions`, `Name`, `Tag`, `Text`, `Amount(int)`, `Enabled`, `Destination`, `X/Y/Z`.

`Action`: Create, Rename, Recruitment, Invite, AcceptInvitation, ApplyToJoin, ApproveApplication, RejectApplication, JoinOpen, Leave, Kick, TransferLeadership, Dissolve, DefineRank, AssignRank, Deposit, Withdraw, SetTradeFunding, RequestContact, AcceptContact, RemoveContact, SavePersonalNote, DeletePersonalNote, SaveGroupMark, DeleteGroupMark.

Создание: GroupId default operation; новый RankId/MarkId default operation. Invite использует TargetId, принимает приглашённый сам. Заявка сохраняет согласие автора. Leave лидера требует SuccessorId, последний выходит через Dissolve. Первоначальный ранг всегда без полномочий; лидер обладает всеми. `S3SocietyMember.MembershipId` меняется при каждом вступлении и пригоден для exact tenure квестового вклада.

Права отдельны: Members, Applications, Ranks, TreasuryServices, TreasuryWithdraw, Warehouse, Publish, MapMarks, Quests, Attacks, Alliances, SpawnPoints, TradeFunding. Делегированный ранговый доступ не позволяет создать/назначить/изменить ранг с правами вне собственных.

Дополнительные методы:

- `Membership(state,character)`, `HasPermission(group,actor,permission)`, `Level/MemberLimit/TreasuryLimit/TradeBonusPercent/RewardBonusPercent(group,settings)`.
- `CheckedSpendByTrade(state,actor,amount,operation,now,settings)` проверяет текущее членство, TreasuryFunding и полный баланс, пишет audit. Manual withdraw не нужен. Выбор personal-first vs whole-treasury делает экономика до вызова.
- `SpendTreasury(state,groupId,actor,amount,operation,now,reason,settings)` требует TreasuryServices.
- `CreditIncome(...)` принимает только свободную ёмкость, `CreditRefund(...)` хранит полный излишек в PendingRefunds. Возвраты освобождаются при тратах/росте XP/обычных Apply. Для live увеличения лимита без новой операции можно выполнить серверную операцию с текущим профилем.
- `AwardExperience(state,character,baseXP,operation,now,settings)` — для результативных текущих участнических событий; `AwardGroupExperience(state,groupId,baseXP,operation,now,settings)` — явному получателю общего задания. Оба усиливают базовый XP текущим бонусом группы. Источник/однократность и правильный базовый XP определяет progression/server.
- `ShowDocuments(state,characters,actor,target,settings)`, `ContactDocuments(state,characters,actor,settings)` возвращают только publicId/callsign/biography. Контакт хранит прежний внутренний ID, имя перечитывается актуальное.
- `ProjectNavigation(state,characters,actor,connectedPositionTimes,now)` возвращает свои заметки/открытия, текущие групповые метки и живых текущих членов с позицией моложе 3 с, включая unconscious. При утрате группы result содержит пустую группу — клиент обязан очистить кэш.
- `DiscoverArea(state,actor,areaId)` — только trusted event после авторитетного триггера; личные открытия не рассылаются группе.

Trusted eligibility: `settings.Eligibility[characterId]` содержит ServerId, Level=1, RegistrarReputation, PlayedSeconds, IntroductoryChainCompleted, CompletedQuests, DiscoveredPlaces, Reputation(dictionary id→int). Сервер заполняет из progression, клиент не присылает. Рутинные пороги BAL-050/051/052 заданы defaults. InitialFactionRentPrice/InitialSquadRentPrice/InitialRentPeriodSeconds синхронизировать со storage-профилем до создания группы.

Для роспуска сервер поддерживает Group.TerritoryIds/AttackIds/DefenseIds/AllianceBattleIds/ReservedOperationIds. Непустые обязательства блокируют роспуск; TER-бои не добавлены. Казна и pending при разрешённом роспуске аннулируются с audit, история/метки сохраняются в архивной группе.

## Storage commands и trusted runtime

`S3StorageCommand`: `Action`, `BunkerId`, `EquipmentId`, `ItemId`, `EquipmentKind`, `PointId`, `RouteId`, `DestinationId`, `Permanent`, `Slot`.

`Action`: BuyPersonalBunker, RenewRent, UpgradeBunker, EnterBunker, ExitBunker, BuyEquipment, RenewEquipment, PlaceEquipment, RemoveEquipment, ExpandCupboard, DepositPersonal, WithdrawPersonal, DepositWarehouse, WithdrawWarehouse, DepositCupboard, WithdrawCupboard, Travel.

Перевод предметов перемещает **целое дерево**, нормализует только корневой Slot=Storage; UID/дочерние крепления/расход/происхождение сохраняются. Переполненное хранилище не очищается; изъятие разрешено при уменьшенном лимите. Доступ к обычному складу — физический плюс Warehouse, к шкафу — любой текущий участник внутри своего экземпляра комнаты.

- `RefreshCalendar(state,now,settings)` фиксирует один долг старой ставки до применения нового профиля. PaidUntil уже выданного периода не сокращается. Просроченное оснащение не удаляется, снятые lease продолжают идти. Renewal от max(now,end), просроченная комната — долг плюс новый период от now.
- `EnforceAccess(society,storage,characters,now,settings)` вызывается серверным tick/checkpoint и возвращает warnings, EvictAt, Evicted, NeedsSafeExit. Немедленный отзыв services выполняют сами permissions; после 30с позиция переносится только в серверный `settings.SafeExits[actor]`. Отсутствие безопасной точки явно отражается NeedsSafeExit, случайного переноса нет.
- `settings.SafeExits` сервер формирует из **сохранённого visit.Outside**; повторно проверяет проходимость/занятость/NLR, затем ближайший разрешённый старт. Domain независимо проверяет NLR. Данные не принимать из клиентского запроса.
- `RecordCombat(storage,actor,now,periodSeconds=120)` вызывать для каждой стрельбы и фактического нанесения/получения боевого урона, включая NPC/мутантов. `InCombat` доступен общей интеграции.
- `ServiceAvailable(...)` перепроверяет актуальные membership/ownerleft/lease/group levels; active production/repair completion обязаны повторить эту проверку перед commit.
- `RegisterInteriorSpawn(...)` открывает visit со стандартным наружным входом. Interior spawn pose сам выдаёт сервер.
- `settings.TravelReservations[operation]` — созданный сервером после проверки/резерва геометрии `S3StorageTravelReservation{ActorId,OperationId,RouteId,DestinationId,ExpiresUnixSeconds}`. Совпадение exact route/source/destination проверяет Apply. Перед commit root повторяет геометрию, combat/права; оплата/pose/закрытие visit — одна операция.
- В `Bunker.ProductionOperations` сервер держит незавершённые/неочищенные производства. В `RepairOperations` — текущий ремонт. Dissolve блокируется первым и очищает второе; координатор отменяет внешние ремонтные jobs тем же commit. Награды/аукционное хранение здесь не удаляются.

## Геометрия исходного профиля

| ID | Точка |
| --- | --- |
| storage-main / storage-road / storage-backup | (4,0,6) / (4,0,180) / (4,0,380) |
| shared / faction | (-6,0,6) / (-10,0,6) |
| guide-main / guide-backup | (8,0,6) / (8,0,380) |
| warehouse-bunker | local(-6,0,3) |
| bunker-guide | local(0,0,6), радиус12 плюс точная близость к установленному Guide |

У каждого Bunker сохранён InteriorOrigin=(1000+64·index,0,0), index выдаётся монотонно (начальный профиль до 1500 комнат). `InteriorPoint(bunker,local)` переводит относительные координаты. Entrance.Interior=(0,0,0), EquipmentSlots: x=-4/-1/2/5; z=6/9/12. Уровни открывают первые4/8/12 мест; при upgrade прежняя геометрия и размещения не меняются. Root визуализирует независимые floors/границы по сохранённому origin и фильтрует видимость по visit.BunkerId.

Faction получает собственный вход из `societySettings.FactionEntranceIds` (default один `faction`); занятый вход второму формированию не выдаётся. Для сценария двух factions координатор добавляет второй подготовленный AccessPoint/Entrance и ID в этот список. Shared используется личными/отрядными комнатами. Routes: camp-road (guide-main→backup), road-camp (guide-backup→main), bunker-main, bunker-backup; цена200. Условия альтернатив OR, внутри AND. Destination main=(0,0,6), backup=(0,0,380); root выбирает доступный резерв, NLR300м применяется в домене.

## Область покрытия и непроверенное

Код покрывает правила GRP-001..005; механизмы XP/бонусов GRP-006..007 через trusted события; BUN-001..008; TRV-001..002; COM-003; NAV-001..002 для контактов/заметок/меток/личных открытий и текущих координат. Источники общего XP, группы квестов, group spawns, публикации и полный discovery-каталог подключает координатор/домен progression. Отдельной команды административного создания группы без игровых порогов здесь нет: требуется интеграция авторитетного admin provisioning. UI, физическая валидация геометрии/безопасных hitbox, repair job cancellation, ejection tick, combat hooks, event exact-once, world entity storage, backup/recovery и T3 не проверены в этом write scope. Утверждения passed нет.
