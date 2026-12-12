# S3/T3 — отдельная QA delta v2 поверх frozen v1

**Только STAGED. Не собрано и не запущено.** Frozen `../staged/` сохранён побайтно; v2 не меняет active, stand, БД, сеть, Unity, приложения и процессы. Единственный reviewer тот же. Здесь два изменённых target: `tools/s3/comms-isolation-route.py` и `Assets/DevGame/S3/Verification/S3GameplayProbe.cs`. Все S2Communication text-only/raw DTO hooks наследуются из v1 без изменения.

## Deadline blocker

`Route.wait` теперь проверяет monotonic deadline сразу после `await actor.sample()` и ещё раз непосредственно перед `return matched`. Поздний sample, даже содержащий очищенный cache после natural refresh, не даёт PASS. CLI разрешает только `.5≤cache_seconds≤2`; верхнего3с больше нет.

QA helper отмечает время только **фактического** `ResponseReceived` ожидаемого owner operation, до `WriteStep`. Оба процесса работают на том же хосте: runner переводит этот timestamp в monotonic и отклоняет clock jump>50мс. Kick отсчитывается от actual callback, поэтому задержка записи evidence/IPC не начинает окно заново. После await требуется `elapsed_after_kick_ack≤cache_seconds≤2`, ещё раз тот же предел проверяется непосредственно перед объявлением cache check. Поздний natural refresh может дать только FAIL.

## Добровольные документы

Нужен reviewed product пакет `work/s3-documents-nav-fix` (его окончательная версия с WrongWorld trace) и coherent новый client+dedicated. Новый `ReadSection("documents")` уже является публичным getter полученных карточек, поэтому product HUD дополнительно не меняется. QA helper только читает `documents`, `nearbyDocuments`, `navigation` и возвращает `comms_route_protocol=2`; старая сборка отклоняется до gameplay mutation.

В v2 без реальной близости1/3≤3м записывается not-executed gap и маршрут останавливается; прежний prefix-only exit0 не заменяет документы. После реального сближения1/3≤3м (`physical-plan.contacts`, либо уже фактическая близость) выполняется owner intent1 `Request("show-documents",{recipient:3},exact operation)`. Проверяются:

- actor1 действительно видит3 в `nearbyDocuments`, а у3 и непричастного2 карточки1 до intent нет;
- точный owner operation outcome с `receivedByClient=true` и нужным recipient, затем реальная карточка3 с **ровно** `publicId/callsign/biography`, точными owner publicId/callsign и допустимым текстом;
- exact ephemeral operation replay с `replayed=true`, одной неизменной карточкой; тот же operation с другим recipient получает настоящий owner-bound отказ;
- свежие owner view ACK/readonly cache у непричастного2 не содержат карточки1; деньги/UID всех трёх не изменились.

Это подтверждение приёма карточки приложением. Actual draw/read человеком не заявляется; абсолютная приватность всех API не выводится из одного bounded cache.

Точное равенство biography текущему сохранённому тексту владельца остаётся content-equality gap. Проверены `S1Player`, его `Project` и `RequestProfile/ProfileRpc`: Biography NV/owner DTO отсутствует. `S2Hud` имеет только локальную biography строку `""`; `profileLoaded` не загружает в неё сохранённый текст. Этот editor buffer не считается persisted owner truth. Новый product API, изменение профиля и чтение чужого скрытого текста ради PASS не добавляются.

## Старая навигация после kick

До настоящего kick QA helper ждёт следующий **реально полученный** `type=navigation-update` через существующий `ResponseReceived`. Разрешён только readonly fieldset `server/type/map/group/navigation`, собственный owner и действительные scope/epoch/clientContext. Сохраняется ровно этот decoded DTO, frame/actual receive ordinal и SHA его `JObject.Formatting.None` сериализации. Это не SHA исходных UDP bytes.

После timely clear проверяется новый epoch; helper повторно подаёт **тот же сохранённый DTO** в публичный `S3Hud.Receive`. Guard исключает этот software callback из учёта настоящих сетевых доставок/ACK. До/после сравниваются реальный `ReadSection` cache и navigation envelope: прежние group members/marks не должны вернуться.

Evidence явно содержит `software_replay=true`, `actual_network_reorder=false`, `new_server_ack=false`. Это software replay captured server payload после kick. Настоящий network reorder и same-publicId owner-object rebind здесь не воспроизводятся и остаются gap. Ни ACK/commit, ни author IDs не синтезируются, payload извне runner не передаёт.

## WrongWorld — настоящий structured отказ без network ACK

Прочитан frozen контракт `work/s3-documents-nav-fix/v2/trace-contract.json`, SHA `be928098905ec8c9e7f913d57976e9658119b9dd428f50562819489b310811b6`, и соответствующая реальная mismatch ветка. Product v2 `S3WorldServer.cs` SHA `e154eddce6a823169c5e5441fd53446b0f60d386b96fd3520b7c93537e8f25c4`, `S3Hud.cs` SHA `d514c09b9f9bb117c0b8607881efe2eaccc6d105d4a4246a79d4be2cfc84830c`.

До групповых mutations ordinary actor3 отправляет через свой authenticated native transport ровно `{server:<config.foreign_server>,operation:<canonical UUID D>,action:"view",args:{qaNamespaceProbe:"s3-wrong-world-view-v1",qaRunId:<run32>}}`. Hook берёт foreign UUID из уже защищённого stand config; runner не задаёт произвольные адреса, owner/character/profile либо дополнительные поля. Это readonly envelope, не вызов gameplay mutation. Соблюдается существующий server NextIntent=.15.

Прежний server silent return остаётся; локальная отправка помечается `server_ack=false`. Успех требует **положительный** свежий `S3_QA_NAMESPACE_TRACE` row из current world stdout: ровно11 заданных полей, purpose/run/profile/204, `namespace_rejected`, canonical operation, свежий возрастающий process sequence1..32, UTC time и точные expected/supplied world/actor SHA256. Actor hash вычисляется только из собственной подготовленной private population: fixture создаёт `CharacterId=account_id`; hidden ID не добавляется клиенту и не добывается foreign read. После rejection normal own-world view с новым operation должен успешно вернуть прежние собственные UID/деньги.

`--world-runtime` обязателен. Reader принимает только собственный private `t3-r1/runtime-SESSION-N.json`, связывает run/server/profile/protocol/pid и ровно указанный в нём `logs/SESSION-N-world.log`; проверяет owner/0600, dev+inode, отсутствие symlink/replacement/truncation и неизменность runtime artifact. Baseline — EOF и последние64КиБ для sequence; далее читается только новый append, максимум64КиБ за чтение/256КиБ всего. В evidence попадает только matched structured row, остальные логи не печатаются. Timeout, отсутствие row, неправильный actor/op/hash/seq/schema дают FAIL и не объявляются отказом сервера.

**Новая startup зависимость root:** текущий `run-isolated.py.start_world` не переносит эти host environment автоматически. Для собственного нового QA startup нужен явный reviewed opt-in `env.update(DEVGAME_SYNTHETIC_TEST='1',DEVGAME_S3_QA_WRONG_WORLD_TRACE='1')`; обычный default должен остаться off. Новый compiled Development dedicated также проверяет purpose/runName=t3-r1/run32/свой actual world/foreign UUID, loopback common, `DOTNET_ENVIRONMENT=Development`, `--s1-server`, Debug build и NGO204. Имеющийся Linux9 trace не содержит. Controller этот пакет не меняет и не запускает; его opt-in root поставляет отдельно. Guarded обычное markerless/production поведение не ослабляется.

## Применение и выполнение root

Последовательность после **того же** source review: v1 QA hooks/runner → окончательный product documents/NAV/WrongWorld пакет → эта QA delta; отдельный spawn fix включается в coherent candidate своим reviewed путём. Delta preimages намеренно равны frozen v1 after, а не текущему active cf6e. Нельзя копировать её целиком поверх параллельного helper writer: при drift нужен адресный merge/review.

```sh
cd /Users/vokinsilok/DevGame
python3 -B work/s3-t3-comms-isolation/staged-v2/apply-staged.py
```

До интеграции v1 ожидается `ACTIVE_CHANGED_REBASE_REQUIRED`; эта проверка только читает. Только root после review может применить оба файла через `--apply`, затем собрать новый coherent candidate и использовать новый executable SHA. Source manifest — pin исходников, не build attestation. Запуск остаётся через `tools/s3/comms-isolation-route.py` с `--source-manifest .../staged-v2/manifest.json`, `--cache-seconds 2`, новым уникальным `--route-id`, готовым t3-r1 и теми же guarded sessions/shared lock. Новый runtime запуск этому исполнителю не поручен.

Пример после review/apply/coherent build, explicit trace-enabled нового world startup и завершения прежних own native leases:

```sh
python3 -B tools/s3/comms-isolation-route.py \
  --run t3-r1 \
  --client /ABSOLUTE/PATH/NEW/DevGameS3 \
  --client-sha256 NEW_64_LOWERCASE_HEX_SHA256 \
  --source-manifest work/s3-t3-comms-isolation/staged-v2/manifest.json \
  --world-runtime /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/runtime-NEW_SESSION-N.json \
  --route-id comms-v2-attempt1 \
  --cache-seconds 2 \
  --seconds 900 \
  --physical-plan /ABSOLUTE/PATH/REVIEWED_PHYSICAL_PLAN.json
```

В world-runtime подставляется **новый существующий** artifact от данного startup, не буквальный placeholder и не старый `20261031-011533-d4f68e0c-2` Linux9. `physical-plan.contacts` должен довести1/3 до действительной близости; схема/предел32waypoints и optional ownership/storage сохраняются из v1. Root не должен слепо обновлять manifest ради source mismatch: сперва reviewed merge/source binding всей coherent wave.

Лимиты/изоляция/own cleanup и честные notice/PM privacy gaps v1 сохраняются. Полный COM/NAV/T3 PASS никогда не ставится. В этой работе допустимы и выполняются только source inspection, Python AST и безопасные `--help`; компиляция, тесты, native/apps, Unity, сеть, БД и сервисы не запускаются.
