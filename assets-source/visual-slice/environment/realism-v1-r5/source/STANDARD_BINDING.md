# REALISM-ENV-001-r5 — точный контракт материалов

`materials-r2.json` — объект: ключ равен имени material slot в OBJ/Blender, значение содержит `shader`, `maps`, scalar-параметры и исходный asset ID. Это новый контракт данного образца; старый importer ENVIRONMENT-KIT-1.0.0 не обязан его понимать. Unity-интеграция назначается куратором после freeze; environment-автор не правил общий importer.

| Канал JSON | Standard property / импорт |
|---|---|
| `maps.BaseColor` | `_MainTex`, Texture2D sRGB, Repeat, без запечённого контрольного освещения |
| `base_color_tint` | `_Color` RGB-множитель; если отсутствует —1,1,1 |
| `maps.Normal` | `_BumpMap`, TextureImporterType.NormalMap, tangent OpenGL+Y; `_BumpScale=normal_strength`, keyword `_NORMALMAP` |
| `maps.MetallicSmoothness` | `_MetallicGlossMap`, sRGB **off**, metallic **R**, smoothness **A**, `_GlossMapScale=1`, `_SmoothnessTextureChannel=0`, keyword `_METALLICGLOSSMAP` |
| `maps.AO` | `_OcclusionMap`, sRGB off; PNG grayscale/RGB одинаковые каналы, Standard берёт G; начальная `_OcclusionStrength=0.5`, подтвердить по Unity-кадру |
| `maps.Roughness` | Авторский/проверочный источник; в Standard отдельно не подключать. Готовая smoothness уже равна **1−roughness** в A MetallicSmoothness |
| `maps.Height` | Сохранённый авторский исходник. Не включать автоматически parallax/tessellation в Unity; грунт уже имеет небольшой запечённый mesh displacement |

MetallicSmoothness PNG действительно подготовлены для каждого материала, включая однотонные. Диэлектрики R=0; окрашенный/окисленный металл R=0.02, поскольку краска и оксид не являются чистым проводником; открытые стальные крепежи R=0.83. G/B=0. Для материалов без Roughness-карты A=1−`roughness_fallback`; BaseColor берётся из `base_color_tint`, normal flat если карты нет. Это физический выбор автора, не автоматическое определение металла по цвету.

Текстуры сканов2K имеют физическую плитку `tile_m` по vendor metadata. Атлас фасада4K соответствует3м. UV0 уже учитывает эти размеры: **не умножать `_MainTex_ST` повторно на tile_m**, оставить1,1. Для рам r2 UV берётся внутри одной доски с направлением волокон по длине детали; торцы/боковины не имеют вырожденной линии UV. Нормали mesh импортировать, tangents вычислять MikkTSpace. UV2/lightmap, коллизии/LOD и реальная производительность в этом proof ещё не подготовлены.

`Dusty_WindowGlass`: Standard **Transparent** mode3, `_Color` RGB из `base_color_tint`, **`_Color.a=standard_alpha=0.0`**; ZWrite0, SrcBlend=One, DstBlend=OneMinusSrcAlpha, keyword `_ALPHAPREMULTIPLY_ON`, очередь3000. Это отдельная калибровка Standard: в малой сцене она сохраняет отражения Transparent/Fresnel и тёмную полость окна. Значение0 выбрано куратором по фактическому Unity-сравнению `work/visual-slice-unity/realism-lookdev/glass-rough012/glass-alpha000.png` с `glass-alpha024.png` при roughness0.12/MSAA4; у0.24 виден серый диффузный слой. Доказательство находится вне этого пакета, новый Unity-прогон r5 автор не выполнял.

**Не смешивать три независимых параметра:** `standard_alpha=0.0` задаёт только `_Color.a`; **A MetallicSmoothness=224/255≈0.88** кодирует smoothness=1−roughness0.12; Cycles в неизменённом Blender source использует transmission1/IOR1.52/roughness0.12 и Alpha1. Это не одинаковая физическая модель и не полная рефракция Standard. Старое неоднозначное поле `standard_base_alpha` удалено из активного registry. MTL `d 0.0` передаёт тот же fallback, но полноценное отражающее стекло требует JSON-binding Standard и окружения, а не одного MTL opacity.

OBJ/MTL содержит точные albedo/normal/roughness ссылки, но полный Standard binding всегда берётся из JSON. Комментарии `# Standard_MetallicSmoothness_RA`/`# Standard_Occlusion` в MTL не являются исполняемым importer. Фактический Blender OBJ-import дополнен явной привязкой material slots к этому registry; отчёт перечисляет отсутствующие binding, если они обнаружены.
