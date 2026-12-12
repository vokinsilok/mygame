# S4 Territories — передача

07.11.2026. **Написано; НЕ собиралось; НЕ проверялось в игре; независимого review не было.** Только `work/s4-staged/Territories/`; active apps/scenes/contracts/CURRENT/frozen40 и данные не менялись. Новых тестов, компиляции, Editor/import, сервисов и скачиваний не запускалось.

Три C# файла и стабильные `.meta` находятся в `source/Assets/DevGame/S1/Runtime/`: `S4Territories.cs` (Format1 state/DTO/profile), `S4TerritoryRules.cs` (серверный цикл), `S4TerritoryRewards.cs` (доход/вклад/выдача/проекции). Входные и выходные SHA — `MANIFEST.json`. Статически сверены реальные объявления используемых S3 API; это не доказательство компиляции.

Реализован связный путь объявления с казной/резервом → подтверждение союзников → FIFO по конфликтующим main groups/территории → бой после MSK-окна и ровно25мин boot-подготовки → eligibility/шкала/таймаут → владение/отмена остальных атак/refund. Поддержаны снижение лимита, сохранённый остаток/прогресс, pending refunds S3, точные накопленные доли дохода разных владельцев/ставок с cumulative rounding, раздельный вклад сторон, top5 с равными, immutable личные права и частичное получение предметов.

Точки следующей интеграции:

1. Добавить Territories Format1 в существующий `S3Realm`/`Documents`/версии (`Server/S3WorldServer.cs:20…34,245…280`); весь клон Society/Progress/Characters и S4 сохраняется одним `WorldTransaction`, при исключении целиком отбрасывается.
2. Dedicated вызывает `BeginRun` с новым RunId и проверенным BootUTC/monotonic. `Advance` принимает непрерывные проверенные интервалы; группировать их до checkpoint/критичной операции, без БД на каждый physics frame. Перед сменой членства/допуска сначала закрыть предыдущий интервал на том же клоне.
3. После outcome commit и при boot немедленно автоматически выполнять `PendingAwardBatch` → `RequiredAwardCharacters` → загрузка/lock offline+online → `DeliveryBatchOperationId` → `DeliverAwards` → общий durable commit. По прямому решению координатора пакет≤128, существующий предел не меняется. Все равные получили entitlement в исходном commit; derived perrecipient receipt+Delivered+деньги/XP/rep/access фиксируются атомарно. Login/menu не запускают выплаты; crash продолжает pending, повтор не платит снова.
4. UI получает `PublicTerritories/PublicBattles`, приватную `VisibleProgress` и только свои `PersonalRewardRights`. Notices отправляются только после commit текущим online recipients без offline-догонки. Системные команды клиенту не доступны.
5. Подключить фактические combat/heal/rescue результаты к `RecordContribution`, существующий общий120s combat к `ClaimItems`, повторный `ServiceAccess` к commit торговли/spawn; mainNPC assignments/NLR/admission — только серверные. Снабжение использует тот же каталог основного NPC и `SupplyRestockDelta`.

Точные правила clock/receipt/batching, сохранённые рутинные решения и ограничения — [INTEGRATION.md](INTEGRATION.md). Узкий долг: существующий public S3 spend требует TreasuryServices; отдельное право Attacks оплачивается коротким тем же spend/drain/audit алгоритмом с реальным инициатором, до будущего извлечения общего helper. Долговременный archive/retention истории и receipts ещё связать с существующим миром, сохраняя pending и бессрочные предметные остатки.

Не выполнены integration/promotion, UI/репликация/контент, автоматический server delivery loop, реальная привязка NPC/spawn, independent review, compile/gameplay/restart/conflict/масштабные проверки T4. Это не полный С4 и не T4 PASS.
