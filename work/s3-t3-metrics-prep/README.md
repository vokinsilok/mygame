Серверная часть для Linux13: `server-manifest.json`, `server-metrics.patch`, `before/after` и `client-exclusion-proof.json` заморожены отдельно. Перед apply root сверяет оба полных preimage SHA, затем собирает только dedicated; Mac25/launcher не пересобирать. Здесь выполнены только AST/source guards, без compile/tests/SQL/native/Docker. Пороги, нагрузочный driver и active source не менялись.

Unity использует негeнерационный Boehm GC в Mono/IL2CPP ([Unity](https://docs.unity.cn/6000.1/Documentation/Manual/dotnet-garbage-collection.html)); [CollectionCount](https://learn.microsoft.com/en-us/dotnet/api/system.gc.collectioncount) — счётчик API, а не гарантия данного backend. Выбран один `CollectionCount(0)`, без суммы поколений и forced collection. `gc_counter_readable` означает успешные неотрицательные непрерывные чтения, `gc_progress_observed` — хотя бы один строгий рост между настоящими samples; exception/regression выключают оба смысла до restart. Читатель отдаёт count только при обоих true. Постоянный0/readable=true не доказывает «0 GC». Реальное наблюдение Linux13 ещё нужно; managed_bytes не является GC rate, read-count delta считать только между samples измеряемого интервала.

`dockerstats-observer.py` — отдельный readonly sampler, максимум8ч, период не чаще10с, каждый Docker subprocess≤5с, output≤8MiB, новый private каталог. Требует fixed runtime SHA, GameAssembly.so SHA, три текущих source pins, locked image, owner/run labels, namespace env, readonly /game mount. Каждый sample повторяет inspect и закрепляет full container ID/StartedAt/restartcount; trace/fault режимы запрещены. При restart/drift отказ, контейнеры/мир не останавливает и ничего не удаляет. Последний долгий sample за deadline не записывается; финальные pins могут добавить ограниченное время после окна. Для полноценной привязки root также сохраняет свой full Linux13 build inventory, GameAssembly SHA не заменяет весь bundle.

После same review/apply/Linux13 и обычного controller startup **без** trace/fault root задаёт фактические публичные pins из нового load/soak runtime и build inventory:

```sh
python3 work/s3-t3-metrics-prep/dockerstats-observer.py --execute-owned-qa \
  --runtime "${S3_METRICS_RUNTIME:?actual owned load/soak runtime}" \
  --runtime-sha256 "${S3_METRICS_RUNTIME_SHA256:?actual runtime SHA}" \
  --game-assembly-sha256 "${S3_METRICS_GAMEASSEMBLY_SHA256:?actual Linux13 GameAssembly SHA}" \
  --seconds "${S3_METRICS_SECONDS:?10..28800}"
```

Summary `COLLECTED` означает только завершение наблюдения, не T3/performance PASS. Для сопоставления с load использовать timestamps/phase отдельного driver; 50active/30cluster600s и8h criteria не изменены. JSONL хранит raw Docker CLI strings и отдельно приближённые bytes/rates: CPU не делится на число ядер; NetIO — контейнерный интерфейс, BlockIO — учтённые контейнеру block devices, не host/PG/all-disk-I/O. Значения Docker CLI округлены; память Linux CLI исключает cache ([Docker stats](https://docs.docker.com/reference/cli/docker/container/stats/)), это не WorkingSet. Отсутствие утечек, точные byte totals и per-process GPU этим не доказаны.

GPU: root readonly capability сообщил AGXAccelerator PerformanceStatistics доступен без elevation, но idle без ownnative уже60/58/17% Device/Renderer/Tiler — host-global. xctrace отсутствует(exit72). Допустим отдельный20с baseline +20с ordinary rendered Mac25 sampling тех же AGX counters с отметкой чужих приложений/окон и actual timestamps/native evidence; это только глобальная корреляция. Per-game GPU остаётся unverified. Сбор GPU в этот observer не добавлен, powermetrics/elevation/security changes не используются. Сам capability report здесь не новый actual measurement.
