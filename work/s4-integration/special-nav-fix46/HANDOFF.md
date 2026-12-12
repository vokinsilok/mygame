# S4 special-nav repair46 — RELEASE source only

Пакет готов к guarded integration Root; writer освобождён после freeze. Исполнитель не писал active и не запускал Unity/Editor, компиляцию, тесты, службы или БД. Написан одноразовый owned producer для измеренного repair, но новое производство/Nav/PathComplete ещё не исполнялось.

## Доказанная причина

Фактический diagnostic50 (`special-nav-fix45/diagnostic-45.json`, SHA `7da4f097d2e6c16151541a49070fa60de4e9054935c678f5aabee0aac613dc57`) показывает физический барьер **внутри** boat deck:

- Exact collider `surface-21-26/canal/lock-wall-east/canal/lock-wall-east/mass-36/collider-0`; Box center=(3608,72.423691,6812), size=(2,4,65), rotation identity.
- Wall X=[3607,3609], Z=[6779.5,6844.5], Y=[70.423691,74.423691]. Настил topY=73.066185 проходит через стену; над настилом остаётся1.3575м стены.
- `sampledCorridor[2].samples[16..26]` физически попадает в mass-36 над DockDeck. NavMesh отсутствует около local deck Z≈3.4..6.6; nav edges X≈3609.75 и3606.5 соответствуют стене плюс agentRadius0.5/voxel0.25. Nav перед барьером и со стороны station — два верхних острова; forward partial уходит на нижнюю землю Y70.33.
- Cabinet/upright/hoist стоят около localZ10.325; они не объясняют этот средний разрыв. Ramp endpoints sampled, angle0°, shore→ramp→deck-center сегменты полны. Heli forward/reverse Complete.

Root разрешил настоящий проход в собственной generated wall. Переворота рампы, расширения радиуса NavMesh.SamplePosition, изменения PathComplete или fake links нет.

## Targets / guarded apply

`PINS.json` содержит exact before/after/patch SHA и meta guards. Применять только:

1. NEW `S4/SceneBinding/Editor/S4RepairBoatNavigation46.cs` + NEW `.meta` (оба отсутствуют до apply).
2. Narrow patch существующего `S4SceneBindingsCreateNew.cs`: runtime/catalog пути repair046 и NavigationLease по serialized Navigation.
3. Narrow patch `S4SceneAuthoringShared.cs`: следующий owned scene output `world-004`.

Существующие `.meta` этих двух targets сохраняются byte-exact. Остальная Main логика, ReadSpecialStations, Actor/Rig/Population/helpers/ContractPins не перезаписываются; preimages не применять поверх чужого кода.

## Запуск и порядок Root

После guarded apply и необходимой компиляции:

`DevGame.S4.SceneAuthoring.S4SceneBindingsCreateNew.RepairBoatNavigation46`

Menu: `DevGame/S4/Scene/Repair46 measured dock wall opening and local navigation`.

Вход full40 остаётся immutable `Assets/DevGame/S4/OriginalWorld/original-002/manifest-navigable.json`, SHA `7627228898124c0d6978d1b68f3d9d15db0ed2aeff347e284392a2910c681626`. Проверяются diagnostic50 SHA и все90 observed file/meta SHA, ContractPins, S3 source и targetstub; output directory должен отсутствовать. Runtime/full manifests40 не перезаписываются.

Output namespace:

`Assets/DevGame/S4/OriginalWorld/original-002/Repairs/special-nav-046/`

Producer пишет только own collision/visual `surface-21-26` и новые repair assets/evidence, перечисленные ниже. Все боевые/денежные/ресурсные durable пути вне scope.

### До первой записи geometry/assets

- Сверяется exact wall Box pose/size/center/scale/no Rigidbody и component census, old NavData/meta, два visual LOD и их original mesh bounds/pose/LODGroup. Запрещена правка wall, если manifest anchors ссылаются на её ColliderId.
- Полный footprint deck на верхней грани переводится в координаты стены и clip по её X slab. Min/max Z расширяются на0.5м actor radius +0.25м voxel и округляются наружу к0.25м. Ожидаемый диапазон текущих измерений около Z6790.75..6798.75; фактический результат вычислит Unity, жёсткие XYZ прохода не подставляются.
- Wall раскладывается в памяти на два полных боковых сегмента и middle sill до **нижней** грани настила. Нижняя поддержка сохраняется. Original collider/fileID становится sill, новые siblings наследуют layer/static flags/physics material/contactOffset/ballistic Kind/Thickness. Других colliders/структур не удаляют. Changed geometry с32м halo обязана целиком лежать внутри owner640м bounds: иначе явный FAIL, нужен новый ограниченный план соседних bake.
- По actual boat definition проверяется issue hull clearance до/после. Shore/station/issue poses, UID и deck/ramp не меняются.
- Весь measured shore→ramp join→deck center→station corridor проверяется actual ground hits + capsule radius0.5/height2м с шагом≤0.25м. Используются существующие meaningful CapsuleClear/BoxClear helpers с их физическими допусками; floor deviation≤0.2м и соседний Y step≤0.75м.
- Ровно owner NavMesh строится **в памяти** по изменённому bundle + исходным8 neighbor bundles, теми же bake settings: radius0.5/height2/climb0.75/slope45/voxel0.25/tile128/workers2/minRegionArea1/noHeightMesh. Каталог ↔ physics получает одинаковые3 Box вместо прежнего1.
- Новый in-memory owner dataset регистрируется вместе с исходными8 соседями; отдельно прежний heli3×3. Для обоих services требуются forward/reverse PathComplete и agent0-query comparison, на прежних shore1м/station0.5м samples. Только свои handles удаляются finally, refs удерживаются. Если Partial, exception содержит реальные sampled points/corners; scenes/assets не сохраняются, output directory ещё отсутствует.

### Только после этих proof

- Перед geometry saves сохраняются точные collision/visual scene+meta preimages вне Assets: `work/s4-integration/special-nav-fix46/production-preimages/` (CreateNew/non-overwrite). Дублирующиеся GUID не импортируются; old NavAsset не копируется и остаётся по старому пути.
- Новые3 Box meshes; существующие два wall LOD заменяются на sill + два края с прежними materials/LOD thresholds. Shared old meshes не изменяются.
- NEW `NavigationData/surface-21-26.asset` + meta. Collision tile marker получает этот persistent reference, прежние identity position/rotation сохраняются. Resource markers/serialized own obstacle refs данной tile сверяются before/after.
- Сохраняются только existing own collision/visual scenes. Новый source bundle, catalog с изменением1из1024rows. Все остальные bundle refs/SHA и1023 NavData остаются прежними.
- SourcePins clone исходного full: меняются два scene SHA; old owner NavData/meta выводятся из active pin set, NEW становятся единственной заменой. Старые NavAsset/meta/receipts остаются на диске и записаны в retiredNavigation proof. Требуется ровно1024 `generated-navigation-data` и1024 collision roles. Чужие runtime C# pins не обновляются автоматически.
- NEW `MEASUREMENTS.json` с opening polygon/радиусом/voxel запасом/границами/sill/pieces, physical corridor, boat hull before/after, bake source count/bounds/settings и обоими nav path proofs; он pinned новым full. NEW `manifest-navigable.json` сохраняет все anchors/WorldId/51resources/service poses. NEW `RECEIPT.json` указывает after full SHA и pending compact path. При ошибке после начала writes сохраняется `FAILED.json`, partials не удаляются, повтор запрещён.

Root проверяет actual receipt/own writes/1024 active roles/retired bytes, затем строит компактный runtime по **новому** full через свой обновлённый compact builder:

`Assets/DevGame/S4/OriginalWorld/original-002/Repairs/special-nav-046/manifest-runtime.json`

Producer специально не дублирует compact builder; до этого шага runtime файла нет, запускать SceneCreateNew рано. Main const уже указывает ровно этот путь; Evidence catalog guard ровно `Repairs/special-nav-046/navigation-source-catalog.json`. Далее owned scene `world-004`, сборка/T4. Старые world-001/002/003 FAIL не трогать. `SurveySpecialNavigation45` остаётся историческим pinned diagnostic50; новый producer пишет собственные proof по repair, старый diagnostic rerun не является новым подтверждением.

## Serialized NavigationLease

Убрана догадка `Root/NavigationData/<tile>.asset`. Для каждой из9 tiles lease проверяет pinned collision scene, временно открывает её, требует единственный correct collision marker, читает `Navigation` reference, проверяет active data/meta role/pins/GUID и identity world-space transform. Data refs/handles удерживаются до Dispose, временно открытая сцена закрывается сразу; уже загруженная чистая сцена читается без закрытия чужого lease. Active scene восстанавливается. Поэтому последующий CollisionLease не получает оставленных loaded tiles. RuntimeStreamer и DTO не меняются.

## Проверено / непроверено

Проверены адресные исходники/диагностические числа и exact active before/meta guards. Подготовленные исходники C# здесь не компилировались и repair не запускался. После root-fix50 не используется отсутствующий API `NavMeshData.agentTypeID`.

Риски actual production: численная rasterization нового opening, возможное обнаружение другого реального physical препятствия на строгом corridor, импорт новых meshes/meta, последующая SceneGate по serialized references. Guards оставлены строгими; новая ошибка требует адресного retest. Два полного маршрута в Editor ещё не заменяют T4 пеший подход, визуальный стык стены/настила, stream unload/reload, выдачу/ремонт лодки и сохранность данных в игре. Массовые прогоны здесь не выполняются.
