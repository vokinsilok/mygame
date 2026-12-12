# Настройки head/hands v1

Схема — сериализуемые `S3HeadHandsV1Builder.Settings`. Все `sha256` обязательны, 64 hex; внешний source лучше задавать абсолютным путём. Скрипт проверяет все исходные хеши до импорта и повторно до/после сохранения производной сцены. `sourceScene` и `sourcePrefab` — Unity asset paths из изолированного проекта, не абсолютные пути. Отсутствующий/неверный resource оставляет прежний S2 fallback.

```json
{
  "sourceScene": "Assets/DevGame/S3/Scenes/S3_Meshy_S3B.unity",
  "sourceSceneSHA256": "<64 hex>",
  "outputScene": "Assets/DevGame/S3/Content/HeadsHandsV1/Scenes/S3_Meshy_S3B_HeadHandsV1.unity",
  "headLods": [
    {"source":"/abs/HumanHead_LOD0.fbx","sha256":"<64 hex>","meshName":"HumanHead_LOD0"},
    {"source":"/abs/HumanHead_LOD1.fbx","sha256":"<64 hex>","meshName":"HumanHead_LOD1"},
    {"source":"/abs/HumanHead_LOD2.fbx","sha256":"<64 hex>","meshName":"HumanHead_LOD2"}
  ],
  "leftLods": [
    {"source":"/abs/Left.fbx","sha256":"<64 hex>","meshName":"Left_LOD0"},
    {"source":"/abs/Left.fbx","sha256":"<64 hex>","meshName":"Left_LOD1"},
    {"source":"/abs/Left.fbx","sha256":"<64 hex>","meshName":"Left_LOD2"}
  ],
  "rightLods": [
    {"source":"/abs/Right.fbx","sha256":"<64 hex>","meshName":"Right_LOD0"},
    {"source":"/abs/Right.fbx","sha256":"<64 hex>","meshName":"Right_LOD1"},
    {"source":"/abs/Right.fbx","sha256":"<64 hex>","meshName":"Right_LOD2"}
  ],
  "headMaterials": [
    {
      "name":"Human head PBR",
      "albedo":{"source":"/abs/HumanHead_albedo.png","sha256":"<64 hex>"},
      "normal":{"source":"/abs/HumanHead_normal.png","sha256":"<64 hex>"},
      "roughness":{"source":"/abs/HumanHead_roughness.png","sha256":"<64 hex>"},
      "mask":{"source":"/abs/HeadSkinHairMask.png","sha256":"<64 hex>"},
      "normalScale":1,
      "roughnessScale":1
    },
    {"name":"NeckCap","baseColor":[0.55,0.38,0.28,1],"roughnessScale":0.7}
  ],
  "leftMaterials": [{"name":"Left slot 0","baseColor":[0.2,0.2,0.2,1]}],
  "rightMaterials": [{"name":"Right slot 0","baseColor":[0.2,0.2,0.2,1]}],
  "headLodTransitions":[0.10,0.035,0],
  "handLodTransitions":[0.55,0.22,0],
  "held":[
    {
      "template":"Food",
      "sourcePrefab":"Assets/DevGame/S2/Content/Generated/HeldFood.prefab",
      "sourceSHA256":"<64 hex>",
      "leftPose":{"position":[0,0,0],"euler":[0,0,0],"scale":[1,1,1],"visible":false},
      "rightPose":{"position":[0,0,0],"euler":[0,0,0],"scale":[1,1,1],"visible":true}
    }
  ]
}
```

Пример сокращён: `held` должен содержать ровно пять уникальных `template`: `Food`, `Water`, `Bandage`, `RepairKit`, `Medkit`. У Medkit source — уже существующий Meshy `HeldMedkitGameplay.prefab`. `headMaterials`/`leftMaterials`/`rightMaterials` должны иметь точное число material slots в каждом соответствующем LOD, в исходном порядке. Числовой cap-цвет выше — иллюстрация схемы, не утверждённый оттенок; Main берёт его из производственного материала. Материал с albedo требует normal/roughness, у текстурированной головы также mask. Для однотонного материала достаточно `baseColor` (RGB или RGBA), без выдуманных UV/карт. Текстурированные материалы рук используют ту же структуру PBR; их mask необязателен и по умолчанию чёрный.

Положения, Euler-градусы и положительные масштабы — локально относительно старого `LeftArm`/`RightArm` motion anchor; не камера. `visible` по умолчанию `true`; `false` скрывает только новый arm child. Source anchors/TRS/ссылки `S2UsePresentation` сохраняются. Все старые renderer вне `ItemRoot`, включая соседние arm LOD, отключаются, их LODGroup не могут включить их обратно. Предмет внутри `ItemRoot` остаётся прежним.

`meshName` выбирает точное имя MeshFilter GameObject или Mesh. Можно трижды указать один FBX. Без селектора принимается единственный mesh, иначе ищется суффикс `_LOD0/1/2`. Статические меши запекают полный FBX transform в метры; head проверяет высоту 0.18–0.36 м и наличие нулевых/ненулевых scalp vertex R. Все три LOD должны иметь UV0/normals и статический MeshFilter. Риг/Animator из FBX не копируются.

В новом prefab `Resources/DevGame/HeadsV1/Male.prefab` находятся три статических LOD, каждый с восемью общими вариантами scalp. Style 0 — исходный mesh; остальные меняют только вершины с R>0, displacement ограничен 0.02 м. `hair % 8` выбирает форму, `hair >= 8` — второй tint. Под шлемом используется style 0, fused hair остаётся. RG texture mask ограничивает tint кожи/волос; глаза/зубы с RG=0 неизменны. Tone0 имеет multiplier 1, остальные тона нормализованы по прежнему Skin0. Albedo/normal сохраняются до 4k (руки тоже, если исходник 4k); roughness — до 2k; mask — 4k linear/uncompressed. Лимит не увеличивает меньшие исходники. Последний LOD принимает порог 0, чтобы голова/руки не исчезали вдали. Shader — Built-in Standard surface.

Запуск вручную координатором: `DevGame.S1.Editor.S3HeadHandsV1Builder.Run`; аргумент Unity `-headHandsConfig /abs/config.json`, иначе `PreviewProject/HEAD_HANDS_V1.json`. Только подготовка, без сборки/игры. Повторный запуск обновляет собственные Generated assets с сохранением GUID. Исходная scene не сохраняется; override получает только производная под HeadsHandsV1. Семь medicines (`Saline`…`Antibiotic`) ссылаются на новый Medkit. Остальные overrides/fallback fields/Rifle не изменяются.

`DevGame.S1.Editor.S3HeadHandsV1Builder.Review` (или `S3HeadHandsV1Preview.Run`) требует graphics device, читает тот же config и уже готовые assets. Создаёт только несохранённую PreviewScene: head front/side, helmet front/side на CharacterTemplate/jnt_head, Food/Water/Medkit t0/.5/1 через существующий `SetProgress`. Результат: 13 PNG, `contact-sheet.png`, `REVIEW.json` в новом `integration/editor-review-UTC`. Это примерка в Editor, не игровой PASS. Шлем ставится как прежний S2 equipment: +0.065 м по up, собственный forward −Z. Template bounds/head bone и кадры со bounds фиксируются в JSON.

Cleanup Review использует `S2RenderClone.Create` (только Transform/Renderer/кости), без добавления `S2AvatarCosmetics`. Вызов `FaceForward` статический и Mono не создаёт. Собственные временные меши очищаются `DestroyImmediate` после закрытия PreviewScene; runtime `OnDestroy` косметики не вызывается, логи не подавляются.


## Коррекция chirality и посадка шлема после первой примерки

`MeshInput.reflectX` — optional boolean, по умолчанию false. При true используется ровно `Scale(-1,1,1) * selectedFilter.localToWorldMatrix`; normals, tangents и winding проходят общий путь с этим matrix. Это корректирует X-отражение Unity FBX, не переписывая исходный FBX/UV. Для текущих девяти head/L/R LOD Main ставит true. `IMPORT_RECEIPT.meshImports` фиксирует source SHA, selector, LOD, reflectX, determinants, итоговые bounds и trianglesPerSubmesh. Material order не меняется автоматически: для текущей головы submesh0 — NeckCap, submesh1 — skin/head; config должен передавать `[cap, skin]`.

Корневое optional поле `"helmetFit":{"upOffset":0.045,"scale":[1.08,1.08,1.08]}` создаёт `Generated/Equipment/FittedHelmet.prefab`: новый root с identity TRS, вложенный старый Helmet template с `localPosition += Vector3.up * upOffset` и `localScale *= scale`. Назначается только `presentation.Helmet` новой outputScene. Старые Helmet prefab/.meta остаются защищены SHA; исходная сцена, runtime attachment +0.065 м, `S2EquipmentPresentation`, gameplay/RPC/statistics не меняются. При отсутствии helmetFit прежняя ссылка Helmet сохраняется. Валидация: finite, offset от −0.20 до +0.20 м, каждый scale от 0.5 до 1.5.

Receipt содержит `helmetFit` с исходным prefab/SHA, новым prefab, настройками и prefab-space bounds. Review читает новый template из outputScene и отдельно фиксирует `helmetTemplate`, `helmetBoundsCenter`, `helmetBoundsSize` на фактической посадке, помимо объединённых head+helmet bounds кадров. Source-only follow-up не выполнял повторный Editor-прогон.
