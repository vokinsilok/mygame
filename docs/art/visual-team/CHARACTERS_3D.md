# VIS-002 — первые 3D-персонажи

22.10.2026. Режим implement, character/clothing + единственный writer общего rig. Компонент: neutral client/core character presentation, backend N/A, server_id N/A для исходников; Unity-проверка назначается куратором для prototype-zone. Требования GAME-002/003, ТЗ §24/32. Область: только каталоги character-исходников/рабочих материалов и этот отчёт.

## Результат и честная стадия

Созданы и реально выполнены мужской/женский 3D-исходники, экспорт FBX, UV, нормали, собственные простые PNG-цветовые текстуры, материалы, единая схема deform rig и два пробных клипа. Рендеры выполнены Blender Cycles из этих сеток, не imagegen. Это первые рабочие модели для технического импорта; по лицам, волосам, ткани и силуэту качество ещё проще одобренного реалистичного концепта. Согласование направления CHAR-001-v1 не является согласием на качество этих моделей.

Общая задача VIS-002 этой поставкой не закрывается. Реальный Unity import, ориентация +Z, Avatar/Animator, освещение/шейдеры, FPS, gameplay-сценарий и независимые review/QA выполняются назначенным Unity-владельцем и куратором. Автор не подтверждает их вместо интегратора. Массовое производство не выполнялось.

## Инструмент

Локально установлен Blender 4.5.15 LTS arm64, build 5afeabba6097, только `work/tools/blender-visual/Blender.app`. Официальная [страница LTS](https://www.blender.org/download/lts/) на момент чтения указывает 4.5.15 от 22.10.2026. DMG получен с [официального download.blender.org](https://download.blender.org/release/Blender4.5/blender-4.5.15-macos-arm64.dmg), SHA-256 сверена с [официальным checksum](https://download.blender.org/release/Blender4.5/blender-4.5.15.sha256): `bfbc0bda099d1ab7aef0992a584f872f58bed9bb491210ad45f9ca071aa2e688`.

`hdiutil verify` прошёл; `codesign --verify --deep --strict` прошёл; подпись Developer ID Application Stichting Blender Foundation, TeamIdentifier 68UA947AUU; `spctl --assess --type execute` — accepted, Notarized Developer ID. Gatekeeper не отключался/не обходился. Проверен фактический запуск `--version` и background-генерация. Установок в /Applications/system, платных сервисов, чужих сетевых скриптов и GUI нет. Начальная загрузка 4.5.9 прервана после сверки актуальной LTS; этот пакет не запускался.

## Выполненная авторская проверка

- Сначала получены male .blend/FBX/рендер, осмотрены и исправлены выпуклые глаза/пересечения пояса; затем получен female с той же схемой rig.
- Сетки объединены в один mesh на вариант с сохранением vertex groups, материалов и Armature modifier. Это не один объект на каждый шов в runtime.
- После правки весов пояса повторены генерация, FBX export/import в чистую сцену Blender, рендеры front/side/back и девять кадров WalkProbe обоих тел.
- FBX повторно открывается: один mesh, один rig, 22 кости, оба клипа, UV присутствуют, отсутствующих файлов текстур нет. Подошвы в bind pose около Z=0; высота с волосами около 1,813 м male / 1,712 м female. Точные числа в отчётах пакета.
- Авторские рендеры показаны в текущем чате. Промежуточные изображения до последних правок не являются контрольной версией; финальные файлы перечислены в manifest.

## Известные ограничения и следующий шаг

Модель одета целиком, полноценное тело под одеждой/смена гардероба не подготовлены. Куртка и рукава состоят из профилированных поверхностей с пересечением у плеча; требуется дальнейшая топологическая/художественная доводка и полноценная внутренняя толщина одежды. Лица и волосы явно упрощены; нет мимики/face rig. Пальцы имеют геометрию, но привязаны к Hand без отдельных цепочек. Обувь/швы/карманы имеют геометрию, ткань и PBR-карты пока простые. Процедурный bump виден только в Blender; в Unity отдельно назначить shader/roughness, готовые normal/roughness maps не заявляются.

Idle — короткая проба дыхания; WalkProbe — in-place тест деформации, не принятая игровая ходьба: нет IK, гарантированного контакта стоп/скорости/переходов/оружия/посадки. Скользящие/поднимающиеся стопы не исправлены этим клипом. LOD, collision mesh и hitbox не поставлены; прежний capsule остаётся у Unity-владельца. Бюджет текстур/материалов и производительность не утверждены.

REQUEST куратору: передать frozen character v1 Unity-владельцу для изолированного технического импорта; отдельно оценить расхождение визуального качества с approved-direction и назначить дальнейшую доводку, не выдавая предварительный технический пакет за принятую реалистичную внешность. Независимый art review/QA и итоговый показ владельцу остаются pending.

## Стабильная передача

`assets-source/visual-slice/characters/HANDOFF.json`: status=frozen-technical-import-candidate, frozen=true. `manifest-sha256.json` охватывает 66 файлов; SHA-256 самого manifest: `6feb11b26bba1eb830b5628ecb7c1804b6cea4caa50e2c45c7f63754f6f6eec7`. Все 66 хешей перепроверены после упаковки, пути исходников/FBX/рендеров/проб в HANDOFF существуют. После этого v1 не редактировать.

Male: 10 180 вершин / 19 004 треугольника; female: 10 556 / 19 720. Оба: один skinned mesh, 11 material slots, 22 кости, до двух ненулевых весов на вершину, сумма весов=1. Это фактические числа исходников/повторного открытия, а не утверждённый performance budget. Финальные рендеры front/side/back и реальные GIF деформации сохранены/показаны; неподдержанные IK/контакт стоп остаются ограничениями.

Координатору не требуется устанавливать Blender повторно: проверенный portable доступен по указанному выше пути. Source scripts в `v1/source/` запускаются из корня DevGame; воспроизводящая генерация записывает v1, поэтому для доработок сначала создать новую версию/перенаправить output. `work/visual-slice-characters/` содержит логи выполненных прогонов и предыдущие собственные backup .blend1; они не входят в Unity import. Фоновых процессов после поставки нет.

## CHAR3D-001-v2 — новая ограниченная итерация

По дополнительному назначению куратора изготовлена отдельная v2. Исключительная запись этой итерации: `assets-source/visual-slice/characters/v2/**`, `work/visual-slice-characters/v2/**` и этот отчёт. v1 и общие HANDOFF/PASSPORT/manifest **не изменены**: все прежние 66 файлов повторно проверены по исходному manifest после упаковки v2. Это сохраняет текущую независимую проверку v1. Общий указатель пока намеренно остаётся на v1; для согласованного переключения использовать перечисленный ниже versioned HANDOFF, не смешивать две версии в одном QA-снимке.

Стабильная поставка: `assets-source/visual-slice/characters/v2/HANDOFF.json`, `v2/manifest-sha256.json`, `v2/PASSPORT.md`, `v2/MATERIAL_BINDING.json`. Статус frozen-art-iteration-import-candidate, frozen=true. Manifest содержит 132 файла; SHA-256 самого manifest `3d0cbc81366f76becc926b0b2461d92f6c4883f69b15449c53fafa0486464ba5`. Хеши перепроверены. В `v2/history/` — точные копии прежних HANDOFF/manifest/паспорта; version_history записана в новом HANDOFF. Frozen v2 дальше не перезаписывается.

### Реально изменённые сетки и материалы

Выполнены новые .blend/FBX и рендеры: непрерывная лицевая поверхность с орбитами/носом/скулами/челюстью, меньшая и более утопленная глазная щель, тонкая поверхность губ, другой профиль уха/волос, суженная шея. Рукава построены поперёк оси руки и объединены с внешней курткой в непрерывную поверхность плеча. Переработаны нижний профиль куртки, клапаны/карманы/строчка, воротник, манжеты, складки, ширина обуви и шнуровочная фурнитура. Промежуточные неудачные рендеры с открытым/отсутствующим рукавом исправлены до stable; они не являются передаваемой версией. Генератор не подменяет поставку: он выполнен, итоговые сетки/экспорт присутствуют.

Вместо Blender-only bump созданы четыре экспортируемые PNG на каждый из 11 материалов: albedo, tangent normal, roughness, metallic_smoothness (R metallic / A 1−roughness). Основные карты 1024², мелкая фурнитура 256². Рендеры подключают эти же изображения через Normal Map/Image Texture; Noise/Bump nodes отсутствуют. Проверено 22 набора материалов двух тел: карты существуют, нормали имеют положительную Z-компоненту, alpha packed map соответствует 1−roughness с погрешностью не более 1/255. Явное назначение Standard shader отражено в MATERIAL_BINDING.json; фактический Unity Standard binding ещё не проверен. Renderer не менялся.

### Измерения и доказательства

В `v2/measurements-v1-v2.json` — измерения реальных исходников обеих версий, v1 открывалась только на чтение. Для male: габарит головы с ушами/волосами по ширине уменьшен с 20,42 до 18,16 см, высота этой группы с 25,80 до 24,22 см; ширина верхней группы шеи с 15,45 до 10,55 см; ширина группы левой стопы с 16,52 до 13,10 см. Эти величины определены по группам сетки, не объявляются анатомическими нормативами. Female измерена тем же способом; все числа в JSON. Общая фактическая высота: male 1,81215 м, female 1,71148 м.

Финальный male: 48 486 вершин / 94 406 треугольников; female: 48 379 / 94 140. По одному skinned mesh, 11 материалов, 22 кости, до четырёх ненулевых весов у плечевого перехода, суммы весов нормализованы. Проверены finite coordinates/normals, UV, экспорт и повторный импорт FBX обоих тел в чистую сцену, наличие Idle/WalkProbe, текстур и подошв у нуля. Схема имён/иерархии rig прежняя, rest arm dimensions изменены под геометрию. Повторное использование Generic клипов v1 без проверки не обещается.

Показаны actual Blender renders обоих вариантов и сравнение front/side рядом с одобренным 2D-концептом. Файлы `v2/comparison/*_concept_v1_v2.png`; фон, параметры света/камеры/масштаба v1/v2 сохранены. Сравнительный лист собран из исходных кадров без дорисовки геометрии. Системный Arial использован только для растровых подписей, файл шрифта не распространяется и не назначается продуктовым шрифтом.

### Предел результата и REQUEST куратору

Видимые изменения лица/пропорций/поверхностей есть, но достигнутый результат **всё ещё упрощён и не соответствует полностью принятому реалистичному концепту**: волосы остаются геометрической шапкой, лицевая/кистевая анатомия и ткань требуют дальнейшей художественной доводки. Это промежуточная технически проверяемая итерация, не финальная модель качества Tarkov. Геометрия выросла примерно в 4,7 раза к v1; нет LOD/atlas/целевого performance budget. Нельзя обещать нагрузку/1000 игроков по рендеру.

Полноценные походка/IK/пальцы/мимика/все LOD не разрабатывались в этой фазе. Idle/bind и общий Generic rig сохранены; WalkProbe остаётся diagnostic, не назначать его автоматически в итоговой сцене. Full-range clipping, посадка/оружие, Standard mapping, ориентация +Z, реальные Unity кадры и независимые review/QA остаются непроверенными этим автором.

REQUEST: куратору оценить показанное расхождение с концептом и передать **versioned v2/HANDOFF.json** Unity-владельцу для отдельно согласованного переключения/проверки PBR. Сохранить QA v1 как отдельный снимок; затем обновить общий указатель с version_history, когда интегратор готов переключиться. Образцы не объявлять финально принятыми. Product/Editor/GUI/backend/production не менялись; новых инструментов/покупок/агентов и фоновых процессов нет.

## Решение владельца: v1/v2 отклонены, новый REALISM-CHAR-001

После прямого ответа владельца «Визуал вообще слабый, модели персонажей и объектов мультяшные. Референс — Тарков» визуальное направление реальных v1/v2 имеет статус **rejected-direction / technical-only**. Их исходники, exports и frozen manifests не переписываются; прежние pending-кандидаты не являются принятой внешностью. Дополнительная полировка старого процедурного генератора остановлена.

Новое назначение: один реалистичный человек, сначала действительный editable head/upperbody mesh/render, затем отдельный Unity sample. Область только `characters/realism-v1/**`, `work/visual-slice-characters/realism-v1/**`, этот отчёт; изолированный MPFB только `work/tools/human-realism/**`. Новых агентов/GUI/Editor/backend нет.

Проверен официальный MPFB 2.0.18: URL пакета `https://extensions.blender.org/download/sha256:c075b3e9b94b8e5556a5f03f4653602d02ea306de08126e8f55ed6dee28a2dad/add-on-mpfb-v2.0.18.zip`; SHA-256 совпал с опубликованным hash. Manifest требует Blender ≥4.2, фактически установлен и запущен в 4.5.15 LTS. `BLENDER_USER_RESOURCES` указывает только на `work/tools/human-realism/profile`, установка через штатный extension install-file в user_default этого профиля. MakeHuman autodiscovery/local socket отключены, online access выключен. Базовая сетка реально создана и сохранена в рабочем probe .blend; это ещё не новый принятый арт-образец.

Лицензии: официальный LICENSE.md разделяет GPLv3-код MPFB и CC0 1.0 bundled graphic assets/output. README, manifest и полные LICENSE.ASSETS.md / LICENSE.CODE.md сохранены локально. System assets загружаются только с официального MakeHuman Community pack, лицензия каждого реально использованного skin/eyes/hair/clothing будет записана отдельно; случайные third-party packs не считаются CC0. Первый новый реальный рендер/экспорт ещё в работе.

## REALISM-CHAR-001-r1 — стабильный статичный эталон

**Поставка завершена только как первый статичный source/export/reference для import review.** Это не owner approval, не готовый игровой аватар и не финальное качество Tarkov. Предыдущие v1/v2 остаются rejected-direction/technical-only. Новый комплект: `assets-source/visual-slice/characters/realism-v1/HANDOFF.json`, `manifest-sha256.json`, `PASSPORT.md`, `PROVENANCE.json`, `MATERIAL_BINDING.json`. Frozen=true, status=frozen-static-anatomy-reference-for-import-review. Manifest охватывает 48 файлов; SHA-256 самого manifest `3e81138dd8e7de790278d4b5032aadfe586bfc57a3e214521346defedf7787d2`. Хеши перепроверены. Старые 66 файлов root-поставки и 132 файла v2 также сверены и не изменены; общий старый HANDOFF не перенаправлялся.

### Реальный результат

Сохранены `REALISM-CHAR-001-source.blend` с editable HM08 topology/morph targets, core fit-частями и packed изображениями; `REALISM-CHAR-001-static.fbx`; реальные portrait/upperbody/profile PNG и topology-head.png с геометрией рёбер. Imagegen не участвовал в создании/дорисовке этой модели. Source имеет parametric basemesh; static export запекает masks/scale/modifiers. Оригинальная топология MPFB/core одежды не объявляется нашим скульптом.

Новый источник анатомии — официальный MPFB 2.0.18 / HM08 CC0. Использованы только отдельные проверенные CC0 System Assets: `middleage_caucasian_male`, `high-poly` + `brown` eyes, `eyebrow009`, `short01`, `male_casualsuit05`. Пакет System Assets SHA-256 наблюдённый `b542127a8e25547c7c29c19f2d1d2adb9a664c80396ecd694095dbc8028a0107`, zip CRC прошли. Опубликованный pack checksum не найден, наш hash не выдаётся за подпись. В PROVENANCE — точные paths/хеши текстур/лицензионные доказательства и отдельный наш вклад. Ранние young skin/eyelashes пробы не являются финальным binding; финальный вариант без отдельного длинного eyelash mesh.

Наши доработки: male macro/morph параметры, масштаб тела 1,80 м, charcoal-перекраска shirt UV islands/red pixels, darkbrown albedo волос, явный hair PBR roughness=0,80, собственные 2048² skin micro-normal/roughness/metallic-smoothness и cloth roughness/packed maps, толщина краёв ткани 1,8 мм до общего масштаба, отдельная cornea/tear-film оболочка. Исправлен чрезмерный SSS scale: 0,0012 м при weight=0,03. Рендер 128 samples без denoising; beauty blur не добавлялся. Первое объёмное приближение cornea создавало шум/тёмные глаза и заменено тонким Fresnel/transparent приближением без объёмной рефракции. Это ограничение записано, а не названо полной физической моделью.

Промежуточные настоящие кадры и source до последней коррекции сохранены в `work/visual-slice-characters/realism-v1/history-before-final/`; ранние показы сохраняются в чате. Старые frozen исходники не затронуты. Финальная камера/материалы сохранены в новом .blend. Сравнительный лист подписывает approved 2D, rejected 3D v2 и новую реальную пробу; одинаковая студия между старой/новой итерациями не обещается.

### Авторские проверки и пределы

Новый FBX повторно открыт в чистой сцене Blender: 6 meshes, 52 441 vertices / 102 106 triangles, UV есть, координаты finite, отсутствующих файлов текстур нет. Номинальное тело 1,80 м; actual с волосами 1,81733 м, низ около Z=0,00081 м. Source +Z up / −Y forward, FBX −Z forward / +Y up; Unity +Z face-forward и scale=1 остаются проверкой интегратора. Source body render subdivision=2, FBX viewport subdivision=1, поэтому итоговый Unity вид нужно реально сравнить.

Это статичный эталон: rig/skinning/клипы/LOD/сокеты/коллизии не поставлены. Не подменять им текущую gameplay сущность, capsule или authority. Женский вариант и общий игровой rig — следующий отдельный scope. Skin исходно 2048², текущие лицо/волосы/одежда остаются ограниченными по детализации; это не новый высокодетальный scan и не финальная художественная приёмка. Производительность не измерена.

**Обязательное условие импорта:** применить MATERIAL_BINDING. Непрозрачный default FBX material cornea закроет глаз; до настройки transparent fallback скрыть только cornea export mesh, оставив sclera/iris. Skin SSS и Fresnel Cycles graph не переносятся автоматически в Built-in Standard. Alpha/cull волос и бровей, цвет/roughness/normal, фактическая ориентация, вид после import и performance не проверены этим автором в Unity. Renderer не менять. Source .blend держать вне product Assets, использовать FBX/PNG.

Официальный Tarkov site вернул 403; primary Steam page прочитана, её media не отобразились в доступном web tool. Визуальное изучение недоступных официальных кадров не заявляется. В сравнении использован ранее approved 2D-концепт. REQUEST куратору: обеспечить отдельный доступный первичный просмотр для точного последующего art review, не перекладывая поиск/производство ассетов на владельца.

### Передача

REQUEST куратору: передать **realism-v1/HANDOFF.json** Unity-владельцу для маленького неподвижного sample с явным Standard binding; затем независимые art/technical review/QA и итоговый показ владельцу. Работа не меняла product/Editor/GUI/API/PG/builds и не вводила runtime dependency на MPFB. Дополнительные агенты/покупки/автоматизации не создавались. После frozen r1 артефакты не переписывать; изменения выпускать новой версией.

## REALISM-CHAR-001-r2 — адресная передача на узкий retest

22.10.2026, VIS-003. Запись только в новой `characters/realism-v1-r2/**`, `work/visual-slice-characters/realism-v1-r2/**` и этом отчёте. Frozen r1/старые v1/v2 не менялись. Прежний portable Blender/MPFB, все вызовы background `-t 4`, rendering FIXED/4 CPU. Новых агентов, установок, Unity/GUI/соседних правок нет.

### Дефект глаз и фактическая регрессия

Независимый QA (`work/visual-slice-qa/realism-char-r1/eye-alpha-results.json`, diagnostic PNG) установил причину чёрных глаз: **моя таблица r1 задавала Opaque**, хотя source eye и brown_eye.png содержали значимую alpha. Объяснение только через роговичный shader не устраняло эту ошибку.

R2 source имеет прямые RGB/A-связи brown_eye с Principled BaseColor/Alpha. Default FBX reimport сохраняет Alpha linked=true, from_socket=Alpha, brown_eye image. Cornea default отдельно исправлен на прямой Principled alpha=0,025; это значение тоже сохраняется после экспорта вместо прежнего default=1. Sidecar требует Fade, alpha_from_albedo=true, alpha_source=albedo.a, _Color.a=1, texture Alpha FromInput. Приведены Standard _Mode=2, blend factors, ZWrite и keyword. Unity-consumer должен обработать Fade/alpha и не молча оставить Opaque.

`evidence/eye-alpha-regression.png` — один реально импортированный FBX: положительный кадр с texture alpha и отрицательный с единственной обратной правкой Alpha→Opaque/1. Чёрные глаза воспроизводятся в отрицательном кадре. Камера, геометрия, свет и включённая cornea в паре одинаковы; светом исправление не маскировалось. Положительный editable reimport preview сохранён до диагностического отката.

### Волосы — частично открытое ограничение

В одной импортной QA-студии оценены локальные CC0 short04 и short02. Short02 дал больший объём и отклонён для stable import; source/FBX/PNG trials сохранены в work/hair-trials. Выбран short04 с посадкой по настоящему scalp, offset 2,5 мм; сохранён core UV/alpha atlas, выполнен умеренный brown tint и matte roughness=0,84. Геометрия не уплотнялась: 865 vertices / 1 050 triangles против r1 short01 2 984 / 3 678. CC0 подтверждён отдельными mhclo/mhmat headers и System Assets table; оригинальные short04 mesh/atlas сохранены.

**Hair issue не объявляется решённым:** крупные комки/лишний объём уменьшены, но поверхность/атлас всё ещё читаются сплошными, недостаточны тонкие пряди и естественный силуэт. Новый вариант не финальная реалистичная стрижка и не художественно принятый результат. Подбор остановлен в пределах последнего ограниченного refinement.

### Стабильная версия и проверки

Поставка: `assets-source/visual-slice/characters/realism-v1-r2/HANDOFF.json`, MATERIAL_BINDING, PASSPORT, PROVENANCE, verification и manifest. Frozen=true, status=frozen-narrow-alpha-retest-and-static-import-candidate. **53 файла**, SHA-256 самого manifest `bac3ef9411d272d61034ff638d49e77f07a7903b2dc5f6ca2060a5cb4405f863`. Хеши проверены. Предшественники root/v2/r1 — 66/132/48 файлов — сверены и не изменены; общий HANDOFF не перенаправлялся.

- `REALISM-CHAR-001-r2-short04-source.blend` — editable source с исправленными материалами и scalp-fit mesh.
- `REALISM-CHAR-001-r2-short04.fbx` — 6 static meshes, 50 322 vertices / 99 478 triangles, UV/finite/self-contained texture paths проверены. Габарит Z≈0,000811…1,800950 м; анатомический рост прежний, стрижка уменьшила верхний габарит.
- `REALISM-CHAR-001-r2-reimport-preview.blend`, `reimport-default-short04.png`, `reimport-bound-short04-portrait.png`, `reimport-bound-upperbody.png` — **actual FBX reimport**, а не более плотный source render. Preview packed, положительный eye alpha сохранён, threads=4.
- `evidence/` — положительный/отрицательный кадры и сравнительный лист; `source/` — выполненные авторские scripts. Не запускать их поверх frozen r2.

Source/default alpha tests и контролируемая визуальная регрессия — авторские проверки, independent r2 QA pending. Rig/actions=0, female/LOD/карта не добавлены. Fade/alpha sorting/cull/цвет/ориентация и вид в Unity ещё не проверены; owner approval отсутствует. Внешность/волосы не объявляются качеством Tarkov.

REQUEST куратору: передать **realism-v1-r2/HANDOFF.json** на узкий независимый QA alpha/defaults и известного hair limitation, затем Unity-владельцу для actual показа. Использовать только новую версию с обновлённым binding; старые snapshots и gameplay avatar не заменять на месте. Автор frozen r2 больше не переписывает.

## REALISM-CHAR-001-r3 — технический snapshot, визуальная доработка открыта

Компонент: character art source/static export; контур и server_id: N/A. Границы — один статический бюст, без rig/female/карты и изменений продукта. По ART-003-01/02/03 изменены посадка век/глаз, региональные тон и roughness кожи; оболочка short04 и eyebrow alpha-плоскости заменены направленными карточками короткого волоса и отдельными геометрическими волосками бровей. Casualsuit05 отсутствует в экспорте: новая полевая куртка с воротником, карманами, толщиной, застёжкой и швами построена на CC0 helper-guide MPFB.

Промежуточный редкий groom был отвергнут автором и куратором; плотный длинный вариант тоже не принят. Сохранены WIP в `work/visual-slice-characters/realism-v1-r3/wip-dense-before-trim/` и `wip-short-before-underlayer/`. Итоговый ограниченный вариант — короткая стрижка с подслоем в skin texture и геометрией силуэта. Это не утверждённая замена мужскому образу. Волосы в профиль ещё пятнистые, линия роста/плотность требуют художественной доработки; куртка выглядит слишком гладкой, швы условны. ART-003-01/02/03 автором не закрываются.

Поставка: `assets-source/visual-slice/characters/realism-v1-r3/HANDOFF.json`. Статус `frozen-technical-snapshot-visual-changes-required`, 49 файлов, manifest SHA-256 `5ca599eb8cce25e2bc3c9afe3768d13ce713f59622c7627c3635d8910fc6d75a`. Исходник editable/packed, actual FBX reimport-preview, PNG front/profile/three-quarter, MATERIAL_BINDING, PROVENANCE, PASSPORT, DIFF, скрипты и свидетельства лицензий. Авторский Blender 4.5.15 LTS background использовал максимум 4 CPU-потока; установка зависимостей не выполнялась.

Фактический FBX импорт: 22 mesh, 332 339 vertices, 329 296 triangles, 8 материалов; finite и UV проверены, rig=0. Габариты в метрах: X ±0,464028; Y −0,212057…0,106867; Z 1,074037…1,802001. Это тяжёлый статический lookdev, не игровой бюджет. `reimport-*.png` сняты после реального импорта при тех же камерах/свете и с восстановленными исходными материалами; это не проверка Unity Standard. Пара `reimport-front.png` / `eye-negative-opaque.png` подтверждает видимую регрессию: намеренный Opaque закрывает глаза тёмной поверхностью, положительный direct alpha сохраняет склеру. Positive preview сохранён до отрицательной мутации.

r1/r2 проверены по их manifest: 48/53 файла, расхождений нет. Unity, gameplay, API, backend и общий HANDOFF не менялись. Независимые review/QA, Unity-проверка и согласие владельца отсутствуют. Куратору передаётся воспроизводимый snapshot с открытыми дефектами, не запрос на owner acceptance. Следующий этап — адресный художественный просмотр snapshot и решение о доработке волос/ткани; игровой импорт выполняет только назначенный Unity-владелец.

Уточнение передачи r3: авторские PNG Cycles CPU — **32 samples, без denoise**, поэтому содержат видимый шум; это не final beauty. По указанию куратора художественные итерации остановлены, snapshot достаточен для следующего ограниченного actual Unity-сравнения. Это решение не закрывает skin/cloth/hair замечания и не означает owner approval. Exact Unity input: `realism-v1-r3/REALISM-CHAR-001-r3-bust.fbx` SHA256 `d732bf7c6fc8e3d767c28a37c592ee3c7d8d579d66e42452453ffbb5b501ebd2`, материалы строго по `realism-v1-r3/MATERIAL_BINDING.json`, включая eye Fade/direct texture alpha и cornea alpha 0,025. Scene units — метры; геометрия статического бюста остаётся на исходной высоте, это не полный gameplay avatar. Передача не разрешает замену игрового персонажа. Авторская роль остановлена после передачи.

## SCAN-REFERENCE-001 — отдельный эталон сканированной анатомии

Назначение куратора: один ограниченный R&D, компонент licensed scan anatomy reference; контур/server_id N/A. Профили character и visual-direction. Права записи — только `scan-reference-v1` в assets-source/work и этот журнал. r3 immutable; Unity/продукт/глобальные инструменты не менялись. Скан не соединён с r3, не превращён в NPC/игровую identity, не изменены лицо/возраст/причёска; female/rig/мир вне назначения. Независимые reviewer/QA назначаются куратором, агенты не создавались.

Источник — [keijiro/InfiniteScan](https://github.com/keijiro/InfiniteScan/tree/150b6c46ebb6a011b93ed2e0fee9b612df78281b), exact commit `150b6c46ebb6a011b93ed2e0fee9b612df78281b`. Скачаны ровно пять data/document файлов: Head.fbx, lambertian.jpg, bump-lowRes.png, README.md, License.txt. Их Git blob SHA1 и SHA256 сверены. Ни Unity-package/проект, ни remote scripts/editor/shaders не скачивались и не запускались. Python urllib не смог проверить локальную цепочку сертификатов; загрузка выполнена системным curl с обычной TLS-проверкой, без её отключения. Blender 4.5.15 LTS уже имелся, CPU ограничен четырьмя потоками; новых зависимостей/покупок нет.

Сопроводительная первичная лицензия прямо предоставляет model/image files под CC BY 3.0 Unported. Атрибуция сохранена: оригинальный скан Lee Perry-Smith / Infinite-Realities (I-R Ltd), преобразование Morgan McGuire и Guedis Cardenas, Unity-адаптация Keijiro Takahashi. `upstream/License.txt` сохранён без изменения; ATTRIBUTION и PROVENANCE указывают происхождение и наши производные изменения. Модель/albedo не являются нашей скульптурой/фотосъёмкой. Пакет предназначен для сравнения анатомии и skin/form/light; лицензированный reference не утверждает использование внешности сканированного человека как игровой identity.

Фактическая геометрия: один mesh, 8 844 vertices / 17 684 triangles, один UV/material, без rig. Topology/UV/анатомия не менялись. Весь обрезанный бюст равномерно нормализован до высоты **0,42 м**, ширины ≈0,452117 м и глубины ≈0,273869 м. Это выбранный физический масштаб для контроля, не подтверждённое антропометрическое измерение. Точный коэффициент ≈49,870676 от исходных Blender world units, исходные bounds/matrix и новый pivot сохранены в отчётах. Pivot в центре bounds XY на нижнем срезе Z=0; Blender Z-up/лицо −Y, FBX −Z-forward/Y-up. Unity-владелец размещает отдельный эталон по своей сцене, не заменяет avatar.

PBR-адаптация минимальна: исходное фотографическое albedo 4096² sRGB без ретуши, tangent OpenGL normal 2048² из исходного 1024² height, metallic=0, roughness=0,62 / smoothness=0,38, без SSS и произвольных процедурных пор. Нормаль bake с distance 0,0005 м, strength 0,35; это не создание новых измеренных деталей. Standard binding: NormalMap, Create from Grayscale=false, Flip Green=false; исходный height не импортировать как normal. Все ссылки в MATERIAL_BINDING. Веки закрыты, глаза часть скана; отдельных глаз/корнеа/alpha нет, negative alpha сценарий r3 здесь N/A. Брови/щетина находятся в scan albedo. Освещение фотографии не удалялось, roughness не является измеренной картой.

Автор реально просмотрел source и actual FBX reimport front/profile/three-quarter при одном свете/экспозиции/камерах. Скан показывает более содержательные форму носа/губ/ушей, неоднородность кожи и сопряжения, чем r3; это авторское наблюдение, не независимый pass и не доказательство уровня Tarkov/Unity. PNG **Cycles CPU64, без denoise**, с остаточным шумом, не final beauty. Normal-map/image statistics и попиксельное сравнение сохранены. Геометрия после экспорта совпала: максимальная ошибка по соответствующим вершинам ≈6,8918e−8 м; позиции/UV конечны. RGB mean absolute difference source/reimport <0,00042 на 8-bit канал; эти числа дополняют фактический просмотр, не заменяют его.

Поставка: `assets-source/visual-slice/characters/scan-reference-v1/HANDOFF.json`, статус `frozen-reference-rd-awaiting-independent-review-and-unity`, **34 файла**. SHA256 manifest `7edff748c82544f2fa260ba10c6c57d738dbb203fa3bf5fef0ea3656a2a15e48`. Exact Unity input `SCAN-REFERENCE-001-head.fbx`, SHA256 `e304cb332bfac3acbec6c943d17edf052c281ef8b72809601100d72f15adf818`; карты/Standard строго по MATERIAL_BINDING.json. Исходник и reimport-preview packed, паспорт/происхождение/исходные пять файлов/авторские scripts/проверки в пакете. r3: 49 файлов сверены, расхождений нет, его manifest остался `5ca599eb8cce25e2bc3c9afe3768d13ce713f59622c7627c3635d8910fc6d75a`.

REQUEST куратору: передать этот exact snapshot Unity-владельцу для отдельного actual сравнения формы/skin/material с r3/control3 и независимому reviewer. Не переносить внешний Unity-проект/скрипты; сохранить attribution/license в интеграционном эталоне. Unity/performance/independent QA/owner approval не выполнены. Авторский bounded R&D завершён, дальнейшие художественные итерации и интеграция без нового назначения не выполняются.
