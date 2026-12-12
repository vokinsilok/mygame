# S4 resource placement39 — RELEASE, только исходники

Назначенные 3 C# targets готовы к guarded integration Root. Writer освобождён; после этого freeze пакет не менять без нового задания. Active, Editor/Unity, игра, тесты, сервисы и БД исполнителем не запускались и не менялись. Это исходники для ближайшего owned production/retest Root, не изготовленные ресурсы или T4 PASS.

## Вход и границы

Точные before/after/preimage/patch/meta SHA — `PINS.json`. Preimages взяты с actual active после resources24 и Root asmdef fix. `SurveySupport()` Root сохранён дословно. Все 3 существующих `.meta` сохраняются byte-exact; новых файлов Unity нет. Только:

- `S4/WorldResources/Editor/S4AttachWorldResources.cs`;
- `S1/Runtime/S4WorldResourceMarker.cs`;
- `S1/Server/S4WorldResourcesServer.cs`.

Producer input прежний `Assets/DevGame/S4/OriginalWorld/original-002/manifest-navigation-prepared.json`, SHA `70bf8a68f5b73e4e2ecf4774c9aac2e8189ceade4f654c04aa17a9064c50ad3c`. Он не перезаписывается. Основание — readonly `work/s4-integration/resource-support38-survey.json`: 51 measured anchor; для двух water first-hit — собственный pump box, для rail-crossing/search-a — fence; исходная конкретная опора у всех трёх присутствует.

## Изменение producer

До создания output каталога, assets или записи сцен проверяются pins обеих сцен каждой из 29 tiles, отсутствие Navigation, отсутствие уже созданных marker/visual, затем все 51 исходные опоры/позиции и все планы размещения/подхода.

Исходная опора разрешается исключительно по полному measured `ColliderId` (hierarchy + точный индекс Collider), в exact `CollisionScene`. Отдельный `Collider.Raycast` обязан подтвердить исходную точку с прежним допуском 0.25м и slope≤35°. Ближайший first-hit больше не подменяет доказательство исходной опоры. Отсутствующий/неоднозначный ID останавливает процесс.

Для ящика сначала проверяется исходный XY, затем до 16 колец по 1м, 16 направлений на кольцо: максимум 257 XY, горизонтальный радиус16м. Кандидат остаётся в исходной exact collision tile с отступом, где Navigation отсутствует. По уточнённому контракту Root разрешён переход на другую существующую pinned ground shape: конкретная исходная опора и канонические generated terrain/roads этой tile. Другие roofs/fences/decorations остаются препятствиями для clearance, новой землёй они не становятся. Создания/изменения solid geometry нет.

Y берётся из настоящего ray hit; выбирается конкретный новый ColliderId. Под upright crate нужны slope≤5°, 9 footprint hits по тому же collider (сетка ±0.45м, перепад относительно центра≤0.05м). Проверяется box1×1×1м, низ на +0.04м. `ComputePenetration` проверяет все enabled active non-trigger solids данной tile, включая исходную опору; пересечение>0.003м закрывает кандидат. Дополнительно сохраняется расстояние2м от других исходных/уже спланированных источников.

Подход проверяется реальной capsule r0.35м/h1.8м с нижним допуском0.08м. До16 вариантов подхода на радиусах1.35/1.85м. Источник нельзя объявить доступным только по свободной capsule у конечной точки: нужен наземный прямой маршрут от свободной точки исходного окружения (до8 направлений на расстоянии1м от original anchor). По маршруту ≤80 переходов с шагом≤0.25м: настоящие ground hits, slope≤35°, локальный перепад≤0.25м, capsule clearance на каждом шаге; путь не пересекает объём будущего ящика. Общий newY−originalY не ограничен0.75м: нельзя делать скачок/телепорт между соседними опорами. Проверяется весь LOS от измеренного approach-eye до source target. Условия строже согласованного локального предела0.75м.

Каждый выбранный план записывается в output `Anchors[].Position/ColliderId/SupportSlopeDegrees/ResourcePlacement`. Runtime уже читает позиции из bootstrap manifest; дополнительный MonoBehaviour/attach не нужен. Каталог/signature пересоздаётся по output Anchors **до создания marker**. Equality всех 51 stable source UID с исходным каталогом проверяется явно. Старые anchor IDs и world ID не меняются.

`RECEIPT.sources[]` содержит original/new Position и ColliderId, новый slope, измеренный approach, candidate index, footprint min requirements/фактический максимальный перепад/наклон, фактические maximum penetration, eligible ground IDs, ray hits, точки наземного маршрута с collider/slope/step/penetration. В output anchor также остаётся original Position/ColliderId и input SHA. Числа появятся только после actual production Root; этот пакет их не выдумывает.

## Вода и runtime LOS

Все три water Position сохраняются из input без переназначения. Для depot/station producer разрешает два **точных**, закреплённых scene SHA pump box ColliderId из Survey38, проверяет Box type/размер0.75×1.4×0.85/center/scale/world pose/no Rigidbody и наличие настоящего `PotableWaterHandPump` visual в exact anchor. На marker сериализуются прямые `Collider[] OwnedObstacles` внутри той же collision scene.

Runtime никаких hierarchy-name поисков не делает. Допуск требует текущий активный marker с matching anchor/content signature/position и PhysicsScene, exact serialized Collider reference, same scene, enabled active BoxCollider/non-trigger/no Rigidbody. Он применяется только к water источнику. Новый `NearS4Resource` просматривает **весь** ray segment: own pump не скрывает другие стены, объекты и игроков за ним. Прежнее исключение собственного `S1Player` сохранено; чужие игроки не игнорируются. Прежний общий endpoint допуск0.25м убран, чтобы произвольное препятствие рядом с target не стало разрешённым.

Остальные проверки дистанции/CollisionReady, Body/admission/damage hold fences, working clock, stock, durable coordinator, ACK/once/replay/UNKNOWN сохранены дословно. Новый runtime delta ограничен методом `NearS4Resource` и marker ownership helper.

## Порядок интеграции Root

1. Проверить все before+meta SHA из `PINS.json`, применить 3 narrow patches; сверить after SHA. Иные версии не перезаписывать полным proposed.
2. Необходимая компиляция, затем собственный actual `S4AttachWorldResources.CreateNew`. Existing resources36/37 FAIL логи сохранить; входной prepared manifest неизменен. Output по-прежнему `Resources/resources-001`, `manifest-resources.json`; повтор поверх созданного каталога запрещён.
3. Проверить receipt51, все перемещения/ground-route measurements, все source IDs/signature, только29 own scene pins, отсутствие solid/catalog дельты. `NavigationSourceCatalog` services002 и995 готовых Data/pins сохраняются.
4. Final Nav29 по `manifest-resources.json` и его новым точным scene pins; затем Scene24/runtime bootstrap по финальному Nav manifest, сборка и meaningful T4.

## Ограничения и адресный T4

Проверена только целостность исходников: actual before/meta, точное сохранение SurveySupport и server remainder, narrow diff. C# не компилировался; физические проверки/переносы не исполнялись. Preview-only probes временные, уничтожаются через Dispose; диск до полного preflight не пишется.

По Survey38 ещё4 исходные search slopes 7.71°/9.92°/22.49°/30.96°: first-hit совпадает, но horizontal crate clearance не доказан. Новый producer ищет реальное ровное место; если его/назeмного пути нет в bounded наборе — явный FAIL **до первой записи**, с anchor и счётчиками причин. Это требует actual owned Editor retest, не ослабления guard. Поиск прямых наземных коридоров ограничен; он может консервативно не найти существующий обход вокруг сложного препятствия. Новые roof/solid supports и глобальный pathfinding здесь не добавляются.

Точки/clearance проверяются в своей exact tile с отступами; source/route не переходят в соседние tiles. Sampling маршрута — authoring preflight, не подтверждение настоящего CharacterController/NavMesh пути или графики.

T4 Root: физически подойти/попить у всех3насосов; собственный box допускается, стена/другой игрок перед ним и за ним блокируют; выходим/входим в stream tile и после Nav reload сохраняются exact refs. Rail crate действительно снаружи fence, новый manifest/marker/signature совпадают, наземный подход без прыжка/телепорта. Проверить перемещённые steep anchors. На двух клиентах сохранить прежние hold/cancel/damage/body/admission fences, общую stock revision, атомарную выдачу, UNKNOWN/replay/рестарт без reset/дубликатов. Ни один из этих игровых результатов здесь не заявлен.
