# S3 — исправление зазора шеи, additive v2

03.11.2026. Main лично обнаружил в actual Mac34 просвет между головой и воротником на bare/helmet кадрах. Первые 10 игровых кадров и FAIL-попытки сохранены; четыре новых held-представления в них просмотрены, этот пакет их не меняет.

Пакет готов к применению Root: PROMOTION.json — 27 существующих файлов, 20644174 байта. Все585 активных source inputs Mac34 exact перед упаковкой. Active проект и сохранения Main не изменял. Все32 protected inputs, включая27 .meta, сцену, runtime-код и fittedhelmet, остаются прежними. Пользоваться beforeSHA/afterSHA; .meta не копировать. delivery-v1 не изменён.

Production-v5 добавляет нижнюю боковину шеи от −.02694 до −.100m. Старые позиции, UV/R и pivot не перемещены; лицо/череп/волосы/подгонка шлема сохранены. Все3LOD и8hair-shapes получают ту же продлённую шею. Triangle counts:19676/9108/3540. Замкнутость и FBX readback подтверждены; малая normal-roundtrip delta описана в source proof. Новый участок UV упрощён спокойным skin patch и должен окончательно оцениваться в runtime.

Дельта:24 Head_LOD mesh assets,2 head materials и только LOD center/size в Male.prefab (PREFAB.patch). В v5 FBX порядок submesh изменился:skin0 (19392tri вLOD0), cap1 (284tri); материалы сопоставлены ему в CONFIG.json. Материалы головы не используются FP. Генератор также пересериализовал5held-prefab в изолированной копии; они намеренно не включены в поставку. Их активные версии и source/runtime остаются exact, что позволяет сохранить проверку4held Mac34.

Проверено Main: Unity import/compilation exit0, MetalEditor review completed/errors0. Лично просмотрены front/side bare+helmet из editor-review-20261103-064654-205; шея закрывает стык на bindpose. Неверная промежуточная раскладка материалов сохранена как история, она не поставляется. Editor-проверка не доказывает runtime посадку; native v2 pending.

Все процессы Main/специалистов завершены. Root получает тяжёлое окно: тот же review → guardedapply → новый согласованный candidate → короткий addressed bare/helmet/front/side и restore/cleanup. Не повторять старые функциональные suites/медицину/бой/покупки. Для единого показа допустим один дополнительный обычный MedkitHands NoUse кадр с новыми головой/шеей в том же candidate, затем Rifle restore; это фото, не повтор четырёх функциональных проверок. После человеческого просмотра кадра решается visualGO. Сохранения/границы текущего T3 — CURRENT.md.
