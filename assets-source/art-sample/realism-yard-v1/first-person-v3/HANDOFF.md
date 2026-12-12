# Передача realism-fp-v3 — M700

30.10.2026. Готова source-only производная: **CC0 M700 Stein Games вместо UR26**, анатомические руки v2 с новым двуручным хватом. Frozen v1/v2, vendor, Unity-пакеты, игровые сцены и сохранения не менялись. Игровая проверка остаётся у координатора.

Стабильные входы: `source/realism-fp-v3.blend`, `export/realism-fp-v3.fbx`, `MATERIALS.json`, `CAMERA_AND_SOCKETS.json`, `POSES.json`. Контрольные суммы — `FREEZE.json`; фактические метрики/производственные наблюдения — `source/production-report.json`. Права и происхождение — `ASSET_PASSPORT.md` и `../vendor/stein-m700/PROVENANCE.md`.

## Модель и хват

Авторский FBX: 2 mesh, 10774 vertices, 12594 triangles, 18bones; действительные weighted BOLT/TRIGGER/SAFETY и внутренние magazine/bullet bones. Размеры в исходном масштабе: 1.057369×0.065789×0.192010м по длине/ширине/высоте. Геометрия, фаски, нормали, UV0 и детали дерева/металла оружия сохранены. Новый LOD не изготовлен.

Руки взяты из готового v2, без повторного извлечения из персонажа: 10041 vertices, 48bones, до8 influences, исходные UV/цвет/normal и metallic0-коррекция. Кисти повернуты под наклонную деревянную шейку/тонкое цевьё; правый указательный выпрямлен вдоль ложи, большой левой противопоставлен остальным пальцам. Сохранены длины фаланг; кисти не масштабировались. Forearm length ratio справа0.993/слева0.937. Локальные поверхностные пересечения кистей исправлены по actual mesh оружия с зазором0.8мм; детализация поправок — production-report. Это постановка одного bind хвата, не универсальная анимационная система контакта.

## Камера и материал

Одна обёртка FBX относительно камеры в origin, rotation identity, scale1. Внутри уже `WeaponRoot(.16,-.17,.42)`; повторно этот offset на обёртку не добавлять. Увеличение forward относительно v2 учитывает настоящую длину деревянного приклада. Камера +Z вперёд/+Y вверх, **verticalFOV70**, near0.025. В Blender проверено `angle_y=70.0000065°`: lens вычислен от sensor_height, а не только от общего поля angle. Метры, Blender +Y вперёд/+Z вверх; исходный M700 смотрел −Y, его rig повернут180°Z под единый WeaponRoot. Экспорт стандартный Blender `-Z forward/Y up`; итоговую Unity-ориентацию подтвердить native просмотром.

`MATERIALS.json`: schemaVersion1, repo-relative `maps`, точные слоты `FP_M700` и четыре `MI_*` рук. BaseColor — оригинальная `T_SniperR700_C.png`, sRGB. Авторский MAOR: **Rmetal/GAO/Bsmoothness**; готовый `T_M700_MetallicSmoothness.png` сохраняет **R=source.R, A=source.B**, повторной инверсии нет. AO — source.G в grayscale RGB; Normal/MS/AO linear, NormalMap import. Общие arm PNG из v1/v2 не дублируются.

Ориентация normal проверена двумя actual Cycles-рендерами при одинаковых камере/свете. **Сохранён оригинальный RGB, green flip выключен**: у варианта Gflip нарушаются согласованные скругления зубьев планки и винтов, появляются чередующиеся ломаные блики. Это решение по прямому сравнению, не предположение по имени UE-пакета. Диагностические PNG — `preview/normal-comparison/`; `source/normal-comparison.json` содержит вспомогательные mixed-derivative показатели, они дали неоднозначный результат и не использованы как единственный критерий. Файл `textures/T_M700_Normal_YFlip_Candidate.png` — только отвергнутый диагностический кандидат, в MATERIALS/production shader не включён. Итоговый Unity tangent basis ещё требует просмотра.

## Затвор и ограничения анимации

`MagazinePivot` отсутствует. **Магазин фиксированный**, его выпадение/смену из UR26 не переносить. `BoltPivot` — точка поиска, один этот empty не двигает геометрию. Двигается **реальная bone `M700_WeaponRig/WPN_308SNIPER/ANCHOR/BOLT`**; учитывать фактическую parent/rest matrix после Unity-импорта. Производственная демонстрация: Blender bone localY rotation+65°, затем localY location+.092м. В пространстве WeaponRoot это подъём вокруг +Z и отвод вдоль−Z. `POSES.json` даёт только последовательность локального механизма и отдачи.

`v3-bolt-open-demo.png` показывает реальное изменение weighted geometry; исходник и FBX оставлены в закрытом rest pose. Кисти в этой демонстрации не отпускают ложу и не тянут рукоять. Полноценные reload/bolt-hand interaction, досылание/выброс с логикой патронов, authored Idle/Aim/Fire clips не изготовлены. Серверных патронов/урона/инвентаря нет. Отдельного оптического прицела и целика в исходнике нет; ADS — линия фронтальной мушки/планки, нужна native настройка.

## Производственный просмотр

Фактически просмотрены финальные `preview/v3-production-closeup.png`, `v3-right-side.png`, `v3-fp-hold.png`; отдельно проверен открытый затвор. Это Blender Cycles CPU2threads, 1600×1000, 40samples (затвор32), **не кадры Unity/игры**. Blender prepare/build/export завершились exit0. UV рук сохранены; готовые каналы сверены с исходными PNG.

Воспроизведение: из корня DevGame выполнить `python3 .../first-person-v3/source/prepare_materials.py`, затем bounded Blender `--background --factory-startup --disable-autoexec -t 2 --python-exit-code 1 --python .../first-person-v3/source/build_v3.py`; просмотреть PNG, затем тем же Blender `source/export_v3.py`. Открывать/исполнять UE-проект для этого не требуется.

Написано/экспортировано/просмотрено в Blender. Не выполнены Unity import/build/native проверка ориентации, skinning, tangent, clipping, ADS и материалов в свете двора, производительность/LOD, T3, независимое review и приёмка владельцем.
