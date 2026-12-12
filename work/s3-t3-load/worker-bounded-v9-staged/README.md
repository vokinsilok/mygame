# V9 — ограничение Unity JobQueue workers

**SOURCE-ONLY, ожидает независимого review.** Это гипотеза снижения CPU pressure, а не подтверждённое исправление. Пакет не запускался. Все новые файлы находятся только в этой папке.

`gameplay-probe-workers1.py` — копия SDK d616f3a8…: корень поднят на один уровень; только к существующему headless-набору `-batchmode -nographics` добавлено `-job-worker-count 1`. Обычный графический запуск и весь native protocol, криптография, окружение, HTTP, чтение/остановка и сроки сохранены.

`run-isolated-workers2.py` — копия route e1842fac…: корень поднят на один уровень; после существующего `--s1-server` добавлено `-job-worker-count 2`. Общий сервер, права, Docker CPU caps, ограничения ресурсов, схема запуска и подготовка данных сохранены. Флаг ограничивает JobQueue, а не все потоки процесса.

`load-clients-workers-v9.py` — копия V8 db327736…: только ссылка на новую копию SDK и честное название профиля V9. `ROOT.parents[3]`, constructor-clock fix, BUSY retry с исходными 25 секундами, FIFO, rest, 50 реальных клиентов, точность 0.08, все сроки/лимиты и трафик сохранены. Сам driver не доказывает, что сервер запущен с worker2: это отдельная проверка Root перед actual.

Unity 6 допускает `-job-worker-count value` для Standalone Player: [официальный API](https://docs.unity3d.com/kr/current/ScriptReference/Unity.Jobs.LowLevel.Unsafe.JobsUtility.JobWorkerMaximumCount.html). C#/FPS/physics/timescale, исходные SDK/route/V8, C#587 и сборки39 этим пакетом не меняются.

Контекст, сообщённый Root: host logical CPUs10, `getconf` контейнера10, процесс сервера52 потока. Это не192 workers и не доказательство CPU hot path. Сохранённый FAIL50 остановился на ramp при25online, measured0; Docker CPU достиг1622.24%, host idle6%. Эти факты мотивируют эксперимент, но не предсказывают результат. Снижение числа JobQueue workers может и ухудшить производительность.

`changes.patch` показывает шесть изменённых строк. `inverse-manifest.json` восстанавливает только staged-копии в исходные байты; оригиналы не перезаписывать. `SOURCE-BOUND-PROOF.json` содержит только статические проверки и явные false/null для actual. `manifest.json` связывает исходные и новые файлы SHA256. Python source не импортировался, не исполнялся и не компилировался; тесты, SQL и процессы не запускались.

Следующий шаг Root: независимый review трёх буквальных patches, собственный live-preflight с точными argv worker2/worker1, исходный сохранённый FAIL и типизированный baseline всех50, обычное восстановление поз25 без reset, затем адресный retake с наблюдением потоков. Actual guard/once/run/server IDs ещё не назначены. Пакет не разрешает prepare/reseed/reset, подмену игроков, изменение точности, продление дедлайнов или зачёт50/T3.
