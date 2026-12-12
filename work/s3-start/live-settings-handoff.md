# S3/T3 R1 — live-настройки

30.10.2026. Реализация в назначенной области закончена; готова к подключению координатором. Unity, сервисы и тесты исполнителем не запускались. Сборка и игровой retest не заявляются пройденными.

## Файлы и поведение

- `Runtime/S3Administration.cs`: 17 прежних ключей сохранены, добавлен whitelist из `S3LiveConfiguration.Definitions`. Всего 88 ключей (71 новый), меньше текущего `settings.entries` limit 256. Прежние документы с отсутствующими новыми полями читают `Initial`, без принудительной записи/миграции. Цена содержания теперь подписана `₽ / период`.
- `Runtime/S3LiveConfiguration.cs` + `.meta`: русские названия, единицы, границы и отдельные локальные `World`/`Economy`/`Content` права; три чистых преобразования копий подготовленных DTO. Статического изменяемого профиля мира нет, `ServerId` проверяется. Авторитетные actor eligibility/геометрия/AND-OR условия/дерево комплекта копируются отдельно.
- `Server/S3LiveConfigurationServer.cs` + `.meta`: серверные hooks подготовки/валидации/refresh в той же рабочей копии WorldTransaction.
- `Runtime/S3Storage.cs`: по отдельному разрешению координатора изменена только строка `CupboardCapacity`. Умножение сохранённых expansions на новый шаг использует `long`, затем существующий maximum clamp; вещи не затрагиваются.

Подготовленные поля охватывают создание/лимиты состава групп, ёмкость казны, предел рангов/ожидающих согласий, срок новых согласий, общий склад, личное хранение, лимит добавляемых предметов, покупку/аренду комнаты, 3 уровня комнаты/места/требования/улучшения, все 6 видов оснащения (постоянная цена/цена продления/новый срок/минимальный уровень группы), начальную/предельную вместимость и шаг/цену расширения шкафа, расстояние доступа, предупреждение вывода, цену/уровень/боевой период проводника. Для существующих road/reinforced определений — включение, уровень персонажа, новая цена/длительность права; для групповой точки — цена/уровень покупки и использования.

Не добавлены фиктивные XP/rank threshold и NLR keys: у текущего society DTO нет XP threshold, а NLR 300 м/1800 с и дополнительные проверки геометрии остаются общими фиксированными правилами S2. Координатор подтвердил этот предел S3 existing DTO. Технические защитные limits spawn state/kit issue не сделаны игровыми настройками. Территории/транспорт и полная S5-матрица сюда не входят.

## Подключение координатором

Точные чистые сигнатуры:

```csharp
public static S3SocietySettings S3LiveConfiguration.ApplySociety(S3SocietySettings prepared, S3AdministrationState administration)
public static S3StorageSettings S3LiveConfiguration.ApplyStorage(S3StorageSettings prepared, S3AdministrationState administration)
public static S3SpawnSettings S3LiveConfiguration.ApplySpawn(S3SpawnSettings prepared, S3AdministrationState administration)
public static void S3LiveConfiguration.Validate(S3AdministrationState administration)
public static void S3LiveConfiguration.ValidateChange(S3AdministrationState administration, string key, decimal value)
```

В существующих трёх server methods непосредственно заменить return подготовленного, каждый раз заново созданного default DTO:

```csharp
// SocietySettings:
return ApplyS3SocietyConfiguration(realm, settings);
// StorageSettings:
return ApplyS3StorageConfiguration(realm, settings);
// SpawnSettings (после установки серверных limits и динамических bunker points):
return ApplyS3SpawnConfiguration(realm, settings);
```

Серверные дополнительные методы:

```csharp
void ValidateS3LiveConfiguration(S3Realm realm)
void RefreshS3LiveConfiguration(S3Work work)
```

После `admin-change` вызвать `RefreshS3LiveConfiguration(work)` на копии до общего commit. Метод проверяет candidate, обновляет capacity/rent через существующий `RefreshCalendar`, проверяет storage. В загрузку/публикацию candidate добавить `ValidateS3LiveConfiguration(realm)`, когда подключены три Settings hooks. Требования услуг пересчитываются из свежих Settings при каждом чтении/проверке; покупки не удаляются и не помечаются окончательно потерянными. Сам `Change` уже вызывает prospective `ValidateChange` до изменения Values/revision/audit; overflow revision проверяется до мутации.

Существующая проекция `S3ProjectAdministration` перечисляет единый `S3Administration.Definitions`, текущий `Value`, min/max/unit и фильтрует permission. Отдельный JSON DTO не нужен. Координатор проверяет отсутствие усечения global projection budget и фактические 88 entries у owner.

В `S3ServiceOffersServer` остался прежний hardcoded текст «7 суток»: координатору заменить на текущие `RentPeriodSeconds`/`offer.LeasePeriodSeconds`. Требуется общий quote revision: прежнее подтверждение цены/срока/допуска после изменения настроек отвергается до списания. Эти файлы исполнитель не менял.

## Целевые ключи и ограничения

- Уже размещённый торговец: `bunker.equipment.trader.group.level` (default 1). При повышении выше текущего уровня группы `ServiceAvailable` закрывает его сразу. Аналогично `cupboard`, `quest`, `auction`, `repair`, `guide`.
- Шкаф: `bunker.cupboard.capacity` (100 кг), `bunker.cupboard.maximum` (300 кг), `bunker.cupboard.expansion` (50 кг); общий склад: `storage.group.capacity` (500 кг). Снижение обновляет только limit, не Items; изъятие через существующие правила остаётся доступным.
- Новый период помещения: `bunker.rent.seconds`; срок нового продления услуги: `bunker.equipment.<kind>.lease.seconds`; новые личные права: `spawn.point.road.seconds`, `spawn.kit.reinforced.seconds`.
- Проверка AND-условия уровня персонажа: `spawn.point.road.minimum.level` / `spawn.kit.reinforced.minimum.level`. RequirePersonalRight/RequireGroupRight/членство не снимаются; новые альтернативы или второй комплект не выдаются.
- Везде конечные bounded decimal/integer значения; для кг ровно целое число граммов. Цены ограничены 1 млн, вместимости 100 тыс. кг, новые сроки 1–31 536 000 с; арифметика перевода единиц checked.
- Число мест и требования уровня не убывают по уровням комнаты; число мест ограничено установленным физическим полом соответствующего уровня: максимум 4/8/12. Увеличение слотов за пределы пола не публикуется. Начальная вместимость/шаг шкафа ≤maximum. Поэтому для уменьшения maximum сначала уменьшить capacity/step; для повышения допуска комнаты 1 сначала при необходимости повысить 3, затем 2. Неподходящий одиночный edit отклоняется без revision/audit publish.

Pure helpers не принимают state хранилищ/прав, не переписывают PaidUntil/Expires/Items, не меняют reward snapshots/lot step/issued kit guard. `RefreshS3LiveConfiguration` вызывает существующее календарное правило: при обычной смене цены/периода PaidUntil сохранён; прежний специальный переход бесплатной аренды в платную может увеличить `PaidUntil=max(old,now+newPeriod)` для защиты доступа. Он не сокращает купленный период; данный метод не менялся исполнителем. Долг фиксируется прежней календарной логикой до новой ставки.

## Непроверенное и следующий retest

Адресный QA выявил дефект первоначального Copy: Newtonsoft Auto дополнял коллекции, инициализированные в DTO (FactionEntranceIds, EquipmentOffers). Исправлено на `ObjectCreationHandling.Replace` с отдельными settings каждого копирования; статический профиль не введён. QA повторяет адресные сценарии самостоятельно. Предыдущая оценка числа ключей 89 была опиской; фактически 17 + 71 = 88, лишний ключ не добавлялся.

Выполнено только адресное чтение исходников/метаданных; оба новых GUID не повторяются внутри S1. Сервисы/БД/normal saves не затрагивались. Сборка, runtime, restart durability, stale quote, weight/withdraw при reduced capacity и actual owner entry count остаются за согласованным адресным T3 retest координатора. Нужны: liveRaisedLevel → restore without loss, reduced cupboard/group warehouse capacity → withdraw/no deposit/no UID loss, new durations vs unchanged issued ends, out-of-range/cross-invalid/revision overflow отказ без publish, несовпадающий world и отсутствие локального права, устаревшее подтверждение без списания и восстановление сохранённой revision после restart.
