# S4 LiveProfiles — передача исходников

07.11.2026. **Написано. Не интегрировано, не скомпилировано, не импортировано Unity, не проверено в игре и не принято владельцем.** Только новый `work/s4-staged/LiveProfiles/`; активные исходники, сохранения, процессы и immutable source-02 не изменялись. Тесты и независимое review — единым T4 после ресурсного допуска.

## Реальный контур

Существующая `S3Administration.Definitions` расширена 58 числовыми настройками: 42 территории BAL-060…063 и 16 транспорта BAL-068/069. Уже имеющиеся `S3ProjectAdministration`/встроенный editor получают русское имя, значение, минимум, максимум, исходное значение, признак целого числа и единицу из того же registry; изменений web/admin/БД/transport нет. Кнопка «Подставить исходное значение» меняет только поле формы; отправка остаётся существующим «Применить изменение» с основанием/revision. Право — локальное `World`, подтверждение — существующие `revision`, `reason`, operation receipt и единый world audit. Пропущенные ключи старого документа читаются как `Initial`, без переписывания документа при чтении.

`S3LiveConfiguration.ValidateChange` проверяет копию с proposed value, включая связанные ограничения S4: lead≤horizon; нижняя граница<верхней; начало окна<конца; money/xp base≤cap; item threshold≥minimum; вторая ступень предметов≥первой; масса не округляется молча ниже грамма. Invalid value не попадает в Administration.Values.

`S4PublishedProfile` содержит закрытые копии DTO и отдаёт копии. Dedicated кеширует immutable snapshot по world/revision **только для ReferenceEquals(realm,s3Realm)**. Кандидат world-транзакции готовится отдельно и никогда не публикуется. Транспорт получает один закрытый runtime DTO на committed snapshot: обхода registry и JSON на обычном physics frame нет. Неуспешное построение не заменяет последний published snapshot.

## Территории

Все actual core/menu/confirmation/checkpoint/maintenance/contribution/award вызовы source-02 уже были сведены к `S4MenuSettings`; теперь этот accessor читает provider вместо `new S4TerritorySettings()`. Critical start alarm также учитывает live `MaximumParallelMainBattles`, как core scheduler.

Перед любым `admin-change` старые наблюдения до monotonic cut обрабатываются старым профилем. Затем существующий `RefreshS3LiveConfiguration` вызывает S4 `Reconfigure` **в том же клоне world transaction**. Доход до cut рассчитан по старой ставке, после cut профильные ставки применяются без потери дробных числителей; смена payout period обновляет следующую выплату. Reconcile выполняется сразу с новыми глобальными лимитами и свежими treasury caps. Обязательства/отмены/уведомления/полный возврат платы входят в тот же durable commit. Если казна заполнена, остаётся `PendingRefunds`; деньги и предметы не удаляются. Уже имеющиеся владения выше нового лимита сохраняются; новые резервы блокируются, лишние атаки отменяются в существующем порядке.

Длительность, MaximumProgress/rate/difference, уплаченный взнос и личная формула наград уже объявленного боя остаются его сохранённым snapshot. Выданные reward rights также не пересчитываются. Новое объявление и меню читают текущий профиль. Существующий confirmation guard включает весь settings DTO: изменение цены или другого существенного условия требует нового подтверждения; старый quote не списывает новую цену.

По TER-009 выгоды/окна/геометрия могут быть индивидуальными. `UseGlobalBenefits`, `UseGlobalWindows`, `UseGlobalGeometry` явно привязывают соответствующий блок существующей территории к global profile. Отсутствие флагов **в старом сохранении** оставляет авторские значения. Новый `territory-define` без `Benefits`/`Windows`/полей размеров автоматически включает соответствующие привязки; явные флаги позволяют сменить режим уже существующей территории. X/Y/Z, shape, name, ID всегда авторские. Boolean услуги Spawn/NPC/Supply не включаются глобальной числовой настройкой. Глобальное изменение размеров связанной территории с начатым/приостановленным боем отклоняет всю настройку по уже существующему GEOMETRY_BUSY; полуприменённой конфигурации нет.

Добавлен авторизованный typed command `territory-group-limit-reset` с полями `group`, `revision`, `reason` в том же handler и аудите. Он снимает индивидуальный override и немедленно вызывает тот же reconcile по глобальному пределу. Это серверная typed операция; отдельная кнопка reset в редакторе территории здесь не создана. Индивидуальный override продолжает иметь приоритет над глобальным, пока явно не сброшен.

## Ограниченный live транспорт

Существующий authored `S4VehicleContent.CreateSettings(worldId)` сохраняет модели/места/узлы/рецепты/станции. Provider поверх его копии применяет live cargo kg для девяти штатных model ID, item cap, личный/групповой garage limit и длительности **новых** hack/node/engine/evacuation работ. Новые команды и окончательная проверка transaction получают candidate settings отдельно от physics; следующий physics read после durable публикации видит committed revision. Другие authored model IDs сохраняют свой cargo profile.

Снижение garage limit не уничтожает уже хранимые UID: блокируется новая сдача сверх предела, выдача остаётся возможной. Снижение грузового лимита сохраняет текущий перегруз целиком: новые помещения запрещены обычными `PutCargo/PutPart`, выгрузка и выдача из гаража доступны. Валидация сохранённого агрегата отделена от динамического admission cap и оставляет независимый structural cap 100000 вложенных единиц. Не удаляются ни груз, ни детали, ни транспорт; никакого refund/reset/исправления реальных данных не выполнялось.

Начатые vehicle jobs/evacuation сохраняют записанную длительность/остаток; будущая работа использует новый параметр. Цены транспорта не выведены в этот live набор: перед этим требуется связать их с полноценным price-confirmation vehicle UI. Физические mass/torque/steering/расход и authored моторные профили этим шагом не настраиваются.

## Реальный QA маршрут, пока НЕ выполнен

`QA_PROFILE.json` — конкретные обычные admin changes и исходные значения для последующего восстановления; файл не применялся. Он разрешает новое объявление без 24-часового ожидания: minLead=0, окно МСК [00:00,24:00), новый бой 180с, шкала1, скорость1, плата0, rest0 и небольшой минимальный вклад. Часы UTC/uptime, победитель и награды не подменяются.

1. После будущей интеграции и T4 сборки войти владельцем/мировым администратором, открыть существующую встроенную админку. Применять значения последовательно с текущим revision и основанием. Убедиться в новых значениях в обычном editor.
2. Использовать обычную размеченную территорию с `UseGlobalWindows=true` либо явным разрешённым текущим окном. Для глобальных выгод — `UseGlobalBenefits=true`. Действующая основная группа имеет свободный резерв; роли/членство/казна проходят обычные правила.
3. Сохраняется **ровно25 реальных минут подготовки после boot**, как прямое требование владельца. Запустить сервер заранее, дождаться готовности обычным временем; настройкой minLead подготовка не сокращается.
4. Получить новое territory menu, объявить обычной командой старт на1–2реальные минуты вперёд по МСК, подтвердить. Участник идёт в зону в реальной игре; core сам считает большинство и захват. Зафиксировать actual build/version, дату, кадры/видео и reproducible route.
5. Проверить durable ownership/взнос/групповые начисления/личные rights/частичное получение/рестарт. Отдельно открыть quote, изменить fee админкой, подтвердить старый quote и получить штатный отказ без списания. Глобальные лимиты/override reset и снижение cargo/garage caps проверяются в том же T4 с before/after UID/money.
6. Возврат профиля к BAL значениям — обычные admin changes по актуальным revision. Состоявшиеся бои, начисления, once и результаты не стирать; QA объявленный snapshot не маскировать под бой BAL.

## Точная оставшаяся работа

- T4: независимое review этого интеграционного среза, client/dedicated compilation, реальные admin/territory/vehicle игровые проверки, restart/durable отрицательные случаи и нагрузка по общей карточке. Ни один такой результат здесь не заявлен.
- Zone event durations/intervals, работающие artefact effects и climate не подключены. В source-02 у `S4Climate` есть rules/presentation, но нет world-host consumer; `S4ZoneServerBridge` — отдельный adapter. Нужен один реальный world integration owner: durable host tick/admin boundary → validated profile → committed world/zone/climate publication. Не добавлены неработающие registry keys, которые editor принимал бы без игрового эффекта.
- Climate transition/day/weather interval reconciliation, active artefact effect reconciliation и live vehicle motor параметры требуют адресной связки host consumers. Начатые vehicle work snapshots пока намеренно стабильны; если нужен retiming текущей работы, нужен явно определённый elapsed/remaining contract.
- Отдельный визуальный admin control для `UseGlobal*`/reset и полноценный vehicle quote UI остаются в составе общего in-game UI, где они пока не связаны source-02. Обычные числовые live settings уже используют существующий generic editor.

## Композиция

`COMPOSE_BASELINES.json`: parent `S4_SOURCE_02`, repository-relative targets, точные source-02 SHA (4 неизменённых S3 файла — active original SHA), proposed SHA. Добавленные файлы помечены baseline null/absent. `integration.patch` содержит обычные `--- a/...` / `+++ b/...` для14 существующих файлов. Новые2C# +2стабильных.meta передаются `copy_mapping` в MANIFEST. Source-03 marker correction Main не затрагивает ни один target этого пакета; состав parent фиксирует Main. Полная копия каждого предложенного target лежит в `source/<repository-relative-path>`.
