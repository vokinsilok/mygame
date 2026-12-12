# S2 CONTENT — расходники и полевой верстак

28.10.2026. Режим implement; назначенный профиль `agents/content/AGENTS.md`. Исходное S1 принято, его файлы не менялись. Unity Editor, сцены, сервисы и gameplay исполнитель не запускал/не редактировал.

## Результат

Собственный редактируемый комплект: `assets-source/s2/survival-workbench/source/SurvivalWorkbench.blend` и `source/build_content.py`. Происхождение/стадия качества — `assets-source/s2/survival-workbench/PROVENANCE.md`; точные SHA256 — `sha256-manifest.json`. Переиспользована схема экспортера собственного S1 detector, внешних моделей/текстур нет.

Unity exports: `apps/unity/DevGame/Assets/DevGame/S2/Content/Models/{ID}_LOD{0,1}.obj` + MTL. ID: Food (рационный паёк с закаткой и кольцом), Water (полевая фляга), Bandage (рулон/сердечник/свободный край), Medkit (подсумок/крест/стропы), RepairKit (ящик/замки/ключ), Workbench (доски/ящик/нижняя полка/тиски), SalvagePile (металл/ткань), LeftArm/RightArm (собственные рукава и перчатки). Бинт используется и как расходник, и как результат изготовления; ремонтный набор как результат/инструмент, дубликаты не создаются.

Все размеры — метры; Unity Y вверх, +Z вперёд, фронтальные метки -Z к камере. Pivot: базовый центр. Workbench примерно 1.55×1.10×0.66 м, рабочая плоскость Y=.90. Только мировые Workbench/SalvagePile получают примитивные коллизии и LOD (.14/.025). Held без коллизий/дистанционного LOD.

## Импорт координатором

Вызвать `DevGame.S2.Content.Editor.S2ContentBuilder.BuildAll` (меню DevGame/S2/Build survival content). Он импортирует новые S2 модели, создаёт собственные материалы, prefab; не открывает и не сохраняет сцену. Записывает только S2 Content/Generated и import settings новых S2 OBJ. Повторный вызов обновляет generated prefabs с сохранением Unity meta. Существующую авторскую сцену интегрирует координатор.

После успешного запуска точные пути от Unity Assets:

- `Assets/DevGame/S2/Content/Generated/Food.prefab`
- `Assets/DevGame/S2/Content/Generated/Water.prefab`
- `Assets/DevGame/S2/Content/Generated/Bandage.prefab`
- `Assets/DevGame/S2/Content/Generated/Medkit.prefab`
- `Assets/DevGame/S2/Content/Generated/RepairKit.prefab`
- `Assets/DevGame/S2/Content/Generated/Workbench.prefab`
- `Assets/DevGame/S2/Content/Generated/SalvagePile.prefab`
- `Assets/DevGame/S2/Content/Generated/HeldFood.prefab`
- `Assets/DevGame/S2/Content/Generated/HeldWater.prefab`
- `Assets/DevGame/S2/Content/Generated/HeldBandage.prefab`
- `Assets/DevGame/S2/Content/Generated/HeldMedkit.prefab`
- `Assets/DevGame/S2/Content/Generated/HeldRepairKit.prefab`

Held корень — child камеры с identity transform. Item localPosition=(.09,-.19,.42), rotation identity. Рукава localPosition=(0,-.39,.32), rotation=(68,0,0); геометрия имеет собственные боковые смещения ±.15. Длительность/владение/закрытие определяет gameplay. Компонент `DevGame.S2.Content.S2UsePresentation`, сборка `DevGame.S2.Content`, `SetProgress(float normalized)` только отображает подъём → работу/наматывание или наклон питья → опускание. `ResetPose()` возвращает позу. Нет Update, времени, gameplay эффектов, инвентаря или события завершения. После отмены root должен сбросить/скрыть объект. Pose задан соответствующим prefab; при необходимости root может менять Pose.

## Проверка и ограничения

Blender 4.5.15 CLI завершил экспорт 18 OBJ и сохранил .blend; источник и журнал внутри пакета. Независимый разбор экспортов проверил наличие вершин/треугольников, все индексы, ненулевые габариты и масштаб <2 м: `export-verification.json`. Метаданные GUID созданы только для новых S2 файлов. Это проверка геометрии, не Unity импорт.

Не проверены: компиляция builder/runtime в Unity, remap материалов после импорта, сохранённые prefab, посадка/свет/масштаб/LOD/коллизии и first-person animation в фактической игре. Это T2 координатора. Руки являются простым собственным блочным визуальным образцом без скелета/скиннинга/анатомичного захвата; не выдавать за полноценные реалистичные руки. Наматывание пока условное движение целого предмета/перчаток, не физическая деформация ткани. Пальцы и ладони требуют дальнейшего художественного rig, чтобы достичь полноценного качества. Нельзя считать экспорт показом среза.

Следующий шаг: запустить только S2 builder в единственном Editor, интегрировать в S2 loop, проверить маркировку и удержание всех пяти предметов, верстак/кучу в мире, сделать версионный игровой кадр/видео. Чужих активных процессов исполнитель не оставил.

## Дополнение: profile preview и тела (GO координатора)

Runtime-only компоненты `S2CharacterPreview`, `S2AvatarCosmetics`, `S2CorpseVisuals`, utility `S2RenderClone` добавлены в `Assets/DevGame/S2/Content/Runtime/` в той же сборке `DevGame.S2.Content`. Существующие .meta/код расходников сохранены. Сцена, Editor, сервисы, микрофон, сетевые данные и тесты не запускались/не менялись.

Точный `renderTemplate`: `Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaRunV1/RunSample.prefab`, GUID `8052bbe39022b4bbd8c48fa133f5e55b`. Это modelPrefab принятого `FirstServerMaleR3`. Основание прав — `VisualSlice/Content/OwnerKolyaV1/ASSET_PASSPORT.md`: прямое подтверждение владельца 23.10.2026 «Наша/заказная модель, права есть». Автор неизвестен; новая публичная лицензия не заявляется. Source, экспорт, исходные meshes/materials/rig не перезаписываются. Новый Editor builder не требуется.

Публичный API:

- `S2CharacterPreview.Configure(GameObject renderTemplate)`, `ShowPreview(int appearance,int skinTone,int hair)`, `RenderTexture Texture {get;}`, `HidePreview()`.
- `S2AvatarCosmetics.ApplyToAvatar(GameObject visualRoot,int appearance,int skinTone,int hair)`: передавать только render model subtree, не игрока с gameplay. Повтор одинаковых значений — no-op. Входы ограничены диапазонами 0..7 / 0..7 / 0..15.
- `S2CorpseVisuals.Configure(GameObject renderTemplate)`, `Upsert(string id,Vector3 position,float yaw,int appearance,int skinTone,int hair)`, `Remove(string id)`, `Expire(string id)`, `Retain(ISet<string> ids)`, `Clear()`, `int Count`. Expire эквивалентен Remove; решение об истечении принимает серверная проекция координатора. Upsert повторного id перемещает существующее тело, изменение внешности пересоздаёт локальный visual. Сохранения/UID инвентаря компонент не создаёт.

Preview создаёт собственную additive scene без physics, слой31, origin=(17000,17000,17000), собственную RT 512×640 и disabled/manual render camera. Root обязан исключить слой31 из cullingMask всех игровых камер. Основная камера не заменяется. В клоне whitelist: только Transform/MeshFilter/MeshRenderer/SkinnedMeshRenderer с переназначенными костями; исходные MonoBehaviour, NetworkObject, Animator, collider даже временно не создаются. При Hide сцена отключается, при destroy RT и сцена освобождаются. Нейтральная поза восстановлена из bindposes, руки/ноги ориентированы явно; preview не проигрывает бег.

Skin применяется через per-slot MaterialPropertyBlock **только** к `MI_fac_20_00_a` и `MI_han_01_a_01`. Одежда, перчатки, обувь, броня не окрашиваются. На новой instance mesh только submesh маски `MI_fac_20_00_mas_01_a_02` и головного убора `MI_hea_sta_17_b_04` скрываются, чтобы видеть лицо/причёску. Восемь форм лица — собственная параметрическая деформация skin-face vertices (ширина/длина/глубина/челюсть) без изменения skeleton/Avatar/collider. Это вариации предоставленного лица, не восемь отдельных сканов. Шестнадцать собственных причёсок — процедурная геометрия cap с разными высотой/кромкой/гребнем и двумя цветовыми семьями, привязанная к jnt_head; исходные чужие волосы не требуются. Это stylized prototype, не hair cards/groom.

Corpse восстанавливает bind pose на отдельном render clone, явно укладывает конечности, BakeMesh в static render mesh, поворачивает тело лицом вверх и ставит низ bounding box на position.y+.025. Это узнаваемое статичное лежащее **prototype тело**, не ragdoll и не сохранённый animation frame. Renderer сохраняет материалы и skin PropertyBlock. Ни collider, ни сетевых/Animator компонентов, ни лута/дедлайна/сохранения внутри visual нет. Root durable id/position projection вызывает Upsert/Retain; компонент переживает respawn игрока, если root его не уничтожает вместе с avatar.

Проверка дополнения: только адресное чтение исходников, rig/material mapping и просмотр нового кода. Компиляция, Unity import/runtime, ориентация лица, cap/hairline, живой avatar cosmetic update, bake pose/ground contact, render isolation и respawn/reconnect corpse evidence **не проверены**. Исходная модель тяжёлая (~92k tris), новые corpse LOD здесь не создавались; количество тел и render budget требует игрового просмотра. Нельзя объявлять полный визуальный S2 принятым по этому коду.

## Дополнение: носимая броня S2

Собственные `source/build_equipment.py` и `source/ArmorEquipment.blend` создали ArmorVest (передняя/задняя панели, плечевые/боковые стропы, три подсумка, пряжки) и Helmet (полая двухстенная оболочка, козырёк, крепление и подбородочный ремень). Точный геометрический manifest: `Assets/DevGame/S2/Content/equipment-geometry-manifest.json`; экспортный журнал `source/export-equipment.log`. Blender4.5.15 завершился штатно. Исходники S1/заказного тела и прежний SurvivalWorkbench.blend не менялись.

`S2ContentBuilder.BuildAll` дополнен двумя ID. После его выполнения:

- `Assets/DevGame/S2/Content/Generated/ArmorVest.prefab` — LOD0/1, 3888/1866 triangles, габариты Unity XYZ 0.455×0.525×0.321 м. Глубина увеличена под наружную посадку на существующую одежду; это оболочка с подсумками, не сплошной блок.
- `Assets/DevGame/S2/Content/Generated/Helmet.prefab` — LOD0/1, 2100/1008 triangles, 0.276×0.246×0.299 м с ремнём/козырьком.

Оба prefab имеют только модели/материалы/LODGroup (.14/.025), **без collider/hitbox/gameplay script**. Лицо моделей -Z, Unity Y вверх, единицы метры. В полость жилета/шлема исходное тело не копировалось. Provenance дополнен собственным происхождением форм.

Новый render-only `DevGame.S2.Content.S2EquipmentPresentation`:

- `Configure(GameObject vest, GameObject helmet)` назначает вышеперечисленные prefab, при изменении уничтожает прежние собственные attachments.
- `Apply(GameObject avatarVisualRoot, bool vest, bool helmet)` управляет собственными детьми на rig; один manager может обслуживать несколько visual roots. `Clear()` удаляет его attachments. Для выключенных флагов созданные объекты отключаются, повторный Apply не создаёт дубликаты.
- Жилет крепится к `jnt_spine_03` (fallback `jnt_spine_02`): pivot = bone.position − anatomicalUp×0.28 м. Шлем — `jnt_head`: pivot = bone.position + anatomicalUp×0.065 м. Anatomical up берётся от visualRoot.transform.up; front определяется по semantic face mesh, в том числе по baked corpse MeshFilter. Модели разворачиваются -Z к лицу; масштабы компенсируют source rig×0.01, поэтому размеры остаются в метрах. Привязка сохраняет локальную позу при дальнейшей анимации кости.
- Attach использует render whitelist `S2RenderClone`, не Instantiate чужих скриптов. В attached модели создаётся собственный LODGroup (.12/.018), Network/Animator/collider отсутствуют.
- `S2AvatarCosmetics.SetHairCovered(bool)` скрывает/восстанавливает **только** собственный `S2 procedural hair {variant}`; исходные чужие renderer не удаляет. Состояние сохраняется при перестроении причёски. Рекомендуемый порядок root: ApplyToAvatar(cosmetics) → equipment.Apply. Helmet флаг скрывает волосы только после успешного создания собственного шлема.

Root передаёт публичные equipped flags. Компонент не изменяет Avatar, контроллер, хитбоксы, инвентарь, бронезащиту, прочность, урон или серверное состояние. Для preview/corpse root вызывает тот же API на visual root после его создания; baked body лежачая ориентация учитывается через anatomical axes.

Не проверены: Unity импорт/компиляция/сгенерированные новые prefab, реальная посадка жилета на наклонах/беге и шлема на голове, LOD, волосы под шлемом, preview/corpse API в игре. Исполнитель не запускал Unity, сервисы, тесты или микрофон. Экспорт и исходники готовы к единственному BuildAll/интеграционному просмотру координатора; визуальное качество/защита не объявлены проверенными.

## Адресный fix раннего Apply / native diagnostic

По native finding профиля: добавлен `S2AvatarCosmetics.TryApplyToAvatar(root,a,s,h) → bool`; прежний void ApplyToAvatar сохранён wrapper. Внешний событийный вызов собирает renderer list один раз, проверяет readable mesh, semantic face и jnt_head. Пустой/неподготовленный visual возвращает false без фиксации previous*. Успех фиксируется после mesh/hair; cache signature основана на renderer instance и оригинальном source mesh из originals, не на временном cosmetic instance. Update/постоянный polling не добавлен. Root выполняет one-shot после VisualCreated/LifeChanged сам.

Оба компонента косметики и preview дают public `LastDiagnostic` / `LastApplySucceeded`. Диагностика ограничена counts: renderer/readable/faceSlots/maskSlots/helmetSlots/head, число удалённых треугольников mask/helmet, hairCap. Персональных данных, ID, координат нет. Preview lastappearance cache фиксируется только при true; внешняя повторная Show может повторить неуспешную попытку.

Source audit: RunSample8052bbe… → derived OwnerKolyaRun79d04d…; isReadable уже1, importmeta SHA256 `2977d4939be5ef8132b7e174c41ee9f9e030e57b9d7519076332954f9093f393`. Исходные Unity .mat имеют m_Name строго MI_fac_20_00_a / MI_fac_20_00_mas_01_a_02 / MI_hea_sta_17_b_04. Derived importer externalObjects={} (явного сохранённого remap нет), RunSample не override materials; авторский Editor exporter переносит old.sharedMaterials перед экспортом. Поэтому фактические native slots ещё требует подтвердить диагностикой: source binary/.mat names одни runtime-remap не доказывают. Ни FBX, ни importmeta, ни prefab/scene/GUID не менялись.

Own hair0 остаётся без изменения: гладкая коричневая cap576tris, нижняя кромка head+.1285м, верхhead+.229м; нижнее лицо не закрывает. Каскоподобный верх может быть стилизацией, наблюдаемую лицевую маску этим не объяснить. Компиляция/Unity/native кадр дополнения не проверены исполнителем; нужны bounded diagnostics и повторный native профиль root.

## Установленная причина пустого лица / собственная голова

Native r10, открытый Profile и отдельный F12: readable1/faceSlots1/maskSlots1/helmetSlots1, maskRemoved23184/helmetRemoved8934/hairCap1; имена соответствуют semantic contract. Ранний pending renderers0 относится к owner без world visual, а не preview. Кадр `docs/slices/S2/evidence/profile-r10-before.png` показывает пустое лицо и каскоподобные волосы. Адресный read-only разбор FBX установил: mask содержит геометрию головы, semantic face — в основном шею; скрытие mask оставляет пустоту. Lifecycle/polling без причины не добавлены.

В S2AvatarCosmetics создана собственная человеческая голова с чертами лица, костной привязкой и прежними вариантами appearance/skin/hair. Материалы матовые; hairline поднята над бровями. Источники/GUID/meta/сцены не менялись. Происхождение записано в assets-source/s2/survival-workbench/PROVENANCE.md. Source inspection выполнен; native кадр новой головы пока не проверен. Root собирает mac-r15, автор scope отпустил.
