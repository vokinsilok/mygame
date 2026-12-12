# Ограниченный observer CPU потоков Unity server — source-only v1, revision2

Подготовлен для фактического V9 fresh50 на том же build39. **Здесь нет запуска, измерений, тестов, CPU cap, утверждения об улучшении или T3 PASS.** Root отдельно проверяет pins и запускает observer. Исходные observers и route не менялись.

## Что будет измеряться

Route `run-isolated-workers2.py` использует Docker `--init`: PID1 принадлежит init, поэтому его CPU не заменяет CPU Unity. По уточнённому scope Root observer читает `/proc/1/task/1/children` и принимает ровно одного direct child. Его `/proc/PID/exe` должен дважды точно совпасть с `/game/DevGameS1Server`. Несколько children, замена PID/start ticks, restart/container mismatch или ошибка чтения завершают сбор с `FAILED`, сохраняя уже полученное.

Один sample выполняет один конечный `/bin/sh`/`awk` проход: children init, readlink выбранного exe, `getconf CLK_TCK`, init/server stat до и после, `/proc/PID/task/*/stat` выбранного server. В контейнере нет polling-циклов, записи файлов, сигналов, общего обхода процессов, чтения argv/env/log. `comm` ограничен64 символами и очищен до печатного ASCII; сырые stat/CLI responses не сохраняются.

В metrics сохраняются численные utime/stime/start ticks, tid, `comm`, CPU delta, UTC и host monotonic timestamps до/после чтения. Формула:

`CPU% = 100 × (Δutime + Δstime) / CLK_TCK / Δhost_monotonic_midpoint`.

100% означает одно занятое ядро; значение не нормируется по числу ядер. Первый sample, новый/reused tid дают `delta_available=false`. Исчезнувшие между samples потоки не получают выдуманной CPU delta; сохраняется список tid, которые больше не наблюдаются. Process total и сумма доступных thread deltas могут различаться из-за завершившихся потоков и последовательного, не атомарного чтения. `sample_read_span_seconds` показывает длительность прохода. Это профиль потоков, без stacks/call sites; горячая функция из него не выводится.

## Обязательная привязка Root

Нет выбора latest, `docker ps` или поиска произвольного процесса. Root создаёт новый binding JSON0600 в `work/s3-t3-stand/stands/t3-load-meshy-r1/private/` и передаёт его точный SHA256. Поля binding:

```json
{
  "purpose": "devgame-s3-thread-cpu-observer-binding-v1",
  "run": "t3-load-meshy-r1",
  "runtime": {"path": "ABSOLUTE_EXACT_RUNTIME_JSON", "sha256": "ACTUAL_SHA256"},
  "root_preflight": {"path": "ABSOLUTE_EXACT_ROOT_PREFLIGHT_JSON", "sha256": "ACTUAL_SHA256"},
  "root_preflight_reader": {"path": "ABSOLUTE_EXACT_READER_SOURCE", "sha256": "ACTUAL_SHA256"},
  "container_id": "ACTUAL_FULL_64_HEX_CONTAINER_ID",
  "container_started_at": "ACTUAL_DOCKER_STARTED_AT",
  "expected_executable": "/game/DevGameS1Server",
  "seconds": 1320
}
```

Все пути абсолютные, без symlink, в локальном `work/`. Runtime должен быть0600 непосредственно в указанном stand; preflight/reader — собственные обычные файлы с точным SHA. Проверяются совпадения runtime/run/server, containerID/StartedAt, reader SHA, strong preflight flags и canonical source39/build39/GA/LinuxARM64r24/online0 перед нагрузкой. До каждого sample и в конце pins проверяются снова. Narrow Docker inspect читает только id/name/image/три QA labels/running/StartedAt/restart count; argv/env не запрашиваются. Full container ID передаётся напрямую в `docker exec` с context `desktop-linux` и uid10001:10001.

**Существующий `Root-preflight-current39-live-pid.py` служит источником формата доказательства, но проверяет прежний exact argv без worker arguments.** Revision2 принимает только worker2 reader `Root-preflight-current39-workers2-live-pid.py` SHA256 `df496503e7f8169f81eaa8816ef0d62db99defdca259c7f40901700a3e80d839`. Proof должен содержать integer `server_job_worker_count=2`, точный `actual_server_argv=['-batchmode','-nographics','-logFile','-','--s1-server','-job-worker-count','2']` и уже предусмотренный схемой `actual_binary_arguments_verified=true`. Старый default proof отклоняется до создания output; новый выдуманный flag не требуется.

Исходный v1 сохранён без изменения байтов в `observe-thread-cpu.v1-historical.py`, SHA256 `7f854b95da7461f76b1697bb145968cd9bd5456221eee514efcd075171f3a9cd`. Единственное изменение рабочего Python в revision2 — явная проверка worker2 argv/числа workers/reader SHA. Bounds, timing, CPU formula и чтение proc прежние; actual bindings здесь не создавались.

После независимого review и actual pins маршрут Root:

```text
python3 /Users/vokinsilok/DevGame/work/s3-t3-metrics-prep/thread-cpu-observer-v1-staged/observe-thread-cpu.py --execute-owned-qa --binding ABSOLUTE_ACTUAL_BINDING_JSON --binding-sha256 ACTUAL_BINDING_SHA256
```

Observer создаст новый private `threadcpu-<uuid>/`: `binding.json`, `selected-process.json`, `metrics.jsonl`, `summary.json`. Все файлы0600, каталог0700, существующие имена не переписываются. Summary `COLLECTED_REVIEW_REQUIRED` означает только завершённый сбор, без performance verdict. Ошибка сохраняется кодом без сырых stderr/argv/env. При недоступном initial binding сбор отказывается до создания каталога.

## Ограничения и source-проверка доступности

- Period target2s, окно10–1320s, максимум661sample и256threads. Tail3s резервируется для final pins/inspect, поэтому declared1320s не равно1320s numeric data; actual timestamps/span записаны отдельно. Нет catch-up burst после задержки.
- Все Docker calls ограничены2.5s и общим deadline; stdout ограничивается во время чтения (inspect8KiB/sample128KiB). Metrics reserve≤32MiB−192KiB; ещё три metadata файла≤64KiB каждый: весь output≤32MiB. Переполнение или timeout — `FAILED`, без автоматического ослабления caps.
- На timeout/ошибке может завершаться только собственный host Docker CLI child. Внутри container нет kill/signal; конечный read-only shell не оставляет polling или сервис.
- Заданный route подтверждает `--init`, read-only game mount, user10001 и Ubuntu ARM64 runtime image; существующий preflight уже использует Docker exec. Dockerfile не устанавливает `awk`/`getconf` явно. Наличие `/bin/sh`, `cat`, `awk`, `readlink`, `getconf`, `/proc/.../children` и права чтения в фактическом образе **не проверены запуском**. Недоступность даёт bounded отказ; observer ничего не устанавливает.
- Завершение потока между glob и awk open может дать строгий отказ вместо неполной строки. Появившийся после glob поток будет виден только на следующем sample. Multiline/необычный stat, inventory>256 и замена identity не угадываются.
- Дополнительные Docker exec/inspect вносят наблюдательную нагрузку. Её размер, переносимость и полезность `comm` для V9 пока не измерены. CPU pressure, hotpath и эффект workers1/2 остаются неизвестными до actual evidence и review.

В этом пакете выполнены только чтение назначенных исходников, ручной source review и создание новых файлов. Компиляция, parser fixtures, tests, Docker/proc probes, SQL, services и фактическая нагрузка не выполнялись.
