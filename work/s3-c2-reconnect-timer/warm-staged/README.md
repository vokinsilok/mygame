# Actor8: адресный warm C3 после thin8

**STAGED SOURCE/QA PREP; runtime не запускался.** Весь old partial Native8/C1/C2 и старые thin8 artifacts неизменяемы. Это отдельная новая C3 на той же существующей Cloth2 из G5. Запрещено повторять fresh chain на8, Gather, выдавать kit, reset/reseed, исправлять сохранение ради baseline или называть холодный запуск warm proof.

**Context v2:** initial frozen runner/README/manifest/checks сохранены в `revisions/initial-v1`. Reviewer нашёл, что Hud удаляет `self.profile` до generic ResponseReceived. Все context reads теперь берутся из свежего full snapshot `owner_profile` через уже существующие validated API: loaded/data/publicId/scope/server + owner navigation context. Generic DTO и biography privacy не менялись; helper afterSHA прежний57174c3e….

## Две части

1. Helper delta: `before/` — точный transport-after `0da427a165e6a6f4628e97293b6629b88603e2a34210ad54dd6ee3bb1cbfa1f8`; `after/` — `57174c3e25d0e422f1199af7036d874b3cd4503543ad09c34f9ac6c5b60730db`. `helper.patch` добавляет ровно одну readonly строку Snapshot после Ready: `owner_network_object_id=player.NetworkObjectId`, `avatar_network_object_id=avatar.NetworkObjectId`, `detector_active=player.DetectorActive.Value`. Все cases/ACK/guards/protocol/owner-profile/paint/fire и tolerance≥.05 остаются побайтно прежними. Header `(DEVELOPMENT_BUILD || UNITY_EDITOR) && !UNITY_SERVER` сохранён; Linux runtime ABI этим QA файлом не меняется. Нужен новый compiled Mac/Windows client, Mac23 не подходит.
2. Новый standalone `warm8.py`, запускаемый **из этого пакета**, не через полный provenance route. Собственная одна C3 reservation, немедленный обычный stop/revoke/logout, новый client того же actor8 на том же dedicated, fresh negative replay C3. Работает только fixed `t3-r1`, ordinal8, обычный `economy-basic` non-owner. Код использует существующие guarded owner intents, movement paths и provenance ACK validation; framework/новых product API нет.

## Обязательные зависимости до runtime

- Root завершает адресный reviewed thin8: exact прежний C2 reject2/noTimer → старые Metal2+1 → существующий workshop completion250 → final money10401. Нужны настоящий successful `summary.json`, `native-final.json`, `private-transports.json`, `sources-before/after.json` и скопированный `linked-inputs.json` из **этого** actual thin8 evidence. Здесь их ещё нет. Old baseline ожидает22 точных inventory rows и прежнюю Cloth2 UID; `linked-baseline.json` SHA закреплён в коде.
- Thin8 требует адресного **reviewed** rebind на новую coherent wave; old thin source pins не обновляются warm harness автоматически. CLI требует explicit SHA successful thin summary и exact SHA reviewed `linked-inputs.json`. В новом linked file набор33 source paths прежний, но helper обязан быть `57174c3e…`, Dedicated — `652bd1bb9aec55a76fd99812147fc4f91b6a7ae75015a44b0bc9f6ec9b4f3224`. Остальные значения берутся только из отдельно reviewed, явно закреплённого thin input; live source не «запоминается» как новая истина. Warm сверяет обе actual thin source maps с ним и повторяет active source/bundle guards. Original partial hashes/core/C2/Gathers/typed-before links должны остаться прежними.
- Coherent Mac24+/LinuxARM64r11+ с успешными manifests, source snapshot с exact new helper/fixed Close, actual executable+managed assembly/server GameAssembly+metadata SHA. Обычный current controller runtime SESSION должен быть создан **после** coherent build и совпадать с runtime/build/client, на котором завершился thin8. Изолированный `common5280/world7977` сохраняется; нет restart/prepare/reset/weapon fault.
- По-прежнему нужен один собственный `.provenance-route.lock` и свободный ordinary8 lease. Existing GuardedNative откажет занятой живой сессии, не вытеснит её. Credentials только из private client-08.json, никакие tickets/password в отчёты не пишутся.

## Фактический будущий сценарий

После обычного admission/Continue/ready/menu close сразу требуется current core==actual thin final==frozen expected final: PublicId, money10401 и все UID/template/parent/slot/qty/H/M/charge/WaterMl/bolt/chamber. При любом расхождении — failure; никаких автоматических исправлений. Затем существующий короткий северный `SURFACE_TRADER_BENCH` ordinary movement; core/context перепроверяются. Нет Gather, нового задания, submit/complete/reward/stock/service mutations.

Новая stable C3 operation = UUIDv5 от canonical run и `personal-provenance:warm8-close-c3-r1:8:C3-interrupted-bandage`; отдельно от C1/C2. До неё нужны actual timer0/WeaponAction−1 и LastActionOperation≠C3. На прежней G5 Cloth2 отправляется обычный CraftBandage с `stop_after_pending=true`. Это QA наблюдение реальной reservation, **не terminal ACK**: actual pending timer, remaining≥8с одновременно по response и server due/time, terminal=false, premature success=false.

После pending немедленно выполняются stop собственного native, revoke exact собственной session/generation, sessions/current readback и logout. WarmNative только записывает bool успешного HTTP возврата revoke/logout, ничего не подделывает. Нужны actual exit0 и подтверждённая cleanup первой lease. Новый client запускается на том же сервере; повторяется ordinary admission. Короткий дедлайн консервативно считается от начала pending command + измеренного remaining, а не добавляется после долгого await. После каждого command await снова проверяется deadline.

Actual warm snapshot обязан иметь timer0/WeaponAction−1, тот же publicId/core/Cloth2, новый `owner_profile.data.clientContext` из actual full snapshot с loaded/owner/scope/server validation, serverTime≥pending serverTime и **serverTime<old C3 due**, elapsed после stop<120с. Runtime artifact SHA/file identity, PID и `ps lstart`, container/owner и log device/inode неизменны, log не укоротился; процесс должен оставаться жив. World не запускается/не останавливается harness. Только после успешного наблюдения тёплого окна разрешается обычный выход от верстака и replay; дедлайн старой job для дальнейшего движения уже не используется как требование.

Далее exact same C3/Cloth/target/bodyPart с `saved_replay=true` должен получить **новый** owner NV transition к C3/result2 и no new timer. Если baseline уже C3/2 — отказ, старый ACK не засчитывается. Hands/Food challenge здесь не нужен и не добавлен; при таком будущем baseline требуется отдельное review challenge. После negative ACK — fresh readback, тот же core/money/Cloth2 и timer0. В конце обязательны cleanup **обеих** own leases, exit0, revoke/logout ACKs. При нарушении короткого окна cleanup всё равно выполняется, warm PASS не выставляется.

## Что означает результат

`warm8_native_window_complete=true` — только scoped native warm-window outcome: реальный pending, Close/reconnect до старого due на неизменном действующем dedicated, новый context, timer0, same publicId/core/Cloth2 и fresh same-C3 reject2. Это **bounded warm-window/source-backed reuse inference**, не прямое доказательство server GameObject instance.

NGO `NetworkObjectId` обоих snapshots — только private readonly observations, integer≥0 (0 допустим). Их равенство не требуется: `Connected` выполняет `Despawn(false)→SpawnAsPlayerObject` на reused объекте и transport ID может измениться. Несовпадение не означает потерю persisted body. Поле `detector_active` также только observation для будущего charge retest; C3 его напрямую не меняет.

Persisted BodyID, exact GeneralXP/skills, C3 reservation ровно1, cancelled Craft=null и отсутствие production deterministic completion/event/result остаются **отдельным pending root readonly typed readback**. Требования с actual C3/Cloth/request/ACK сохраняются в `root-typed-C3-readback-required.json`. Отсутствие нового предмета в native не заменяет PG/history proof. Old C2 и C3 не смешиваются. Full chain/T3/stock/AI/recovery/load/soak PASS не заявляется.

## Команды root

Безопасная подготовка (не импортирует runtime):

```sh
python3 work/s3-c2-reconnect-timer/warm-staged/warm8.py --help
```

После apply/review helper и Close fix, coherent compile и successful actual thin8; неизвестные пока SHA/SESSION ниже заполняются из отдельно reviewed artifacts, не вычисляются автоматически для обхода guards:

```sh
python3 work/s3-c2-reconnect-timer/warm-staged/warm8.py --execute --run t3-r1 \
  --client /Users/vokinsilok/DevGame/apps/unity/DevGame/Builds/S1/macOS/DevGameS1.app/Contents/MacOS/DevGameS3 \
  --client-sha256 REVIEWED_MAC24_SHA --client-build Mac24 --server-build LinuxARM64r11 \
  --build-manifest work/s3-t3-integration/candidate-24/BUILD_HASHES.json --build-manifest-sha256 REVIEWED_BUILD_SHA \
  --source-manifest work/s3-t3-integration/candidate-24/source-hashes-before-build.json --source-manifest-sha256 REVIEWED_SOURCE_SHA \
  --world-runtime work/s3-t3-stand/stands/t3-r1/runtime-NEW_SESSION-N.json --world-runtime-sha256 REVIEWED_RUNTIME_SHA \
  --thin-summary work/s3-t3-economy/c2-followup/runs/followup8-NEW/summary.json --thin-summary-sha256 REVIEWED_THIN_SUMMARY_SHA \
  --thin-linked-sha256 REVIEWED_ADDRESSED_THIN_LINKED_SHA --seconds 240
```

Per-command≤30с, native boot≤25с, own stop≤28с, HTTP≤5с, ps≤2с, total120..600с с35с cleanup reserve; warm-window строже по original due. --headless принудителен в harness, mic/audio/recording flags не включаются; existing client batch guard отказывает capture до Microphone.Start. Windows runtime этим Mac harness не проверяется.

Новые evidence создаются `runs/warm8-UUID`, dirs0700/files0600, bounded command budget160 и последние source/log наблюдения; stdout только безопасный статус/path. Общие source и input hashes проверяются до/после. Если запуск прервётся, stable C3 не превращается в новую operation ради PASS; нужна адресная диагностика существующего outcome.

## Проверено здесь

Source inspection, exact helper before/after diff (одна строка/три getter), сохранение min tolerance.05/header/остальных байтов, Python AST, safe help, отказ без --execute до imports/files/admission. Старые artifacts и active helper остались прежними. Нет C# compilation/runtime, Unity/apps, SQL/network/services или новых leases. Manifest фиксирует SHA. Reviewer — тот же `s3_t3_review`.
