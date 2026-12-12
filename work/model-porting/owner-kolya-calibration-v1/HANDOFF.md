# CHAR-RIG-CALIBRATION-001 — checkpoint, критерий не пройден

23.10.2026, Москва. Unity visual content, backend/server_id N/A. Implement, без делегирования. **Не исправленный/game-ready rig. RIG-OWNER-001 остаётся открытым; новый пакет нельзя использовать для производства клипов.** Независимое review-pending, QA/следующее назначение — root. Статичное approval OwnerKolya и source/rig-v1 не изменены.

## Проверенная версия и главный результат

Product13 `product-manifest.json` SHA256 **25067b5696c7ed3aa278538ab06aa1497c82444059e9f51944cf5d4cd5206e28**. Новый Content/ModelPorting/OwnerKolyaCalibrationV1, отдельные OwnerKolyaCalibration.unity и Editor/ModelPorting/OwnerKolyaCalibration.cs. FBX побайтово равен rig-v1. ReferencePose.json и importer.meta сохраняют отдельную reference-конфигурацию, STATUS.md предупреждает о провале. Префаб/сцена сохраняют исходную A-позу, Animator выключен, клипов0.

| Проверка | rig-v1 до | CalibrationV1 после |
|---|---:|---:|
| Native reference GetPoseError |680.001831|0|
| Native IsPoseValid |false|true|
| A-pose Get→Set CPU BakeMesh max, мм |50.11138|51.64766|
| Та же проверка RMS, мм |9.31390|9.55700|

**Native reference directions исправлены, нейтральная деформация — нет, кисти визуально ухудшились.** Численный и визуальный критерий карточки не пройден. Нельзя принимать GetPoseError0 или Avatar.isHuman как доказательство качественного retarget.

## Диагностика и две ограниченные коррекции

1. Воспроизведён rig-v1 baseline50.111мм. После исправления mapping фаланг осталась reference-поза от прежнего auto mapping. На transient instance загружена importer reference pose, проверены штатные AvatarSetupTool.GetPoseError/IsPoseValid. MakePoseValid меняет восемь distal03 на84–95°, ошибка680→0. Поза записана только в HumanDescription.skeleton новой копии. Мapped bones/limits не выключались, twist/default ranges не сужались.
2. Уточнено `drift-location.json`: вершина20632 с максимумом находится `(-.182814,.517066,-.142836)`м — область левого колена, **не кисть**. Humanoid roundtrip меняет upperLeg≈16°,foot≈22°; также unmapped meta-предки пальцев вращаются≈7–29°,thumb distal≈58/105°. Поэтому первое объяснение одной лишь T-позой было неполным. Обнаружены реально меняющиеся auxiliary/intermediate chains; полная причинная модель reconstruction ещё не доказана.
3. Адресный trial twist1 вместо.5 на новой копии: max74.03164мм,RMS11.00242мм, ухудшение. **Отклонён и возвращён.** Финальные upper/lowerArm/Leg twist=.5, стандартные95muscles активны. Слепой подбор параметров прекращён после двух коррекций, как требует карточка.

Техническая ошибка собственного helper: GetSkeletonBones временного instance первоначально сохранял `(Clone)` в root/parent names. Ручная замена одного root имени вызвала Avatar creation failed из-за оставшегося parentName. Исправлено построением reference skeleton с каноническим именем временного instance **до** GetSkeletonBones. Финальный Avatar valid/human, parent links согласованы; ошибка и неудачная meta сохранены в work. Она не объявляется причиной исходного RIG-OWNER-001. Ephemeral AvatarBuilder trial тоже был остановлен на явном parent-name mismatch; это не проверенный вариант twist0. Не трактовать его как успешный тест.

Штатный Editor API проверен reflection в закреплённой6000.3.27f1 (`reflect-ready.json`); используется только Editor helper, runtime от него не зависит. Поведение выравнивания сверялось с [официальным UnityCsReference AvatarSetupTool](https://raw.githubusercontent.com/Unity-Technologies/UnityCsReference/master/Editor/Mono/Inspector/Avatar/AvatarSetupTool.cs). Внешний master не выдаётся за исходник именно6000.3: доступные реальные signatures проверены локально. Параметры twist сверялись с [Unity upperLegTwist](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/HumanDescription-upperLegTwist.html); крайнее значение использовано как адресный trial, не как доказанная настройка этого rig.

## Реальные кадры и минимальный retarget smoke

`SmokeCapture.cs` / `smoke-capture-result.json`, `retarget-smoke.json`:

- sourceAvatar rig-v1 → targetAvatar CalibrationV1, одна исходная модель с двумя разными Avatar-конфигурациями;
- три маленьких HumanPose fixtures: кисть, локти, сгиб ног. Source Set→Get, затем target Set→Get;95muscles, finite=true, maxmuscle readback error≤1.8214e−6;
- это **проверка передачи HumanPose/API**, не внешняя анимация, другое тело, AnimatorController или clip-retarget acceptance. Новых AnimationClip нет;
- fixture сгиба ног выглядит как неестественное коленопреклонение, а не готовый присед. В кистевом/локтевом fixture ноги тоже не сохраняют естественный контакт с полом. IK/contact/переходы не реализованы. Успешный readback не устраняет эти дефекты.

`frames/`10PNG: bind, before-roundtrip, after-roundtrip, три retarget fixtures; полнофигурные и четыре hand-detail кадра. `contact-full.png`/`contact-hand.png` — компоновки без ретуши. Автор просмотрел обе компоновки: большой палец меняется и до/после, после reference correction появились нежелательные distal-положения. Это видимый fail, не принятое движение. Крупные разрывы одежды в данных ракурсах не наблюдались, но это не clipping pass всего диапазона.

**Actual SkinnedMeshRenderer Camera.Render**, без подмены CPU MeshRenderer snapshot. Между изменением позы и захватом выполнен Editor update/QueuePlayerLoopUpdate/Repaint,200мс asynchronous ожидания; реальные формы на кадрах изменяются. Единственная sourceCamera из copied scene, syncshaders/Forward/MSAA4/sRGBresolve/RGB24. Transient actor/pose/видимость/updateWhenOffscreen/camera/render state/shader flags восстановлены finally. `Auto/globalFourBones`, утверждения GPU8/runtime нет. CPU BakeMesh применён для численных метрик и диагностического grounding minY одного fixture; это отдельно от фактического skinned capture.

## Целостность и применимость

`validation.json`: FBX mesh vertices,triangles,normals,bindposes,bone indices/weights равны rig-v1; skeleton hierarchy равна, maxlocalposition/rotation/scale delta0.130skin bones,64456vertices,92302triangles,max8data influences. Bind-height1.84881783м,sole≈−3.56e−8м.52mapping entries,24finger entries01/02/03 сохранены. Все материалы/lighting ссылки прежние. `Avatar valid/human=true`, sceneDirty=false,Play=false,clips0.

`integrity.json`: **45021protected files,0changes**, включая source44/Unity144/rig-v1/предыдущиеUnityassets/ProjectSettings/Packages/builds. `scope-check.json`:13новых product файлов,unexpected[]. Источник — готовая заказная модель владельца, не агентный скан/скульпт; исходная атрибуция/права/одобрения сохранены. Mesh/weight/skeleton/source правки не выполнялись, их необходимость не установлена.

Полный backend, gameplay/client/dedicated builds к этой чистой Editor Avatar-диагностике неприменимы и не запускались. Runtime/Play/Animator clips, GPU8, Windows/MacIntel, performance, sockets/grips, другие тела, сетевой аватар не проверены. Нет принятия новой анимации владельцем.

## Запрос куратору и следующий ограниченный шаг

**Не направлять этот пакет в массовое производство анимаций.** Нужен отдельный профильный rig-разбор возможности Humanoid для этой иерархии: reference axes конечных03/03_end, unmapped metacarpal intermediates и распределение twist/auxiliary transforms ног. Требуемый результат следующей задачи — сохраняемая neutral reconstruction с измеренным drift и естественными кистями/опорой, а не ещё один isValid.

Решение о source-compatible rig/корректирующих drivers или Generic authoring/retarget должен назначить root с владельцем соответствующей области. Это альтернативы для оценки, не доказательство обязательной переработки mesh/weights. До такого назначения исходный frozen skeleton/weights не трогать. Все нужные инструменты доступны; это не «Unity отсутствует», а незакрытый rig/retarget результат после двух разрешённых попыток. Независимый reviewer может проверить диагноз/границы уже сейчас; QA не должен переименовать этот fail в animation-ready.

## Воспроизведение, время и release

Unity6000.3.27f1/AppleM5/Metal/Built-inLinear. Существующую сцену открывать напрямую; guarded Create не перезаписывает готовый пакет. Скрипты `measure.cs`,`measure-reference.cs`,`validate.cs`,`validate-reference.cs`,`locate-drift.cs`; CLI async capture: `unity command script run --file <absolute SmokeCapture.cs> --entry CalibrationSmoke.Main --project-path /Users/vokinsilok/DevGame/apps/unity/DevGame --timeout 60 --json`. Следующий QA копирует helpers и заменяет output в своей области; author evidence/manifests не перезаписывать. Общие карточки/BOARD/CURATOR не менялись, других чатов не будили.

Baseline05:25:13→freeze/release05:33:29МСК,≈8мин17с, внутри30мин. Поиск остановлен после двух коррекций одной незакрытой проблемы, а не растянут на остаток лимита. `close.json` штатный gracefulclose, `release.json`:PID18180 alive=false. **Editor/MCP/GUI освобождены.** Product frozen, следующий owner назначается root.
