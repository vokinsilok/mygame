# REALISM-ENV-001-r6 — binding нового ведра

Активный registry — `materials-r6.json`, ключи совпадают с material slots `export/r6/Bucket_32cm.obj`. Все13 прежних записей r5 сохранены точно, в том числе стекло `standard_alpha0.0`/roughness0.12. Добавлены только `Bucket_GalvanizedPaint_r6` и `Bucket_BareZinc_r6`; рукоять использует прежний `Weathered_WindowTimber`. Общий контракт Standard описан в неизменённом `STANDARD_BINDING.md` r5. В этой версии импортировать только новое ведро; фасад/контекст r5 не требуют замены.

| Канал/параметр | Назначение |
|---|---|
| `maps.BaseColor` | `_MainTex`, sRGB on. Новая карта записана как albedo, без AgX/теней/освещения; `_Color` RGB1,1,1 у атласного материала |
| `maps.Normal` | `_BumpMap`, tangent OpenGL+Y, TextureType NormalMap, sRGB off; `_BumpScale=0.6` у корпуса, прежнее значение для дерева; `_NORMALMAP` |
| `maps.MetallicSmoothness` | `_MetallicGlossMap`, sRGB off, **пространственный metallic R**, **smoothness A=1−roughness**, G/B0; `_GlossMapScale=1`, `_SmoothnessTextureChannel=0`, `_METALLICGLOSSMAP` |
| `maps.Roughness` | Проверочный linear-источник; отдельно в Standard не подключать. A packed map уже инвертирована по каждому пикселю |
| `maps.AO` | `_OcclusionMap`, sRGB off/G. Новый атлас содержит1: контактные тени даёт реальная геометрия/освещение, они не запечены в albedo |
| `base_color_tint` | Только tint/fallback для соответствующего материала; не умножать albedo корпуса повторно на цвет краски |
| `metallic`/`roughness_fallback` | Scalar fallback при отсутствии карт; у корпуса пространственные значения берутся из карт, не назначать всей краске metallic0.84 |

У открытого цинка metallic около0.84, у оставшейся краски/коррозии близок к0; переходы находятся в R. Крепёж имеет собственную однотонную packed карту16×16 (metallic≈0.82/smoothness≈0.64). Это Opaque-материалы. Стекло остаётся отдельным Transparent-материалом r5: `_Color.a=standard_alpha0.0` не имеет отношения к A MetallicSmoothness≈0.88 и к Cycles transmission/IOR.

Атлас2K: внешняя стенка U0..1/V0.53..0.98, внутренняя V0.27..0.48, днище — planar disk charts, кромки/торцы имеют отдельные полосы и швы. У внешней стенки около2000–3100px/m, внутри около1450–2100px/m, диск около1670px/m; плотность отличается по осям/деталям. UV0 уже подготовлена: material tiling1,1; `tile_m=1` — метаданные, не дополнительный масштаб. Mesh normals импортировать, tangents вычислять MikkTSpace. Не использовать прежний UV-pass r4 как доказательство новой геометрии — новый отчёт находится в `evidence/bucket-validation-r6.json`.

Фасад/контекст/окно и их карты/registry r5 прежние. Наблюдение двух skinny tangent vertices фасада остаётся открытым и не исправляется этим ведром. Новые maps не требуют HDRP/ShaderGraph или runtime API. Standard-передача ещё требует назначенного Unity-импорта/просмотра; Blender Cycles не исполняет Standard shader.
