# S4 special navigation45 — RELEASE readonly diagnostic

Новый isolated Editor helper + его `.meta`; active не менялся. Writer освобождён после freeze. Существующие producer, ReadSpecialStations, PathComplete gate, сцены, NavData, 1024 catalog rows, manifests и runtime readiness не меняются. Исполнитель не запускал Unity/Editor, компиляцию, тесты, сервисы или БД. Это подготовленная диагностика actual Scene44 FAIL, не исправленная геометрия и не игровое/QA подтверждение.

## Вход и назначение

Source/runtime manifest input: `Assets/DevGame/S4/OriginalWorld/original-002/manifest-runtime.json`, SHA `a9c17faf057db826f3fb40bd29a9b1e419fee16c177999e3b6aa24d634e141ab`. Evidence full manifest `manifest-navigable.json`, SHA `7627228898124c0d6978d1b68f3d9d15db0ed2aeff347e284392a2910c681626`. Оба exact SHA встроены в одноразовый helper.

Прочитаны actual S4SpecialVehicleServicesCreateNew: ReadSpecialStations/AddRamp/Piece; существующие private CollisionLease/NavigationLease; services002 bindings/receipt/catalog и два source bundles. Before code/meta hashes зависимостей закреплены в `BASELINE.json`/`PINS.json`; их preimages предназначены только для чтения, применять их нельзя. Новый Unity target и meta должны отсутствовать до guarded apply.

Scene44 впервые дошёл до настоящего nav-path check: `S4_SPECIAL_PEDESTRIAN_ACCESS_PATH_COMPLETE`. ReadSpecialStations бросает на первой неудаче, поэтому из одного FAIL ещё нельзя вывести состояние второго service. Диагностический метод измеряет boat и heli независимо, записывает Partial/Invalid как факты, затем продолжает ко второму service.

## Запуск Root

Применить только два NEW targets из `PINS.json` после absent guards и проверить exact after SHA/GUID. Оба файла — в существующем `S4/SceneBinding/Editor`, дополнительная asmdef не нужна. Existing source helpers/ContractPins не перезаписывать.

Публичный batch entry:

`DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.SurveySpecialNavigation45`

Также доступен menu item `DevGame/S4/Scene/Survey special navigation45 readonly`.

Нужна обычная owned Editor компиляция Root. Метод требует чистые сцены, Edit mode, пустой NavMesh registry; проверяет existing ContractPins, обе exact manifest SHA, S3 source SHA и SceneTarget stub SHA. Открывает сохранённый пустой SceneTarget без Save. Пользуется существующими CollisionLease/NavigationLease: ровно тот же 3×3 scope с identity registration, pin/GUID checks, удаляются только собственные NavMeshDataInstance. В конце восстанавливает entry scene setup (для стартовой unnamed scene — новую пустую unnamed), сверяет все наблюдаемые input bytes/meta. Никакого RemoveAllNavMeshData/SaveScene/CreateAsset/Begin/Mk/Ready/bake.

Единственная запись результата через FileMode.CreateNew:

`/Users/vokinsilok/DevGame/work/s4-integration/special-nav-fix45/diagnostic-45.json`

Если такой файл уже существует, метод останавливается до работы; существующие receipts/FAIL не затираются. После первого запуска этот файл станет Root evidence, он не входит в sourceSet. Для нового запуска после изменения входов нужны отдельный согласованный diagnostic output и новые explicit input pins; не удалять первый результат ради rerun.

## Что будет в отчёте

Для обоих services:

- Полный binding и authoring receipt; exact source bundle/catalog hashes, реальные 9 registered Data paths/SHA/agentType/sourceBounds/identity transforms; serialized Navigation reference/position/rotation из actual collision tile.
- Все фактические собственные BoxCollider по StructureId: GlobalObjectId, точная hierarchy/collider index, pose/scale/center/size, upper-face corners/up/forward, совпадения с catalog по Box pose/size/center/scale. Без nearest-part сопоставления.
- Исходный shore, intended ramp join из actual deck geometry, настоящие top-face endpoints рампы, угловая разница с from→to, наклон и midpoint offset.
- Точные forward queries ReadSpecialStations (shore SamplePosition1м, station0.5м, AllAreas), sampled positions/distance, CalculatePath bool/status/corners; обратный путь и сравнение с explicit agent0 filter. Status Partial не заменяется успехом.
- Для shore/ramp endpoints/join/deck/station и коридора с шагом≈0.25м: SamplePosition при0.05/0.25/0.5/1/2м, closest edges и физические down-ray hits по всем соседним solids. Между соседними пробами — статус/углы пути/NavMesh ray barrier. Три сегмента, максимум128 шагов на сегмент.
- Локальные NavMesh triangles около коридора (до2048, явный total/truncated), чтобы увидеть разрыв/две вертикальные поверхности, не выгружая всю9tile triangulation в отчёт.
- Перечень before/after SHA всех наблюдаемых защищённых файлов.

`DIAGNOSTIC_COMPLETE` означает только завершённую запись измерений. Проверять также `services[].measurementError`: ошибка конкретного service не препятствует записи второго. Не интерпретировать завершение метода как PathComplete, Scene44 PASS или игровую доступность.

## Адресная гипотеза и guarded repair plan

`AddRamp` использует LookRotation(d) для длинной оси Box Z — направление согласовано с from→to. Из текущих serialized catalog poses не следует переворот рампы. Вычитание world-up0.08 вместо rotated-up0.08 немного смещает верхнюю среднюю линию: для heli порядок0.4мм поY/8мм поXZ, для boat меньше. Это гипотеза о небольшом offset, не доказательство причины разрыва и не повод менять sign rotation.

Ближайшие фактические альтернативы: Recast spans/erosion у узкого примыкания, выбор SamplePosition соседней высоты/острова, либо несоответствие actual geometry и source bundle/Data. Baker40 использует agentRadius0.5, height2, climb0.75, slope45, voxel0.25, minRegionArea1; исходный physical-clearance before/after не доказывал nav connectivity. Exact corridor probes покажут первый разрыв, closest-edge/corners — его сторону; physical hits и local triangles отделят геометрический стык от ошибочной nav-пробы.

После отчёта Root выбирает минимальную правку. Если geometry/catalog mismatch или реальный стык: закрепить новые before SHA только фактически затронутых own collision/visual scenes, соответствующего special bundle/catalog и local NavData; исправлять конкретное примыкание измеренными endpoints/overlap/clearance, без CreateSpecialServicesNew поверх existing output. Определить затронутые bake bounds по реальному геометрическому изменению и source dependency, пересобрать только их, обновить их pins/repair provenance в новом manifest. Остальные1024 Nav assets/данные/receipts сохраняются; старые evidence manifests не переписываются.

Если геометрия и Nav connectivity правильные, а запрос выбрал другой слой, нужна адресная доказанная корректировка probe/selection с тем же требованием PathComplete. Не увеличивать радиус до случайного острова, не вводить forcedReady/skip и не выдавать частичный маршрут за доступ. Решение не включено заранее, diagnostic сначала.

После локального repair: повтор exact boat+heli route proof по новому pinned manifest, затем свежий owned Scene pass с сохранением world-001/002/003 partial FAIL, сборка и meaningful T4. Реальный пеший подход/ремонт/выдача boat/heli, stream reload и сохранность durable операций проверяются в игре Root; этот пакет такого результата не заявляет.
