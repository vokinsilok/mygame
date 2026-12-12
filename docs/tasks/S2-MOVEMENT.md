# S2 — движение, checkpoint

28.10.2026. Написан серверный пакет движения; проверена компиляция против установленных Unity6DLL обычной и UNITY_SERVER конфигураций,0ошибок/0предупреждений. Отдельно pure domain netstandard2.1 compile0/0. Editor, NGO postprocess, сцена, игровой маршрут, physics/два клиента не запускались: не проверено в игре и не T2.

## Файлы и включение

`packages/com.devgame.prototype/Runtime/Core/PrototypeAvatar.cs` и новые `PrototypeAvatarLocomotion.cs`, `PrototypeLocomotionBindings.cs`, `PrototypeWaterVolume.cs`, `PrototypeLadderVolume.cs` с .meta. Oxygen — только `S2Vitals.cs` и `S2Rules.cs` в S1Runtime. Сцена/UI/serveradapter не изменялись.

`avatar.ExtendedLocomotion=true` включает S2; при прежних default speed3,5/6 заменяет их на3,2/5,5, root модификаторы `ServerRunSpeed/ServerSprintSpeed` сохраняются. Defaultfalse оставляет старые композиции; отключение восстанавливает исходную капсулу и default speeds. Existing MoveRpc20Гц, diagnostics/streaming/restore/lease fencing и ItemIntent сохранены. Новый intentRPC20Гц содержит только stance/walk/lean/vertical/counters jump/vault, ownerpermission+SenderClientId+lease, sequence/finite/range и tokenbucket40/s burst10. Старое и новое намерения истекают за0,25с. Положение, цель перелезания и стоимость stamina от клиента не принимаются. Gated/unfocused input не переносит старые jump/vault в новое управление.

## Публичные API

- `Func<float,bool> ServerTrySpendStamina` — server-only callback; jump10/vault20 заданы константами в Avatar, false/null запрещает действие. Root связывает с state.Stamina/dirty; callback сам проверяет возможность действия.
- Existing `ServerMovementAllowed`, `ServerSprintAllowed`, `ServerRunSpeed`, `ServerSprintSpeed`, `ServerIsMoving`, `ServerIsSprinting` сохранены. Новые readonly `ServerSwimming`, `ServerHeadSubmerged`, `ServerOnLadder`.
- `Stance:NetworkVariable<PrototypeStance>` (Standing/Crouched/Prone), `Lean:NetworkVariable<float>` (метры±0,25), `ExtendedLocomotionEnabled` минимально проецируются клиенту. `ServerEyePosition` учитывает текущие серверные posture/lean, его root может использовать для серверного направления взаимодействия/выстрела. Модель позы/рук и hitboxвизуализация — integration.
- `ProjectServerHealth(float health,bool danger)` — только IsServer, finite0..100, пишет Health/InDanger без lease. Нужен для физиологии уязвимого отключённого тела. Existing SetHealth/damageownership/lease не ослаблены; метод не RPC и не gameplaydamage intent.
- `ConfigureLocomotionBindings(profile)`/`GetLocomotionBindings()` — копии простого serializable `PrototypeLocomotionBindings`, проверяют KeyCode/sensitivity. Defaults WASD/Shift, C crouch/Z prone, LeftCtrl walk, Space jump/ascend, F contextvault/ladder, comma/period lean, ArrowLeft/Right yaw и ArrowUp/Down pitch. MouseSensitivity2, KeyboardLook90°/с; root UI может вызвать remapAPI. Настройки камеры клиентские, сервер не доверяет дополнительным перемещениям.

## Физика

BAL025: walk1,5/run3,2/sprint5,5/crouch1,2/prone0,5/swim1,2м/с. Обычный ввод разгоняется8м/с² и тормозится12м/с²; модификатор ServerRunSpeed/3,2 влияет также на медленные позы/плавание. Sprint/Jump/Vault блокируются при ServerSprintAllowed=false (перевес и ограничения root). Posture меняет CharacterController height/radius с сохранением стоп: crouch1,2м, prone0,65м, stand — исходная высота. Увеличение проверяет весь capsule объём, не только headray, с исключением собственных коллайдеров и fail-closed при переполнении буфера. Lean проверен серверным SphereCast, к стене мгновенно ограничивается безопасной величиной; камера получает плавную проекцию.

Jump: servergrounded, стоя, cooldown0,75с, высота1м, stamina10. Vault/climb F: передний барьер в1,1м, опорная поверхность не круче normal.y0,7, подъём0,2..1,2м, capsuleclearance и весь подъём/поперечный путь, streaming collisionready. Сервер вычисляет waypoint, стоимость20; три фазы controller.Move со скоростью2м/с и deadline2с. Позиционных teleport нет. Это подъём на доступную опорную поверхность; показ низкого барьера и проверка конкретной геометрии остаются root/T2.

Лестница: root ставит `PrototypeLadderVolume`, `LocalBottom/LocalTop` задают линию центра персонажа в свободном коридоре перед видимой лестницей. Defaults top3м, attachdistance0,8м (ограничен0,2..1м), climbspeed1,2 (ограничен0,2..1,5). Линию нельзя размещать внутри сплошного wall collider. F рядом — attach; W/S или Space/Ctrl — вверх/вниз, повторF — detach; нет мгновенного snap, боковое приближение максимум1,2м/с, CharacterController сохраняет препятствия. Верх/низ отключают прикрепление, root должен дать свободный выход/площадку. Лестничные и водные registry ограничены текущей сценой.

Вода: root ставит `PrototypeWaterVolume` на объект с BoxCollider (trigger); размеры/центр задаёт collider, SurfaceLocalY задаёт локальную Y поверхности (default1). Рекомендуются горизонтальные объёмы без наклонов, с bounds выше поверхности/достаточной глубины. ServerContains локальной коробки проверяет тело, поверхность worldY; плавание по телу в воде, headSubmerged отдельно по голове. Buoyancy удерживает стопы около surface−0,75height, Space вверх/Ctrl вниз1,2м/с; controller.Move и streaming проверяются, твёрдые препятствия остаются активны. Root должен поставить дно и пологий/доступный выход; само наличие Box не создаёт воду/VFX/звук.

## Кислород и сохранение

`Vitals.OxygenSeconds` в неопубликованном Format3, начальное/максимум30. `S2Environment.Swimming/Submerged` root заполняет из avatar flags (Submerged требуетSwimming). Только у симулируемого тела headSubmerged расходует секунды O2, после нуля chest damage10HP/с; над водой O2 восстанавливается10сек/с, намокание при swimming+10/с. Числа30/10 — стартовый игровой каталог `S2Catalog.OxygenCapacitySeconds/DrowningChestHpPerSecond`, не приписаны BAL как существующий норматив. Миграция1/2 получает новый oxygen pool30 без лечения/перевыдачи имущества; новый body получает30. Offlineburn отсутствует: root не вызывает physiology tick для исчезнувшего тела. Переход в Dead всё ещё требует согласованной death/corpse transaction.

## Передача и ограничения

`server_s2` получил callback/flags/envAPI напрямую, root — ProjectServerHealth. Компоненты в сцену не ставились; физические габариты, реальная коллизия двери/лестницы/низкого препятствия/воды, камера при lean, NGO генерация RPC и platform input требуют проверки Editor и игрового прогона. Подключение visualposes/анимаций, звука плавания/дыхания и projectile head lean относится к integration; этот пакет их не подтверждает. Все файлы переданы root для дальнейшей интеграции после checkpoint.

## Локальные настройки и переназначение, следующий пакет

Новые `S2Controls.cs` и `S2SettingsPanel.cs` в `apps/unity/DevGame/Assets/DevGame/S1/Runtime/`, с .meta; Avatar/domain/server/scene/Hud/Game не изменялись этим пакетом.

`S2Controls.Current` — лениво загруженная plain Serializable модель. Fields: `Version1`, `Movement:PrototypeLocomotionBindings`, `AimSensitivity`0,05..10 (абсолютная, default1), `FontSize`14..26 (default17), KeyCode `Fire/Interact/Detector/Reload/LoadRound/Inventory/UseHands/Capture`. Defaults Mouse0/E/Q/R/T/I/U/F12 соответственно. API `Load()`, instance `Save(out message)`, static `SetCurrent(model)`, `Defaults()`, `Copy()`, `Validate()`, `ApplyTo(PrototypeAvatar)`. Get/Set через `S2ControlBinding`, `Conflicts()` возвращает совпадения с русскими именами действий; другие клавиши автоматически не меняются.

Локальный JSON `Application.persistentDataPath/S2-controls.json`, strictUTF8/максимум16384байта, boundedread16385, version/range/EnumDefined validation. Movement sensitivity0,05..10 и keyboardlook15..180°/с из neutral binding validator. None запрещён всем основным действиям; необязательны клавиатурные стрелки обзора и screenshot. Escape зарезервирован отмене, mousebuttons0..6 допускаются только Fire; joystick на этом экране не поддержан. Невалидный файл остаётся на месте, Current получает defaults и `LastLoadError`; Save пишет во временный файл и атомарно Replace/Move, при ошибке старый файл остаётся. Реальные настройки пользователя этим исполнителем не создавались/не менялись.

`S2SettingsPanel.Draw(S1Player,S1Game)` рисует готовую IMGUI панель и возвращаетtrue только после успешного сохранения/применения. Ожидание привязки — реальный Event.current KeyDown/MouseDown, Escape отменяет; keyboardинъекций нет. Sliders обзор/прицел/скорость keyboardlook, fontpreview, явные conflicts, исходные настройки как draft, cancel/reset и save/apply. Публичные `IsCapturing`, `CancelCapture()`, `DiscardEdits()`. GUI.skin глобально не меняется. После Save Current обновлён и Avatar.ConfigureLocomotionBindings применён к переданному игроку; microphone/radio/VOX/PTT модуль не дублируется.

Root integration: добавить tab Настройки и вызвать Draw; `IsCapturing` должен блокировать HUD Inventory/Escape close в Update, иначе Update закроет панель до OnGUI capture. Escape при capture вызывает CancelCapture. При новом localplayer вызвать `S2Controls.Current.ApplyTo(avatar)`. В Game/Hud читать новые extra keys, font изCurrent.FontSize; отдельный aim scaling подключает Current.AimSensitivity — этот пакет не меняет Core/Avatar и не утверждает, что aim уже связан. Прицеливание принимает абсолютную чувствительность, поэтому root должен правильно соотнести её с базовой Movement.MouseSensitivity. Game parameter сейчас оставлен для стабильной сигнатуры, panel от него не зависит.

Проверка: narrow netstandard2.1 компиляция этих двух UI файлов против установленных UnityDLL и последнего CoreDLL, с минимальными type stubs S1Player/Game,0ошибок/0предупреждений. Полная Unity/NGO/Editor, реальная JSON-загрузка в player, сохранение/перезапуск/rebind conflicts и экран настроек в игре не проверены. Это не T2.
