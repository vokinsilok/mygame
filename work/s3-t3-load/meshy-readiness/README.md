Пакет SOURCE-ONLY, сейчас НЕ готов к запуску. Promotion816aec75… ещё staged; main держит native49 через root controller41656/t3-r1. Здесь не запускались Unity/Editor/Docker/SQL/services/native/seed/compile. `requirements.json` содержит текущие source preimages, фактические reference hashes и null для будущих pins; это зависимости, не readiness PASS.

Перед первым запуском root закрывает main native49 с clean lease, фиксирует actual view/принятый Meshy candidate, завершает41656 и получает свободные QA порты. Затем применяет reviewed promotion78files по preimages без doNotOverlay. Старые Mac25/QA4/Linux13/сохранения сохраняются. S3Builder должен явно брать S3_Meshy и отказывать при отсутствии; fallback на VIS_v1 недопустим. Client pin — actual accepted immutable artifact с full inventory+exe SHA до/после, не просто имя приложения. Preview312/manifest6cdbc36… может быть тем же кандидатом только по явной actual привязке; никакого автоматического объявления нового active build из preview manifest.

Нужен **свежий Editor load-sites из S3_Meshy**. Static scene contract26bfc468… имеет340 одинаковых colliders/6anchors/playerPrefab/M700, но scene identity поменялась; old f52 report сертифицирует VIS_v1. Root отдельно готовит DumpLoadSites с новой scene/hash map и CreateNew `load-sites-meshy-r1.json`, validator isolated-world с exact новой scene/current author SHA. После actual report root делает single exact `TRAFFIC_LAYOUT_SHA256` rebind и source freeze/review. Новый report обязан иметь прежний physical contract и тот же ordered50/координаты14roles; иначе остановиться и адресно пересмотреть traffic, не обходить guard. Old f52 файл не менять и runtime_verified у Editor report не повышать.

Только после этих source changes, promotion и освобождения Editor — будущая root-команда, не выполнявшаяся здесь:

```sh
/Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app/Contents/MacOS/Unity -batchmode -quit \
  -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3NavigationDiagnostics.DumpLoadSites \
  -logFile "${S3_MESHY_EDITOR_LOG:?новый root Editor log}"
```

Для каждой фазы отдельный fresh namespace: smoke=`t3-load-meshy-smoke1`, awake=`t3-load-meshy-r1`, soak=`t3-soak-meshy-r1`. Это предложенные имена, существование/создание не проверялось; `create` first-only, существующий namespace не сбрасывать и не переименовывать автоматически после FAIL. Отдельный soak сохраняет исходные20Food/8L без расхода предыдущих фаз. Root задаёт `S3_MESHY_LOAD_SITES` полным путём actual нового report и `S3_MESHY_CLIENT` actual accepted executable; сверяет report SHA с reviewed driver literal.

Сначала для smoke, затем по actual успеху повторить те же две команды с `S3_MESHY_PHASE_RUN` следующей фазы. `up` держать в отдельной own PTY; второй controller/фоновые дубликаты не запускать. `create` и `prepare` ниже намеренно создают только новые QA данные и **сейчас не разрешены**:

```sh
S3_MESHY_PHASE_RUN=t3-load-meshy-smoke1
python3 tools/s3/isolated-world.py create --run "${S3_MESHY_PHASE_RUN:?}"
python3 tools/s3/run-isolated.py up --run "${S3_MESHY_PHASE_RUN:?}" \
  --prepare-population --sustain-supplies --load-sites "${S3_MESHY_LOAD_SITES:?actual reviewed report}"
```

После READY root фиксирует exact runtime path/SHA и его private world_log, полный Linux13 inventory956/GameAssembly d24a5cc5…/manifestbc6047b5…; trace/fault OFF. Не выбирать log/runtime по latest glob. В другом root process — соответствующая команда (по одной фазе):

```sh
python3 tools/s3/load-clients.py --run t3-load-meshy-smoke1 \
  --client "${S3_MESHY_CLIENT:?}" --world-log "${S3_MESHY_SMOKE_WORLD_LOG:?actual owned smoke log}" \
  --count 5 --cluster 5 --seconds 240 --ramp-seconds 420 --stage-seconds 20 --status-interval 5
python3 tools/s3/load-clients.py --run t3-load-meshy-r1 \
  --client "${S3_MESHY_CLIENT:?}" --world-log "${S3_MESHY_AWAKE_WORLD_LOG:?actual owned awake log}" \
  --count 50 --cluster 30 --seconds 600 --ramp-seconds 420 --stage-seconds 20 --status-interval 5
python3 tools/s3/load-clients.py --run t3-soak-meshy-r1 \
  --client "${S3_MESHY_CLIENT:?}" --world-log "${S3_MESHY_SOAK_WORLD_LOG:?actual owned soak log}" \
  --count 50 --cluster 30 --seconds 28800 --rest-profile --ramp-seconds 420 --stage-seconds 20 --status-interval 2
```

После каждой команды дождаться actual final summary/всех clean leases, остановить только её controller через собственный `quit`; PG и сохранения оставить. Следующая фаза только после actual успешной предыдущей. FAIL сохраняет evidence и данные; не удалять business storage, не поднимать timeout/resource caps, не teleport/reset/reseed. Measured interval начинается после ramp; ramp/drain не засчитывать. Smoke требует5/5 storage Deposit+Withdraw+actualreturn≤240s; awake50 — все50 awake/motion/input/view/bank, designated30 active radius10 и14/50 storage roles≤600s. FIFO pending latch/grant1/return-finally/first_completed_at cutoff/UID-money-assertions неизменны, late/drain отдельно. Actual others-near хранить отдельно от designated30. Soak50connected mixed-rest28800s+настоящий сон каждого — отдельный gate, не50awake8h и не замена600s strictawake.

Ресурсные defaults неизменны: clientRSS12288MiB/worldRSS4096MiB/freeRAM10%/disk5GiB/evidence64MiB/private256MiB/log512MiB/framep99≤500ms/network≥27Hz/awakeinput≥5Hz. `load-metrics.py --jsonl <actual metrics.jsonl>` — только последующая сводка, без gate verdict. World GC count использовать лишь с readable+observedprogress; managedbytes не GC rate.

После same review observer cf919d8b… root может отдельным bounded process снимать контейнерные CPU/NetIO/BlockIO: fixed actual runtime SHA, GameAssembly SHA, own ID/StartedAt/restartcount,3source pins. Presentation-only promotion не требует rebind observer, если S2metrics/load-metrics/controller pins прежние; новый layout driver SHA фиксируется отдельно. Observer≤28800s от своего start не покрывает ramp420+8h measured при pre-ramp запуске: нужны phasealigned collection либо второй overlapping tail1800 и actual coverage union. До этого полнота8h server resources не доказана; deadline не продлевать. CLI IO bytes округлены, это не весьhost/PGdisk. Headless50 не доказывает rendering/GPU; отдельный rendered Meshy view/global AGX scope и отсутствие утечек остаются своими evidence. Во время measured load/soak не запускать Editor/Blender/import/trace/fault.
