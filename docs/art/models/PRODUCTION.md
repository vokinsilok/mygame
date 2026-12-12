# Производство моделей — текущее состояние

23.10.2026. Чат «Модели: создание и доработка», implement, environment/materials-vfx. Компонент: source art первого серверного проекта; backend/server_id N/A. Текущая задача V01-ART-LOCKER-001, GAME-012 / VIS-002/003. После передачи — stop/idle.

## Принятое направление и отдельная производная

Владелец принял направление `personal-locker-v1/sample-v2`: «Принять направление этого шкафа». Root сохранил решение в VISUAL_APPROVAL_LOG.md; manifest оригинала SHA256 `1627e21893b7dc8cba1b50a2a0540a09522ee54e66bf314b43d4417ac998813a`. Оригинал не менялся. Одобрение относится к конструкции/зелёно-серому цвету/износу одного шкафа, не к финальному игровому виду или линейке.

Новый пакет: `assets-source/model-production/personal-locker-game-v1/`; главный документ `HANDOFF.md`. Source `source/PersonalLocker_game_v1.blend`, render FBX `export/PersonalLocker_game_v1.fbx`, отдельный physics proposal FBX, внешние PNG, MATERIAL_BINDING.json / COLLISION_PROPOSALS.json / PASSPORT.md / MANIFEST.json. Сохранены 130 редактируемых исходных деталей отдельно от сгруппированных LOD; original sample immutable.

| LOD | Triangles | Render mesh | Непустые material submeshes |
|---|---:|---:|---:|
| 0 | 30 414 | 2 | 8 (4+4) |
| 1 | 5 940 | 2 | 8 (4+4) |
| 2 | 2 620 | 2 | 8 (4+4) |

Количество mesh не равно draw calls; runtime draw/pass измеряет Unity-интегратор. 13 box volumes скрыты/non-render в source, экспортированы отдельно, центральная полость не заполнена. Предложения коллизий не приняты как Unity physics.

## Факты проверки и просмотр

Blender4.5.15 portable, background без GUI/autoexec, максимум3CPU. Исходные четыре PNG побайтно сохранены; внешних ресурсов/покупок/установок нет. Все units/geometry/UV/normals/slots/hierarchy шести render-mesh проверены фактическим обратным FBX-импортом; максимальная ошибка vertex 3,21e-7 м, UV0, minimum normal dot0,999997. Проверены pivot/-105° open, centers/sizes13box и контрольная свободная точка полости. PBR восстановлен из публичного JSON/PNG; перенос произвольного shader через FBX не обещается.

Во время проверки найдены нулевые normals вырожденных bevel-треугольников. Удалены только в новой производной:950triLOD0/496triLOD1 с площадью<1e-14м²; сохранены nonzero normals/UV видимых поверхностей. Предварительные неудачные logs/precleanup source/кадры сохранены в `work/model-production/locker-game-v1/`. Не заменены ослаблением нормального теста. Изначальный округлённый corner hash исправлен на числовое сопоставление с явно заданным допуском1e-5.

После очистки просмотрены все итоговые реальные кадры: `lod0_closed/open`, `fbx_lod0_closed/open`, `lod0_distance_3m`, пары `lod1_distance_8m`/`lod0_reference_at_8m` и `lod2_distance_20m`/`lod0_reference_at_20m`. Свет/камера/настройки каждой пары фиксированы в `checks/CAPTURES.json`; reference approved сравнивается тем же ортостендом. Дистанции диагностические, не готовые Unity LOD-пороги. Авторское наблюдение не является независимым review.

Время нового этапа: проверка входа с02:10МСК, первая подготовка+7кадров89,13с; диагностика/очистка и успешный roundtrip около02:13–02:15; повторные финальные кадры81,83с, паспорт/сбор фактов до freeze около02:18. Задержка — проверка bevel-degenerate и честное восстановление PBR после FBX; бесконечное R&D не выполнялось. Предыдущая история образца сохранена в `work/model-production/locker-game-v1/PRODUCTION_before_game_handoff.md`.

## Следующий шаг и ограничения

Пакет source/export подготовлен и фиксирован manifest; independent review-pending. Куратору: назначить Unity-интегратора на этот снимок, затем независимый review/QA и итоговый owner-показ. Непроверено: Unity import/shader/physics/LOD transitions/draw/pass/GPU/CPU/VRAM, оба тела/terrain/nav/gameplay storage. Unity/Editor/MCP/GUI/runtime/backend не запускались; client/dedicated builds неприменимы source-only этапу без кода. Массовую линейку не делаю, другим чатам не писал, делегации нет. Фоновые процессы этого этапа завершены.
