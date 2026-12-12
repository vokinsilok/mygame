# S3Progress — передача координатору

30.10.2026. Реализован чистый домен; игровой и T3-прогон не выполнялись. Writer завершён, файлы свободны для интеграции.

Исходники: `apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Progress.cs`, соседний `.meta` (GUID `5e5b95caa5234d3ba7f4501a8e70c98b`). Существующие S2/ExpeditionState не изменены. Только `System`, collections, LINQ; без Unity/I/O. Все предложения копируют собственное состояние и переданный набор персонажей, проверяют равенство `State.ServerId == Access.ServerId`.

## Вход и атомарный выход

`S3ProgressState { ServerId }` создаётся без выдачи денег, XP, вводной цепочки или игрового времени прежним персонажам. Хранить как JSON entity мира. `S3ProgressProposal` содержит `State`, `Characters`, `GroupXp`, `RunId`/`RewardRightId`. Координатор сохраняет изменённые персонажи, meta, события GroupXp и operation receipt совместно в WorldTransaction.

Общий вход мутаций: `state, IDictionary<Guid, ExpeditionState> characters, Guid actor, Guid operation, long unixNow`, затем параметры действия и trusted `S3ProgressAccess`, `S3ProgressSettings`. Бизнес-ошибки — `InvalidOperationException` с кодом `S3_PROGRESS_*`; arithmetic overflow явно прерывает proposal.

`S3ProgressAccess`: `ServerId`, `CanInteract`, `CanAccessPreparedQuest`, `ActionLocationId`, `CurrentMembers` по groupId, `CanManageQuestGroups`, `GroupRewardBonusPercent`, `NearbyEligibleCharacters`. Все поля заполняет dedicated. `S3QuestMember`: `CharacterId`, `MembershipId`, `JoinedUnix`, `RewardEligible`, `MandatoryRole`. Tenure `MembershipId` должен меняться при каждом вступлении. Society-специалист подтвердил добавление поля; root соединяет DTO.

## Public API

- `Accept(..., questId, groupId, access, settings)` / `AcceptDefinition(..., trustedDefinition, groupId, ...)`: подготовленное определение копируется в Run. Проверяются источник/уровень/репутация/этапы/ветвления, допуск лидера и лимиты. Уменьшение лимита сохраняет старые задания и ожидающие награды. Личный owner — actor; общий — groupId.
- `Submit(..., runId, objectiveId, itemId, quantity, ...)`: серверная геометрия/предмет/состояние/происхождение, изъятие и weighted contribution в одном proposal. У подготовленных целей `ActionLocationId = zastava-services`. Сдаётся свободный предмет Storage без вложений/резерва производства.
- `ApplyEvent(..., S3AuthoritativeEvent, ...)`: уникальный `Id`, actor/time, тип/результат, item UID/template/count, место, цель, turnover, damage в milliHP, hostility/attack penalty/kill, репутационные NPC/group snapshots. Неуспех сохраняет ID без награды. Событие не завершает задание автоматически.
- `Complete(..., runId, ...)`: отдельное действие. Для общей награды нужны нынешние допущенные члены, ≥10% weighted contribution либо подтверждённая действием обязательная роль. При явно заданном присутствии — ≥60 с в радиусе 250 м. Вклад другого tenure не переносится. Право создаётся один раз; деньги/XP/репутация/access выдаются сразу, items остаются бессрочно. Поздний выход/offline не отменяет право.
- `Claim(..., rewardRightId, IList<S3RewardChoice>, ...)`: игрок выбирает порядок и количество предметов; вес/64 inventory entries проверяются целиком. Частичная выдача сохраняется, отказ не мутирует оригиналы. Повтор квеста блокирован, пока его прежняя предметная награда не получена полностью.
- `ReportPlayedSeconds(..., authoritativeElapsedSeconds, ...)`: новый авторитетный интервал 1..3600 с с уникальным operation. Старое игровое время не выдумывается. Root планировал checkpoint ~60 с.
- `RelocateProvenance(..., sourceItemId, destinationItemId, quantity, ...)` для split/merge; `ConsumeItemProvenance(..., itemId, quantity, ...)` для внешнего расхода. Whole UID transfer не меняет provenance. Root валидирует фактический перенос/расход и коммитит совместно.
- `ExpireOrApplyDeath(..., authoritativeDeath, ...)`: сроки и только явно заданный FailOnDeath. Обычная смерть не стирает прогресс/награды.
- `RequiredCharacters(state, runId, actor, access)` — actor + текущие eligible recipients общего прохождения. `Complete` требует их состояния, включая offline, для атомарной выдачи; загружать весь мир не требуется.
- Read helpers: `Eligibility(state, character)` (Level/RegistrarReputation/PlayedSeconds/IntroChainComplete/CompletedQuestIds), `GeneralLevel`, `SkillXp`/`SkillLevel`, `Reputation`, `HasAccess` (срок + trusted satisfied condition keys), `ReputationPriceBonusPercent`.
- Эффекты: `StrengthCarryBonusGrams`, `CarryLimitGrams`, `StaminaMultiplier`, `WeaponSwayMultiplier`, `TradeBonusPercent`, `ActionTimeMultiplier`, `ActionEfficiencyMultiplier`. Root применяет их в игровых действиях; эффективность/выход ограничиваются конкретным рецептом. Прямого множителя урона нет.

## События и награды

`AwardSimpleActionXp=false` не меняет переданные ExpeditionState: для augmentation существующих S2-коммитов, уже начисляющих XP. True даёт простому результату 5 GeneralXP + 5 соответствующего skillXP. Presence/worldaction не дают простой XP. GroupXp возвращается независимо от этого флага: gather/craft/repair/resultative aid 5, rescue другого 20; общий квест 100 один раз, личный 10% базового general XP. Root применяет к группе и не удваивает.

GeneralXp остаётся в `ExpeditionState.Skills.GeneralXp`, cap `2401000` (уровень 50). Medicine/Repair/Crafting используют прежние поля, остальные навыки — S3CharacterProgress.SkillXp, cap `500000` (100). На cap новый XP не превращается в деньги; историческое значение выше нового cap не урезается.

`Gather`/`Craft` записывают доказательство личного получения по UID/producer/event/time/eligible active run IDs; результат уже должен находиться в переданных Characters. Покупка/передача не создают доказательство. Новые UID при split/merge сохраняют источник. Простые сдачи принимают купленные/переданные вещи.

Репутация NPC и формирования независима, −1000..1000. TradeRemainder копит оборот точно по 1000, DamageMilliHpRemainder — фактический hostile damage по 10000 milliHP (10 HP); attack penalty и kill −20 складываются в том же событии. Self-heal не даёт репутацию/GroupXp помощи другому. `ReputationGroupIds` — снимок прав/членства цели в момент события. `ReputationEvents` сохраняет журнал; помощь не стирает нападение.

`ProcessedEvents` и `ProcessedOperations` сохраняются. Повтор отвергается, root возвращает прежний durable receipt. Для нескольких вызовов этого домена в одном корневом WorldTransaction нужны детерминированные разные child operation IDs.

## Подготовленные задания

1. `zastava-supply`: 2 ткани любых источников, 150 денег/100 XP/+10 торговцу/2 бинта.
2. `zastava-workshop`: после supply, лично добыть после принятия и сдать 3 металла, 250 денег/200 XP/50 gatheringXP/+10 регистратору/доступ к repeat.
3. `zastava-supply-repeat`: после workshop, повтор 2 ткани + 1 металл, 100 денег/100 XP/+10 торговцу/1 бинт.
4. `zastava-group-materials`: повторяемое общее 10 металла + 5 ткани, eligible member получает 200 денег/150 XP/+10 регистратору/3 ткани+2 бинта; group получает 100 XP один раз.

Это ограниченный каталог текущей Заставы, не все 30 release/S5-квестов. NPC ID: `zastava-trader`, `zastava-registrar`.

## Проверка и оставшаяся интеграция

Compiler-only проект `/private/tmp/devgame-s3-progress-compile/Compile.csproj`, `netstandard2.1`, linked чистые S1/S2 + S3Progress. Компиляция с 0 ошибками; NU1900: недоступен сетевой индекс NuGet vulnerability data. Unity, игровые проверки, тесты/сервисы не запускались, gate не объявлен passed.

Root: authoritative event hooks, JSON entity persistence, durable receipts/atomic GroupXp, membership/rights/geometry mapping, offline recipient preload, XP caps существующих действий, игровые эффекты навыков, журнал/UI/npc routes. `HasAccess.Condition` — серверный ключ, не исполняемый скрипт; не переданные satisfied keys закрывают условный доступ. Предметные награды составных Rifle/Magazine/Battery/Artifact пока намеренно отвергаются: нужен определённый комплект с корректной структурой вложений; текущий каталог их не выдаёт. Сохранённые ID/журналы растут с полезными событиями: нагрузка/размер сохранения — часть T3, не проверены.
