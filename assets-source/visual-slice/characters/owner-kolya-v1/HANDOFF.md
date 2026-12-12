# Передача в Unity: owner-kolya-v1

CHAR-OWNER-001; source character art; контур N/A; server_id N/A. Дата:23.10.2026 МСК. Владелец Unity-интеграции назначен куратором в отдельном чате. Это подготовленный импортный пакет, не игровая приёмка.

Исходник предоставлен владельцем: `/Users/vokinsilok/Downloads/Telegram Desktop/VaranBan_KolyaGastroler.zip`. Права подтверждены владельцем в текущем чате фразой «Наша/заказная модель, права есть» от23.10.2026 МСК. Публичная лицензия/имя автора не заявлены. Архив, исходный FBX и .blend сохранены без изменений; контрольные суммы — `source_manifest.json`.

## Стабильный вход

- Геометрия/rig: `source/VaranBan_KolyaGastroler/KolaGastroler.fbx`, SHA256 `bf71382e5ccd40368eba4a301c41faef553ea77f4983949c6cbde8ea549baf49`.
- Редактируемый авторский исходник: `source/VaranBan_KolyaGastroler/KolaGastroler.blend`, SHA256 `539d8b161629c9b434d0f0ad0721ea7e3050e0b8280d3429f394c10d07d92c2d`.
- 28 PNG: `source/VaranBan_KolyaGastroler/Textures/**`.
- Материалы: `MATERIAL_BINDING.json` — точные пути, slot IDs и каналы, `MATERIAL_BINDING.md` — компактная таблица и ограничения.
- Rig/клипы: `RIG_AND_CLIPS.md`, полная иерархия `evidence/RIG_AND_CLIPS.json`.
- Отдельный редактируемый просмотр реального FBX: `preview/owner-kolya-v1-fbx-preview.blend`. Источник материалов — граф авторского .blend, пути восстановлены только здесь.

## Фактическая структура

| Проверка | Результат Blender4.5.15 LTS |
|---|---|
| Mesh | 1 skinned mesh; 66240 vertices, 92302 triangles |
| Материалы | 10 слотов/submesh-разделов |
| UV | Одна UVMap; U0.0020008..7, V0.0004883..1.980957; нужен Repeat |
| Bounds FBX | X42.383812, Y133.285194, Z184.881858 в координатах импорта |
| Единицы исходника | Scene METRIC, scale_length1, METERS; при этом рост184.88 — несогласованный масштаб |
| Метрическая подготовка | Uniform factor0.01 даёт рост1.8488186м, ширину1.332852м в текущей A-позе; итог проверяет Unity |
| Armature | .blend130 bones, FBX200;70 дополнительных `_end`, без vertex groups |
| Skin | 71 vertex groups;0 unweighted vertices; суммы весов1..1.0000000987; max8 influences |
| Клипы | 0 actions/clips в .blend и FBX; timeline1–250/24fps не клип |
| Текстуры | 21×2048²,6×4096²,1×1024²; все RGBA8 |
| LOD/коллизии | Отдельные LOD/коллизии в архиве не обнаружены |

Оригинальные bounds FBX: min(-24.7230167,-66.6285858,-0.3698951), max(17.6607971,66.6566086,184.5119629). Pivot armature/root у(0,0,0), ось Z вверх в Blender. Камера+X показывает лицо; конечную ориентацию после Unity axis conversion проверить фактически. В preview factor0.01 задан отдельным Empty, геометрия и skin не переписаны.

## Минимальные действия Unity-владельца

1. Импортировать исходный FBX и PNG в назначенную отдельную область Unity. Проверить importer scale по фактическому росту около1.85м и отсутствие двойного factor0.01; расположить стопы по реальному bounds. Не менять исходные source-файлы.
2. Восстановить10 материалов по `MATERIAL_BINDING.json`. Packed читать линейно, D — sRGB, N — NormalMap. Standard metallic R=указанный Metallic, A=1−указанный Roughness; AO neutral1. RA у fac отличается от остальных; thr переиспользует tor N/packed. Не доверять автоматической FBX-конверсии PBR/alpha.
3. Сохранить8 influences либо явно проверить последствия ограничения Unity. Не переделывать130/200 bone rig в рамках этого импорта; Generic bind-pose может быть первым проверяемым результатом. Humanoid/retarget/socket/deformation проверяются отдельно.
4. Просмотреть полный реальный персонаж front/three-quarter при нейтральном и направленном свете: силуэт, Repeat, missing textures, PBR, normal orientation, масштаб, clipping. Сохранить кадры/версии и показатели материала/памяти.
5. Передать стабильный Unity-снимок независимому review/QA; показать владельцу до визуальной приёмки. Blender-рендер не заменяет это.

## Ограничения

Blender4.5.15 предупреждает: `File written by newer Blender binary (502.45), expect loss of data!`. Исходник открывался с `--disable-autoexec`, `use_scripts=False`; исполняемых text blocks нет. Исходный файл не пересохранялся. Восстановлены фактические доступные узлы; сохранён отдельный preview на4.5.15.

В .blend сохранены старые пути `.../Output/Exports/Stalker2/Content/...`; это факт внутренних путей, а не новая лицензия. Основание использования — прямое подтверждение владельца. Есть отсутствующее постороннее `NSMback.png`, не используемое назначенными material graphs. В preview восстановлены все28 нужных PNG.

Не выяснена семантика B/alpha packed и нормалей относительно целевого tangent basis. В source graph эти каналы не используются. Нельзя автоматически объявлять B=AO, RA=обычному RMA либо SRC=известной схеме. Конкретная проверка описана в `MATERIAL_BINDING.md`.

759169024 байта (~724MiB) — расчёт несжатого RGBA8 для всех28 PNG без mipmaps; ~965MiB с полной mip-цепочкой. Это верхняя арифметическая оценка исходных карт, не измеренная память Unity. Compression/maxTextureSize/streaming требуют профилирования в Unity. Снижение качества, LOD/retopo и новые анимации этой задачей не выполнялись.

## Состояния

Source audit: passed. Точная material binding: подготовлена по графу. Unity import/игровой просмотр/build/performance/retarget: not-verified здесь, переданы Unity-владельцу. Независимое review: review-pending. Визуальная приёмка владельцем: awaiting-owner для конкретного итогового Unity-варианта.

## Завершённые проверки производителя

`evidence/package_validation.json`: повторно открыт сохранённый preview, все30 texture nodes разрешаются в28 существующих PNG. SHA геометрии/весов/индексов faces/material slots/UV совпадает с новым импортом оригинального FBX: `64ed55adda5b3f6c493bc8e811d351c35381e54b98bb9290567ffe308c2383f0`. Custom split normals присутствуют, nonfinite vertex components0, shape keys0. Вершин с более4 influences:3450 (~5.21%). Проверены исходные SHA всех30 файлов — unchanged.

Полные кадры `preview/owner-kolya-v1-front.png` и `preview/owner-kolya-v1-three-quarter.png` фактически просмотрены производителем: полный персонаж, материал/текстуры видны, missing-texture magenta отсутствует. Это отдельный студийный рендер реального FBX с графами исходника; художественного одобрения владельца и Unity-проверки он не заявляет.

Воспроизведение из корня DevGame: portable `work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --disable-autoexec -t 4 --python work/owner-character-import/verify_package.py`. Для rebuild preview используется `prepare_preview.py` из той же work-папки; это создаёт только отдельный preview и не изменяет оригиналы. Логи и исходные проверочные сценарии: `work/owner-character-import/`. Итоговая фиксация пакета: `manifest.json` (все файлы пакета кроме самого manifest).
