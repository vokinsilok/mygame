# S1-CONTENT — Застава / насосная

Дата: 28.10.2026. Статус: исходники и комплект переданы координатору для Unity-интеграции; T1/игровой просмотр не выполнены исполнителем.

## Фактический выход

- `assets-source/s1/zastava-pump/source/ZastavaPump.blend`, `build_content.py`: собственные редактируемые 9 моделей; `source/build_audio.py`: синтез двух петель, выстрела и сигнала детектора без сторонних сэмплов.
- `apps/unity/DevGame/Assets/DevGame/S1/Content/Models`: 18 OBJ/MTL (9 пар LOD0/1), реальные геометрические детали, без финального cube blockout. `geometry-manifest.json`: количества треугольников, Unity bounds, метры.
- `Content/Audio/Wind.wav`, `Pump.wav`: готовые петли; `CarbineShot.wav`/`DetectorPing.wav` — короткие оригинальные сигналы.
- `Content/Editor/S1ContentBuilder.cs`, `DevGame.S1.Content.Editor.asmdef`: сборка контента без владения сценой. Зависимости — UnityEditor/UnityEngine, assembly только Editor, autoReferenced false.
- Авторство/права/масштаб/коллизии/LOD/ограничения — один источник `assets-source/s1/zastava-pump/PROVENANCE.md`. Контрольные суммы поставки — `manifest-sha256.json` рядом.

## Вход для композиции

`DevGame.S1.Content.Editor.S1ContentBuilder.CreateSection()` возвращает объект участка в текущем контексте, не открывает/не сохраняет сцену. `BuildPrefab()` создаёт только `Content/Generated/ZastavaPump.prefab`, `CarbineVisual.prefab` и свои Generated/Materials. Unity menu: `DevGame/S1/Build Zastava Pump content prefab`. Повторный запуск обновляет только генерируемые результаты этого builder, не авторскую сцену. Координатору следует ссылаться из своего editor asmdef на `DevGame.S1.Content.Editor`.

Прямые дети `Anchors/`: Trader `(0,.05,6.7)`, Stash `(9,.02,-27)`, Artifact `(-2,.26,-49)`, MutantSpawn `(2,.02,-32)`, PlayerSpawnA `(-2,.08,0)`, PlayerSpawnB `(2,.08,0)`; игроки ориентированы по -Z. Насосная `(0,0,-47)`, резервуар `(8,0,-46)`. Путь идёт от безопасной заставы к -Z. Земля X±48, Z[-74,22], плоская центральная область; внешняя граница gameplay здесь не задаётся.

Мутант — `Anchors/MutantSpawn/Burrower` с импортированными LOD-детьми; перемещать Burrower целиком. Тайник — `Anchors/Stash/StashChest`; минерал — `Anchors/Artifact/ArtifactCluster`. Эти три визуала не имеют collider; hitbox/trigger/авторитет добавляет gameplay. Торговца добавляет координатор на Trader, чтобы не дублировать свой выбранный character prefab.

## Факт проверки и оставшееся

Blender 4.5.15 выполнил экспорт 9 пар OBJ/LOD и сохранил .blend; log не содержит Python exception. WAV созданы исходником. Unity исполнитель не запускал по границе владения. Компиляция builder, фактический импорт/материалы, playable коллизии, вертикальная посадка/масштаб, LOD, кадры/звук в сборке, игровой вид процедурной анимации мутанта, gameplay оружия и независимое review — работа интеграционного T1, не объявлены пройденными. Старые паспорта и старые проверки этого не доказывают. CURRENT.md, чужие сцены/ProjectSettings/Packages и voice go.sum не изменялись.

## Дополнение: процедурная анимация и подтверждённая обратная связь

Добавлен `Content/Runtime/DevGame.S1.Content.asmdef`: только UnityEngine, autoReferenced false, без зависимости от gameplay/network. Editor asmdef ссылается на него. Для интеграции runtime координатора нужна ссылка на `DevGame.S1.Content`.

- `DevGame.S1.Content.MutantMotion.SetProjection(Vector3 worldPosition, float health, bool attack)` — подтверждённая мировая позиция и здоровье в единицах сервера; health≤0 означает смерть. attack запускает выпад на переходе false→true; для следующей атаки передать false. Первый вызов устанавливает визуальную позицию без длинного перелёта. Последующие позиции сглаживаются, направление следует движению. Дыхание/шаг/хромота/попадание/смерть выполняются только над Burrower и runtime-копиями mesh, collider/anchor/root/сохранения не меняются. Builder включает Read/Write у обоих Burrower OBJ для такой деформации.
- `DevGame.S1.Content.GunFeedback.PlayShot()` — короткая отдача только mesh-детей, звук, дульный свет 55 мс и короткие частицы. Вызывает координатор после серверного подтверждения, компонент сам не стреляет и не вычисляет урон. Public `ShotClip`, `Muzzle` позволяют переопределить аудио/сокет. По умолчанию muzzle локально `(0,.045,.88)` соответствует собственной модели карабина. Builder назначает ShotClip на `CarbineVisual.prefab`.
- `DevGame.S1.Content.DetectorFeedback.PlayPing()` — локальный звук public `PingClip`, без знания о скрытых предметах; право и период сигнала определяет gameplay. `BuildPrefab()` дополнительно сохраняет `Content/Generated/DetectorFeedback.prefab` с назначенным DetectorPing.wav. Его можно добавить игроку либо перенести clip в свой HUD/audio.

`CarbineShot.wav` (0,62 с) и `DetectorPing.wav` (0,23 с) физически созданы `build_audio.py`, mono PCM16 22050 Hz. Исходник/паспорт/manifest обновлены. Код и WAV написаны; Unity/компиляция/прослушивание в сборке не запускались исполнителем. Независимое review/игровые проверки остаются в T1; новый отдельный QA-набор не создавался.

## T1: исправление белого OBJ-окружения

Нативный кадр координатора выявил почти белые грунт/строения/мутанта. Адресная диагностика сохранённых generated assets выявила префиксованные Unity имена вроде `Ground_LOD0-Earth`/`Burrower_LOD0-Skin`; старый код сравнивал их с Earth/Skin и скрывал неизвестное белым fallback. Это ошибка semantic material binding, а не подтверждение проблемы освещения.

`S1ContentBuilder.DiagnoseMaterials()` сохраняет `Content/Diagnostics/material-bindings.txt`: source usemtl, imported renderer/mesh и индексы submesh, реальные sharedMaterial names, распознанный semantic, shader/color, albedo path/GUID и sRGB, итоговые generated/prefab назначения. У Unity submesh нет собственного имени: фиксируется индекс, имя Mesh и исходный usemtl. До/после вызова координатор сохраняет отдельные снимки отчёта при необходимости.

`PatchGeneratedPrefab()` вызывает безопасный BuildPrefab и диагностику. Снимается только точный префикс basename конкретного OBJ; semantic проверяется по явному whitelist и source usemtl. Null/неизвестное имя и отсутствие обязательной фактуры завершаются явной ошибкой. Canonical материалы при каждом построении полностью обновляются на месте (GUID сохраняются); старые префиксованные generated материалы также получают правильные свойства для уже существующих ссылок. Исходные R7 материалы не изменяются. Сцена не открывается/не сохраняется builder. Неиспользуемые прежние generated assets не удаляются.

Факт этого исправления: код передан; Editor исполнитель не запускал. Вызов диагностики/патча, компиляция, actual rebuild и целевой нативный кадр выполняются координатором внутри текущего T1. До результата нельзя считать художественный дефект устранённым в игре.

## T1: ориентация вывески насосной

Нативный игровой просмотр координатора подтвердил цветные материалы после semantic fix и выявил зеркальную вывеску насосной при подходе по дороге со стороны +Z. У единственного Sign «СТАРАЯ НАСОСНАЯ» yaw изменён с 0 на 180 градусов; вывеска заставы сохраняет yaw 0. Generated prefab обновляет координатор после маршрута. Editor исполнителем не запускался; повторный кадр ориентации после патча остаётся координатору внутри T1.

## T1 canonical/actual: BlindDog и внутренняя поверхность крыши

По ZON-001 S1 использует слепого пса. Вместо кабаноподобного кандидата подготовлены собственные `source/build_blind_dog.py`, `source/BlindDog.blend`, `Content/Models/BlindDog_LOD0/1.obj` + MTL. Собачья узкая грудь/живот, длинные ноги, морда/лапы/хвост, редуцированные закрытые глаза; без кабаньих клыков и шипов. Старый Burrower/source/exports/GUID сохранены. Узел prefab остаётся `Anchors/MutantSpawn/Burrower`, а builder подставляет BlindDog mesh; MutantMotion и gameplay anchor сохраняются. Read/Write включается для BlindDog, procedural маска ног адресно адаптирована к узкому телу. Материалы используют существующие строгие семантики Skin/Metal/Ivory, без белого fallback.

Крыша насосной теперь физически замкнута: нижние плоскости/торцы на 0,10 м ниже верхних. Исправлен авторский source и существующие PumpHouse OBJ LOD0/1 без изменения .meta/GUID. MeshCollider LOD0 остаётся. Sign yaw180 уже сохранён, повторно не менялся.

Entry прежний: `S1ContentBuilder.PatchGeneratedPrefab()`; source production при необходимости: build_content.py → build_blind_dog.py. Оба Blender экспорта завершены. Editor/Unity/нормали внутри насосной/реальный вид собаки и сохранность Unity prefab fileID после SaveAsPrefabAsset не проверялись исполнителем; координатор выполняет ContentPatch и целевой нативный кадр в текущем T1.

## T1: модель детектора для первого лица

Существующий `Content/Generated/DetectorFeedback.prefab` имел только DetectorFeedback/PingClip, без mesh. Теперь `S1ContentBuilder.BuildDetectorPrefab()` добавляет собственную модель из `Content/Models/Detector_LOD0.obj`: корпус, антенна, шкала с тремя световыми сегментами батареи, кнопка/динамик/винты. Один FP mesh, без LODGroup/collider. Авторский источник `assets-source/s1/zastava-pump/source/build_detector.py`/`Detector.blend`, provenance/manifest обновлены. Остальной мир не пересобирается этим entry; прежний BuildPrefab вызывает тот же entry.

После импорта один раз вызвать `DevGame.S1.Content.Editor.S1ContentBuilder.BuildDetectorPrefab()`, затем attach `Assets/DevGame/S1/Content/Generated/DetectorFeedback.prefab` к камере: localPosition `(0.18,-0.29,0.42)`, Euler `(12,-12,0)`, scale 1. Единицы метры, +Y вверх, лицевая панель смотрит -Z к игроку, pivot снизу; высота с антенной 0,392 м. Батарейные сегменты пока статические, состояние не симулируется. Сохранён DetectorFeedback.PlayPing().

Blender выполнил экспорт/сохранил исходник. Editor не запускался, scene/S1Game не менялись. Ракурс и вид в игре не проверены.
