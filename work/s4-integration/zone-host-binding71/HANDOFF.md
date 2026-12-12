# Host binding71 — source release

Пакет только proposed source. Active/Unity/Editor/тесты/сервисы/PG не запускались и не изменялись. Actual compile, физическая проверка, binding, boot и игра **не проверены**. Root применяет и выполняет пакет в том же T4. Дефект — ровно отсутствующий `S4ZoneHostContent` на существующем GameRoot; его нельзя исправить runtime default или fake Ready.

## Применение

Все10 create-only targets из `PINS.json`: новый `S4ZoneHostBindings71.cs/.meta` в существующем SceneBinding/Editor и три импортируемых JSON/.meta в `Assets/DevGame/S4/HostContent/host-071` плюс две folder.meta. Ничего поверх существующих файлов не копировать. Meta GUID заданы и зафиксированы package manifest. Существующие Runtime/Server/RootReadiness/PlayModeprobe/Header/scene helpers этот пакет не меняет.

После реального импорта/компиляции выполнить:

`DevGame.S4.SceneAuthoring.S4ZoneHostBindings71.CreateMissingBindings`

Затем отдельный source-only validation entry:

`DevGame.S4.SceneAuthoring.S4ZoneHostBindings71.ValidateCurrentSceneReadOnly`

Точные base pins: ownScene `534681408cb89bc79bc536d4a79637646d117ee990fefef3270ec72963710dfa`, sceneGUID `a316b3cf990b444a197a481a855c195d`; runtime height070 `c81e949b990822a98f232df67305647d3ac93f44737579e8626e6c4fae73bc6a`; full `1b1dd089520016b8250c410ff5852ba9bc27b133a1235bd472085afca35eda35`. SourceS3f2e2… read-only. BindingsPlan фиксирует52actual inputs, оба configSHA, exact anchors/catalog rows/collider hierarchy/geometry bounds, layers и legacy transform.

Producer допускает только отсутствие HostContent и нового `S4ZoneHostBindings71` child. Root game/bootstrap/population/vehicle/props/services должны уже существовать по1 на одном GameRoot. Проверяются actual pinned collision sources, ground hits/slope, default layer и unobstructed charger endpoints. Затем добавляются один HostContent и дочерний узел с4trigger-only BoxCollider, layer2. Nontrigger root colliders запрещены; solver/body/NetworkObject не добавляются.

Перед заменой рабочей сцены создаётся собственная кандидатная SaveAsCopy. Её YAML обязан сохранить все старые serialized blocks byteexact, кроме append HostContent в GameRoot.m_Component и append одного child в GameRoot.Transform.m_Children. Ровно15новых serialized objects: HostContent, container GameObject/Transform, четыре marker GameObject/Transform/BoxCollider. Любое другое изменение — FAIL до замены Rootscene. Кандидат сохраняется далее как `.yaml.txt`, его meta — `.meta.txt`; второй игровой scene asset не остаётся. Source/meta preimages также `.txt`, чтобы не дублировать GUID.

Далее атомарно заменяется только собственная Scene, проверяются реимпортированные refs/валидация/GUID/meta/bytes и неизменность inputs. OriginalS3 никогда не сохраняется. Output — `Assets/DevGame/S4/HostBindings/host-071/COMPLETE.json` с actualafterSHA/delta/physicalproof/validation. При ошибке — FAIL и preimages, без скрытого отката/перезаписи/возобновления. Старые Scene006/height070 receipts остаются историческими. Directory already exists → отказ; повторное применение поверх частичного результата запрещено.

## Конфигурация

`ZoneDefinition.json`: 4действительных семейства Fire/Gravity/Acid/Electric и4поля, по2spawnpoints, Items[] пусты, Anomalies Rest/нулевой phase deadline. Используются конкретные прежние measured approach/search anchors gas-station/pump/substation и существующее S1 поле «Заставы». VFX уже изготовлены в world-006; валидатор требует реальные4family templates с Rest/Preparation/Triggered/Recovery/обоими audio refs. Визуальные состояния/позиции по-прежнему приходят только существующей committed projection; новых отображаемых скрытых stocks/UID нет.

LegacyFieldId `legacy-zastava-gravity` — явный S4 authored alias для существующего S1 resource в штатном `S4ZoneLegacyImport.Propose`. Это не новый durable resource. LegacyPosition `(-2,.26,-49)` взята из настоящего `ZastavaPump.prefab` Transform5300438770607666610 и identity ancestors/scene overrides. Binder сравнивает её с фактическим `game.artifact.position` в Scene. Старый UID/его custody/consumed состояние читает исключительно существующий server import; Items пусты, никаких UID/legacy record/миграций/reset/refund/подбора/реформирования binder не создаёт. До реального server restore это не доказательство durable import.

`ClimateProfile.json`: явная фиксация уже существующего canonical autumn base `S4ClimateSettings.InitialWeather` и live definitions: 3hday/1hnight, transition120s, weather600–1200s, nightcool8°C, lapse.0065°C/m, water6°C, все8weather profiles включая Snow/Frost. Physical surface region взят из actual Surface bounds, reference altitude из measured zastava/ground(0). Климат не получает новых необоснованных biome multipliers; более глубокая настройка/баланс не объявлены готовыми. Канонические источники — индекс TECHNICAL_SPECIFICATION→WRL-003/ZON-003…007/BAL-080…084; отдельные CLM ID в существующем spec index отсутствуют.

`OpaqueLayers=BuildingLayers=1` соответствует реальному Default layer0 у стен/полов/terrain выбранных collision inputs. Collider proof требует именно его; ненулевой mask не ставится формально. Новые query-only markers — Ignore Raycast2, в masks не попадают. Новых layers и изменений tiles/Nav не требуется.

PoweredChargers: 2связи с физическими видимыми workshop counters depot/station. Trigger — тонкий объём над actual countertop, на skinWidth выше него, поэтому server LOS не перекрывается самим верстаком. Проверяются measured approach/support, расстояние≤2.5m и настоящий ray к endpoint. Неизмеренный зарядник «Заставы» не заявлен.

ExposureVolumes: 2ограниченных помещения, laboratory/research-east (radiation1/s) и relay/radio-room (psi1/s), из реальных floor bounds с inset по радиусу игрока и высотой actual capsule+skin. Это явная локальная authoring настройка по canonical base1dose/s, не runtime fallback. Hubs не заражаются. Баланс требует actualT4. Marker refs принадлежат тому же GameRoot/scene, при NGO DDOL переходят вместе с ним и остаются в default PhysX; existing server проверяет physicsScene и geometryReady, поэтому bunker local physics не получает эти источники. Cross-scene Collider refs не сериализуются: collider source из tile используется только для доказательства authoring.

## Контракт Readiness и ограничение проверки

Root может вызвать публичный `S4ZoneHostBindings71.ValidateLoadedHost(S1Game game)` на настоящем загруженном GameRoot до дорогого build и в своём Editor play-mode preflight. Метод не открывает/сохраняет сцен, не инициализирует Bootstrap/Network/DB. Он проверяет exact imported refs/masks/current bootstrap world/revision/hash, вызывает actual `ReadDefinition`, `CreateZone`+`zone.Validate`, `ReadClimate`, `S4ClimateRules.Validate/Create/Sample` для202measured anchors, проверяет4пустых поля/ноль authored artifacts/согласованныйlegacy/VFX и все4same-scene triggers/refs/rates. Созданные zone/climate — временные pure-domain значения, не сохранения. В PlayMode refs проверяются относительно фактического game.scene/default physics после DDOL.

Для производственного prebuild пути Root отдельно должен потребовать actual successful COMPLETE/newSceneSHA и этот validator; затем собственные bootstrap/Services/Population/WorldProp checks с реальным Network, которые делает Root. Пакет эти shared проверки не патчит. `ValidateCurrentSceneReadOnly` дополнительно сверяет COMPLETE/scene hash, открывает только own scene, выполняет physical source proof и не пишет JSON/сцену; результат идёт в Debug.Log. Проверка не заменяет native boot/admission/DB/legacy custody/restart/игру/T4.

Здесь выполнены только адресное чтение действительных inputs и изготовление proposed files/metas/pins/preimages. Команды binder/validation/компиляция/тесты не исполнялись. New sceneafterSHA будет только в настоящем receipt Root.
