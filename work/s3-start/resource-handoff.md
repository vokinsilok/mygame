# S3 — принадлежность уникального полевого артефакта

30.10.2026. Writer завершён, оба source файла свободны координатору. Новый `Server/S3ResourceServer.cs` и `.meta`. В существующем `Server/S2PersistenceServer.cs` изменены только запрос paging по kinds, согласованная предварительная проверка corpse+S3 дубликата перед ExpireCorpses и заключительная сверка custody ресурса. Root S3WorldServer/Commands/Calendar/packages не менялись. Сервисы, Unity и тесты не запускались; выполнен адресный статический просмотр. Подключение методов и общий compiler — координатор.

## API для root wiring

- `IEnumerable<Guid> S3ResourceRequiredCharacters(Guid actor,JObject resolvedRequest)` — readonly перед LockS3Work. Добавить результат к AffectedCharacters/Distinct. Использует текущий cached field и реально выбранное дерево/лот: deposit/sale/list/quest item в actor; withdraw из его personal/currentgroup warehouse/selectedcupboard; auction action выбранного Active/Pending lot. Обычная ткань не требует загрузки занявшегося владельца артефакта.
- `Task<WorldResourceMutation> PrepareS3ResourceCustody(S3Work work)` — **внутри s3Lane**, до PrepareHistory и построения CharacterWrites/WorldTransaction. Делает fresh `store.LoadResourceAsync(worldId,FieldKey,...)`, только читает persistent state, помечает обязательные character writes и возвращает CAS mutation либо null. Никакой отдельной записи или field/cache mutation.
- `Task<int> CountS3ResourceCustody(WorldResourceSnapshot resource)` — startup до RestoreS3World. Два адресных generic чтения s3-storage и s3-auction по текущему worldId. Entity ID, kind, format/tombstone через S3Decode и payload server namespace проверяются; оба доменных документа валидируются.

`work.RequiredCharacterWrites` уже добавлен root. Helper требует загруженные work.Characters/Before/Versions для старого владельца при transfer/retire и нового владельца при transfer. Если required actor не загружен, бросает явное bounded сообщение, без дополнительной скрытой загрузки/записи сбоку. Root должен включить эти записи в общий world transaction даже при одинаковых bytes персонажа.

Последовательность CommitS3Work: PrepareS3ResourceCustody → PrepareHistory → forced CharacterWrites → WorldTransaction(...,OptionalResourceMutation) → durable commit → field=await store.LoadResourceAsync(...) и BroadcastField, если mutation!=null. Поля ресурса/UID/generation/H/M/expiry сам helper не меняет. RetireOwned не создаёт нового поколения и не восстанавливает источник.

## Что считается реальным владением

Exact field.ItemId проверяется во всех before/after work characters, Storage.Containers.Items и Item.Items только Active/Pending auction lots. Не считаются provenance/history/receipts/terminal summaries. Проверяется, что этот UID действительно Artifact Quantity1. Более одного физического экземпляра отклоняет commit/boot.

- Character и PersonalStorage: строгий постоянный owner ID.
- Warehouse и Cupboard: communal custody, сохраняется прежний last owner ресурса, независимо от покупателя шкафа/автора/лидера группы.
- Auction Active: SellerId; Pending: RecipientId.
- Выход из communal в инвентарь другого персонажа или завершение продажи победителю возвращает TransferOwnership с generation/item/oldowner CAS.
- Collect с тем же UID/владельцем не создаёт mutation.
- Before0/after0 означает, что предмет остался вне подгруженного среза, например у другого персонажа или на теле; это не missing. Before0/after1 отклоняется как появление без источника.

## Удаление предмета

Before1/after0 разрешено только:

1. `shop-sell`: exact UID был в указанном исходном actor item tree, после продажи его нет ни в character, ни в S3 custody. Если частичная продажа вернула артефакт/футляр с прежним UID, after=1 и Retire не происходит.
2. `quest-submit`: args.item совпадает с field UID, количество1, сохранённая цель SubmitItem требует Artifact, прогресс этой цели вырос ровно на1, UID действительно отсутствует после доменной сдачи. Текущий default каталог Cloth/Metal этот путь не вызывает. Домен отдельно должен допустить валидный сдаваемый предмет; helper сам не ослабляет правила вложений.
3. `calendar-settle`/`calendar-maintenance`: реальный исходный Active/Pending lot с UID стал Deleted/Item=null, а сохранённый DeletionDeadline действительно наступил. Учитывается SettleDue, который может одним proposal завершить старый Active и удалить уже просроченный Pending.

В остальных случаях исчезновение отклоняется. Retire требует write текущего owner; событие retirement — work.Operation. Никакой тихой регенерации/выдачи другого UID.

## Restore и выборка сущностей

S2 restore paging теперь зовёт `store.ReadEntitiesPageByKindAsync(worldId,new[]{"harvest","npc-stock","corpse"},cursor,128,token)`. История S3/другие архивные generic kinds больше не обходятся этим стартовым scan.

Заключительная сверка добавляет CountS3ResourceCustody к прежним characters/corpses: found+S3Count>0 либо S3Count>1 — duplicate; Owned+total0 — OWNER_MISSING. Для PersonalStorage/Auction проверяется strict owner. Communal допускает last owner. Count вызывается и для Consumed/Unclaimed: наличие текущего UID в живом S3 хранении тогда отклоняется, чтобы expiry не скрывал остаток дубликата.

По отдельному разрешению координатора адресный Count выполняется **перед** startup ExpireCorpses: corpse+S3 duplicate вызывает ошибку до retirement истёкшего тела. Итоговый count затем переиспользуется в finalcheck; healthy timers/форматы/порядок остальных операций не меняются. S3 документы на этом startup этапе ещё не изменяются.

## Особенности root maintenance

SettleDue обрабатывает все due Pending, даже если Selected active lot другой. Поэтому SettleOne и maintenance включают current field owner, если field UID находится в потенциально удаляемом Pending. Для нескольких Active due root задаёт maxLots:1 либо загружает полный affected set; helper не подгружает недостающих участников после блокировок. Архиватор вызывается **после** helper, пока Deleted lot ещё доступен для proof.

Не проверены compiler/runtime, restart с фактическим Storage/Auction field UID, concurrent transfer/CAS, partial sale return, expiry/offline warning и backup/recovery T3. Passed не заявлен.
