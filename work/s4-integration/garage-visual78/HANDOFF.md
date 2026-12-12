# RELEASED — garage visual78, source inspection

В own S4 visual тайле Заставы доказан пропуск видимой земли над существующей коллизией. Это конкретная причина дыры в authored visual coverage; точное происхождение каждого пикселя фотографии в игровом кадре отдельно не доказано. Продукт не исправлялся. Writer освобождён.

**Факт кадра.** `private/native-dc65567df0d143f4ae01ce73d92d7314/step-0012.png` реально показывает гаражный навес, резкую границу обычной земли, белый/пустой участок слева и фотографические деревья/крыши в ближней нижней части. Readback фактический, Metal, 1600×900. В соответствующем JSON owner `(41.045536,.994378567,-13.1289091)`, camera Y2.59437847, yaw40.21365, forward `(.6457467,.00021323892,.7635517)`; это **не** другой snapshot с yaw180. Collision/nav ready, resident scenes8 — факт счётчика, не доказательство состава/видимости всех сцен.

**Источник и границы.** Main scene остаётся `85ea558b…`, runtime manifest `003021739d…` из `Repairs/world-polish-077-r3`. Grid origin(-10240,-10240), tile640м: owner находится в `surface-16-15`, bounds X[0,640], Z[-640,0]. При штатном Preload220м только по owner ожидаются пары collision+visual `16-15`, `15-15`, `16-16`, `15-16` (8 сцен). Иные streaming targets/pins могут менять фактический набор. Две derived visual сцены polish77 — `19-21` и `11-25` — эту местность не заменяют.

`inspect_coverage.py` читает только сериализованную геометрию одного owner тайла. В `SOURCE-COVERAGE.json` — воспроизводимые XZ barycentric intersections, world transforms, AABB, winding и SHA входов. Все direct mesh GUID этого тайла разрешены; prefab instances — Fir134/Rock11, не слой земли. Из всех direct MeshFilter AABB лишь6 кандидатов на четыре точки, из MeshCollider —4. Это не Unity PhysicsScene и не измерение GPU culling.

| Точка X,Z | Visual ниже камеры | Collision Y |
|---|---|---:|
| 41.045536,-13.1289091 (owner) | нет | .9617687 |
| 44.2742695,-9.3111506 (+5м) | нет | 1.4792071 |
| 47.503003,-5.4933921 (+10м) | нет | 1.9401592 |
| 50.7317365,-1.6756336 (+15м) | terrain, все3 LOD | 2.0470058 |

Первые три опоры — **тот же** `Meshes/surface-16-15/legacy-collision-0.asset`, GUID `0bbca7d1ce5bd4647a4e779b507b8302`, MeshCollider691952368 / GO691952366. Его вся hierarchy active, world transform identity; bounds X[0,48], Y[0,2.069803], Z[-74,0]; 5328 vertices/1776 triangles, UV0 float2 присутствует (stream0,offset40,stride48). Нормальная физическая опора под owner согласуется с фактической позой+.0326м, но здесь не выполнялся новый raycast.

Terrain всех3 LOD active/enabled, local bounds center(320,6.2947974,320), extents(320,16.288532,320), parent translation(0,0,-640), scale1/identity rotation. Все32468 triangles каждого LOD направлены вверх. Импортированный `legacy-ground-visual-33.asset` (apron) active/enabled, identity transform, bounds X[0,50], Z[-75,0], Y[1.2523892,2.0697048]; все396 triangles вверх, но ни одна из четырёх точек не покрыта. Большой AABB не означает сплошную поверхность. Ни LOD selection, ни обратный winding не объясняют установленное отсутствие треугольников.

**Точная цепь producer.**

1. `AuthoringInputs/world-v4/WorldInputs002.asset:108` задаёт LegacyGroundRect X[-50,50], Z[-75,460]. `S4WorldMesh.cs:35–52` исключает весь этот прямоугольник из terrain; stride1 для всех LOD сохраняет вырез.
2. `S4WorldInputProduction.cs:180–196` создаёт apron, намеренно пропуская внутренние прямоугольники `(-48,48)×(-74,22)` и `(-45,45)×(20,440)` как «existing ground unchanged». Owner и +5/+10 лежат в первом; +15 выходит за X48 и X50.
3. Но pinned `LegacyGround.prefab` содержит на `collision/ZastavaPump/Ground/Ground_LOD0/default/.../default` только Transform1378193959879498893 + enabled MeshCollider4012216204094834621, **без MeshFilter/Renderer**. Source mesh GUID `27c4e9443ea04149ae881fdcf43683a6` / fileID-2432090755550338912 — `S1/Content/Models/Ground_LOD0.obj`. Все transforms этой ветки identity. OBJ raw bounds X[-48,48], Z[-74,22], Y[0,2.069803], 2401 vertices/UV pairs.
4. `S4OriginalWorldAuthoring.cs:539–574,610–629` импортирует collision отдельно; visual берёт только enabled MeshRenderer/MeshFilter. Поэтому collider-only Ground получает корректную коллизионную копию, а визуального аналога внутри двух взаимных вырезов не появляется. Это ошибка предположения о покрытии сохранённого участка, не установленный дефект алгоритма Clip.

**Материал/sky.** `terrain.mat` использует opaque `S4BiomeSurface.shader`, world XZ UV с TextureMeters2, alpha1. Просмотренный terrain-base — обычная земля. Brown-mud texture GUIDac138 также обычная земля/листья (Root visually confirmed); она не объясняет деревню. Main RenderSettings связывает `S3ApprovedSkySeam.mat` → `S3PanoramaSeam.shader` → licensed kloofendal HDR GUIDe902734998e524951a206ca4f514d6f2. Shader рисует всю сферу, включая нижнюю, Background/CullOff/ZWriteOff. Видимость HDRI через доказанный пропуск — сильная гипотеза. `hdri-inspection-preview.jpg` получился чёрным, **невалиден для подтверждения содержимого HDRI**, не использовать как доказательство. Sky/material repair не предлагается.

**Узкое продолжение.** Отдельный reviewable repair может восстановить visual counterpart из **той же pinned существующей support geometry** `legacy-collision-0` в create-only derived own S4 visual сцене, с подходящим уже существующим ground material. Сохранить форму/высоты/UV, collision/nav/authority, исходные outputs, authored UID и S3; не добавлять плоскую подложку. Сначала ограниченно проверить overlap с уже имеющимися видимыми patches и глубину/z-fighting; затем строгий old→derived receipt + manifest/BuildScenes chain. Для всего legacy rectangle одного тайла недостаточно: эти четыре точки доказывают локальный дефект, соседние области требуют отдельной адресной выборки. Никакой regeneration вслепую.

Проверено: просмотр actual PNG, source bindings, сериализованные transforms/triangle coverage и SHA. Не выполнены Editor/PhysicsScene/GPU queries, новая игра, fix/retest или T4 PASS. Непроверенные renderer states рантайма и полный материал HDR оставлены явно. Active source/scenes/.meta/CURRENT/стенд/БД не записывались.
