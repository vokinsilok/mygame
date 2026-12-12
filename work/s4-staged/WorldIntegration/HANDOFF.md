# S4 — интеграция территорий в dedicated world

07.11.2026. **Написано; НЕ собиралось; НЕ проверялось в игре; независимого review не было.** Пакет source-only, active apps/packages/CURRENT, frozen40/build41, данные и два исходных пакета Territories/Vehicles не менялись. Тесты, compile/build, Editor/import, БД/сервисы/скачивания не запускались.

`source/Assets/DevGame/S1/Server/S4TerritoryServer.cs` и `S4TerritoryServicesServer.cs` — настоящие partial `S1Dedicated`, использующие существующие `store`, `sessions`, `s3Lane`, `S3Work`, `LockS3Work`, `CommitS3Work`, `CommitWorldDurableAsync`, `ReloadS3EventCommit`. `integration.patch` добавляет два world documents `territories/vehicles` в тот же `S3Realm` и вставляет адресные hooks в десять текущих файлов. Полные активные файлы не копируются. Старый restore40 `moved || (spawn-select && !Avatar.Ready)` сохранён.

Внутри patch: declare/cancel/invite/confirm/withdraw/renounce/claim и world-admin define/owner/limit/main-trader, строгие args/текущие права/revision/audit; публичные расписание/история с paging и приватные шкала/награды; online-only notices после ACK. Единственный новый групповой атрибут — `MainTraderId`, defaultEmpty означает недоступную услугу. Территориальный NPC — alias существующего `S3NpcTrader.StockOwnerId`, без своего запаса; supply использует штатный `TerritoryRestockBonusPercent`. Spawn включён через реальные `SpawnSettings/SpawnAccess`, `AvailableTerritories`, стандартные ResolveSelection/ReserveS3Point с NLR и повторной проверкой владения/боя. Центр территории — начальная серверная позиция её NPC/spawn, не forcepose персонажа.

Clock/наблюдения создаёт dedicated: BootUTC + Stopwatch, новый RunId, акторы из настоящих session/lease/avatar/physiology и `Vehicles[].Seats` с проверкой BodyId. Отключённые тела и неготовые входящие Avatar не считаются. Sample хранит интервалы в RAM без I/O; `Advance` закрывает их на клоне **перед** society mutation и подтверждёнными S3 events. Членство после закрытой границы применяется следующему хвосту; до успешного commit глобальный realm не заменяется, при ошибке хвост остаётся. Обычный checkpoint10s, чистый alarm по наблюдениям ставит critical begin/resume/capture/timeout в lane сразу, не ждёт checkpoint. Штатный shutdown сохраняет хвост; переполнение буфера не обрезает наблюдения, запускает штатную остановку. В мире без персонажей bootstrap откладывает запись до первого существующего character, сохраняя первоначальные BootUTC/RunId и25мин.

Автонаграды не зависят от login/menu. Outcome содержит все immutable rights, включая любые равные top5. После каждого durable world/event commit запускается pump; при старте и maintenance он повторяет pending. Пакет≤128 прав/персонажей, **commit actor — первый действительный получатель**, он обязательно входит в CharacterWrites; дополнительного служебного write нет. Rules actor остаётся отдельным стабильным `S4SystemActor`, недоступным клиентским actions. Batch operation получен из отсортированных right IDs; outer receipt — существующий `S3_INTENT_1` с hash server intent. Perrecipient derived operation/Delivered/Progress.ProcessedOperations и деньги/XP/rep/access фиксируются тем же commit. Потерянный ACK повторяет один immutable WorldTransaction; recovery не пересчитывает payload. Найденный prior сверяет actor/kind/intent, затем под штатными Busy/offline locks перечитывает committed realm/characters. Spawn-grants личной награды подключены к настоящему `S3SpawnRules.GrantReward` в том же payout commit.

Вклад привязан к существующему `CommitS3EventsAsync`: Combat уже имеет DamageMilliHp/Killed/TargetCharacter. В `SurvivalResultEvent` добавлено фактическое `HealedMilliHp` как положительная разность Parts HP до/после лечения, без округлённого Quantity; rescue даёт отдельный derived event. Оба попадают в общий commit с повреждением/лечением; повтор первичного receipt повторно вклад не начисляет. Поведение на точном совпадении последнего combat event и capture/deadline требует T4: при порядке этой версии сначала закрывается интервал шкалы, потом событие на его правой границе.

Внутренний новый Advance receipt не дублируется в Territories: его durable защиту даёт тот же immutable outer WorldTransaction. Вклад запускается **после** штатных VerifyS3EventUnclaimedAsync/AddS3EventReceipt, требует этот CAS0 typed receipt в AdditionalEntities и вместе с ним фиксирует очки. Новые дублированные S4 EventId/operation cache записи убираются только из текущего клона до первого commit; сохранённые receipts не удаляются. Это предотвращает отдельный быстрый рост S4 snapshot на каждом попадании, сохраняя первичные существующие гарантии. Клиентские S4 receipts и outcome/award/delivery записи остаются.

## Оставшиеся конкретные seams

- Применить patch только после отдельного ресурсного окна и проверки всех baseline SHA; скопировать immutable Runtime Territories/Vehicles и два новых Server файла с `.meta`. Здесь promotion не выполнен. S4 protocol/content version и клиентские меню/визуальные NPC/разметка ещё не сделаны; исходный пустой S4 catalog заполняется world-admin define, скрытого seed нет.
- VehiclePhysics должен изменять **этот же** `S3Realm.Vehicles`, закрывая S4 interval перед seat/body changes, и согласовать общий runtime epoch/restore/подтверждённые pose. Этот пакет не реализует езду, посадку, disconnect-unseat либо телепортацию. Eligibility уже читает действительный fleet-state, константы InVehicle=false нет.
- Профиль server bridge сейчас BAL-060…063 по умолчанию; изменение глобального S4 fee/duration/parallel/reward settings через текущие S3 admin Definitions ещё не заведено. Per-group ownership limit и territory rates/windows меняются реальными intents. Дополнительные будущие NPC-specific personal admission rules следует добавить в существующий TradeAccess; сейчас действует реальная S3 conscious/not-sleeping политика и текущая группа.
- Перед T4 связать365-дневный archive/retention и pinning S4 delivery/EventId receipts с имеющимся архивом; не удалять pending/бессрочные предметные остатки. Ограничения4MiB entity и стоимость full clone/validation/history не проверены. Переполнение существующего int wallet сохраняет entitlement pending и отклоняет пакет, требует штатной обработки; произвольного обрезания денег нет.
- Не проверены compilation, critical timing/IO races, restart25, членство/side transitions во время await, combat на границе исхода, refund/full treasury,128+ties/offline crash recovery, service/NLR и нагрузка. Нужны независимый review и T4; это не S4/T4 PASS.

## Baselines и результаты

Точные SHA **каждого patch target**, proposed SHA и applied=false — [PATCH_BASELINES.json](PATCH_BASELINES.json). Входные pins immutable пакетов и output SHA — [MANIFEST.json](MANIFEST.json). `prepare_patch.py` только читает active исходники и пишет patch/pins внутри этой папки; успешное формирование по точным anchors не является dry-run, компиляцией или проверкой поведения.

<!-- BASELINES:BEGIN -->
| Patch target | Baseline SHA256 |
|---|---|
| `Runtime/S3Progress.cs` | `6bd3a9a9f553c228c11343c5ea3bdcb816025662e3feb9d8c70378f131fa8992` |
| `Runtime/S3Society.cs` | `f0a9c9f88258c8358c1c92088c4627a27a883b43b10e368c3f38dbe76639241a` |
| `Server/S1Dedicated.cs` | `652bd1bb9aec55a76fd99812147fc4f91b6a7ae75015a44b0bc9f6ec9b4f3224` |
| `Server/S2SurvivalServer.cs` | `6439de083d2421698eede2ce332ab0dd076f41a556f62be72a390daaf0002379` |
| `Server/S3CalendarServer.cs` | `da008b173df1c047f9820bb58f587c1127bca3f0168f9c290fe5aa24eb5ed311` |
| `Server/S3CommandsServer.cs` | `97ff57e43f124979abeadebb211eebfa757fd0fad30dc5a5a168d077f86a7c48` |
| `Server/S3EventsServer.cs` | `3f4c09f4eb3106ea3a6a6ed1d4a8d3fc800ce133b54d21e5744044c3bf2fafa4` |
| `Server/S3ProjectionServer.cs` | `39587381bd47aa600d2c2cbb0f96040686e726898b955a5c7cffc618ec46e30e` |
| `Server/S3SpawnServer.cs` | `aa455c3ab47bf183950e3a3bedfddb35189f88c363c4fa50c07e4b480ef424f9` |
| `Server/S3WorldServer.cs` | `519ba61b7092045e15e503248aff866c53c6f0d76b7d1387fe46365f8450bb17` |
<!-- BASELINES:END -->
