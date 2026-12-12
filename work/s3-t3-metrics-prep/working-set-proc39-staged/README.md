# Working-set fallback — SOURCE-ONLY, будущий39

Один target: `S2RuntimeMetricsServer.cs`, preimage3f646ac5… . Сначала прежний `Process.WorkingSet64`: любой положительный результат возвращается сразу. Только при exception/неположительном значении читается собственный `/proc/self/status`, единственное поле `VmRSS: <positive integer> kB`, checked×1024L.

Один небольшой helper; call остаётся после существующего 2s metrics gate. Нет per-frame proc scan. Максимум8193прочитанных bytes (8192accepted),128lines,512chars/line. Missing/duplicate VmRSS, неверная единица/целое/overflow/oversize/IO exception дают0unavailable. Нет лога payload/path/error, write/SyncTransforms/physics/AI/RPC/DB/HTTP/subprocess. Процесс или `/proc` здесь не читались.

[Linux kernel proc documentation](https://docs.kernel.org/filesystems/proc.html), точечно проверенная Root: `self` — читающий процесс; `VmRSS` — kB resident statistics (RssAnon+RssFile+RssShmem). Kernel предупреждает об асинхронности RSS accounting: это **reported resident bytes/sample approximation**, не precise instantaneous physical RSS/smaps. Здесь документация повторно не запрашивалась.

`working_set_bytes` JSON/schema/GC/counters/rate остаются прежними. Обычные positiveProcess results приоритетны; platforms без доступного proc получают0при unavailable, без синтетических значений. Это диагностический сигнал для будущего внешнего `WORLD_RSS_UNAVAILABLE` fail-closed guard, который ведёт Root. Не hard cgroup/OS memory limit;4GiB cap не увеличивается.

`static-checks.json`: удаление ровно нового helper + возврат одной sampling-строки восстанавливает весь preimage побайтно. Schema tail exact, sampling gate сохраняется, meta/GUID не менялись. `combined.patch` содержит весь delta. Никаких active edits/import/CLI/build/test/OS samples/Docker/SQL/services/native от этого пакета.

Статус: source staged, same-review/coherent39compile/runtime verification pending. Candidate39source/build/GA/counts/runtime неизвестныNULL; readiness=false. Старый38source587/f1ed11… и evidence неизменны. Root накладывает только при exact preimage, затем собирает coherent39 и отдельно проверяет реальное positive reportedRSS + failclosed before fresh50/8h. Source-only проверка не даёт runtime/RSS/resource/T3PASS.
