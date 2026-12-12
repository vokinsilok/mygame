PRELIMINARY ONLY: будущие Root команды разрешают измерения headless33, НЕ finalcandidate acceptance/T3GO. Пакет здесь не исполнялся. Root после source-review и actual per-phase binding review создаёт НОВЫЙ immutable sibling с root_reviewed_preliminary_measurement=true и неизменёнными ТРЕМЯ legacy finalflags=false/fixedpending3. Обычный финальный guard-v5 остаётся false и не меняется.

До setup Root штатно останавливает corpse controller66700/common/world и все остальные Unity/native/Editor/Blender/pack/sign/install процессы; PG оставить, corpse namespace/50body/profile/save сохранить. No corpse shots/native этим запуском. Не запускать rendered Corpse/GUI/Metal/import параллельно measured фазе. Mac locked блокирует UI, не headless; securitylock не менять. Если unlock придёт во время smoke/600s, закончить bounded фазу и cleanstop, затем приоритет UI до8h. Если8h уже стартовали — завершить или честно partialabort, без редактирования/capsup/объявления partial как8h.

Все последующие команды/units/caps/timelines/roles/FIFO14/driverR3 — прежние. Только names guard/binding qualification изменены. Live PID/container image/StartedAt/owner/log/defaultfaultoff и актуальный phase runtime Root фиксирует после собственного setup; selectedPID/log покаNULL. Перед любым native driver mandatory существующий live preflight/observer/driver guards.

Повторить setup в каждом own PTY, задавая явно новый reviewed binding/SHA и **одну** фазу. Root живьём подтверждает release старых native/controller/ports, отсутствие heavy tools и исходный online0; clinical t3-r1/00350 запрещён.

```sh
set -euo pipefail
cd /Users/vokinsilok/DevGame
: "${S3_PRELIM_BINDING:?absolute reviewed preliminary JSON}" "${S3_PRELIM_BINDING_SHA:?reviewed SHA}"
: "${S3_PHASE_RUN:?one exact phase from table}"
S3_LOAD_CLIENT=$(python3 work/s3-t3-load/canonical33-preliminary/guard-preliminary-v1.py "$S3_PRELIM_BINDING" "$S3_PRELIM_BINDING_SHA" "$S3_PHASE_RUN")
S3_GAMEASSEMBLY_SHA=$(python3 -c 'import json,sys;print(json.load(open(sys.argv[1]))["game_assembly_sha256"])' "$S3_PRELIM_BINDING")
```

Только новый namespace; `create` и `up` выполняются последовательно в controller PTY. Не использовать существующий stand после FAIL, не удалять/reseed и не выбирать новый suffix автоматически. Все3 были absent при prep; перед actual проверяется заново.

```sh
test ! -e "work/s3-t3-stand/stands/$S3_PHASE_RUN"
python3 tools/s3/isolated-world.py create --run "$S3_PHASE_RUN"
python3 tools/s3/run-isolated.py up --run "$S3_PHASE_RUN" --prepare-population --sustain-supplies \
  --load-sites /Users/vokinsilok/DevGame/work/s3-t3-load/load-sites-s3b-r3.json
```

После READY root вручную закрепляет **этой фазы** immutable runtime path/SHA, live full container ID/StartedAt/restartcount/image/owner/run/server и current world log. Не latest glob. В worker PTY повторить setup, затем runtime gate; это offline JSON/hash guard, live admission — отдельный root preflight + existing controller/native/observer checks.

```sh
: "${S3_RUNTIME:?exact phase READY runtime path}" "${S3_RUNTIME_SHA:?actual runtime SHA}"
S3_WORLD_LOG=$(python3 work/s3-t3-load/canonical33-preliminary/guard-preliminary-v1.py "$S3_PRELIM_BINDING" "$S3_PRELIM_BINDING_SHA" "$S3_PHASE_RUN" \
  --runtime "$S3_RUNTIME" --runtime-sha256 "$S3_RUNTIME_SHA")
S3_PHASE_EVIDENCE="/Users/vokinsilok/DevGame/work/s3-t3-stand/stands/$S3_PHASE_RUN/private/load-handoff"
umask 077
mkdir "$S3_PHASE_EVIDENCE"
python3 -c 'import json,time;print(json.dumps({"unix_seconds":time.time(),"monotonic":time.monotonic()}))' > "$S3_PHASE_EVIDENCE/clock-anchor.json"
```

До native driver запустить основной readonly observer в отдельном own process. `S3_OBSERVER_SECONDS`: smoke900, awake1320, soak28800. Root сохраняет actual process-start time и ждёт первый **реальный** metrics row/binding с теми же runtime/container pins перед driver; его UUID-output фиксируется по newly created binding, не latest. Driver стартовать без задержки; actual timelines/coverage проверяются после. Output каждого observer≤8MiB, subprocess≤5s; cap не увеличивать.

```sh
case "$S3_PHASE_RUN" in
  t3-load-meshy-smoke1) S3_OBSERVER_SECONDS=900 ;;
  t3-load-meshy-r1) S3_OBSERVER_SECONDS=1320 ;;
  t3-soak-meshy-r1) S3_OBSERVER_SECONDS=28800 ;;
  *) exit 1 ;;
esac
python3 work/s3-t3-metrics-prep/dockerstats-observer-controllerfix.py --execute-owned-qa \
  --runtime "$S3_RUNTIME" --runtime-sha256 "$S3_RUNTIME_SHA" --game-assembly-sha256 "$S3_GAMEASSEMBLY_SHA" \
  --seconds "$S3_OBSERVER_SECONDS" > "$S3_PHASE_EVIDENCE/observer-main-result.json" &
S3_OBSERVER_MAIN_PID=$!
```

Для soak одновременно с launch основного observer поставить **явный own** timer: tail1800 запускается через28500s от основного launch, nominal overlap300s. Это не продление Native28800s или cap первого sampler. На FAIL root отменяет свой pending timer/collectors; не оставляет запуск после прекращённой фазы.

```sh
if [ "$S3_PHASE_RUN" = t3-soak-meshy-r1 ]; then
  python3 - "$S3_RUNTIME" "$S3_RUNTIME_SHA" "$S3_GAMEASSEMBLY_SHA" > "$S3_PHASE_EVIDENCE/observer-tail-result.json" <<'PY' &
import os, sys, time
time.sleep(28500)
os.execv(sys.executable, [sys.executable, 'work/s3-t3-metrics-prep/dockerstats-observer-controllerfix.py',
    '--execute-owned-qa', '--runtime', sys.argv[1], '--runtime-sha256', sys.argv[2],
    '--game-assembly-sha256', sys.argv[3], '--seconds', '1800'])
PY
  S3_OBSERVER_TAIL_PID=$!
fi
```

Ниже **только одна** driver-команда выбранной фазы, затем проверка её actual summary/lease cleanup. Caps заданы явно и одинаковы. Следующая фаза — лишь после actual принятия предыдущей и её clean stop. Сначала определить общий args array:

```sh
S3_LOAD_CAPS=(--ramp-seconds 420 --stage-seconds 20 --summary-interval 30 --activity-grace 30 \
  --max-rss-mb 12288 --max-world-rss-mb 4096 --min-memory-free-percent 10 --min-disk-gb 5 \
  --max-evidence-mb 64 --max-private-mb 256 --max-logs-mb 512 --max-frame-ms 500 --min-network-hz 27 --min-input-hz 5)
S3_LOAD_EXIT=0
case "$S3_PHASE_RUN" in
  t3-load-meshy-smoke1)
    python3 tools/s3/load-clients.py --run t3-load-meshy-smoke1 --client "$S3_LOAD_CLIENT" --world-log "$S3_WORLD_LOG" \
      --count 5 --cluster 5 --seconds 240 --status-interval 5 "${S3_LOAD_CAPS[@]}" || S3_LOAD_EXIT=$? ;;
  t3-load-meshy-r1)
    python3 tools/s3/load-clients.py --run t3-load-meshy-r1 --client "$S3_LOAD_CLIENT" --world-log "$S3_WORLD_LOG" \
      --count 50 --cluster 30 --seconds 600 --status-interval 5 "${S3_LOAD_CAPS[@]}" || S3_LOAD_EXIT=$? ;;
  t3-soak-meshy-r1)
    python3 tools/s3/load-clients.py --run t3-soak-meshy-r1 --client "$S3_LOAD_CLIENT" --world-log "$S3_WORLD_LOG" \
      --count 50 --cluster 30 --seconds 28800 --rest-profile --status-interval 2 "${S3_LOAD_CAPS[@]}" || S3_LOAD_EXIT=$? ;;
  *) exit 1 ;;
esac
# Timer replaces itself by observer: the same own PID is cancellable before/after the wait.
if [ "$S3_LOAD_EXIT" -ne 0 ]; then
  jobs -pr > "$S3_PHASE_EVIDENCE/live-own-jobs-before-stop.txt" || true
  if rg -q -x -- "$S3_OBSERVER_MAIN_PID" "$S3_PHASE_EVIDENCE/live-own-jobs-before-stop.txt"; then kill -TERM "$S3_OBSERVER_MAIN_PID" 2>/dev/null || true; fi
  if [ -n "${S3_OBSERVER_TAIL_PID:-}" ] && rg -q -x -- "$S3_OBSERVER_TAIL_PID" "$S3_PHASE_EVIDENCE/live-own-jobs-before-stop.txt"; then kill -TERM "$S3_OBSERVER_TAIL_PID" 2>/dev/null || true; fi
fi
S3_OBSERVER_EXIT=0
wait "$S3_OBSERVER_MAIN_PID" || S3_OBSERVER_EXIT=1
if [ -n "${S3_OBSERVER_TAIL_PID:-}" ]; then wait "$S3_OBSERVER_TAIL_PID" || S3_OBSERVER_EXIT=1; fi
python3 work/s3-t3-load/canonical33-preliminary/guard-preliminary-v1.py "$S3_PRELIM_BINDING" "$S3_PRELIM_BINDING_SHA" "$S3_PHASE_RUN" \
  --runtime "$S3_RUNTIME" --runtime-sha256 "$S3_RUNTIME_SHA" > /dev/null
# Any nonzero S3_LOAD_EXIT/S3_OBSERVER_EXIT or missing coverage => no next phase/GO.
```

После driver Root сохраняет exact output directory/summary SHA, полный cleanup всех leases/exit0, source/binary pre/post guard и actual observer coverage. Для readonly сводки: `python3 tools/s3/load-metrics.py --jsonl "$S3_LOAD_EVIDENCE/metrics.jsonl"`, где S3_LOAD_EVIDENCE — явно записанный actual output из driver, не latest. Коллекторы должны закончить с финальными identity pins, поэтому controller остаётся up до их завершения (soak nominal до+30300s от observer launch; лишние idle samples не входят в measured8h). Затем только свой controller получает `quit`; PG/данные не удаляются. На FAIL нет перехода к следующей фазе; сначала own native cleanup, cancel own observers/timer, evidence сохранены. TERM касается только ещё живых own jobs с теми же PID/start identity; уже завершённому/reused PID сигнал не посылать. При отмене observer может не успеть записать summary/result, partial private binding/metrics остаются, `COLLECTED` не заявляется. Root отслеживает early observer failure параллельно driver; потерянный сбор не считать полным resource gate.

Measured начинается после actual ramp; actual measured_start/deadline из driver +clock-anchor связываются с sampler unix/elapsed. Union двух sampler-окон должен покрыть **весь** measured28800s с actual overlap и тем же container ID/StartedAt/restartcount, первый sample≤start/последний≥end. Номинальный sleep/timer не доказывает coverage. 28800s sampler от pre-ramp start в одиночку недостаточен. `COLLECTED` не performance/T3 verdict.
