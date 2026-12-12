# S3/T3 — восстановление сохранённой позы над изменившейся геометрией

Статус: **только staged source, не применено, сборка и Unity runtime не проверены**. Пакет не запускает процессы и не меняет данные/сцены. Independent review остаётся у существующего `s3_t3_review`.

## Диагноз

Хозяйственный native-r1 остановился в setup с `ARRIVAL_AVATAR_NOT_READY`, до business phases; в summary длительность 28,168 с. Actor3: в step-0000 поза `(0.625, 0.09, 10)`, после arrival в step-0001 `(0.625, 0.254105628, 10)`, далее та же поза до step-0099; `avatar_ready=false`, accepted/rejected=0/0. Полные private payload и идентификаторы в пакет не скопированы.

Путь исходников:

1. `S1Dedicated.Connected` передаёт сохранённые XYZ в `InitializeServerBeforeSpawn`; после spawn-selection `S3WorldServer.CommitS3Work` вызывает `SetServerState`, когда XYZ изменились более чем на 0,1. Для actor3 ΔY≈0,1641 снова запускает restore.
2. `PrototypeAvatar.FixedUpdate` после lease/streaming вызывает `CapsulePoseRestore.TryEnable` до любой авторитетной симуляции/приёма движения.
3. `TryEnable` бросает луч вниз с высоты `foot + radius`; если ближайшая поверхность выше `foot + skinWidth`, возвращает `PROTO_RESTORE_UNSUPPORTED`. Внутреннее пересечение капсулы отдельно даёт `PROTO_RESTORE_COLLISION`.
4. При отказе `FixedUpdate` ставит `restorePending=false`, `Ready=false`. Следующие FixedUpdate прекращаются в первой проверке; `MoveRpc` выходит до `inputGate`. Поэтому sent растёт при accepted=0/rejected=0, а готовность сама не повторяется.

Prefab: height=1,8; radius=0,35; centerY=0,9, поэтому footOffset=0; skin=0,03; stepOffset=0,35; slopeLimit=45°. Авторитетный Editor dump содержит на actor3 XZ static box floor с верхом Y=0,29 и foundation с верхом Y=0,22. Для arrival foot=0,254105628 верх пола 0,29 > foot+skin=0,284105628. Для исходного foot=0,09 нарушение ещё больше. Луч начинается выше пола, внутри XZ box bounds. Таким образом переданные позы несовместимы с текущим support-условием; при этой геометрии достигается ветка UNSUPPORTED до включения controller. `S1Game.IsCollisionReady` в этих XZ возвращает true.

В native status нет серверного `RestoreDiagnostics.phase` или результатов PhysicsScene query. Поэтому конкретный записанный runtime failure code и collider не заявляются измеренными: это локализованный source/static диагноз по snapshot и Editor geometry. Live диагностика и actual PASS остаются частью retest.

## Минимальная правка

Меняются только две копии в `after/`:

- `PrototypeAvatar.cs`: прежний вызов заменён на `TryEnableRestoredPose`; success/failure, Ready, authority, физиология и ввод сохраняют прежний порядок.
- `PrototypeAvatarLocomotion.cs`: private helper сначала вызывает прежний `CapsulePoseRestore.TryEnable`. Только при UNSUPPORTED/COLLISION проверяет возможность подъёма на том же XZ, не выше авторского `CharacterController.stepOffset`. Ищет реальный ближайший support в том же PhysicsScene, исключает свои коллайдеры, Rigidbody и avatar/CharacterController как опору корректирующей ветки, проверяет slopeLimit, collision-streaming и свободный внутренний объём капсулы. Только затем меняет серверный transform и повторно вызывает исходный TryEnable; при последнем отказе возвращает исходный transform.

Для наблюдённой геометрии расчётный foot после коррекции 0,29+0,03=0,32. Подъёмы от двух входов равны 0,23 и ≈0,0659; оба меньше stepOffset=0,35. Это расчёт ожидаемого candidate, не результат Unity physics.

Коррекция не выбирает другую spawn-point, не переносит XZ, не опускает тело на нижний этаж, не игнорирует пересечения/опору и не делает Ready=true самостоятельно. Нет S3 координат/ordinal. Персонаж, жизнь, деньги, XP, предметы/UID, receipts и stock не переписываются. Новый pose сохраняется существующим серверным путём после реальной успешной симуляции. Непроходимый, занятый или слишком далеко расположенный candidate остаётся отказом; forced retry/обход отсутствуют.

Проверенный reconnect-код owner `inputSequence = LastAcceptedInputSequence.Value`, `nextInput = 0` и `unchecked(++inputSequence)` сохранён. NetworkVariables, протокол, movement/rate/owner/lease guards и CapsulePoseRestore не меняются.

## Передача и выполненная проверка

`manifest.json` фиксирует target paths, before/after SHA256. `patch/restore-pose.patch` — единый patch; применять только после совпадения preimage SHA. Source сравнение в `static-checks.json` подтвердило: active файлы равны before; Avatar изменён только одним вызовом; прежний код Locomotion полностью сохранён; reconnect sequence сохранена. Снимки трёх scene SHA из исходного Editor dump до/после совпадают; пакет сцен не пишет. Пакет не выполнял компиляцию, тесты, Unity, БД, сервисы, сигналы или запуск клиентов.

## Адресный retest координатора

1. После того же T3 review применить пакет по preimage SHA; пересобрать affected client/dedicated, сохранить версии/executable hashes. NGO/save formats/NV layout остаются прежними. Это проверяет сборку, а не готовность avatar.
2. На сохранённом t3-r1 без prepare/reset/heal/refill выполнить обычный admission actor3 с нынешним snapshot. Capture до/после и при наличии штатной возможности server RestoreDiagnostics: snapshot/beforeEnable/afterEnable/support/firstMove, phase. Дождаться `avatar_ready=true`, проверить постоянство XZ и ограниченность подъёма; затем настоящий короткий маршрут движения с ростом accepted и rejected=0. Не выполнять экономические операции до этого шага. `ready` самого probe не заменяет `avatar_ready`.
3. Проверить оба входа восстановления в рамках разрешённого стенда: cold load сохранённого actor3 и последующее штатное spawn-selection/`SetServerState`, если arrival доступен. Законная поза уже над полом должна идти прежним путём без подъёма; не возвращать actor3 вручную в старую позу ради PASS. Если вход .09 больше не воспроизводится без изменения данных, пометить его непроверенным, а не править snapshot.
4. На том же персонаже сделать immediate disconnect/reconnect с оставленным телом, затем обычный cold reconnect после штатного сохранения. Первая новая owner-команда должна продолжить LastAcceptedInputSequence; accepted растёт, Ready остаётся true, rejected не растёт. Проверить также ранее работавшие actor1/actor2: вход, neutral/move и collision contact; прежняя валидная поза не получает ненужной коррекции.
5. Сравнить до/после typed character/body identity, inventory UID/ownership, money и XP. Ожидаемое течение времени/vitals и обычное сохранение нового Y учитывать отдельно; никаких новых kits. На уже доступных изолированных physics cases проверить отказ при потолке/занятой capsule/слишком высокой ступени/негодном support/lease expiry; если таких cases нет, записать «не проверено», не создавать fake physics stubs.

До этих прогонов пакет не является SOURCE-READY от reviewer, compile PASS или actual-game PASS. Полный T3 и S3 не закрыты.
