# Canonical33: ресурсный профиль, source-only

План T3 задаёт измеренный профиль и ровно «QA 4 ч + soak 8 ч; CPU/GPU/GC/tick/сеть/диск/утечки» (`docs/DEVELOPMENT_PLAN.md:35–37`). Он **не требует отдельной атрибуции physical I/O каждому PG PID**. Whole-host CPU/disk + owned Docker и явно scoped PG footprint дают полезный профиль; отсутствие per-PG физического счётчика — ограничение, не новый blocker. Фактических load/8h samples здесь нет, tools не проверялись.

Gap по исходникам: `load-metrics.py:71–122` имеет ps RSS/%CPU, disk capacity и memory pressure; load average не host CPU%, `/proc/PID/io` не покрывает native macOS PG. `WorldLogMetrics:137–212` даёт authoritative tick/net, working set/managed bytes и GC count только с двумя validity flags. Managed bytes не GC rate. CLI summary собирает ограниченный список рядов и явно tail4096, не весь GC/disk профиль. Existing observer даёт owned-container CPU/NetIO/BlockIO с CLI rounding; это не host и не native PG. Точные source ranges/hash — requirements/manifest.

Добавлен один небольшой **host-only** `host-resource.py`, без Docker polling/SQL/game control. Единственный периодический child — `/usr/sbin/iostat -w 10 -c ceil(window/10)+1 EXACT_DEVICE`; сырые строки + actual UTC/monotonic timestamps сохраняются private0600, без выдуманного parser/header/единиц. Первый iostat report может быть since-boot: после actual sample Root подтверждает заголовки и исключает его из interval-rate вывода. Предложенные macOS tool paths/флаги/наличие/диск ещё не проверены; ошибка сохраняется, fallback нет. Завершение не означает CPU/disk PASS.

Optional pinned PG data/WAL directories: только `du -sk` before/after, timeout3s каждый. Это allocated KiB shared cluster, не per-DB/physical I/O и не атомарная SQL snapshot. Data может включать WAL: **не суммировать** их и не трактовать APFS shared extents как уникальные physical bytes. Нет сброса stats/checkpoint/VACUUM/прикосновения к данным. Null/unavailable footprint явно not observed, не0 и не новый gate.

Контракт: window30..28800, interval10, raw8MiB/line4KiB/JSON64KiB; source/runtime/build/existing-observer refs exact before/periodically/after; разрешён только будущий load/soak namespace/default trace off. Сам collector **не проверяет live Docker** — это обязанность существующего observer и Root full guard. Его binding создаётся первым; host binding привязывается к тому же runtime/container/GA. Перед sampling есть PG snapshot, последние10s зарезервированы для PGafter+own child cleanup. Итог сохраняет actual first/last timestamps: запрошенная длительность не равна доказанному coverage.

`binding.pending.json` hard-refuses до OS-команд: readyfalse и runtime/observer/device/phase/window null. После same-review Root создаёт **новый** binding с exact refs/source45941bb/build9cf/GA bc249, actual device (не угадывать disk0), optional canonical PG dirs, exact own observer binding SHA. Проверить текущий full source/app/server внешним frozen guard; этот collector не заменяет его и не запускает native/load.

Будущая команда, **не выполнять до source acceptance и actual binding review**:

`python3 /Users/vokinsilok/DevGame/work/s3-t3-metrics-prep/canonical33-host-resource/host-resource.py --execute-owned-readonly --binding ABSOLUTE_NEW_REVIEWED_BINDING --binding-sha256 EXACT_REVIEWED_SHA`

Для smoke240 и awake≥600 Root выбирает наблюдение, покрывающее actual measured start/end с ramp, без изменения traffic timers. Для8h — existing Docker primary≤28800 и host primary≤28800, затем **явный overlapping tail1800 около +28500**, оба с теми же runtime/container refs. Сверить реальный union first/last timestamps с измеренными8h и final pins. Ramp/idle не засчитывать за8h; нехватка coverage сохраняется как incomplete, caps не расширять. На host/PG reserve тоже смотреть по actual timestamps. Никакого daemon/automation здесь нет.

GPU отдельно: headless не rendered proof. После разблокировки Mac Root выполняет обычный installed Metal20s с реальным доступным profiler/frame evidence; optional ioreg AGX snapshot (точный argv/3s/256KiB в requirements) показывает **host-global utilization**, не GPU frame time/per-process time. Предлагаются20s baseline и20s actual rendered1Hz, с известными другими приложениями; конкретный sampler/tool availability пока unknown. Ненаблюдаемый показатель не получает PASS.

Для GC сохранить count+validity+elapsed рядами, считать Δcount/Δelapsed одного runtime, не forcedGC. Tick/net/RSS/frame/input thresholds/FIFO14 остаются прежними. Для leaks нужны comparable early/late steady50 и обычный cooldown, own PID/container identities и memory/managed trends; рост файла/одно измерение/выход процесса не доказывают отсутствие утечки. Все verdicts остаются за same-review по actual evidence.

Проверены только AST и source/hash/metadata. Новые collector/commands/CLI/imports проекта/пробы/SQL/apps/services не выполнялись. Active459, observer, load driver/guards, builds и старые evidence не менялись. Source-review packet не равен gate proof.
