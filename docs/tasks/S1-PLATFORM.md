# S1 · платформа — первый пакет

28.10.2026. Исполнитель platform_s1. Write scope: apps/common-server, contracts/platform/s1; после подтверждения координатора также apps/launcher. Общие документы/Unity/WIP других областей не изменялись.

Написано: [S1 v1 контракт](../../contracts/platform/s1/v1/README.md), [common-server](../../apps/common-server/README.md), отдельные PostgreSQL accounts/access/current lease. Account row lock обеспечивает единственность; явный revoke не снимает fencing до dedicated stopped/expiry. PBKDF2 passwords, opaque tickets, hashed tokens, env server secret. Нет офлайн-авторизации и gameplay API.

Активный launcher Program переключён на native S1Window с регистрацией/входом/запуском/остановкой. Старые полезные Avalonia/delivery исходники и licenses сохранены. Локальный stdin/stdout IPC nonce, catalog/select/admission/ping/pong/stop, account token не передаётся Unity. Отдельная кнопка подтверждает отзыв прежней сессии с показом server_id. Выбор сервера только в игре.

Собирается: .NET SDK10.0.301, Npgsql10.0.3, Avalonia12.1.4, lock restore; common-server и launcher compile: 0 предупреждений/ошибок. Тесты и QA по поручению только в T1. PostgreSQL startup/API, IPC с настоящей Unity сборкой, macOS/Windows UI, отказ связи/конкуренция ещё не проверены. Не принято владельцем.

Следующий интеграционный шаг: отдельная локальная platform БД/роль, env для common/dedicated/launcher, запустить первый Unity build, пройти registration→login→game catalog→issue→validate/renew→stop. В T1 адресно проверить lease revoke/ACK/expiry и конкурентный issue, затем native платформы/доставку/подписанный release. Сохранения не стирать.

## Второй связный пакет: signed install

Сохранённые ReleaseVerifier/ReleaseTransport/InstallArchive/InstallStore переиспользованы в активном S1ReleaseInstaller. Основной запуск получает descriptor common-server, проверяет новый pinned dev key, digest/profile/platform, staged tar и атомарную активацию; перед spawn revalidate, running version lease удерживается до process exit. Кнопки install/verify/repair и отмены; установка обновления во время игры запрещена. Manual executable только явно development-кнопкой.

Common-server: GET release descriptor и manifest/client.tar с range/ETag из отдельного local release root, без зависимости от Unity. Новый packaging helper в apps/common-server использует старый producer; TEST_ONLY/dev trust не становится production. Поля и env записаны в контракте/README. Исправлена очистка DEVGAME_SERVER_KEY/DEVGAME_WORLD_DATABASE из child env.

Проверка: common-server и launcher compile с locked restore — 0 ошибок/предупреждений. Упаковка настоящего build, скачивание/repair/update, native запуск и подпись/digest rejection не запускались: это адресная работа T1 после готовности Unity build. Source/provenance и совместимость должны быть проверены в T1, сохранённые тесты старого формата не являются приёмкой нового потока.

## Третий независимый пакет: SNP latest-own-copy

Контракт snapshot объявлен координатору до реализации. Добавлены server-only POST `/s1/v1/server/snapshots` с world key, whitelist view, существующим account и монотонным revision; PostgreSQL latest по server/account, equal payload idempotent, другой payload той же revision/старый revision409. GET `/snapshots` только account из launcher Bearer, не gameplay API. Additive schema не применялась к работающему сервису исполнителем; restart выполняет координатор.

Launcher: отдельное окно readonly copies, дата/revision, собственные health/money/ammunition/quest/item IDs, пустой результат «состояние ещё не получено». Catalog additive availability_status=unknown; available=false без телеметрии не обозначает offline. «Мир недоступен» только при будущем подтверждённом offline. Marker удаления/отзыва и живая телеметрия не реализованы этим минимальным shape; SNP-002 целиком не заявляется завершённым.

Проверка: compile common-server и launcher, locked restore, 0 ошибок/предупреждений. Работающие common-server/PG не останавливались. API/SQL/revision races/публикация из Unity/чужой account и native UI пока не проверены, остаются T1.

## T1 адресные исправления

По P2 review нормализованы BadHttpRequest/JSON binding errors в JSON INVALID_REQUEST (без Development stacktrace), limiter429 в JSON RATE_LIMITED. Launcher защищён от JsonException на пустых/plaintext/nonJSON ошибочных HTTP ответах и malformed success JSON; generic контролируемые ошибки не раскрывают raw body. Compile обоих проектов locked restore: 0 ошибок/предупреждений, reviewer t1_review уведомлён для retest.

Добавлен server-only heartbeat с configured world UUID/key, online<=capacity<=2 и строгим S1 profile/protocol. DB clock задаёт received/expiry TTL15с, каталог unknown до первого/online только свежий compatible/offline после TTL и null online. Public host/port только config. Root отправляет heartbeat5с вне physics. Additive schema не применялась исполнителем к работающему сервису; restart и адресный T1 retest у координатора/reviewer.

## T1 local native launcher bundle

Создан apps/launcher/tools/package-macos.py. Фактически собран framework-dependent Release .app: apps/launcher/Builds/S1/DevGameLauncher.app, CFBundleIdentifier=com.devgame.launcher.s1, actual Mach-O arm64 executable Contents/MacOS/DevGame.Launcher. Локальный .NET/AspNet10.0.9 найден в ~/.dotnet; Info.plist хранит только публичный DOTNET_ROOT для LaunchServices. Никаких ключей/токенов в bundle/plist. Ad-hoc signing и codesign --verify --deep --strict, plutil -lint прошли. GUI не запускался исполнителем; активный dotnet session63258 не останавливался. Полный .app path передан координатору для native CUA QA. Production подпись/публикация/notarization и Windows artifact этим пакетом не выполнялись.

### Адресное исправление heartbeat native IPC

По native T1 наблюдению координатора registration/login/install в .app прошли; Unity stdout был перенаправлен в Player.log, root исправляет OS pipe в клиенте отдельно. В S1GameBridge.Start lastPong теперь сбрасывается непосредственно перед Process.Start, чтобы время подготовки до spawn не съедало10с timeout. Locked compile launcher и повторный Release .app publish/sign/strict verify/plist lint прошли. Путь bundle прежний. IPC/native game вход этим compile/packaging не доказан, нужен retest r3 координатором; root Unity исполнителем не менялся.

### Адресное исправление Unity stdout engine redirect

Native r3 показал, что Unity engine перенаправляет fd1 в Player.log даже при Console.OpenStandardOutput. Launcher теперь запускает Unity с --s1-client -logFile -: лог Unity остаётся в перенаправленном stdout, bridge принимает только JSON с nonce, прочие строки не сохраняет. Секретов в argv нет. Locked compile и Release .app repack/sign/strict verify/plist lint прошли. Runtime retest остаётся координатору; другие процессы исполнителем не затронуты.

### Адресное исправление повторного запуска после child exit

Координатор подтвердил native IPC: с -logFile - клиент живёт несколько минут, игровой каталог получен. Полный мировой вход этим не доказан. Исправлен launcher UX: Process.Exited публикует изменение состояния, UI status callback заново вычисляет доступность «Запустить игру» по busy/account/child state; после фактического выхода дополнительная кнопка «Завершить игру» не нужна. Locked compile и .app repack/sign/strict verify/plist lint прошли. Другие процессы не затронуты; native retest кнопки и r4 game route у координатора.

### Canonical compatibility s1.0.2-dev

По согласованию root common heartbeat/catalog и launcher expected catalog/profile, publisher compatibility, installer profile revision/hash обновлены на s1.0.2-dev. HTTP s1-v1 остаётся, NGO102 принадлежит root Unity. Старые runtime/content1.0.1 отвергаются без fallback. Publisher пример r7/sequence5; старые immutable releases/evidence r5 не переписывались. БД/аккаунты/UUID/snapshots/сохранения не сбрасывались, процессы не трогались. SDK/NuGet lock не менялись. Compile common/launcher и .app Release publish/sign/strict verify/plist lint прошли; canonical runtime/native route требует retest root, native Windows pending.

### Checkpoint compatibility s1.0.3-dev — Format2 inventory / owner RPC

Подготовлены исходники common heartbeat/catalog, launcher expected profile/hash, publisher signed compatibility и активный контракт для s1.0.3-dev; HTTP s1-v1 не меняется, root NGO103. profile_sha256=a53a5fba58a621935a9a907e0688c823468b41ec6b5e97407bc2652182f1e4cc. Строгое отклонение .2 без fallback. Исторические r7 .2/sequence5/evidence не переписаны, будущий .3 signed release не опубликован.

Compile common и launcher locked restore: 0 ошибок/предупреждений. Отдельный native bundle apps/launcher/Builds/S1-next/DevGameLauncher.app (entrypoint Contents/MacOS/DevGame.Launcher) опубликован локально Release, ad-hoc sign, strict deep verify и plist lint passed. Живой apps/launcher/Builds/S1 bundle/PID10089 не затрагивались; сервисы/credentials/private releases/БД/сохранения не менялись. Runtime/native .3 проверка ещё требуется, Windows pending. SDK/deps lock не менялись. CURRENT/run-local/root Unity/build-manifest не редактировались.
