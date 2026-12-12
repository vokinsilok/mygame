# FP-руки S3 — производная Meshy Premium

Готовый офлайн asset: отдельные текстурированные анатомические Left/Right, три LOD на каждую руку. В Unity и игре этот экспорт ещё не проверен; импорт, хваты и игровой показ выполняет Main.

## Вход для Unity builder

- `exports/FP_LeftHand_3LOD.fbx`: MeshFilter/mesh `Left_LOD0`, `Left_LOD1`, `Left_LOD2`.
- `exports/FP_RightHand_3LOD.fbx`: `Right_LOD0`, `Right_LOD1`, `Right_LOD2`.
- Дополнительно каждый LOD отдельно: `exports/FP_{Left|Right}Hand_LOD{0|1|2}.{fbx|glb}`.
- Один материал `FPHands_MeshyPremium_PBR`; UV0, геометрические normals и tangent-space normal map. FBX содержит ссылки на `../textures/`; GLB включает текстуры.
- BaseColor/Normal — 4096²; Roughness/Metallic — 2048². BaseColor sRGB, остальные линейные. В Unity Smoothness = 1 − Roughness; Normal импортировать как normal map.

## Единицы, стороны и опоры

Метры. Начало каждой сетки — приближённый центр запястья. `+Z` идёт от предплечья через ладонь к пальцам; `+Y` направлен из ладони к предмету; `+X` дополняет правую тройку осей. У Left большой палец лежит со стороны `+X`, у Right — `−X`; исходные половины определены по анатомии, не зеркалированы и не растягивались по отдельным осям.

Все LOD одной руки имеют один frame и единичный scale. FBX экспортирован с `bake_space_transform=True` и `FBX_SCALE_UNITS`; геометрия хранится в метрах, `UnitScaleFactor=100` (100 см на единицу). Оси baked в статические сетки. GLB — Y-up. `.blend` использует стандартный Z-up Blender: canonical `(x,y,z)` хранится как Blender `(x,−z,y)`.

Пустые узлы в FBX: `{Left|Right}_Wrist`, `_PalmCenter`, `_GripCenter`, `_MiddleTip`, `_ForearmEnd`. Точные координаты и bounds лежат в `manifest.json`. `GripCenter ≈ (±.025,.065,.087)` — только начальная опора посадки предмета; направление пальцев `+Z`, нормаль ладони `+Y`. Existing `LeftArm`/`RightArm` продолжают двигать руку целиком. Для MeshFilter builder не следует переносить в игру авторский highpoly из `.blend`.

Нормализация выполнена равномерно, независимо для каждой кисти, по дистальному кластеру среднего пальца: wrist→tip `.216 m`. Продольный forearm+hand размер около `.349 m` Left и `.371 m` Right. На каждом LOD: 23 850 / 9 850 / 3 850 треугольников.

## Что произведено и просмотрено

Source GLB не менялся; SHA256 `2dfa7fbb5e3d30eea2529b1fb0f96eaa531127f6a395a246c61dfdfb568000c3`. Source/PASSPORT/READY и Meshy Premium provenance сохраняются в `assets-source/meshy/fp_arms/v1/`.

28 727 совпадающих дубликатов на UV-патчах сварены по позиции; UV на углах граней сохранены. После сварки у исходника ровно две анатомические компоненты. Left имеет один микроконтакт ребра с 4 смежными гранями, одинаковый во всех LOD: центр `(.00428,−.00011,.08927)m`, длина около `.089 mm`, зона основания пальцев/края перчатки. Это не wire и не открытая дыра: boundaryEdges0. На обзорных кадрах разрыва не наблюдается. Right nonManifoldEdges0. Исходные custom split normals после анатомического поворота пересчитаны от конечной геометрии; исходная normal map сохранена. Битмапы не ретушировались: BaseColor/Normal сохранены 4k, Roughness/Metallic уменьшены до 2k. Один подтверждённый raycast маленький зеленоватый source albedo-патч на Left пальце исправлен локальным UV-переносом 152 source-граней (10/4/1 граней по LOD0/1/2) на соседнюю здоровую кожу того же atlas; остальная UV-развёртка сохранена.

`renders/left_{palm,back,profile}.png` и `right_{palm,back,profile}.png` — финальный обзор LOD0. `renders/{left,right}_lod{1,2}_{back,profile}.png` — силуэт пониженных LOD. `renders/left_finger_patch_closeup.png` — адресный макрокадр исправленного пальца. Светлый локальный UV-переход в макрокадре остаётся видимым; тёмный source-треугольник устранён. `.blend` содержит скрытые raw/highpoly и все LOD; по умолчанию виден Left_LOD0, чтобы локальные frames не накладывались.

## Ограничения

Skeleton/скиннинга пальцев нет. Сохранён исходный открытый C-хват: большой палец противопоставлен, четыре пальца частично согнуты и разведены. Это полезная исходная поза для контакта с бутылкой/пакетом/едой, но не закрытый индивидуальный хват: потребуется посадка предмета и проверка окклюзии в игре. Отдельное сгибание пальцев текущие whole-arm transforms не обеспечивают.

Рукав и перчатка остаются одной сеткой/материалом, модульное переодевание не произведено. Экспорт/рендер не подтверждают правильный импорт Unity, игровой свет, размеры предметов, анимации или принятие владельцем.

## Воспроизведение

Из корня проекта:

```sh
work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --threads 2 --python work/meshy-integration/head-hands-v1/hands/produce_hands.py
```

Запуск перезаписывает только производные внутри `hands/`, не source. Один последовательный процесс Blender. Для офлайн чтения geometry/UV/normal/units FBX: `python3 work/meshy-integration/head-hands-v1/hands/inspect_fbx.py`. Это не Unity-проверка.
