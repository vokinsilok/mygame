# OwnerKolyaGenericV1 — редактируемый animation source

CHAR-GENERIC-SAMPLE-001,23.10.2026. Собственные curves/двухзвенный IK, созданные агентом по поручению владельца. **Не mocap и не производный CMU motion:** файл CMU не получен, ASF/AMC/BVH в этом пакете нет. acquisition.json сохраняет неудачную защищённую попытку, внешние motion bytes не использовались. Не отключалась проверка TLS, новые зависимости не ставились.

Тело/одежда — готовая заказная модель владельца по CHAR-OWNER-001, не агентный скан/скульпт. Права/атрибуция принятого source сохраняются. Его source44/Unity144, rig-v1 и failed calibration не менялись. Источник статического FBX: apps/unity/DevGame/Assets/DevGame/VisualSlice/Content/OwnerKolyaV1/source/VaranBan_KolyaGastroler/KolaGastroler.fbx. В Unity используется побайтовая Generic-копия с той же иерархией/skin bindings.

Редактируемые материалы:

- AUTHORING.json — параметры циклов, единицы/периоды/геометрия опоры; Idle4сек, Walk1.2сек,30Гц, stance62%,travel.48м,swing.075м, visualSpeed.6451613м/с.
- Idle-keys.json / Walk-keys.json — реальные полные локальные position/quaternion keys по168jnt-трансформам, включая закрывающий sample. Это конечные ключи, не перечень будущих движений. Их можно редактировать/импортировать в AnimationClip; Unity.anim тоже нативно редактируемы в Animation window.
- AuthoringTool.cs — точная копия использованного Editor-авторинга; PreviewDriver.cs — изолированный демонстрационный драйвер. Не импортировать эти архивные копии поверх уже существующих Unity-классов с теми же именами.
- Экспорт: apps/unity/DevGame/Assets/DevGame/VisualSlice/Content/ModelPorting/OwnerKolyaGenericV1/{Idle.anim,Walk.anim,Sample.controller,GenericSample.prefab}. Анимированный FBX/Blender actions не создавались; экспорт здесь — реальные Unity.anim/контроллер и ключевые данные, а не новые клипы в исходном FBX.

Прямой Generic Transform animation, без HumanPose/Humanoid/reference-pose retarget. Два клипа используют исходную иерархию. Root motion off, носимые предметы/хват/сетевой controller не добавлены. Генератор использует IK только при авторинге и сохраняет ключи; runtime IK/BakeMesh нет. Постоянные каналы сведены к двум ключам с допуском1e−6; траектории сохранены.

Walk — медленная ходьба, не весь locomotion. Геометрическая опора задаётся на плоском полу и визуальной скорости sample, не меняет скорость gameplay. Перенос таза направлен к опорной ноге; запечённая высота пола не заменяет terrain IK. В idle — мягкая стойка, дыхание/взгляд; кисти слегка согнуты с сохранением исходной thumb-chain. Генерируется реальная анимация принятой модели, новая процедурная модель не создавалась.

Первоначальная версия была излишне присевшей; исправлена высота таза в средней опорной фазе. Исправлено зеркальное направление бокового переноса. Записи предыдущих проходов остаются в work как история, не final. Source/Unity manifests и фактические проверки — work/model-porting/owner-kolya-generic-v1/HANDOFF.md. **Художественная приёмка владельцем и независимый QA ожидаются.** Другие тела/retarget/оружие/переходы игровых скоростей/performance не приняты.
