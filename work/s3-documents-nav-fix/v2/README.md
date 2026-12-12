# Documents/NAV v2 — узкое наблюдение WrongWorld

**Только STAGED, написано; C# не собрано и runtime не проверен.** Frozen v1 не менялся: manifest SHA `967a899d29d707195d2d5365ab078961170ce91cfbb5a617bb105d760dcd9abf`. В v2 delta изменены только `S3WorldServer.cs` и `S3Hud.cs`; остальные три after взяты из v1 побайтно. Biography/review finding здесь не исправляется и не объявляется закрытым.

`before/` — frozen v1 after; `original-before/` — исходный active preimage v1; `after/` — полная связная v2 из пяти файлов. `delta.patch` содержит только v1→v2, `combined.patch` — original→v2. `manifest.json` фиксирует все три SHA для всех пяти файлов. Active, v1, C#, сцены, процессы, Unity, приложения, сеть, БД, controller и QA sender/collector этим исполнителем не менялись/не запускались.

## Marker и фактическая ветка

Контракт согласован с `s3_comms_isolation`; машинная схема — `trace-contract.json`.

Уже authenticated peer отправляет raw request **в текущий server transport**, но поле `server` равно каноническому `foreign_server` собственного isolated config. Top-level ровно четыре поля:

```json
{
  "server": "<canonical config.foreign_server UUID D>",
  "operation": "<canonical nonzero lowercase UUID D>",
  "action": "view",
  "args": {
    "qaNamespaceProbe": "s3-wrong-world-view-v1",
    "qaRunId": "<config.run_id: 32 lowercase hex>"
  }
}
```

Trace вызывается **внутри прежней reject-ветки** `InstallS3Messages`, только если фактически `(string)request["server"] != serverId`. До неё сохранены readiness/session/authority/size/rate/JSON guards. После trace выполняется тот же silent return: нет `s3Queued`, `RunS3Request`, DB, игрового изменения или network ACK. Неподходящий marker/мир/окружение ничего не логирует; исключение диагностики тоже заканчивается прежним silent return. Малформатные запросы сохраняют прежнее поведение внешнего handler. Это наблюдение отказа, не новый ответ сервера.

## Opt-in и bounds

Весь observer и его вызов существуют только под `DEVELOPMENT_BUILD || UNITY_EDITOR`. Дополнительно требуются `Debug.isDebugBuild`, текущий admission, фактический NGO204, `--s1-server`, `DOTNET_ENVIRONMENT=Development` и **все** guard-значения:

- `DEVGAME_SYNTHETIC_TEST=1` и `DEVGAME_S3_QA_WRONG_WORLD_TRACE=1`;
- `DEVGAME_S3_QA_PURPOSE=devgame-s3-qa-v1`, `DEVGAME_S3_QA_RUN_NAME=t3-r1`, непустой ненулевой `DEVGAME_S3_QA_RUN_ID` в32 lowercase hex;
- `DEVGAME_S3_QA_SERVER_ID = DEVGAME_WORLD_ID = DEVGAME_SERVER_ID = actual worldId/serverId` в canonical UUID D, не Guid.Empty и не normal default `75e6925e-44e7-4786-9a25-6cb21ff6f904`;
- `DEVGAME_S3_QA_FOREIGN_SERVER_ID` — канонический ненулевой supplied foreign world, отличный от actual/default;
- `DEVGAME_COMMON_URL` — ровно `http://host.docker.internal:5280` либо `http://127.0.0.1:5280`;
- exact readonly view marker и shape выше.

Включение только локальным startup env. Remote marker самостоятельно ничего не включает. Максимум32 строки за процесс; один actor не чаще1с по monotonic server time. Dictionary throttle содержит максимум32 hash entries. Меняется только диагностическая память счётчиков, не gameplay state/store.

**Точная незавершённая startup dependency:** `run-isolated.py.start_world` создаёт собственный env dict из `isolated.environment`, затем пишет private env-file. Существующие purpose/run/name/server/foreign/common/Development/`--s1-server` уже передаются. `DEVGAME_SYNTHETIC_TEST` выставляется только для отдельного weapon-fault режима, а нового trace-флага нет. Одного host env недостаточно. Владелец controller должен добавить отдельный явный QA-only opt-in, который перед env-file делает только:

```python
env.update(DEVGAME_SYNTHETIC_TEST='1', DEVGAME_S3_QA_WRONG_WORLD_TRACE='1')
```

Normal default остаётся off. Этот пакет **не** правит controller и не активирует weapon fault. Будущие sender/collector — отдельная поставка COM QA writer.

## Event и приватность

Существующий private controller stdout/world.log получает строку с prefix **`S3_QA_NAMESPACE_TRACE `**, затем JSON ровно из11 полей:

`purpose, run_id, profile, protocol, sequence, unix_ms, operation, actor_hash, expected_world_hash, supplied_world_hash, code`.

`purpose=devgame-s3-qa-v1`, `profile=S1Game.Version`, `protocol=204`, `sequence=1..32`, `unix_ms` — UTC Unix milliseconds, `operation` — точный probe UUID D, `code=namespace_rejected`.

Хэши — SHA-256 UTF-8, lowercase hex:

- world: `s3-qa-world-v1:<canonicalUUID-D>`;
- actor: `s3-qa-wrong-world-actor-v1:<run32>:<expectedWorldUUID-D>:<session.CharacterUUID-D>`.

Никаких raw account/body/session IDs, request payload/args, ticket, credentials, admission token, connection string или server keys в строке нет. run/operation — только QA namespace/probe identifiers. Actor hash разделён по run/world. Сырые evidence остаются private0600/dir0700; collector должен читать только привязанный новый startup artifact и подтверждённый world.log, с EOF baseline и bounded append. Строка подтверждает сработавшую reject-ветку; она **не** network ACK и не доказывает отсутствие response без отдельного bounded наблюдения sender.

Прочитанный старый metadata artifact: `work/s3-t3-stand/stands/t3-r1/runtime-20261031-011533-d4f68e0c-2.json`, `world_log` указывал на `logs/20261031-011533-d4f68e0c-2-world.log`. Активность процесса не проверялась. Linux9 trace не содержит; authoritative evidence брать из **нового** explicit-opt-in startup/runtime artifact согласованного candidate, не из этого старого пути.

## Copy edit и сохранность durable replay

HUD показывает **«Документы переданы»** для server outcome `detail.documents.receivedByClient=true`, в том числе позднего повторного outcome без текущего pending. Технический transport/read смысл остаётся в документации v1/v2; серверный wire/receipt не меняется. Получение приложением по-прежнему не означает actual draw/read человека и не становится durable receipt. Неподтверждённые/ошибочные исходы этим текстом не заменяются.

`Pending.Make/Wire`, весь `RunS3Request` (включая durable fingerprint/replay) и `CommitS3Work` побайтно совпадают с frozen v1. ClientContext не добавляется к bank/auction/quest/storage args. Source-only проверка также удаляет две QA compile-ветки и нормализует только эквивалентные скобки прежнего silent return: остальной release `S3WorldServer` совпадает с v1 побайтно. Это source comparison, не компиляция/async proof.

## Передача и применение

В этой подготовке выполнены только source/SHA/diff/AST и dry all-preimage check:

```sh
python3 -B work/s3-documents-nav-fix/v2/freeze.py
python3 -B work/s3-documents-nav-fix/v2/apply-staged.py --baseline original
```

После адресного review и освобождения active окна root выбирает **один** baseline, сверяет все пять preimage и лишь затем добавляет `--apply`:

```sh
# Если v1 ещё не применён:
python3 -B work/s3-documents-nav-fix/v2/apply-staged.py --baseline original --apply
# Если exact frozen v1 уже применён:
python3 -B work/s3-documents-nav-fix/v2/apply-staged.py --baseline v1 --apply
```

При drift — остановиться и сделать явный merge/review; не перезаписывать последующие исправления v1/biography/другого writer. Нужны отдельные controller opt-in и QA sender/collector review, новый coherent build и реальный bounded native probe. Здесь **не выполнялись** C# build/tests/Unity/apps/network/БД/services/runtime, trace не наблюдался, T3 GO не заявлен. Процессов исполнителя не оставлено.
