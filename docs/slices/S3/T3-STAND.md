# T3 — изолированный стенд S3

30.10.2026. Подготовлены helpers и собран fixture; runtime, DB-сценарии и T3 этим документом не подтверждаются. Обычный мир, сохранения и предсуществующий PostgreSQL55432 не менялись при подготовке. Запуск выполняет координатор.

## Пространство и владение

`tools/s3/isolated-world.py create --run <имя>` создаёт только две новые БД/роли `s3qa_<32hex run_id>_common` и `_world`. Обе получают `devgame_s3_qa.isolation`: purpose `devgame-s3-qa-v1`, run_id, новый server_id и вид БД. Все SQL migrations берутся из текущих исходников common/world. Повторный create, использованный персонаж, существующий S3-документ или незавершённая population приводят к отказу без удаления данных.

Каталог прогона — `work/s3-t3-stand/stands/<имя>/`0700. `private/`0700 хранит config/пароли/ключ/credentials и временный Docker env0600; секреты не входят в `manifest.json` и evidence. `logs/` и `evidence/` отделены от `private/`; исходный evidence не перезаписывается. `profile` выводит только безопасный manifest. Он отмечает целевой S3 профиль и `runtime_verified=false`; фактическую готовность подтверждают только runtime logs/evidence.

`run-isolated.py` использует 5280/TCP и host7977/UDP→container7777, только loopback. Dedicated — `apps/unity/DevGame/Builds/S1/linux-arm64/DevGameS1Server`; имя старого пути не меняет фактическую версию. Требуются настоящий S3 common release в `/Users/vokinsilok/DevGame-local-s3-qa/releases` и строка runtime `S1_SERVER_READY s3.0.0-dev`. Ожидаются NGO203/Format5. S2 release не переименовывается.

Docker image берётся по точному image_id из `tools/s1/runtime-image.arm64.lock.json`. Container получает уникальные имя, owner nonce и метки purpose/run_id/owner. Остановка проверяет все метки, имя и image, затем создаёт runtime stopfile; fallback `docker stop` разрешён только для того же собственного container ID. Common останавливается только через созданный этим controller объект процесса. Широкие kill/stop, shutdown PG и drop cleanup отсутствуют. После `quit` БД и evidence сохраняются.

DTLS leaf certificate/key читаются только из `/Users/vokinsilok/DevGame-local-s2/transport`, каталог0700, файлы0600. В public reports ключи/сертификаты/base64 и connection strings не печатаются. Нет нового захвата микрофона.

## Сборка и запуск

Из корня проекта:

```sh
dotnet restore tests/s3/ScenarioFixture/ScenarioFixture.csproj --ignore-failed-sources --source /Users/vokinsilok/.nuget/packages
dotnet build tests/s3/ScenarioFixture/ScenarioFixture.csproj -c Release --no-restore
dotnet tests/s3/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll self-check
python3 tools/s3/isolated-world.py create --run t3-r1
python3 tools/s3/run-isolated.py up --run t3-r1 --prepare-population
```

Последняя команда держит controller в foreground. Штатные stdin-команды: `world-restart`, `world-stop`, `world-start`, `common-stop`, `common-start`, `status`, `up`, `quit`. EOF/SIGTERM/SIGHUP также завершают только собственные world/common. Для уже созданного и seeded стенда повторный запуск — `up --run t3-r1` без повторной population. Для первоначального common-only режима есть `--common-only`; затем отдельная команда `isolated-world.py population --run t3-r1`, после её успеха stdin `world-start`.

50 аккаунтов создаются штатным `/accounts`, без LOGIN/issue до seed. Перед CREATE отрицательный heartbeat с capacity0 и секретным новым QA key должен вернуть ровно400/HEARTBEAT_INVALID; это проверяет принадлежность common без записи heartbeat. Частичный неуспех population сохраняет файлы и созданные данные, автоматического retry/reset нет.

Mac game: `apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3`. Launcher: `apps/launcher/Builds/S3/DevGameLauncher.app`. Native driver готовит отдельный writer; этот стенд не выдаёт подготовленные аккаунты за активные окна/нагрузку.

## Синтетическая population и readback

`private/population.json` содержит50 ordinal/account_id/position/kind, отметки synthetic и `seeded`. `private/client-00.json`…`client-49.json` содержат ровно login/email/password; login `s3_<20hex>`, email `@invalid`, пароль43 base64url символа. Owner — ordinal0; остальные49 не получают локальных административных прав. `DEVGAME_WORLD_OWNER_CHARACTER_ID` передаётся явно и совпадает с owner в новом administration document. Новый независимый `foreign_server` в manifest предназначен для отрицательных проверок namespace; он не равен обычному миру и не получает отдельный runtime.

30 персонажей ordinal0…29 стоят сеткой6×5 с шагом1,25м около заставы. Остальные20 — около хранилища/проводника/входов; точные координаты сохраняются в population/seed evidence. Это лишь первоначальная расстановка; активность/фактическое скопление надо измерить в runtime.

Все получают обычный стартовый инвентарь плюс явно синтетические Cloth6/Metal6, с origin `qa-synthetic`. `economy-basic` ordinal8…49: Money10000, исходные XP/quest progress. `society-ready` ordinal0…7: Money100000, GeneralXp100000, девять навыков по80000, synthetic PlayedSeconds86400, две завершённые intro quest ID, reputation registrar200/trader100. Они нужны для проверки прав и хозяйственного пути; это не заработанные деньги/XP/прохождение заданий. Для реального квестового пути выбирать basic персонажа.

Fixture связывает все production world-provider sources и нужные S1/S2/S3 runtime sources; Npgsql10.0.3 из локального cache, Newtonsoft из установленного Unity package. Seed блокирует новые common account rows, требует generation0/нет leases/snapshots/персонажа, затем одним `CommitWorldAsync` записывает50 Format5 персонажей и семь named Format1 документов: economy/auction/society/storage/progress/administration/spawn. Ожидаемые версии0→1; receipt явно synthetic; typed readback проверяет запись. Нет произвольного payload SQL и обхода загруженного персонажа.

```sh
python3 tools/s3/isolated-world.py profile --run t3-r1
python3 tools/s3/isolated-world.py inspect --run t3-r1 --account-id <UUID> --label before-route
python3 tools/s3/isolated-world.py inspect-world --run t3-r1 --label before-route
```

Readback декодирует персонажа через `ExpeditionState.Decode` (Format1–5 в production decoder) и каждый из семи документов в точный production тип с проверкой namespace/формата/валидации. Сохраняются версии, SHA256, деньги/UID/XP/позиция и typed documents. Отдельно читается чужой namespace на `foreign_server`; отсутствие не заменяет отрицательную runtime-команду. Нет угадывания «blob scans». Inspect выполняет только чтение.

Для программной lifecycle-фазы `--phases <каталог0700>` принимает request.json0600: `{purpose:"devgame-s3-qa-v1",run_id:"<32hex>",nonce:"<32..128hex>",number:1,phase:"world-restart"}`. Допустимы world-restart/stop/start и common-stop/start. response.json повторяет phase/purpose/run_id/nonce/number и `completed:true`. Один nonce/number не применяется повторно внутри controller session.

## Подтверждено и остаётся

Подготовка: Python syntax/CLI — OK; fixture Release build — exit0, warnings0; local self-check Format5 и семи typed default документов — passed, `runtime_or_database_checked=false`. Свидетельства — `work/s3-t3-stand/fixture-build.log`, `fixture-self-check.json`.

Не выполнялись: CREATE DB/аккаунтов, seed на PostgreSQL, Docker/runtime, native route, конкуренция/replay/restart, отрицательные права/foreign world, 50 active/30 cluster, backup restore, 4ч QA/8ч soak, Windows/Mac key path и игровой показ. Для restore нужен отдельный новый QA target с явным mapping isolation marker/roles/server_id; этот helper не выполняет автоматическое восстановление и не стирает источник. T3 не пройден.
