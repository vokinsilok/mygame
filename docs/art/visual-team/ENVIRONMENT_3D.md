# VIS-002 — ENVIRONMENT-KIT-1.0.0

22.10.2026. Авторская поставка закончена в назначенной области implement; **integration/review/QA/owner acceptance pending**. Компонент Zone/sample, backend N/A, server_id N/A для производства. Направление — утверждённый VIS-DIR-001-v1; направление не заменяет приёмку экспортированного/импортированного результата.

Передача Unity-владельцу: [HANDOFF](../../../assets-source/visual-slice/environment/HANDOFF.json), [паспорт](../../../assets-source/visual-slice/environment/PASSPORT.md), [SHA-256 manifest](../../../assets-source/visual-slice/environment/manifest-sha256.json). OBJ/PNG/materials/исходник v1 зафиксированы, при последующей корректировке нужна новая версия; исходная карта/terrain/Unity Assets/scenes/замороженные builds не менялись. Единственный владелец размещения/импорта/сцены — назначенный Unity-чат.

Выполнено:12 собственных объектов,33 реальных OBJ LOD0/LOD1/collision,24 материала и72 PNG PBR. Геометрия метрическая, Y-up; фронт дома -Z, дорога вдоль Z; каждый pivot на опорной поверхности. Экспорт включает UV0 и явные normals. Редактируемый авторский источник — `v1/source/build_environment.py`; OBJ также доступны для прямого редактирования в 3D-редакторе. Состав и точные bounds есть в handoff. Дома имеют оштукатуренные стены с геометрическими проёмами, рамы/переплёты/подоконники, закрытые двери/ступени/навес, гофрированную кровлю/конёк/карнизы/трубу/водосток, цоколь и участки кирпича. Это наружный набор, игрового интерьера/открывания ворот нет.

| Объект | LOD0 triangles | LOD1 triangles |
|---|---:|---:|
| cottage_ivory | 6716 | 2186 |
| cottage_sage | 7788 | 2218 |
| cottage_clay | 5884 | 2138 |
| fence_picket_4m | 903 | 351 |
| gate_closed_34m | 1024 | 448 |
| shed_timber | 2728 | 488 |
| woodpile | 576 | 396 |
| road_asphalt_12m | 16 | 16 |
| utility_pole | 324 | 324 |
| birch_young | 30672 | 9548 |
| shrub_wild | 10296 | 3072 |
| grass_verge | 1234 | 240 |

В сумме68161 triangles для одного экземпляра каждого LOD0. Число не является профилем100×100м сцены; LOD-переходы/материалы/батчинг/память требуют измерения в Unity. Нормаль PNG — tangent OpenGL+Y, MetallicSmoothness R/A; Standard/Builtin-compatible назначения заданы в `v1/materials.json`. Модель содержит несколько submesh/material, окна непрозрачные, foliage геометрическое и двустороннее без зависимости CullOff. UV2/ветер/сезонный shader не подготовлены. У простых road/pole LOD1 совпадает с LOD0 из-за уже малого числа полигонов.

Авторская проверка выполнена на фактическом экспорте отдельно от генератора: `python3 work/visual-slice-environment/validate_exports.py` → passed,33 OBJ и72 PNG, вырожденных faces/неверных индексов/неконечных значений/несогласованных нормалей/неизвестных material refs нет. Отчёт: [export-validation.json](../../../work/visual-slice-environment/export-validation.json). Все PNG реально декодированы Pillow12.2, не проверены только по именам. Генерация выполнена Python3.14/Pillow12.2 без новой установки библиотек; seed зафиксирован в исходнике.

Фактический дополнительный просмотр: Blender4.5.15, штатный OBJ importer (forward -Z, up Y), Cycles CPU,24 samples/3threads,1600×1000. [Контрольный рендер](../../../work/visual-slice-environment/environment-kit-v1-preview.png), [редактируемая контрольная сцена](../../../work/visual-slice-environment/environment-kit-v1-preview.blend), [отчёт импортёра](../../../work/visual-slice-environment/blender-import-report.json), [лог](../../../work/visual-slice-environment/blender-render-final.log). Финальный render завершён за15,25с renderer-времени по логу, фактическая сцена92 mesh objects; это контрольный авторский просмотр и иллюстративная композиция, **не Unity и не независимый review**. Portable Blender/checksum/codesign/notarization проверил отдельный character-производитель, куратор получил его отчёт и разрешил использовать binary; environment-автор не изображает эту проверку собственным/независимым approval.

Материалы/геометрия оригинальные, созданы автором в рамках поручения DevGame; внешние модели/текстуры/фотографии/DayZ/Tarkov-ассеты не импортировались. Референс использован как направление. Паспорт содержит происхождение, инструменты, параметры материалов и ограничения. Blender-просмотр не менял frozen OBJ/PNG.

Предложение100×100м записано в `v1/assembly-placement-proposal.json`: условная локальная XZ-система, без мировых координат и изменения географии. Прямая дорожная накладка не предписывает выравнивать terrain; интегратор согласует форму/высоты со существующей дорогой. Фундамент/ступени/стены имеют упрощённые collider meshes; крыши/навесы визуальные, листва/кусты/трава без collider. Границы порогов LOD — предварительные. Производственные бюджеты и игровой проход подтверждает Unity/QA.

Следующий владелец: Unity-интегратор привязывает materials, проверяет ориентацию/масштаб/нормали/тангенсы/коллизии рядом с обоими телами, создаёт отдельный sample и actual client screenshot. Root назначает независимого reviewer/QA по стабильному снимку. Не выполнены environment-автором: Unity import/builds, реальный игровой/автомобильный маршрут, дневной/ночной свет/туман, LOD popping, GPU/CPU/VRAM/draw calls, независимое review/QA и решение владельца. Визуальную задачу не объявлять принятой до фактического Unity-показа и ответа владельца; остальную карту этим набором массово не оформлять без следующего поручения.
