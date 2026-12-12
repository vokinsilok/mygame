# Генератор40 — source-only адаптеры V9

**Подготовлен, не исполнен и ожидает source-review.** Не запускает Unity, helpers, CLI, services, SQL или load; не импортирует проектные модули. Только stdlib JSON/AST/хеширование/файлы. Не создаёт private bindings и не меняет587 production sources.

Root после review запускает его с тремя явными actual40-файлами. Генератор сверяет source SHAa51506b2…,587 одинаковых ключей39/40, единственную разрешённую S3WorldServer084309a9…→519ba61b… и остальные586 exact; читает сами587 исходников по manifest. Требует три exit0, coherent source/build/witness, Mac40/Windows18/LinuxARM64r25,311/318/956, фактические executable/marker и Linux GameAssembly. SHA build/witness/GA вычисляются из actual40 файлов; placeholder/fallback нет. Полный bundle-bytes здесь повторно не хешируется: это честно отмечено; runtime outer/preflight сохраняют свои полные проверки. Отсутствующий/несогласованный artifact останавливает генерацию до создания output.

Пример будущего Root-вызова (здесь не выполнялся):

```sh
python3 /Users/vokinsilok/DevGame/work/s3-t3-load/candidate40-load-adapters-staged/generate-candidate40-load-adapters.py \
  --source40 /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-40-arrival-restore/source-pins.json \
  --build40 /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-40-arrival-restore/FROZEN_BUILD_HASHES.json \
  --witness40 /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-40-arrival-restore/compile-witness.json \
  --output /Users/vokinsilok/DevGame/work/s3-t3-load/candidate40-load-adapters-staged/generated40-r1
```

Output должен быть новым прямым подкаталогом этой staging-папки, с именем generated40-[a-z0-9-]{1,48}. При частичном source-only отказе выход не очищается и не перезаписывается; Root рассматривает его отдельно. Итоговый generation-manifest пишется последним.

8 файлов создаются в порядке crosspins: preflight, phase, Docker collector, host collector, thread observer с новым preflight reader SHA, outer, guard с новыми PINS, static manifest template. Полные имена перечислены в GENERATION-PLAN.json. В preflight/Docker/observer ROOT меняется на parents[4], поскольку output вложен на уровень глубже старых donors.

Preflight называется Root-preflight-current40-workers2-live-pid.py. Server argv остаётся строго worker2; V9 SDK/route/driver остаются исходными approved d1fc…/5155…/d481…, worker1/2 не пересобираются. Трафик/14roles/FIFO/storage/activity/precision0.08/timing/caps не меняются. Phase1380, observer1320 и прочие окна прежние.

Новые имена: once load-material-r4-v9-worker-bounded-candidate40-started.once.json; phase records Root40-worker-bounded9-awake-*.json; phase purpose ROOT40_ONE_WORKER_BOUNDED_AWAKE_AND_RESOURCE_FINALS; host binding purpose devgame-s3-canonical40-host-resource-v1; thread binding purpose devgame-s3-thread-cpu-observer-binding-candidate40-v1. Все прежние V8/V9 маркеры и collectors сохраняются.

Generated template execution_ready=false и state SOURCE_REVIEW_REQUIRED. Root после отдельного source-review связывает новый READY manifest в том же generated output, own runtime/PID/preflight/baseline/once/collectors/thread bindings/phase config. Генератор не делает эти привязки, не запускает output и не объявляет улучшение/50PASS/T3.
