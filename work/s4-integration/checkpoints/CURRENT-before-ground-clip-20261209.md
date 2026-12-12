# DevGame — текущее состояние

09.12.2026, МСК. S4/T4 в исправлении; новой согласованной сборки78 ещё нет. Последняя тройка —77/QA21. Работа продолжается к завершению S4 и показу игры, затем S5.

Владелец09.12 отменил ранее переданные в чате инструкции AGENTS.md. Они больше не применяются. Прямое указание ограничить количество клиентов и перенести масштабную нагрузку на финальный этап сохраняется; нагрузка/soak не считаются пройденными. Этот файл фиксирует состояние и доказательства, а не восстанавливает отменённые правила.

## Сейчас

Unity Hub4.0.1 доступен через CUA:09.12 в реальном окне обнаружено **Unity Hub Software License Terms**, Agree заблокирован до прокрутки. Условия не принимались. Пользователю задан вопрос о ручном принятии соглашения; решения пока нет. До этого экрана актуальный статус аккаунта/лицензии не проверен. Старые24.11 попытки Editor завершились198 до компиляции; это история, а не новый запуск09.12. Новых Editor/игровых запусков09.12 не было.

База PostgreSQL55432 запущена09.12 из существующего собственного data dir; initdb, seed и миграции не выполнялись. Docker Desktop/backend запущены, но Docker API не отвечает: docker info/status не подтверждают готовность движка, desktop start сообщает already running. Docker пока НЕ считать поднятым. Common5380/world8077/игровые клиенты не запускались.

Текущий игровой стенд — восстановленная копия t4-world-migration-r1, world627b1fae-7420-4177-9128-3ad5e7bab657. Исходный мир сохранён.

## Данные после перерыва

Readonly09.12:50 персонажей полностью совпадают с состоянием после found-hold77; деньги, тела, character/item UID и полные items сохранены, changedSnapshotOrdinals=[]:
- evidence/runtime78-prerecovery-20261209-conservation50.json, SHAe842e9a14e9452161a154f1ab8f0dc91a21de73c260401cb2b946216e9ecc744.
- evidence/runtime78-prerecovery-fleet-20261209.json, SHAf5a61e8eb7681bfef2ef9d7ec5d0f8845a8d9017dea4a3cbf869620e362bc269: весь fleet document/envelope exact,9VehicleUID/71PartUID сохранены. Это не подтверждение runtime recovery.

Found операция e7600f31-531e-8429-5ba6-ac1e5bbc701d уже COMMITTED вPG:1character/4entities, Accepted/deliveryPending после ошибки motor bind. Следующий игровой прогон восстанавливает те же9машин и проверяет повтор **этой же** операции/исходных args; новая активация/отмена/refund/reset не являются восстановлением. Actor0 money99393, actor1 100007. Покупка Motorcycle ещё не подтверждалась и не оплачивалась.

## Исходники78

- Гаражная выдача: S4VehicleIntentsServer.cs SHA848fca8bd5e52df94d573866b23edf9f2555a432eb34a1956f07dd62f93776c2. Editor measurement22cases/704candidates подтвердил исправление пересечения envelope с землёй; source/measurement scope принят. Большие support spreads отдельно отмечены: clear count не означает безопасное runtime placement.
- Motor: S4VehicleServerMotor.cs SHA281c2a7c7ba4b61a6f00f41f99e1a8a2bddf32ad8e331452b8cee59263b3533a. Причина воспроизведена: disabledWheelCollider.attachedRigidbody=null. Исправление проверяет ближайший Rigidbody всегда, а для enabled колеса также реальную physics association. R3 actual native0:9models/90ordinary+23negativecontrols=159samples, regressionAccepted. PROOF8115aeda82726541799ee8d1e888aafd7c8f1b4a9afa2eeed33cdfb2981e55bb. Runtime восстановление мира ещё не проверено. Все001/002/003 диагностические binaries удалены после закрытия; JSON/FAIL/исходники/кадры/логи сохранены, временные linker XML сняты.
-09.12 UI pending: S4VehicleClientBridge.cs d22f…→2c6164d25a871157e2d6a3a09cdd5449af83a40d990995d6dae4eab854f3b64f, .meta unchanged. BeginRequest синхронно вызывает Render при открытом окне; кнопки сразу отражают pending. Guards/session/replay прежние. Источник: found-ui-triage-20261209.json; receipt root-fixes/vehicle-ui-pending-20261209/APPLIED.json. Пока source-only, компиляции/игрового retest не было; причина старого UI FAIL77 не объявляется доказанной.
- Readiness78 output names и exact motor/height proof pins применены, sourceSHA6641db7f3090795bca1d38af4edfcaccf267c7977cb6b3669eec900094392d2e. Новый ground repair guard ещё не применён.

## Видимая земля у гаража

Доказан пропуск visual coverage над имеющейся коллизией: terrain/apron вырезают участок, а LegacyGround содержит только collider. Точный кадр: native-dc65567…/step-0012.png, owner(41.045536,.994378567,-13.1289091), yaw40.21365; под owner/+5/+10 нет visual triangles, +15 поверхность есть. Пакет garage-visual78/HANDOFF.md содержит GUID, transforms и точки.

Новый Editor helper/Inputs импортированы, но ещё НЕ скомпилированы/исполнены:
- S4GarageGroundRepair78.cs SHA f204766fbaf011c578dffa689235b60cfd61e29767895520c8f34864ad6fb1fe.
- Inputs SHA dfe8436a648bcd0cd93e5a401b2439d706a13ac94316ec96c180dcb3bd852559.
- Source package work/s4-integration/garage-ground-repair78/{HANDOFF.md,PINS.json,RUN.md}; source scope принят, report docs/slices/S4/T4-REVIEW.md SHA6e03b0b38f4278d0b849891c075b0349295ccd19bd350844cf0d4d732f61d32c.
- Старые wrapper logs garage-ground78-preflight-run-r1/r2 сохранили license198; helper execution directory garage-ground-repair78-execution-r1/PREFLIGHT.json ещё отсутствует. Main scene по-прежнему85ea558b915b3d781bb4cd5878f8b5d78c8ea32758cc492a48344d3254b2855f; content repair directory не создан.

RunPreflight сначала измеряет4тайла/9pinned collision tiles/точные existing support meshes, проверяет overlap/depth и source identities. Apply имеет измерительный guard: coplanar/near/crossing/ambiguous требуют разбора; до actual measured-clear ничего в content/main не сохранено. Source замены Readiness — S4BuildReadiness.singlehunk.patch, пока не applied. S3 author scene SHA f2e2aea7a6d90bffd0c0c5a016cf9e5bcc09bbe5b38ae9f1a9f347c6cd1c3bc4 сохранён.

## Локальная безопасность09.12

Старые TLS CA/leaf и release trust истекли27/26/28ноября. Для следующей сборки подготовлен новый изолированный TEST_ONLY комплект:
- Private directory вне репозитория: /Users/vokinsilok/DevGame-local-s4/transport-20261209; старый DevGame-local-s2/transport сохранён. Закрытые ключи не копировались в проект/отчёты.
- CA действует до08.01.2027, leaf до16.12.2026; chain openssl verify OK. CA fingerprintbc08ab4e…/leaf3edaee6e…; полные публичные метаданные/receipts в work/s4-integration/test-security-20261209.
- Assets/DevGame/S2/Resources/DevGameS2CA.txt заменён новым public CA (SHAaca1a55ee44e2438f85d5d11e01ad093dab592205be9e4060d84efb6c09e7269), .meta сохранён. build78.py теперь явно включает этот динамически загружаемый ресурс и .meta в общий freeze; в старом77 source-pins его не было.
- run-server-boot78.py использует новый private TLS directory. Full run-s4-world.py пока прежний77; его transport delta и packager QA22 сохранены как proposals, не applied.
- test-release-trust.json сохраняет прежний signing public key/revocations, minimum_sequence22/срок7дней. Старые QA13/QA21 trust/selected/installed версии не менялись. Подпись/новая доставка22 ещё не создавались. Encryption/certificate validation не отключались.

## Следующий шаг

После решения владельца по Unity terms: проверить действующую лицензию, затем новый wrapper evidence run-r3 для RunPreflight (старые run-r1/r2 не перезаписывать, helper execution-r1 всё ещё пуст). Разобрать actual counts; если clear — выполнить адресный Apply, внести узкий Readiness delta, затем census/roots/freeze78.

Сборка server-first: prepare-build78.py --server-only → actual LinuxARM64r61 → run-server-boot78.py с настоящим frozen server-row SHA. Проверить естественный READY/сохранённый fleet9/71; затем Mac78/Windows54/full coherent witness, свежая TEST_ONLY QA22/установка и normal gameplay. Package22 proposal и TLS full-world delta — test-security-20261209; до применения нужны actual full78 hashes/labels. Исправления транспорта/земля/UI входят в один78; отдельного нового тестгейта не создавалось.

Далее обычная покупка/поездка/пассажир/груз/гараж/replay/restart, ресурсы/территории/AI/Зона/комнаты/бой и итоговый показ. Route templates78 подготовлены, не PASS. Windows runtime S4 не проверен. Массовые ступени и8ч оставлены финальномуT5.

## Зафиксированная версия

Coherent77/QA21: source acf30ca3818688db6e346e7ccb46f4e5a654f5787c4f11c81144ef38eb69ef44; fullmanifest1bf061f3ab19e5c41d8a7a255c8c989fe7b1c25d2b9f45121ecc5aa63ce68c79. ARM60/Mac77/Windows53-r2 actual0. Launcher35 production installer/real verified handle/5437files/codesign0 проверены, GUI установки нет. Native77 bounded entry→16с работы→выход→reentry/adoption/replay принят; полныйS4/T4 НЕ закрыт.

Подробная история: work/s4-integration/ROOT-CHECKPOINT.md; предыдущее CURRENT сохранено в work/s4-integration/checkpoints/CURRENT-before-20261209.md.
