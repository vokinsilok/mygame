# CHAR-GENERIC-SAMPLE-001 — авторский male sample для показа

23.10.2026, Москва. Unity visual content, backend/server_id N/A. Implement, без делегирования. **Подготовлен ограниченный sample, author checks выполнены; review-pending и owner visual approval pending.** Это медленная ходьба/idle одной принятой модели, не весь locomotion/новый общий rig. Humanoid RIG-OWNER-001 не закрыт; failed calibration не используется и не изменена.

## Стабильная версия

| Состав | Manifest | SHA256 | Файлов |
|---|---|---|---:|
| Unity FBX copy/clips/controller/prefab/scene/helper/runtime/meta/passport | `product-manifest.json` рядом | `decdcb21c05a8b0e8089f30ba3a26dd944b0d1d5333e87e90c6031b3a147739e` |21|
| Редактируемые источники | `assets-source/visual-slice/animations/owner-kolya-generic-v1/MANIFEST.json` от корня | `e60e8ef137df4891540d3de8df0638c088c437f0c29d1c56037186fee9d2e272` |7|

Source: AUTHORING.json, реальные Idle/Walk-keys.json, точные копии authoring/preview C#, SOURCE.md и failed acquisition record. Экспорт — реальные Unity.anim, controller и pure actor prefab; animation FBX/Blender actions не создавались. Ключи/Unity clips редактируемы, а не перечень будущих движений. Архивные source C# не импортировать повторно поверх классов Unity-проекта.

Принятый static body — готовая заказная модель владельца, не агентный скан/скульпт. Атрибуция/права сохранены. **Animation curves собственные, CMU не использован:** web fetch timed out, Python default TLS trust не прошёл, локальный certifi отсутствовал; проверка TLS не отключалась, больше сеть не повторялась. ASF/AMC/BVH/mocap bytes не получены, чужие proprietary clips не копировались.

## Что смотреть и как запускать

- Scene: `apps/unity/DevGame/Assets/DevGame/VisualSlice/Scenes/OwnerKolyaGenericSample.unity`.
- Content: `Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/`.
- Idle.anim —4сек, Walk.anim —1.2сек,30Гц; nonlegacy loops.1176Transform bindings каждый, постоянные каналы сведены к двум ключам с допуском1e−6. Нативные размеры≈6.99МБ/3.22МБ, не production performance verdict.
- GenericSample.prefab — исходная иерархия с Animator/controller, **без preview driver/camera reference**. Scene-only GenericSamplePreview управляет отдельным показом, а не gameplay.
- Play:3сек idle→6сек walk→idle, blend.22сек; preview двигается по+Z с плавным разгоном/остановкой. VisualSpeed.6451613м/с соответствует stanceTravel.48/(.62×1.2), **не меняет скорость gameplay**. Root motion off.

**Основные наглядные результаты:** `front-play.mp4`, `side-play.mp4` (по7.12сек), `motion-final.png`, `details/{bind-hand,idle-hand,walk-hand,idle-feet,walk-feet,walk-back}.png`. MP4 собраны из170rawPNG actual Play с recorded Unity time intervals, H264/VFR; без дорисовки/ретуши. SourceCamera/Forward/syncshaders/MSAA4→sRGBresolve/RGB24. Это настоящий Animator/SkinnedMeshRenderer в Editor Play, **не CPU mesh snapshot, не HumanPose fixture**. Raw frames — `play-front/`, `play-side/`; метаданные — play-recording.json. Сопоставлены фазы front/side и крупные кисть/стопы/back; субъективная естественность/стиль требуют решения владельца, не объявлены принятыми.

Generic importer, Animator исполняет прямые Transform curves, AvatarAssigned=false/isHuman=false. Это фактическая конфигурация этого sample, не общий cross-body retarget. Никаких HumanPose/AvatarBuilder/muscle masking в новых clips нет. FK/двухзвенный IK и коррекция sole использованы **при авторинге**; runtime IK/BakeMesh отсутствуют.

## Авторские проверки

- `asset-validation.json`: vertices/indices/normals/bindposes/веса и hierarchy/local bind transforms равны принятому Generic source, maxlocalposition/rotation/scale delta0. FBXbyteequal.64456vertices,92302tri,130skin bones,max8data influences. Bind height1.84881783м,sole≈−3.56e−8м. Материалы/lighting переиспользованы, не перепаковывались.
- `motion-validation.json`: оба loops закрыты, first/last local position/rotation delta0; mesh/poses finite. Для выбранных sole-вершин CPU BakeMesh minY Idle−0.00248мм, Walk−0.3293мм; max central stance soleY+.1971мм. Это измеренные геометрические пределы на плоском полу, не physics collision pass.
- Walk flat-stance ankle drift с учётом visual translation: offline max0.667мм/0.463мм L/R.52проверки направления таза к опорной ноге passed.
- `play-contact-check.json`:20наблюдаемых stance episodes в **реальном Play**, max ankle world drift0.48466мм;102проверки бокового переноса passed. Проверяется центральная flat stance phase.12–.48 с pureWalk weight>.999, не все фазы перехода/terrain/friction.
-170frames:applyRootMotionfalse на каждом, реальные Idle/Walk clip states/weights/time сохранены; обе записи заканчиваются Idle weight1. Переходы действительно воспроизведены.
- `restore-final.json`: после RestoreBindPose/остановки Animator original localposition/rotation delta0. Editor Play штатно остановлен, final-state dirty=false/play=false; controller states Idle/Walk, pure prefab previewComponents0.
- Shader/render settings/camera/RT state при записи восстановлены finally. Auto/globalFourBones, max8 **import data**. GPU8, native standalone builds/runtime и performance не заявлены. CPU BakeMesh — авторинг/численные проверки, видео снимает реальный SMR.

## Исправленные наблюдения и история

Первый Generic import не дал действительного Animator. GetComponent вернул Unity fake-null при CLRnon-null, поэтому `??` не сработал; диагностировано отдельно, исправлено Unity`==null`/AddComponent. Авторинг возобновлён только на своём незавершённом sample до создания clips, исходная сцена не перезаписывалась. После этого Animator реально инициализируется/воспроизводит clips.

Первый walk был слишком присевшим: исправлен подъём таза в середине опоры; пол только своей сцены расширен, чтобы walker не уходил за его край. Исправлен знак бокового sway (к опорной ноге), добавлены offline/Play checks. Preview translation теперь плавно набирает/сбрасывает скорость на.22сек blend. Source keys/окончательная запись соответствуют всем этим правкам.

`trial-*`, `pre-transition-*`, `pre-sway-*` — история прежних вариантов, **не final evidence**. После изменения повторялись относящиеся checks/recording. Ложный hierarchy fail в переиспользованном validator был вызван substring Replace имени KolaGastroler внутри имени дочернего SK-меша; исправлено сопоставлением именно root-parent, все реальные invariants retained/passed. Продукт под тест не менялся ради зелёного ответа.

## Ограничения и следующий шаг

Это первый мужской медленный цикл для художественной оценки. Ограниченный осмотр не является exhaustive clipping/biomechanics pass. Другие тела/одежда, grip/weapons, terrain/slopes/steps, turn/starts/stops полноценного locomotion, синхронизация/network/authority, state interruption/reconnect, standalone Windows/macOS targets, MacIntel/GPU8/CPU/VRAM/1k load **не проверены**. Полный backend/gameplay/client/dedicated acceptance к art-only Editor sample неприменим, builds не запускались. Source-compatible Generic здесь — локальное решение root, не смена общей архитектуры анимаций и не автоматическая совместимость женского тела.

Root показывает оба MP4/детали владельцу до расширения набора; после freeze назначает независимый reviewer/QA exact product21/source7. Автор не ставит accepted. Следующее производство/интеграция — только отдельное назначение после решения; общий BOARD/карточки/CURATOR не правились, других чатов не будили.

## Целостность, воспроизведение и release

`integrity.json`: **45034protected files,0changes** (предыдущие Assets/Packages/ProjectSettings/builds и original character source). `scope-check.json`:21newUnity files,unexpected[]. Не менялись source44/Unity144/rig-v1/failed calibration/materials/gameplay/network/старые builds. Source animation folder новый и входит в собственный manifest.

Unity6000.3.27f1/AppleM5/macOS/Metal/Built-inLinear. Helpers: validate-motion.cs, validate-assets.cs, check_play_contact.py, restore-stop.cs, RecordPlay.cs/DetailPlay.cs, encode_recording.py. QA использует существующую сцену/Play, собственный evidence output; author frames/manifests не перезаписывать. Для копии capture helper заменить `OwnerKolyaGenericSample.Output` своей work-папкой. Guarded Create/ReviseOwnSample не запускать поверх frozen результата; Revise отклоняет наличие product-manifest. Все зависимости уже были установлены, новых пакетов/платных инструментов нет.

Baseline05:56:04→release06:23:48МСК,≈27мин44с, внутри35мин. `close.json` graceful success, `release.json`:PID21456 alive=false. **Editor/MCP/GUI освобождены.** Продукт/source frozen; новый Editor owner назначается root.
