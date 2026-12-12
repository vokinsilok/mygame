# OwnerKolyaRigV1 — передача диагностического переноса

23.10.2026, Москва. ART-PIPELINE-001 / CHAR-OWNER-001, Unity visual content, backend/server_id N/A. Исполнитель implement, без делегирования. Статус: диагностический пакет реализован, собственные проверки выполнены, **review-pending / QA назначает куратор / движение владельцем не принято**. Прежнее одобрение относится только к статичному прототипу.

## Версия и происхождение

Product manifest `product-manifest.json`: **3ca5b533e6ad756ab02a6599060b8caacbda0f5e0a6271eaf18ada56628db7f3**, 13 файлов с необходимыми новыми родительскими meta. Входит отдельный FBX/meta, prefab/meta, диагностическая сцена/meta, Editor helper/meta и паспорт. FBX побайтово равен принятому оригиналу; source mesh/weights/skeleton не редактировались. Исходник — готовая заказная модель владельца, не наш скан/скульпт; права/атрибуция и source44/Unity144 остаются по исходной передаче. Материалы и lighting переиспользованы ссылками на принятый OwnerKolyaV1. Пакет не самодостаточен без него.

Сцена: `apps/unity/DevGame/Assets/DevGame/VisualSlice/Scenes/OwnerKolyaRigValidation.unity`. Prefab: `Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRigV1/OwnerKolyaRigV1.prefab`. Сохраняет A-позу и выключенный Animator, controller/клипов нет. Никакой runtime-логики не добавлено.

## Что исправлено и проверено

- 24 записи Index/Middle/Ring/Little обеих рук теперь 01/02/03 вместо meta/01/02; Thumb01/02/03 сохранены. `mapping.json` содержит before/after. Meta остаются обычными предками, не Humanoid Proximal.
- `validation.json`: 52 уникальных выбранных кости существуют, родителей сверили с оригиналом; плечи/руки/ноги/стопы/позвоночник/голова симметричны по семантике, без нового переподчинения. Avatar.isValid/isHuman true. Это не сертификация полного retarget.
- BakeMesh высота1.84881783м, soleY≈−3.56e−8м; 130skin bones,64456vertices,92302triangles; max8 influences,3462vertices>4. Importer Custom8/API minBoneWeight.001, прежний serialized0/API.001 caveat сохраняется. Все малые веса архива не объявлены эквивалентными.
- Семь сценариев: bind, Avatar Get→Set roundtrip, Humanoid fist, прямой сгиб четырёх пальцев, локти, плечи, присед. `diagnostics.json`:14 записей FourBones/Unlimited, finite=true. Все позы/камера/сеансовый quality override восстановлены в finally. Final validation: FourBones, Animator disabled, Play=false, sceneDirty=false.
- `frames/`:38 настоящих Camera.Render PNG **временных CPU BakeMesh-снимков**. Исходная camera, sync shader compilation, Forward/MSAA4/sRGB resolve/RGB24 и восстановление как в author capture; для деформации добавлен временный MeshRenderer с теми же материалами. Камеры сопоставимы внутри каждой пары поз/политик. Это не pixel-parity с прежним SkinnedMeshRenderer и не доказательство GPU8.
- `policy-comparison.json`: CPU max Four→Unlimited: кисть3.13мм, локоть8.12мм, плечо9.78мм, присед15.49мм; RMS приседа0.468мм. Данные >4 реально влияют на CPU BakeMesh. **Восьмивесовый GPU/runtime skin остаётся not-verified.** ProjectSettings и Packages не менялись.
- Собственно просмотрены contact-full/hand/upper, полноразмерные humanoid-fist-hand, crouch-side и shoulder-back. Нет видимого взрыва mesh, грубого разрыва локтя/плеча или крупного пробоя одежды в этих видах. Это ограниченный просмотр; невидимые поверхности/все диапазоны не проверены. Присед — синтетическая поза с простым подъёмом hips до minY0, без IK/контакта/переходов, не готовый clip.

## Наблюдения и зависимости куратору

**RIG-OWNER-001 (retarget calibration, открыто):** после Get→SetHumanPose исходная A-поза меняется до50.11мм по mesh, заметно меняется большой палец; bind мышцы Middle Spread≈−2.61/−2.47, Ring Spread≈1.99/1.83, Thumb1≈−1.03. Исправление имён фаланг не калибрует reference/T-позу и muscle axes/limits. Следующий отдельный ограниченный этап — Avatar reference-pose/кисти на копии, затем retarget smoke. Это не доказанная ошибка source weights. Нужду в mesh/weights edits сейчас не установили; такие правки направлять назначенному source-владельцу через куратора, оригиналы frozen.

**RIG-OWNER-002 (capture history, resolved for CPU diagnostics):** мгновенный Camera.Render skinned actor внутри одного Editor eval не обновил визуальную геометрию, хотя BakeMesh и кости изменились. `frames-stale-skin-history/` оставлены как невалидная попытка; для анализа использовать только `frames/`. Runtime skin update/8influences требует отдельной проверки, CPU-кадры её не заменяют.

Не проверялись Play, API/backend/PG, client/dedicated builds (не применяются к этому Editor-only этапу), locomotion, socket/grip, переходы, IK/foot sliding, LOD, collisions, perf/memory. Анимационные клипы отсутствуют. Требования общей игры/VIS-002 этим не закрыты.

## Воспроизведение и QA

Unity6000.3.27f1 / Apple M5 / Metal / Built-in Linear. Использован установленный CLI и локальный MCP/CLI мост; helper `work/model-porting/run_eval.py` передаёт C# через аргументы subprocess без shell интерполяции. Из корня DevGame при выделенном Editor:

```text
python3 work/model-porting/run_eval.py work/model-porting/owner-kolya-rig-v1/validate.cs qa-validation
python3 work/model-porting/run_eval.py work/model-porting/owner-kolya-rig-v1/diagnostics.cs qa-diagnostics
python3 work/model-porting/check_integrity.py
```

QA должен назначить собственные каталоги доказательств: diagnostics.cs пишет фиксированный author output — предварительно создать свою копию скрипта и изменить только output. Не запускать Create на существующем результате: он намеренно отклоняет перезапись. Создание описано в Editor/ModelPorting/OwnerKolyaRigValidation.cs, не требуется для просмотра существующей сцены. QA проверяет manifest, mapping, fresh scene, материал/масштаб и диагностические ограничения. Reviewer/QA не назначены мной; область заморожена до решения куратора.

## Целостность, Editor ownership и время

`baseline.json`→`integrity.json`:11707 защищённых файлов,0изменений. Включены Assets до работы, source OwnerKolya, Packages и ProjectSettings; Git в корне отсутствует, вместо commit manifest. Новые файлы только назначенные области и необходимые родительские meta.

Начальный CLI-open PID88674 завершился после первого inspect; причины по доступному логу не установлены, crash не заявлен. Собственный повторный PID88789 завершён штатно через CLIclose. `close.json` success/graceful, `release.json` alive=false: **Editor/MCP/GUI освобождены, повторно не открываю до назначения.** В editor-reopen.log нет errorCS/Exception:/Crash!!!/SIGSEGV по адресному поиску; это не отсутствие любых внешних предупреждений.

Измеренные интервалы по file timestamps, Москва: baseline01:03:14, итоговые проверки≈01:07, закрытие≈01:07–01:08. Основной проход около5мин; основные задержки — два старта Editor/компиляция и адресная переделка захвата устаревшего skin. Не является benchmark скорости двух чатов.
