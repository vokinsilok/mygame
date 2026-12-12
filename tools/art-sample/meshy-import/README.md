# Meshy: отдельный staging импорта

Этот инструмент готовит **реальную локальную поставку**, не запускает Unity/Blender, не вызывает Meshy и не изменяет `assets-source` или активные игровые файлы. Существующие `tools/art-sample/prepare.py` и `S3ApprovedItemImporter.cs` служат ориентирами упаковки материалов; frozen ItemsV2 не является входом этого инструмента.

Зависимости: Python 3.11+ и уже доступный Pillow. Команды из корня проекта:

```sh
python3 tools/art-sample/meshy-import/stage.py --help
python3 tools/art-sample/meshy-import/stage.py --inspect assets-source/meshy/ASSET/VERSION/delivery/model.glb
python3 tools/art-sample/meshy-import/stage.py --manifest tools/art-sample/meshy-import/requests/ASSET-VERSION.json
```

Последние две команды применяются только к существующим файлам; `ASSET/VERSION` заменяются фактическими значениями из READY. Входной manifest составляет интегратор после получения `READY.json` и проверки паспорта. Программа не предполагает ещё не установленную схему READY: фиксирует его JSON и SHA256 целиком.

## Manifest

Обязательные поля `schemaVersion: 1`, `assetId`, `version`, `source`, `ready`, `passport`, `transform`. Для каждого из трёх файлов указываются `path` относительно корня проекта и **фактический** `sha256`. Все три файла должны лежать внутри `assets-source/meshy/<assetId>/<version>/`. `source` — `.glb`, `.fbx` или `.zip`. Для ZIP обязателен точный относительный `modelMember`; автоматического выбора модели нет. Другие файлы ZIP извлекаются безопасно с сохранением относительных путей. Исходники и READY не перезаписываются.

`transform` описывает проверяемое предположение интегратора, которое не применяется к геометрии автоматически:

- `metersPerSourceUnit`: положительное число из паспорта/экспорта; не коэффициент подгонки по картинке.
- `sourceAxes`: объект `up`, `forward` из `+X/-X/+Y/-Y/+Z/-Z` и `handedness: left/right`.
- `pivot`: содержательное описание опоры/крепления.
- `evidence`: происхождение решения об единицах, осях и pivot, включая непроверенное.
- `axisConversion`: `pending-isolated-verification` либо `reviewed-export`.

Пример **только структуры transform для нормативного glTF**, не подтверждение физических размеров конкретной Meshy-модели:

```json
{
  "metersPerSourceUnit": 1,
  "sourceAxes": { "up": "+Y", "forward": "+Z", "handedness": "right" },
  "pivot": "Исходный origin сохранён; предметная опора требует просмотра",
  "evidence": "glTF 2.0 coordinate convention; фактические габариты ещё не измерены",
  "axisConversion": "pending-isolated-verification"
}
```

`itemMapping` при наличии переносится в STAGING без изменения. Gameplay IDs/слоты/массы не вычисляются и не меняются. `--output` позволяет выбрать **новый** каталог только внутри `work/meshy-import/staged/`; по умолчанию это `<assetId>/<version>`. Существующий результат не перезаписывается; для следующей попытки нужен новый каталог. Ошибочная попытка сохраняется с `STAGING-FAILED.json`.

## Материалы

GLB v2: embedded bufferView, base64 data URI, локальные зависимости; обычные PNG/JPEG и читаемые Pillow TGA/BMP/TIFF/WebP. KTX/Basis, HDR и 16/32-bit карты требуют отдельной подготовки. Сетевые URI не скачиваются. Геометрия, skins/animations и сжатые mesh extensions не декодируются/не конвертируются.

В glTF metallic-roughness используются G=roughness, B=metallic; occlusion читается из R. Общий ORM корректно работает и при двух texture slots, ссылающихся на один image. Факторы glTF metallic/roughness запекаются в маску. Smoothness равна `1 - roughness`, сохраняется в **A**; metallic — в R. Исходные байты каждой карты сохранены отдельно, в том числе её неиспользуемая альфа. BaseColor сохраняет RGBA, RGB tint применяется в linear space с обратным кодированием sRGB; alpha factor применяется как данные. Отсутствующие карты получают нормативные константы материала, а не выдуманную детализацию.

Для FBX texture references выводятся лишь как `bestEffort`; они не заменяют явный material manifest. Входной `materials` — массив с именами фактических FBX-материалов и полями:

- `name`, `maps`; каждый заданный map содержит `path` относительно исходного model и `sha256`.
- Map keys: `BaseColor`, `Normal`, `ORM`, `MetallicRoughness`, `Roughness`, `Metallic`, `AO`. `ORM` означает R/G/B; `MetallicRoughness` означает G/B. Отдельные Roughness/Metallic используют `channel` (`R/G/B/A`, по умолчанию R); AO использует R. Размеры раздельных roughness/metallic обязаны совпадать, произвольного resize нет.
- `baseColorFactor` (linear RGBA; по умолчанию `[1,1,1,1]`), `metallicFactor` и `roughnessFactor` (по умолчанию 1), `normalStrength`, `occlusionStrength`, `alphaMode` (`OPAQUE/MASK/BLEND`), `alphaCutoff`, `doubleSided`.
- При заданном Normal обязательны `normalConvention` и явный `normalGreenFlip`. Исходная normal PNG не переворачивается; решение сохранено для TextureImporter.

Производный `MATERIALS.json` содержит BaseColor/Normal/MetallicSmoothness/AO и настройки Unity TextureImporter: sRGB только у BaseColor, NormalMap для Normal, alpha FromInput, без transparency у data masks. AO раскладывается в RGB, чтобы сохранить occlusion и для Standard shader, читающего G. Значения normalStrength/occlusionStrength/cutoff сохранены; интеграционный importer должен применить их, а не старые константы. Сам TextureImporter не вызывается.

Другие UV, texture transforms, нестандартный wrap, emission, doubleSided, glTF extensions сохраняются/помечаются блокерами адаптации. Они не считаются полностью перенесёнными в старый Standard shader. Имена материалов, source glTF index, texture slots и sampler остаются в manifest для точного remap.

## Результат и граница проверки

`source/` — неизменённые копии поставки/зависимостей; `provenance/` — READY и PASSPORT; `textures/original/` — исходные байты карт; `textures/*.png` — производные карты. `REQUEST.json`, `MATERIALS.json`, `INSPECTION.json`, `STAGING.json` и `FILES.json` фиксируют контракт и хеши. `FILES.json` содержит все файлы результата, кроме себя.

GLB не становится FBX от извлечения текстур. Для игры нужен отдельный проверенный экспорт либо доступный glTF importer в изолированном проекте. FBX тоже требует проверки material remap, масштаба, осей, pivot, normals, UV/LOD/коллизий, сокетов и посадки. Текущий `S3ApprovedItemImporter` жёстко привязан к frozen ItemsV2; этот staging нельзя просто положить поверх его IMPORT.json.

01.11.2026: исходная подготовка проверила `--help`, наличие Pillow и синтаксис Python. Затем выполнен **один реальный GLB staging ak74m/v1** по `requests/ak74m-v1.json`: 1 материал, BaseColor8192, Normal/MS4096, neutral AO1. Начальные SHA GLB/READY/PASSPORT совпали после обработки; 14 файлов проверены по FILES.json (сам FILES.json — пятнадцатый файл). Адресное чтение подтвердило R metallic из исходного B и A smoothness=`1-G` попиксельно; alpha mask остаётся data. Rifle id1, физический размер/оси/pivot pending, doubleSided требует отдельного решения shader/culling. Лицензия/taskId остаются false/unknown. FBX/Unity/игра **не проверены**. Фактические пути/хеши/ограничения — `HANDOFF.json` рядом.

## Геометрия перед LOD

GLB Meshy может содержать сотни раздельных UV-компонентов. Децимация до сварки совпадающих вершин рвёт поверхность: на Medkit это подтверждено в Unity. Legacy `prepare_static_geometry.py` теперь останавливается на таких источниках; флаг `--allow-raw-seam-decimation` служит только воспроизведению старого evidence. Проверенный soft-source пример — `prepare_welded_geometry.py` и `work/meshy-import/prepared/medical_pouch-welded-v1/HANDOFF.json`: сварка20мкм после метрического масштаба, UVloop данные сохранены, custom normals очищены. Для металла нужен отдельный режим sharpedgesоколо60°, а совпадающие границы подвижных деталей нельзя сваривать автоматически. Smooth-all Medkit не запускать на оружии/ящиках. После подготовки нужен реальный Unity/native просмотр.
