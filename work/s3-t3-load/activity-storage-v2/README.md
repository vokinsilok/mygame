# Storage eligibility V2 — отдельный timing profile, source-only

Внешний driver `/Users/vokinsilok/DevGame/work/s3-t3-load/load-clients-activity-storage-v2.py`, parents[2]=Root без shim. Preimage — frozen telemetryV1 5da7f9…; activef6a/полный459source41bb/game33/QA9/старыеharness+FAIL не изменены. Новый driver вне459: до retest нужен отдельный exactSHA same-review carry и Root actual readonly baseline/binding. Runtimebinding здесь null, executionready=false; native/SQL/import/CLI/test execution0.

Actual retake1ecd1a…: measured240.014s/total264.357s, все5 active/online/cluster и5exit0+leaseclean; **whole FAILED STORAGE_ROLE_CYCLE_NOT_OBSERVED**. Actor0 успел Deposit+Withdraw по1, но полного возврата к deadline не было:0roundtrips/failedclosed. Ещё4 queued. Эти операции не повторяются задним числом, не отменяются/refund/reset; baseline будущего прогона принадлежит Root. Это scopedfunctional telemetry result, не240-storage/50/8h/T3 PASS.

Ровно2 source edits: честное имя `perimeter14-fifo-storage-v2-first-measured` и enqueue condition. Первый фактический **measured** cycle storage-role с материалом и без pending latches очередь, если actual first_completed_at ещё None, независимо от modulo. До measured enqueue запрещён; pending блокирует повтор. После **первого полного actual roundtrip** снова действует прежний turn%16==ordinal%16. Прежние localmove/view/nourish/bank перед enqueue сохранены; ранняя eligibility не означает мгновенное выполнение/гарантию времени.

Это намеренно новый temporal traffic profile, не утверждение о неизменности V1 timing. Те же14perimeter roles, FIFO/grant1/capacity, позиции/маршруты, Deposit→Withdraw/UID/money checks, releasefinally после actualreturn, worker15s, command/resource caps и измеренные240/600/8h. storage_first_completed_at по-прежнему назначается **только после реального reverse+localmove**; поздний drain/частичная транзакция credit не получают. Никакого повышения deadline/переноса completion/shorteningroute.

`replay-eligibility.py` — SOURCE для Root после review, не выполнен здесь. Он извлекает только sourceServiceQueue и настоящий enqueue If AST в отдельный in-memory namespace; нет SDK import/constructor/HTTP/SQL/project writes. Логические cases: premeasured0, firstmeasured одинenqueue даже при modulo mismatch, pending безdup, послеfirst→cadence16, failedclosed безgrants. Post-completion branch моделируется **opaque non-null object sentinel, НЕ timestamp и НЕ observed completion**. В production никакой FirstCompletedTime не подделывается; целый storage_roundtrip AST равен V1.

Future Root-only offline команда (сначала source review):

`python3 /Users/vokinsilok/DevGame/work/s3-t3-load/activity-storage-v2/replay-eligibility.py --execute-offline-eligibility --manifest-sha256 EXACT_REVIEWED_MANIFEST_SHA`

Затем Root отдельно решает saved-same-world addressed retest после новой actual baseline+review; эта документация ничего не запускает, namespace/suffix/seed/reset/guard не создаёт. Не склеивать старые FAIL или отдавать новый temporalprofile за старыйPASS. После actual нужны все5Deposit/Withdraw/fullreturn в **тех же240s**, иначе сохранённый FAIL; для50/8h свои исходные строгие ворота.

Source-checks: AST, обратные2literal edits возвращают V1 bytes целиком; после возврата только predicate+profile AST весь файл равен V1. Всё вне этой condition+label, включая telemetryV1/failure diagnostics, business flow/FIFO/deadline/64MiB и прочие caps, byte-exact. Никакой новой framework/компиляции/измерений/actual tests здесь нет.
