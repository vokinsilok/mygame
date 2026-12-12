# S3 native helper — передача T3

30.10.2026. Режим QA, только новые helper/runner. Unity, native, сервисы, БД и тесты этим исполнителем не запускались. Написание не означает native passed, Windows passed, 50/30 passed или soak8h passed. Координатор сообщил об успешной Mac2-компиляции промежуточной версии; добавленные позднее load-параметры и item-action требуют следующей компиляции.

## Состав и подключение

- `apps/unity/DevGame/Assets/DevGame/S3/Verification/DevGame.S3.Verification.asmdef` — client-only `!UNITY_SERVER`, Newtonsoft, S1/Prototype/NGO/Collections.
- `S3GameplayProbe.cs` — `[RuntimeInitializeOnLoadMethod]`, код только `(DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER`.
- `S3PrivateFiles.cs` — POSIX owner/perms/link checks и атомарная запись. Метаданные обоих C# и asmdef созданы с уникальными GUID. Родительский `Verification.meta` вне назначенного scope; его добавляет интегратор/Unity.
- `tools/s3/gameplay-probe.py` — один реальный actor, scripted route и launcher IPC. Не создаёт/не изменяет fixture, аккаунты, БД, сохранения или релизы.

Уже согласованный root hook: добавить `--s3-gameplay-probe` в `S1Game.TrySelectSyntheticWorld`. `S1Game.IsSyntheticTestSession` в текущем источнике отсутствует. Дополнительные продуктовые hooks не нужны. Для обычного запуска helper не создаётся и ввод не меняется.

## Изоляция и запуск

Канонический stand берётся из `tools/s3/isolated-world.py.load(run)`: `work/s3-t3-stand/stands/<run>/private/config.json`0600, purpose `devgame-s3-qa-v1`, профиль `s3.0.0-dev`, NGO203, common `http://127.0.0.1:5280`, world `127.0.0.1:7977`. `run_id` — UUID32hex, server — UUID D. Runner принимает только seeded private population и credential `private/client-NN.json`, ordinal0..49. Запуск производится из уже поднятого root стенда, не поднимает сервисы сам.

```sh
python3 tools/s3/gameplay-probe.py --run <run> --ordinal 0 \
  --client <absolute-path>/DevGameS3.app/Contents/MacOS/DevGameS3 \
  --route <absolute-private-route.json> --seconds 180
```

Route — собственный regular файл0600 без ссылок, максимум600KiB. `--headless` добавляет `-batchmode -nographics`; кадры в таком запуске запрещены. `--expected-owner <PublicId>` связывает повторный запуск после root restart с прежним персонажем. `--seconds`30..1800 — бюджет маршрута; cleanup имеет отдельный предел28с.

Runner создаёт ровно `stand/private/native-<UUID32>`0700 с `control.json`, `status.json`, `step-NNNN.json/png`, `summary.json`0600. Ключ/DB переменные удаляются из окружения native; login/password/access/session/ticket не выводятся и не пишутся в отчёт. stdout Unity только потребляется для nonce IPC и отбрасывается. Перед login недопустимый heartbeat capacity51 проверяет secret+server на common; ветка завершается400 до записи heartbeat.

Native получает `--s1-client --s3-gameplay-probe --s3-probe-control <exact-control>` и env:

```text
DEVGAME_SYNTHETIC_TEST=1
DEVGAME_S3_QA_PURPOSE=devgame-s3-qa-v1
DEVGAME_S3_QA_SERVER_ID=<D UUID>
DEVGAME_S3_QA_RUN_ID=<32hex>
DEVGAME_S3_QA_ACCOUNT_ID=<D UUID, только private env>
DEVGAME_S3_QA_PROJECT_ROOT=<repo absolute root>
DEVGAME_S3_QA_STAND=<canonical stand absolute root>
DEVGAME_COMMON_URL=http://127.0.0.1:5280
```

Helper проверяет canonical subtree/config, права0700/0600, owner uid, отсутствие symlink/hardlink, purpose/run/server, затем реальный admission `NetworkConfig.ConnectionData` account/server/profile и protocol203. Произвольный control/output path не принимается. Реализованы Darwin stat64 и Linux glibc x64/arm64 ABI. На Windows helper fail-closed: private ACL путь пока не реализован, runtime там не проверен.

## Scripted route

```json
{"purpose":"devgame-s3-qa-v1","route_id":"t3-owner-show-v1","steps":[
  {"id":"arrive","kind":"arrival","choice":0,"timeout":20},
  {"id":"world","kind":"request","action":"view","args":{},"timeout":20},
  {"id":"inventory","kind":"menu","menu":"inventory"},
  {"id":"paint","kind":"wait","seconds":0.5},
  {"id":"frame","kind":"capture","timeout":10}
]}
```

Список `steps`1..255, уникальные `id` (initial зарезервирован), одна команда0.2..30с; JSON max600KiB, command max24000B. Опциональный route.run_id должен совпасть со stand. ID операции для request/item-action задан явно через `operation` либо устойчиво вычисляется UUIDv5(run_id, ordinal/route_id/step id). Повтор после restart с теми же route_id/step id сохранит operation; для нового намерения нужен новый step/route ID. Автоподтверждения quote нет.

Подстановка `{"$ref":"quote.response.detail.transfer.Token"}` берёт точное значение из ранее наблюдённого шага; также поддержаны индексы массива (`initial.inventory.0.id`). Для банка отдельный `bank-quote` возвращает `detail.transfer`, затем отдельный `bank-transfer` передаёт `recipient=RecipientPublicId`, `amount=Amount`, `token=Token`. Для магазина — `detail.trade.Token`; для платной услуги — `detail.service.Args/Action/Token` и отдельное подтверждение. Эти quote tokens остаются только в private evidence; launcher credentials отфильтрованы.

Шаги:

| kind | Данные | Успех |
|---|---|---|
| request | action, args{}, operation | response_received, только server+operation match события S3Hud.ResponseReceived |
| snapshot | — | snapshot_ready |
| move | x, z, tolerance0.15..2 (default0.4), sprint | movement_arrived; Avatar.SetDiagnosticInput, реальная серверная физика, без teleport/state writes |
| wait | seconds0..29 | wait_complete |
| arrival | choice0..2 | arrival_complete после NV ArrivalSelectionAllowed=false; это обычный S2 ChooseArrival intent |
| menu | menu=inventory/trade/f8/close | presentation_hook_invoked |
| capture | — | capture_written, actual_screen_readback=true |
| item-action | action=Hands/Equip/Use/Wake, item UID, operation | item_action_confirmed только owner NV receipt1; rejected2 — item_action_rejected |

Inventory/Trade вызывают `game.Presentation.ShowInventory()/ShowTradeCatalog()`, F8 — `S2Hud.OpenTab(7)`, Close — оба настоящих Close hooks. Key/mic capture и блокировка arrival/control уважаются. Показ hook ещё не доказывает видимый корректный UI — нужен сохранённый и просмотренный кадр.

`item-action` повторяет то же intent/op через5с, не засчитывает начало Use. Wake не имеет серверного ACK в текущем продукте: helper наблюдает `Sleeping true→false`, возвращает `wake_observed` + `response.ack_observed=false`; если уже бодрствует — `wake_already_awake`. Это явно не receipt.

`expect` — map dotted path→точное JSON значение, либо `{"$gte":N}`, `{"$lte":N}`, `{"$exists":true/false}`. По умолчанию все шаги требуют успешного статуса; `allow_error:true` разрешает только response_error/item_action_rejected для явного negative scenario. Ошибки сценария не повторяют намерение с новым operation и не чинят состояние.

Снимок: после `WaitForEndOfFrame` проверяется активная camera собственного avatar, ненулевой graphics device и реальный RGBA32 `ReadPixels`. PNG создаётся только из этого буфера, содержит SHA256/размер/кадр. Никакого substitute render. Нет камеры/graphics/readback — capture_failed/timeout.

## Прямой API для aggregate controller

Импорт `tools/s3/gameplay-probe.py` не создаёт файлов/процессов (bytecode cache отключён). Доступны `isolated`, `read_private`, `write_private`, `redact`, `NativeClient(args, values, directory, credential, account)`, `await start()/tick()/stop()`, поля `proc/error/metrics`.

`args`: run, client(Path), headless(bool). Дополнительные необязательные атрибуты передаются как native flags: `probe_command_limit`1..4096 (default256), `probe_status_interval`0.2..10 (default0.2), `probe_metrics_only`bool (defaultfalse). Полная сессия helper ограничена8ч10мин; boot до ready30с. NativeClient.tick нужен раз в≤10с; он пингует максимум1Гц, native IPC также отвечает pong.

До start создать private native-UUID32/control.json. Команда неизменна в рамках sequence:

```json
{"purpose":"devgame-s3-qa-v1","run_id":"<32hex>","server_id":"<D UUID>","sequence":0,"expected_owner":"","expires_unix_seconds":0,"kind":"snapshot"}
```

`expires_unix_seconds` заменить на now+≤30. Первая read-only snapshot допускает пустой expected_owner; после ready связать каждый следующий command с реальным owner_public_id. Новую sequence принимать только после complete предыдущей; нельзя продлевать expiry/менять payload старой sequence. Максимальный snapshot packet600KiB; данные не обрезаются молча. Inventory ограничен512 и содержит inventory_count/inventory_has_more.

`status.json`: ready=реальный connected owner/AvatarReady/admission match; sequence/status/failure/complete, owner_public_id, version/protocol/run_id/server_id, unix_seconds/frame; life/arrival_selection_allowed/s3_control_blocked, money/level/skills, hunger/thirst/sleeping/stamina/blood, last_action_operation/result/action_ends, current_position{x,y,z}, network_input{source,sent,accepted,rejected,server_time}, client_metrics{frame_delta_seconds,managed_bytes,transport_rtt_ms}. С metrics-only periodic status не содержит packet/response/items/owner_view; полный `step-NNNN.json` создаётся при завершении каждой команды, explicit snapshot/reply полны там. Текущие server tick/authoritative online/network bytes в helper отсутствуют — брать world evidence, не выдумывать.

## Остаток координатору

Новая development client сборка с последними параметрами/item-action, затем bounded реальный route и просмотр PNG. Для recovery: маршрут до restart → root world restart → новый запуск с тем же ordinal и expected-owner, отдельный route с readback/повтором прежней operation при необходимости. Состояние/сохранения не стирать. Долгий aggregate controller — отдельный назначенный writer. Здесь нет результатов выполнения T3 и нет утверждений об earned progress synthetic fixture.
