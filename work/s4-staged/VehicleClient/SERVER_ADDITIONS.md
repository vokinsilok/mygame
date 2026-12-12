# Vehicle Client Server — VCS1

07.11.2026. Связанный шаг `VehicleClientServer/`, parent `S4_SOURCE_03`. Ниже точный контракт потребителя `VehicleClient/`; исходники active не меняются. Штатный transport — `S3Hud.Request/ResponseReceived`, `SendS3`, guarded S3 lane. Нового HTTP/RPC/кошелька/владения нет. Все ответы имеют обычный `server` и `operation`; перечисленные private поля уходят только текущему инициатору с действующим admission.

## Driver grant

`action:"vehicle-control-view", args:{vehicle:<UID>}` — readonly запрос. Мир проверяет current admission, actual transport peer, живое Ready сознательное тело, occupied seat0 именно этого тела в persistent world, фактический public avatar, matching motor/epoch/drive rights. Возвращает **текущую**, уже выданную motor `ControlGeneration`, без client-selected nonce, body/session/world/pose. Запрос не создаёт новый мотор и не передаёт ownership. Повтор безопасен.

Ответ и unsolicited rotation (добавить эти же поля к существующему `PublishS4VehicleControlGrant`):

```json
{"type":"vehicle-control","contract":"VCS1","server":"…","operation":"…","vehicle":"…","epoch":"…","generation":"…","sequence":0,"admission":"…","body":"…","avatar":123,"category":"Car","deadmanSeconds":0.35,"inputIntervalSeconds":0.01}
```

`admission` — ровно existing `S2Communication.AdmissionScope(ticket.session_id,ticket.generation)`. `body` — authoritative `actor.State.BodyId`, `avatar` — actual `actor.Player.Avatar.NetworkObjectId`, `category` — enum-name из действующего model, timing — authored motor profile. Client сначала принимает только ответ своей exact operation из текущего confirmed seat0. Unsolicited rotation затем обязана совпадать с уже подтверждённым body/avatar/admission. При reconnect/death/arrival/Ready loss client забывает этот body и заново запрашивает grant. Старый grant без scoped полей не допускает input.

Binary input ABI **не меняется**: named `s4-vehicle-control`, `NetworkDelivery.UnreliableSequenced`, 84 bytes: uint format1; Guid vehicle/epoch/generation каждый как два UInt64 из `Guid.ToByteArray()`; UInt64 sequence; Single throttle/steer/brake/pitch/roll/collective. Sequence строго растёт, axes −1…1, brake/collective0…1. Body/session/позиции в пакете нет; сервер разрешает sender сам. Client20Hz, neutral brake1 при блокировке; отсутствие пакетов обслуживает existing motor deadman. Нулевые силы не отменяют авторитетную физику/гравитацию.

## Private inspection

`action:"vehicle-inspect-view", args:{vehicle:<UID>}` — readonly. Начальный UID выбирается лучом по actual server-owned spawned `S4VehicleReplica`, затем мир заново проверяет дальность/видимость/жизнь/права. Для разрешённого текущего собственного сиденья доступ к текущей машине сохраняется. После Store уже выбранный UID допускается только владельцу/правообладателю у действующей подходящей станции; это не поиск чужого fleet по UID.

```json
{"type":"vehicle-inspection","server":"…","operation":"…","detail":{"contract":"VCS1","vehicle":"…","admission":"…","body":"…","name":"…","category":"Car","message":"…","drive":[],"nodes":[],"work":[],"garage":[],"actions":[]}}
```

Каждая informational row — `{name:<человеческое имя>,description:<фактическое состояние/масса/лимиты/доступ/таймер>}`. `nodes`: installed parts со slot, condition/max, fill/capacity, реальной массой и доступной заменой. `work`: только свои current-body jobs, оставшееся серверное время и реальное interruption/continuity. `garage`: доступные текущему actor машины и станции, лимиты, storage/issue/evacuation цена и условия; суммы в ₽ отдельно от массы. Имена из настоящего content/категории, не UUID/ContentId/Origin/технический revision. Character-held vehicle parts нужно включить как rows/actions из **существующей** custody, без локального ledger. Нельзя отдавать полный fleet/cargo чужого мира/владельца.

Action row — `{page:"drive"|"nodes"|"work"|"garage",caption,command:<existing S4VehicleAction name>,args:<точный полный payload существующей vehicle команды с vehicle>,enabled:<bool>,reason,consequence,costMoney:<long>,requiresQuote:<bool>}`. `args` содержит только existing command/vehicle/item/part/work/subject/slot/station/seat/millilitres/rights/payment/restoreSlots; actor/body/world/session/exitpose запрещены. Варианты конкретных tool/part/slot/payment берутся из настоящего private inventory/part custody/config, а не свободных текстовых UUID. Неподходящие условия отражаются `enabled=false`+понятная причина. Сервер заново валидирует всё при command, inspection не выдаёт право.

Реализовать действия BeginHack/BeginRepair/BeginReplace/BeginRemove/BeginRestore/CompleteWork/CancelWork/LoadPart/TransferFluid/Store/Issue/Evacuate по существующим правилам. Paid/material-cost action должна иметь `requiresQuote=true`; бесплатное действие после явного подтверждения идёт existing `action:"vehicle",args` с exact operation/retry. Для гаражной строки `args.vehicle` может обозначать другую **сервером спроецированную** доступную машину.

Existing `vehicle-cargo-view` / `type:"vehicle-cargo",detail:{vehicle,cargo,parts,grams}` остаётся: actual cargo items/part custody, серверная total mass. Client называет inventory templates через existing `S2Hud.Name`, parts через существующий PartKind. Никакой wallet/cargo копии для мутации клиент не создаёт.

## Quote and confirmation

`action:"vehicle-quote", args:<точный existing vehicle-command payload>` — readonly actual quote по тем же authoritative state/settings/rights/tool/materials/current body/station. Ответ:

```json
{"type":"vehicle-quote","server":"…","operation":"…","detail":{"vehicle":"…","admission":"…","body":"…","token":"…","expiresUnixSeconds":0,"caption":"…","consequence":"…","costMoney":0,"materials":[{"name":"…","quantity":1}],"command":{"command":"Store","vehicle":"…","station":"…"}}}
```

Client показывает состав, цену и последствия и требует отдельное согласие. Затем **новая** durable operation: `action:"vehicle-confirm",args:{token:<opaque server quote>}`. Все повторы этой отправки сохраняют тот же operation+payload; button не создаёт вторую оплату. Token связывает server/actor/current body/admission/runtime epoch, canonical command/settings/цены/материалы/станцию, ограниченное время. До записи заново проверить всю binding/стоимость и выполнить **существующий** ApplyIntent в том же clone/общей транзакции. Отменить устаревшее подтверждение до списания; quote не резервирует деньги и не выдаёт предмет. Token/quote memory bounded; durable successful operation replay должен работать из обычного operation receipt даже после рестарта/expiry токена, до попытки разрешить исчезнувший token. Один исходный exact request hash связывает replay. Не ослаблять существующий fingerprint, CAS, custody или проверку safe-exit.

`vehicle-confirm` возвращает стандартный S3 result/message/error с исходной durable operation. Это тот же путь receipt, что существующий `vehicle`; UI после ACK заново запрашивает private view. Error не превращается в успех и не вызывает новый operation. Неизвестные/подменённые command fields отвергаются. Успешный Store не закрывает полезную garage view до возможности Issue; inspect по сохранённому server-issued UID разрешается только у actual station.

## Completion boundary

Контракт не делает отсутствующие rigs/content/stations готовыми. Он не отменяет persistence migration, source03 aggregate4MiB/128-character limits, collision/residency/seat/eye fit или общие T4. Компиляция и игровые проверки здесь не запускались.
