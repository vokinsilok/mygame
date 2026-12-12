# S3 — доступность группы и хранения

30.10.2026. Написан только новый `apps/unity/DevGame/Assets/DevGame/S1/Server/S3AvailabilityServer.cs` и его `.meta` (GUID `76ce56438e794c929276e4a1b3096527`). Существующие Assets, staged UI, package и сцена этим исполнителем не менялись. Файлы свободны для координатора.

## Подключение

В `S3ProjectionServer.cs`, `ProjectS3`, после остальных проекций и до финальной проверки размера:

```csharp
var availability=ProjectS3Availability(actor);
reply["groupAvailability"]=availability["group"];
reply["storageAvailability"]=availability["storage"];
```

Это один вызов с общим бюджетом. Внутри — `ProjectS3GroupAvailability` и `ProjectS3StorageAvailability`. Серверный partial не импортирует presentation assembly. Сам hook в исходник не внесён: файл принадлежит координатору.

## Семантика разрешения

Каждое разрешение: `{can,canQuote,needsInput,requiresQuote,code,reason,recheck:true}`. Отсутствующее разрешение означает неизвестность и не разрешает действие. Свежий ответ полностью заменяет эти поля; после потери членства нельзя сохранять прежние права.

- `can:true` — только конкретная неоплачиваемая команда с известными аргументами прошла pure proposal на свежих копиях. Сервер всё равно повторит актуальную проверку перед commit.
- `canQuote:true`, `requiresQuote:true`, `can:false` — конкретный платный draft прошёл; следующий шаг `service-quote`, отображение полного `detail.service` и отдельное подтверждение с token. View не выдаёт token, не подтверждает цену и ничего не исполняет.
- `needsInput:true`, `code:INPUT` — форма должна собрать неизвестные recipient/amount/rank/item/slot. Это не разрешение исполнения. Права и известные общие ограничения проверены; полный набор аргументов сервер проверит при намерении.
- `VIEW_LIMIT`/`TARGET_RECHECK` также оставляют `can:false`; требуются точная серверная проверка либо загрузка адресата. Нельзя превращать их в положительное `UiPermissionSnapshot.Allowed`. Для offline-заявителя view не читает store и не выдумывает eligibility.
- Другие `code/reason` — запрет по текущему состоянию/праву/физическому доступу/геометрии/условиям домена. Неизвестные исключения заменяются общим текстом без исходных документов.

Общий gate переиспользует `S3InventoryBlockReason`: lease/closing/freezing, жизнь/сон, выбор входа, обязательное предупреждение, craft/survival/pending. Боевое ограничение берётся из действительных storage proposals; запрет боя для остальных групповых действий не придуман.

## Поля группы

`groupAvailability`: `revision`, `current` (null после выхода), `groups[]`, `pages`, `hasMore`.

`current`: `id`, `treasuryLimit`, `pendingRefunds`, `effectivePermissions` (именованные bool), `effectivePermissionFlags`, `actions`, `members[]`, `applications[]`, собственные `pages`. Казна/название/ранги/состав берутся из обычного `group`, а новые поля добавляются по `id`. Все эффективные права вычислены только `S3SocietyRules.HasPermission`, включая права нелидера. `rank` не является источником прав.

`actions`: invite/deposit/withdraw/setTradeFunding/leave/dissolve/assignRank/defineRank; `setTradeFundingEnabled` — конкретное значение проверенного переключения. Deposit/withdraw проверяются на минимальную положительную сумму 1 лишь для выявления заведомо невозможного ввода; успешный draft всегда превращён в `needsInput`, сумма игрока неизвестна. Для выхода лидера проверена возможность с реальным участником, но игрок обязан явно выбрать преемника; выбор не сделан автоматически.

`members[]`: только `publicId/callsign/actions.kick/actions.transferLeadership`. `applications[]`: только при действующем праве Applications, `publicId/callsign/actions.approve/actions.reject`; если доступа нет — пустой список и `applicationsAccess`. Для approve используется копия актуального online-заявителя; offline остаётся `TARGET_RECHECK`. Никаких внутренних actor GUID или содержимого чужого инвентаря в ответе.

`groups[]`: публичный `id` и `actions.join/apply/acceptInvitation`, каждый проверен реальным proposal при наличии бюджета.

## Поля хранения и адаптация staged UI

`storageAvailability`: `revision`, `containers[]`, `firstPersonalPoint/firstPersonalPointName`, `firstPersonalDeposit`, `firstPersonalItems[]`, `bunkers[]`, `equipment[]`, `routes[]`, `exit`, `buyPersonalBunker`, `buyEquipment`, `pages`, `hasMore`.

`containers[]`: `id/kind/canRead/accessReason/point/pointName/bunker/equipment`, общее разрешение `deposit`, `depositItems[{item,permission}]`, `items[{id,withdraw}]`. Виден только собственный personal, warehouse своей текущей группы и собственный cupboard либо cupboard доступной текущей комнаты. Для недоступного контейнера не передаются UID/содержимое/вес. Отображаемые имя/вес/ёмкость и предметы объединяются с обычным `containers` по `id`; отсутствие физического доступа отзывает содержимое.

Staged `StorageModels.cs` пока имеет один Deposit на контейнер: адаптер/модель должны учитывать выбранный собственный item по `depositItems`, иначе неизвестный предмет нельзя объявить доступным. Конкретные withdraw уже проверены по UID. `firstPersonalItems` — точные первые внесения: pure draft может создать контейнер только внутри отброшенной копии; view реальный personal container не создаёт. OwnItems берутся из существующего `inventory`, только собственные корневые деревья участвуют в кандидатах этого helper.

Общее `deposit` с `INPUT` может открыть выбор предмета, но не даёт право исполнения. Для просроченного/недоступного сервиса шкафа даётся `CUPBOARD_READ_ONLY` с сохранением возможного изъятия. Проверки предмета включают реальную ёмкость/UID/перенос дерева/вес/Validate в доменном proposal; global jobs запрещают перенос резервов текущего действия.

В `bunkers[].actions` — enter/renew/upgrade, `equipment[].actions` — renew/remove/expand/place; place остаётся INPUT до выбора комнаты/места. `routes[]` задаёт route/point/destination и permission. Выход проверяет текущий visit и безопасный выход. Покупка оснащения остаётся INPUT до выбора kind/permanent. Никакие цены не выводятся из availability.

## Границы и отсутствие побочных эффектов

За один общий view максимум 64 pure probes: 24 на группу, 40 на хранение; копируются только Society/Storage и нужные персонажи, не весь realm с economy/progress. В каждой части бюджет строк 18 000 UTF-8 bytes и итоговый предел 24 000 bytes; превышение возвращает явный `hasMore/error`. До 32 контейнеров, 32 собственных root-кандидатов; максимум 64 itemrows суммарно на весь storage view. Groups/members/applications/bunkers/equipment/routes ограничены 16 строками каждый. Ограничение обозначается `pages.hasMore`, `hasMore` и/или VIEW_LIMIT; оно не превращается в can.

Геометрический probe использует только `Physics.RaycastAll`/`OverlapCapsule` по уже существующей геометрии и реальным коллайдерам резервов. Не вызывает `PresentS3Geometry`, `ReserveS3Point`, `Physics.SyncTransforms`, не создаёт GameObject/collider и не пишет сохранения. При отсутствии геометрии не утверждает доступность. Travel proof создаётся лишь в локальном detached settings для pure rules; действительного резерва мира это не создаёт. Финальное действие повторяет настоящий `ReserveS3Point` в обычном command lane, поэтому показ не гарантирует сохранение свободного места.

## Проверка и исходные hashes

Выполнено адресное чтение контрактов, staged DTO, pure правил, command/projection/service/geometry paths и ручной просмотр нового helper. Unity, компиляция, сервисы и тесты не запускались по назначению. Runtime/UI/T3 не проверены и не засчитаны.

До создания файлов прочитаны SHA256 исходников:

```text
8921bb698f60a90a85b07bd5df1bb2a6c424e2c079bedc12503afd78c506a13e  Server/S3ProjectionServer.cs
6192c0a9b92a6a6a57e0791737686eb6da35f822d12bc70e6c89d14d138072c6  Server/S3CommandsServer.cs
8dae9e10afd5a9552439d971bf5be0ac31da19a39a2cc8e8f67e3f1c6b41e124  Server/S3ServiceOffersServer.cs
cf9b80173223324f0f9c61ff9d00de472c5dfc1a8ff48b4ea2c23af4f95b817f  Server/S3SpawnServer.cs
f0a9c9f88258c8358c1c92088c4627a27a883b43b10e368c3f38dbe76639241a  Runtime/S3Society.cs
7294f0c2ae0b58fe023c37d4cb5bf41aa65514ba1b7f40a8eea02c2a03c82153  Runtime/S3Storage.cs
ea2899ca6751d40753d541322d5f7afbb9ea8edddffda76ead330e1ee927d51e  Runtime/S3Spawn.cs
```

Во время работы root независимо обновил Projection/Commands; helper не перезаписывал их, актуальные вызовы перечитаны. Runtime Society/Storage/Spawn, ServiceOffers/SpawnServer сохранили эти hashes. Поздняя зависимость gate `Server/S3InventoryProjectionServer.cs` прочитана с SHA256 `74587e0b1dfea4121888cd535cf47ee3fddc751a26407ca49393ec6920b95ea0`. В cwd нет Git repository, поэтому `git status` неприменим; граница writer соблюдена прямым созданием трёх назначенных файлов.
