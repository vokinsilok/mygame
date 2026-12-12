# Editor physics capability77 — минимальный patch r3

**RELEASED / source-only / не применено и не запущено исполнителем.** Writer освобождён. Запись только в эту новую папку; active, scenes/.meta, старые FAIL/preimages/proof, БД, Editor и сервисы не трогались. Компиляции/тестов/окон/агентов не запускалось.

Причина r2 подтверждена адресными строками Editor.log461–468: SceneManager.CreateScene(LocalPhysicsMode.Physics3D) вызывается из Edit mode и даёт InvalidOperationException. Main остаётся0cc571… и S3 authorf2e2ae…. Ранние startup/cleanup исправления Root уже есть в preimage598e05cdd9ccef3058275ac1482b6a1b828a729a0971601ff2d0178aff8b7353; этот пакет их сохраняет.

Официальный [SceneManager API6000.3](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/scenemanagement/scenemanager) ограничивает использование в Edit mode. Поддержанный Editor API — [NewPreviewScene](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityeditor/scenemanagement/editorscenemanager/newpreviewscene), с обязательным [ClosePreviewScene, возвращающим bool](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityeditor/scenemanagement/editorscenemanager/closepreviewscene). Документация гарантирует preview/render scope, но сама по себе не доказывает отдельную PhysicsScene. В официальной [UnityCsReference ветке6000.3](https://raw.githubusercontent.com/Unity-Technologies/UnityCsReference/6000.3/Editor/Mono/EditorSceneManager.bindings.cs) public NewPreviewScene вызывает native preview API; публичного аргумента LocalPhysicsMode здесь нет. Поэтому новый полный Apply не предлагался до отдельной capability проверки.

## Разрешающий реальный факт Root

Root исполнил минимальный S4EditorPhysicsCapability77.Probe, tool46946/exit0/10.064с. `work/s4-integration/editor-physics-probe77/PROOF.json`, SHAe08372763e492c855895bbf821262706f8de1009ed1ae3c86b9abc9f69c9a3ad, прочитан:

- sceneValid=true, preview=true, physicsValid=true;
- separatePhysics=true;
- previewRayHit=true и defaultRayHit=false для одного настоящего BoxCollider;
- isolatedQueriesConfirmed=true, previewClosed=true.

Probe создал collider→переместил root в preview→добавил BoxCollider→SyncTransforms→выполнил queries. Это тот же порядок, который уже используют helper Clone/Reserve. У него нет authored open/save и входа в gameplay/network/DB. В проекте также уже есть Editor preview инструменты S4ImportedAxesSurvey/S4SkinBasisSurvey, но они не объявляются доказательством физики. Доказательством изоляции служит именно actual positive/negative ray probe. [GetPhysicsScene](https://docs.unity.com/en-us/engine/6000.3/script-reference/unityengine/physicssceneextensions/getphysicsscene) используется для получения соответствующего query world.

## Изменение ровно одного файла

`source.patch` содержит4малых hunks; те же hunks отдельно в patches/. Полные exact preimage/proposed — только для review. Preimage598e05… → proposed24dca79763c4417378cdbbffa36c8fcafe87e76b7341f1ace8a6ac1641de744c.

1. Create заменён на EditorSceneManager.NewPreviewScene. Добавлен valid/IsPreviewScene guard. **Прежний Physics.IsValid/nondefault guard сохранён без изменений**; default fallback нет.
2. Dispose использует ClosePreviewScene с проверкой bool через Need. Проверка valid/loaded и все уже принятые exception/cleanup aggregates598e сохранены. Каждый saved source scene по-прежнему проходит свой Close/hash; ошибка одного cleanup не пропускает остальные.
3. Create-only repair path меняется только world-polish-077-r2 → **world-polish-077-r3**.
4. Create-only preimage path меняется только execution-r2 → **world-polish77-execution-r3**.

9pinnedcollisiontiles, реальные collider clones,8found boxes, все support rays/box/capsule checks, измерение labels, atomic scene patch, serialized whitelist, receipt/readiness chain, source GUID/meta guards и saved scratch/source-open порядок **байтово сохранены**. SceneManager.MoveGameObjectToScene остаётся: именно перенос root с настоящим collider в preview подтверждён Root probe. Старые77/r2 FAILED и preimages не переиспользуются/не переписываются.

## Следующий шаг и предел доказательства

Root сверяет preimage SHA598e05…, применяет4hunks, компилирует и выполняет один адресный r3 Apply с новыми отсутствующими output/preimage путями. До этого данный proposed код не запускался. Actual probe снимает конкретное API ограничение CreateScene, но **не подтверждает** клонирование Mesh/Terrain collider, найденный Truck pose, Native TextMesh bounds, весь repair или игру. Эти проверки остаются в реальном r3; неизвестный новый отказ нужно сохранить и адресно исследовать, а не обходить default physics/Ready или повторять полный Apply вслепую.

Bounded Play mode pipeline сейчас не добавлен: отдельная Editor PhysicsScene уже реально подтверждена, а новый play-state controller не нужен для минимального исправления. Если этот путь впоследствии окажется непригоден для конкретного collider, следующий отдельный вариант должен использовать сохранённый пустой owned старт, SessionState/deadlines/явные EnterPlaymode/ExitPlaymode и settings/input restoration по S4StartupNavigationProbe72, без S1Game/network/DB и authored Save. Его реализация/проверка этим пакетом не приписывается.
