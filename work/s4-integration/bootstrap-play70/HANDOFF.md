# Bootstrap Play70 — RELEASED, только исходники

Writer освобождён. Пакет добавляет ровно `Assets/DevGame/S4/Editor/S4BootstrapRuntimeProbe70.cs` и его `.meta`; active не изменён. Точные NEW guards/afterSHA и зависимости — `PINS.json`, исходное отсутствие targets — `preimages/ABSENT.json`. Root bootstrap-origin70 (`S1Game.cs`/`S4WorldBootstrap.cs`) читается как текущая база и не входит в delta.

Root после guarded-add двух новых файлов запускает:

```sh
python3 /Users/vokinsilok/DevGame/work/s4-integration/bootstrap-play70/run_probe.py actual-001
```

Имя результата create-only: существующий каталог/FAIL не заменяется. Driver запускает только Unity6000.3.27f1, osxuniversal, normal UPM, `--s4-world`; **без** `--s1-server`, `--s1-client`, `-quit`, `--quit`, `-noUpm`. SDK/dependency guards не обходятся, Packages manifest/lock сверяются без автообновления pins. Другой Editor этого проекта запрещает запуск. Deadline максимум600с включает резерв45с на остановку только собственного PID; команда PID перепроверяется перед terminate/kill. Чужие процессы/группы процессов не останавливаются.

Helper сохраняет raw EditorBuildSettings/EditorSettings, исходные in-memory build entries и scene setup. Временно объявляет2049 сцен из pinned runtime; включает стандартный domain/scene reload с точным восстановлением обоих EditorSettings полей. `InitializeOnLoad`+`SessionState` восстанавливают фазы после domain reload. Из настоящего S1Game.Start берётся NetworkManager; после ≥2 дополнительных runtime frames проверяются захваченный `authoredScene.path`, DDOL root, выключенный network и отсутствие launcher pipe. Capture/Start вручную не вызываются. Без client/server flags Start возвращается до launcher/DB/login.

Затем собственный BoxCollider child в persistent root обязан вызвать **точно** `S4_LEGACY_BOOTSTRAP_COLLISION_PRESENT` у настоящего Initialize. После удаления probe actual Initialize обязан пройти. Проверяются default surface PhysicsScene и BindActor/ReleaseActor для собственного CharacterController: transform и enabled=true/false сохранены, ActorInSpace корректен. Никаких player/body UID/ready flags, сетевого старта или загрузки collision tiles. Cleanup освобождает actor, уничтожает только собственные probe objects, вызывает BeginShutdown и ждёт drain перед ExitPlaymode. Основной helper deadline60с, выход из PlayMode bounded10с; внешний driver сохраняет ошибку и settings preimages при зависании Editor.

После PlayMode helper восстанавливает настройки через API, scene setup и точные raw bytes; SaveScene/SaveAssets нет. Driver после завершения процесса повторно восстанавливает только2 собственных временных settings из pre-launch bytes и проверяет6 защищённых author inputs, собственную S4 scene, runtime, runtime fixes, API dependencies, мета и package files. Авторские входы никогда не восстанавливаются ради passed. Если собственный PID нельзя безопасно остановить, settings не пишутся поверх живого Editor: DRIVER-FAIL сохраняет recovery requirement и raw preimages.

Доказательства создаются вне Assets в новом run-каталоге: `RUN.json`, `INPUTS.json`, `OWNED.json`, raw `*.before.bytes`/`*.driver.before.bytes`, `editor.log`, `console.log`, `PROOF.json` либо `FAIL.json`, `DRIVER-PROOF.json` либо `DRIVER-FAIL.json`. Нулевой exit сам по себе недостаточен: driver требует все proof flags, отсутствие FAIL, точные входы/settings. `FOCUSED_PLAY_PROOF` означает только этот lifecycle/physics repro, не game/art/DB/ACK/T4 PASS.

Выполнено только чтение текущих файлов, адресная сверка hashes/отсутствия NEW targets и синтаксический разбор Python без выполнения driver. C# не компилировался; Editor/PlayMode/тесты/сервисы/БД не запускались. Unity compile/API/reload timing и фактический result остаются за Root. Reflection намеренно привязан к exact runtimefix: private `authoredScene`, `pipeStarted`; изменение API/входов останавливает proof вместо адаптации по догадке. UI/GUI/gameplay и реальный dedicated boot этим узким Editor проходом не доказаны.
