# S4: NavMesh bootstrap исходников

21.11.2026. **Изолированное предложение, active не изменён. Не скомпилировано, не проверено тестами/в игре, не применено.** Unity/build/Editor, БД, SQL и сервисы исполнитель не запускал. Исторический source21 не использован вместо current baseline.

Writer: `/root/s4_rebase`. Входы зафиксированы до правки в `BASELINE.json` и `preimages/`. Выходы — `proposed/`, четыре адресных `patches/`, полные before/after/patch/meta SHA в `PINS.json`. Новых C#/.meta/GUID нет. Все четыре active файла на последней сверке совпали с before SHA; Root применяет только при повторном совпадении, без перезаписи более свежих изменений.

## Что изменено

- `Runtime/S4SurfaceTileContent.cs`: публичные `NavMeshData Navigation`, `Vector3 NavigationPosition=zero`, `Quaternion NavigationRotation=identity`, `NavigationReady`. Явный `BindNavigation()` вызывается только loader после проверки runtime collision marker; в Editor и OnEnable регистрации нет. Навигация visual tile не регистрируется. При disable/destroy удаляется только собственный `NavMeshDataInstance`, глобальный NavMesh не очищается. Изменение привязанного asset/transform либо потеря instance снимает readiness.
- `Runtime/S4SurfaceStreaming.cs`: сохраняет проверенный marker в Part, добавляет реальный bind до Ready, проверяет NavigationReady при collision/nav readiness. Горизонтальный `IsNavigationReady()` не использует preload radius как вертикальную сферу. `CollectNavigationTileIds()` проверяет обязательный footprint и считает также соседей, которые обычный Schedule загрузит из-за PreloadMeters. Нет замены существующих targets, pin owner или загрузчика.
- `Runtime/S4PopulationContent.cs`: `PrepareNavigationAsync(bootstrap,profiles,lifetimeToken)` строит ограниченный corridor plan, ждёт реальные collision/nav tiles и выполняет исходные SamplePosition≤0.5м и CalculatePath/PathComplete. Дополнительно проверен участок последняя migration→первая: runtime циклически обновляет MigrationIndex. Snapshot публикуется в RAM только после всех проверок; seed/world writes отсутствуют. Все свои pins снимаются в finally при успехе/ошибке/deadline/cancellation.
- `Server/S1Dedicated.cs`: ожидает preflight после RestoreS3World и до PrepareS4PopulationContent/RestoreS4PopulationHost/StartServer, только при S4WorldEnabled. Прежний durable recovery/restore порядок и S3 no-op сохранены.

## Границы и snapshot

Шаг corridor ≤min(tileMeters/2,320м), pin radius=step/2+2м. Проверяются все промежуточные участки origin→migration и замыкание циклической migration, не только endpoints. Максимум2048 уникальных pins,2048 route segments,192 collision tiles (и не больше MaximumResidentScenes),180с monotonic deadline. Tile budget включает штатный preload соседей; изменение PreloadMeters/MaximumResidentScenes во время preflight даёт явный отказ. Ожидание через Task.Delay25мс с lifetime token, без Task.Run/Unity в фоновом потоке/новых сервисов.

До успешного preflight `ReadDens` отказывает. После него каждое чтение пересверяет:

- current world/bootstrap identity, manifest SHA и revision;
- все authored Den GUID/profile bindings/capacity/XYZ/порядок migration;
- NavMeshAreaMask/OpaqueLayers и полный набор16 profile keys (dictionary key=profile.Key).

Возвращается новый read-only массив с отдельными PopulationDen и отдельными Migration списками. Внутренний snapshot наружу не передаётся. Health/speed/attack и другие live stats профиля в geometry signature не включаются. Редактирование authored geometry/keys не игнорируется: следующий ReadDens отказывает; дальние уже выгруженные tiles сами по себе cache не инвалидируют. Прежний `Signature(dens)` для durable population совместимости оставлен по прежней схеме, новый RAM cache signature отдельный.

## Контракт изготовления карты для Root

Каждый collision tile должен содержать сохранённый NavMeshData asset в marker.Navigation. При world-space bake источников — NavigationPosition=zero и NavigationRotation=identity, без повторного смещения tile origin. На visual tile Navigation не нужен и не регистрируется. Пустой/непривязанный collision asset блокирует tile, не превращается в Ready.

Bake должен соответствовать существующим runtime NavMesh запросам с area mask; они не используют отдельный NavMeshQueryFilter/agent-type routing. Стыки/links должны фактически давать PathComplete после загрузки corridor. Нет автоматического создания links или предположения о соединённости соседних datasets. Авторские waypoint должны описывать нужный corridor; путь, требующий более широкого обхода, честно откажет, пока маршрут/production inputs не исправлены.

## Проверка и риски

Выполнены только чтение/самопросмотр исходников, изготовление diff и SHA-сверка четырёх preimages/proposed/current. Unity GUID/.meta не менялись; новые отсутствуют. C# компиляция, реальные bake/nav seams, timeout/cancellation/unload/reload и игра не запускались — это работа Root/единыйТ4. Массовые нагрузки/soak остаютсяТ5.

Ограничение192 tiles намеренно даёт явную ошибку слишком большого одновременного startup corridor. Уже resident/иные pinned collision сцены используют общий бюджет загрузчика: при невозможности освободить место preflight достигает bounded deadline, а не объявляет готовность. Данные мира/UID/деньги не меняются. Это source package, не QA/GO или независимый review.
