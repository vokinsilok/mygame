# S4 VehicleClientServer — VCS1, исходники

07.11.2026. **Написано. Не интегрировано, не компилировалось, не импортировалось Unity, не проверено тестами/в игре, независимого review не было.** Единственный write scope — этот пакет. Active apps/packages/CURRENT/scenes/runtime, T3 процессы и сохранения не менялись. Parent строго `S4_SOURCE_03`, не active42.

## Что реализовано

- `vehicle-control-view` выдаёт текущие generation/sequence настоящего motor без RefreshDriver/RevokeControl/reset. Admission — ровно `S2Communication.AdmissionScope(ticket.session_id,ticket.generation)`. Проверяются current admission/peer/Ready/жизнь/current body, persistent seat0, actual Avatar attachment/network ID, server-owned spawned/visible vehicle, epoch, CanDrive и сохранённый motor driver/session/peer. Timing берётся из authored motor profile; binary input84 не изменён. Те же VCS1 поля получает unsolicited rotation; nonce считается опубликованным лишь после успешного построения scoped grant.
- `vehicle-inspect-view` повторно проверяет реальную server-owned geometry, расстояние/видимость либо своё подтверждённое сиденье. Хранящийся UID разрешён только правообладателю у действующей подходящей actual station. Не перечисляется удалённый fleet: другие гаражные машины ограничены текущими правами и станцией, world UID — её реальной окрестностью/visibility. Чужой locked cargo не выдаётся.
- Строки имеют русские имена из действующей категории/PartKind, реальное состояние узлов, maximum, fill/capacity, WeightGrams, actual Rigidbody mass, cargo limit, актуальный RepairXp level. Parts текущего тела берутся из той же `Vehicles.Parts` custody; выбранные замены/жидкости/инструменты — из actual inventory/cargo и authored families. Work — только actor/current-body с действующей continuity/session/peer и оставшимся серверным временем. Нет UUID/Origin/ContentId в пользовательских именах.
- Реальные действия BeginHack/BeginRepair/BeginReplace/BeginRemove/BeginRestore/CompleteWork/CancelWork/LoadPart/TakePart/TransferFluid/Store/Issue/Evacuate и посадка/двигатель/замок. Payload содержит настоящие server-projected UID/slot/station/tool/payment. Неподходящие варианты отключаются с причиной через ту же pure `ApplyIntent` на отбрасываемой копии. Бесплатный Exit предлагает намерение; настоящая команда сохраняет существующую проверку и резерв safe exit.
- `vehicle-quote` — readonly preflight через `S4VehicleRules.ApplyIntent` на копиях единого realm/characters, без runtime reservations/continuity writes/receipt commit. Для начала работы `DescribeWorkCost` использует существующие ValidateWork/Resources и общую с CompleteWork функцию WorkPrice: показывается будущий расход инструмента/материалов/денег. Begin ничего не резервирует; Complete получает новую смету и отдельное подтверждение. Issue preflight делает настоящие physics/NLR/water/residency queries, но не создаёт reservation collider.
- `vehicle-confirm` принимает только opaque token. Сначала штатный durable operation readback и exact original request hash; лишь затем token lookup/expiry. Успешный replay работает после исчезновения token/рестарта. Разрешённая команда разворачивается во внутренний `vehicle` без изменения исходного hash. После Lock/Stage проверяются body/admission/epoch, command fingerprint, settings/узлы/work/tool/material inputs/стоимость; тот же ApplyIntent повторно проверяет права, деньги, материалы и станцию в той же мировой копии. Сохранение — прежний WorldTransaction/CAS, включая деньги/казну/custody/doc8, без собственного ledger/HTTP.
- Обычный `vehicle` не обходит смету для расходных/платных действий. Enqueue сохраняет только серверные Session/body/admission/epoch/avatar; после ожиданий и перед durable write стоит fence. Старый queued Enter не применяется новому телу. Внешний payload не расширен body/session/pose.

## Ограничения памяти и выдачи

До512 смет всего, до4 на actor,30с; command содержит лишь разрешённые существующие поля. View: до64 informational rows на страницу,32 drive/48 nodes/24 work/24 garage actions (суммарно128), до12 доступных гаражных машин и4 станций на машину; до32 строк доступных деталей и ограниченное число реальных tool/part вариантов. Все private ответы — только текущему инициатору через SendS3. Session token не передаётся. Существующие aggregate4MiB/boot128 limits сохранены; эти лимиты view не доказывают масштаб.

## Передача и слияние

`MANIFEST.json` — SHA входов/выходов и **copy_mapping только6 новых файлов** (3C# +3.meta). `COMPOSE_BASELINES.json` — exact before/after SHA каждого target, parent `S4_SOURCE_03`. `integration.patch` изменяет5 существующих файлов; полные `proposed/` — только удобные копии для review, не copy-mapping поверх sibling-пакетов. Существующие .meta не меняются. `prepare_patch.py` и `package_outputs.py` пишут только этот пакет; это подготовка diff/hash, не тесты.

Изменённые targets:

1. `S3WorldServer.cs`: private dispatch, original-hash replay→confirm expansion, внутренние fence/quote/settings fields в S3Work, enqueue/dispatch/precommit body fence.
2. `S4VehicleIntentsServer.cs`: тот же строгий parser, разделение actual context/intent, quote enforcement/revalidation, необязательное создание issue reservation. Actual safe-exit сохранён.
3. `S4VehicleAuthorityServer.cs`: scoped grant вместо старого неполного; публикация generation после успешного grant.
4. `S4VehicleServerMotor.cs`: readonly current-driver grant и authored timing/category getters; input84/deadman/simulation не меняются.
5. `S4VehicleWorkRules.cs`: прежняя цена вынесена в общую WorkPrice без изменения формулы.

### Обязательный seam с LiveProfiles

Пакет не ссылается на отсутствующий в parent03 API. Единственный helper нового `S4VehicleQuotesServer.cs`:

`S4VehicleRequestSettings(work)` кеширует snapshot в `work.VehicleRequestSettings`; parent03 initializer — `s4VehicleSettings`.

После слияния LiveProfiles применить **`live-profiles-followup.patch`**: initializer становится **`S4VehicleSettingsFor(work.Realm)`**. Before/after этого нового файла — `COMPOSE_LIVE_PROFILES_FOLLOWUP.json`. Helper используют actual ApplyIntent, Preview/DescribeWorkCost, QuoteBinding, readonly accounting и real/readonly Issue geometry; CopyPreviewWork наследует тот же snapshot. Его нельзя заменять опубликованными settings между сметой и commit. В конфликтном `S4VehicleIntentsServer` сохранить вызов helper в actual ApplyIntent. В `StageS4VehicleBoundary`/commit validation сохранить sibling LiveProfiles candidate settings и overload-safe validation. В Authority сохранить sibling published-profile property вместо старого поля; мой grant hunk расположен ниже и независим по смыслу. Published settings допустимы для отдельного readonly station/catalog view.

## Проверено и что осталось

Проверены чтением точный VCS1 SHA `4bf34dce04cf95c49d2c4cbe58bade669030351122424c181ab98f475c62dc01`, адресные API/сигнатуры исходников, порядок receipt→resolve/expiry, авторитетный путь денег/custody/ApplyIntent, контексты patch и выходные SHA. Это **не компиляция, не тест и не runtime evidence**.

До игрового результата: Main композиция с обязательным LiveProfiles followup и VehicleClient; существующие persistence migration/rigs/stations/scene residency/content/анимации; единый T4 с независимым review и сборками. На том же T4 — настоящий Enter→Start→Drive→Exit, readonly current-nonce/reconnect/death/Ready/body/queued-Enter fences, потерянный ACK/restart/expired-token replay и подменённый exact request, stale-settings/material/station/treasury отказы без списания, repair/replace/remove/restore и fluid/held-part custody, Store→сохранённый UID→Issue у actual station, evacuation clock, safe-exit races, durable UID/money audit и общие нагрузка/soak. Сейчас эти проверки **не выполнены**; новая рабочая поездка/готовый prefab не заявляются.
