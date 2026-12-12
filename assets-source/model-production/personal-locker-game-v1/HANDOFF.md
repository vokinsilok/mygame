# V01-ART-LOCKER-001 — stable source handoff

23.10.2026 МСК. Авторская подготовка игровой производной `PersonalLocker_Game_v1`; source art первого серверного проекта, backend/server_id N/A. Implement, профили environment/materials-vfx. Пакет предназначен куратору и следующему Unity-владельцу. Статус: source/export prepared, review-pending; не Unity-ready acceptance и не завершение GAME-012.

## Вход и неизменность оригинала

Направление `sample-v2` принято владельцем по `docs/art/VISUAL_APPROVAL_LOG.md`. Его manifest SHA256 `1627e21893b7dc8cba1b50a2a0540a09522ee54e66bf314b43d4417ac998813a`. Оригинальные source/export/captures не изменялись; контрольная проверка исходного manifest выполняется при freeze. Внешние ресурсы/покупки/установки отсутствуют. Все четыре PNG скопированы побайтно; конструкция, UV и материалы сохранены. Массовая линейка не создавалась.

## Передаваемый результат

- Редактируемый `source/PersonalLocker_game_v1.blend`: исходные 130 деталей и отдельно сгруппированные LOD/коллизии, по умолчанию LOD0. PNG packed в source и отдельно лежат в textures.
- `export/PersonalLocker_game_v1.fbx`: 2 render mesh на активный LOD, 6 mesh суммарно, root и общий Door_Pivot. Студия, исходные детали и коллизии исключены.
- `export/PersonalLocker_collision_v1.fbx` + `COLLISION_PROPOSALS.json`: 13 отдельных box volumes, в том числе отдельная дверь с pivot. Центральная полость свободна; визуальные 2-мм листы для предложения physics утолщены до 12 мм, дверной box 27 мм. Это ещё не Unity Collider-компоненты.
- `MATERIAL_BINDING.json`: точные slots для каждого mesh, все константы и PNG-каналы. Нет требования нового glTF-пакета/зависимости.
- `PASSPORT.md`, `checks/BUILD_COUNTS.json`, `GEOMETRY_CLEANUP.json`, `ROUNDTRIP.json`, `CAPTURES.json`, `MANIFEST.json`: границы, результаты, hashes и настройки просмотра.

| LOD | Корпус tri | Дверь tri | Всего tri | mesh | material slots |
|---|---:|---:|---:|---:|---:|
| 0 | 8 840 | 21 574 | 30 414 | 2 | 8 |
| 1 | 2 144 | 3 796 | 5 940 | 2 | 8 |
| 2 | 792 | 1 828 | 2 620 | 2 | 8 |

Сравнительно с approved sample: вместо 130 отдельных mesh — два на активный LOD. До 8 material submissions — структурная оценка, не измеренные draw calls Unity. Существующие материалы не запекались в новый атлас ради сохранения вида. LOD1/2 упрощены конструктивно, не только процентом decimation; отверстия, силуэт, полки, ручка, петли и номер сохранены.

## Проверки автора и исправления

Blender 4.5.15 LTS portable, background без GUI/autoexec, CPU threads=3; Cycles 32 samples, seed0, AgX, 1100². Scripts находятся в `work/model-production/locker-game-v1/`.

1. `prepare_game.py`: копия accepted source/PNG, grouping, три LOD, отдельные коллизии, FBX/JSON/редактируемый source. Первая подготовка с семью рендерами заняла 89,13 с. Исходная карта/форма не генерировались заново.
2. Первая проверка использовала округлённый hash position/UV и дала 34 несовпадения на float-границе. Она заменена числовым corner-сопоставлением с явно заданным допуском 1e-5. Неудачный лог сохранён `roundtrip_attempt01.log`.
3. Числовая проверка выявила реальные нулевые normals на вырожденных bevel-треугольниках. `normals_diagnostic.log` и `roundtrip_attempt02.log` сохранены. `clean_degenerate.py` удалил 950 нулевых треугольников LOD0 и 496 LOD1 (площадь <1e-14 м²), сохранил UV/nonzero corner normals оставшихся граней. LOD2 не нуждался в очистке. Никакие принятые source-файлы не правились. Precleanup blend/кадры сохранены в work, не входят в stable package.
4. `verify_roundtrip.py`: фактический новый FBX import в свежий Blender-процесс. Все шесть mesh/counts/parents/slots, мировые vertices/метры, UV corner mapping, normals прошли. Максимальная ошибка мирового vertex 3,21e-7 м, UV error 0, min normal dot 0,999997. Pivot и движение правого края при -105° прошли. Все 13 collision box centers/sizes прошли, центральная контрольная точка полости не занята. PNG byte-identical с accepted sample. Результат `checks/ROUNDTRIP.json`.
5. PBR после FBX намеренно восстановлен из MATERIAL_BINDING.json + внешних PNG: raw FBX importer видит image nodes, но произвольный shader не объявляется надёжно перенесённым. Просмотрены реальные `fbx_lod0_closed.png` и `fbx_lod0_open.png`.
6. `capture_final.py`: после очистки повторены исходные closed/open и distance-пары, неизменный свет/камера в каждой паре. Для LOD0 — 3 м, LOD1 — 8 м и LOD0 reference на 8 м, LOD2 — 20 м и LOD0 reference на 20 м. Это camera-to-target расстояния, 50mm/sensor36. Орто closed/open сопоставимы с accepted sample. Статистика RGB — вспомогательная, не художественный verdict. Итоговые просмотренные кадры фиксируются в PRODUCTION.md.

Воспроизведение: использовать бинарник `work/tools/blender-visual/Blender.app/Contents/MacOS/Blender` с `--background --factory-startup --disable-autoexec --threads 3 --python-exit-code 1 --python <script>`. Для повторного получения производной порядок prepare_game → clean_degenerate → verify_roundtrip → capture_final. Не запускать prepare_game поверх последующих ручных правок. Авторские проверки не заменяют независимый QA.

## Что должен сделать интегратор

Взять только manifest-снимок. Импортировать render FBX с исходными normals/tangents и проверить 0,60×0,54×1,85 м / axis conversion. Воссоздать PBR по JSON, roughness инвертировать для smoothness, normal импортировать как tangent normal и проверить +Y на фактическом shader. Не считать сырой FBX-материал эталоном.

Создать LODGroup по двум mesh каждого уровня, не показывать все LOD сразу; пороги 3/8/20 м здесь диагностические и не являются согласованными игровыми порогами. Связать все три Door mesh и COL_Door с одним шарниром, не копировать неверно локальную Blender Z в Unity. Создать BoxCollider из proposals, проверить контакт/continuous sweep/проходы/terrain/nav/оба тела/дверь по области задачи. Нужны отдельный Unity-view, измерения, независимый review/QA и итоговый показ владельцу. Персонажная механика, gameplay storage и UI не менялись.

## Ограничения и следующий владелец

Unity/Editor/MCP/GUI/runtime/backend не запускались; сборки client/dedicated неприменимы source-only подготовке без кода. Не проверены Unity shader/physics/LOD-переходы/LOD open transition, GPU/CPU/VRAM/draw calls, lightmap UV, постановка рядом с обоими персонажами, gameplay-взаимодействие. Коллизии — предложенные volumes, не физическая приёмка. Независимый reviewer/QA и финальная визуальная приёмка pending. Новое одобрение направления не запрашивается для технической упаковки; окончательный Unity-вид показывается позже по назначению куратора.

Следующая операция принадлежит куратору: назначить Unity-интегратора и независимую проверку точного manifest. После stable handoff этот чат stop/idle; других специалистов/чатов не запускал и сообщений им не отправлял.

Финальный проход кадров после очистки — 81,83 с. Автор просмотрел все 9 итоговых PNG: LOD0 closed/open, обе FBX-reimport poses, LOD0 на 3 м, LOD1 и reference на 8 м, LOD2 и reference на 20 м. На выбранных дистанциях силуэт/полки/фасад сохраняют читаемость; отличие в бликах фасок не объявляется незаметным при всех FOV/дистанциях. Для approved-vs-LOD0 closed доля пикселей с разницей любого RGB-канала >0,01 составила около 0,0332% всего кадра; это вспомогательная справка, не доказательство owner acceptance.

`checks/SOURCE_INSPECTION.json` подтверждает non-render всех 13 box-мешей и editable-копии, видимы только два LOD0 mesh. Непустых material submeshes ровно 4 у корпуса и 4 у двери на каждом LOD; counts/распределение triangles по материалам находятся в BUILD_COUNTS.json. Это не 2 draw call: runtime draw/pass должен измерить Unity-интегратор. После freeze процессов Blender этого пакета не оставлено.
