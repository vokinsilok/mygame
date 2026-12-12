# Vehicle visible parts40 — source proposal перед freeze66

Пакет только в `work/s4-integration/vehicle-visible-parts40/`. Active, prefab/FBX/метаданные, Unity/Editor, сборки, тесты, БД и сервисы не изменялись/не запускались. Это обязательная реализация детали S4 в исходниках, не T4/review/game/art PASS.

## Состав и применение

`MANIFEST.json`/`PINS.json`, exact `preimages/` и narrow `patches/` фиксируют13targets. Изменены Runtime `S4VehicleReplica.cs`, `S4VehicleReplicaData.cs`, `S4VehicleMechanicalPresentation.cs` и Server `S4VehicleAuthorityServer.cs`, их .meta сохранены. Новый Runtime `S4VehicleVisiblePartsCatalog.cs` содержит embedded readonly data table; новый собственный `Assets/DevGame/S4/Resources/S4VehiclePartsRemains.shader` и его folder/meta явно включены в manifest. Никаких новых компонентов на prefab и нового prefab-generation/pass нет.

`APPLY.py` без `--apply` только проверяет; Root применяет13файлов при EditorOFF, затем адресно обновляет Readiness/SceneContractPins и компилирует согласованную тройку66/205. Старый S3/204 и frozen65 не меняются.

## Привязки достаточно без prefab mutation

Existing ballistic COMPLETE и actual9v5prefabs уже содержат exact part→query→LOD0 renderer refs. Frozen asset.json задаёт точные три LOD. Генератор `build_catalog.py` прочитал **только эти9prefab +9asset.json +COMPLETE**, сопоставил2157actual renderer paths и все source LOD sets; `MAPPING-EVIDENCE.json` содержит SHA каждого входа, размеры матриц и внутренние slots без наружной геометрии. Prefab SHA/GUID/meta/NetworkHash остаются прежними;25FBX/maps/clips не изменяются.

Table хранит явные Model/Slot/Path/Lod rows. В runtime нет nearest-part, name-prefix/suffix guessing или fallback на другой компонент. При bind проверяются exact paths, отсутствие лишних renderers, все3LOD membership, exact slot set и совпадение owner slot каждого реального query renderer. Стёкла/обшивка/салон/декор относятся к body; authored battery terminals/engine cooling/exhaust attachments зафиксированы в data rows, а не классифицируются на клиенте.

В исходных моделях fuel/fluid и часть закрытых engines не имеют внешнего renderer: эти slots явно присутствуют в projection/table с пустой visual selection. Их удаление не заставляет исчезнуть независимую крышку кузова. Видимые двигатели motorcycle/quad/boat/helicopter, колёса, роторы и винт имеют реальные Renderer refs всех трёх LOD.

## Public state только после durable

`S4VehiclePublicParts` — одна server-write Everyone-read NetworkVariable: ModelId, sorted exact-slot layout hash/count, sequence, Installed/Functional/Damaged/Destroyed masks≤32slots. Ни partsUID/owner/cargo/прав/цены/объёмов жидкости/charge туда не попадают. Functional означает **исправный физический узел Health>0**, не наличие топлива; фактический EngineOn остаётся существующей committed Motion projection.

`RefreshS4VehicleIndex` строит cache из **того же immutable `s3Realm.Vehicles` snapshot**, который уже используется motor authority, не pending work clone. Installed parts группируются один раз при смене подтверждённого snapshot/settings. Sequence меняется только при изменении публичных bits/layout; простой pose checkpoint не рассылает те же masks снова. Cache обновляет уже spawned replicas после committed swap, даже если solver временно frozen; обычный PublishPhysics также привязывает initial/latest cache. Нет JSON/БД/await в physics callback.

Replica проверяет expected current vehicle scope, valid masks и немутирующую sequence. NV latest value обеспечивает late observer/rejoin; ServerBind сбрасывает старое pooled value в неизвестное до новой committed projection. Отправка/public state не является ACK операции или доказательством её сохранения со стороны клиента; atomic/ballistic rules не меняются.

## Renderer-only отклик

Absent installed bit скрывает только `Renderer.forceRenderingOff` сразу у всех соответствующих LOD. Renderer.enabled оставлен владельцу LODGroup. Ни GameObject.SetActive, Collider/solver/query enabled, Layer, Rigidbody, rig/mechanical transforms не меняются этим feature.

Installed damaged part получает собственный per-instance PBR damage material с исходными normal/albedo/metallic-smoothness/AO maps. Destroyed остаётся отличимыми обугленными rough останками с render/shadow-only object-space chunk clipping (body оставляет больше остова, остальные узлы сильнее разрушены), а не новой целой деталью. Wreck дополнительно затемняет присутствующий body; другие пригодные узлы остаются видимыми. MaterialPropertyBlock меняет только damage parameters. Удалённый part полностью не рисуется; solver/query не выключаются визуальной логикой.

Repair/reinstallation по новой committed projection возвращают **исходные shared material refs/MPB**, без создания нового part/UID. При despawn/disable возвращаются исходные visual states; собственные material instances удаляются при уничтожении presentation. Original assets/materials не редактируются.

## Fail closed и обязательный Root census

До build Root вызывает для каждого actual vehicle prefab:

```text
DevGame.S1.S4VehicleVisiblePartsCatalog.ValidatePrefab(prefab)
DevGame.S1.S4VehicleVisiblePartsCatalog.RequireDamageShader()
```

Первый проверяет2157path/3LOD/query-slot матрицу и бросает явный error при unknown/неполноте. Второй требует явный shader resource. Публичные path/resource constants находятся в catalog; это видимая dependency из manifest, не неучтённый TextAsset/Resources fallback. Root должен включить shader/meta/C# в sourcefreeze/census и проверить shader import/компиляцию.

Runtime exposes `VisiblePartsReady`, `VisiblePartsProjected`, `VisiblePartsFailure`; неизвестная матрица/layout/shader даёт Debug.LogError и видимую красную ошибку в клиенте, без заявления Ready. Parts.Sequence0 — отдельно pending committed projection: renderer кратко скрыт до достоверного latest value, это не неизвестная модель. `UNITY_SERVER` не требует stripped renderer/shader bindings; server остаётся writer masks, а полная исходная матрица проверяется **Editor census до stripping/build**.

## Непроверенное

Root нужен compile/census и адресный T4: снять/разрушить/отремонтировать колесо, engine/rotor/propeller; отличить removed от destroyed/body wreck; проверить все3LOD, позднего наблюдателя/rejoin/перезапуск и сохранение GUID/NetworkHash/баллистики/solver. Художественная читаемость charred/dither останков требует реального кадра. Writer этого не запускал и не объявляет PASS.
