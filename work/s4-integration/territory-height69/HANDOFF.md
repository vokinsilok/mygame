# Territory height69 — source release

Пакет готов к guarded интеграции Root после окончания source67/Linux51. Записана только `work/s4-integration/territory-height69/`. Active, Unity/Editor, игра, сервисы и БД не запускались и не изменялись. Новый measured content ещё не изготовлен; game/T4 PASS не присваивается.

## Что переносить

Только четыре create-only файла из `proposed/`, сохраняя пути:

- `Assets/DevGame/S4/SceneBinding/Editor/S4RepairTerritoryHeight69.cs` и `.meta`;
- `Assets/DevGame/S4/SceneBinding/Editor/S4TerritoryHeight69Pins.json` и `.meta`.

Все четыре target должны отсутствовать. Существующие scene/helper/Header/asmdef/ContractPins не меняются. Новые GUID: C# `887905d06ef1218f3fcc024efdf510b0`, JSON `64cba623f759fa9dc7dd38d7b622b97f`.

Отдельно, только по решению Root: `optional/S4WorldServicesContent.cs.patch`. Его before/after/meta SHA — `optional/PINS.json`, preimage — `preimages/S4WorldServicesContent.cs`. Полный `optional/S4WorldServicesContent.after.cs` предназначен для чтения/сверки patch, не для безусловного копирования. Guard добавляет PlaceId к private manifest DTO и отклоняет GroundAnchor/внутрирадиусные same-POI measured place-ground/search anchors вне MeasuredBounds. Ничего не раскрывает клиентам, не снимает Contains/вертикальную проверку. До repair он честно отвергает старый river-bridge content.

## Команды в порядке выполнения

1. В отдельном ограниченном Editor batch выполнить:

   `DevGame.S4.SceneAuthoring.S4RepairTerritoryHeight69.MeasureCreateNew`

   Прежний full `2a65155425e20c24ece9981a54c6e61243cdb3f8cae45b722c8a866f9f3bff9d`, runtime `55345bcd4c89642324ba07ee8bb334cd04d8122d2092f5cee7145f8acc200ddb`, own scene `8fbf7da176f7c67664c93de30b954169a855f27edb5e5e6de9ad67b9b998394f` обязательны. Helper проверяет 25 адресных pins, все 19 695 SourcePins и настоящий catalog↔live collider census выбранных тайлов. Dirty scenes/ранее открытые collision tiles/существующий output отклоняются.

2. Проверить новый `Assets/DevGame/S4/OriginalWorld/original-002/Repairs/territory-height-069/RECEIPT.json` и `MEASUREMENTS.json`. Там появятся фактические шесть min/max, 441 grid query и 441 terrain reinspection на территорию, все поддерживающие collider/hitY/slope/source pin, причины отсутствия walkable на конкретной точке, отдельные anchor/deck/footprint/capsule и product predicate proofs. Мост — обязательные точные public Ground/search anchors и physical deck probes по X−40/0/+40. Если измерение/инвариант падает, partial/FAIL сохраняются; команда не возобновляет и не перезаписывает их.

3. Только после успешного первого шага выполнить отдельным явным batch:

   `DevGame.S4.SceneAuthoring.S4RepairTerritoryHeight69.BindMeasuredManifest`

   Guard снова требует точный Scene006 SHA и прежний Bootstrap553, новый receipt/full/runtime/measurements hashes. Сохраняется before scene/meta в `SceneBefore/*.txt` (так в Assets не возникает дубликата scene GUID). Затем закрывается own target без сохранения; author S3 открывается только для чтения. Атомарно заменяются ровно `S4WorldBootstrap.OriginalManifest` и `ExpectedManifestSha256` в одном YAML component block. После реимпорта проверяются реальные serialized references, отсутствие dirty state, точный GUID/meta и все остальные bytes. Итог — `SCENE_BIND_RECEIPT.json`; при отказе — `SCENE_BIND_FAIL.json` с actual SHA и preimage, без скрытого rollback.

4. Root обновляет свои адресные readiness/build input references на новый runtime manifest и новый scene-bind receipt, сохраняя Scene006/repair046 receipts как историю; существующие Root helper/Header этот пакет не патчит. При принятии optional guard применить его exact patch до нового coherent source68 freeze. Nav/geometry rebake не требуется и не вызывается. Производная сцена не создаётся заново; authored S3 никогда не сохраняется.

## Границы изменения

Полный manifest меняет только Y center/extent шести Territories.MeasuredBounds. Compact меняет те же bounds и обязательную ссылку EvidenceManifest/hash на новый full. Остальные поля проверяются JToken.DeepEquals; XZ bounds, WorldId/revision, GroundAnchor/все202anchors, 51resource inputs, IDs, SourcePins, Surface/Data/Geometry/Nav/BuildScenes/catalog и прочее сохраняются. Старые full/runtime остаются exact. Новые SourcePins не подменяются и self pins не добавляются: новый measurement/full/compact связан явными SHA в собственном receipt.

Граница по Y — union старого volume и всех новых подтверждённых walkable/обязательных measured supports с minimumHeightOffset/maximumHeightOffset из exact layout715db5cd… (−10,+20 у всех6). Только outward float rounding, без произвольного физического запаса. Измеряются только9 relevant collision tiles по очереди, не1024. Нет NavMesh mutations/solver changes/reseed/телепортов/изменения тел/physics authorities.

В прежнем authoring на диск не экспортировались441 отдельных territory hit records: сохранились count441 и bounds. Пакет их сохраняет и честно помечает `oldIndividualRayEvidenceAvailable=false`; новые441 raw terrain rays называются reinspection, а не выдуманным старым evidence. Верхняя walkable поддержка выбирается только по27 explicit pinned terrain/road/deck/floor refs, не по любому upward normal; деревья/перила/трубы/крыши в таблицу не включены. Slope≤45, footprint8точек и capsule из actual S1Player(radius.35,height1.8,skin.03). Неwalkable точки остаются в отчёте, без выдуманных Y.

Contains/VisibleProgress вызываются из настоящих product methods после физического измерения. VisibleProgress использует явно синтетические минимальные projection DTO; это проверка предиката на измеренной точке, не admitted battle/DB/нативная игра. Внешние точки выше/ниже Y и за radius должны оставаться исключёнными.

## Выполнено здесь

`python3 work/s4-integration/territory-height69/verify.py`: 25input pins/27exact source refs/9tiles, layout/grid plan и единственный точный Bootstrap block сверены; старый E02 воспроизведён чтением фактической JSON-геометрии. `git apply --check .../optional/S4WorldServicesContent.cs.patch`: exit0. Roslyn C#9 syntax parse2files/0errors (qa/Syntax.csproj): только синтаксис, без Unity API binding/execution. Evidence — `evidence/STATIC-CHECKS.json`, `evidence/syntax.log`. Unity compile, actual ray/clearance/new bounds, scene bind и game пока **не проверены**.
