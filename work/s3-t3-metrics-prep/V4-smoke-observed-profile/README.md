# V4 smoke: наблюдённый ресурсный профиль

Это artifact-only анализ; **resource gate=false, review GO=false, T3 GO=false**. Source587/Mac38/Linux23 связаны runtimeSHA b4669498…/GA316efb2f… и одной container identity/StartedAt/restart0. Полные app/server файлы заново не хешировались. Все входные SHA и вычисления — в ASSESSMENT.json; исходные artifacts не менялись.

Whole run остаётся **FAIL NATIVE_PROBE_FAILED**, elapsed301.564s: ошибка на post-measured drain,5native exit0/leaseclean. Сам measured240.014s: min5online/min5awake,25samples,5из5 полных storage returns в deadline,0late. Raw6Deposit/6Withdraw не превращаются в6успешных returns. Это не50capacity/8hPASS.

## Время и покрытие

Traffic содержит только elapsed/monotonic, точного client UTC нет. Все49samples точно сопоставлены world UTC по `(elapsed_seconds,updates,network_ticks)`. Measured anchors **2026-11-03T15:31:54.285+00:00 → 2026-11-03T15:35:55.592+00:00**; source freshness допускает age−.5…20s, поэтому часы client не приравниваются к этим stamps. Conservative interior: 2026-11-03T15:32:14.285+00:00 → 2026-11-03T15:35:55.092+00:00. Полный freshness envelope покрыт обоими collectors.

Docker:81sample, 2026-11-03T15:28:33.150+00:00 → 2026-11-03T15:43:22.171+00:00, declared900s, final elapsed900.442s/COLLECTED. Host:99raw lines/89numeric reports, первый since-boot исключён;88interval reports 2026-11-03T15:30:49.154+00:00 → 2026-11-03T15:45:19.715+00:00. Declared900s, actual elapsed890.109s, raw last880.694s: source loop заканчивается deadline−10, затем final pins/cleanup. Это natural completed RAW_COLLECTED, но не900s numeric samples. Пересечение data: 2026-11-03T15:30:49.154+00:00 → 2026-11-03T15:43:22.171+00:00.

World connected>0: 2026-11-03T15:31:20.086+00:00 → 2026-11-03T15:36:17.690+00:00. Connected0 впервые 2026-11-03T15:36:19.693+00:00, ещё5detached bodies; connected0+simulated0 только 2026-11-03T15:38:18.370+00:00. Cooldown отделён от drain/detached simulation.

## Измеренные значения

Primary resource slice — conservative interior, Docker20samples/host22reports; ASSESSMENT сохраняет также full window, anchor slice и no-body cooldown. Means/p95 ниже — статистика samples, не непрерывный profiler.

| Scope | Наблюдение |
|---|---|
| Docker server CPU | mean 22.13%, sample p95 32.89%; Docker multicore percent |
| Docker cgroup memory | mean 525.81MiB, max 528.40MiB; CLI approximation, не точный RSS |
| Docker network | mean sample RX 38.00kB/s, TX 279.74kB/s; rounded CLI counters |
| Docker block I/O | reported0; это не доказательство отсутствия PG/disk I/O |
| Host CPU | mean us 15.82%, sy 4.14%, idle 80.05% |
| Host disk0 | mean 3.052 reported MB/s; whole-host/no attribution |
|5native clients measured| mean aggregate RSS 1713.01MiB, ps CPU 92.98%; source min accepted input 17.32Hz |
| Server own counters | sample mean Update 54.84Hz / NGO 29.96Hz; это source callbacks, не GPU FPS |
| GC | valid readable+progress во всех25measured; 3101 `GC.CollectionCount(0)` за 241.314s = 12.850/s |

Server working_set_bytes=0 — недоступно, не нулевое потребление RAM. Gen1/2, GC pauses/allocation rate и client GC-rate отсутствуют; managed bytes не GC-rate. Server p95/p99 — rolling1024 source samples; p95 этих записей не pooled whole-run percentile. Max sampled client deltaTime 41.54ms и RTT 116ms не заменяют frame/network profiler.

Homebrew PG16: весь shared cluster allocated data355820→356212KiB (+392KiB); WAL49152→49152KiB уже внутри data, **не суммировать**. Это не physical/per-DB I/O. Full host disk peak610.91reportedMB/s относится ко всему host; считать его игровым/PG throughput нельзя.

Early idle и late no-body cooldown различаются warmup/cache/history/нагрузкой; по одному окну нельзя доказать отсутствие утечки. Headless не доказывает GPU/Metal/rendering; отдельный GPU37AGX здесь не переоценивался. Stop/signals/OS samples/SQL/services/native/CLI/import product модулей не выполнялись.
