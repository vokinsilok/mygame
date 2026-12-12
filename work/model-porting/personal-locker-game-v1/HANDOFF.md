# PersonalLockerGameV1 — Unity handoff

23.10.2026, Москва. V01-ART-LOCKER-PORT-001 / GAME-012 art первого серверного проекта. Компонент Unity visual content, backend/server_id N/A для изолированного lookdev. Implement, профили Unity/environment/materials-vfx, без делегирования. **Авторская проверка выполнена; review-pending, независимый QA назначает root, финальный Unity-визуал владельцем не принят.** Source direction sample-v2 уже approved; повторно права/направление не запрашивались.

## Замороженная версия

| Пакет | Manifest | SHA256 | Файлов |
|---|---|---|---:|
| Source input | `assets-source/model-production/personal-locker-game-v1/MANIFEST.json` от корня DevGame | `a9c7f673bceacbabe87e5a0d8fae7ad81126b483e5a5654fa0513db787ba7081` |25|
| Unity content/prefabs/scene/helper/meta/passport | `product-manifest.json` рядом | `6d36cf98b1fa6e6516f2f498360f8c5439fd4009d2d5b28fc54fa5a254a7c63a` |54|
| Mac sample build | `build-manifest.json` рядом | `9c5343447ae4732e69d8aa844e38e16ac806a666df22ec1e4478240680ead05b` |277|

Отдельный evidence-manifest.json содержит author logs/scripts/JSON/PNG/GIF. Git в корне отсутствует; версия задаётся manifests. Продукт больше не меняется до передачи root/QA. Source exports и4PNG побайтово совпали с input. Авторство модели — собственная арт-команда, не Unity-портировщик; права/происхождение сохранены в source PASSPORT и новом UNITY_PASSPORT.md.

## Что смотреть

- Content: `apps/unity/DevGame/Assets/DevGame/Content/ZoneV01/Props/PersonalLockerGameV1/`.
- `LockerClosed.prefab`, `LockerOpen.prefab` — готовые к дальнейшей интеграции статические конфигурации с LODGroup/BoxCollider, без storage/interaction/Rigidbody/Animator.
- Scene: `apps/unity/DevGame/Assets/DevGame/VisualSlice/PersonalLockerGameV1/LockerLookdev.unity`. Две конфигурации шкафа и статичная ссылка-копия approved OwnerKolyaRigV1 рядом для масштаба. Его prefab/FBX/материалы/source не менялись; новая сцена зависит от существующего approved пакета.
- Mac build: `apps/unity/DevGame/Builds/V01/LockerLookdev/LockerLookdev.app`.
- `frames/overview.png`, `frames/closed-lod0-near.png`, `frames/open-lod0-near.png`, `lod-contact.png`, `door-preview.gif`; `cold/frames/overview.png`, `client-window.png`.

Собственно просмотрены overview, openLOD0near, LODcontact всех шести forced уровней, cold overview и реальное окно Macclient. Нет missing-material magenta/очевидного inside-out; дверь/полки/номер/масштаб читаемы в этих ракурсах. LOD1/2 упрощают фаски/крепёж; их художественная пригодность требует независимого просмотра/решения владельца. Рендеры не ретушировались. GIF — восемь реальных Editor Camera.Render положений двери0…105° и обратная последовательность, не запись игрового управления и не AnimationClip.

## Импорт и PBR

Unity6000.3.27f1 / macOS AppleM5 / Metal / Built-in Linear. Новый pipeline/package не добавлялся. FBX importer normals Import, tangents CalculateMikk, scale1, animationfalse, readable для диагностики, materialImportModeNone. Материалы явно восстановлены из MATERIAL_BINDING.json; на raw FBX shader graph не полагались.

Blender `(x,y,z)` → Unity `(-x,z,-y)` проверено по imported hierarchy и13collider coordinates. DoorPivot `(0.278,1,0.286)`м; открывание+105° мировойY шкафа соответствует source−105° BlenderZ. Корпус0.60×0.54м, верх1.85м; root на земле, не введена ручная компенсация100.

PaintedSteel: текстуры заменяют исходные значения сокетов, поэтому albedo white tint, metallic/gloss map scalar1. Albedo sRGB; metallicR/roughnessR/normal linear. Производная RGBA32: R=metallicR,GB0,A=255−roughnessR; NormalMap OpenGL+Y/no green inversion/strength1. Repeat у всехPNG, packed FromInput alpha, alphaIsTransparencyfalse, Uncompressed. Константные остальные цвета source-linear преобразованы в gamma Unity Color для Linear-render; roughness→smoothness1−roughness. Normal/UV importer и фактические mesh normals проверены, исчерпывающий направленный tangent test не выполнялся.

`verify_inputs.py` / `input-final-check.json`: все25source файлов по manifest, copied exports/PNG byteequal, полное сравнение packed RGBA всех pixels,3GPUlinear-float samples maxerror1.37255e−8. `validation.json`: material slots по именам совпадают с JSON; все normals finite/nonzero. Дубликатов общих материалов/изменений старого материала нет.

## LOD и физика

|LOD|tri|render mesh|slots|
|---|---:|---:|---:|
|0|30414|2|8|
|1|5940|2|8|
|2|2620|2|8|

LODGroup ровно один на wrapper. Автоимпортёр создал вложенный LODGroup по суффиксам FBX; это выявлено `lod-inspect.json` и исправлено удалением только его prefab override в новых пакетах. Builder учитывает это с первого создания. RawFBX не изменён. Пороги0.5/0.2/0.03, fadeNone. Global `lodBias=2`,maximumLODLevel0 не менялись. Для sourceCamera FOV35/matching direction automatic на3.4/16/40м **побайтово совпал** с forcedLOD0/1/2 для closed/open. Forced nearLOD1/2 отличаются отLOD0, то есть проверка не основана на шести одинаковых картинках. `lod-pixel-check.json`, `lod-quality.json`; сравнительные LOD0 reference на16/40м сохранены.

История: `frames-initial-lod-stale/` и `frames-nested-lod-history/` не доказывают LOD: вложенный importer group переопределял root ForceLOD. Первоначальное подозрение на обновление одного Editor-вызова было неполным; установленная причина — nestedLOD. `frames-bias2-distance8-20/` уже после исправления, но auto там выбирает более близкий уровень из-за lodBias2. Не выдавать эти auto8/20 заLOD1/2. Финальные доказательства только `frames/`, async sourceCamera после Editor update.

13BoxCollider созданы из proposals. `validation.json` сверяет центры и размеры с преобразованными source coordinates в реальной preview scene, error≤1e−5м. Дверь Collider — ребёнок DoorPivot, fixed12 — wrapper; collision FBX не инстанцируется/не рендерится. Нет сплошного bounds полости.

`physics.json`: собственный preview PhysicsScene (`same default=false`), не Physics игрового мира. Для Closed/Open passed: front ray→Door/Back соответственно, боковой ray→wall, vertical ray→Shelf0, BoxCast→Door/Back, OverlapSphere радиус.075м в полости→0, ComputePenetration sphere/door→contact/depth.0535м. `door-sweep.json`:22угла0…105°,шаг5°, door-vs12body colliders —0пересечений. Это дискретные геометрические shape/contact проверки; не continuous sweep/dynamic simulation/игровой проход персонажа. Первые неудачи helper сохранены: обязательный layerMask у OverlapSphere и CreateScene внеPlay; правильный isolated Editor API — NewPreviewScene, default Physics не изменялся.

## Захват, cold open, build и метрики

Единственный sourceCamera из scene, sync shader compilation, Forward, HDRfalse, MSAA4→sRGB resolve→RGB24. Камера/targets/async/активность образцов/pivot/ForceLOD восстановлены finally. CaptureAsync.cs ждёт Editor update между состояниями; transient-camera не использовалась.31finalPNG +1cold overview, без lightingR&D.

После штатного close открыт новый Editor PID97470. Cold validation прошла, scene/материалы/prefabs сохранились. `cold-comparison.json`:99.1993%pixel совпадают, средний absRGB≈.0139/255, max94 на отдельных pixels; floorROI точный, lockerROI mean<.05/255. Кадр просмотрен: крупного изменения освещения не наблюдается. Pixelexact warm/cold не заявляется; причина малых различий не изолирована, не приписывать её конкретному флагу.

Mac build `Succeeded`,0errors,345warnings,15.37с,1375609379bytes. Warning count не скрыт: shader/Sentis warnings существующего проекта, полный editor.log сохранён. File-inspection executable подтверждает **universal x86_64+arm64**; native app реально запущен/просмотрен через GUI только AppleM5/macOS/Metal, затем закрыт. Визуальное evidence `client-window.png`. Это sample с approved персонажем и project dependencies, размер build не является footprint отдельного шкафа. Production signing/notarization не выполнялись.

Уточнение владельца Windows/macOS clients +Linuxserver учтено. В этой установленной Unity `PlaybackEngines` содержит только MacStandaloneSupport. Windows module не устанавливался. **Windows build/import/render/runtime, MacIntel runtime not-verified**, нужны дальнейший target preflight/стенды куратора. macOS OS/CPU support ADR этим не выбран. Dedicated **N/A** для этого чистого art sample: shared gameplay/runtime не изменён.

**Фактические изолированные batches/setpass/tri framecost not-verified.** Capture сохраняет rawUnityStats, но это общие Editor counters, не baseline и не изолированная стоимость sourceCamera.2mesh/8slots не переименованы в2drawcalls. Для последующего integration/performance QA нужен scoped FrameDebugger/Profiler или native frame capture с sample/baseline. GPU/CPU/VRAM/массовые размещения не принимались.

## Целостность и release

`baseline.json`→`protected-comparison.json`/`input-final-check.json`: **42110protected files,0changes**. Включены Assets,Packages,ProjectSettings,все прежниеBuilds и source locker. `scope-check.json`:331новых файлов,0unexpected; только назначенныеContent/VisualSlice/новыеparent meta/BuildsLockerLookdev. Backend/corecandidate1/2/frozenOwner/sourceart неизменны. Существующую авторскую сцену генератор не перезаписывал: guarded Create сделал новую один раз, затем адресно исправлены свои новые prefabLOD overrides.

`close-warm.json`,`close-cold.json`,`release.json`: оба собственных PID96034/97470 штатно закрыты, alive[]. **Editor/MCP/GUI освобождены, повторно не открываю без назначения.** Macclient также закрыт. После cold run адресный поиск errorCS/Exception:/Crash!!!/SIGSEGV в editor-cold.log пуст; это не заявление об отсутствии любых сторонних предупреждений.

Измеренный интервал baseline02:25:40→freeze/release02:33:02МСК:≈7мин22с, внутри30мин лимита. Build15.37с; основные задержки — старты/import, diagnosis nestedLOD и повтор сопоставимых кадров. Бесконечного lighting/pipelineR&D не было.

## Следующий шаг и воспроизведение

Root назначает независимый QA на exactproduct54/build277 и показывает owner кадры `frames/overview.png`, `lod-contact.png`, `door-preview.gif` либо `client-window.png`. Автор не ставит accepted. Gameplay storage/UID/права/capacity/persistence/authority, terrain/nav,оба тела,мультиплеер и массовое размещение не реализованы этим пакетом.

Фактически использованные инструменты: установленный Unity CLI и wrapper-совместимый eval через `run_eval.py`; `validate.cs`,`physics.cs`,`door-sweep.cs`, C#script run `LockerCapture.Main` из CaptureAsync.cs, cold вариант LockerColdCapture.Main, `verify_inputs.py`,`compare_captures.py`. CLI для capture:

```text
unity command script run --file <absolute CaptureAsync.cs> --entry LockerCapture.Main --project-path /Users/vokinsilok/DevGame/apps/unity/DevGame --timeout 60 --json
```

QA копирует helpers в собственную work область и задаёт **свой output**; текущие author captures/manifests не перезаписывать. Для собственного capture заменить единственную Output переменную в копии; код продукта не менять. Существующая scene открывается напрямую, guarded Create/BuildClient не перезапускать поверх frozen выходов. Built Mac app предназначен для статического осмотра, клавиш/хранилища нет. Source editable blend остаётся у art-owner, Unity пакет не требует запуска source scripts.
