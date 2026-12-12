# Activity ingest V1 — внешняя QA-копия, source-only

Active `tools/s3/load-clients.py` f6a03d… и полный459 source41bb…, game33/QA9/сервер18/старый FAIL не изменены. Готовая внешняя копия: `/Users/vokinsilok/DevGame/work/s3-t3-load/load-clients-activity-v1.py`; её parents[2] ровно Root, ROOT/path shim не добавлен. Она **не входит в459** и требует отдельного same-review source carry + exact SHA binding до любого addressed retest. Existing guard/fixture/seed/namespace не менялись. Этот пакет не разрешает runtime запуск.

Подтверждён defect: observe записывал только periodic status в history; completed full/compact step назначался latest без history. В actual actor3 retained60s readbacks дают≥2.009601m, но old summary203d74… содержит0.742m за весь108s. Первый aggregate fall — elapsed108.465. Excluded ordinal/исходная history не сохранены, поэтому actor3 остаётся фактическим кандидатом, не доказанным historical excluded ordinal. Старый ACTIVE_OR_CLUSTER_INTERVAL_BROKEN и5 normal clean leases сохраняются.

Единый ingest теперь получает validated actual periodic status **и** complete step перед latest. Старый validation/history body перенесён byte-exact: identity/protocol/owner/ready/freshness, regression/jump checks, real XZ deltas и strict increasing Unix time. Duplicate timestamp не добавляет движение; старый, но fresh row игнорируется как прежде, stale row всё так же отвергается ДО old-time ignore. Targetdistance/submitted input за motion не выдаются; backfill старых точек не добавлен. latest_full/inventory/checks и все остальные latest assignments проверены; inventory source flow прежний.

Active сохраняет те же критерии128 points/60s/.15m/input min5/view>0/ready/life/sleep/control/freshness. Только локальный predicate snapshot/decision cache, один consistent набор решений на sample. Worker15s, FIFO14/grant1/return-finally, storage cutoff, бизнес-действия/UID/money, rest/command/deadline/resource caps и parser unchanged. Никаких параллельных overlapping commands/более частого движения/искусственного standstill.

При фактическом measured break (или startup failure после прежнего grace) **одна** попытка private `activity-failure.json`≤64KiB: first inactive ordinals, реальные predicate bits/window motion/input/server/frame deltas/times/latest age/state/near. Нет периодических50 arrays, сырых128-point dumps, UID/inventory/credentials. Summary лишь ссылается на файл; write error явно указан и не подменяет исходный interval FAIL.

`replay-source.py` — только SOURCE для Root после review. Читает6 sealed actual actor3 rows+summary, извлекает AST Actor/number/finite definitions без top-level SDK imports; Actor.__new__, fake clock только в globals этого in-memory replay. Ни NativeClient constructor/login, ни SQL/services, ни project writes. Old source latest-branch выполняется только над retained fullsteps, затем единственным authentic finalstatus: **old periodic history не реконструируется** и old0.742 не выдумывается как replay. Проверяется actual newpath≥2.009601 vs sealed old summary0.742, duplicate/fresh-old timestamp без double-count и deliberately corrupted negative counter/jump/owner/stale guard rows. Это guard checks, не новые observed runtime events/исключённый actor identity/50online/hardware/T3 PASS.

Будущая offline-only Root команда, здесь НЕ запускалась:

`python3 /Users/vokinsilok/DevGame/work/s3-t3-load/activity-ingest-v1/replay-source.py --execute-offline-replay --manifest-sha256 EXACT_REVIEWED_MANIFEST_SHA`

После source+offline review Root отдельно решает addressed retest на сохранённом мире после readonly baseline и связывает external driver SHA наряду с неизменённым full459/game33/server18. Не запускать старую CLI автоматически, не брать latest, не создавать suffix/seed/reset, не повышать240/600/8h или caps. Нынешний пакет: compile/run/replay/import/apps/SQL/native/services0.

Отдельный неизменённый риск: measured-only turn%16 storage trigger при worker15s может впервые сработать около240s total после ramp. В этом patch trigger/coverage не менялись; actual storage timing ещё не проверен. Не обещать all5 storage в240 до фактического retest, но и не продлевать окно ради PASS.
