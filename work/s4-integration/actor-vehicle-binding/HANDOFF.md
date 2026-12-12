# S4 actor/vehicle binder — proposed пакет для Root

21.11.2026. Writer ограничен этой папкой. **Написано и статически просмотрено; Unity/C# compiler, shader compiler, импорт и игра исполнителем не запускались.** Это не Editor PASS и не T4/game/art PASS. Frozen ассеты и active Assets/Scenes/ProjectSettings/CURRENT не менялись. Blender/серверы/БД/тестовые наборы не запускались.

## Перенос и явный запуск

`source-overlay/` зеркалит пути от корня репозитория. В нём3EditorC#, собственный shader, asmdef, ContractPins.json, разрешённый Root runtime presentation helper и новые .meta. Пакет содержит только новые targets; `MANIFEST.json` записывает before/after SHA, ожидания отсутствия и GUID. Root выполняет обычный guarded apply, сохраняя существующие файлы/метаданные.

Сначала нужен acquisition DTO от s4_rebase: `S4VehicleContent.cs` afterSHA `3babfa9253017d22944e45f1031b9458d000f97d8f805dfea813ea27a1ccbd17`. До его применения EditorC# не обращается к отсутствующему типу напрямую и может компилироваться, но команда явно остановится на `S4_BIND_ACQUISITION_INITIAL_PARTS_CONTRACT_REQUIRED`. `ContractPins.json` принимает только reviewed before/этот after SHA; все остальные контракты имеют один точный SHA. Другой merged hash требует отдельного review/pin update, автоматического допуска нет.

Единственная команда:

```text
DevGame.S4.ContentAuthoring.S4ActorVehicleCreateNew.CreateNew
```

Меню: `DevGame → S4 → Actors and vehicles → CreateNew frozen v1`. Root может вызвать тот же метод через свой bounded Unity `-executeMethod`. При отсутствии compilation/import proof не заявлять, что команда уже выполнена.

Output фиксирован: `Assets/DevGame/S4/Content/ActorsVehicles/v1/`. Если существует папка или её .meta, команда отказывается работать, включая частичный прежний output. В случае ошибки `BINDING_FAILED.json` и частичные файлы сохраняются; автоматического удаления/перезаписи/повторного seed нет. `Read*Bindings()` отказывается читать FAILED output, даже если рядом оказался COMPLETE.

Перед созданием объектов открывается сохранённая Root-owned сцена `Assets/DevGame/S4/Scenes/ZoneWorld_S4.unity`. Альтернативу внутри `Assets/DevGame/S4/` можно явно задать `DEVGAME_S4_BIND_ENTRY_SCENE`. Dirty сцены никогда не сохраняются и вызывают отказ. Чистый startup untitled в batch сначала заменяется этой сохранённой entry: это обходит подтверждённое Root ограничение Unity на additive scene при unnamed startup. В GUI непустая unnamed сцена вызывает отказ.

Затем создаётся **одна** additive scratch scene, которая немедленно сохраняется только в новом `v1/_AuthoringScratch.unity`. Все временные модели создаются в ней; model prefab instances unpacked в собственные объекты с сохранением ссылок на FBX meshes. Авторские S3/entry сцены не сохраняются и не получают новых объектов. В конце scratch закрывается, активной остаётся entry. Сохранённый scratch пустой и не добавляется в Build Settings.

## Что создаёт команда

Исходный MANIFEST pinned: `8e5e7fe774a9aecd563d9e31d6406a5d4170e66beaf25dd3f3d4a78c809c7a87`; MATERIALS pinned: `be341c1365f30a80c397390e9a6940ede1cdc05147de3dc3cf116c68bcf76544`. До первой записи проверяются все236 файлов frozen index. В Unity копируются только25FBX и действительно используемые PNG-карты. BLEND, previews и authoring scripts не копируются; исходные лицензии остаются в frozen пакете.

Создаются16population prefabs/controllers,9vehicle prefabs,3LOD на каждый, материалы/packed maps и JSON refs. FBX import: Generic для actors, None для vehicles, scale1/file units, bakeAxisConversion, import normals/Mikk tangents, без mesh/animation compression, без optimizeGameObjects. Меши readable для фактического vertex bounds осмотра; финальная оптимизация памяти/производительности не заявлена.

У каждого LOD проверяются фактические mesh vertices (для skin через BakeMesh), min/max относительно authored bounds с допуском≤1% каждой размерности. Неизвестный/пропавший renderer, лишний renderer, отличающийся scale/root rotation, потерянный материал или anchor блокирует команду. Успешные измерения записываются в `Inspection/<key>-bounds.json`.

## Настоящие clips и состояние популяции

Биндер читает `ModelImporter.defaultClipAnimations`, требует ровно5реальных takes, однозначно находит Idle/Walk/Run/Attack/Death по точному имени либо `|suffix`, сверяет длину исходного frame range. Неизвестное Unity-имя/диапазон — явный fail с реальными названиями. Синтетические clips/кривые и имитация наличия animation не используются.

Пять source clips сохраняются. Дополнительно импортируются3subclip из **того же Attack take**: Windup1–17, Commit18–26, Recovery27–36 относительно authored source range. Это не дополнительные FBX takes и не создание нового движения. Idle/Walk/Run loop, Attack/Death/фазы non-loop с удержанием последнего кадра; applyRootMotion=false, root rotation/translation baked into pose. `Inspection/<profile>-takes.json` содержит реальные default takes, ranges,8configured clips и число curve bindings загруженных clips.

Controller имеет параметры существующего Replica: PopulationState Int, AttackStage Int, AttackKind Int, Health Float, Carcass Bool. Rest→Idle; Roam/Search/Return→Walk; Chase/Flank/Fear→Run. Для каждого реального profile attack kind существуют отдельные Windup/Commit/Recovery states: enum None0/Windup1/Commit2/Recovery3 не перепутан. Скорость каждой фазы соответствует профилю; endpoint удерживается до следующей серверной стадии. Клиент не назначает урон и не создаёт атакующие операции.

Death — единственное назначение AnyState transitions (Carcass, Health≤0 или Behaviour Dead). Другие переходы перечислены только из живых states; из Death нет выхода, canTransitionToSelf=false. Поэтому смерть играет один раз и не возвращается в Idle при смене параметров. Точность server-stage playback/плавность и поздний observer мёртвого тела ещё требуют реальной игры.

Population prefab: root NetworkObject, S4PopulationReplica, kinematic Rigidbody без gravity, CapsuleCollider по canonical radius/height (Unity minimum height≥2radius), Generic Animator, реальный recursive AimPivot. Проверяются AimPivot +Z forward и реальный `ValidateContent(profile)`. Query layer0/Default; `binding-index.json.requiredPopulationOpaqueLayerMask=1`. Root должен включить этот бит в фактические OpaqueLayers и проверить матрицу физических взаимодействий.

## PBR/opacity

Все material names привязываются по frozen MATERIALS.json, без white fallback на пропавшую карту. Исходные константы используются только там, где в MATERIALS реально нет texture. BaseColor импортируется sRGB, NormalGL как normal map, Roughness/Metallic как linear. Создаются реальные packed PNG: **R=metallic, A=1−roughness**. При указанных, но отсутствующих maps команда падает.

Собственный Built-in Surface Standard shader имеет `_PopulationOpacity` на всех материалах, в том числе всех renderer slots bloodsucker/psy-dog. Он сохраняет albedo/normal/metal/smoothness, применяет стабильный world-space Bayer cutout и тот же clip в generated shadow caster. Тонкие glass/rotor surfaces двусторонние; source glass alpha также участвует в dither. Это рабочее прозрачное представление, без обещания физически точной рефракции. Проект обязан оставаться на подтверждённом Built-in renderer; SRP вызывает отказ.

## Транспорт и authoritative contracts

Девять моделей берутся из существующих S4VehicleSettings; число мест/колёс сверяется с frozen metadata. Итого51место и28WheelColliders. В явных family plans заданы compound Box/Capsule hulls, COM, suspension, spring/damper/friction, параметры расхода и collision-energy. На визуальные детали MeshCollider не ставится.

Motor private fields заполняются SerializedObject: body/hullColliders/profile/wheels/seatAnchors/buoyancy/propeller/rotorHub. Replica private fields: тот жеbody, те жеSeatAnchors/Eyes, look limits/interpolation. Вызываются реальные ValidateEquipment/ValidateRig через reflection, без BindServer/StartServer/fake resolver. Rigidbody изначально kinematic/awaiting real bind; начальная масса равна **EmptyChassis + реальные InitialParts + жидкости**, без пассажиров/груза. Серверная mass update существующего runtime остаётся единственным writer после binding.

Каждый WheelCollider имеет source radius, suspension, driven/steering flag и part slot. Wheel meshes каждогоLOD группируются под исходный WheelAnchor с сохранением world position/rotation/scale. Отдельно группируются SteeringWheel/SteeringHandlebar, main/tail rotors и propeller. Boat имеет3реальных non-collinear buoyancy anchors, по0.65м³/0.50м полного погружения; draft0.35м — исходное предложение, не проверенная ватерлиния. Seats/Eyes/Exits и service/Cargo anchors сверяются с authored positions (2мм) и forward axis.

В JSON definition каждого vehicle есть полный InitialParts по всем model slots: SlotId, DryGrams, жидкость/ёмкость/заполнение/density и100/100health. Никакая масса/ёмкость не выводится из PurchasePrice. Non-liquid поля пустые/нулевые; fuel=vehicle-fuel/750г/л, fluid=vehicle-coolant/1000г/л. Вызывается реальный acquisition `ReadInitialParts()` после PopulateObject. Это templates, не создание durable UID и не изменение fleet.

Разрешённый Root helper `DevGame.S1.S4VehicleMechanicalPresentation` читает Replica.Motion, actual server WheelCollider.GetWorldPose, а на клиентах оценивает spin из server velocity/radius и steering из actual yaw rate/velocity. Работает только с дочерними visual transforms: не пишет Rigidbody/solver/input/authority, position root, fuel/деньги/детали. При stale/wreck клиентская оценка затухает; винты/роторы плавно останавливаются по server engine/wreck/stale. Серверный wheel pose остаётся чтением единственного действующего solver. Это visual estimate, не физическое доказательство; динамическое отображение снятого узла потребует соответствующей runtime projection, отдельный solver не добавлен.

`IS4VehiclePhysicsAuthority`, IPrototypeWorldStreaming, реальные session/driver identity, restore revision, runtime UID/spawn, вода, станции/гараж/ownership и сохранения связывает **Root существующим runtime**. Биндер их не создаёт и не подменяет. FoundWorld/FoundOperation/FoundVehicles не seedятся.

## Индекс и следующий шаг

`binding-index.json` содержит16roles/9models, prefab paths/GUIDs, controllers/AimPivot, concrete vehicle definitions/InitialParts, seats/eyes/exits/wheel collider/visual paths и все anchors. Public Editor helpers `ReadPopulationBindings()` и `ReadVehicleBindings()` возвращают реальные prefabs после проверки COMPLETE/index SHA. Root scene generator может назначить их в S4PopulationContent/S4VehicleContent, сохранив авторскую сцену отдельным контролируемым действием.

Успех обозначается лишь `BINDING_COMPLETE.json`; это результат будущего Editor command, а не доказательство игры. Root нужны compile/import inspection, actual shader/bounds/take/state-machine review, постановка в карту, functional drive/seat/exit/mutant/restore scenarios на нескольких клиентах и независимый T4 review. Массовые нагрузки и capacity claims здесь отсутствуют.

API сверялись с первичной документацией: [ModelImporter.clipAnimations/default takes](https://docs.unity3d.com/kr/current/ScriptReference/ModelImporter-clipAnimations.html), [bakeAxisConversion](https://docs.unity3d.com/kr/current/ScriptReference/ModelImporter-bakeAxisConversion.html), [root height baking](https://docs.unity3d.com/cn/6000.0/ScriptReference/ModelImporterClipAnimation-lockRootHeightY.html), [PhysicsMaterial Unity6](https://docs.unity3d.com/ja/6000.0/ScriptReference/PhysicsMaterial.html). Это не заменяет компиляцию на6000.3.27f1.
