# Vehicle motor78 — автономное наблюдение native API

**RELEASED / SOURCE_ONLY.** Продукт77 не менялся. Unity, компиляция, Docker, SQL, тесты и сервисы исполнителем не запускались. Точный false predicate `S4_MOTOR_AUTHORED_EQUIPMENT` пока не установлен. Это пакет диагностики, не исправление и не Game PASS.

Основа — frozen77/source `acf30ca3818688db6e346e7ccb46f4e5a654f5787c4f11c81144ef38eb69ef44`; motor SHA `284250eb483906c1fbb37c68972281f08f6aae3057dd43e5329bf645ec6282dd`, WorldHost SHA `737603ad2c244e53f4fd02efbfaa8b78604097a07a021a4b3531fff480946d36`. `PINS.json`: 6 новых source/meta targets, 46 исходных input pins, protected main scene/lifecycle/WorldHost и guarded отсутствующие diagnostic paths. Все записи исполнителя находятся внутри этой папки. Frozen77, авторская сцена, prefab GUID/.meta и стенд не тронуты.

## Что установлено статически

`S4VehicleLifecycleServer.CreateS4VehicleObject`: `Instantiate(definition.Prefab, position, rotation)` активного prefab синхронно вызывает его `Awake`; затем сохраняются body/motor/replica, body удерживается kinematic. `ReconcileS4VehicleObjects` вызывает `Motor.BindServer` перед NetworkObject Spawn. `ActivateS4Vehicles` при boot тоже сначала вызывает `BindServer`. В `BindServer` фактический authored `profile.Validate()` предшествует private `ValidateEquipment()`; сетевые поля motor ещё не назначены. Поэтому автономный вызов private validation воспроизводит этот вход без NetworkManager, admission, S1Game и БД.

`S4VehicleServerMotor.Awake → HoldPhysics(true)` обнуляет wheel torques и отключает `WheelCollider.enabled`; `EquipmentIntact` не проверяет wheel.enabled, но проверяет wheel reference, activeInHierarchy и `attachedRigidbody == body`. Возвращает ли фактический Unity native API attached body у disabled wheel — **гипотеза, которую должен разрешить native результат**. Отключённые колёса сами по себе пока не доказанная причина. Последующая `Physics.SyncTransforms` также не предлагается как fix без наблюдения.

Первый `S4_MOTOR_AUTHORED_EQUIPMENT` может означать: отсутствующий profile/body/массив, body не на motor root, невалидную mass/centerOfMass, пустые hull/seats, inactive body; затем любой false внутри `EquipmentIntact`: gravity, hull enabled/trigger/attached body, seat ref/ancestry/finite world position, wheel ref/active/attached body, boat force-points или helicopter rotor. Другие коды (duplicate device, dynamic collider, envelope, layout, buoyancy area) относятся к следующим проверкам; они снимаются фактическим вызовом того же метода.

`STATIC-CENSUS.json` фиксирует 9 конкретных v5 prefab SHA: у каждого ровно один Rigidbody, на motor root; все сериализованные hull/wheel refs существуют, их ancestry active и ближайший сериализованный Rigidbody — motor body. Ни наличие WheelCollider после Dedicated Server build, ни `attachedRigidbody` после Awake этим **не доказаны**. Размеры hull/wheels/seats: Bicycle3/2/1; Boat4/0/4; Bus6/6/24; Car6/4/4; Helicopter7/0/6; Motorcycle1/2/2; OffRoad5/4/5; Quad1/4/2; Truck7/6/3.

## Что делает единственный native diagnostic

Собственная NEW сцена `Assets/DevGame/S4/Diagnostics/vehicle-motor-078/VehicleMotorNativeProbe78.unity` содержит только probe и ссылки на эти 9 prefab. Builder не загружает/сохраняет авторскую сцену и не восстанавливает её через scene setup; в finally открывает пустую сцену. Source pins и созданный dependency census проверяются до/после сборки; ProjectSettings восстанавливаются finally в Editor и внешнем root runner. Существующий Server IL2CPP обязателен. Engine stripping/Server optimization flags не изменяются.

На каждом prefab:

1. Asset snapshot читает refs/component types/сериализованные настройки и pure `profile.Validate()`. На prefab asset намеренно не вызываются `attachedRigidbody`, bounds, Rigidbody.position/centerOfMass или ValidateEquipment: их физический смысл требует instance.
2. Обычный `Instantiate(prefab, nonzeroPosition, yaw)` → immediate после Awake → один кадр → `Physics.SyncTransforms`. Actual private `EquipmentIntact` и `ValidateEquipment` вызываются reflection на каждой стадии; пишутся реальные поля, все boolean ветки первого authored gate, отдельные hull/wheel/seat/force-point данные и component availability.
3. На том же instance без кадра/симуляции временно включаются только authored wheel colliders; sample сразу/после Sync; затем исходные enabled flags восстанавливаются exact в finally и снова снимается actual validation. Этот контроль проверяет зависимость attachedRigidbody от enabled без изменения production validation или gameplay.
4. Отдельный lifecycle control создаёт копию под собственным inactive parent: до activation/Awake → сразу после activation/Awake → кадр → Sync. В доактивационной стадии body.activeInHierarchy=false и отказ validation ожидаемы; это не content FAIL. Он не заменяет обычный production-path sample.

Не вызываются BindServer/Spawn/Rpc/DB; нет fleet, UID, admission или альтернативной authoritative регистрации. Трансформы тестовые и изолированы. Все instance уничтожаются. `PROOF.json` содержит только публичные типы/параметры/code predicates; arbitrary exception messages/stack/секреты не выводятся.

`diagnosticValid=true/exit0` означает полноту наблюдения: 9×10 стадий, вызовы настоящих методов, восстановление toggle flags, cleanup. Это допускает реальные product validation failures в PROOF, иначе нельзя было бы успешно диагностировать причину. `gamePass=false` всегда. Internal deadline20s, external45s. При сбое наблюдения — exit1 с сохранением evidence.

## Точный маршрут Root

Из `/Users/vokinsilok/DevGame`, только при OFF продуктивных runtime и отсутствии Unity Editor:

```sh
python3 work/s4-integration/vehicle-motor-native78/root-apply.py
python3 work/s4-integration/vehicle-motor-native78/root-apply.py --execute
python3 work/s4-integration/vehicle-motor-native78/root-build-linux.py --attempt actual-001
python3 work/s4-integration/vehicle-motor-native78/root-run-native.py --attempt actual-001
python3 work/s4-integration/vehicle-motor-native78/root-cleanup-link.py --attempt actual-001
python3 work/s4-integration/vehicle-motor-native78/root-cleanup-link.py --attempt actual-001 --execute
```

Root-build — один owned Editor, 1200s deadline, create-only output/logs, source/settings/ELF ARM64/runtime-file witnesses. Бинарник `production/actual-001-linux-arm64/VehicleMotorAPI78`. Compiler backup/Burst dirs перед удалением проверяются на отсутствие использующих output процессов; все находящиеся в них JSON/.meta сначала сохраняются exact в `actual-001-logs/retired-metadata`, пути/SHA включаются в receipt. Это не архив binaries.

Root-run — один owned container из pinned ARM64 runtime image, `--network none`, read-only build, отдельный writable proof mount, без сервисов. Полный runtime-file witness проверяется перед запуском. Только owned container разрешается остановить по exact label. Результат: `production/actual-001-native/PROOF.json`, компактный `PREDICATES-SUMMARY.json`, native/console logs и ROOT-COMPLETE.

**Обязательное retirement link.xml до ЛЮБОЙ следующей продуктовой сборки78.** Builder создаёт узкий linker preserve motor/profile ради private reflection; пока XML лежит в Assets, он глобально действует на сборки проекта. Последние две команды сохраняют фактические `link.xml` и `.meta` в create-only `production/actual-001-retired-linker`, сверяя оба SHA из BUILD, затем удаляют ТОЛЬКО эти два exact-owned source файла. `RETIRED.json` доказывает отсутствие originals. Сцена, census, FAIL, logs и прочие исходники не удаляются. Не считать комментарий ограничением linker scope. После неуспешной диагностики retirement всё равно нужен, если BUILD успел зафиксировать linker SHA. При несовпадении helper останавливается: нужен адресный Root разбор, а не удаление вслепую.

Не переиспользовать существующие attempt/scene outputs и не переписывать FAIL. Новый attempt — новый номер после разбора причины; source pins остаются exact. Main scene pin намеренно относится к77: сначала этот diagnostic, затем независимый height78/product delta. Если source изменён, не переписывать pins под него автоматически.

## После фактического результата

Сравнить normal-immediate wheel/hull/seat booleans с toggle enabled/restored и Sync/frame. Если меняется только wheel attached-body predicate вместе с enabled — это точная адресная улика; root/reviewer выбирают минимальное исправление lifecycle/проверки authored ancestry без ослабления hull/rig guards. Если причина другая, report содержит её actual fields. Глобальный bypass ValidateEquipment не предлагается; patch motor в пакете отсутствует.

Дальше Root отдельно восстанавливает тот же мир и **ту же** committed operation `e7600f31-531e-8429-5ba6-ac1e5bbc701d`, с same-op replay/delivery; никаких rollback/reseed/refund/новой operation или выдумывания UID. Полнота всех50 money/body/UID/identity/items и9found/71parts проверяется отдельным игровым маршрутом. Автономный diagnostic его не заменяет.

Проверено здесь: статическое чтение пути и 9 YAML prefab, JSON/source hash census, статический синтаксический разбор Python helpers. C# не компилировался, native не запускался; runtime false predicate, восстановление fleet и same-op replay **не проверены**.
