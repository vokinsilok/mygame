# S3/T3 — добровольные документы и отзыв групповой навигации

**Написано только STAGED. Не собрано, не проверено native, не принято, T3 GO отсутствует.** Профиль: `agents/game/AGENTS.md`; требования COM-003/NAV-002 в `docs/spec/11-communication-navigation.md`. Active source, сцены, приложения, Unity, БД, сеть и сервисы этим исполнителем не изменялись/не запускались. Работающий Mac22/Linux9 economic run не затронут.

Пять proposed after: `S3Hud.cs`, `S3WorldServer.cs`, `S3CommunicationServer.cs`, `S3ProjectionServer.cs`, `S3ClockServer.cs`. Полные `before/after`, `before-sha256.json`, `changes.patch`, `manifest.json`. Новых Unity assets/`.meta`, новых store/API/save formats нет. `S2Communication.cs` не меняется: active и frozen QA-only after с text-only/raw DTO hooks отмечены отдельными dependency SHA; этот пакет не перезаписывает ни один из них.

## Найденный source-путь

`S3SocietyRules.ShowDocuments` читает профиль target по intent viewer; owner consent не проверяет. Новый UI/server путь **не вызывает** этот метод и не добавляет произвольного чтения biography по публичному ID. В исходном legacy F8 контакты находились во вкладке «Банк», показа документов там не было.

После durable society commit `CommitS3Work → SyncS3CommunicationMemberships → S2Communication.SyncGroupChannels/ReceiveGroupState` немедленно отзывал chat stamp/history, но не HUD `view.group/map`. Есть отдельный `SendS3Navigation` уже **раз в секунду**, а не только view с периодом5с. Source-разрыв — отсутствие немедленного отзыва HUD cache и эпохи у старых map/group проекций. Длительность задержки и наблюдаемый дефект в native здесь не измерялись.

## Узкий COM intent/delivery контракт

1. В существующей F8 вкладке «Банк»/контактах добавлены выбор живого соседнего адресата и явная кнопка «Показать свои документы». `nearbyDocuments` — максимум32 `{publicId,callsign}`, **без biography**. Обе стороны должны иметь текущий admission, живое тело в сознании, не спать и быть не далее3м по текущим server transforms. Самопоказ не допускается. Сервер повторно проверяет всё при dispatch; stale UI выбора не даёт права.
2. Публичный HUD API: `Request("show-documents", {recipient: publicId}, operation)`. HUD добавляет в этот **ephemeral** запрос собственный `clientContext`. Wire args ровно `{recipient,clientContext}`. Чужой owner/target/profile/body не задаются. Профиль берётся только из authenticated `owner.State`: ровно `{publicId,callsign,biography}`; biography — собственное добровольно сохранённое поле. Никаких account/body/session IDs, ticket, credentials, inventory или внешнего профиля в документе нет.
3. `RunS3Request` сохраняет существующую world operation lookup и проверку ранее занятых UUID, затем обрабатывает show-documents без `LockS3Work/CommitS3Work`. Новый документ ничего не пишет в БД. Пока UUID находится в ephemeral delivery memory, использовать его для другого gameplay intent нельзя.
4. Targeted `s3-result` envelope: `type=documents-offer`, `server`, owner `operation`, случайный `delivery` token, публичный `recipient`, адресатский `clientContext`, `document`. В HUD это **ранняя отдельная ветка**, до pending/delivery matching и общего merge. Она сохраняет карточку в bounded памяти (последние8 владельцев,32 token), затем отправляет узкий `s3-documents-ack {server,operation,delivery}`. Карточка не переключает вкладку, не меняет LastMessage, warning delivery, `BlocksControl`, `pending`, quote или view timer. Человеческий actual draw/read не утверждается.
5. Сервер принимает ACK только от того же текущего recipient admission/player/context, с точными operation/token/world и текущим owner context. Только тогда владельцу идёт **его точный operation** с `detail.documents={recipient,receivedByClient:true}`, `replayed:false` и текстом «Документы переданы клиенту адресата. Это не подтверждение прочтения». ACK подтверждает принятие приложением, а не внимание человека.
6. Повтор того же owner operation+payload в том же контексте при неподтверждённой доставке отправляет ту же карточку/token; подтверждённый повтор возвращает прежний transport outcome с `replayed:true`, не посылая новую карточку. Изменённый recipient/payload/owner context при том же operation отвергается. Отсутствие ACK за15с, уход admission или rebind дают точный error владельцу; это «не подтверждено», а не утверждение, что адресат не получил карточку.
7. Это **ephemeral transport delivery**, максимум256 записей/мир, retention5мин и только память данного процесса/admission. Не durable receipt, не гарантия восстановления после процесса и не подтверждение прочтения/отрисовки. После истечения retention или нового admission операция может стать новым реальным показом с новой доставкой. Деньги/предметы/контакты при этом не меняются.

## Привязка к owner и NAV epoch

HUD создаёт случайный `clientContext` при Bind, изменении owner object/publicId или отключении. Он передаётся **только** в readonly `view` и ephemeral show-documents. Сервер связывает nonce с authenticated Session+текущим Player, отражает в notification/navigation. HUD требует точное совпадение: старые предложения/проекции не возвращают очищенные данные даже после same-publicId owner-object rebind. Отсутствующий/stale context означает отказ/ожидание нового view, а не разрешение доступа. Полученные документы и приватный групповой map cache очищаются при смене server/owner/disconnect.

Навигационный envelope: `{owner: publicId, scope: opaqueNonce, epoch: positiveLong, clientContext}`. Это транспортные nonces, **не** account/body/session IDs. Серверная эпоха относится к собственному Session и меняется при group/tenure/roster переходе. Roster учитывается, чтобы уход участника немедленно удалял его и у оставшихся членов группы; XP/rank/каждая транзакция эпоху не меняют.

После принятия durable society state только затронутые контексты получают targeted `type=navigation-update` с новым `group/map/navigation`. На прочих транзакциях дополнительных push нет. Client early branch применяет только эти три поля, не трогает pending/warnings/quotes/view timer. Перед новым epoch немедленно чистятся `group`, `map.members`, `map.groupMarks`, выбранное групповое направление и поля открытой групповой заметки (личные notes сохраняются). Полные обычные replies и периодические карты тоже несут envelope; HUD не применяет map/group с меньшей эпохой, другим scope/owner/clientContext. Авторитетный фильтр connected/living/unconscious членов в `S3ProjectMap` сохранён.

Существующий `Pending.Make`/Wire для bank/auction/quest/storage, строка `intent=S3Hash(request.ToString(Formatting.None))`, durable prior-receipt replay и весь `CommitS3Work` **побайтно сохранены**. `clientContext/epoch` не добавлены в durable args/fingerprint/receipts. Обычный stable operation replay после reconnect не получает новый payload из-за nonce. `source-integrity.json` фиксирует сравнение соответствующих source bodies; это не async/DB proof.

## Применение после того же независимого review

Сначала сверить drift всех пяти active preimage и staged after; команда не пишет active:

```sh
python3 -B work/s3-documents-nav-fix/apply-staged.py
```

Только координатор после review и освобождения активного окна может применить все пять файлов:

```sh
python3 -B work/s3-documents-nav-fix/apply-staged.py --apply
```

При `ACTIVE_CHANGED_REBASE_REQUIRED` остановиться и сделать адресный merge/review, не копировать after поверх чужой работы. Сцены и `.meta` не затрагиваются. Нужен новый согласованный client+dedicated candidate: Mac22/Linux9/старые clients этих wire веток не содержат. Это дополнение NGO204, не доказательство совместимости старого бинарного клиента. `provenance-readback` сейчас pin-ит S3Hud/S3WorldServer: после применения нужен **reviewed cache-only rebuild/freeze helper**, не слепое обновление SHA. Ранее снятый before snapshot не изменяется; codec/save schema здесь не менялись.

## Настоящий адресный retest, который ещё предстоит

Два принадлежащих root ordinary native peer на новом coherent candidate, без seed/reset/DB write/подмены позиции. Входы и движение — настоящие intents.

- У обоих завершены admission/view с собственным clientContext. Owner добровольно выбирает nearby recipient. До показа у recipient biography владельца нигде нет. В≤3м показать документы; сравнить у recipient `ReadSection("documents")` с собственными publicId/callsign/biography владельца, а у owner точный operation и `receivedByClient=true`. Не объявлять actual draw/read без отдельного показа.
- Same operation+args → прежний outcome/replayed, без новой карточки; changed recipient с тем же UUID → отказ. >3м, sleeping/dead/disconnected/stale admission → без новой доставки. Контакты/деньги/UID остаются прежними. Подтверждение владельцу до recipient transport ACK недопустимо.
- Проверить получение уведомления при другом реальном pending и, при наличии настоящего mandatory auction warning, сохранность этих двух состояний. Не создавать fake warning ради PASS. Отсутствие подходящего runtime состояния оставить отдельным gap.
- Rebind/reconnect того же publicId: карточки очищены; зафиксировать новый clientContext. Позднее сообщение со старым context не восстанавливает карточку/group/map. При задержке/утрате ACK owner видит «не подтверждено», не ложный «прочитано».
- При наличии настоящей группы/координат/метки выполнить обычный Kick или Leave. У потерявшего членство сразу пусты `group`, `map.members/groupMarks`; у остальных удалён ушедший. Измерить до следующего1с navigation tick, не расширять окно до view5с. Для late-old projection нужен approved QA replay **ранее реально доставленного DTO**/network delay; source epoch check не выдавать за выполненный native race.
- Установление/новый tenure членства не принимает прежнюю эпоху/nonce. Личный map/notes сохраняются. Отдельно проверить живого бессознательного и dead/disconnect matrix по NAV-002 — эта правка их не переобъявляет PASS.
- Выполнить meaningful bank/auction/quest/storage same-operation replay после reconnect на обычных настоящих данных: transport nonce не меняет durable args. Старые сохранения/мир не reset ради проверки.

Здесь выполнены только source inspection/diff/SHA и AST двух служебных Python файлов, затем dry preimage validation. **C# compile, tests, Unity, приложения, native, сеть, БД, сервисы, actual ACK/draw/rebind/race не выполнялись.** Никаких async stubs и игровых имитаций. Процессов исполнителя не оставлено; source packet после передачи свободен для того же reviewer/координатора.
