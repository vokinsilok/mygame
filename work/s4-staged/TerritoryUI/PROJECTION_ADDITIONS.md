# S4 Territory UI wire contract — TERRITORY_UI_1 (v1.1, 07.11.2026)

**Контракт зафиксирован для отдельного server-additions пакета.** Этот документ не меняет immutable WorldIntegration/Runtime. Клиент читает нижеследующие поля; изменение wire после фиксации требует короткой передачи координатору. Текущая базовая projection остаётся read-only совместимой; без additions экран показывает её реальные сведения, мутации закрыты.

## Транспорт и owner scope

Единственный transport — `S3Hud.Request(action,args,operation)`, событие `ResponseReceived`. `territory-view` сохраняет **ровно** `historyOffset,scheduleOffset,rewardsOffset`, страницы по25; новые команды/сервисы/кошельки не вводятся. Для регистрации clientContext клиент сначала пользуется штатным `view` (его S3Hud дополняет `clientContext`), потом запрашивает territory-view. Снимок приватный, передаётся только текущему Session/Character.

В `reply.territory.ui`:

```json
{
  "schema": 1,
  "revision": "opaque-current-read-model-revision",
  "ownerScope": {
    "serverId": "world-guid-D",
    "publicId": "current-own-public-id",
    "clientContext": "same-N-guid-as-S3ClientProjectionContext(actor)",
    "admissionScope": "opaque-current-session-generation-scope"
  },
  "generatedUnixMs": 0,
  "validUntilUnixMs": 0,
  "groups": [{"id":"group-guid-D","name":"Фактическое название"}],
  "rewardLabels": [{"reward":"own-right-guid-D","territoryName":"Фактическое название","extraAwards":"Фактические репутация/навыки/доступ и сроки; пусто, если нет"}],
  "rewardItems": [{"reward":"own-right-guid-D","item":"actual-item-reward-key","name":"Фактическое название","unitWeightGrams":0}],
  "actions": []
}
```

`generatedUnixMs > 0`, `validUntilUnixMs > generatedUnixMs`, срок не более15s. Милисекунды UTC, масса целыми граммами, деньги целыми рублями, количество целое. `admissionScope` — текущий opaque session+generation без admission ticket/секретов, например штатный `S2Communication.AdmissionScope(Ticket.session_id,Ticket.generation)`; клиент его никогда не рисует. Server/clientContext/publicId должны совпасть с текущим `S3Hud.OwnerProfileScope(owner) = server:clientContext:publicId`. Первый matching owned page закрепляет admissionScope, смена требует очистки private data и нового view.

Клиент **не** берёт territory из общего кеша ReadSection: старые ответы S3Hud могли обновить его. Применяет только собственный operation в текущем private scope и `self.publicId`. Никаких чужих позиций/состава/результатов прав в публичной схеме; progress — исключительно существующий `VisibleProgress`.

`groups` содержит только разрешённые публичные названия групп из владельцев/участников/союзников видимых боёв и допустимых alliance options; не высылает скрытый roster. Название не заменяется GUID. Существующие `territories/schedule/history/progress/rewards/rewardsTotal/historyTotal/preparationRemainingMs` и их PascalCase runtime-поля сохраняются. Добавить `scheduleTotal` (число Waiting/Running/Suspended) рядом с `historyTotal`. При отсутствии total клиент разрешает следующую страницу только если пришло25строк; пустая следующая страница допустима.

## Серверные admissions и последствия

Каждый `ui.actions[]` — **один конкретный** вариант существующего действия для текущего owner; клиент не выводит eligibility из состава/ранга/денег. Для выбора группы/стороны сервер отдаёт отдельные варианты с понятным caption/target, включая действительные ещё не подтверждённые приглашения. Не превращать текущий `PublicBattles` (только confirmed allies) в источник входящих invite permissions.

```json
{
  "key": "opaque-unique-menu-action-key",
  "action": "territory-declare",
  "caption": "Объявить нападение",
  "target": "Реальная территория · действующая группа",
  "allowed": false,
  "reason": "Фактическая причина запрета; обязательно при false",
  "effect": "Текущий эффект: резерв владения, состав/сторона/доступ и т.п.",
  "warning": "Текущее имущество/деньги/услуги, которые меняются; если потерь нет — прямо так и сказать",
  "args": {"territory":"guid-D","group":"guid-D","confirmation":"opaque-server-confirmation"},
  "input": "moscowStart",
  "price": 3000,
  "paymentSource": "Казна реальной группы · вся сумма",
  "priceBound": true,
  "minimumStartUnixMs": 0,
  "maximumStartUnixMs": 0,
  "maximumQuantity": 0,
  "unitWeightGrams": -1
}
```

Все `caption,target,effect,warning` обязательны. Платёж при declare — реальные DeclarationFee и казна; никаких значений по умолчанию в клиенте. `minimumStartUnixMs/maximumStartUnixMs` задают актуальный диапазон для формы, окна территории приходят из Definition.Windows. Проверка конкретного окна/очереди/резервов/прав остаётся у сервера. `priceBound=true` означает, что commit не спишет иную сумму, чем пользователь видел; это проверяется server confirmation ниже, а не доверенным флагом клиента.

`input` определяется action, произвольных форм нет:

| action | args из admission (фиксированные) | input, добавляемый клиентом |
|---|---|---|
| territory-declare | territory,group,confirmation | moscowStart → startUnixMs:int64 |
| territory-cancel | battle,confirmation | none |
| territory-ally-invite | battle,side,group,confirmation | none; side строго Attacker/Defender |
| territory-ally-confirm | battle,group,confirmation | none |
| territory-ally-withdraw | battle,group,confirmation | none |
| territory-renounce | territory,confirmation | none |
| territory-claim-items | reward,item,confirmation | itemQuantity → quantity:int32 |

Для claim `maximumQuantity` — server-authoritative максимум частичного получения сейчас (не больше остатка/вместимости), `unitWeightGrams` фактический; `reason/warning` отражают consciousness/боевой запрет/свободную массу/доставленность права. Всегда показываются имя, остаток, масса; деньги/XP/репутация/доступ доставляются автоматически, кнопки «получить деньги» нет.

### confirmation — единственное расширение mutating args

Нынешний immutable `RequireS4Args` не принимает confirmation. Additions должен **в текущем RunS3Request/LockS3Work/s3Lane** проверить его, затем передать в существующий rules-handler args без confirmation. Outer S3 intent/operation fingerprint сохраняет **исходный** payload с confirmation; при replay existing receipt проверяется **до** срока/состояния confirmation, возвращает сохранённый исход без нового списания.

Confirmation связывает server+actor+admission/clientContext, конкретные action+fixed args, текущие цену/источник/последствия/предмет/предел количества и срок. Реализация — подписанный token либо проверяемый сервером opaque snapshot fingerprint; конкретный механизм server-owned. На fresh commit под lane заново проверить действительные права/состояние/эффект и точное совпадение подтверждённых условий **до** списания/изменения. Изменилось — terminal rejected с понятной причиной «Условия изменились. Обновите сведения и подтвердите заново». Просрочка так же не создаёт эффект. Подтверждение не заменяет authoritative rules.

Для declare пользовательское startUnixMs проверяется против связанных диапазона/окон и текущих правил; цена строго связана. Для claim quantity проверяется против связанного максимума и фактического остатка/веса/боя. Для cancel/renounce/alliance предупреждение связано с текущими возвращаемыми средствами/имуществом/доступами; нельзя молча выполнить с другим эффектом после смены состояния.

## Terminal status и retry

Для **каждого ответа на эти семь мутаций**, включая replay, отказ, временную занятость и ошибку построения projection, добавить **top-level**, вне territory:

```json
{
  "territoryCommand": {
    "schema": 1,
    "operation": "exact-request-operation-guid-D",
    "state": "committed",
    "retryable": false,
    "reason": "Понятное сообщение",
    "ownerScope": {"serverId":"world-guid-D","publicId":"own-public-id","clientContext":"N-guid","admissionScope":"same-current-session-generation-scope"}
  }
}
```

Состояния строго: `committed` — durable commit или проверенный тот же receipt, retryable=false; `rejected` — доказан terminal отказ без эффекта и без uncertain commit, retryable=false; `retry` — результата ещё нет/он неопределён/занята lane, retryable=true. После durable commit **любая** ошибка projection даёт committed, а не rejected. В `SendS3` не терять status на исключении и переполненной очереди. Неклассифицированная ошибка commit/I/O всегда retry; бизнес-отказ может быть rejected только до commit/с известным отсутствием эффекта. Client снимает mutation pending только для matching operation + текущего ownerScope + terminal state; page/unsolicited/старый op этого не делают.

После retry клиент повторяет **точно** прежние Operation+action+args включая confirmation. При новом admission/private owner payload не отправляется автоматически: private data очищаются, старый неизвестный исход не изображается success; новый owned view показывает реальное состояние. При обычном timeout внутри того же scope retry не пересчитывает fee/время/quantity/token.

Это contract приложения, без отдельного общего receipt endpoint. Разрешение повторить неподтверждённый старый intent после нового admission потребует отдельного server-owned read-only resolution; v1 этого не делает и честно сообщает о необходимости проверить обновлённое состояние.

## Amendment v1.1 — адресный выбор союзников (зафиксирован 07.11.2026)

Версия документа/контракта — **TERRITORY_UI_1 v1.1**; `ui.schema=1` сохраняется. Этот раздел заменяет v1 ограничение territory-view на ровно три поля. Допустимы три прежних offsets плюс optional `selectedBattle` (Guid-D или пустая строка), `allianceOffset` (int>=0), `allianceQuery` (строка<=48символов). Без новых полей defaults `"",0,""`; размер страницы союзников16. Команды-мутации и confirmation/status/ownerScope остаются v1.

В `territory.ui` добавляются:

```json
{
  "selectedBattle": "selected-battle-guid-D-or-empty",
  "allianceTotal": 0,
  "allianceOffset": 0,
  "allianceQuery": "exact-accepted-query",
  "allianceOptions": []
}
```

`allianceOptions` — максимум16 объектов **того же shape, что ui.actions**, только `action=territory-ally-invite`, с фиксированными battle/side/group/confirmation, caption/target с настоящим названием целевой группы, reasons/effect/warning. Возвращаются только варианты **одного selectedBattle** и разрешённой текущему actor основной стороны; вся матрица публичные группы×25боёв не передаётся. `allianceTotal` — число вариантов текущего боя после фильтра `allianceQuery` до paging, `allianceOffset/allianceQuery/selectedBattle` — точный echo принятого запроса. Группы в ui.groups ограничены уже видимыми записями и ≤16 выбранными options. Сопоставление поиска по разрешённому публичному названию, без скрытого roster.

Без selectedBattle options пусты и total=0. Недоступный/закончившийся/чужой для управления бой даёт пустые options либо disabled понятную причину; не подменяется другим боем. Необработанные приглашения своей группы для confirm/withdraw по-прежнему выдаются адресными ui.actions текущих видимых боёв, без раскрытия всех чужих приглашений. Declare/cancel/confirm/withdraw/renounce/claim не меняются.

UI selection боя запускает owned territory-view с новыми params. Поиск (явная кнопка «Найти») и prev/next находятся только в detail выбранного боя. Offset/query/battle сохраняются отдельно в immutable отправленном request и desired selection; если пришла предыдущая страница, её options не назначаются новому выбору. Во время mutation новый page intent ждёт terminal status и затем выполняется; mutation UUID/payload не пересоздаются. Произвольный ввод target group GUID отсутствует.
