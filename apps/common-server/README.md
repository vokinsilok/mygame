# Общий сервер S1

Первый реализованный модуль C#/.NET 10: аккаунты, launcher login, каталог с heartbeat доступности и единственный управляемый lease. Не gameplay backend. [Контракт](../../contracts/platform/s1/v1/README.md) — единственный источник wire-полей и переходов.

## Запуск локального стенда

Нужна отдельная приватная PostgreSQL БД и роль, владеющая только этой БД. Не используйте БД Unity. Существующие сохранения/базы не удаляются. Сервис при запуске создаёт три таблицы `platform_accounts`, `platform_access`, `platform_leases` через `schema.sql`; схема первого пакета additive. Production-миграции и восстановление ещё не проверены.

В окружении процесса задать `DEVGAME_PLATFORM_DB` (Npgsql connection string отдельной БД), `DEVGAME_WORLD_KEY` (случайный секрет минимум 32 байта; тот же только в dedicated), при необходимости `DEVGAME_WORLD_ID`, `DEVGAME_WORLD_HOST`, `DEVGAME_WORLD_PORT`. Default UUID и профиль определены контрактом. Секреты не сохранять в репозиторий/CLI-аргументы/отчёты. `ASPNETCORE_URLS` по умолчанию `http://127.0.0.1:5080`; доступ извне только через HTTPS с корректной настройкой TLS/прокси и ограничением server-only путей. Loopback S1 не является production release.

Из корня проекта:

```sh
~/.dotnet/dotnet build apps/common-server/CommonServer.csproj -p:RestoreLockedMode=true
~/.dotnet/dotnet run --no-build --project apps/common-server/CommonServer.csproj
```

SDK 10.0.301 закреплён global.json, Npgsql 10.0.3 и транзитивные версии — packages.lock.json. API Npgsql сверено с [официальной документацией](https://www.npgsql.org/doc/basic-usage.html). Пароли PBKDF2-SHA256, случайная соль 16 bytes, 600000 итераций, результат32 bytes; opaque tokens 32 случайных bytes, в БД только SHA256. Lease/account row lock сериализует переходы; DB clock назначает expiry. Глобальный лимит запросов 120/min/IP — базовая защита первого пакета, не проверка нагрузки/защищённости production.

## Launcher

Активный Program запускает новый S1Window. Старые Avalonia/доставка/OAuth/gameplay исходники сохранены кандидатами, но старый поток не вызывается. `DEVGAME_COMMON_URL` по умолчанию loopback5080. Ручной development-route `DEVGAME_CLIENT_EXECUTABLE` — абсолютный путь к бинарнику Unity, например `apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS1` после раскрытия в полный путь. Account token только в памяти launcher; bootstrap через pipes и nonce, argv `--s1-client -logFile -`. Выбор мира в Unity. Кнопка завершения прежней сессии показывает server_id и требует явного подтверждения; issue до ACK/expiry получает конфликт. Лаунчер работает до закрытия клиента; закрытие окна предлагает завершение игры/отмену.

## Граница готовности

Common-server и launcher собираются с locked restore. PostgreSQL startup/API, конкурентные переходы, обрыв сети, native UI и launcher→Unity пока не проверены. Это первый связный пакет, не T1. Восстановление/подтверждение email, смена пароля пока не подключены; heartbeat доступности описан ниже и ожидает адресного retest; readonly snapshots описаны ниже и пока не проверены интеграционно; подписанная установка описана ниже и пока не проверена интеграционно. Новая схема не читает старые backend аккаунты и не объявляет их миграцию выполненной.

## Локальный подписанный client release

Сохранённые ReleaseVerifier/ReleaseTransport/InstallArchive/InstallStore подключены к новому S1 потоку. Common-server отдаёт descriptor и immutable manifest/tar из `DEVGAME_RELEASE_ROOT`; мир может быть остановлен. Launcher основной кнопкой запускает только установленный/повторно проверенный `VerifiedInstallHandle`, pinned lease удерживается до выхода процесса.

Новый локальный publisher `apps/common-server/package-s1.py` использует неизменённый `tools/release-delivery/release_delivery.py` и его [зависимости](../../tools/release-delivery/requirements.lock). Python должен иметь этот закреплённый cryptography runtime. Каталог release и приватный ключ должны находиться вне репозитория. Не подставлять production ключи. Пример после настоящего Unity build (пути раскрываются в shell; секретное содержимое ключа не передаётся аргументом):

```sh
python3 apps/common-server/package-s1.py \
  --source "$PWD/apps/unity/DevGame/Builds/S1/macOS" \
  --entrypoint DevGameS1.app/Contents/MacOS/DevGameS1 \
  --os macos --arch arm64 \
  --release-id "$DEVGAME_NEXT_RELEASE_ID" --sequence "$DEVGAME_NEXT_RELEASE_SEQUENCE" \
  --root "$HOME/Library/Application Support/DevGame-S1-releases" \
  --private-key "$HOME/Library/Application Support/DevGame-S1-keys/release-private.pem"
```

`--arch` должен соответствовать реальному бинарнику (для universal2 указать universal2); helper это не измеряет. Он создаёт новый RSA3072 dev key0600, deterministic tar, полный file inventory, подписывает TEST_ONLY manifest и атомарно устанавливает selected.json/public dev-trust.json. Приватный ключ не попадает в release. Provenance source_sha256 здесь digest входного build inventory, deps_sha256 — Unity packages-lock, evidence_sha256 фиксирует «local development package; gameplay/T1 not verified», а не заявляет игровые проверки. Настоящее source/build evidence нужно закрепить в воротах T1. Symlinks/неподдерживаемые пути приводят к отказу, не к молчаливой потере файлов.

Common-server: `DEVGAME_RELEASE_ROOT` = каталог root из примера. Launcher: `DEVGAME_RELEASE_TRUST` = `root/dev-trust.json`. Это локальная установка public trust из publisher, не загрузка доверия с HTTP. Срок dev manifest/trust максимум7 суток, после истечения нужен новый release_id и возрастающий sequence; старый ID не переподписывается с новым содержимым. По умолчанию endpoint loopback5080; только явный local test-контекст разрешает HTTP. Для внешней доставки нужен HTTPS.

Кнопка «Установить / проверить / восстановить» проверяет текущий release, чинит доказанное повреждение в новой version directory и активирует после остановки клиента. Основной «Запустить игру» повторяет проверку/установку и revalidate непосредственно перед spawn. «Отменить загрузку» отменяет текущую операцию с сохранением прежнего выпуска. Local install root: LocalApplicationData/DevGame/S1/installed-client. Новая sequence обновляет release; старые целые версии сохраняются. Не добавлены production rotation/revocation service, обновление самого launcher и доказывающий T1 интеграционный прогон.

Ручной путь сохранён только для разработки: одновременно `DEVGAME_ENABLE_UNVERIFIED_CLIENT=1` и `DEVGAME_CLIENT_EXECUTABLE` включает явно помеченную development-кнопку. Основной поток его не читает. Дочерний клиент не наследует DEVGAME_SERVER_KEY/DEVGAME_WORLD_DATABASE/DEVGAME_WORLD_KEY/DEVGAME_WORLD_DB/DEVGAME_PLATFORM_DB.

## Копии своих персонажей

Добавлена additive таблица `platform_snapshots`; после перезапуска common-server создаст её без изменения существующих аккаунтов/lease/сохранений мира. Работающий сервис этой задачей не перезапускался. Dedicated публикует только разрешённый view по POST `/s1/v1/server/snapshots` с world-bound X-Server-Key. Увеличение revision атомарно, equal payload idempotent, конфликт/старый revision409. GET `/s1/v1/snapshots` фильтруется исключительно account из Bearer token. Точный shape/ограничения — в контракте.

Launcher «Мои персонажи · последние копии» показывает данные, дату/revision и измеренное состояние доступности из catalog; `availability_status=unknown` до первого heartbeat отображается как неизвестная доступность, без выдуманного offline. Пустой список — «состояние ещё не получено». Это просмотр копии, без команд изменения gameplay. Публикация идёт после durable commit мира; её отказ не отменяет игровой результат, повтор использует прежние revision/captured_at/payload. Полный SNP-002 marker удаления/отзыва пока не реализован. Heartbeat доступности добавлен отдельным пакетом.

## T1 исправления ошибок и heartbeat

JSON binding errors (malformed/missing/type/unknown snapshot fields) перехватываются как generic JSON400 INVALID_REQUEST без Development stacktrace. Rate limiter возвращает JSON429 RATE_LIMITED. Launcher нормализует ошибочный/пустой nonJSON ответ до контролируемой ошибки без JsonException из async click.

Additive platform_world_heartbeats и server-only POST `/s1/v1/server/heartbeat` принимают configured world key/UUID, online<=capacity<=2, строго S1 profile/protocol. Времена/TTL15секунд назначает DB clock. До первого heartbeat каталог unknown; свежий compatible online; после TTL offline/online=null. Dedicated cadence5секунд, вне physics. Host/port только config. Подробный shape — контракт.

Оба проекта компилируются, сервисы исполнителем не перезапускались. Адресный retest invalid input/error parsing и heartbeat выполняет T1 reviewer после согласованного restart координатором.

## Подготовленный lock s1.0.3-dev

Исходники common/launcher/publisher теперь строго требуют s1.0.3-dev (Format2 inventory/owner RPC), HTTP s1-v1; NGO103 принадлежит root Unity. Перед примером publisher root задаёт DEVGAME_NEXT_RELEASE_ID/DEVGAME_NEXT_RELEASE_SEQUENCE для нового выпуска, не ID старого r7. .3 release ещё не опубликован, credentials/private releases не изменялись. Старый .2 отклоняется PROFILE_INCOMPATIBLE, fallback отсутствует. Для retest собран отдельный bundle apps/launcher/Builds/S1-next/DevGameLauncher.app; живой S1 bundle не перезаписывался. Сервисы не перезапускались, БД/сохранения не сбрасывались.


## Активный S2 lock

Текущая подготовка: s2.0.1-dev/profile_id=s2, HTTP s1-v1, Unity NGO201. Точный digest и snapshot view2 — contracts/platform/s1/v1/README.md, раздел «Активный compatibility S2». Предыдущие S1 разделы исторические. Heartbeat/catalog ограничены10; schema.sql содержит безопасное расширение существующего CHECK. Оно ещё не применялось к live DB. Common не выдаёт selected descriptor S1 за S2. Новый bundle apps/launcher/Builds/S2/DevGameLauncher.app; требуется интеграция и T2, сервисы этим шагом не перезапускались. Publisher сохраняет прежнее имя package-s1.py, выпускает только S2 compatibility и не переписывает immutable S1 release.
