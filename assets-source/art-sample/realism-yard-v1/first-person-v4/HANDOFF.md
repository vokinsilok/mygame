# Передача realism-fp-v4

30.10.2026. Реальные руки/рукава/перчатки и CC0 M700 подготовлены к импорту отдельного первого комплекта ART-001. Основание — одобренное направление VIS-2026-10-30-v1; это **source/FBX, проверенные обратным Blender-импортом**, а не проверенная Unity-реализация или приёмка игровых анимаций.

Основные входы: `source/realism-fp-v4.blend`, `export/realism-fp-v4.fbx`, `MATERIALS.json`, `CAMERA_AND_SOCKETS.json`, `POSES.json`. SHA/зависимости — `FREEZE.json`, фактические метрики — `source/production-report.json` и `source/material-verification.json`. Frozen v3, vendor и Unity-пакеты не менялись.

## Базовый комплект

Четыре render mesh: 10041 vertices/14438 triangles рук и 10774 vertices/12594 triangles M700. Сохранены исходные UV0, UV1 оружия, используемые material names, 48 костей рук, 18 костей оружия, все ненулевые skin weights (до8 у рук). Пустые неиспользуемые слоты материалов рук удаляются стандартным FBX-exporter; назначения всех используемых материалов сохранены. Длина оружия1.057369м, игровой масштаб не менялся.

Из WIP v4 сохранены исправленные длины предплечий: правая0.305681м, левая0.318787м. Размеры кистей и фаланги не масштабировались; UV и веса исходного анатомического хвата сохранены. Опорная кисть передвинута на10.5см ближе к коробке, неглубокие контакты с цевьём исправлены ранее по actual mesh. Это один bind хват, без authored clips взаимодействия с затвором/патронами.

В Unity одна импортная обёртка при камере: position0/rotation identity/scale1. Внутри **WeaponRoot уже(.16,-.17,.42)**; второй offset на обёртке не добавлять. Метры, Unity +Z forward/+Y up, verticalFOV70, near0.025. Blender +Y forward/+Z up, стандартный FBX `-Z forward/Y up`, units scale. Исходный M700 rig развёрнут180°Z; его локальные кости не считать автоматически совпадающими с осями Unity.

Существующие Muzzle/Eject/ADS/RightHandGrip/LeftHandGrip/RearIron/FrontIron/BoltPivot, закрытый rest pose и настоящая weighted bone `M700_WeaponRig/WPN_308SNIPER/ANCHOR/BOLT` сохранены. `BoltPivot` — lookup, движение одного empty не двигает затвор. Bone-проба +65°localY/+.092мlocalY действительно сдвигает1203 weighted vertices до0.111563м; это демонстрация механизма, не перезарядка. Магазин фиксированный, выпадения/смены магазина здесь нет.

**Bare M700 не имеет пригодной пары целик/мушка или отдельной оптики. ADS/RearIron/FrontIron — сохранённые ориентиры, а не изготовленный прицел.** Legacy Aim в POSES оставлен для сравнения позиции и не считается готовым ADS.

## Карты и свет

`MATERIALS.json` — repo-relative pathBase с пятью точными используемыми слотами. BaseColor sRGB; Normal, MetallicSmoothness, AO linear. Normal RGB исходный, **OpenGL-style tangent interpretation/+Y, без green flip**; это сохранённое решение после прямого Blender-сравнения v3. Native tangent basis ещё требуется проверить. Карты нормалей не перепекались и не заменялись плоскими.

M700 MAOR: R=metallic/G=AO/B=smoothness. Готовый MS.R=source.R, MS.A=source.B, AO.RGB=source.G, **повторной инверсии smoothness нет**. Руки: MS.RGB=0, MS.A=1−roughness; адресная v4 ремапа делает ткань/перчатки матовыми, сохраняя рисунок roughness. `source/material-verification.json` содержит побайтовые проверки каналов и SHA всех фактических PNG.

Сохранён исходный daylight: **SUN energy2**, sky fill0.65, AgX Medium High Contrast/exposure0/gamma1. Studio Area450/160/250W override из review не сохранялся. PNG в preview — Blender, не кадры игры.

## Предложенный отдельный коллиматор

`source/realism-fp-v4-optic-proposed.blend` — отдельная assembled производная, базовый .blend/FBX не меняет. `export/optic-1x-proposed.fbx` содержит только отдельный модуль: корпус с открытым окном/линзой, основание, наружные крышки/винты, `ADS_Optic`, `Optic1x_ReticleAnchor`.24 редактируемых детали объединены при экспорте в4 render mesh по материалам,10180 triangles. Это самостоятельно изготовленная визуальная игровая форма; инженерных внутренних деталей нет. Контракт/материалы/метрики — `OPTIC_PROPOSED.json`.

FBX модуля прикрепить к WeaponRoot с local position0/rotation identity/scale1. `ADS_Optic` в пространстве оружия(0,.083,.145); рекомендованная обзорная Aim-позиция WeaponRoot(0,−.083,.18), общая дельта от hip(−.16,+.087,−.24) для оружия **и рук**. Центр окна в Blender совмещён с камерой; native clipping/ADS ещё не проверены. Нельзя выдавать прежний ADS-marker за этот модуль.

`source/Optic1xReticle.shader` — **предложенный непроверенный** shader под Built-in Unity; его компиляция/назначение и игровой показ находятся у интегратора. Он рисует точку по бесконечному направлению через реальную геометрию окна, а не запекает близкую красную точку на стекле. `_OpticForwardWS` задавать из `normalize(Muzzle.position−WeaponRoot.position)` после движения root; constant default пригоден только при мировом +Z. До этого точки в Blender-рендере нет. Общая прозрачная tinted линза source сама по себе не является проверенным коллиматорным shader.

Фактически просмотрены `preview/v4-optic-proposed-closeup.png` и `v4-optic-proposed-ads-window.png`, Cycles32/CPU2, исходный SUN2. Этот конкретный модуль предложен как достижимая реализация одобренной библиотеки; его runtime и художественная приёмка отдельно не заявлены.

## Проверка и остаток

Базовый реальный FBX повторно импортирован в чистый Blender: геометрия/UV/используемые слоты/все кости/сокеты/веса сохранены. Максимальная ошибка bind vertices1.85e−7м, UV0 —0; эквивалентная артикуляция предплечья/кисти после импорта отличается не более3.92e−7м. Проверен реальный weighted BOLT. Опциональный модуль прошёл отдельный обратный импорт. Это проверка формата и skinning, не Unity.

Воспроизведение из корня: bounded Blender `work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --disable-autoexec -t 2 --python-exit-code 1 --python assets-source/art-sample/realism-yard-v1/first-person-v4/source/export_v4.py`; затем `verify_skin_v4.py`. Для отдельного варианта — `build_optic_proposed.py`, `export_optic_merged.py`, `review_optic_proposed.py` (последний принимает `-- --no-render` для одного обратного импорта). Скрипты работают только внутри этой source-папки.

Не выполнены: Unity import/material assignment/tangents, native hip/ADS/clipping/skinning/свет, shader compile/reticle parallax, анимация отпускания/перехвата затвора руками и полный reload, LOD/производительность, T3/независимое review и приёмка реализации владельцем. Игровые stats/серверные патроны/урон/инвентарь не менялись.
