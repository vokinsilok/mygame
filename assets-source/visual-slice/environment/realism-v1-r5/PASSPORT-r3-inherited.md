# REALISM-ENV-001-v1-r3 — паспорт эталона качества

22.10.2026. Статус: **stable-author-export / awaiting-owner / independent-review-pending / Unity-not-verified**. Один фасадный узел3×3м с окном/цоколем/водостоком и одно близкое ведро, плюс контекстная площадка. Компонент Zone/sample, backend N/A, server_id N/A на производстве. Исходный ENVIRONMENT-KIT-1.0.0 не менялся и не является одобренным финальным art. Этот образец не разрешает тиражирование домов/оформление всей карты.

Основной редактируемый исходник: `source/REALISM-ENV-001_r3.blend`, реальные mesh/UV/material nodes/освещение/камера, пути изображений относительные. Рецепт воспроизведения: `source/create_realism.py` → `source/finalize_realism_r2.py` → `source/finalize_realism_r3.py`, Blender4.5.15, background, максимум4threads. Эти команды применять только в новой копии/следующей версии: текущий frozen-пакет не перегенерировать. Прежние r1/r2.blend, export/r1(root)/r2 и показанные PNG сохранены как промежуточные доказательства; импортировать по handoff только **export/r3**.

Экспорт: `Facade_Window_3m.obj`18552 triangles/71 mesh parts; `Bucket_32cm.obj`5484 triangles/7 частей; `Context_Ground.obj`8638 triangles/2 части. В сумме32674 triangles. Это геометрический proof, не профилированный игровой prefab. Точные bounds/UV/normal/material slots — `geometry-r3.json`. OBJ содержит UV0 и normals; MTL и `materials-r2.json` задают материалы. Стекло/дерево/бетон/крепёж/коррозия разделены по назначению. Никакого нового runtime importer/package/API нет.

Единицы — метры; Blender-source +Z вверх, фасад к−Y. OBJ экспортирован +Y вверх, фасад смотрит к+Z, front=positiveZ. Все части находятся в общей локальной системе: origin `(0,0,0)` — центр фасада на уровне основания; собирать их вместе с нулевой трансформацией. Ведро не центрировано как отдельный gameplay prop: его локальный центр основания≈`(−0.99,0.012,+0.49)` в OBJ, поскольку оно уже стоит на площадке. При отдельном prefab потребуется явный wrapper offset; не менять scale для компенсации pivot. Тело ведра≈320мм высотой; общий bounds с ручкой≈356×562×310мм. Фасадная плоскость3м, толщина320мм, реальный сквозной проём1,32×1,54м; за окном только неглубокая тёмная полость, не игровой интерьер.

Конструкция: отдельные фиксированные рамы/створки/переплёты, замазка9мм, стекло3мм, навесы/ручка/крепёж, откосы, наклонный подоконник с капельником, цоколь и водосток90мм с открытым срезом/толщиной1мм/хомутами. Фаски дерева1,5мм, штукатурки2мм, цоколя4мм. Ведро тонкостенное, с закатанным ободком/проволочной ручкой/заклёпками/локальными эксплуатационными вмятинами. Неудачный прямоугольный bare-metal скол r2 убран в r3; это не новая механика повреждений.

## Источники и права

Геометрия/UV/сборка/маска увлажнения/производные карты созданы автором DevGame в рамках поручения. **Фотосканированные фактуры не объявляются собственным сканированием.** Оригинальные vendor-файлы не редактировались; наши PNG/атлас/адаптации хранятся отдельно. Все указанные ресурсы Poly Haven — CC0-1.0 по сохранённым первичным условиям. Платные инструменты/аккаунты, извлечённые DayZ/Tarkov-модели/текстуры и неизвестные third-party packs не использовались.

| ID / первичная страница | Автор vendor metadata | Применение |
|---|---|---|
| [plastered_wall_02](https://polyhaven.com/a/plastered_wall_02) | Charlotte Baglioni — All | Основная штукатурка, tile2,23м |
| [worn_plaster_wall](https://polyhaven.com/a/worn_plaster_wall) | Dimitrios Savva — All | Локальное старение нижней части фасада, tile1,8м |
| [concrete_wall_004](https://polyhaven.com/a/concrete_wall_004) | Dario Barresi — Processing; Charlotte Baglioni — Photography | Цоколь/подоконник/площадка, tile2м, авторский tint |
| [wood_planks_grey](https://polyhaven.com/a/wood_planks_grey) | Rob Tuytel — All | Старое дерево рам, tile1,5м, UV внутри одной доски |
| [rusty_metal_02](https://polyhaven.com/a/rusty_metal_02) | Rob Tuytel — All | Окрашенный металл/оксид, tile1м; у ведра отдельные адаптированные color/roughness |
| [brown_mud_leaves_01](https://polyhaven.com/a/brown_mud_leaves_01) | Rob Tuytel — All | Только contextual ground texture, tile1,3м; **не игровая растительность** |
| [kloofendal_48d_partly_cloudy](https://polyhaven.com/a/kloofendal_48d_partly_cloudy) | Greg Zaal — All | Только контрольный HDRI2K/свет/отражения; не новая карта/не игровой контент ландшафта |

Для каждого ресурса page/ID/authors/license snapshot/SHA256 и точные URL/MD5/SHA256 скачанных карт записаны в `vendor/resource-provenance.json`. Сохранены metadata/files JSON и snapshots: [Poly Haven license](vendor/licenses/PolyHaven-license-2026-10-22.html), [API ToS](vendor/licenses/PolyHaven-API-ToS-2026-10-22.md), [API page](vendor/licenses/PolyHaven-our-api-2026-10-22.html), [CC0 legalcode](vendor/licenses/CC0-1.0-legalcode-2026-10-22.html). Прочитанная ToS разрешает бесплатный коммерческий доступ, требует свой User-Agent/acceptable use и credit при live API в продукте. Здесь только offline-загрузка: `DevGame-Realism-Env001-OfflineAuthoring/1.0`, последовательные запросы/паузы/ограниченные timeout/max1retry, без live API в runtime. **Powered by Poly Haven** — указание происхождения, не endorsement.

Tarkov изучался по первичным опубликованным кадрам автора света/setdressing и официальному Battlestate trailer; ссылки/наблюдения/границы в `source/ART_BRIEF.md`. Исследовательские картинки находятся только в work/, не в нашем asset-пакете и не в текстурах/экспорте. Право использовать Tarkov assets из этого не выводилось. Portable Blender/checksum/codesign/notarization ранее фактически проверил отдельный character-производитель, куратор получил его отчёт и разрешил этот binary; environment-автор не выдаёт это за собственное независимое approval.

## PBR и импорт

49 реальных PNG: vendor-derived2K каналы,4K фасадный PBR-атлас, производные карты ведра и13 готовых MetallicSmoothness. 4K атлас собирает2K исходные фотофактуры с метрическим масштабом/локальной маской; не обещает исходную частоту4K скана. Контрольный свет/contact shadows не запекались в albedo. Исходные photographic AO отдельно; у грунта небольшой реальный mesh displacement. Увлажнение снизу — статическая художественная маска, не работающая погодная система.

Полный Standard/Builtin binding: `source/STANDARD_BINDING.md` и `materials-r2.json`. BaseColor sRGB; Normal OpenGL+Y/NormalMap, tangent strength по registry; AO/MetallicSmoothness без sRGB; **metallic R, smoothness A=1−roughness**, G/B0. Готовые PNG проверены побайтно относительно roughness (допуск1/255). Диэлектрики metallic0, окрашенный оксид0.02, bare steel0.83. UV0 уже содержит метрический масштаб; `_MainTex_ST` не умножать на tile_m повторно. UV2/LOD/collision/lightmap/бюджеты draw calls/VRAM пока не подготовлены: это один proof качества.

Glass в Cycles использует transmission1/IOR1.52; Standard Transparent mode3/alpha0.24 — заявленная приближённая целевая привязка, нуждается в реальном Unity-просмотре. MTL не заменяет JSON-параметры полного PBR. Не обещать автоматическое совпадение Cycles/Standard или готовую игровую прозрачность/сортировку.

## Проверки и границы

Фактически выполнены: создание .blend/mesh/UV/PBR, три исходных ракурса, отдельные r2/r3; реальный штатный Blender OBJ import всех трёх final exports, явный binding к material registry, рендер r3 **по этим импортированным мешам**. Автор отдельно разобрал actual OBJ: indices/finite/UV/unit normals/nondegenerate triangles/material refs; реально декодировал49 PNG; сверил31 оригинальный vendor map по MD5+SHA256 и13 packed Standard maps. Ошибок в final r3 проверках нет. У первого строгого r2 checker было ложное замечание к обычному4-decimal округлению Blender vn (~0.00015 для length²), оно не являлось visual defect; r3 лишь нормализует/пишет эти vn с8знаками, не заявляя визуального улучшения.

Preview: `previews/REALISM-ENV-001_close_r2.png` — неизменившийся фасадный close; `previews/REALISM-ENV-001_prop_r3.png` и `...mid_r3.png` — финальный пропс/сборка после actual OBJ import. r1/r2 показанные PNG не удалены. Один и тот же HDRI/fill/exposure0, без DOF/тумана/compositor/filmgrain; r3 прозрачный фон убирает фотографический пейзаж из кадра, сохраняя свет/отражения. Source48samples r1/r2, actual-import r3 —32samples,1800×1500; это авторский Blender-просмотр, **не Unity-proof**.

Ограничения: отсутствуют игровой интерьер/открывание окна/физика ведра/LOD/collider/бюджеты и интеграция в игровую карту; грунт с напечатанной фоторастительностью только контекст. Металлический износ/вмятины — первый статический вариант; дальнейшее направление определяет владелец. Не выполнены Unity/client/dedicated builds/игровой масштаб и материалы/проходы/прозрачность/CPU/GPU/VRAM/независимое review/QA. Backend-тесты этому статическому proof неприменимы. Следующий владелец — root назначает review/Unity import и показывает владельцу; статус awaiting-owner до явного решения.
