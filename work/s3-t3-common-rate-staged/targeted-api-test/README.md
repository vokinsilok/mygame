# Адресный real API test common rate / stamina — SOURCE ONLY

Тест написан по HTTP-паттерну `tests/s1/run_api.py`, но старый тест/work не изменяет и tools/product modules не импортирует. **Здесь не было запуска, компиляции, SQL, создания DB или процесса.** Actual выполняет Root после review и сборки исправленного CommonServer. Проверяется реальный HTTP + новая PostgreSQL DB, без копии rate-алгоритма в тесте.

Root уже создал отдельный `t3-common-rate-r1`: тест должен получить его exact private config через SHA. Секреты из него остаются в памяти/env; результаты содержат только checks, HTTP status counts, времена и source/binary SHA. IDs, credentials, bearer/ticket/key, connection strings и rawlogs в `RESULTS.json` не попадают. Стандартные stdout/stderr CommonServer направлены в DEVNULL; отдельный private owned-process audit0600 хранит только PID/lstart/argv/DLL SHA.

## Нужные Root bindings

Root собирает CommonServer Release **после product review**, копирует полный небольшой runtime output в новый immutable bundle внутри `work/` и создаёт его manifest. Тест ничего не строит. Bundle manifest имеет ровно:

```text
purpose: ROOT_COMMON_API_TEST_BUNDLE_V1
root: ABSOLUTE_IMMUTABLE_BUNDLE_DIRECTORY
dll: CommonServer.dll
files: { relative_path: actual_sha256, ... }
```

В `files` нужны все файлы bundle, включая DLL, deps/runtimeconfig JSON, schema.sql и Npgsql/dependencies;4–64 файла, до256MiB суммарно, без symlink. Manifest/DLL/source inputs должны соответствовать Root afterfix build; тест сверяет exact file set и SHA до стадий и после завершения, без автоматического rebuild/restore.

В stand `.../t3-common-rate-r1/private/` Root создаёт новый test config0600. Ref — ровно `{"path": "ABSOLUTE_PATH", "sha256": "ACTUAL64LOWERHEX"}`. Поля:

```text
purpose: ROOT_TARGETED_COMMON_API_AFTERFIX_V1
source_review_accepted: true
test_source: ref текущего run_targeted_api.py
test_manifest: ref manifest.json этого пакета
namespace_config: ref Root-created private/config.json
bundle_manifest: ref actual CommonServer bundle manifest
dotnet: ref реального executable /Users/vokinsilok/.dotnet/dotnet
psql: ref реального PostgreSQL16 psql executable
listen_port: 5281
afterfix_sources: [ref actual Program.cs, ref actual CommonRequestRateLimits.cs]
expected_rate_contract: объект required_rate_contract из manifest.json этого пакета
```

Пути binaries нужно передавать в их реальном виде без symlink; SHA Root вычисляет по фактическим файлам. Test config и namespace config — собственные0600/nlink1; namespace/private —0700. Никаких actual bindings этот source пакет сам сейчас не создаёт. Placeholder вместо SHA не принимается. Для библиотеки/бинарных pins разрешены собственные или root-owned обычные файлы без group/world write.

Порт5281 поддержан явно; общие5080/5280, world7977 и PostgreSQL55432 запрещены. Перед каждым owned CommonServer bind проверяется свободный loopback port. Запускается только pinned `dotnet CommonServer.dll`, с новым common role/DB и новым world key/server UUID из Root namespace. World DB, Unity/native clients, existing50 namespaces, seed/saves/receipts не открываются и не создаются.

Маршрут Root после review:

```text
python3 /Users/vokinsilok/DevGame/work/s3-t3-common-rate-staged/targeted-api-test/run_targeted_api.py ABSOLUTE_ACTUAL_TEST_CONFIG_JSON ACTUAL_TEST_CONFIG_SHA256
```

## Проверки

Используется тот же фактический127.0.0.1 для всех запросов, ProxyHandler без proxy; redirects запрещены, чтобы считать реальные запросы. X-Forwarded-For/fakeIP, retry429, изменение product rate settings и profile deadlines отсутствуют.

1. Перед HTTP — bounded RO/RR-style guard только нового common DB своим role: current DB/user, NOSUPERUSER/NOCREATEDB/NOCREATEROLE/NOREPLICATION, exact isolation marker и пустые accounts/access/leases/snapshots/heartbeats. SQL — только BEGIN READ ONLY/SELECT/ROLLBACK; CREATE/DROP/TRUNCATE/reset в тесте нет. Затем50 настоящих POST accounts с новыми UUID credentials.
2. Новый собственный common process, та же новая DB:50×(login +3catalog +issue)=250 успешных public HTTP. Для валидного catalog synthetic configured world получает trusted heartbeat перед каждым batch≤8; online0, capacity50. Snapshot110/125 принимаются;125.001/negative/Hunger101/Thirst101/Health101/Blood5000.001 и NaN/±Infinity JSON дают400. Проверяются точный own readback после отказов, пустой view другого аккаунта и anonymous401. Cleanup50×(current+revoke+logout)=150public HTTP плюс50trusted stopped; все без429. Весь boot+cleanup должен уложиться<55s.
3. Новый собственный common: два разных реальных access tokens одного DB accountGuid делят120/min.60catalog первым +60вторым через смешанные `catalog`/`catalog/` и поддержанный framework `CATALOG/` дают200; следующие aliases дают429. Другой реальный accountGuid с того же IP продолжает получать200 через `catalog/`. Это отличает validated-account partition от raw-bearer/path partition.
4. Новый собственный common:1valid login200 +119negative login401/invalid accounts400 через смешанные canonical/trailing aliases исчерпывают **общий** credential-IP120. В pool включены `login`, `login/`, `accounts`, `accounts/` и, при фактической поддержке router, `LOGIN/`, `ACCOUNTS/`. После120 каждый поддержанный alias отдельно должен дать429 с `{"error":"RATE_LIMITED"}`; protected catalog с валидным token остаётся200. Case alias определяется настоящим HTTP401/400 либо404; он входит в те же120, без дополнительных password guesses. Unsupported case отмечается coverage-флагом, trailing slash обязателен. Negative requests обходят дорогой password hash только штатной валидацией endpoint, не обходят rate limiter.
5. Новый собственный common:2200 настоящих valid trusted heartbeat POST200 за<55s, wrong key до/после сохраняет401. Это дешёвая проверка HTTP budget примерно2100/min, а не benchmark renew/publish persistence и не подтверждение50game online.
6. Новый собственный common:1024anonymous catalog через те же поддержанные aliases без bearer дают401; следующие aliases дают429, проверяя общий coarse IP budget до DB. В конце — RO guard50test accounts/50stopped leases/один snapshot125 revision2.

Переходы стадий останавливают **только собственный** common process и стартуют новый экземпляр того же pinned DLL на той же тестовой DB. Это очищает только in-memory bucket state. DB не сбрасывается, API counters не обходятся внутри стадии, запрос с429 не повторяется ради PASS. Такой restart позволяет проверить exact minute quotas без минутных sleeps. Утверждённое окно —60s от первого monotonic acquisition каждого bucket, не UTC minute; каждая quota-проба должна завершиться<55s, иначе результат FAIL/unverified.

## Завершение и границы

Execution cap165s, общий ориентир180s с cleanup; HTTP timeout≤3s, startup≤12s, psql read≤5s, максимум8finite HTTP workers. На остановку собственного common отводится до8s, затем допускается kill только после повторного exact PID/lstart/argv check; forced kill делает итог FAIL. Чужие процессы/группы/службы не сигналятся. Неподтверждённая identity оставляет explicit manual Root cleanup flag. Обработка ps identity/будущего bundle пока не проверена actual запуском; служебные системные вызовы могут дать небольшой overhead.

Новый private output `targeted-common-api-<uuid>/`0700 содержит `RESULTS.json` и private owned audits. Fixed once marker сохраняется при FAIL; повторный запуск не стирает результаты и не reseed DB. Новый namespace/данные и failure сохраняются: DROP отсутствует. Access rows, созданные quota-пробами, могут остаться в новой тестовой DB; все50boot leases должны быть штатно stopped. Общий процесс останавливается в finally.

Этот тест не доказывает Unity50capacity/8h/T3, не измеряет реальную стоимость50renew+publish, не проверяет GPU и не исчерпывает map4096/trusted4096. Их численные bounds остаются предметом product source review. Release/current/download не вызываются и не меняются. Результат сейчас — только **SOURCE_READY_UNTESTED**; actual PASS возможен только после Root запуска и независимого review artifacts.
