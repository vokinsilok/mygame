# Readonly Editor collider exporter / южная выборка

31.10.2026. Root уже выполнил исходный `Dump`:157 colliders, SHA S2/S3/VIS before/after совпали. По сообщению root movement v4 прошёл62steps/46.282с,759accepted/rejected0. Это отдельное evidence root. Текущая добавка `DumpSouth` — **SOURCE ONLY**, Unity/apps/сеть/БД/test не запускались исполнителем. Единственный Editor файл теперь89строк; общий private DumpTo сохраняет прежние guards. `.meta`/GUID, runtime/asmdef/framework не менялись.

Root после чтения исходника вызывает существующий Unity6000.3.27f1 (путь executable проверен только как файл):

```sh
/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit \
  -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3NavigationDiagnostics.Dump \
  -logFile /Users/vokinsilok/DevGame/work/s3-t3-navigation/exporter/unity-export-r1.log
```

Команда здесь не выполнялась. Не запускать второй Editor того же projectPath параллельно. Для другого прогона сохранить прежний log; exporter отказывает, если `work/s3-t3-navigation/scene-colliders.json` уже существует, включая атомарный FileMode.CreateNew guard. Сам ничего не удаляет и не перезаписывает.

Метод допускает только edit mode точного projectRoot выше, отказывает при любой dirty открытой сцене. Открывает только existing approved derivative `Assets/DevGame/S3/Scenes/ZastavaRoleplay_VIS_v1.unity` через OpenScene; readonly означает отсутствие Save/asset write API, отдельного read-only режима у OpenScene здесь нет. Затем Physics.SyncTransforms и перечисление Collider только этой сцены: enabled, activeInHierarchy, nontrigger. Не запускается Physics.Simulate/PlayMode; не читаются персонажи/UID/сохранения.

Исходный Dump сохраняет x[-18,18], z[-5,22] и прежнее имя JSON. Новый DumpSouth использует x[-18,18], z[-20,22] и отдельный `scene-colliders-south.json`; оба метода вызывают один private DumpTo. Выборка — пересечение world AABB, **без фильтра поY/имени/типу**. Floor/roof/крупные bounds сохраняются; root planner должен учитывать min/maxY и реальную высоту capsule. Это AABB диагностика: для MeshCollider она не равна точной геометрии поверхности. Нефинитные bounds приводят к отказу, а не тихому исключению.

JSON сохраняет предложенный контракт:

```text
{scene, author_sha_before, author_sha_after, selection, colliders:[
  {path,type,layer,layer_name,component_index,collision_type,
   min:{x,y,z},max:{x,y,z},center:{x,y,z},size:{x,y,z},
   box:null|{center,size},transform:{position,rotation:{x,y,z,w},lossyScale}}
]}
```

`author_sha_before/after` — **словари scene asset path→SHA256** для S2 `ZastavaSurvival`, авторской S3 `ZastavaRoleplay` и VIS-производной. Проверяются перед чтением/после него и в finally; любое изменение bytes отвергается. Post-open dirty сцена также отвергается. При исключении/ненулевом CLI exit выходной JSON не считается успешным evidence, даже если успел появиться; failed файл не удалять ради passed.

`path` содержит полную иерархию с sibling index, `component_index` различает несколько Collider на одном объекте. `type` — BoxCollider/MeshCollider/etc; `collision_type` — static/kinematic/dynamic по attached Rigidbody. `box.center/size` — локальные; transform.position/rotation/lossyScale — world. Векторы/числа экспортируются явно через existing Newtonsoft, без рекурсивной сериализации Unity objects.

Нет SaveScene/SaveAssets, изменения материалов/настроек, импорта/скачивания, записи в CURRENT или управления controller85330. Единственный Debug.Log — count/path JSON после успешной SHA проверки. Новая южная выборка и предлагаемое размещение30 пока SOURCE ONLY; исходный Dump/v4 отмечены отдельно выше.


## Новый южный dump: команда root

```sh
/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit \
  -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3NavigationDiagnostics.DumpSouth \
  -logFile /Users/vokinsilok/DevGame/work/s3-t3-navigation/exporter/unity-export-south-r1.log
```

Output строго `work/s3-t3-navigation/scene-colliders-south.json`, CreateNew без overwrite. Старый JSON не изменяется; старый Dump по-прежнему отказывает из-за существующего `scene-colliders.json`. Новый метод исполнителем не запускался. Controller85330/персонажи/Gather stock не затронуты. Южные ворота и цели(-8,-12)/(8,-15) находятся за нижней границей старого dump: их проходимость по нынешнему файлу **не подтверждается**, нужен DumpSouth + root movement-only.

## Отдельное SOURCE-ONLY предложение initial30 для нового sustain/load

Основание — существующий `scene-colliders.json`,157 записей, SHA256 `a1ead32915148019f161290b7d210dfd15349b7f4dba46889dfa8a354f76487a`. Фикстура, текущие данные и позиции существующих персонажей не менялись.

Исходная6×5 сетка `x=-3.125+1.25*(i%6), z=10+1.25*floor(i/6)` пересекает мастерскую. Точные AABB из JSON:

| Collider | X | Z | Y |
| --- | --- | --- | --- |
| Building Foundation | −10.15..3.14999986 | 3.85000038..14.15 | −0.09..0.22 |
| Building RightWall | 2.67999983..3 | 4.14999962..13.85 | 0.239999771..3.88 |
| Building BackWall | −10..3 | 13.68..14 | 0.239999771..3.88 |
| Prop Workbench | −4.5..−0.3000002 | 9.59..10.41 | 0.0250000954..1.075 |
| Указатель услуг / Столб | 1.43..1.57 | 13.7300005..13.87 | 0.0299999714..2.53 |

24 исходных центра лежат в footprint Foundation. При консервативном круге r0.4 и body-height препятствиях до2.2м, с опорными низкими поверхностями отдельно,12/30 центров попадают в Workbench/RightWall/BackWall/столб (indices0,1,2,5,11,17,18–23). Это геометрический source анализ, не результат spawn/load.

Предпочтительный кандидат — **две группы по15 в южной открытой части двора**, сохраняя центральный проход к предполагаемым южным воротам:

```text
X-columns = [-6.25, -5.0, -3.75, 3.75, 5.0, 6.25]
Z-rows    = [-4.375, -3.125, -1.875, -0.625, 0.625]
для i=0..29: x=X-columns[i%6], z=Z-rows[floor(i/6)]
Y: пока НЕ выбран — подтвердить фактическую опорную высоту/clearance, не копировать1.12 вслепую.
```

Все30 XZ вместе с r0.4 занимают x[-6.65,6.65],z[-4.775,1.025], целиком внутри старого coverage. Минимальная дистанция между центрами1.25м. Между занятыми поверхностями центральный просвет6.7м; для центра ещё одной capsule r0.4 остаётся x[-2.95,2.95] (5.9м). Общий span центров12.5×5м, диагональ13.46м: это один локальный участок, не50активных клиентов.

Offline расчёт по **всем негрунтовым AABB, без Y отбрасывания** дал0 пересечений с кругом r0.4. Ближайший — низкая AwningFoot Collision[22], bounds x[-4.54999971,-4.15],z[1.5999999,2]: минимальная дистанция центра1.053862м, запас после r0.4≈0.653862м. Ground_LOD0 и GEO_Ground_* рассматриваются как опорные mesh-поверхности, не сплошные объёмы их AABB; иначе гигантский terrain bounds ошибочно закрыл бы весь двор.

Компактная альтернатива — те же Z и X[-3.125,-1.875,-0.625,0.625,1.875,3.125]: также0 известных негрунтовых AABB пересечений (r0.4), но между персонажами у x≈0 узкий проход, поэтому для service/gather трафика две группы предпочтительнее.

Это только предложение XZ. Ground_LOD0 имеет общий bounds Y0..2.069803, он не даёт высоту в каждой точке и не доказывает отсутствие дыр/наклонов. Перед новым **firstprepare** нужны root review южного dump, фактическая высота/капсула/geometry overlap и bounded native smoke; к старому run размещение не применять. Координаты20 остальных initial actors, маршруты сквозь южные ворота и spawn/load50 здесь не утверждаются. Никаких новых assets/imports для этого предложения не требовалось.
