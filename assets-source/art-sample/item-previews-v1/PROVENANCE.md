# Предметные превью v1 — происхождение

30.10.2026. Производные изображения существующих моделей DevGame. Новые модели, текстуры, AI-изображения и атлас согласования здесь не создавались. Исходные модели, материалы, сцены, `.meta`, GUID и сохранения не изменены.

Семь моделей Food, Water, Bandage, Medkit, RepairKit, ArmorVest, Helmet прочитаны из `apps/unity/DevGame/Assets/DevGame/S2/Content/Models/*_LOD0.obj` с исходными MTL. В рендере используются реальные цвета, metallic и smoothness одноимённых Unity-материалов из `Models/Materials/`. Константы Standard перенесены в Principled BSDF как BaseColor, Metallic, Roughness=1−Glossiness; новых поверхностей/деталей нет. Внешний вид зависит также от освещения студии и AgX, поэтому не заявляется пиксельная идентичность игровому shader.

Происхождение S2 — собственная процедурная геометрия/плоские материалы команды DevGame, 28.10.2026. Канонический паспорт: `assets-source/s2/survival-workbench/PROVENANCE.md`; редактируемые оригиналы: `source/SurvivalWorkbench.blend` и `source/ArmorEquipment.blend` рядом с ним. Это существующий упрощённый контент, **не новый финальный реалистичный предметный арт**. Еда взята из текущего Food9, её модель/owner source не заменялись.

M700 — настоящие mesh `M700_Rifle_LOD0` и `M700_ReceiverRail` из `assets-source/art-sample/realism-yard-v1/first-person-v4/source/realism-fp-v4.blend`. Сохранены их UV, реальная геометрия и source shader `FP_M700` с BaseColor/Normal/MetallicSmoothness/AO. Взята нейтральная поза закрытого затвора; руки, FP-камера и новый optic не входят в превью. Автор исходной винтовки — **Stein Games**, **Free Sniper Rifle M700 CC0**, **CC0 1.0**. Точная лицензия и происхождение уже сохранены в `assets-source/art-sample/realism-yard-v1/vendor/stein-m700/extracted/license.txt` и `PROVENANCE.md`. Их SHA включены в SOURCE_SHA256.json. Производное изображение сохраняет это происхождение, лицензия не расширяется на остальной проект.

Ammo308/template32: отдельной модели патрона в назначенных S2 Models/Generated и source v4 не найдено. В source v4 четыре mesh: две руки, винтовка, rail. Изображение не создавалось, в ICONS.json статус `missing_source` и `png: null`. Остальные не перечисленные шаблоны тоже не получают чужую картинку как fallback.

Постановка превью: Blender4.5.15LTS, CyclesCPU,2потока,32samples,512×512RGBA8, прозрачный фон, ортографическая камера. Настоящая тень shadow catcher ограничена мягкой овальной маской в compositor, чтобы не давать серую дымку на всю ячейку. ObjectIndex с3pxзащитой сохраняет полный силуэт предмета и его сглаженный край; маска влияет только на внешнюю тень. Изменён только масштаб/ракурс офлайн представления. `SOURCE_SHA256.json` фиксирует прочитанные входы, `SHA256SUMS` — готовые файлы комплекта. `RENDER_REPORT.json` содержит камеру, число вершин/полигонов и проекцию силуэта.

Статус: source PNG готовы. Не импортировано исполнителем в Unity, не проверено в игре и не принято владельцем как отдельный финальный предметный арт.
