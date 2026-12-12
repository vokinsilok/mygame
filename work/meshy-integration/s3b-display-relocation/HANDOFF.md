# S3B: адресное дополнение размещения FieldTrousers

Actual Mac30 подтвердил дефект старого размещения: корректные yaw344.8/254 показали непрозрачное generic storage перед брюками. Свидетельство: `work/s3-t3-stand/stands/t3-r1/private/native-62e5b55149f446a98d6e0af5ba7ede9d/step-0010.png`. Прежний S3B13 packet/history сохраняется. Новых ассетов/ID/механик нет.

Изменены ровно шесть записей положения: брюки и пять render-only частей вешалки. Смещение X−2.05/Z+2.65; Y, Euler, scale, parent, порядок записей, GUID/meta, прилавок и остальные bytes прежние. CounterBox удаляет Collider; компоненты/физика не добавляются.

| Объект | Новое local XYZ | Новое world XYZ |
|---|---|---|
| Полевые брюки | (1.30,.20,2.60) | (1.30,.25,9.30) |
| Вешалка | (1.30,.60,2.35) | (1.30,.65,9.05) |
| Перекладина | (1.30,1.20,2.41) | (1.30,1.25,9.11) |
| Основание | (1.30,.025,2.35) | (1.30,.075,9.05) |
| Зажим левый | (1.07,1.185,2.46) | (1.07,1.235,9.16) |
| Зажим правый | (1.53,1.185,2.46) | (1.53,1.235,9.16) |

`STATIC_PLACEMENT.json` сопоставляет existing scenecontract340 с отдельными FBX render-bounds полок, у которых нет Collider. Основание X.925..1.675/Z8.80..9.30: зазор до ящика поZ .385м, до ближайшей стойки полки поX .3075м, до восточной стены 1.005м. Workbench с другой стороны, максимумX−.30. Source bounds не показывают пересечений с мебелью; floor/foundation исключены из furniture comparison, Y намеренно не менялся. Это source inference, не runtime PASS.

`PROMOTION.json` задаёт один active target — scene, exact preimage/afterSHA. `DISPLAY_RELOCATION.patch` — компактный scene diff. `staged/` содержит полный scene и неизменный meta по оригинальному относительному пути. Config/builder copies меняют только те же параметры; permanent tools packet не перезаписывать. AddLateDisplay сохраняет прежние preconditions/guard, это не команда патча готовой сцены.

`STATIC_VERIFICATION.json`: обратная замена восстанавливает исходный scene побайтово; все74 самостоятельные collider records, остальные записи/порядок exact; четыре авторские сцены/meta, Yard prefab и312файлов исходного tools packet unchanged. Ссылки prefab сохранены; historical340 не выдаётся за новый Editor прогон.

Дальше: существующий reviewer → Root guarded promotion после clinical boundary → coherent canonical build → actual native reshoot из(1,5.8) лицом+Z: NPC слева, брюки за прилавком. Проверить шапку без перекрытия оружием. Editor/Blender/тесты/компиляция/клиенты/сервисы не запускались; active source не менялся.
