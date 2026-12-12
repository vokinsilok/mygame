# S3 quest/provenance/spawn — интеграционные детали

30.10.2026. Режим implement в разрешённых файлах; S3 остаётся implementing. Unity, сборки, сервисы и тесты не запускались. Статически прочитаны QST-001..004, PRO-001..002, SPN-001..003 и фактические contracts. Каталог четырёх заданий и их награды не изменены.

## Файлы и hook

- `Runtime/S3Progress.cs`: `TryReadSpawnGrant(S3AccessGrant grant, out bool group, out S3SpawnKind kind, out string definitionId)`. Проверка prepared payload при валидации определения/immutable награды; групповую точку может открыть только групповое определение.
- `Server/S3ProgressRightsServer.cs` и новый `.meta`: `void ApplyS3CompletionSpawnRights(S3Work work)`.
- `Server/S3HistoryServer.cs`: приватный `ArchiveS3DestroyedProvenance(S3Work work, S3HistoryBudget budget)` уже вызывается существующим `PrepareS3History` сразу после полного `auction-custody` staging. Дополнительный root hook для retire не требуется.

Координатору добавить в `CommitS3Work` перед `PrepareS3ResourceCustody` и `PrepareS3History`:

```csharp
ApplyS3CompletionSpawnRights(work);
```

Срез не завершается автоматически событиями, поэтому нынешнему `CommitS3EventsAsync` этот hook не нужен. Если позже там появится явное completion, helper должен идти перед history и сериализацией семи документов; необходимы загруженные/заблокированные состояния всех получателей.

## Единый payload prepared spawn access

Поля остаются в уже существующем `S3QuestReward.Access` / `S3AccessGrant`; отдельного `AccessKeys` в фактическом DTO нет.

| Key | Scope эффекта | DurationSeconds |
| --- | --- | --- |
| `spawn-point:<prepared-id>` | Личная точка каждого earned recipient | >0, календарный срок от immutable completion |
| `spawn-kit:<prepared-id>` | Личный комплект каждого earned recipient | >0, тот же календарный принцип |
| `group-spawn-point:<prepared-id>` | Точка группы прохождения один раз | 0, до отзыва источника |

ID: 1..64 букв/цифр/`-`/`_`, точное ordinal-сопоставление с подготовленным spawn-каталогом. Личный срок ограничен представимым календарём; окончательную сумму `completion+duration` проверяет `S3SpawnRules.GrantReward`. Базовые определения, lease/bunker и territory points не превращаются в quest-награды. Условия допуска задаются подготовленными clauses определения точки/комплекта. Непустой `S3AccessGrant.Condition` для этих трёх ключей отклоняется, поскольку `S3SpawnRight` не хранит отдельного access-condition и игнорировать его было бы обходом допуска. Остальные access-ключи сохраняют прежнюю семантику.

Helper берёт только новые `RewardRights`, отсутствующие в исходном `s3Realm.Progress`, и читает immutable `right.Reward.Access`, а не текущий quest template. Проверяет completed run, `CreatedUnix == CompletedUnix == work.Now`, исходный run ещё active, детерминированный right ID, earned-access snapshot и участие состояния получателя в commit. Получатели добавляются в `RequiredCharacterWrites`, в том числе при нулевой денежной/XP-награде. Личные права выдаются через `GrantReward` с сохранённым duration; общие — через `GrantGroupPoint(... sourceRunId, GroupQuest ...)`. Детерминированный источник run/recipient/definition не даёт дубликата при повторном вызове helper и у нескольких eligible recipients группы. Возвращённое право дополнительно сверяется с immutable source/scope/definition/time/end. Старые completion не backfill и не пересчитываются.

## Provenance: что архивируется и что остаётся

Архивирование не определяет уничтожение по простому отсутствию UID в загруженных персонажах.

1. Для успешного `shop-sell` берётся именно выбранное дерево из `work.Before[actor]`. Непринятые части/остаток того же UID сверяются с post-state. NPC stock хранит агрегаты; прежний UID физически прекращает существование только в фактически ушедшем количестве.
2. Для аукциона берётся только переход прежнего Active/Pending lot с `Item` в `Deleted`, с прежним деревом из исходного realm. `Issued` означает выдачу владельцу/победителю и не retire. Active/Pending custody сохраняется.
3. Из оставшихся количеств исключение не выводится: helper прямо считает UID в загруженных character inventories, всех storage containers и оставшихся auction `Item`. Whole transfer/storage/auction-list вообще не источник retire. Частично проданный стек сохраняет proof в пределах физического остатка. Ошибка template/невозможное превышение количества прерывает proposal.
4. До уменьшения runtime proof создаются `s3-history-provenance` entities существующим chunk/budget механизмом. Строка хранит reason, source UID/root/lot, полный ItemBefore, полный ProofBefore с producer/event/time/eligible runs, retired quantity, proof remainder и physical remainder. Количество proof уменьшается по той же очереди, что существующий `ConsumeItemProvenance`, не больше фактически уничтоженной доли.
5. Только после успешного staging **всех** строк уменьшается `Quantity` и снимаются нулевые runtime proofs. Active runs, pending item rights, reward/access profiles, custody и физические inventories не меняются. При нехватке archive slots commit явно отменяется; частичный prune не сохраняется. Снятый EventId остаётся в durable event receipt и обычном history/cache механизме; отсутствие proof лишь снимает runtime pin.

Не добавлять отдельный `ConsumeItemProvenance` перед history для этих NPC/Deleted путей: он уберёт proof прежде полного archival. Для обычного расходования S1/S2 существующий consume hook сохраняет прежнюю семантику.

## Статический sanity и непроверенное

Проверены баланс разделителей трёх C# файлов, единственность нового Unity GUID под S1, соответствие существующим сигнатурам `S3Work`, `GrantReward`, `GrantGroupPoint`, `S3ItemTree`, history budget и семи документам. `.git` в workspace отсутствует; состояния до правки проверены прямым чтением разрешённых файлов, root подтвердил освобождение владения. Это не компиляция и не игровой passed.

Для T3 остаются реальные проверки: NPC-полный/частичный возврат дерева; частичное количество; transfer/storage/list/Issued без потери proof; expired Deleted/restart без повторной потери; archive budget failure без commit; активный personal/group acquisition quest после переноса остатка; immutable duration после template edit/restart; несколько group recipients с единственным group right; offline recipient; replay/claim/archive без повторного spawn grant; нет XP/прав от пустого/повторного действия. Нагрузочные размеры/retention и 8ч soak не проверены.

Retire опирается на текущее доказанное разрушение, а не ищет прежние исчезнувшие UID по всей БД. Если до этой правки уже сохранялись stale proofs у давно проданных/удалённых предметов, они консервативно остаются: нужна отдельная адресная миграция с историей происхождения/операций; удалять их по отсутствию в текущем loaded set нельзя. Active/pending/custody данные всё ещё могут честно превысить 4MiB guard. Failed runs существующая history не архивирует; это отдельный потенциальный рост при будущих timed/fail-on-death заданиях, четыре нынешних определения так не растут.

`S3Auction.Complete` предварительно делает `checked(character.Money + credit.Value)` для всех получателей перед первым начислением. Silent overflow/частичного начисления здесь не найдено. Переполненный баланс может сорвать startup `RestoreS3Deadlines`/settlement и блокировать запуск мира; это остаётся координатору, экономические файлы не изменены. Нельзя чинить это обрезанием денег или удалением сохранений.
