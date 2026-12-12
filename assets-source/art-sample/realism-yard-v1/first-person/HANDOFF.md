# Передача realism-fp-v1

Source-only работа завершена в одной области `assets-source/art-sample/realism-yard-v1/first-person/`. Активные Unity Assets, сцены, пакеты, S3/UI и CURRENT не менялись. Blender-рендеры не являются кадрами игры.

## Стабильные входы

- `source/realism-fp-v1.blend` — редактируемые руки с rig, составной UR-26, PBR, выделенная FP камера и освещение производственного просмотра. Текстуры рядом в `textures/`; пути blend относительные.
- `export/realism-fp-v1.fbx` — переносимые skinned arms + отдельные gun meshes/pivots/sockets, хват в bind/default pose, проигрывать клип не нужно. Экспорт без студийных камер/света и без animation baking.
- `export/carbine-lod0.obj`, `export/carbine-lod1.obj`, `export/carbine.mtl` — статичное оружие, буквально Unity XYZ metres; пригодно для отдельного импорта и проверки геометрии. LOD1 decimation, не авторская ретопология.
- `MATERIALS.json` — schemaVersion1, pathBase repo-root, точные `materialName` FBX, scalar свойства и прямые PNG `maps.BaseColor/Normal/MetallicSmoothness`. Standard R=metallic/A=smoothness готов; color-space явно задан. `SOURCE_MATERIALS.json` — исходные абсолютные/относительные пути/каналы/происхождение.
- `CAMERA_AND_SOCKETS.json` — метры, оси, bounds, FP pose, хват, Muzzle/ADS/Eject и движущиеся pivots. `POSES.json` — честно обозначенный transform blocking без обещания полноценных кистевых clips.
- `ASSET_PASSPORT.md` — права, состав, LOD, ограничения.

## Подключение

Камера origin/+Z/+Y, FOV70, near0.025. Один импортированный production root поставить относительно камеры в origin; внутри уже размещены `FP_ArmsRig` в camera-relative координатах и `WeaponRoot` с camera-relative(.19,−.17,.36). Не повторять этот offset на обёртке. Для одних только gun meshes/OBJ использовать контракт world bounds: OBJ уже содержит этот camera-relative offset.

FBX экспорт `-Z forward/Y up`; Blender source forward+Y/upZ. Если Unity importer даёт другой forward, исправить единый import wrapper по фактическому native изображению и сокетам, не вращать игровую камеру/мир. Численно проверяемый источник ориентации — `CAMERA_AND_SOCKETS.json` и literal-Unity OBJ. Gun/arms должны перемещаться общим root при показе. Тонкая настройка clipping/ощущения размера остаётся за игровым просмотром.

ModelImporter: Generic rig; хват уже rest pose; preserve до8 influences (Custom/maxBonesPerVertex8 или Unlimited), иначе default4 изменяет skinning. Руки ~10k vertices и48 bones. В FBX только реально использованные четыре owner material slots; вся голова/штаны/обувь исключены.

`MagazinePivot` содержит `Magazine`, `MagazineFlute_*`, `MagazineFloorplate`; `BoltPivot` содержит `Bolt`, `Bolt_Groove_*`. Эти parents двигают полные сборки. Остальные exact sockets: `WeaponRoot`, `RightHandGrip`, `LeftHandGrip`, `Muzzle`, `Eject`, `ADS`, `RearIron`, `FrontIron`, `TriggerPivot`. Trigger — отдельный mesh; пока не переподчинён TriggerPivot и требует установки pivot при полноценной анимации.

Для материалов не интерпретировать исходные packed напрямую. Owner source Rrough/Gmetal, gun ORM RneutralAO/Grough/Bmetal; готовые MetallicSmoothness уже учитывают это. AO neutral1. BaseColor sRGB, normal и MetallicSmoothness linear. NormalMap import tangent+Y сверить фактически. Для glass Transparent, reticle emissionColor из JSON. Текстуры Repeat. Исходные UV сохранены, атлас не пересобирался.

## Производственный просмотр и воспроизведение

`preview/fp-hold.png` — Blender камера первого лица; `preview/production-closeup.png` и `preview/right-side-inspection.png` — крупные планы реальной mesh. Производитель фактически открыл изображения, проверил сторону кадра, посадку магазина, наружное положение пальцев, текстуры. Очевидные найденные ошибки исправлены. Внешний игровой импорт и независимый QA этим не заменяются.

Из корня DevGame: `work/tools/blender-visual/Blender.app/Contents/MacOS/Blender --background --factory-startup --disable-autoexec -t 2 --python assets-source/art-sample/realism-yard-v1/first-person/source/build_first_person.py`, затем `python3 assets-source/art-sample/realism-yard-v1/first-person/source/prepare_unity_materials.py`. Один bounded Blender, CPU2 threads. Исходник owner-kolya только читается, пакет полностью воспроизводим. Рабочая сводка `source/build-report.json`; лог сборки в `source/build.log`.

Написано/экспортировано и просмотрено производителем в Blender. Unity импорт, сборка, игровой просмотр, T-гейт, независимое review и приёмка владельцем здесь не выполнялись.
