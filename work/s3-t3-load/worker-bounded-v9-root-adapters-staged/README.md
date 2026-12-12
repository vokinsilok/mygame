# V9 — Root-адаптеры для worker-bounded experiment

**SOURCE-ONLY, ожидает независимого review и фактических привязок Root.** V9 driver/SDK/route получили source-review ранее по сообщению Root; этот новый пакет ещё не reviewed и не запускался. Улучшение CPU и 50 PASS не заявляются.

Три V9 копии закреплены: native SDK `d1fc259c…` (headless JobQueue1), world route `515511f8…` (server JobQueue2), driver `d481b8d3…`. Это ограничение Unity JobQueue, не FPS и не общее число потоков процесса. C#587, Mac39/Linux24, physics/timescale, active50/cluster30, точность0.08, сроки/лимиты, FIFO/storage/activity остаются прежними.

В `load-material-r4-v9-worker-bounded-candidate39.py` заменены driver path/SHA, название модуля/профиля и once filename. Live-preflight дополнительно обязан сообщить worker2, точный server argv и SHA закреплённого нового preflight reader. Остальная логика outer, включая R4 validator, неизменна.

`guard-preliminary-v9-worker-bounded.py` меняет только PINS: исторические pins сохранены и добавлены три V9 копии плюс новые outer/preflight/phase. Root должен поставить новый guard SHA в собственный preliminary binding.

`Root-preflight-current39-workers2-live-pid.py` оставляет прежние проверки canonical source/build/mount/owner/online0/fault-flags; server argv теперь строго равен `[-batchmode, -nographics, -logFile, -, --s1-server, -job-worker-count, 2]`. Вывод содержит фактический argv и worker2; ожидаемый client1 явно не является actual-доказательством клиента. На новом пути `parents[3]` по-прежнему указывает на корень проекта, а OUT становится этой новой папкой.

`Root-worker-bounded9-awake-phase.py` меняет только описание, purpose конфигурации и три именных ссылки phase records. Purpose: `ROOT39_ONE_WORKER_BOUNDED_AWAKE_AND_RESOURCE_FINALS`. Новые имена: `Root39-worker-bounded9-awake-owned-process.json` и `Root39-worker-bounded9-awake-phase-complete.json`; дедлайн1380 и контроль дочернего процесса/collectors сохранены.

Новый once marker: `load-material-r4-v9-worker-bounded-started.once.json`. Старые V8 FAIL/once/phase records не читаются и не перезаписываются этим пакетом.

`Root-manifest-candidate39-v9-worker-bounded-static-pending.json` — шаблон исходного V8 manifest с V9 pins. `execution_ready=false`, actual refs=null. Root после review создаёт отдельный ready manifest **в этой же папке** (outer проверяет HERE), затем собственные private bindings и phase config. Оригинальные manifests/adoption не менять.

Root ещё должен связать: новый source-review; post-normal-return25 типизированный baseline всех50; новый собственный worker2 runtime/PID и exact-argv preflight; preliminary binding с новым guard SHA; material binding с runtime/preflight/baseline/reserved-once/client/world-log/output; новые1320 collectors с первыми строками до traffic; phase config с новым purpose и pins outer/manifest/binding. Этот пакет ничего не запускает и не подготавливает население; seeded t3-load-meshy-r1 не reset/reseed.

Контекст Root: предыдущий V8 FAIL на ramp25/measured0,2200UID сохранены, normalreturn25 выполняется. Host/container CPUs10 и52 server threads — контекст, а не192 workers и не hot-path proof. Runtime/PID/baseline/actual bindings здесь не проверялись.

`changes.patch`, `inverse-manifest.json` и `SOURCE-BOUND-PROOF.json` дают буквальные delta и побайтный inverse для четырёх копий. Проверки здесь — только чтение/строковые преобразования в Node; Python/модули проекта не исполнялись, CLI/SQL/тесты/сервисы не запускались.
