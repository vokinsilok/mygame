# Локальный стенд S1

Запуск из любого каталога: `tools/s1/start.sh` (абсолютный либо раскрытый от корня путь). Нужны Python3, .NET SDK из global.json common-server и `/opt/homebrew/opt/postgresql@16/bin`. Скрипт создаёт только новый выделенный `work/s1-local/postgres`, bind loopback55432, отдельные БД/роли `s1_common`, `s1_world` и применяет актуальные additive SQL-схемы common/world. Чужой каталог, кластер другой версии или занятый порт не принимаются. Start повторяется без wipe, существующие роли/пароли не переопределяет.

- `tools/s1/status.sh` — локальный статус/PID.
- `tools/s1/run-common.sh` — locked compile и foreground common-server на loopback5080. Остановить Ctrl+C.
- `python3 tools/s1/local.py exec -- /absolute/path/to/dedicated --s1-server` — передать приватное окружение игровому процессу; фактические игровые argv определяет Unity composition координатора.
- `tools/s1/stop.sh` — штатный fast shutdown **только этого PostgreSQL**. Сначала завершить общий/игровой процессы. Данные не удаляются; следующий start возобновит кластер.

Для Unity Editor окружение задаётся **до** запуска нового Editor: `. /absolute/project/work/s1-local/private.env`, затем запуск Editor обычным маршрутом. Уже открытый Editor не получает новое окружение. Для launcher тот же `local.py exec -- dotnet run --project ...` передаёт common URL; путь client build задаётся отдельной переменной согласно README launcher. Скрипты сами не запускают игру, Editor или фоновые агенты.

Default server UUID `75e6925e-44e7-4786-9a25-6cb21ff6f904`; common URL `http://127.0.0.1:5080`; game port7777. Приватный env одновременно содержит:

| Common-server | Dedicated |
|---|---|
| DEVGAME_PLATFORM_DB | DEVGAME_WORLD_DATABASE |
| DEVGAME_WORLD_ID | DEVGAME_SERVER_ID |
| DEVGAME_WORLD_KEY | DEVGAME_SERVER_KEY |
| ASPNETCORE_URLS | DEVGAME_COMMON_URL |
| DEVGAME_WORLD_HOST / DEVGAME_WORLD_PORT | те же host/port каталога |

UUID/key в обеих границах совпадают. Случайный server secret создаётся один раз, либо берётся из приватного `DEVGAME_SERVER_KEY`/`DEVGAME_WORLD_KEY` на самом первом старте; дальнейшие старты используют сохранённый secret. Пароли БД разные и генерируются отдельно. Секреты находятся только в `work/s1-local/private.json` и `private.env`, режим0600, весь каталог0700. Не копировать эти файлы в отчёты/репозиторий. Не применять `set -x`/`env`/вывод private.env при запуске. В процессах секреты передаются environment, не argv. Postgres log остаётся внутри приватного каталога.

Служба/launchd/cron и автоматическое расписание не создаются. Это локальная development среда; доступность PostgreSQL и compile не означают пройденный T1, защищённый production deployment или игровой результат.

## Linux dedicated в локальном Docker Desktop

`tools/s1/run-linux-server.sh prepare-image` собирает локальный runtime image на официальном `ubuntu:24.04` под linux/amd64, устанавливая системные Mono/native зависимости. Игра, БД и секреты в image не копируются. `check` проверяет наличие x64 ELF executable, UnityPlayer.so, Data и image; `run` явно запускает готовый bundle. Путь: `apps/unity/DevGame/Builds/S1/linux/DevGameS1Server`. Без готовой сборки run отказывается работать. Зависимости минимально практические для headless Player, но достаточность подтверждается только реальным runtime; установленный на host Mono не подменяет bundled Unity Mono.

Порядок: start.sh → common-server в отдельном процессе → prepare-image → check → run. Сервер запускается foreground, build volume read-only, root filesystem read-only, пользователь10001, capabilities сняты, privileged отсутствует. Запись только в tmpfs/tmp; игровая сохранность — в PostgreSQL. Публикуется только UDP `127.0.0.1:7777`, не внешний интерфейс. Внутри контейнера явные `DEVGAME_GAME_BIND=0.0.0.0`, `DEVGAME_LOCAL_CONTAINER=1`, common URL `http://host.docker.internal:5080`; host в world connection string заменяется на `host.docker.internal`. Общая БД dedicated не передаётся.

Env-file создаётся0600 под приватным work/s1-local, значения не передаются argv/в image и файл удаляется при завершении/обычном Ctrl+C. SIGKILL/авария host могут оставить `.docker-env-*`; не публиковать приватный каталог. Имя контейнера случайное с local label, Ctrl+C останавливает только этот контейнер. Docker daemon локального пользователя имеет доступ к environment контейнера; образ хранит только ОС/библиотеки. Автоматической службы/фонового запуска helper не создаёт.

Docker Desktop здесь linux/aarch64: dedicated x64 использует `--platform linux/amd64` и эмуляцию. Это способ локальной проверки совместимости, а не native Linux performance/поддержка production. Системные требования Unity Server указывают Ubuntu22.04/24.04 AMD64 без эмуляции: [официальные требования](https://docs.unity3d.com/6000.0/Documentation/Manual/system-requirements.html). Будущие запуски common получают DOTNET_ENVIRONMENT=Development; существующий процесс изменением private.env не перенастраивается.

Для адресной диагностики startup доступны `run --interpreter --startup-seconds 30`: MONO_ENV_OPTIONS передаётся в приватном env-file; после окна выполняется штатный stop только своего контейнера. На текущем Unity Mono amd64 этот режим **не устранил** x86-codegen assertion, поэтому повторять его без нового изменения не следует. Лог первой адресной попытки — приватный work/s1-local/linux-startup-interpreter.log.

Следующий подход — Linux ARM64 IL2CPP: `prepare-image --architecture arm64`, затем `check --architecture arm64` / `run --architecture arm64 --startup-seconds 30` для сборки `Builds/S1/linux-arm64/DevGameS1Server`. Helper проверяет ELF machine183, использует native linux/arm64 и отдельный runtime-image.arm64.lock.json, не подменяет x64 image. В Unity6000.3 официально добавлена [сборка Linux Arm64 dedicated через IL2CPP](https://unity.com/releases/editor/whats-new/6000.3.0f1). Само наличие поддержки не доказывает успешный AOT/runtime проекта; сборку выполняет координатор.

## Полный явный маршрут для локального показа

После подготовки сборок/релиза запустить `tools/s1/run-local.sh` либо двойным щелчком `tools/s1/Запустить-S1.command`. Маршрут не устанавливает зависимости и не создаёт фоновые службы. Default release root — соседний с репозиторием `/Users/vokinsilok/DevGame-local-s1/releases`, trust — `dev-trust.json` внутри него. Настройка: `run-local.sh --release-root /absolute/releases --trust-public /absolute/public-trust.json`; можно указать другой `--launcher` entrypoint и timeout5–300. Signing key helper не читает.

Нужны native ARM64 bundle `Builds/S1/linux-arm64/DevGameS1Server`, подготовленный arm64 runtime image/lock, `apps/common-server/bin/Debug/net10.0/CommonServer.dll` и `apps/launcher/Builds/S1/DevGameLauncher.app/Contents/MacOS/DevGame.Launcher`. Отсутствующие сборки дают понятный отказ до запуска launcher. Профиль проверяется на s1.0.1-dev; release_id берётся из выбранного selected.json, поэтому следующий macOS r3 не требует hardcode в helper.

Маршрут поднимает/подхватывает только собственный изолированный PostgreSQL. Common получает приватное серверное окружение и DEVGAME_RELEASE_ROOT. Если5080 занят, reuse возможен только при точном совпадении публичного `/s1/v1/releases/current` с указанным selected.json; несовместимый/чужой процесс остаётся на месте. Существующий dedicated допускается только один, с нашим label, нужным image ID/server UUID/common URL, loopbackUDP mapping и ready marker; он не останавливается helper. Иначе запускается собственный tracked subprocess. До открытия launcher ожидается `S1_SERVER_READY s1.0.1-dev`; BOOT_FAILED/assertion/выход/timeout блокируют launcher. Занятый чужой UDP7777 не освобождается принудительно. Lock запрещает второй одновременно работающий run-local маршрут.

Launcher получает только whitelist обычного пользовательского окружения, DOTNET_ROOT и публичные common URL/trust path. DB connection/server secret/подписывающий ключ ему не передаются. Журналы каждого запуска — новый приватный `work/s1-local/routes/<timestamp>-<pid>/` (каталог0700, файлы0600); прежние логи не затираются. После закрытия launcher/Ctrl+C/закрытия Terminal свои child процессы штатно останавливаются; reused common/container не завершаются. PostgreSQL останавливается только если был запущен этим маршрутом, нет reused common и собственных незавершившихся child; saves/private config сохраняются. При зависшем child после30сек helper оставляет PID для диагностики, а не убивает чужие процессы.

На этапе подготовки route не запускался: проверены только `--help` и синтаксис. Реальный readiness/показ проверяется координатором после готовности ARM64 IL2CPP и нового macOS release.

Остановка нового dedicated runtime использует отдельный graceful протокол: helper проверяет точные name/immutable container ID/own label+nonce/image ID, затем создаёт `/tmp/devgame-s1.stop` через фиксированный docker exec. До15сек ожидается выход контейнера; затем fallback docker stop с10сек timeout. При невозможности подтвердить ownership произвольный контейнер не останавливается. Docker signal proxy выключен, owner route посылает SIGINT только helper PID, чтобы сигнал не попал в Unity раньше async save/revoke/stop ACK. Reused контейнеры route по-прежнему не завершает. Запись `S1_SERVER_STOPPED` проверяется в runtime log; сам выход Docker не доказывает завершение сохранений. Новый протокол требует пересобранного сервера; на старом runtime не объявлен проверенным.
