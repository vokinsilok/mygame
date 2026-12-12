# S4/T4 — vehicle issue height78

**RELEASED / source-only / не применено / не скомпилировано / Editor/native не запускались.** Writer освобождён; active77, scenes/.meta, manifests, CURRENT, стенд/БД, процессы и старые evidence не менялись. Делегации, тестов, Editor/клиентов/сервисов не было. Root — единственный writer продукта/стенда. Отдельный сообщённый Root found COMMIT→ACK/motor quarantine не исследовался/не правился этим пакетом и не является разрешением снова активировать found.

## Факт и точная граница вывода

Прочитан normal native-dc65567df0d143f4ae01ce73d92d7314: движение к гаражу и travel replay сохранили актуальное положение(41.045536,.994378567,-13.1289091); market step10 прошёл, step13money99393; step14 vehicle-buy-quote Motorcycle отклонён S4_VEHICLE_ISSUE_SPACE_OCCUPIED. Последняя подтверждаемая стадия — quote, confirm в этом маршруте не отправлен; money99393, native exit0/cleanuptrue. Route_complete=false/STEP_RESULT_RESPONSE_ERROR сохраняется. Exact runtime collider, вызвавший отказ, не записан: **нельзя объявить статическую ошибку единственной actual причиной**.

Content77 scene85ea558b915b3d781bb4cd5878f8b5d78c8ea32758cc492a48344d3254b2855f показывает, что старая формула rootY=supportY+.1 ставит низ issue envelope ниже центральной опоры у всех7ground моделей. CONTENT-BOUNDS.json — только арифметика authored dimensions, не physics measurement. Motorcycle−.06530003, Bicycle−.06575004, Bus−.07205, Car−.06395, OffRoad−.068, Quad−.0635, Truck−.0715999м. Уточнение исходной гипотезы: **−.21909 относится к Boat, не Car**, и не применяется как land дефект: у Boat другая water/draft ветка. Helicopter прежний bottom+.105м.

## Один runtime hunk

`runtime.patch`, preimagea014f29a955e8d106929cdef2ddb36c88ec48e00a5d5f8068905f9443c66e99c → proposed848fca8bd5e52df94d573866b23edf9f2555a432eb34a1956f07dd62f93776c2. Полные preimage/proposed только для review; после любых sibling изменений Root переносит hunk, не старую целую копию.

В том же S4VehicleIntentsServer добавлены2малых private static метода без нового runtime API/слоя:

- S4StableIssueSupport принимает normal≥.9 и обычную неподвижную опору карты: исключены attachedRigidbody, CharacterController и parent NetworkObject. Это не позволяет исправленной высоте выдать машину на голове игрока/крыше другой сетевой машины или movable prop. Исключение collider из occupancy **не добавлялось**: занятость всё равно проверяет полный OverlapBox.
- TryS4LandIssueOrigin получает конкретный PhysicsScene, centre+4угла реального IssueHalfExtents, повёрнутых yaw станции. Все5support rays используют прежние start+5м/12м/DefaultRaycastLayers/IgnoreTriggers/normal≥.9. Если хотя бы одна опора непригодна — следующий существующий кандидат. rootY=`maxSupportY + half.y − centerY + .1`. Поэтому bottom полного горизонтального envelope находится на прежнем clearance.1м **над наивысшей измеренной опорой footprint**, а Y не выдумывается и ground collider не игнорируется.

Отдельный произвольный перепад≤.18м не добавлен: у больших Bus/Truck это могло бы запретить обычные небольшие уклоны. Перепад опор измеряется QA и требует review для подозрительных площадок; дальнейшие выступы/препятствия между лучами по-прежнему отсекает OverlapBox. Runtime продолжает запрашивать прежний default surface PhysicsScene; Editor comparison подаёт отдельный preview PhysicsScene в тот же private метод.

Остальная последовательность сохранена: те же32candidate attempts(включая8повторов ring0), геометрия streaming-ready/footprint radius, yaw, Boat water/draft, NLR300м/текущий body, OverlapBox/mask/IgnoreTriggers, настоящий reservation collider и Physics.SyncTransforms, OperationId/UID/epoch/SimulationMilliseconds, pins/TTLs/cleanup, permissions, separate quote/confirm и durable payment/replay. Предварительная quote и окончательный reserve используют тот же расчёт. Цены/узлы/владение/серверный транспорт не меняются. Helicopter проходит land ветку; Boat код не меняется.

## Reduced Editor comparison для Root

Новый source-only `S4/Editor/S4VehicleIssueHeightComparison78.cs`, явный entry `DevGame.S4.Editor.S4VehicleIssueHeightComparison78.Run`. Не импортирован/не исполнен здесь. Требует actual6000.3.27f1, clean own S4 scene, исходный85ea…/manifest-r3, exact proposed runtime source848f… и сохранённый geometry helper24dca…/capabilityPROOFe083…. Без игровых client/server flags и без Play mode.

Повторного клонирующего framework нет: через узкий Editor reflection helper использует **уже принятый pinned private MeasurementWorld** из77: saved9collisiontiles → NewPreviewScene → valid/nondefault guards → точные collider clones → ClosePreviewScene bool/cleanup aggregates. Изначальная capability была реально подтверждена Root isolated positive/default-negative rays. Не используется запрещённый EditMode SceneManager.CreateScene и нет fallback на default physics.

Новую формулу QA тоже не копирует: reflection вызывает настоящий compiled TryS4LandIssueOrigin из proposed server source с preview query world. Старую formula support+.1 QA вычисляет отдельно как baseline77. Для каждой из3hub garages выполняются7ground моделей; дополнительно s4-flight-service/Helicopter: **план22cases×32=704attempts**, не объявленные измеренные числа. В каждый case пишутся все реальные center/corner rays/normals, supportSpread, old/new origin/bottom, overlap lower-bound/count saturation/типы, наличие именно центрального support collider среди overlaps, old/new supported/clear counts. Любой case с newClear=0 или newClear<oldClear помечается requiresReview; helper не форсирует хоть один успех.

Scope сравнения — только pinned static geometry. Сохранённые/живые машины, NPC/actor capsules, population, NLR, permissions, streaming waits, quote/payments не моделируются. Дополнительные8authored envelopes здесь **не нужны** для сравнения высоты и намеренно не подменяют реальные saved fleet poses. В частности уже закоммиченный found Helicopter может законно занять service cells в игре; статический Editor clear не отменяет такой runtime отказ. Dynamic-support rejects нужно отдельно подтвердить actual native, их нельзя вывести из statics-only QA.

Выход будущего Root-run — новый create-only `work/s4-integration/vehicle-issue-height78-editor-r1/MEASUREMENTS.json` либо FAIL.json с честными completedCases/partial rows. Inputs/source/meta и collision SourcePins проверяются, NetworkManager должен оставаться off. Нет scene/asset Save, исходная clean own scene остаётся открытой для Root, авторская S3 не открывается/не сохраняется. Existing22/704 census — проверка завершённости перебора, **не PASS транспорта/игры**. Подготовленные методы0измерений не содержат.

## Следующий шаг / критерии

Root сохраняет77 FAIL/once/receipt и сначала разрешает отдельный motor/ACK исход. Затем review+guarded hunk apply/runtime+QAhelper import, compile и reduced Editor comparison. Нужны actual candidate counts, ясное различие old support-overlap/new clearance и разбор всех requiresReview; неизвестный новый отказ не обходить. Все existing .meta/scene bytes должны остаться прежними. Actor0/latest деньги брать из нового snapshot B, не из прошлого99393.

После согласованного78 server/client/content — ordinary подход того же персонажа к гаражу, fresh normal market/vehicle-buy-quote с настоящим Token/актуальной ценой40000, **отдельный** confirm с новой operation. Quote не списывает; при реальном accepted commit одна плата40000, один исходный purchase UID, нормальный spawn/motor projection, normal Enter/grant/input/stop/Exit. Exact confirm replay сохраняет исходные operation/args/token и не списывает второй раз; restart/UID/деньги/parts — существующими средствами Root. Реальные препятствие/динамическое тело/неподходящая опора/NLR/права/не-ready по-прежнему отклоняют. Пересчёт Editor не доказывает runtime или Motor.AuthoredEquipment; текущий motor defect вне этой области.

Выполнено здесь: адресное чтение источника/evidence, точная статическая bounds таблица, runtime single-hunk и QA source proposal. Не выполнены компиляция, actual22cases, native78 quote/confirm/replay, движение/сохранность и независимый review. Writer освобождён.
