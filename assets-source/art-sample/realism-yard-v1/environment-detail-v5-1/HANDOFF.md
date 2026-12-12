# ART-001 v5.1 — адресный finish actual r2

30.10.2026. **Готовы четыре изменённых runtime-файла:** macro color, compaction/wetness, прежний16чанковый FBX и совместимый WallV5 shaderdelta. Третья ground-карта BaseColor приложена без изменения байтов. Все записи ограничены этим новым `environment-detail-v5-1/`; active Editor/scene/payload/package/v4/v5 не изменялись.

Причина исправления — actual `docs/art/evidence/S3-VIS-r2/yard.png`: главные влажные зоны оказались за/сбоку игрока(0,−6), а верх стены имел worn≈0,027. Физического перекрытия v5 другой старой ground-plane в(0,−6) не было. Новый terrain/растительность/GUI/инструменты не производились.

## Точные файлы для root

Все пути ниже — от этого каталога. `DELIVERY.json` содержит также полные пути от repo-root и destination suffix внутри active EnvironmentV5. Root копирует файлы **с сохранением прежних GUID/.meta** и актуализирует свой SOURCE_MANIFEST.

| Basename | Готовый путь | SHA256 |
| --- | --- | --- |
| `Ground_MacroColor_512.png` | `textures/Ground_MacroColor_512.png` | `7f7975290df0c98e9dc2f4039c8976a5900de4edeb4965910abab3cbc2ec0005` |
| `Ground_CompactionWetness_512.png` | `textures/Ground_CompactionWetness_512.png` | `be9a8d0ae005c29591071254397e51da391b0e15e5dfe1d5190ca880ddef4654` |
| `GroundRelief_32m_v5.fbx` | `export/GroundRelief_32m_v5.fbx` | `c0992935accc97bbaf2574d5571983c2a5076cd2cbffb16cb9eb684a2621a48c` |
| `WallWeatheringV5.shader` | `shaderdelta/WallWeatheringV5.shader` | `7477df72fd5e1cbc318998c577eb3cd79d74b8447facacd684136a65ee3b969d` |
| `Ground_PhotoGravel_BaseColor_2048.png` — **не изменён** | `textures/Ground_PhotoGravel_BaseColor_2048.png` | `008edda19eacecf95fe187c590c4fac6638be4dcbe44ba92854dfcaf3695db0f` |

После копирования обновить ground material `_MacroMean` / active field parameters до **Linear RGB[0,199663391;0,192917431;0,186164556]**. Полная точность — `FIELD_PARAMETERS.json`/`DELIVERY.json`. Остальные ground normal/roughness/MS/AO, GroundDetailV5 shader, wall atlas/mean и UV3 не менялись.

## Сохранённый контракт

Прежние зоны перемещены в видимый коридор x±6/z−4…2: центры **(−3,8;−2,6), (3,6;−1,8), (−0,6;0,2), (2,7;1,7)**. Последний — пятно стока возле трубы. Размеры/сила зон и фотографический detail сохранены. Одна функция вычисляет color/damp/compaction/wetness; geometry читает именно эту R/A mask. В центрах A≈0,73…0,92 и R≈0,64…0,80, поэтому это согласованная material/height правка, без отдельного смещения shader UV.

Macro color — sRGB512², mask — Linear RGBA512²: **R compaction /G damp /B0 /A wetness**. Repeat/Clamp, alpha, прежний tile2,25м, raw UV0 atlas32м и meter/basis остаются v5. BaseColor2048² byte-identical.

FBX **6 240 556байт**, те же16узлов/57916verts/111854tris, сетка0,125м, x/z±16м, прежние foundation/step/ramp/drain cuts, noCollider. Фактический Y−0,036…−0,006282м; прежний сухой relief1–3см и ослабленный relief мокрых уплотнённых зон сохранены. Редактируемый `.blend` находится в `source/GroundRelief_v5.blend`. Прежние имена узлов/материала/FBX basename сохранены для импорта с existing GUID.

Wall shader имеет прежнее имя **`DevGame/RealismSample/WallWeatheringV5`**. При valid exterior минимум worn-mix теперь0,12; dirt/runoff×1,6 с saturate. UV3 validity check сохранён, interior(−1,−1) остаётся clean-mix0,025; `_WeatheringEnabled`/PBR/atlas/normal/AO контракт прежний. Гигантские дыры на100%стены и screen-spaceAO не добавлялись.

## Происхождение и проверка

Генераторы скопированы из v5 и пишут только сюда. Тот же CC0 gravel displacement скопирован из сохранённого v5 vendor, проверен прежний vendor MD5; новых загрузок/покупок нет. Происхождение5.1 и actual-r2 SHA — `PROVENANCE.json`, права — `vendor/licenses/`. **Powered by Poly Haven — https://polyhaven.com**. Фотоисточники/масштаб/LOD-контракт не заменялись.

Выполнена **одна** Blender CPU2 генерация (2,875с), без render. Размеры/SHA/каналы записаны, геометрические counts и нормали вверх сохранены. Unity/Editor/тесты/сервисы/native после этой правки не запускались. Root делает узкий refresh и финальный actual-показ; новый игровой вид ещё не заявляется проверенным.
