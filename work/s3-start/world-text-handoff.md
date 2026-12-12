# S3/T3 — world text: handoff

30.10.2026. Статус: **написано, source-ready; не скомпилировано, не импортировано и не проверено в игре**. Предыдущая остановка снята новым назначением координатора после approval `VIS-2026-10-30-v1`: `assets-source/design-approval/VIS-2026-10-30-v1/APPROVAL.json`, `ownerDecision=approved`, `implementationAuthorized=true`, решение владельца «да нормально». Принятый дизайн не означает готовность реализации или T3 GO.

Прочитаны актуальные CURRENT/карточка S3/профиль content, целевые `S3Builder.Sign/Text` и `S3WorldPresentation.Label`, approval. Причина дефекта подтверждена координатором в native; исполнитель native-кадр и игру самостоятельно не проверял. Физическая двусторонняя табличка уже состоит из двух отдельных TextMesh yaw0/yaw180 с разносом .09 м; этот handoff их геометрию не меняет.

## Файлы и идентичность

Все asset paths ниже относительно `apps/unity/DevGame/`.

| Новый файл | GUID / назначение |
| --- | --- |
| `Assets/DevGame/S1/Runtime/S3WorldText3D.cs` и `.meta` | `5ab0e90f1b2b4bdf9f0f5ef7cba22878`, `DevGame.S1.S3WorldText3D` |
| `Assets/DevGame/S3/Content/Shaders/S3WorldText.shader` и `.meta` | `1fb7f220a7584dc7a31d353fa9597154`, shader name `DevGame/S3/WorldText` |
| `Assets/DevGame/S3/Content/Shaders.meta` | `e386dbe9b8fb4c9db9748e90b51e0ad6`, новый каталог; расширение scope разрешено координатором |

Новый шейдер — авторский DevGame, внешних текстур/шрифтов/пакетов нет. Атлас берётся из уже назначенного TextMesh.font; в S3 используется Unity `LegacyRuntime.ttf`.

## API

`S3WorldText3D` — обычный MonoBehaviour без `ExecuteAlways`, billboard и обращения к камере. Публичные сериализуемые поля:

- `TextMesh Target` — целевая надпись; при отсутствии runtime пытается взять TextMesh на том же GameObject.
- `Shader ShaderTemplate` — явная asset reference на указанный shader. `Shader.Find` и fallback отсутствуют.
- `float Width`, `float Height` — максимальные размеры **в локальных единицах родителя TextMesh**; при unit scale S3 это метры панели. Ноль/неположительное/нефинитное значение отключает ограничение по соответствующей оси.
- `void Configure(TextMesh text, Shader shader)` — сохранить target/shader и, только в запущенной игре на не-server сборке, применить материал. Width/Height задавать **до** вызова. Для повторного fit после изменения текста/шрифта/лимитов вызвать Configure повторно.

Fit использует `Renderer.localBounds.size`, умноженный на модуль исходного `TextMesh.transform.localScale.x/y`; коэффициент `min(1, Width/width, Height/height)` равномерно уменьшает исходный localScale. Значение fontSize в мировые единицы не пересчитывается. Проверка bounds идёт в LateUpdate максимум8 кадров после apply или события перестройки шрифта. Если пригодных bounds нет, цикл заканчивается с warning; размер не заявляется исправленным. Авторский pivot/anchor/yaw не меняются. Размеры X/Y предполагают существующие панели S3 с yaw0/180; произвольный наклон или shear родителя специально не пересчитываются.

Материал создаётся из ShaderTemplate во время игры, `_Color=white`, цвет текста приходит из vertex color TextMesh; `_MainTex` берётся из `Target.font.material.mainTexture`. Запрос символов сохраняет текст/кириллицу исходного Font. `Font.textureRebuilt` обновляет ссылку на атлас и планирует повторный bounded fit. Подписка снимается в OnDisable/OnDestroy, уничтожается только собственный материал; прежний sharedMaterial восстанавливается, если renderer всё ещё использует собственный материал. Общий Font.material не изменяется и не уничтожается. Повторный Configure не накапливает материалы или уменьшение масштаба.

В Edit mode Configure сохраняет только refs/поля, временный материал не создаётся и существующий sharedMaterial не переписывается. Поэтому предпросмотр вне Play может оставаться на исходном GUI font material. Runtime материал не является `.mat`-ассетом. Serialized ShaderTemplate должен сохраняться в сцене/компонентах, чтобы его inclusion не зависел от Shader.Find или Always Included Shaders.

При `UNITY_SERVER` lifecycle, поиск TextMesh/font/renderer, shader/material создание и font event полностью исключены препроцессором. Configure только сохраняет переданные refs.

Шейдер: `Cull Back`, `ZTest LEqual`, `ZWrite Off`, `Blend SrcAlpha OneMinusSrcAlpha`; альфа берётся из font atlas, RGB — vertex color × `_Color`. Нет GUI always-on-top, Cull Off, URP dependency или пакетов. Отсечение стен/панели требует их обычного depth-writing материала; прозрачные поверхности без depth этот шейдер отдельно не исправляет.

## Хуки интегратора — ещё не выполнены

1. В Editor загрузить shader через `AssetDatabase.LoadAssetAtPath<Shader>("Assets/DevGame/S3/Content/Shaders/S3WorldText.shader")`; отсутствие считать ошибкой. В новой производной S3-сцене прицельно обойти только надписи S3-поддерева; исходную S2-сцену не переписывать.
2. Для каждого существующего TextMesh добавить/взять `S3WorldText3D`, задать Width/Height, затем вызвать `Configure(textMesh, loadedShader)` и сохранить сцену. Для каждой стороны физической панели — `Width=panelWidth-.12f`, `Height=panelHeight-.12f`; сохранить обе надписи и существующий yaw/разнос. Компоненты сохранят ссылку на shader asset.
3. При последующих изменениях `S3Builder.Text/Sign` интегратор передаёт фактические размеры панели в helper после назначения TextMesh.font/text/размеров. В Editor не создавать временные материалы и не подменять ими сериализованный sharedMaterial.
4. В `S3WorldPresentation` интегратор добавляет сериализуемый Shader field, назначает тот же shader asset на компоненте сцены и сохраняет. В `Label`, внутри существующей non-server ветви после заполнения TextMesh, добавляет helper, задаёт ограничения и вызывает Configure. Для названия/выхода бункера из начального назначения: Width=4, Height=.5; для остальных физических надписей — размеры их панели/доступного места.
5. Существующие `font.material`/`p.Font.material` не модифицировать и не уничтожать. GUI sharedMaterial может оставаться исходным Editor reference; в игре helper заменяет только renderer своей надписи. Сам shader сохраняется по asset reference, GraphicsSettings/Always Included Shaders в этой поставке не меняются.

## Проверка и границы

Выполнен только адресный просмотр новых исходников и `.meta`: public API, depth/cull/blend, server guard, ограничение fit, событие atlas и cleanup. Компиляция, импорт, shader compilation, кириллица/стороны/depth/fit в Unity, lifetime при scene unload и результат на Mac/Linux/Windows **не проверены**. Нужен целевой runtime просмотр перед/за каждой стороной панели и за стеной, длинные строки/бункер, перестройка динамического атласа, повторный вход/выход сцены.

Существующие scene/Builder/WorldPresentation/manifest/GraphicsSettings не изменены. Unity, сервисы, тесты, native и делегирование не запускались. Исходный отсутствующий production-WIP до approval не восстанавливался; новый код создан только после разрешения. Файлы вне списка выше и этого handoff свободны для назначенных координатором владельцев; общим shader-каталогом координатор пользуется также для независимого ground shader, к его файлам исполнитель не обращался. После handoff перечисленные новые файлы свободны для интегратора, исполнитель их дальше не меняет без нового назначения.
