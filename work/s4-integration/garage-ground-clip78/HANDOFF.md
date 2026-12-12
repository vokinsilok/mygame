# Ground78: заполнение пропуска, вариант r2

09.12.2026. Исходники подготовлены в Assets. Unity Editor не запускался; scene/content Apply, freeze78 и игра не выполнялись. Полная готовность S4/S5 не заявляется.

Исходный полный support накладывается на старую землю в трёх тайлах. Новый helper `DevGame.S4.Editor.S4GarageGroundClipRepair78` добавляет только отсутствующую визуальную проекцию и измеренные вертикальные соединения на её границе. Старые renderer/collision/Nav/объекты и авторская сцена сохраняются. Дополнительные плоскости или подобранные смещения не используются.

План `S4GarageGroundClipRepair78.plan.json`, SHA d04f5ce8eadaee12f4d17581582f5f957064379b4a146999881ea82856e97b28, восстанавливает 4236.000305775904 м². Позиции, нормали и UV заполнения интерполированы из исходных треугольников; каждый конец соединения имеет support/old-visual provenance. Максимальный измеренный перепад 1.564329028 м. Статический независимый разбор `PLAN-VALIDATION.json` проверил покрытие, provenance и float geometry. Ошибка площади после float32 менее 2.2e-10 м²; ошибка положения относительно источника менее 1.9e-6 м. Это не Unity Physics, рендер или игра.

| Тайлы | Fill triangles | Соединения после удаления точно нулевых треугольников | Всего triangles | Ожидаемые vertices |
|---|---:|---:|---:|---:|
|15-15|1157|636|1793|5379|
|16-15|1149|596|1745|5235|
|15-16|153|280|433|1299|
|16-16|148|334|482|1446|

Удаляются только точно нулевые float треугольники соединений в точках равенства высот. Ненулевые маленькие треугольники сохраняются; исходная геометрия не поднимается/опускается. Материал terrain/shader прежние. Shader использует worldXZ, поэтому вертикальное растяжение текстуры и вид соединений до 1.56 м обязательно проверить в реальном изображении; статический анализ не подтверждает качество картинки.

`compile-r4/SCOPED-COMPILE.json`: оба helper компилируются с установленными Unity API через Roslyn, exit0. Это отдельная проверка исходников без процесса Editor и без полной компиляции проекта. Первый scoped compile сохранил CS0136: прежний f204 helper содержал конфликт локального `guid`. Активный прежний helper исправлен только переименованием внешней переменной, SHA744fdca4d0ac1b124d615cf29b0d5cea7dcb85aa706defab113f898f7ea9738b; .meta прежний. Полный f204 сохранён `S4GarageGroundRepair78.before.cs.txt`. Старые source review/лицензионные FAIL не переписаны.

Новый helper SHA2c7c168fccae5b81c40d892350832e3da5309091b5a77186ffbf777ecfcb501c; `APPLIED-SOURCE.json` фиксирует новые файлы/metadata и unchanged main85ea…/authorf2e…. План лежит в Editor и не включается в игру как контентный ресурс; после ремонта его hash/source evidence включает новый Readiness путь.

## Продолжение после ответа по Unity terms

1. После конкретного решения владельца проверить реальную лицензию и выполнить нормальную компиляцию/import проекта. Новое общее поручение закончить игру не заменяет решение по соглашению.
2. Новый wrapper evidence run-r3 (прежние run-r1/r2 сохраняются) вызывает `DevGame.S4.Editor.S4GarageGroundClipRepair78.RunPreflight`. Не запускать старый полный-layer Apply как обход клипа. Create-only вывод: `work/s4-integration/garage-ground-clip78-execution-r1/ZoneWorld_S4.before.txt` и `PREFLIGHT.json`; до запуска каталог не создавать вручную.
3. Изучить actual четыре target, nine collision sources, hole/road probes и overlap census. Clipped mesh проверяется по provenance против реально импортированных Unity meshes. `requiresReview=true`/incomplete остаётся явным результатом для разбора. Не редактировать receipt/counts/thresholds ради clear.
4. При clear выполнить `S4GarageGroundClipRepair78.Apply`. Создаются только четыре mesh asset, четыре производные visual scenes и производные manifests в `garage-ground-078-r2`; main меняет ровно OriginalManifest/ExpectedManifestSha256. Asset save адресован созданному mesh. Коллизии и старые visual scenes не перезаписываются.
5. Только после actual Apply применить `S4BuildReadiness.after-actual-repair.patch`, нормальная компиляция/Inspect → roots/freeze78. ValidateForBuild воспроизводит mesh arrays, exact YAML delta и manifest whitelist, сохраняет 2049 сцен и старую цепочку77.
6. Продолжить подготовленный server-first ARM61 → естественный READY → восстановление тех же9VehicleUID/71PartUID и replay той же committed founde760… → Mac78/Windows54/full witness → свежая TEST_ONLY QA22 → установка и обычная игра. В игре осмотреть пол/границы/стыки/дорогу и проверить отсутствие просветов/z-fighting. Широкая нагрузка остаётся T5.

Старый helper остаётся исходником для сравнения и исправления CS0136; нового content/preflight вывода ещё нет. База не читалась и не изменялась этим пакетом. Изолированные compile DLL/PDB удалены после сохранения hashes/logs; установленные/выбранные игровые версии сохранены.
