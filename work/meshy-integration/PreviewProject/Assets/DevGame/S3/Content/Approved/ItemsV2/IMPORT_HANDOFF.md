# ItemsV2 — подключение в S3

30.10.2026. Frozen источник: `assets-source/art-sample/item-models-v2/`, SHA256 его `SHA256SUMS` — `1c27755d1fd246314dd8030987cfa903c04424fa6ecd0ce743d778b530984f20`. Арт-поставка не изменена. Root просмотрел contact sheet и выбрал v2 для первой интеграции. Отдельное принятие владельцем или проверка в игре не заявлены.

## Вызов root

После своего EnvironmentPolish вызвать единственный новый метод:

```csharp
DevGame.S1.Editor.S3ApprovedItemImporter.Apply();
```

Batch entry: `-executeMethod DevGame.S1.Editor.S3ApprovedItemImporter.Apply`. Меню: `DevGame/S3/Import approved ItemsV2 (prefabs and sprites only)`.

**Это prefabs-only этап. ApplyScene() не реализован; сцены, S2PresentationController и прочие действующие ссылки не назначаются.** `Apply()` не открывает/не сохраняет игровые сцены; временные объекты префабов собирает в отдельной preview scene и закрывает её в finally. Данные мира, gameplay, активные prefab, package/manifest и авторские GUID не меняются. Метод пишет только новую `Assets/DevGame/S3/Content/Approved/ItemsV2/**` и импортные настройки девяти PNG в новой `Assets/Resources/DevGameItems/**`.

`IMPORT.json` содержит точные типы/templateId, пути и SHA70 исходных файлов. Метод сверяет SHA перед импортом, enum — с живым S1ItemTemplate; нет fallback к чужому изображению/материалу. Повторный вызов сохраняет пути/GUID уже созданных **этим** методом материалов/префабов.

## Результат Apply()

- `Materials/IT2_*.mat`:16 StandardPBR материалов, BaseColor sRGB, normal/MetallicSmoothness/AO Linear; NormalGL без green flip, MS.R=metallic/MS.A=smoothness. AOstrength0.4, normalStrength из source, textureScale1: физический tiling уже в UV. MS-alpha не считается прозрачностью. PBR1024 uncompressed, Repeat/Trilinear+mipmaps.
- `Prefabs/Visual/{Food,Water,Bandage,Medkit,RepairKit,ArmorVest,Helmet}.prefab`:1м, два настоящих LOD, без Collider/rig/network/gameplay; LOD0 .35, LOD1 .07. Входные FBX импортируются с FileScale/globalScale1, importNormals/Mikk tangents, без cameras/lights/animation/colliders. Метод проверяет размер LOD0 по source bounds с допуском1.5%/1мм и требует полное соответствие материалов.
- `Prefabs/World/<Item>.prefab`:та же геометрия/LOD + один консервативный BoxCollider по точному `Collisions/<Item>.json`. Это pickup-коллизия, не armor/body hitbox.
- `Prefabs/HeldPrototype/Held{Food,Water,Bandage,Medkit,RepairKit}.prefab`:копия действующего S2 Held, где заменён только ItemRoot на новый visual/LOD0; прежние руки, UsePose и полный localTRS ItemRoot сохранены. В сцену эти прототипы **не назначены**.
- `Resources.Load<Sprite>("DevGameItems/" + itemType)` возвращает один из девяти Sprite после успешного вызова. SpriteSingle/FullRect/Center/100PPU/sRGB/InputAlpha/None compression512, Clamp/Bilinear, no mipmaps/ReadWrite. Имена Food9,Water10,Bandage11,Medkit12,RepairKit18,ArmorVest28,Helmet29,M70030,Ammo30832; полный mapping — `IMPORT.json` и `SourceEvidence/ICONS.json`.

M700 и .308 здесь представлены только точными готовыми Sprite. Оружейные/FP модели не копируются повторно и M700Gameplay.prefab не перезаписывается. Отдельные collision FBX не требуются runtime: точный primitive descriptor уже скопирован. Source `.blend` остаются в frozen art-поставке.

## Held/gear — что сверено

Файла S2Hands.cs в текущем проекте нет. Действующий контракт найден в `S2ContentBuilder.BuildHeld`/`S2UsePresentation`: ItemRoot(.09,−.19,.42), arms(0,−.39,.32), Euler(68,0,0), UsePose Eat/Drink/Wrap/Treat/Repair. Новый held prototype копирует фактический старый prefab и его ссылки/TRS; значения не воспроизводятся по памяти и не умножаются на новый масштаб.

`S2EquipmentPresentation` крепит vest/head к существующим костям с offsets−.28/+ .065 и сам собирает LODGroup из renderclone. Для будущего назначения использовать **Visual** ArmorVest/Helmet, чтобы не переносить pickup Collider. Новая геометрия отличается от S2, поэтому grip/поворот/посадка на реальных руках и персонаже **не проверены и не назначены**. Root связывает их в своей VIS-производной только после native просмотра. Базовую/авторскую сцену этот импортёр не открывает.

## Ограничения и выполненная проверка

Source-only:9PNG и70 staged-входов сверены с frozen source. Выполнена целевая C#компиляция нового Editor-файла против Unity6000.3.27f1 reference assemblies + существующих DevGame.S1/DevGame.S2.Content, без запуска Unity/игрока/сервисов/тестов. `COMPILE.log` — результат компилятора, не игровой импорт. В Unity Apply() ещё не вызван, реальные `.mat/.prefab/.meta` пока не произведены этим этапом.

Standard не реализует физические transmission/IOR Blender: PET/вода получают корректный alpha/PBR Standard, но прозрачность/сортировка требуют native просмотра. Проверить tiny-label alpha clip, освещение ткани/металла, силуэты/UI размер, LOD-переходы, FPS/память и grip/gear посадку в текущем T3. Ни компиляция, ни исходные Blender-картинки этот игровой результат не подтверждают.

`INTEGRATION_SHA256SUMS` фиксирует новый Editor-файл, IMPORT.json, staged данные и этот handoff; `.meta`/генерируемые `.mat/.prefab` появятся только при root Unity импорте и этим source snapshot не заявлены.

Адресная поправка после failed Mac14: для **всех PBR-карт и всех9 Sprite** импортёр явно выставляет `textureShape=TextureImporterShape.Texture2D` перед `SaveAndReimport`, независимо от неполного начального `.meta`. NormalMap/Default/Sprite сохраняют свои роли. `.meta` и GUID вручную не перезаписаны; Mac14 завершился до ItemApply. После этой двухстрочной поправки Unity/компиляция/тесты исполнителем не запускались; повторный импорт выполняет root.
