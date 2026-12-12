# Дополнение v5: только нижняя шея

03.11.2026. **Пакет произведён и просмотрен в Blender; Unity/native ещё не проверены.** Канон — [MANIFEST.json](MANIFEST.json), доказательства — [INVARIANT_PROOF.json](INVARIANT_PROOF.json). Blender завершён exit0, threads2, [PROCESS.json](PROCESS.json). Экспорты и manifest переданы Main и больше не меняются.

Причина изменения — фактический Mac34 просвет между v4 шеей и воротником. Голова, лицо, skull, волосы, pivot/scale не сдвигались. Нижняя кромка v4 остаётся на Y=−.02694379м; добавлена замкнутая боковина до **Y=−.1000000015м**, тёмный cap перенесён только на новый низ.

## Файлы для Main

- `HumanHead_LOD0.fbx`: **19676 triangles**, +1706 к v4.
- `HumanHead_LOD1.fbx`: **9108 triangles**, +1138 к v4.
- `HumanHead_LOD2.fbx`: **3540 triangles**, +570 к v4.
- `HumanHead_LODs.glb`: те же три именованных LOD с общими PBR-текстурами.
- `HumanHead_Editable.blend`: head-only editable source и три LOD; исходная голова повторно не редуцировалась.
- `HAIR_SCALP_MASK.json`, `textures/`, `provenance/`: обновлённые позиции/веса; файлы текстур и исходное происхождение v4 сохранены без изменения SHA.

Канонические единицы/оси прежние: метры, +Y вверх, +Z лицо. **Finalheadconfig v3 с reflectX=true, прежними scale/pivot не менять.** Source v4 и active Unity не изменены; runtime-код, helmet и FP этот пакет не меняет.

## Что проверено

У всех четырёх mesh (editable source + LOD0–2) все прежние vertices сохранили позиции **бит-в-бит**, прежние индексы удержаны. Верхние Y≥0: source19917 / LOD0 7884 / LOD1 3143 / LOD2 781 vertices — exact; отдельное сравнение экспортированного GLB даёт те же exact hashes. Исходные skin faces, все прежние UV, vertex-color R и object matrices также exact.

Нормали на старой нижней кромке закономерно изменили fan basis: maxAbsDelta до .004077. Выше Y=0 повторная упаковка Blender дала maxAbsDelta .000459 у editable source и .000328/.000202/.000125 у LOD0–2; это отдельно записано в proof и не является перемещением/изменением геометрии головы.

Все mesh **watertight: boundary0 / non-manifold0**. FBX readback всех трёх LOD: позиции/нормали конечны, minY=−.1000000015, HairScalpMask присутствует, ниже шеи R=0. Новые боковины назначены **DG_HumanHead_SkinHair_PBR**, только нижний cap — **DG_HumanHead_NeckCut**. Имена/слоты Blender скопированы из v4; порядок submesh Unity не предполагается и сознательно не изменялся. При интеграции ориентироваться на material identity, а не на номер слота.

Просмотрены `neck-front.png`, `neck-side.png`, `neck-threequarter.png` (Cycles CPU512×640,12samples,threads2). Длинные полосы от растяжения прежнего узкого UV-strip устранены. Новые faces используют малый спокойный patch исходной neck skin, близкий к медианному тону старой кромки; исходные UV/atlas/материал не изменены. Это упрощённая кожа нижней части под воротником; границу тона и фактическое перекрытие нужно проверить в игре. Предыдущий полосатый вариант оставлен только как диагностика в `diagnostics-uv-strip/`, не источник импорта.

Peak production RSS **1.40GiB**. SHA всех FBX/GLB/blend/текстур сверены с manifest; source v4 SHA не изменился. Final manifest SHA: `e105b41d0b6ccea9021ab29ac2de9423120dc85a79775ec1cb57929ef38e58e2`.

## Не проверено

Unity-импорт, пересоздание HairShapes, фактический neck/collar стык на runtime-позе, bare/helmet native. Это следующий изолированный шаг Main. Экспорт/рендер не объявляются устранённым native finding или приёмкой владельца.

## Воспроизведение

`extend_neck.py` читает закреплённый SHA v4 blend648c4d14… и пишет только в свой каталог. Готовые/частичные canonical exports он не перезаписывает. Для повторного выполнения нужен новый пустой изолированный v5-каталог с тем же parent/source и согласованное ресурсное окно. Запуск portable Blender: `--background --factory-startup --threads 2 --python .../production-v5/extend_neck.py -- --run-after-go`.
