# V7 smoke: наблюдённый ресурсный профиль

**Whole smoke5 завершён, доступные sampled значения в фактических caps. Resource gate=false, review GO=false, T3 GO=false.** Измерены5 native clients и240.010s; это не50capacity/8h/Windows runtime/GPU и не принятие владельцем.

Source39 SHA316ecbf6…/freeze6c9d9fbd…/witness6df1f824…/LinuxARM64r24 GA529f354e… связаны с runtime d23341a4… и одной container identity/StartedAt/restart0. Strong Root before/after25921140… точны; здесь прочитаны их доказательства, без повторного хеширования app/server bundles и без новых OS samples. В ASSESSMENT.json сохранены41 input SHA до/после анализа; все byte exact. Источники не изменялись.

Whole309.860s, failure=null;25measured samples с min5online/min5awake/min5cluster-awake. Все5 первых storage returns пришли в deadline. Шестой повторный roundtrip завершился после deadline/drain и не получил late credit. Все5native exit0/leaseclean. Проверены SHA10 pinned parking snapshots и двух BUSY snapshots; геометрия parking, долговечность и бизнес-идемпотентность — отдельная проверка Root. Actor2 получил один BUSY для bank-transfer: step47→48, тот же operation b19788d1-d431-5c29-9e7c-0acfc87f1797, counters reject/retry/success=1/1/1.

## Время и покрытие

Coverage summary через contemporaneous phase Unix+monotonic pair: **2026-11-05T10:08:35.355+00:00 → 2026-11-05T10:12:35.355+00:00**. Между чтениями пары есть неизмеренная задержка; client rows содержат elapsed, поэтому это сопоставление часов, а не точная аппаратная синхронизация. Все49 client world snapshots точно сопоставлены550 строкам S2_WORLD_METRICS по elapsed/updates/network_ticks и общим полям. Measured source anchors 2026-11-05T10:08:34.827+00:00 → 2026-11-05T10:12:33.912+00:00; они не приравниваются к client wall time.

Docker:81sample, 2026-11-05T10:07:00.158+00:00 → 2026-11-05T10:21:48.882+00:00, declared900s, final elapsed901.278s/COLLECTED. Первая data на52.062s раньше phase-start. Host:99raw lines/89numeric reports; первый since-boot исключён, остаются88interval reports, endpoint stamps 2026-11-05T10:07:41.783+00:00 → 2026-11-05T10:22:12.351+00:00. Первый raw на20.447s раньше phase-start. Declared900s, natural elapsed890.127s, last raw elapsed880.685s: исходник заканчивает loop на deadline−10, затем final pins/cleanup. Own iostat−15 при failure=null — штатное завершение собственного дочернего процесса, не FAIL и не900s numeric samples.

Оба окна actual data покрывают весь translated measurement с запасом. Primary Docker CPU/memory —22timestamps внутри окна; network/block —21интервал с обоими endpoints внутри. Host —23полных интервала; пограничные интервалы исключены. Means/p95 — статистика samples, без весов времени.

Connected>0: 2026-11-05T10:07:58.705+00:00 → 2026-11-05T10:13:04.066+00:00. Впервые connected0: 2026-11-05T10:13:06.084+00:00, ещё5detached bodies; connected0+simulated0 только 2026-11-05T10:15:06.687+00:00. Отдельно сохранены early idle, измерение и late no-body cooldown.

## Наблюдения

| Scope | Значение в измерении |
|---|---|
|5native aggregate RSS/ps CPU|RSS mean970.84MiB, max982.19MiB; CPU mean93.34%|
|Client input/frameDelta/RTT|minimum accepted16.512Hz; max sampled deltaTime32.637ms; max sampled RTT145ms|
|Server own working set,25snapshot|mean475.71MiB, max494.40MiB, все finite positive|
|Server Update/NGO,25sample|mean54.619Hz / 30.025Hz|
|Server dense119source samples|working set max494.40MiB; max recorded rolling frame p9962.396ms|
|Docker CPU/cgroup memory|CPU mean25.73%, sample p9534.94%; memory mean510.60MiB, max530.60MiB|
|Docker approximate network|mean sample RX37.62kB/s, TX274.59kB/s; measurement BlockIO delta0 в округлённых CLI counters|
|Host iostat CPU|mean us21.57%, sy9.30%, idle69.09%|
|Host disk0|mean7.390reported MB/s, max28.81; whole-host scope|

Server RSS source: positive Process.WorkingSet64, иначе bounded own /proc/self/status VmRSS; выбранная ветвь в rows не записана. Это approximate asynchronous process RSS; Docker MemUsage — другой cgroup scope. Работа sampler примерно каждые2s. Update/NGO — source callbacks; Stopwatch update_cpu_ms — elapsed instrumented slice. Server p95/p99 — rolling1024 source samples; статистика этих записей не является pooled whole-run percentile и не измеряет rendering FPS.

GC.CollectionCount(0) readable+progress во всех25measured snapshots, nondecreasing:790→3710, **Δ2920 за239.086104s =12.213173/s**. Dense119sample внутри translated window:801→3710, Δ2909 за237.086064s =12.269806/s. Разница — разные endpoints; эти интервалы не приравнены к полным240s. Gen1/2, GC pauses/allocation и client GC-rate недоступны; managed bytes не GC-rate.

Фактические caps outer: aggregate client RSS≤12288MiB, server own RSS finite positive≤4096MiB, host reported free≥10%, disk free≥5GiB, server rolling frame p99≤500ms, measured NGO≥27Hz и awake accepted input≥5Hz. По49 сохранённым rows соответствующие проверки проходят; client RSS whole sampled max1231.03MiB, host free min54%, disk free min230.32GiB. Размеры evidence/private/log каталогов в rows отсутствуют: caps64/256/512MiB известны, отдельный пересчёт здесь недоступен. CPU/RTT/GPU caps отсутствуют.

Общий PostgreSQL cluster allocated data356164→357764KiB (**+1600KiB**), WAL49152→49152KiB. WAL уже внутри data: **не суммировать**. Это footprint за всё окно host collector, не физический/per-DB I/O. Заголовки iostat явно подтверждают disk0/KB/t/tps/MB/s/us/sy/id; MB/s оставлен reported, без догадки о decimal/binary conversion. Host disk и CPU включают все приложения; игровые/PG throughput из них не выводятся.

Ранний Docker idle:6samples/mean449.27MiB; поздний no-body cooldown:37samples/mean532.93MiB. Прогрев/кэш/история различаются; рост и отсутствие роста не доказывают наличие/отсутствие утечки. Профиль относится только к наблюдённым5clients. SQL, product CLI/import, тесты, сервисы, новые collectors, GUI, сигналы и bundle rehash здесь не выполнялись.
