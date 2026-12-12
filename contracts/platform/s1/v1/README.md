# Common-server S1 v1 — протокол входа

Статус: закреплённый первый контракт 28.10.2026; реализация и T1 отдельно. База URL `/s1/v1`. UTF-8 JSON, snake_case, UUID строками, время UTC ISO-8601. Только HTTPS вне loopback. Ответы `Cache-Control: no-store`. Ошибка: `{ "error": "CODE" }`. Пароли/токены не помещать в URL, аргументы процесса или логи. Клиент не подключается к PostgreSQL.

## Аккаунт и каталог

* `POST /accounts` `{login,email,password}` → 201 `{account_id}`; login 3–32 ASCII буквы/цифры/underscore, без учёта регистра; пароль 12–128 символов; email до 254. Конфликт 409 `ACCOUNT_EXISTS`. Подтверждение email и восстановление ещё не реализованы; неподтверждённый email не пригоден для восстановления.
* `POST /login` `{login,password}` → `{account_id,access_token,expires_at}`. Opaque access token на 12 часов; несколько launcher login разрешены, игру не вытесняют. Ошибка 401 `UNAUTHORIZED`.
* `POST /logout` Bearer access → 204; отзывает только этот launcher login. Прекращение игры требует revoke.
* `GET /catalog` Bearer access → `{servers:[{server_id,name,theme,host,port,protocol_version,profile_version,available,online,capacity}]}`. `available=false` и `online=null`, пока нет достоверной телеметрии; latency измеряет клиент. Выбор мира только внутри игры.

## Единственная игровая сессия

Все клиентские вызовы ниже — Bearer access. Поля состояния: `{account_id,server_id,session_id,generation,expires_at,state}`; state `active|revoking|stopped`, generation монотонно растёт на аккаунт. Lease 30 секунд, dedicated продлевает каждые 5 секунд (BAL-001). Dedicated прекращает управление к последнему `expires_at`; при сбое HTTP действует только оставшийся lease. Не продлевать локально. Время сравнивать с запасом против clock skew; часы серверов синхронизированы.

* `GET /sessions/current` → состояние либо 204; может вернуть истёкшее состояние для показа.
* `POST /sessions/issue` `{server_id}` → состояние плюс `{ticket}`. 409 `SESSION_ACTIVE` при неистёкшем active/revoking. 404 `SERVER_UNKNOWN`. Ticket opaque, только для выбранного dedicated. Потерянный ответ безопасно ведёт к ожиданию expiry; автоматический повтор не вытесняет старую сессию.
* `POST /sessions/revoke` `{session_id,generation}` → состояние `revoking`. Вызывается только после явного подтверждения игроком замены/остановки. Чужой либо устаревший tuple → 409 `SESSION_MISMATCH`. Revoke не сокращает последний lease: до ACK/expiry новый issue запрещён. Повтор того же revoke допустим.

Dedicated использует только private server credential: заголовок `X-Server-Key` (из env, уникальный на мир). Не передавать его launcher/client. В тело каждого server-only запроса входят `{server_id,account_id,session_id,generation,ticket}`. Любое несовпадение tuple/ticket/credential → 401 `UNAUTHORIZED`.

* `POST /server/validate` → состояние только при active и ещё действующем lease. Вызывается при принятии транспорта до выдачи управления. Проверка не продлевает lease.
* `POST /server/renew` → состояние с новым expires_at (DB now +30 с) только для active и неистёкшего lease. Revoke/expiry → 401. После отказа dedicated немедленно прекращает управление, затем `/server/stopped`.
* `POST /server/stopped` → состояние `stopped` и expires_at=DB now. Dedicated посылает только после фактического прекращения управления и fencing старого tuple. Повтор безопасен. Старые session/generation не могут остановить новую сессию.

После revoke клиент повторяет issue только после фактического stopped или expiry. Обычный login и каталог никогда не меняют lease. Сервер не имеет офлайн-обхода. Одновременные issue/renew/revoke сериализованы блокировкой строки аккаунта PostgreSQL; один current lease на аккаунт. Смена generation запрещает старому dedicated возобновлять управление. Клиент Unity обязан также запрещать два одновременных transport подключения с одним tuple внутри одного dedicated.

## Передача launcher → Unity

Аккаунтный access token остаётся только в памяти лаунчера. Unity получает каталог через аутентифицированный локальный IPC, выбирает server_id и запрашивает issue через launcher; ticket и tuple пересылаются dedicated в connection approval. Этот протокол не объявляет прежние Python/JWT/identity-grant API совместимыми. IPC, signed dev releases и UI замены реализованы отдельными пакетами ниже; снимки и полный release lifecycle до T1 не приняты.

## IPC S1 v1

Дочерний Unity процесс запускается с аргументами `--s1-client -logFile -`; stdin/stdout перенаправлены launcher. JSON-lines snake_case, случайный nonce 32 bytes hex выдаётся только через stdin. Bootstrap `{kind:"bootstrap",nonce,common_url}` не содержит account access. Каждый следующий пакет содержит тот же nonce. Unity запрашивает `{kind:"catalog",nonce}` → launcher отвечает `{kind:"catalog",nonce,servers:[...]}` из HTTP каталога. Unity посылает `{kind:"select",nonce,server_id}` → `{kind:"admission",nonce,account_id,server_id,session_id,generation,expires_at,ticket,host,port,profile_version}` либо `{kind:"error",nonce,error}`. После ошибки SESSION_ACTIVE нет автоматической замены. Launcher каждые 2с посылает `ping`, Unity отвечает `pong`; 10с без ответа прекращают локальную игру. `stop` требует корректного выхода клиента; 5с до forced termination. Unity при потере pipe/heartbeat прекращает управление и выходит. Произвольные stdout строки не являются протоколом и не сохраняются.

Default world `75e6925e-44e7-4786-9a25-6cb21ff6f904`, port `7777`, profile_version `s1.0.3-dev`, protocol_version `s1-v1`. Каталог сначала показывает недостоверную доступность как false; локальный S1 допускает попытку входа для ручного запуска стенда, это не измеренная online-телеметрия.

## Подписанный локальный release S1

`GET /s1/v1/releases/current` → `{release_id,payload_sha256,sequence,compatibility:{protocol,profile_id,profile_revision,profile_sha256,content_sha256}}`, либо 503 `RELEASE_UNAVAILABLE`. Публичная доставка не требует работающего Unity мира: `GET /releases/{release_id}/manifest.json`, `GET /releases/{release_id}/{os}-{arch}-client.tar` с Content-Length, strong ETag, Range/If-Range. Common-server использует отдельный `DEVGAME_RELEASE_ROOT`; доступ разрешён только к этим именам, без symlink/path escape. `selected.json` — локальный атомарно заменяемый указатель на неизменяемый release; manifest/artifacts старого ID не перезаписываются.

Для S1 переиспользован wire [release-delivery/v1](../../release-delivery/v1/README.md), только `TEST_ONLY`, с новым локальным dev RSA3072-PSS ключом. Это не production trust. Launcher читает ключи только из локального `DEVGAME_RELEASE_TRUST`: `{channel:"TEST_ONLY",keys:{key_id:public_pem},revoked:[],trust_until:unix_seconds,minimum_sequence:integer}`. Никакие keys из HTTP descriptor не принимаются. Trust expiry не продлевается по сети. Descriptor задаёт ожидаемые digest/compatibility/sequence; manifest проверяется pinned ключом до извлечения. Первый dev profile строго `s1.0.3-dev`, protocol `s1-v1`; другой профиль отклоняется.

Launcher основной маршрут: download/verify/repair в staging → полная digest/mode/inventory проверка → атомарная активация immutable version → повторная проверка непосредственно перед spawn. Durable sequence floor запрещает откат; один release_id с другими bytes запрещён. Running version удерживается kernel lease до выхода дочернего клиента. Обновление/repair установки выполняется после выхода игры. Есть отмена загрузки; прежняя целая версия/partial данные сохраняются. Отдельная кнопка установки также повторно проверяет и восстанавливает текущий release.

HTTP разрешён только явно локальному development loopback в test-контексте. Внешний transport сохраняет HTTPS. `DEVGAME_ENABLE_UNVERIFIED_CLIENT=1` открывает отдельную development-кнопку ручного пути `DEVGAME_CLIENT_EXECUTABLE`; основной запуск никогда не использует этот путь. Этот режим не считается проверенной установкой/T1.

## Собственные read-only копии персонажей — SNP S1

Dedicated публикует **после устойчивого gameplay commit**, отдельно от успеха игровой операции:

`POST /s1/v1/server/snapshots`, `X-Server-Key` того же мира, тело:

```json
{
  "server_id":"75e6925e-44e7-4786-9a25-6cb21ff6f904",
  "account_id":"aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
  "character_id":"bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
  "revision":1,
  "captured_at":"2026-10-28T12:00:00Z",
  "view":{
    "health":100,
    "money":0,
    "ammunition":24,
    "quest":"not_started",
    "rifle_id":"cccccccc-cccc-4ccc-8ccc-cccccccccccc",
    "detector_id":null,
    "artifact_id":null
  }
}
```

Все поля обязательны, неизвестные поля запрещены. UUID account/character непустые, account должен существовать. revision — положительный int64, монотонный **на (server_id,account_id)** и сохраняемый владельцем мира; рестарт не сбрасывает revision. captured_at — ISO8601 UTC (offset нормализуется в UTC), не default/не более5 минут в будущем; старые разрешённые копии допускаются. health — конечное число0..100, money — int64>=0, ammunition — int32>=0, quest — строка<=128 символов (публичный статус, без скрытых условий); item IDs — непустой UUID или null. Не отправлять полный world state, чужие вещи/координаты, приватные админские записи, секреты заданий и ключи.

Ответ200 — принятый snapshot. Первый или больший revision атомарно заменяет latest. Equal revision и те же нормализованные поля →200 idempotent; equal с иным payload →409 `SNAPSHOT_CONFLICT`; меньший →409 `SNAPSHOT_STALE`. Неверный key/server →401, несуществующий account →401, некорректные значения →400 `SNAPSHOT_INVALID` (ошибки структуры JSON также400). Сравнение всего whitelisted payload выполняется в PostgreSQL jsonb под account row lock. Серверная копия не изменяет gameplay и не служит восстановлением имущества. Повтор после reconnect/checkpoint использует тот же revision, captured_at и payload; потеря публикации не откатывает игровой commit.

`GET /s1/v1/snapshots`, Bearer launcher access → `{snapshots:[snapshot,...]}` только account из токена. Нет параметра для чужого account. Пустой массив означает **«состояние ещё не получено»**, а не нулевой выдуманный инвентарь. Launcher показывает дату, revision и readonly view.

Каталог расширен additive полем `availability_status:"unknown"|"online"|"offline"`. До первого heartbeat S1 выдаёт `unknown`, available=false, online=null: это не свидетельство остановки мира. Launcher пишет «доступность мира не подтверждена». Надпись **«мир недоступен»** разрешена только при достоверном status=offline. При ошибке каталога копия остаётся с датой и неизвестной доступностью. Heartbeat доступности описан ниже; marker удаления/отзыва персонажа этим минимальным shape пока не реализован; они не должны интерпретироваться как выполненный SNP-002 целиком.

## Heartbeat доступности мира

`POST /s1/v1/server/heartbeat`, `X-Server-Key`, тело `{server_id,online,capacity,profile_version,protocol_version}`. Все поля обязательны; unknown поля запрещены. `server_id` строго совпадает с configured UUID владельца world key. online — int0..2, capacity — int1..2, online<=capacity. Для S1 версии строго `s1.0.3-dev` / `s1-v1`; несовместимость409 `PROFILE_INCOMPATIBLE`, некорректный счётчик400 `HEARTBEAT_INVALID`, чужой key/world401. Никаких host/port из запроса: публичные host/port берутся только из конфигурации common-server.

Ответ200 `{server_id,received_at,expires_at}` — UTC ISO8601, время назначает PostgreSQL clock, expires_at=received_at+15секунд. Dedicated отправляет раз в5секунд вне physics tick. Common-server хранит последний heartbeat устойчиво; до первого status unknown, свежий совместимый →available=true/status online/online=count, после TTL →available=false/status offline/online=null. Capacity stale возвращается к configured S1 limit2. Heartbeat сообщает свежесть процесса/совместимость, не доказывает длительный нагрузочный онлайн и не продлевает игровой lease.

Невалидный JSON/обязательные поля/типы нормализованы HTTP400 `{error:"INVALID_REQUEST"}`; исключения binding не возвращают Development stacktrace. Лимит запросов возвращает HTTP429 `{error:"RATE_LIMITED"}`. Launcher безопасно переводит пустой/nonJSON неуспешный ответ в generic `InvalidOperationException` (PLATFORM_HTTP_ERROR/RATE_LIMITED), malformed successful JSON — PLATFORM_RESPONSE_INVALID; raw response не показывается и не попадает в логи.

## Исторический compatibility — T1 build s1.0.2-dev

Профиль исторического r7: profile_version=`s1.0.2-dev`, HTTP protocol_version=`s1-v1`; root Unity использует NGOProtocolVersion102. Предыдущие runtime/content s1.0.1-dev не совместимы и не получают fallback: dedicated heartbeat409 PROFILE_INCOMPATIBLE, launcher catalog/manifest PROFILE_INCOMPATIBLE. Исторический неизменяемый signed release `s1.0.2-dev-macos-r7`, sequence5; publisher принимает release_id/sequence параметрами, без изменения старых неизменяемых releases.

Точный compatibility signed payload/descriptor:

```json
{
  "protocol":"s1-v1",
  "profile_id":"s1",
  "profile_revision":"s1.0.2-dev",
  "profile_sha256":"fc90efad009598df5ebe57d7beb5c2942e21b396a9a953214af321075033d70f",
  "content_sha256":"SHA256 canonical build file inventory; actual digest assigned during package"
}
```

Последнее значение в примере — пояснение; wire требует реальный64символьный lowercase SHA256 из publisher. Launcher закрепляет profile_sha256 вместе с revision; затем проверяет exact payload digest и каждый файл. UUID мира, аккаунты, lease generation и snapshots не сбрасываются. Старые подтверждения r5 сохраняют историческую версию, не являются проверкой canonical r7. Native Windows остаётся отдельной непроверенной платформой.

## Исторический compatibility исходников — s1.0.3-dev

Подготовлен узкий lock для world inventory Format2 и новых owner NetworkVariables/RPC: profile_version=`s1.0.3-dev`, HTTP protocol_version=`s1-v1`, root NGOProtocolVersion103. Common heartbeat/catalog и launcher catalog/installer требуют только этот профиль. Старые runtime/content s1.0.2-dev отклоняются: heartbeat409 PROFILE_INCOMPATIBLE, launcher PROFILE_INCOMPATIBLE, без fallback. Wire формы HTTP/IPC остаются прежними.

Compatibility будущего signed payload/descriptor: protocol=`s1-v1`, profile_id=`s1`, profile_revision=`s1.0.3-dev`, profile_sha256=`a53a5fba58a621935a9a907e0688c823468b41ec6b5e97407bc2652182f1e4cc`, content_sha256 — фактический SHA256 canonical file inventory при упаковке. Последний digest не назначается заранее. Signed .3 release ещё не опубликован; r7 .2/sequence5 и его evidence остаются историческими неизменяемыми фактами, не свидетельством проверки .3.

Новый launcher bundle для retest подготовлен отдельно: `apps/launcher/Builds/S1-next/DevGameLauncher.app`. Существующий S1 bundle живого launcher не заменялся. UUID мира/аккаунты/snapshots/сохранения и credentials/private releases не меняются. Интеграционный/native retest .3 ещё требуется; Native Windows не заявляется проверенным.


## Активный compatibility S2 — s2.0.2-dev

HTTP/IPC сохраняют `/s1/v1` и `s1-v1`, без fallback старого профиля. Текущий profile_id=`s2`, profile_revision/profile_version=`s2.0.2-dev`, profile_sha256=`2a4850a038f222bee2aea89765edaca3edf250672daadb3f3434bea54a1e55b6` (SHA256 UTF-8 revision). Unity root использует NGOProtocolVersion202. Publisher, common selected descriptor и launcher verifier требуют этот lock; bridge проверяет revision/protocol до issue. Content SHA256 назначается по фактическому inventory при публикации. Исторические S1 releases/r9 остаются immutable; их прежний descriptor не считается S2. Если selected ещё S1, новый common возвращает503 PROFILE_INCOMPATIBLE.

S2 heartbeat и каталог: online0..10, capacity1..10 и online<=capacity; configured fallback10, TTL15с, cadence5с. Schema migration расширяет существующий bounded CHECK до10 без удаления данных; она применяется при следующем запуске common. Это подготовка T2, не доказательство10 активных клиентов. Lease30с/renew5с, одна сессия на аккаунт, fencing/revoke и credential правила остаются прежними.

Owner-only `/snapshots` и server-only публикация сохраняют базовую allowlist S1, revision/idempotency и атомарность. Optional расширение view: либо все поля ниже отсутствуют/null (legacy view), либо весь набор с `view_version:2`:

* `life_state`: `conscious|unconscious|dead` (HP-003);
* `hunger`, `thirst`, `stamina`: конечные числа0..100;
* `blood_ml`: конечное число0..5000, миллилитры;
* `equipped_hands_template`: ограниченный ASCII catalog template key, regex `[A-Za-z][A-Za-z0-9_.-]{0,63}`; например `Food`, `Water`, `Bandage`, `Medkit`, `Rifle`, `Detector`, `RepairKit`, `None`, `Saline`, `Splint`, `Painkiller`, `Antiseptic`, `Enterosorbent`, `Antibiotic`, `Sedative`, `Cloth`, `ScrapMetal`. Неизвестный ключ launcher показывает как «нет данных»;
* `carried_weight_kg`: конечное число0..10000, килограммы;
* `level`: целое1..50;
* `stash_taken`: boolean, найден ли единственный стартовый тайник.

Полный набор обязателен для view_version2; неизвестные поля запрещены. Не публиковать inventory, операции, внутренние flags, auth/секреты. Старый view читается как «Физиология S2 ещё не получена», без выдуманных нулей. Новые optional null-поля не сериализуются common; старые nullable item IDs сохраняют исходную форму для equal-revision idempotency. Launcher показывает дату/revision, поля S2 и перевод template на русский; окно содержит только чтение/обновление и не меняет gameplay. Live/native проверка view отложена до интеграции T2.

Отдельный framework-dependent ad-hoc macOS bundle: `apps/launcher/Builds/S2/DevGameLauncher.app`; S1 bundle и работающий процесс не заменены. Auth/password/recovery поведение не изменялось. Новый подписанный игровой release этим шагом не публиковался.

30.10.2026: s2.0.2-dev/NGO202 заменяет активный wire-профиль после добавления owner-only выбора входа и модификаторов травм. Старые immutable s2.0.1 releases и сохранения Format4 не переписываются. Клиент201 не допускается к серверу202; требуется обычное подписанное обновление.


## Активный compatibility S3 — s3.0.0-dev

05.11.2026. HTTP/IPC сохраняют `/s1/v1` и `s1-v1`; profile_id=`s3`, profile_revision/profile_version=`s3.0.0-dev`, profile_sha256=`fbee582889c3872ac082a4d5416a62d04199d45f51f969b5d4903f1f18128d11`, NGO204. Capacity1..50, online0..capacity; heartbeat TTL15с/cadence5с, lease30с/renew5с. Исторический S2 раздел выше описывает прежний профиль и не подтверждает готовность S3/T3.

View сохраняет `view_version:2` и прежнюю allowlist/ownership/idempotency. `hunger` и `thirst` остаются конечными числами0..100. Для S3 `stamina` — конечное число0..125: базовый запас100 увеличивается эффектом выносливости до125, фактическое значение публикует авторитетный игровой сервер. Остальные поля/границы и запрет скрытых gameplay/auth данных прежние; legacy view поддерживается. Launcher читает и показывает численное значение без ограничения100.

Лимиты common API: `/login` и `/accounts` разделяют120 запросов/IP за60с, включая routing aliases со слешем и регистром. До работы с БД действует общий coarse-бюджет1024/IP; защищённые запросы дополнительно ограничены120 за60с по проверенному accountId, общему для его access tokens. Валидация токена и срока доступа предшествует account bucket/cache; raw bearer не является ключом лимитера. Серверные endpoints с верным ключом настроенного мира имеют4096 запросов/60с; неверные серверные ключи сохраняют отдельный120/IP и coarse-бюджет. Публичные signed release/current/download сохраняют прежнюю обработку вне этого API scope.

Окно60с начинается с первого monotonic acquisition; очереди нет. Общая таблица ограничена4096 counters, удаляются только истёкшие окна, активные не вытесняются. Переполнение/исчерпание возвращает HTTP429 `{error:"RATE_LIMITED"}`. Эти изменения собраны и прошли source review; реальные API regressions и весь T3 ещё требуют результатов.
