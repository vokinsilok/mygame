# ART-001 v5.2 — читаемые грунт и контактное старение фасада

30.10.2026. **SOURCE-READY: девять runtime-файлов для узкой замены.** Новая поставка находится только в этом каталоге. Frozen v4/v5/v5.1, active Unity assets, сцены, packages и освещение не менялись. Это PBR/data-source, не готовый игровой показ. Вход — одобренная plate `VIS-2026-10-30-v1/plates/01-world-achievable.png` и фактический `docs/art/evidence/S3-VIS-final/01-yard.png`.

## Что изменено

В видимом коридоре **x±6 / z−4…2** есть четыре нерегулярных тёмных влажных ядра, сырые края и отдельный участок земли между левой лужей и подходом к пандусу. Контуры и вариация берутся из сохранённого measured displacement CC0, после lowpass и нормализации; новых AI-текстур, цвета/теней из концепта, экранного AO и объектов нет. Поверхность больше не ограничивается v5.1 clamp≥0.45: допустимая относительная тёмная вариация теперь0.18. Влажность даёт smoothness0.94 и ослабляет каменную normal в ядрах.

В **72м²** видимого коридора **11.7734м²** имеют A>0.85 и **21.5898м²** — B>0.55. Это площадь data-маски, не доказательство видимости отражений в игре. Центры влажных зон: **(−3.7;−2.4), (3.8;−1.35), (−0.65;0.30), (2.75;1.55)**. Последняя связана с существующим водостоком. Источник сухого detail теплее, с сохранённой фотографической вариацией; земля частично скрывает мелкий контраст гравия.

Гравий откалиброван увеличением одного исходного CC0 scan с2.25до**6.75м** во **всех** связанных данных: albedo, normal, roughness/MS/AO, sampled displacement и дополнительном UV. При2048px получается **3.295898мм/px**; зерно9.10–18.20px соответствует **3–6см**. Это калибровка смешанного зерна сохранённого скана, а не утверждение нового физического обследования материала. Линейка1м есть на контактном листе. Normal заново вычислена из того же displacement, физического tile6.75м и вертикального диапазона**30мм**, в OpenGL tangent basis. FBX читает те же raw quantiles; sub-grid displacement фильтруется sigma18px=**0.059326м** при сетке0.125м. Масштаб shader UV отдельно от геометрии не меняется.

Фасад получает новый совместимый UV3 atlas: грязь, сырость, локальный worn у цоколя, боков дверей/ворот, под окном и у водостока. Верхний worn≈0.055 вместо общего forced minimum0.12. На всю стену новые дыры не размножаются. Наружная грязь имеет заметный, но неметаллический PBR albedo; AO по-прежнему только из настоящих PBR-карт. UV3 valid check и интерьер(−1,−1) сохранены.

## Импорт root

Точный список девяти изменённых файлов, прежние/новые SHA, importer settings и target suffix — **`DELIVERY.json`**. Копировать с сохранением существующих **GUID/.meta**, затем обновить active `SOURCE_MANIFEST` и адресные `SourceContract` из этой поставки. Source `.blend`, фильтр displacement и контактный лист в active не нужны.

1. Заменить6PNG: ground albedo/normal/macro/mask и wall color/mask. Ground normal импортировать как **NormalMap**, не sRGB Default. Macro/wall-color — sRGB Clamp; обе RGBA data-маски — Linear Clamp с сохранённым alpha. Photo-detail/normal — Repeat.
2. Заменить2shaderdelta; их имена **`DevGame/RealismSample/GroundDetailV5`** / **`WallWeatheringV5`** прежние. Ground B теперь **soil coverage**, прежде reserved0. Старые B0 карты останутся совместимыми; новые карты требуют нового Ground shader.
3. Заменить`export/GroundRelief_32m_v5.fbx`; не менять существующий importer basis/корректирующий negative-X transform Yard. Прежние16узлов, UV0 atlas32м, x/z±16м, **57916verts /111854tris**, upward normals, foundation/steps/ramp/drain cuts и noCollider сохранены. Игровой collider оставить прежним. S2water x[−10,0]/z[28,39] с32м-полем не пересекается; существующий GateApproach water-cut сохранить.
4. Ground material: **`_TileMeters=6.75`**, `_BumpScale=0.85`, `_AtlasSizeMeters=32`, `_AtlasMinMeters=(-16,-16,0,0)`, ST1. Все retained roughness/MS/AO читаются этим же physical UV. Обязательные новые значения Linear RGB:

| Параметр | Linear RGB |
| --- | --- |
| Ground `_MacroMean` | 0.169919070689829;0.157387494661288;0.137258851737326 |
| Ground **`_DetailMean`** | 0.210956078556652;0.162398714770151;0.108734179074555 |
| Wall `_WeatheringMean` | 0.218344377648839;0.213023771698660;0.205450730849360 |

Wall `_WeatheringEnabled=1` только для уже записанного UV3. Прежние clean/worn PBR и UV0/UV3 meshes сохранить. Полная точность — `FIELD_PARAMETERS.json`, `MATERIAL_OVERRIDES.json`.

Адресное предложение для active VIS: отключить только **`GEO_Ground_GravelScatter_0/_1/_2`** (материалы`Ground_Pebble_0/_1/_2`). В исходном`environment/source/build_yard.py:587–597` это900малых объёмов с низом−0.035м; рельеф частично скрывает их, поэтому остаются тёмные угловатые верхушки. Здесь они не изменялись, новый слой камней не добавлялся. `GEO_Ground_RoadSpall_0…17` лежат околоz−17.5, вне этого кадра.

## Источники, воспроизведение и предел проверки

**Powered by Poly Haven — https://polyhaven.com**. CC0`gravel_floor`: Matterfield/фотография, Jenelle van Heerden/обработка; `worn_plaster_wall`: Dimitrios Savva. Сохранённые оригиналы diff/displacement и metadata скопированы в`vendor/gravel_floor`; оба vendorMD5 совпали. Лицензии — `vendor/licenses`; остальные неизменённые PBR источники — frozen v4, точные ссылки/SHA в`PROVENANCE.json`. Покупок/новых загрузок нет.

`CONTACT_SHEET.png` просмотрен: источники, физическая линейка, normal, общий atlas, crop коридора и привязанные wall-маски. `CALIBRATION.json` фиксирует means, физический pixel/height/filter, площади и измеренные центры полей. `MAP_CHANNELS.json` фиксирует размеры, диапазоны каналов/SHA; `GEOMETRY.json` — counts/bounds/normals; `MANIFEST_SHA256.json` — состав поставки.

Воспроизведение из корня: `python3 assets-source/art-sample/realism-yard-v1/environment-detail-v5-2/source/prepare_maps.py`, затем bounded Blender CPU2`work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --disable-autoexec -t 2 --python-exit-code 1 --python assets-source/art-sample/realism-yard-v1/environment-detail-v5-2/source/build_ground.py`, затем`python3 …/source/finalize_delivery.py`. Генераторы пишут только сюда. В ходе производства выполнены2коротких Blender rebuild без render; последняя геометрия читает финальную маску. Unity, сервисы, тесты и игровой клиент не запускались. **Компиляция shader, реальная читаемость луж, отражения/освещение, scatter-disable и прохождение участка остаются root/native проверкой.**
