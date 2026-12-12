# Контракт приобретения транспорта VAC1

Единственный авторитет — существующий dedicated world и его S3Work/WorldTransaction. Отдельных HTTP/store сервисов нет. Это контракт исходников; реальное исполнение не проверено.

## Авторские входы

`S4VehiclePrefab.InitialParts` содержит `S4VehicleInitialPart[]` со всеми `model.Slots` ровно по одному. Поля: `SlotId`, `DryGrams`, `CapacityMl`, `FillMl`, `FluidGramsPerLitre`, `FluidFamily`, `Health`, `Maximum`. Kind/Family/ContentId берутся из server model slot, не из клиентского ввода. Масса и ёмкости — явные физические данные; PurchasePrice не используется для изготовления узлов. Для не-жидких узлов Capacity/Fill=0 и FluidFamily=""; для Fuel/Fluid Capacity>0, 0≤Fill≤Capacity и непустое семейство. DryGrams>0, 0<Health≤Maximum≤100. Новый factory требует этих данных; старый fleet restore от них не зависит.

`S4VehicleContent.Stations` — существующие реальные garage/workshop позиции/категории. Продажа доступна у station.Garage для поддерживаемой категории и только для реально привязанных model prefabs. Положение покупателя, surface space, сознание/готовность/бой, NLR, collision-ready и свободное место проверяются сервером. Клиент не задаёт XYZ.

`S4VehicleContent.FoundWorld` — тот же world UUID. `FoundOperation` — постоянный непустой GUID конкретной подтверждаемой операции, уникальный в журнале мировых операций; не создавать новый GUID при каждом boot. `FoundRevision` равен текущему S4WorldBootstrap.Revision. `FoundVehicles` — 1…32 записей `S4FoundVehicleDefinition`:

- `AuthoredId` — постоянный ID размещения, уникальный в этом наборе, не более128 символов;
- `ModelId` — существующая model/prefab;
- `Pose` — измеренная мировая поза с нормализованными градусами, не null;
- `Parts` — явные исходные узлы либо пустой массив для наследования prefab.InitialParts.

Ничего не импортируется при boot. Не настроенный/неполный набор не подменяется seed. Найденный транспорт создаётся Common/Open без имущества игрока; покупка — Character/Group, Locked. Поза found не перебирается: при занятом месте, неверной опоре/воде или отсутствии геометрии отказывает весь набор. Для наземной позы нужна опора≤0.5м и нормальY≥0.9; лодка должна соответствовать реальной воде/осадке≤0.5м. Snapshot parts/poses участвует в hash; клиент передаёт только подтверждение этого hash.

## Штатный UI и команды

Верхняя навигация S4 → «Транспорт»; внутри «Покупка и выдача». Это настоящий Canvas/TMP маршрут, без ввода UID/XYZ. Для owned garage UID используется список своих доступных машин и существующий inspection/Issue путь.

| Action | args | Результат |
|---|---|---|
| `vehicle-market` | `{}` | `type=vehicle-market`, `detail.contract=VAC1`, свои offers/owned и admin-only found plan |
| `vehicle-buy-quote` | `{model,station,ownerKind:"Character" или "Group"}` | `type=vehicle-buy-quote`: token/body/admission/срок/полная цена/узлы/собственник |
| `vehicle-buy-confirm` | `{token}` | С отдельным новым OperationId; exact immutable wire сохраняется для повторов |
| `admin-vehicle-content-activate` | `{signature,contentRevision,revision,reason}` | OperationId **строго равен FoundOperation**; локальное право Content и текущая admin revision обязательны |

UI found plan показывает администратору число машин/ревизию и отдельное подтверждение. Audit reason явно называет активацию изготовленного набора; UID операции приходит из проверенного server plan. Повторы используют тот же wire/OperationId. Внутреннее expanded action `vehicle-purchase` без server quote confirmation отклоняется; это не право клиента на создание.

Личная оплата берётся из кошелька work.Actor. Для покупки Group владелец выводится из текущего membership, оплата — существующий SpendTreasury с TreasuryServices. Клиент не передаёт owner GUID, цену, части, деньги или новый vehicle UID. Автоматических электронных прав покупателю за пределами действующих правил группы не выдаётся; это отражено в подтверждении.

## Устойчивость и публикация

Новый покупной UID: `DeterministicId(worldId,"s4-purchase:"+actor:N+":"+confirmOperation:N)`. Found UID: `DeterministicId(worldId,"s4-found:"+AuthoredId)`. Part UID: `DeterministicId(vehicleId,"part:"+slot.Id)`. Уже существующий found UID не заменяется; требуется отдельная миграция. Одна покупная смета дополнительно погашается устойчивым fleet receipt с fingerprint от quote.Token, поэтому новый OperationId с тем же token не покупает вторую машину.

До mutable quote/content проверки читается старый durable receipt. Подтверждённый повтор возвращает сохранённый acquisition result даже после TTL/смены разметки; новый UID/оплата/parts не создаются. Один неизменяемый WorldTransaction содержит character money, fleet, при необходимости society treasury и audit, а также receipt. Неопределённые повторы используют тот же request. Код внешнего store не менялся.

Холодный preload выполняется до world gate/lane: максимум32 собственных pins, radius≤128м, общий deadline60с с lifetime cancellation. Затем существующий порядок world gate → подтверждённый cut → custom S3 lane → clone → durable ACK. Watchdog10с и UNKNOWN/cancellation после dispatch сохраняют quarantine, Busy/lane/gate/pins; refund/rollback/respin отсутствуют. Ошибка receipt lookup возвращает RetrySameOperation, а не ложный окончательный отказ.

После ACK резервирующие colliders снимаются непосредственно перед S4Plan/Reconcile без await. Только затем Instantiate/NGO materialization; деньги клиента проецируются после сохранения. Ошибка после ACK переводит мир в quarantine для восстановления сохранённого fleet, не отменяет покупку. Acquisition result/UID сохранён в исходном S3 receipt. Прежние custom queue budget, ReleaseInline/publication fence, physics spaces и durable frames сохраняются.
