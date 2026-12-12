# S4 post-ACK adoption68 — RELEASE source only

T4-E01 исправлен в isolated proposed; writer освобождён после freeze. Active, source67 freeze, binaries/runtime, Unity/Editor, тесты, services/PG/сохранения исполнителем не менялись и не запускались. Это исходники для Root integration/compile/owned T4 retest, не PASS и не закрытый игровой finding.

## Scope и guards

`PINS.json`: exact before/after/patch/meta SHA; все6 active C#/meta перед передачей сверены. NEW helper/meta требуют absent guard. Применять только8 targets:

- `S1/Server/S3AcknowledgementServer.cs` + `.meta` — единственный общий ACK RAM adoption, bounded receipt metadata, typed recovery, quarantine, выключенный fault seam.
- `S3EventsServer.cs` — event ACK/replay/direct-survival composition.
- `S3WorldServer.cs` — generic work ACK/replay, terminal и Unlock fence; S3 custom lane код не меняется.
- `S2SurvivalServer.cs` — guarded AcceptSurvivor и узкая post-ACK action publication/typed catch/finally fence.
- `S1Dedicated.cs` — Session ACK note, SavePose fences, один Execute post-ACK block/typed catch; никакой переработки оружия.
- `S4ZoneCommandsServer.cs` — raw zone replay/committed terminal/quarantine finally.
- `S4TerritoryCommandServer.cs` — fallback только adopted-fact вместо второго RAM writer, prior receipt reload через общий helper.

Root отдельно разрешил дополнительные S2/SavePose/Execute/menu deltas. Остальные runtime/domain/store/backend/HTTP/scenes/contracts не пишутся. `.meta` существующих6 C# сохраняются; GUID нового helper закреплён.

Baseline — current active/source67. Ссылка frozen source: `work/s3-t3-integration/candidate-67-s4-world/FREEZE.json`, sourceSHA `458e508a16eac97f92d5e40ff175eb902ae12db8739a1b3349d11829df4453d8`. Root применяет после окончания51build, затем source68/coherent triple; overlay не является собранным runtime.

## Одна граница ACK

1. До dispatch helper декодирует **только sealed request.Characters.State**. Это bytes будущей подтверждённой записи, а не mutable work cache. Runtime Zone settings привязываются до ACK; ошибка подготовки остаётся pre-ACK. Scope сохраняет существующие session refs/character/body/version; offline session не создаётся.
2. После durable ACK немедленно фиксируются существующие commit flags/result. Existing `S4DurableWorldFrameCodec.Receipt` проверяет actor/result/точные character+entity ID sets и ExpectedVersion+1. Он не меняет store/формат.
3. До видимой RAM публикации готовятся и проверяются все assignments: положительные версии, namespace, body/version/generation fences, state digests, document versions; более новый live version не откатывается. Revoke/Closing/authority expiry не используются для отмены подтверждённой записи. Необъяснимый UID/body/version race означает committed recovery/quarantine.
4. Одна короткая фаза без I/O/Unity hooks принимает realm/document versions, exact bounded receipt entity-version map, **все written online sessions** и подтверждённые State/Version/detector bookkeeping. В work заменяются только written IDs; read-cache characters остаются read-cache. Matching current sessions и retained caller sessions учитываются; UID чужого персонажа не получает snapshot. Новая current generic session с безопасными fences включается в work unlock/publication; неизвестный raw session handover закрывается quarantine после принятия доказанных states.
5. Только затем возможны CompleteVehicle/CompleteTerritory, geometry/space/Accept/Send/corpses и другие публикации. Generic публикация обходит adopted online set, а не только прежний work.Sessions. Повторное присваивание State/Version из Execute и menu fallback убрано.

`AcceptSurvivor` распознаёт version/reference/hash точного ACK note. Для него fallible Bind/Sample/Project происходят после pure adoption; mismatch или publication exception -> typed committed recovery. Обычные legacy/pre-ACK acceptance paths сохраняют прежний порядок. Upper S2/Execute не продолжают SetServerState/Shoot/Project после typed recovery и не превращают его в business rejected.

## Replay

Same immutable request после потерянного commit response подтверждается fingerprint/receipt; helper возвращает декодированные sealed persisted bytes, CommitAttempted=true, Replayed=true. Это сохраняет существующую семантику первого эффекта: принятая отправка может впервые создать Round, но ammo/wear второй раз не применяются.

Prior receipt lookup в generic/menu/zone и event core **не запускает proposal/Apply**. Читаются актуальные сохранённые states/versions для receipt-written IDs, все realm documents, проверяются все versions/namespace и минимум receipt versions **до** adoption. Затем guarded reload publication/space/pose. Возврат — latest saved states, CommitAttempted=false; cached/pending clone и receipt-old version поверх более нового saved state не возвращаются. Legacy callers `ReloadS3EventCommit(ids)` остаются совместимыми и получают DB readback этих IDs перед CompleteVehicleReload.

## Fail-closed и terminal

Общий quarantine сначала ставит `s3AcknowledgementQuarantined`, s3Ready=false/stopping и существующие world-edit/frame recovery flags. Сессии Busy/Freezing, authority revoked, аватары stopped, live vehicles frozen; individual presentation stop failure не снимает RAM fence. World не возобновляет прежнюю симуляцию.

- Event/reload publication failure возвращается вверх как `S3CommittedRecoveryRequired`; zone трактует его accepted/committed и не release Busy/gate, S2/Execute не отмечают business refusal. Обычная доставка может остаться pending, принятая бизнес-операция не переисполняется.
- Generic CommitWork publication exception quarantine-ится после adoption; terminal остаётся accepted/committed с `deliveryPending`. Ошибка самого reply тоже не превращает ACK в Rejected/RetrySameOperation. Menu сохраняет свой typed committed outcome; fallback только проверяет общий adopted-fact.
- Unlock после ACK тоже guarded; при quarantine он no-op. Generic finally повторно проверяет quarantine после Unlock и не отпускает lane/physics. Event finally не делает Abort/unfreeze/release после ACK quarantine. Обычный pre-ACK cleanup/release не получает blanket catch/skip.
- SavePose до новой записи возвращает **false** при ACK quarantine: нет Capture, нового transaction или ложного success. После уже отправленного in-flight pose request quarantine также не публикует старую physical snapshot поверх ACK RAM. Такой ранее отправленный request не «отменяется» задним числом; восстановление читает фактически сохранённую последнюю версию. Disconnect/shutdown не могут начать новый old-pose save через этот метод.

## Root fault seam: real PG, выключен по умолчанию

Метод `FaultS3AcknowledgedPublication` компилирует fault только при DEVELOPMENT_BUILD или UNITY_EDITOR, требует `Debug.isDebugBuild`. Нет RPC/game command, fake ACK, изменения прав или mock store. Вызывается **после** pure adoption и **до** hooks. One-shot на процесс; любой `Replayed=true` пропускает seam, prior receipt paths её не вызывают.

Все условия обязательны одновременно:

| Вход | Значение |
|---|---|
| `DEVGAME_SYNTHETIC_TEST` | `1` |
| `DEVGAME_S4_T4_ACK_FAULT` | `1` |
| `DEVGAME_S3_QA_PURPOSE` | `devgame-s3-qa-v1` |
| `DEVGAME_S3_QA_RUN_ID` | nonzero32 lowercase hex |
| `DEVGAME_WORLD_ID`, `DEVGAME_SERVER_ID`, `DEVGAME_S3_QA_SERVER_ID` | одинаковый actual QA world GUID D; не `75e6925e-44e7-4786-9a25-6cb21ff6f904` |
| `DEVGAME_COMMON_URL` | `http://host.docker.internal:5280` или `http://127.0.0.1:5280` |
| `DEVGAME_S4_T4_ACK_FAULT_OPERATION` | exact **durable operation GUID D** |
| `DEVGAME_S4_T4_ACK_FAULT_PHASE` | `event`, `work` или `direct` |
| CLI | `--s4-t4-ack-fault-operation <тот же GUID> --s4-t4-ack-fault-phase <та же phase>` (отдельные tokens, не `--key=value`) |

Phase `event`: обычная event/artifact/medicine транзакция через CommitS3EventsAsync; для zone это `S4ZoneServerBridge.Operation(world,actor,wireRequest)` = DeterministicId(world, `s4-zone-intent:`+actorN+`:`+wireRequestN), **не wire GUID**. Phase `work`: обычный generic work/vehicle intent commit. `direct`: CommitSurvivalResult без events/reservation. Root выбирает реальные inventory/quote/context inputs, серверные права/цены/HP не обходятся.

Seam пишет ограниченный `S4_T4_ACK_FAULT_AFTER_ADOPTION` JSON в прежний private server log: operation/phase, written character/version/stateHash/online count и `onlineRAMMatches`; затем один throw. Никаких raw inventory/save bytes или нового file transport.

## Минимальный meaningful T4 Root

1. В owned synthetic PG world сохранить before snapshot/operation absence, две реальные online сессии + при возможности offline/read-only participant; использовать обычный UI/native intent с одним stable operation. Не менять исходный S3 world/UID/деньги.
2. С matching seam event или work провести **реальный durable commit**. Ожидать trace onlineRAMMatches=true до throw; PG receipt exact ID/version sets, char bytes/XP/items/money/corpse/fleet проверяются обычными read-only evidence. Nonwritten read-cache version/state не заменены; offline session не появилась.
3. Проверить committed/recovery terminal, остановленную опасную sim, сохранённые lane/Busy/physics fences и отсутствие новых SavePose store calls/old pose writes. Проверить также настоящий throw внутри CompleteVehicle/CompleteTerritory и Accept/Send после ACK (в том же owned fault run), не только seam.
4. Контролируемый restart/readback и **тот же operation/payload**: replay latest saved State/Version, no second Apply/UID/item/money/XP/ammo/стрельба. С теми же seam args fault не повторяется на prior receipt/Replayed. Не стирать receipt/FAIL.
5. Body/revoke/reconnect во время real await: revoked old admission не отменяет ACK; current/retained matching sessions получают confirmed states либо явный recovery при unknown generation. Новое тело/большая версия не перезаписываются старым snapshot. Проверить все written online chars, включая другого участника, а не только actor.
6. Bounded normal path без seam: ordinary pre-ACK отказ/CAS/abort и успешная операция сохраняют cleanup/lane fairness; same-request lost-response replay сохраняет CommitAttempted semantics. Отдельно generic prior/menu/zone latest readback и space/pose reconciliation.

Исходники прошли только адресное чтение/diff/byte guards (включая точное сохранение custom lane). Не компилировались, новые runtime/context/fault routes не запускались. Риски для necessary compile/интеграции: новая adjacent helper/meta и Session field должны войти вместе с6 deltas; pure decode/hash добавляют bounded serde cost (store максимум128 characters); current+retained session races и physical replay bind требуют реального стенда. T4-E01 нельзя объявлять закрытым по этому HANDOFF без Root fault/adoption/replay evidence.
