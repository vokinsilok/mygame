# S4 final-content — изолированное предложение

14 target-файлов, только `work/s4-integration/s4-final-content/`. Active/Unity/Blender/сборки/тесты/БД/сервисы этим writer не запускались и не изменялись. Авторские S3/FBX/анимации остаются исходниками. Это исходники производства и привязки, не game/art PASS.

## Применение

`MANIFEST.json` содержит точные current-before/after SHA всех target, `preimages/` — прежние четыре редактируемых файла и meta. База: применённый Scene24 с шестью Root-квалификациями `S4SceneAuthoringShared.World`, Root services pin `a2065e9134a6e839cdf20d5454d475abebd160138c946299f0d08017b828cfe3` и уже применённый ballistics12/`S4Vehicles.cs` pin `ac7b128804d3a6f5c63ff548d176680ede12510b4bfad846e917b12897ab3dd7`. Эти deltas сохранены. Существующие .meta идентичны. `APPLY.py` без флага только проверяет; `--apply` Root применяет при остановленном Editor. Writer выполнил только read-only проверку, 14/14 совпали.

Ballistic Runtime API должен присутствовать до компиляции Editor consumer: `S4VehicleBallisticRig.cs` SHA `eb207aadf5b77b8850bd9563c69cd59d68f6c9d2d10a47e87de3a3980e038938`; контракт пишет rebase, здесь он не дублируется. Новый Editor код входит в существующую SceneBinding.Editor assembly, нового framework/renderer нет.

Порядок Root:

1. Hub decoration уже фактически выполнен Root (decorate25): `manifest-decorated.json` SHA `0d6c21e472e377b73afc2bfd1be623890f010647b40ad2d94b9aaf474aff5f75`, изменения только tiles11-25/19-21. Новый pass требует именно этот вход.
2. `DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.CreateSpecialServicesNew` — до NavMesh. Выходы `Assets/DevGame/S4/OriginalWorld/original-002/Decorations/special-services-001/` и новый `manifest-services.json`; прежние geometry/hub manifests не перезаписываются. Внутри `service-bindings.json`, `navigation-source-catalog.json`, новые source bundles только изменённых tiles, before/after `RECEIPT.json` либо честный FAILED.
3. Root world-resources pass после services может добавить query-only markers/visuals и выпустить `manifest-resources.json`, сохранив services catalog; этот пакет чужие resource files не меняет.
4. Root-owned `DevGame.S4.Editor.S4BakeNavigation.Run` читает окончательный resources manifest (либо services, если отдельного resource pass нет), выпускает navigable/runtime. Каталог остаётся `Assets/DevGame/S4/OriginalWorld/original-002/Decorations/special-services-001/navigation-source-catalog.json`. Scene guard переключён на него.
5. `DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.CreateNew` с явным `DEVGAME_S4_RUNTIME_MANIFEST_SHA256` — прежний guarded derivative command. Он теперь добавляет две специальные станции, проверяет путь пешком по реальному NavMesh и покрытие всех9категорий; создаёт family VFX/artifact assets. Все исходные Scene24 weather/roof/private projection, seed/world IDs, 16dens/9found/6groundstations сохраняются.
6. Независимо вызываемый `DevGame.S4.SceneAuthoring.S4VehicleBallisticsFinalizeNew.FinalizeNew` — после реального binder COMPLETE и сохранённой scene. Использует публичные `S4ActorVehicleCreateNew.Output/ReadVehicleBindings`; literal v5 не зашит. Фактический v5 index Root сообщил `59d4cd1c1021ac5ebb4323f3e399651c02fda091d970d4b8d479cadb75ce9c34`.

CreateNew/FinalizeNew не перезаписывают собственные completed/partial outputs. FAIL не удалять и не обходить; новый запуск после исправления требует адресной работы с сохранёнными receipts, а не нового импорта25ассетов ради passed.

## Транспортные ballistic bindings

Finalizer меняет девять существующих prefab assets и сохраняет их GUID, NetworkObject local fileID и GlobalObjectIdHash, прежние rig/seat/mesh/hull ссылки. Перед первым изменением пишет BEFORE с prefab/meta SHA и исходным index/COMPLETE SHA. После каждого Save/реимпорта вызывает DTO.Validate. В конце требует неизменный старый binding-index/COMPLETE и работоспособный ReadVehicleBindings. Новый `Output/BallisticsFinalization/v1/COMPLETE.json` содержит отдельные before/after prefab SHA, query paths/энергию/пороги/union bounds. Прежний binder COMPLETE не подменяется.

Все model.Slots получают явные primitive trigger colliders layer2. Body/стёкла/колёса/аккумулятор/видимый двигатель/ротор/винт привязаны к exact named LOD0 mesh transforms. Для закрытых engine/fuel/fluid volumes, не имеющих отдельного внешнего renderer, используются конкретные EngineService/FuelService/FluidService anchors и явные метрические размеры compartment; это не выбор ближайшего узла. Слоты не выводятся из PurchasePrice. Каждый part shape имеет собственный S2BallisticSurface, явные Kind/Thickness.

Body JoulesPerHp: bicycle250, motorcycle700, quad850, car2000, offroad3000, truck4500, bus4000, boat1800, helicopter3000. Wheel180/penetration0, battery200/6, engine450/12, fuel250/3, fluid180/3, propulsor240/5, rotor250/8; body threshold4. Типы толщин и конкретные размеры находятся в switch consumer. S2SurfaceKind пока не имеет rubber/plastic: мягкие колёса/резервуар жидкости явно используют Wood как низкоустойчивый proxy; это ограничение существующего ballistic material enum, не заявление о деревянной шине.

Все места получают Head/Chest/Abdomen/LeftArm/RightArm/LeftLeg/RightLeg: 11 seated primitive shapes на место (по два сегмента рук/ног). Seat/Eye берутся из реального serialized replica rig; Seat ref обязан быть **тем же**, что motor.seatAnchors[index]. Head содержит actual Eye; водительские кисти ориентированы на фактический SteeringPivot. Query geometry не добавляется в hullColliders/solver. LocalQueryBounds включает initial union и аналитический swept envelope main/tail rotor/propeller вокруг реальных pivots; колёса покрыты measured radius + actual suspensionDistance, включая spin/steering. Попадания остаются точными по актуальным primitive raycasts, broadphase лишь консервативен.

## Причал и авиасервис

Pass оставляет шесть ground stations и создаёт ещё две Garage+Workshop станции: Boat и Helicopter. Реклама категории происходит только после выполненных измерений.

Причал ищется на существующих водных треугольниках около canal/river-bridge: мокрый actual boat hull по девяти точкам, bed depth>draft+.5, сухой берег в8–28м, normalY≥.94, берег на water+.15..1.3м, фактическая свободная berth pose. Площадка/трапы/опоры строятся из измеренного берега/дна и авторской конструктивной толщины; Y не угадывается. Поворот лодки даёт выходы на сторону причала. После изготовления снова проверяется hull clearance. При несовместимости — FAILED с bounded dockMeasurementSurvey по фактическим water tiles/проверенным треугольникам/bed/shore hits/высотам, а не неподдерживаемая Boat category.

Авиасервис использует существующий helipad, девять реальных опорных измерений, spread<.65м, свободный helicopter envelope. Собственные бетонная площадка/измеренные фундаменты/доступный пешеходный трап/разметка/стойка и таль видимы и имеют честную физику. У причала есть настил, измеренные сваи, ограждение с открытой berth стороной, стойка/таль/знак. Без нового WorldId и без сброса данных.

Меняются только затронутые собственные collision/visual tiles. Nav bundles добавляются, старые не перезаписываются. Финальный catalog сохраняет schema `devgame-s4-navigation-catalog-v1`, Tiles1024; все1024 collision pins имеют Role=`generated-collision-scene`, включая hub tiles. ID/ревизия original-002 сохраняются, добавляются service anchors; bounds соответствующих существующих POI расширяются фактической service geometry. После Root bake scene command обязан подтвердить SamplePosition и PathComplete от реального dry-shore/landing approach к стойке. Только это даёт navigation/access proof; source pass сам его не заявляет.

## Аномалии и артефакт

Существующий `S4ZonePresentation` расширен четырьмя явно назначенными family templates и bounded visible-instance catalog: до64аномалий/128артефактов. Это прежний presentation component, без нового render pipeline, physics или damage owner. Editor создаёт собственные particle texture/materials, reduced core meshes/2LOD и отдельные synthesized PCM16/22050Hz idle/trigger WAV для Fire/Gravity/Acid/Electric. Фазы Rest/Preparation/Triggered/Recovery связаны прямо с committed server enum; known server phase deadline регулирует подготовку, клиент сам не переходит в Triggered. Fire — пламя/искры, Gravity — кольцо/орбитальный мусор, Acid — зелёный пузырящийся туман, Electric — разряды/ломаные светящиеся meshes. Активная фаза ограничена128/160/256particles, звуки3D ограничены32м; дальний LOD оставляет упрощённый core. `SceneOutput/ZoneVisuals/CONTENT-RECEIPT.json` содержит actual Editor outputs и метрики, когда команда будет выполнена.

Артефакт — реальный original S1 ArtifactCluster LOD0/1, нейтральная минеральная производная0.45scale с identity root и reduced LOD, без Collider/NetworkObject/нового UID. Происхождение: `assets-source/s1/zastava-pump/PROVENANCE.md`; OBJ/лицензия сохраняются. Единственный серверный item template здесь Artifact; effect/charge не представлены в DTO, внешний вид их не угадывает.

Модель создаётся **только** для ItemUid+Position из actor-private `PhysicalArtifacts`, уже отфильтрованных server Revealed+distance+Visible. DetectorSignals содержат только дистанции, дают существующий beep и никогда не получают world renderer/позицию. Остановка детектора сама по себе не скрывает уже совместно проявленный предмет: решение остаётся в серверном PhysicalArtifacts. Исчезнувшие IDs удаляют визуал. Транспорт/подбор/победивший UID остаются существующим server intent/transaction; visual class не создаёт предмет и не назначает успех подбора.

Перед принятием frame проверяются актуальные world/owner/private admission/body; stale>5с, logout, world/owner/body смена убирают FX/artifacts/audio. Существующий private sender/clientContext и weather Ready/Covered из Scene24 не менялись. Ни скрытые позиции, ни field catalog, ни случайные клиентские damage/spawn таймеры не добавлялись.

## Что ещё проверить Root

Нужны компиляция и действительное выполнение special-services → resources → nav → scene → ballistic finalizer. Выбор берега, геометрические зазоры, путь по трапу, exact NetworkObject identity, shot-to-part/shot-to-rider с swept rotor, ремонт/гараж/лодка/вертолёт и авторитетные anomaly/physical-artifact сценарии требуют T4. Экспорт/производство Editor не равны игре или художественному принятию. Сохранять собственные FAIL/once/receipts и существующие данные.
