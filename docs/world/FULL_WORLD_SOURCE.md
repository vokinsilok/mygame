> Справочный материал прежнего прототипа. Ссылки на удалённые исторические проверки сняты; действующие требования — ТЗ 1.0.

# MAP-006 — перенос всех исходных высот

22.10.2026. Компонент: исследовательские геоданные Unity расширения RP-Зона; GAME-015, TASK-MAP-006. Backend/server_id=N/A: это offline terrain pipeline, без изменения доменных API или симуляции. Статус этой части: реализован экспорт и выполнен source audit; независимые Unity QA/review и визуальная приёмка учитываются отдельно куратором.

## Источник и координаты

Повторно используется сохранённый `work/map-inspection/wrp-heights.npy`,2048×2048 little-endian float32,4194304узла, шаг10м. WRP повторно не декодировался, исходник не изменялся. SHA-256 NPY: `3492541b2776bc92df14e694c8b8558c6a8e26189d2001f53e62aa66caf47d26`; SHA-256 полезных row-major float32: `cb200529b085ff44996c96e286456879c78872673f8e7ed72c8be027d3d0729c`. История исследования и ограничения — [MAP_GEOMETRY.md](MAP_GEOMETRY.md), [MAP_ARCHIVE_INSPECTION.md](MAP_ARCHIVE_INSPECTION.md).

Строка=Z, столбец=X; Unity X=sourceX−13000, Z=sourceZ−2500. Y — абсолютная исходная высота без нормализации, сглаживания и поправок. Минимум/максимум Y:−236,99000549316406/113,51000213623047м. Номинальный размер20480м, последний имеющийся узел20470м. Фактическая поверхность X/Z0..20470м, Unity X−13000..7470/Z−2500..17970м, площадь проекции419,0209км². Дополнительной полосы до20480м нет.

Согласованный план MAP-003-v1 не менялся: [v01-plan-v1.json](artifacts/v01-plan-v1.json), SHA-256 `f07d1471240895b8879deef75b53928d6cda256fca4ddc6a51bf0ed5c4f37cd0`. Его маршруты/зоны/boundary/spawn остаются ограниченными V0.1; полный рельеф не объявляет весь мир обустроенным. Исходная карта предоставлена для исследования; права production-переиспользования требуют подтверждения. Перенос высот не включает модели, текстуры, воду и остальные ассеты DayZ.

## Экспорт и совместимость

`tools/world/export_blockout.py --extent full` записал в текущий `Assets/Extensions/Zone/Blockout/Data` каталог `MAP-006-v1`:41×41=1681tiles. Шаг начала tile500м; каждая строка/столбец берутся прямым срезом NPY. Обычный tile51×51, последний столбец48×51, последняя строка51×48, угол48×48; неполные оси имеют470м. DTO читает `heightColumns`/`heightRows`; глобальные `heightResolution=51`, `chunkSize=500` остаются прежними. Отсутствующее/нулевое поле размера означает fallback51 для старых полных tiles.

| Показатель | Source audit |
|---|---:|
|Tiles|1681|
|Mesh vertices с общими краями|4359744|
|Треугольники по решётке|8380418|
|Уникальные исходные узлы|4194304/4194304|
|Пропущенные узлы|0|
|Побитовые float32 несовпадения|0|
|Максимальная ошибка высоты|0м|
|Парные стыки/пары узлов|3280/167040|
|Максимальный зазор стыка|0м|

Экспорт последовательный, без multiprocessing/новых зависимостей. Bytes готовы до атомарной публикации JSON-каталога последним. Имена `Chunk_xN_zN`/`tile_xN_zN.bytes` сохраняются. Перед перезаписью сохранён [baseline](../../work/map006-source/v01-baseline.json):100 прежних bytes и102 существующих meta. Все202 SHA-256 после full export совпали; GUID не перезаписаны. Предыдущие V0.1 JSON сохранены в [prior-v01](../../work/map006-source/prior-v01/blockout-world.json); старые кадры и QA evidence не менялись.

Default `--extent v01` сохраняет прежние100tiles и размер51²; совместимость bytes проверена в отдельных временных каталогах. При запуске default над full Data JSON снова выберет только V0.1, поэтому для такой регрессии нужен отдельный `--output`. Прежние файлы экспортер не удаляет.

## Проверки и передача

Использован уже имеющийся Python runtime с numpy:

```sh
/Users/vokinsilok/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/bin/python3 -m unittest discover -s tools/world -v
/Users/vokinsilok/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/bin/python3 tools/world/export_blockout.py --extent full
/Users/vokinsilok/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/bin/python3 work/map006-source/audit_source.py
```

23unit tests passed: прежние проверки V0.1 сохранены; добавлены полная асимметричная synthetic поверхность, оба неполных края/угол, растяжение470→500м, изменённый/потерянный последний узел, неверные размеры/числа вершин и выдуманная внешняя полоса. [Лог тестов](../../work/map006-source/tests.log). [Source audit](../../work/map006-source/source-audit.json) независимо читает все exported bytes и сравнивает их битовое представление с исходными срезами, считает покрытие и стыки без функций exporter. [Export report](../../work/map006-source/export-report.json) содержит provenance и SHA каждого tile. [Версия файлов](../../work/map006-source/implementation-sha256.json) фиксируется SHA-256, поскольку Git в каталоге отсутствует. Новый validator также повторно сверил сохранённый реальный MAP-005 snapshot в default-режиме:100tiles/260100вершин/180стыков, passed, max errors0м; [отчёт регрессии](../../work/map006-source/v01-snapshot-regression.json). Это сверка прежнего snapshot, а не новый запуск игры.

`verify_terrain.py` независимо сверяет реальные mesh-вершины, включая полное уникальное покрытие и167040пар стыков. Команда для QA после получения настоящего Unity snapshot:

```sh
/Users/vokinsilok/.cache/codex-runtimes/codex-primary-runtime/dependencies/python/bin/python3 tools/world/verify_terrain.py --extent full --manifest work/qa-map006/unity-terrain-manifest.json --output work/qa-map006/terrain-validation.json
```

Проверки этой части не подтверждают Unity import/mesh/collider, реальное движение, streaming, сборки, производительность или художественную готовность. Здесь Unity не запускался и snapshot не подменялся экспортными bytes. Следующий шаг — независимые Unity snapshot/PlayMode/build/startup проверки и показ полного рельефа владельцу по карточке MAP-006; ранее согласованные технические основания остаются техническими.
