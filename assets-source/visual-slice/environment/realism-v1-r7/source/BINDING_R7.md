# Передача фасада ENV-FACADE-007 r7

Активный вход: `export/r7/Facade_Window_3m_r7.obj` и `materials-r7.json`. OBJ/MTL не передают весь граф Blender; источником PBR-параметров является registry по точным именам slots. Не принимать fallback MTL за настройку Unity Standard.

Единицы — метры, import scale1; source +Z-up/front−Y, OBJ +Y-up/front+Z. Общий pivot(0,0,0) — середина фасада у основания. Геометрия уже размещена в этих координатах; повторное смещение не добавлять. Для повторного Blender импорта `forward_axis=NEGATIVE_Z, up_axis=Y`.

BaseColor — sRGB; Normal — tangent/OpenGL+Y/Non-Color; AO/roughness/MetallicSmoothness — Non-Color. У packed PNG R=metallic, A=1−roughness, G/B=0. Alpha packed-карты не является прозрачностью. UV0 содержит масштаб/ориентацию древесины; tiling1,1. Фотографические maps в r5 остаются внешними зависимостями и перечислены с SHA256 в `dependencies-sha256.json`; новые maps находятся в `textures/`.

Стекло: Blender transmission1, IOR1.52, alpha1, настоящая толщина3мм. Карта roughness меняет0.045 в центре на локальный налёт у кромок. Для будущего Standard используется только исходная approximation: Transparent mode3, `_Color.a=standard_alpha=0`, packed A задаёт smoothness отдельно. Физическая рефракция Blender этим не воспроизводится. У r7 нет Unity-проверки; параметры нужно фактически проверить после назначения интегратора. MTL сохраняет физическую alpha1 и не является Standard-ready материалом.

Редактируемая сцена `ENV-FACADE-007_r7.blend` содержит исходные профили/UV/узлы материалов. `build_facade_r7.py` — рецепт двух художественных проходов; далее применены `finalize_validate_r7.py`, `seat_hardware_r7.py` и снова технический finalize. Не запускать генератор поверх согласованного/доработанного исходника. Для нового воспроизведения использовать отдельный каталог и явную адаптацию ROOT/OUT; пути в этих рецептах намеренно фиксируют рабочую среду, где получены доказательства.

Реальный повторный импорт выполнен в новой сцене `R7_ActualOBJ_Reimport_Proof`, material slots явно связаны с проверенными PBR-узлами источника; геометрия импортирована, а не оставлена из авторской сцены. Проверочная сцена сохранена отдельно в `work/visual-slice-environment/realism-v1-r7/ENV-FACADE-007_r7_REIMPORT.blend`.
