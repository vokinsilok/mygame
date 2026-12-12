# Передача: T3 backup/restore

30.10.2026. Подготовлен только новый `tools/s3/backup-restore.py`. Исходные helpers/fixture/native probe не менялись. DB/Docker не вызывались; изучены лишь локальные CLI `pg_dump/pg_restore --help`. Проверены Python AST, память конфигурации окружения и --help. Фактический dump/restore/runtime/login/route ещё не выполнены, T3 не засчитан.

## Окно исходного снимка

Root должен явно подтвердить freeze. Закрыть native clients, затем текущему source controller `t3-r1` дать stdin `quit`: world получает graceful stopfile, сохраняется, затем останавливается common. Это освобождает source `.route.lock`. Нельзя оставлять controller в состоянии только `world-stop`: его common и lock ещё активны.

```sh
python3 tools/s3/backup-restore.py backup --source-run t3-r1 --backup frozen-r1 --confirm-source-stopped
```

Helper захватывает source `.route.lock` и `.fixture.lock`, проверяет свободные5280/7977, runtime record того же run/server/profile, точные имя/image/owner labels контейнера и его остановку. Последний world log должен иметь `S1_SERVER_STOPPED` без unsaved/save/lease-ACK ошибок. Ничего не останавливает сам и не принимает произвольный container. Затем проверяет markers обеих QA БД, существующий собственный PG55432 и отсутствие подключений к source DB. Снимок запрещён при работающем контроллере/сервере или внешних соединениях.

Полные raw custom dumps — `work/s3-t3-stand/stands/t3-r1/private/recovery/frozen-r1/{common,world}.dump`, каталог0700, файлы0600. Там же `backup.json` и `typed-source.json`0600. `pg_dump` ограничен60с на БД, без ACL; ошибки наружу выходят безопасным кодом, без SQL/payload/connection string. Точный SHA256 и размер каждого archive записываются в приватный manifest. Частичный backup сохраняется с `complete=false`; повтор того же label не перезаписывается. Нет drop/wipe/cleanup данных.

Typed capture до и после dump должен совпасть целиком. Оба source writer заблокированы, обе базы без подключений до dump. После завершения locks освобождаются; source сохранён и при default recovery ports может быть снова запущен обычным `run-isolated.py up --run t3-r1`.

## Новая восстановленная копия

Default — отдельные common5380/world8077→container7777:

```sh
python3 tools/s3/backup-restore.py restore --source-run t3-r1 --backup frozen-r1 --recovery-run t3-recovery-r1
python3 tools/s3/backup-restore.py compare --recovery-run t3-recovery-r1
python3 tools/s3/backup-restore.py up --recovery-run t3-recovery-r1
```

Новый stand расположен в canonical `work/s3-t3-stand/stands/t3-recovery-r1/`0700 с private/0700. Новый run_id, две новые `s3qa_<run_id>_{common,world}` DB/роли и новые DB passwords/server key. Logical server_id, account_id, UID/identity, версия персонажей, деньги/XP/quests, сохранённые операции и receipts остаются исходными. Конфигурация добавляет `recovery_purpose=devgame-s3-recovery-v1`, source run/backup и режим портов. Только этот новый helper разрешает строгую пару5380/8077; обычные guards не расширялись.

`pg_restore` выполняется только в новую БД, `--no-owner --no-privileges --exit-on-error --single-transaction`, без `--clean/--create`. Source roles не восстанавливаются, production не затрагивается. Старый QA schema marker исключён при restore; helper создаёт новый marker с новым run_id/DB kind/current user, сохраняя logical server_id. Source и backup не удаляются. Частичный target остаётся `ready=false`, автоматического wipe/retry нет.

private/population.json копирует50 фактических account_id с новым QA run_id и `recovered_from_run_id`; seeded остаётся true, seed заново не выполняется. private/client-00…49.json0600 копируют прежние credentials. Пароли/ключи/raw payload не выводятся в public evidence. Новый target `ready=true` только после полного typed и metadata equality.

## Native probe без обхода guard

Существующий Python/Unity native probe намеренно разрешает только5280/7977 и canonical stand path. Для реального автоматического route в восстановленной копии есть отдельный явный режим; выбрать новый label:

```sh
python3 tools/s3/backup-restore.py restore --source-run t3-r1 --backup frozen-r1 --recovery-run t3-recovery-native-r1 --reuse-source-ports
python3 tools/s3/backup-restore.py compare --recovery-run t3-recovery-native-r1
python3 tools/s3/backup-restore.py up --recovery-run t3-recovery-native-r1
```

Restore в этом режиме и весь recovery runtime удерживают source `.route.lock`, подтверждают source graceful stop и свободные5280/7977 перед запуском. Восстановленный target имеет собственный `.route.lock`; source нельзя запустить одновременно обычным helper. Никакие чужие процессы не убиваются. Тогда неизменённый native probe принимает новый canonical run по тем же строгим guards, с фактическим новым run_id и восстановленным server_id:

```sh
python3 tools/s3/gameplay-probe.py --run t3-recovery-native-r1 --ordinal 0 --client apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3 --route <private-recovery-route.json> --seconds 120 --expected-owner <public-id-из-source-evidence>
```

Recovery route сначала должен подтвердить прежние public ID/UID/баланс и доступные read models, затем воспроизводимое разрешённое игровое действие. Для проверки устойчивого replay задать прежний operation_id явно; автоматический route operation UUID использует новый QA run_id и поэтому по умолчанию создаёт новое действие. Это не лицензия повторять старые мутации ради equality. Разработка route остаётся root/native writer; этот helper не меняет сцену/клиента/данные.

## Проверка равенства и runtime

Для каждого из50 accounts вызывается существующий production-linked fixture `inspect`: `ExpeditionState.Decode`, поддерживаемые сохранённые Format1–6, версия/state SHA256, typed snapshot денег/UID/inventory/XP/position и foreign namespace read. Fixture сверяет сохранённую версию с `SourceFormat`; backup не переписывает старые записи в текущий Format6. Семь документов читаются именованно через production типы: economy/auction/society/storage/progress/administration/spawn. Требуются все7 persisted Format1. Исходные snapshot/body/UID сохраняются; повторной генерации персонажей нет.

Дополнительно каждая app table в public/devgame_world сравнивается по count и SHA256 отсортированных SHA256 canonical JSONB строк. Hash вычисляет PostgreSQL; raw row, credential hash, item payload и receipt не передаются в stdout инструмента. QA marker schema исключён из equality, поскольку marker обязан измениться. Все actual operation rows, fingerprint/result/world_receipt и committed_at участвуют в digest; отдельно сохраняется count world_receipts. Это прямое сравнение persisted records, без поиска значений внутри произвольных blobs. Полный typed capture хранится только приватно; public `evidence/restore-equality.json` содержит counts/aggregate hashes/общую сумму денег/число UID и `runtime_checked=false`.

`compare` допустим до runtime: после heartbeat/login/новых игровых операций common/world закономерно расходятся с frozen backup. Не стирать эти изменения ради passed.

`up` требует проверенные QA release/locked ARM64 image, читает DTLS leaf600 из существующего transport без изменения, подтверждает настоящий S3 common и `S1_SERVER_READY s3.0.0-dev`. Public runtime evidence различает boot и native route. В controller доступны stdin up/world-restart/world-stop/world-start/common-stop/common-start/status/quit; EOF/SIGTERM/SIGHUP закрывают только созданные процессы. Остановка проверяет purpose/run_id/owner/image/name, stopfile, затем bounded fallback только своего container ID; PG и БД не останавливаются/не удаляются. Временный secret env600 удаляется после старта/ошибки. Обычные private config/credentials/dumps сохраняются.

После READY можно проверить настоящий восстановленный login и catalog, без выдачи игровой сессии:

```sh
python3 tools/s3/backup-restore.py login-check --recovery-run t3-recovery-native-r1 --ordinal 0
python3 tools/s3/backup-restore.py profile --recovery-run t3-recovery-native-r1
```

login-check сверяет account_id, единственный server/порт/profile/available и всегда logout; token не пишется в evidence. Это API login, не native admission/игровой route. Стандартный default5380/8077 native probe не запускается; обычный клиент/launcher может быть направлен на5380 отдельно в разрешённой конфигурации. Для стандартного автоматического probe пользоваться явным reuse-source-ports.

Не проверено: фактический dump/restore equality, server boot, native identity/route/replay после восстановления, долгие таймеры/аукцион/аренда, 50 active/30 cluster и8ч soak. Успешный archive и успешная DB equality по отдельности не означают runtime/T3 passed.
