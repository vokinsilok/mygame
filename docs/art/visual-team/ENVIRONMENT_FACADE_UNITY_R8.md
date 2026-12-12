> Справочный материал прежнего прототипа. Ссылки на удалённые исторические проверки сняты; действующие требования — ТЗ 1.0.

# Unity-образец фасада r8 — ENV-FACADE-UNITY-010

24.10.2026. Назначенный Unity graphics + materials/technical-art implementer, без делегирования. Один статический sample расширения Zone, backend=N/A, server_id=v01-zone, ТЗ§24/32; карточка. Статус: импорт и шесть editor camera renders выполнены, самостоятельные проверки пройдены; independent review и итоговое решение владельца pending. Не готовый игровой prefab.

## Версия и перенос

Вход — [r8 handoff](../../../assets-source/visual-slice/environment/realism-v1-r8/HANDOFF.json), manifest26 SHA256 `15125b23bfdfb920a01bdc388e70d5d09b478d5a227ed55a980ce75ddd6a9999`; actual сверка26source/35dependency maps — mismatches0. Source r7 direction принят решением call_5ac36d74fe5a4b668c26f160719fc5fb, оно не принимает Unity-вариант. Паспорт/происхождение — в [пакете r8](../../../assets-source/visual-slice/environment/realism-v1-r8/PASSPORT.md). Blender generators не запускались.

Новый OBJ/MTL импортирован в `apps/unity/DevGame/Assets/DevGame/VisualSlice/EnvironmentFacadeR8/`. Новая `FacadeR8Sample.unity` создана SaveAs из read-only r7-сцены до замены модели. Стенд, метрическая рейка3м, камеры, свет и условия сохранены. Собственная копия sky material, новые reflection cubemaps256 и ambient LightingDataAssets находятся в r8. Все13материалов фасада и35PNG переиспользованы ссылками на r7 GUID; материалы/текстуры/их importer/meta не изменялись и не дублировались. Existing r7 stand/meter materials также читаются ссылками. Сохранённые13ModelImporter remaps сверены с GUID каждого r7 материала.

Unity6000.3.27f1, Built-in Standard, Linear, Metal/Apple M5. Scale1, pivot0, без добавочного поворота/смещения. Actual1mesh/1renderer/13slots,36 200tri,62 490Unityverts, bounds3.025×3.000×1.402134м, center(0,1.5,−0.333933). Результат совпадает с r7 по этим метрикам. Все arrays UV0/normals/tangents заполнены, degenerate triangles0. ImportNormals=Import, tangents=CalculateMikk, compressionOff, secondaryUV=false, addCollider=false. У исходника118parts/18 328verts; слияние и рост vertices вызваны представлением OBJ в Unity.

Обычный Standard backface culling сохранён; двусторонних материалов нет. Все2 912исправленных треугольников найдены в actual imported mesh по точному составу координат с округлением1e−5м; importer отражает OBJ X. У каждой из10деталей положительный signed volume и0несогласованных с winding нормалей. Остальные108source parts проверены куратором независимо до импорта.

## Кадры и видимость

Все шесть PNG1600×1400 фактически просмотрены автором. Они получены Unity Camera.Render, Forward/MSAA4, без композитинга/фотоподложки. Это редакторский рендер, не PlayMode/native game QA.

- Дневной общий вид, фасад, ракурс, деталь.
- Пасмурный фасад, ракурс.

Камеры/FOV/lighting повторяют финальный r7: daylight Euler(43,152,0), intensity1.1, ambient SH(0.16,0.18,0.21); overcast Euler(58,120,0), intensity0.3, ambient SH(0.20,0.22,0.24). Новые реальные cubemaps запечены по r8 геометрии. В сцене сохранено дневное состояние/ракурс. Система погоды не реализовывалась.

На основных кадрах видны наружные вертикальные наличники и тонкие полосы замазки вокруг стекла; pink/missing surfaces нет. Для машинного подтверждения сняты дополнительные GPU ID masks тех же импортированных треугольников с Cull Back/ZWrite On. Остальная непрозрачная геометрия участвует в occlusion чёрным цветом; прозрачное стекло исключено как opaque occluder. Это диагностический проход, он не меняет Standard материалы или основные кадры. У всех10деталей положительное число пикселей; даже во front-кадре присутствуют все10ID. По шести маскам суммарно: наличники78 942/279 794pixels, восемь полос замазки2 134/5 727/964/2 786/19 456/15 086/7 343/6 406pixels. Подробности по каждому ракурсу — actual report, маски — `work/visual-slice-unity/environment-facade-r8/r1/visibility/`.

Сохраняются ограничения согласованного source: поперечный повтор древесины и простой тёмный интерьер. Стекло — прежнее Standard Transparent/premultiplied approximation, не физическое Blender transmission/refraction. Direction/geometry correction не означает финальное художественное принятие.

## Проверки, failures и воспроизведение

Первый Run PID73402 exit0 импортировал/отрендерил6кадров. Маски содержали10различимых ID, но первый decoder ошибочно ожидал linear byte: Unity Color property преобразует sRGB→linear. Исходные маски/отчёт/журнал сохранены в `initial-mask-decoder/`. Первый verify-only PID73623 exit1 обнаружил ошибку helper lookup: имя назначено root, MeshFilter находится на дочернем узле; fail сохранён в `initial-verify-root-lookup/`. Минимальные исправления — декодировать реальные Color bytes и искать root через GetRootGameObjects. Второй verify-only PID73809 exit0 подтвердил10/10. Сцена и шесть Standard PNG во время обоих verify не сохранялись/не перезаписывались. Других попыток и правок source/material/settings не было.

Подготовка один раз: `python3 tools/v01/environment-facade-unity-r8/prepare.py`; guard запрещает перезапись существующего пакета/baseline. Запуск: `python3 tools/v01/environment-facade-unity-r8/run.py`, deadline240сек, actual PID/descendant ledger/exit. Проверка без save сцены: тот же инструмент с `--verify-masks`. Run защищён от существующей сцены. Не запускать authoring methods во время независимого review frozen snapshot.

Source validation, binding persistence, preservation, release, manifest, frozen snapshot. Git checkout в каталоге отсутствует; вместо Git diff сравниваются SHA256 всех13 607protected файлов до/после, включая r7source/Unity160/r8source/остальные assets/Packages/ProjectSettings. Настройки не восстанавливались; чужие файлы не правились. Все свои Editor/compiler/UPM/descendants завершены; Hub/licensing и baseline persistent MCP bridges среды оставлены. CUA/getApp не вызывался, собственных flags нет.

Client/dedicated build — N/A для isolated static art sample по карточке: runtime/gameplay/network изменений нет. Native game QA, LOD, gameplay collision, UV2, прозрачность при движении, CPU/GPU/VRAM/runtime performance и массовая расстановка остаются not-verified. Итоговый технический review по frozen manifest и показ владельцу выполняет куратор; задача не объявляется accepted автором.
