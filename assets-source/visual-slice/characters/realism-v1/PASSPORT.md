# REALISM-CHAR-001 — первый статичный анатомический эталон

22.10.2026. Режим implement, визуальное направление DevGame; component neutral client/core character reference, backend N/A, server_id N/A для исходников. Требования GAME-002, ТЗ §24/32, назначение REALISM-CHAR-001. v1/v2 прежнего генератора отклонены владельцем и не изменены. Этот пакет не является их художественной приёмкой и не является готовым игровым аватаром.

## Происхождение и вклад

Использован официальный MPFB 2.0.18 в Blender 4.5.15 LTS arm64. Архив расширения SHA-256 `c075b3e9b94b8e5556a5f03f4653602d02ea306de08126e8f55ed6dee28a2dad` совпал с опубликованным hash Blender Extensions; minimum Blender 4.2. Проверены README/manifest/license до запуска. Установка штатным extension install-file только в `work/tools/human-realism/profile` через BLENDER_USER_RESOURCES. Глобальные плагины/аккаунты/платные сервисы не использованы; MakeHuman autodiscovery/socket и online access выключены.

MPFB code — GPL-3.0-or-later, graphical core assets/output — CC0 1.0. Полные тексты и исходная политика — `licenses/`; оригинальные заголовки/файлы выбранных ассетов — `source-assets/`. Официальная политика: https://static.makehumancommunity.org/about/license.html и versioned LICENSE https://github.com/makehumancommunity/mpfb2/blob/v2.0.18/LICENSE.md . Код MPFB не включается в игровой runtime.

Core System Assets получены с официальных files2/files.makehumancommunity.org; наблюдённый SHA-256 целого архива `b542127a8e25547c7c29c19f2d1d2adb9a664c80396ecd694095dbc8028a0107`; все zip CRC проверены. Для этого pack не найден опубликованный checksum: наблюдённый hash не выдаётся за независимую подпись. Официальная таблица https://static.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html перечисляет использованные middleage_caucasian_male, high-poly/brown eyes, eyebrow009, short01, male_casualsuit05 как CC0; в соответствующих mhmat/mhclo есть явный CC0 release header. Другие packs не загружались. Ранние young skin/eyelashes были пробами; финальный shader использует middleage skin, eyebrow009 и без отдельного длинного eyelash mesh.

Это **не собственный исходный скульпт HM08 или core одежды/волос**. Наш вклад: выбор/настройка параметров взрослого мужского тела и небольших morph targets, fit/сборка, метрический масштаб, UV-перекраска рубашки в charcoal, оттенок/PBR волос, собственные micro-normal/roughness/packed maps, толщина краёв одежды, материал глаза/отдельная tear-film оболочка, студия/экспорт/проверки. Точное происхождение каждой использованной texture/mesh и хеши — `PROVENANCE.json`.

Ресурсы Tarkov/DayZ не извлекались. Ранее утверждённый 2D-концепт — ориентир реализма и практичной одежды. Официальный Tarkov site вернул 403; primary Steam page Battlestate прочитана, но её media URLs не отобразились через web tool. Поэтому визуальное сопоставление с недоступными официальными кадрами **не заявляется**. Куратору нужен доступный первичный просмотр для дальнейшего точного art review; это не повод заменять изображение описанием или загружать чужие модели.

## Файлы и воспроизводимость

- `REALISM-CHAR-001-source.blend`: редактируемая MPFB base topology, morph targets, fit частей, материалы, свет/камера. Все изображения packed, документ открывается без сетевого доступа. Для работы с MPFB sliders нужен тот же изолированный addon; обычное mesh-редактирование .blend не зависит от addon.
- `REALISM-CHAR-001-static.fbx`: шесть запечённых mesh-объектов с UV/нормалями, **без rig/animation**. Bake применяет helper/delete masks, world scale и viewport subdivision. Исходник сохраняет targets; экспорт не содержит helper surfaces. В source коллекция EXPORT_STATIC скрыта, чтобы не удваивать геометрию в рендере.
- `textures/`: оригинальные CC0 карты и явно названные DevGame derivatives/PBR. `MATERIAL_BINDING.json` задаёт явное назначение карт в Built-in Standard.
- `portrait.png`, `upperbody.png`, `profile.png`: реальные Cycles renders. `topology-head.png`: реальная геометрия рёбер базовой головы. `comparison-concept-rejected-new.png`: разные явно подписанные стадии; не обещается одинаковая студия старого и нового результата.
- `source/build_realism.py`, `verify_realism.py`, `render_topology.py`: выполненные авторские scripts. Запуск из корня DevGame с `BLENDER_USER_RESOURCES=/Users/vokinsilok/DevGame/work/tools/human-realism/profile` и portable Blender. Полный pinned addon/pack хранится в work/tools; subset исходных mhclo/mhmat/obj дополнительно сохранён в source-assets.

После frozen передачи не запускать генератор поверх этой версии; изменения — в новом каталоге. Промежуточные настоящие PNG/source сохранены в `work/visual-slice-characters/realism-v1/history-before-final/`, ранние показы также остаются в чате; промежуточные beauty/glassy кадры не являются финальной версией. .blend1 вынесен в work, не передаётся в импорт.

## Единицы, экспорт и параметры

Метры. Номинальное тело масштабировано до 1,80 м; итог с волосами в FBX около 1,81733 м. Минимальная Z около 0,00081 м, origin/root у земли между стопами; это статичная bind/reference pose. Source +Z up / −Y face-forward, FBX axis_forward=−Z, axis_up=Y, apply_unit_scale=true. Ожидаемые Unity +Y up / +Z forward и scale=1 проверяются интегратором, а не считаются доказанными Blender roundtrip.

Повторно открытый FBX: 6 meshes, 52 441 vertices, 102 106 triangles, UV присутствуют, координаты finite, отсутствующих texture files нет. Source topology имеет 19 158 vertices, включая скрытые helper/reference groups; это не число видимой экспортной поверхности. Отображаемая body после masks отличается от полной базы. Source body render subdivision=2, export viewport subdivision=1; эти уровни намеренно различаются, игровой вид ещё требуется сравнить. Точные сведения — `author-build.json` и `verification.json`.

Нет rig, skinning, clips, collision, hitboxes, LOD и готовой смены гардероба. Этот этап не заменяет персонажа в существующей сетевой сущности. Unity-владелец может использовать static FBX только в отдельной showcase-сцене/как неподвижный визуальный эталон; gameplay capsule/authority не менять.

## Материалы и проверки

Skin: CC0 middleage diffuse 2048², наша micro normal 2048² и roughness/metallic-smoothness. Исправлены scale рассеяния SSS до 0,0012 м, weight=0,03; финальный рендер 128 samples, denoising выключен. Нет beauty blur/дорисовки geometry. Текстура кожи всё ещё ограничена исходной texel density и не является новым высокодетальным scan.

Одежда: CC0 diffuse/normal/AO с авторской charcoal-перекраской отдельных shirt UV islands и red pixels, собственная roughness/packed map, Solidify 1,8 мм до масштабирования. Core крой/UV и швы переиспользованы. Волосы: CC0 short01 cards, собственный darkbrown albedo, прямой PBR с roughness=0,80; качество карточек/силуэта остаётся ограничением.

Глаза: fitted core high-poly sclera/iris с brown texture, отдельная cornea/tear-film mesh. Финальный Cycles graph — Transparent + dielectric Fresnel reflection (IOR 1,376), без объёмной рефракции; это устойчивое тонкоплёночное приближение, не полная физическая модель глаза. Первое refractive приближение давало шум/затемнение и заменено. Для Unity требуется явный transparent fallback из MATERIAL_BINDING; default opaque FBX material роговицы закроет глаз. Пока fallback не назначен, допускается скрыть только cornea mesh, оставив sclera/iris.

Фактически выполнены source save/open, рендер трёх видов и топологии, FBX export/import в чистую сцену, UV/finite/bounds/texture-path checks. В .blend изображения packed. Реальный Unity Standard rendering, alpha sorting/cards/cornea, цвет/exposure, ориентация, performance и игровой QA не проверены. SSS/оптический graph Cycles не переносится автоматически в Standard; нужен visual comparison после binding. На этом этапе сборки client/dedicated неприменимы — продукт не изменён.

## Стадия и следующий шаг

Статичный анатомический эталон/source-export-ready для изолированного import review. **Не owner-approved, не in-game-verified, не финальное качество Tarkov/AAA**. Фотодеталь кожи, волосы, детали кроя и game-ready topology/atlas требуют дальнейшего review/доводки. Производительность 1 000 игроков/целевой FPS не обещается. Женский вариант и rig — последующее назначение; слабый второй экземпляр ради количества не создан.

Куратору: передать stable HANDOFF Unity-владельцу для небольшого неподвижного образца с явным Standard binding, затем независимый art/technical QA и итоговый показ. Массовое производство персонажей/одежды/карты не начиналось.
