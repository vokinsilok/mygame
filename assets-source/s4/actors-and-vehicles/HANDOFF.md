# S4: существа и транспорт — стабильный рабочий экспорт

21.11.2026. Пакет предназначен для интеграции Unity. Это **не финальная художественная приёмка, не игровой PASS и не готовый S4**. Все 16 профилей ZON-001 и 9 семейств VEH-001 имеют реальные редактируемые BLEND, FBX, материалы и три фактических LOD. У каждого существа есть armature, веса и пять клипов. Изображения — студийный просмотр Blender.

Корень путей в `MANIFEST.json`, `MATERIALS.json` и вложенных `asset.json` — эта папка. Полные файлы/хеши/размеры/число треугольников находятся в `MANIFEST.json`; сводная таблица — `METRICS.md`. Никаких активных Unity Assets, сцен, .meta/GUID, S1/S3 исходников или сохранений исполнитель не менял.

## Входы и авторство

Канонические роли: `docs/spec/14-zone.md:ZON-001` и `docs/spec/12-vehicles.md:VEH-001`. Проверены profile/model keys и модельные контракты S4 из CompositionNext/source-21. Транспортная иллюстрация VIS-2026-10-30-v1/09 использована для гражданских семейств и палитры; она не трассировалась и не переносилась в текстуры. Существующие S1 BlindDog и human-v2 осмотрены как сведения о качестве/анатомии, их сетки не копировались и не менялись. Весь поставленный mesh/rig/keyframe/pixel content создан внутри пакета; внешних загрузок, моделей из игр и платных API нет. Права описаны в `LICENSE.txt`.

`create_content.py` — редактируемый авторский исходник моделей. `create_pbr.py` — исходник собственных PBR-карт с seed21112026; он использует numpy, имеющийся в bundled Python Blender. BLEND — самостоятельные редактируемые сцены моделей, сжатые без потери данных. Подробный provenance карт — `materials/pbr/PROVENANCE.json`.

## Масштаб и импорт

Метры, identity root с именем profile/model key. В Blender +Z вверх, -Y вперёд, +X вправо; FBX `axis_forward=-Z`, `axis_up=Y`, `global_scale=1`, `FBX_SCALE_UNITS`, без leaf bones. В Unity ожидаются +Y вверх/+Z вперёд; импортёр обязан сопоставить фактические размеры с `bounds_unity_m` и сохранить scale1. Точный рост геометрии может отличаться от gameplay height (например, рога лося и дополнительная голова химеры); не выводить gameplay hitbox из имени модели.

Фактический повторный импорт всех 25 FBX в пустые Blender-сцены выполнен после экспорта. Осмотрены identity roots, отсутствие посторонних roots/мешей, UV, доступность текстур, количество мешей, armatures/actions, веса LOD0 и вложение глаз в сиденья. В реимпортированных Death проверены укладывание и понижение Pelvis; отдельно проверено следование оружия зомбированного падению. JSON и логи: `work/s4-integration/content-production/export-inspection.json`, `fbx-confirmed-inspection-15.log` и `RELEASE.json`. Это осмотр interchange, не Unity и не игровой тест.

Особенность повторного просмотра Blender4.5: импортёр автоматически выводит edit-bone `connected=True` для одиночных цепей, подавляя валидные FBX LclTranslation кривые, а переключение action требует явного action slot. Для визуального осмотра во временной сцене отключены только эти выведенные bone connections и назначен соответствующий slot; FBX/BLEND не переписывались. Реальные location/quaternion кривые совпадают с исходником (`death-channels.json`); world-up dot в финальном Death каждого FBX≈0.0508, Pelvis опускается на0.072–1.2м. Unity не использует Blender edit-bone connections; фактический playback в Unity всё равно проверяет интегратор.

Исправлена найденная ошибка раннего прототипа: очистка через select-all пропускала скрытые LOD. Текущий генератор явно удаляет все объекты только своей временной сцены, а итоговые FBX пересозданы и реально reimported. Ранние изображения/экспорты не использовать как подтверждение; стабильные хеши — только текущий MANIFEST.

## Существа

Пути: `actors/<profile>/<profile>.blend` и `.fbx`. Профили: blind-dog, flesh, boar, tushkano, rat, snork, bloodsucker, psy-dog, bayun, horned-elk, zombified-stalker, burer, controller, poltergeist, chimera, pseudogiant.

`Armature` — Generic skeleton. `Root` остаётся неподвижным; `Pelvis/Spine/Head`, конечности и дополнительные цепи зависят от анатомии. `Body_LOD0/1/2` — skinned meshes, разделённые общими bone chains. Ложных пустых LOD нет; значения topology записаны после decimation. У зомбированного отдельно `Weapon_LOD0/1/2` под `AimPivot`. Это собственный условный служебный карабин, без маркировки и внешнего weapon asset.

Клипы: `Idle` 1–72, `Walk` 1–32, `Run` 1–20, `Attack` 1–36, `Death` 1–48, 24fps. В FBX фактически присутствуют пять actions на armature; импортёр может добавить префикс имени Armature. Loop включить для Idle/Walk/Run, выключить для Attack/Death. `applyRootMotion=false`. Веса LOD0 нормированы (до3 influences), детали жёстко привязаны к анатомической кости; Unity должен ограничить и нормировать влияния нижних LOD своим принятым режимом.

`AimPivot` — отдельный child анимированной Spine (зомбированный) или Head (остальные); bind-world forward +Z после импорта. Поворот через world LookRotation поддерживается. У зомбированного он действительно владеет rigid weapon meshes и следует падению в Death; у контроллера находится у лица, у остальных — на соответствующей анатомической высоте. Искать Transform по имени рекурсивно внутри модели. `WeaponRecoilBone` — дополнительная кость, не ссылка S4PopulationReplica.AimPivot.

Root создаёт prefabs, AnimatorController и NetworkObject/S4PopulationReplica. Параметры: `PopulationState` Int, `AttackStage` Int, `AttackKind` Int, `Health` Float, `Carcass` Bool. Root назначает реальные query colliders/kinematic bodies и OpaqueLayers; генератор не объявляет эти gameplay-компоненты готовыми.

Для **bloodsucker и psy-dog все материалы всех Renderer** должны поддерживать `_PopulationOpacity`. FBX/Standard shader сам не создаёт этого свойства. Нужен соответствующий shader проекта с сохранением текстур и управлением opacity. Декои/маскировка/урон/пси остаются серверным gameplay; модель их не реализует.

## Транспорт

Пути: `vehicles/<model>/<model>.blend` и `.fbx`. Модели: car, offroad, truck, bus, motorcycle, quad, bicycle, boat, helicopter. Места соответствуют исходным S4VehicleSettings: 4/5/3/24/2/2/1/4/6. `Seat_00` — водитель; каждая `Eye_##` является дочерней своей `Seat_##`. `Exit_##` — кандидат выхода, который сервер обязан проверить геометрией. Камера у легкового авто проверена студийным видом из фактической Eye_00; изображение дороги создано только для preview и отсутствует в FBX.

`Wheel_##` — отдельная полная сборка шины, tread/rim/hub с origin в центре колеса. `WheelAnchor_##` — тот же центр; `wheel_rigs` хранит radius/width/steering/slot `wheel-N`. У truck/bus6колёс, у двухколёсных2. Ранее найденный поворот tread вокруг общего origin исправлен. Физический WheelCollider создаёт Root; вращение mesh — вокруг локальной +X в Unity после проверки импорта.

`SteeringWheel` — объединённый rim+spokes с origin в `SteeringPivot`; у motorcycle/quad/bicycle — `SteeringHandlebar`. У helicopter отдельные MainRotorBlade_0..3/MainRotorHub и TailRotorBlade_0..1, origins соответствуют `MainRotorPivot`/`TailRotorPivot`. У boat отдельные PropellerBlade_0..2 и `PropellerPivot`. При группировке в Unity сохранять текущую мировую позицию mesh либо обнулять localPosition только после переноса в соответствующий pivot. Винты/стекло содержат тонкие поверхности: назначить двусторонний материал по принятому renderer-контракту.

У моторных семейств есть EngineService/BatteryService/FuelService/FluidService; у bicycle этих узлов нет. CargoAnchor задан для всех. У лодки есть три Buoyancy anchors. Массы, draft и collision recommendations записаны как исходные авторские предложения, не доказанный баланс или физический PASS. Расходы топлива/жидкостей и collision-energy параметры Root задаёт явно; из геометрии они не выводятся.

Root создаёт NetworkObject, Rigidbody, S4VehicleServerMotor/S4VehicleReplica, ссылки seat/eye и реальные compound colliders; сохраняет модельные model_id и server seat count. Коллизии корпуса исключают сиденья, приборы, стекло и вращающиеся blades; шины работают через WheelCollider. Не ставить MeshCollider на каждый визуальный предмет. Три визуальных LOD собраны списками мешей в manifest; create/assign LODGroup остаётся интегратору. Многочисленные статические детали можно объединить по материалам в производном runtime asset с сохранением авторского BLEND и механических pivot meshes.

## Материалы и просмотр

`MATERIALS.json` содержит реальные image/node bindings осмотренных BLEND. `materials/pbr/` — собственные1k BaseColor, NormalGL, Roughness и Metallic для кожи/короткой шерсти, краски и резины. BaseColor — sRGB, остальные карты — linear; NormalGL — tangent +Y. Дополнительные cloth/steel/bone/lamp/glass материалы имеют собственные256px BaseColor или константу и явно заданные roughness/metallic. Это не сканированные или фотограмметрические материалы.

Обзоры: `previews/actor-overview.png`, `vehicle-overview.png`, `actor-poses.png`. Отдельные lead изображения — `blind-dog.png`, `car.png`, `car-driver.png`; по5реальных pose кадров каждого существа — `previews/poses/`. Снимок выбранного кадра не доказывает плавность цикла в игре.

## Художественные ограничения и непроверенное

Пёс и легковое авто прошли адресную доводку после личного просмотра Root и признаны пригодными для интеграции, без окончательного принятия. Прочие модели — различимые рабочие адаптации ролей со значительно упрощённой анатомией/одеждой/поверхностями. Часть семейств использует общий rig; лица, кисти/пальцы, фолды одежды и силуэт кузовов требуют дальнейшего art review. Коробчатость авто остаётся ограничением, «финальное Tarkov-качество» не заявлено.

Нет facial/finger rig, IK/contact correction, ретаргета Humanoid, root motion, ragdoll, audio/VFX, входа/выхода водителя или сетевых компонентов в моделях. Нет Unity-import inspection, материала в фактическом renderer, LOD-переходов, камера/клиппинг/стопы/attack timing в реальной игре, игровых коллизий, стриминга и кадров S4. Нет измерений большого онлайна. Всё это остаётся интеграцией и T4/T5 по текущему поручению.

Экспорт и осмотр выполнялись одним ограниченным Blender worker:2threads, лимит RSS4GiB и20минут на запуск; фактические peaks/deadlines и коды выхода сохранены в run proof JSON. Unity, клиенты, БД, тестовые наборы и сервисы исполнитель не запускал. Фоновых агентов, автоматизаций и goals не создано.
