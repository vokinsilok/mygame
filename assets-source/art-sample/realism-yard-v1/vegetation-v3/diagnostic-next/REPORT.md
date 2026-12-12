# Диагностика редкой хвои в native-r4

Просмотрены `work/art-sample/native-r4/01-arrival.png`, `02-workshop.png`, исходный `production.png` и сохранённый `diagnostic-next/roundtrip-production.png`.

**Потеря хвои на границе исходник → FBX → копия в Unity-пакете не подтверждается и численно исключена.** Roundtrip сделан из `packages/com.devgame.realism-sample/Content/vegetation/TreePrefab.fbx` с восстановлением source-материалов по точному имени. Выходной PNG визуально воспроизводит исходную крону. Frozen-файлы и Unity не изменялись.

- Source и package FBX побайтно идентичны, SHA256 `6f326c73a68870fac1fbf089776bd772f29bf0acd3c1a8ed60ec32b5363bcae0`.
- В source и FBX одинаковы 33 690 вершин, 13 956 полигонов, 27 732 треугольника; из них **17 432 foliage**, 10 300 bark.
- Индексы полигонов, loops и треугольников идентичны. MaterialIndex каждого полигона идентичен. Настоящий UV0 присутствует; **максимальная разность UV по каждому corner равна 0**.
- Разность world-позиций — максимум **1,4454×10⁻⁶м** от FBX float roundoff. Dot нормалей: минимум **0,999999737**, средний **0,9999999994**. Это не разворот нормалей/срез листьев.
- Main содержит `Tree_LOD0` из **author LOD1**, не author LOD2. Optional авторский LOD2 экспортирован другим файлом. В main одного дерева второй LOD отсутствует.
- Четыре GUID материала `Ready/Materials/TreeV3_Foliage.mat` разрешаются в **точные побайтные копии source PNG** для BaseColor/Normal/MetallicSmoothness/AO. `_MainTex` scale=(1,1), offset=(0,0), `_Color`=(1,1,1,1), cutoff=0,38.
- TextureImporter содержит preserveCoverage=1 и reference=0,38, max=2048, trilinear, aniso16. Поэтому утверждать «preserveCoverage просто забыли» оснований нет.

Доказательства — `NUMERIC.json`, `PACKAGE_MAPPING.json`, `ROUNDTRIP.json`. Разный canonical SHA в последнем — чувствительность округления float на границе; прямое сравнение координат/индексов/UV приведено отдельно и точнее этого хеша.

**Оставшаяся граница неисправности — Unity-отрисовка/семплинг при размере дерева на экране native-r4.** В source картинка дерева около 1 200 пикселей высотой, в native дальние деревья примерно 120–220 пикселей: это существенно другой режим для узких alpha-иголок. Какая именно комбинация shader/AlphaToMask/mip/compression/освещение отвечает за результат, без адресного native A/B или readback сгенерированных mip здесь не доказано. Я не объявляю гипотезу причиной.

Адресное продолжение — уже выполняемое координатором сравнение прежнего custom AlphaToMask shader с обычным Standard Cutout при неизменных геометрии, UV, текстурах и cutoff0,38. Если крона восстановится, менять source не нужно. Если не восстановится, близкий экземпляр того же дерева и временный **uncompressed/no-mip диагностический импорт одной BaseColor** отделит shader/геометрию от minification/compression; затем вернуть mip и проверять фактическое покрытие. Это рекомендация следующего ограниченного опыта, в этой ветке не запускалась.

**Source-правка не выполнена:** roundtrip не выявил source/export-дефекта. Увеличение density сейчас замаскировало бы недоказанную причину. Нет заявленного Unity runtime passed; отрисовка здесь — только Blender Cycles CPU.
