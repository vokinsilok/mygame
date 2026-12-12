Один Editor physics regression реальных private `S1Dedicated.ReserveS3Point`/`UnlockS3Work` через reflection. Здесь только source preparation: файл ещё не установлен/не скомпилирован/не запущен. Root после review копирует `.cs` и его `.meta` в `Assets/DevGame/S1/Editor/` при закрытом Root Editor и уже применённом calendar-fix `da008b17…`; существующий Editor asmdef достаточен, server type находится только среди loaded assemblies.

В disposable EmptyScene создаются floor, unspawned owner S1Player/CC и другой CC. Реальные dedicated.sessions пусты, game=null; Boot/Update/OnNetworkSpawn/HTTP не вызываются. Fake S3Work содержит ExpeditionState.Create и одну fake Session. Реальный Reserve должен дать owner-only ignore, XZ≤.01 после gravity Move, query-visible reservation и blocking другого CC. Перед **реальным** Unlock fake work.Sessions очищается: проверяется только reservation cleanup. После Unlock collider disabled/query-absent, другой CC проходит прежнюю точку. Finally удаляет только temporary scene objects и восстанавливает исходный clean scene setup. Авторские3сцены/meta и active Calendar SHA проверяются до/после; Save/AssetDatabase.Import/Play/global simulation/layer changes отсутствуют.

Известный `Destroy may not be called from edit mode` допускается только внутри реального Unlock. Точное сообщение сохраняется как `expected_editor_boundary`; reflection exception классифицируется лишь после фактического disabled collider. Unity logging не подавляется. Unknown errors/overflow/failed asserts →FAILED. Успех называется `SCOPED_PHYSICS_PASS_RUNTIME_DESTROY_UNVERIFIED`: deferred runtime Destroy, cold Continue48/49, native cleanup и50bootstrap доказывает root отдельно после canonical build.

Короткая будущая root-команда; `UNITY_EDITOR` — явно выбранный executable Unity6000.3.27f1. `mktemp` создаёт700-directory, umask077 даёт private output/log; лог вынесен рядом, поскольку output directory обязана быть пустой. `summary.json` — CreateNew/≤64KiB, повторное использование directory запрещено.

```sh
umask 077
mkdir -p /Users/vokinsilok/DevGame/work/s3-t3-rescue49/reservation-physics-staged/runs
S3_RESV_QA_DIR=$(mktemp -d /Users/vokinsilok/DevGame/work/s3-t3-rescue49/reservation-physics-staged/runs/physics-XXXXXX)
DEVGAME_S3_RESERVATION_QA=1 DEVGAME_S3_RESERVATION_QA_OUTPUT="$S3_RESV_QA_DIR/summary.json" \
  "$UNITY_EDITOR" -batchmode -nographics -quit -projectPath /Users/vokinsilok/DevGame/apps/unity/DevGame \
  -executeMethod DevGame.S1.Editor.S3ReservationPhysicsRegression.Run -logFile "$S3_RESV_QA_DIR.editor.log"
```

Нет новой production API/runner/framework. Source/self-review здесь ограничены адресным чтением, проверкой структуры/guards и SHA; actual Editor/physics/компиляция/SQL/native/services не выполнялись.
