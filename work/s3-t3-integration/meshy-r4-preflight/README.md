R4 source preflight, без apply/Unity/native/SQL/services. Предложение Main не переписано. R3 не принимался. Это готовность ограниченной source delta, не art/native/performance PASS.

`delta-plan.json` связывает PROMOTION-r4 53b0475a…, R2 816aec75…, Root applied fcbf3ae8…, current171 sourcepins a50cb1cf…, clone SCENE_CONTRACT6f6ac2f3… и Root build-readback469185d2…/preview manifest52208f59…. Последний уже подтверждает312 файлов; повторно2GB build не хешировались.107 source targets проверены по actual clone SHA;171 текущий source pin совпал.

Минимальная файловая delta: **34 clean targets = 6 replace +28 add**;73 already exact пропустить. Declared manual-merge flags0, active drift0. В каждой строке targets — точный active preimage/null, R4 after SHA, path/source path/size и статус. Только эти34, не весь clone/promotion107.

6 replace: UNITY_IMPORT.json; Rifle generated icon; RifleGameplay.prefab; S3_Meshy.unity; Resources/DevGameItems/Rifle.png; Resources/DevGameItems/Medkit.png.28 add — medical_pouch-v1 FBX/material/textures/icons/prefabs и matching meta. Existing resource Medkit icon meta/GUID не заменяется. Ни одного C# изменения в delta: S2PresentationController R4 exact уже применённому R2.

Все входящие .meta проверены targeted GUID search в active Assets и embedded repo packages:17 новых GUID,0 collisions/duplicates,0 unresolved новых external GUID refs в проверенных источниках. Library/package cache не сканировались, поэтому это source-level check, не глобальный Unity import database proof. Existing GUID и S3_Meshy.unity.meta сохранены.

Сцена: direct74 physics blocks exact; supplied Editor contract340/anchors/playerPrefab/networkObjects/M700/author flags true. Независимо весь serialized document map совпадает с Root R2 после только: HeldPrefabOverrides Template12→HeldMedkitGameplay, двух локальных fileID существующего Meshy stash visual и перестановки YAML documents. Template12 — прежний Medkit из неизменного S1ItemTemplate, новый игровой ID не вводится. Это не замена network IDs/веса/сейва.

RifleGameplay.prefab перезаписан визуальным skeleton/transform layout, но component-type counts и единственный GunFeedback MonoBehaviour block exact, collider/Rigidbody0. HeldMedkitGameplay/Visual также physics0. В новом **World.prefab есть enabled nontrigger BoxCollider22×16×11см**; incoming scene/prefab/material GUID references на World0. Он не доказывает смену текущих340 и должен оставаться неиспользуемым без отдельного binding/review. Это конкретная review note, не скрытый пропуск physics. `warnings` в plan сохраняет этот риск и необходимость native просмотра Rifle/Medkit.

`protected_no_overlay_sha256` фиксирует18 файлов:3author scenes+meta, Root S3Builder/ApprovedBuilder/Nav+meta/ProbeV3, DefaultNetworkPrefabs, Settings/Packages, playerPrefab+meta и M700+meta. Они не входят в34. Не копировать clone Editor/Settings/Packages/DefaultNetworkPrefabs, не откатывать Root rescue helper/routing. Не импортировать новые gameplay IDs/массу/права/форматы.

Root после того же review и освобождения rescue/build окна: повторно сверить34 preimages/null absence,107 clone hashes и protected guards; копировать только34 (assets+meta, сцену последней). Не создавать новые active source pins через auto-rebase и не overwite чужой WIP. При drift — manual/blocked, не blind overlay.

Далее Root canonical Mac27 build/marker/fullinventory и свежий Editor340 contract, затем actual Medkit/Rifle view после спасения49. R4 preview `325397ac…` остаётся preview ID/no s3-build marker, не canonical launcher package; новый candidate/executable/QA5 SHA здесь не выдуманы. Full/native/perf/art acceptance pending.
