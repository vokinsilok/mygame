# Независимые business cases existing r2 —600с нового QA окна

**SOURCE-READY к review; НЕ ЗАПУСКАЛОСЬ.** Это новый явно разрешённый режим обычных auction/rent/cupboard cases на существующем сохраненииr2. Original900 macro SHA350def38… остаётся FAIL; старый `addressed-biz-r2`/900 helper остаётся NOT_EXECUTED. OriginalN1793527727/D1793527907/игровые UTC сроки не меняются. Нет новогоfixture/r3/reset/reseed/clock override. Active6QA/900 scripts не правились.

Окно этого отдельного запуска фиксируется wall+monotonic **от запуска процесса**:600с total,560с работы+40с cleanup. Original `CalendarRun.live` сохраняет clock-drift2с и остальные проверки. Constructor новый для этого режима, старый fresh constructor/900 timer не вызывается и не патчится. Child generic native.run получает145с work, inherited parent subprocess150с work+≤30с cleanup=≤180с; каждый native command по-прежнему≤30с. Неуспех/изменение state отказывает; нет автоматического retry/смены operation/перехода к другому namespace.

`independent-business.py` —197строк. Он наследует `CalendarRun` и использует его inspect/generated/check_rent_storage/check/cleanup/run_wrapper. Exact source-pinned AST tail collect→rent-recovery→withdraw→final переиспользуется без копирования/ослабления бизнес-проверок; исключается только исходный `programmatic_sequence_complete=true`. Source original calendar-native.py/900+65 guards остаётся неизменным: этот **новый** процесс вызывает generic native.run + GuardedNative через собственный bounded child adapter.

До первой мутации проверяются:

- Exact r2/run/server/profile, failed prefix350def…/live-room/focus-only failure/clean prefix, R9summary9fb86bb… и durable delivery stamp1793528428.
- Latest canonical actualruntime path/SHA, profile204/world image/owner shape/alive PID; candidate25 full source snapshot+Build49bc… и Mac25 executable SHA. Старый runtimePID-2 не используется.
- Fresh readonly world: expired rent/debt/PaidUntilD/cupboard exactUID6, обе лоты pending и unissued, exact recipient/outcome/version/escrow/settlement/itemtree из authentic postR9 typed export, exact offline wallets.
- Перед **каждым** native child — fresh production readonly inspect этого owner. Внутри child исходные native expectations дополняются строгой проверкой `before` view owner/wallet/12core полей **всех UID** до следующей бизнескоманды. Original expectations вызываются первыми; проигнорировать mismatch нельзя. Actor7/5 native admission запрещены; final census7 — только readonly inspect.

Одна CreateNew attempt marker/уникальный private output и прежние route/native locks исключают повторное скрытое продолжение. Parent/child проверяют source pins; cleanup/exit0/lease checks остаются прежними. Exact UUID/args операций выводятся прежним materialize из того же run+phase, Busy не получает нового retry или новых ID.

Root отдельно разрешил единственную choreography правку **нового private generated** actor1 Collect route: exact9waypoint pattern проверяется, затем только последние2 move к(8.5,8.75)/(8.5,9) удаляются. Actor1 заканчивает на уже actual ECON waypoint(9.5,7.75), production distance≈2.31<3.5 и в стороне от detached actor3. Все business requests/UUID/args сравниваются до/после; before/afterSHA и audit сохраняются в `actor1-private-route-audit.json`, отдельный summary check обязателен. Unknown pattern отказывает. Source materialize не меняется; proximity остаётся production RPC проверкой, не fake flag.

На выходе допускается только `remaining_business_complete=true` после collect issuedonce/replay/newopdeny, insufficientrent→fund/actualquote/payment/audit/PaidUntil/wallet/treasury/fees, expiredcupboard withdraw sameUID, final money/UID census и clean exit. `original900macro_failed=true`, `programmatic_sequence_complete=false`, `runtime_pass=false`, `full_t3_complete=false`. Outage/r1/room frames/R9 visual сюда не приписываются. Durable typedafter receipts/custody/body/XP root проверяет отдельно после actual.

## Root команда после source verdict

Runtime3/current pins взяты из manifest; при новом root restart передать новый **фактический latest** path/SHA. Прежний path откажет до mutation. Пример для нынешнего runtime3; код здесь не исполнялся:

```sh
python3 -B /Users/vokinsilok/DevGame/work/s3-t3-calendar-prep/independent-business-r2/independent-business.py \
  --client /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macos/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --runtime /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-calendar-r2/runtime-20261101-130843-252e9754-3.json \
  --runtime-sha256 ae16c6be4d31c419d879a084c49843f15194b3d771136889e234405286aba814 --execute
```

Полное значение runtime SHA записано в manifest. Для source bindings inspection убрать `--execute`: runtime/apps/SQL/native не запускаются. До approval того же reviewer не исполнять бизнес. При fail не стирать markers/data/evidence и не перезапускать автоматически.

Здесь выполнены только файловые SHA/AST и compile **AST в память без исполнения** исходного tail; новое runtime/SQL/native/services/тесты не выполнялись. Runtime корректность адаптера/навигация actor1/rent/withdraw и actual typedafter остаются непроверенными. Старый900/helper/active source побайтно сохраняются.
