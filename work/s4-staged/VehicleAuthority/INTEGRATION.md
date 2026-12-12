# S4 VehicleAuthority — последовательные точки интеграции

07.11.2026. SOURCE-ONLY. **Ничего из этого не применено к active, не компилировалось и не запускалось.** Сначала интегрировать immutable Vehicles, VehiclePhysics, VehicleSeating и WorldIntegration. В `MANIFEST.json` закреплены фактические входы и результаты. Ниже адресные изменения поверх **proposed SHA WorldIntegration**, а не поверх baseline41. Не применять параллельно с другим writer этих файлов.

Порядок документов остаётся `economy/auction/society/storage/progress/administration/spawn/territories/vehicles`: индексы0…6 прежние, Territories7, Vehicles8. Fleet/cargo/parts меняются только через `work.Realm.Vehicles`; runtime dictionaries содержат объекты/наблюдения/nonce и borrowed refs.

Настоящий `integration.patch` и `COMPOSE_BASELINES.json` подготовлены для source-overlay composer. Они не применялись к active. `prepare_patch.py` делает только собственные staged diff/pins по точным parent hashes; выполнение этого генератора не является тестом. Пять targets: S1Game, S1Dedicated, S3WorldServer, S3CommandsServer, S3EventsServer.

## 1. Prefab/content и запуск

Скопировать пять `.cs` из `source/` с их `.meta` в одноимённые active paths. `S4VehicleContent` — authored компонент корневого игрового объекта, **без генерации фиктивной машины**. Все совместимые client/dedicated получают один список prefab. До `Network.StartClient/StartServer` после `Network.AddNetworkPrefab(playerPrefab)` в `S1Game.Start`:

```csharp
var vehicleContent=GetComponent<S4VehicleContent>()
    ??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED");
vehicleContent.RegisterPrefabs(Network,S4VehicleSettings.Initial(Guid.Empty));
```

Здесь `Initial(Guid.Empty)` используется только как таблица моделей для prefab validation; этот объект не передаётся motor/миру/сохранению. `RestoreS4Vehicles` отдельно создаёт и валидирует immutable settings с настоящим `worldId` и authored станциями. Новый runtime content epoch/protocol необходимо выбрать при общей интеграции; ABI204 для S3 не менять.

В `S3WorldServer.RestoreS3World` **после** proposed `await RestoreS4Territories();`, **до** `s3Ready=true`:

```csharp
await RestoreS4Vehicles(game.GetComponent<S4VehicleContent>()
    ??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED"),
    game.GetComponent<S4SurfaceStreaming>()
    ??throw new InvalidOperationException("S4_VEHICLE_STREAMING_REQUIRED"));
```

`S4SurfaceStreaming` должен быть заранее Initialize с реальным world manifest и иметь загруженные collision scenes вокруг каждой world-машины и safe spawns. Pending residency — причина отложить boot, без fallback «весь мир готов». До StartServer создаются реальные kinematic hulls из prefabs, чтобы startup exit не выбрал место внутри кузова. Старые bindings сохраняются до BeginRuntime, все старые body fences и safe exits фиксируются одной транзакцией. Если>128 затронутых персонажей, boot fail-closed; см. PERSISTENCE_SEAM.

В `S1Dedicated.RestoreWorldAndStart` после успешного `game.Network.StartServer()`, до `InstallS3Messages()`/READY: `ActivateS4Vehicles();`. Это BindServer→server-owned Spawn→ServerBind; ownership водителю не передаётся. В `SimulateWorldFrame` сразу после proposed `SampleS4TerritoryBoundary();`: `StepS4VehicleRuntime();`.

## 2. Общая мировая транзакция

`S3WorldServer.S3Work`: добавить поле `public S4VehicleCommitPlan S4Vehicles;`. Это только in-flight план, не дополнительный durable snapshot.

В `LockS3Work`, после проверки `ids.Length`, перед созданием `new S3Work` и любым Busy/await: `CaptureS4VehiclesBeforeWork(ids);`.

В `RunS3Request`, после `resolved` и вычисления `affected`, перед `LockS3Work`: `PrepareS4VehicleRequest(resolved);`. В `S3CommandsServer.S3AffectedCharacters` после `yield return actor` добавить `foreach(var id in S4VehicleAffectedCharacters(actor,request))yield return id;`.

В `S3CommandsServer.ApplyS3Command`, после текущих admission/life/job checks и proposed `StageS4TerritoryBoundary(work)`, перед switch и другими правилами:

```csharp
if(ApplyS4VehicleIntent(work,action,args))return false;
```

`vehicle` использует уже существующий `s3-command` envelope/server/operation/replay/lane. `args` содержит только command/vehicle/item/part/work/subject/slot/station/seat/millilitres/rights/payment/restoreSlots. Actor/body/session/pose/speed/roll/длительность не принимаются. CompleteWork проверяет непрерывные server observations≤250мс, живой admission/body/tool, движение тела/машины, damage revision и lock revision; выбранный roll сохраняется в RAM по исходному Begin operation и не бросается повторно при retry. После рестарта BeginRuntime отменяет незавершённую работу, а не достраивает её по UTC.

В `CommitS3Work` перед `ApplyS3CompletionSpawnRights(work)` и подготовкой resource/history: `ValidateS4VehicleCommit(work);`. Он сначала закрывает territory boundary для seat/body changes, переносит реальные part UID на corpse, проверяет shared custody/дополнительный переносимый вес и лимит4MiB.

После durable ACK и строки `s3Realm=work.Realm;...`, **до** foreach с `AcceptSurvivor`/`SetServerState`: `CompleteS4VehicleCommit(work);`. В конце метода после обычных post-ACK projections: `await RefreshS4VehicleCorpsesAfterAck(work);`.

В `UnlockS3Work` после снятия Busy/обычных `Player.Project`, перед выходом:

```csharp
AbortS4VehicleWork(work);
ProjectS4VehicleSeatsAfterUnlock(work);
```

Это снимает временный freeze при отказе и выполняет post-ACK attachment синхронно после Busy. Если attach пока не готов, пешее движение заблокировано до projection/reconciliation. Обычный restore40 `moved || (actorSpawnSelection && !Avatar.Ready)` и CapsulePoseRestore не ослаблять. Успешный runtime exit вызывается перед обычным restore; отказ оставляет capsule отключённой, удерживает reservation и ставит новый durable safe-exit. Старый SeatAttachmentId не освобождает новую посадку.

## 3. Shared damage/death/events и replay

В proposed `S3EventsServer.CommitS3EventsAsync`, после существующих authoritative events, **до** `PrepareS3History(work,raw.Entities.Count)`:

```csharp
raw=PrepareS4VehicleEventCommit(work,raw);
```

Этот конкретный метод изменяет тот же work и только переформирует переданный immutable raw: перемещённые safe body coordinates обновляются также в **той же** corpse EntityWrite, а S4 part custody уходит в его UID. Не добавлять независимый CommitS3Work из damage callback и не сохранять отдельно Seats.

После `s3Realm=work.Realm;...` и подтверждённых versions, перед возвратом результата: `CompleteS4VehicleCommit(work);`. После существующего proposed `CompleteS4TerritoryCommit(work)` допустим только этот post-ACK runtime hook, не новая мутация realm. В `finally`, **до** `s3Lane.Release()` вызвать `AbortS4VehicleWork(work)`; для этого локальную `S3Work work=null` объявить до try, присваивание существующего `var work=new S3Work` заменить на `work=new S3Work`. `ProjectS4VehicleSeatsAfterUnlock` для event path вызывается после снятия caller Busy, если plan содержит VehicleIds; обычный damage release не создаёт новой посадки.

В `ReloadS3EventCommit`, после подтверждённой загрузки realm/character versions и присваивания `s3Realm`, перед return: `CompleteS4VehicleReload(result.Characters);`. Это только reconciliation подтверждённого исхода. Никакой readback до durable ACK не добавлен. Existing `RegisterDeathLocked` после event commit читает уже скорректированный corpse из штатного store.

В `S1Dedicated.Close` перед detach вызывается `MarkS4VehicleClosing(s)` — только runtime очередь, без pure mutation. В Approve добавлен fail-closed guard `s4VehicleBooting || !s4VehiclesActivated`; flags открываются лишь после всех Bind/Spawn и установки handlers. В `S1Dedicated.Close` не освобождать pure Seats вручную: authority revoke и SeatLost запрещают управление сразу; очередь сохраняет body-safe release через shared lane и занятое место остаётся недоступным для второго Enter до ACK. Это сохраняет существующее detached vulnerable body. В shared restore/respawn оставить узкий Avatar hook VehicleSeating; не редактировать основной Avatar/locomotion повторно.

## 4. Штатная остановка

В proposed `S1Dedicated.Shutdown` до `stopping=true` вызвать `PrepareS4VehicleShutdown();`. После `stopping=true;SampleS4TerritoryBoundary();s4SamplingStopped=true;`, **до** первой строки, вызывающей `Authority.Revoke/StopServerSimulation`:

```csharp
if(!await FlushS4VehiclesForShutdown())return;
```

Flush переносит passengers в безопасные места durable, затем Unbind motors. Если safe exit/commit недоступен, остановка остаётся pending; сохранения не стираются и capsule restore не форсируется. Резкий процессный crash использует boot path, а не этот helper. Тайминг shutdown с одновременной уже in-flight commit остаётся обязательным предметом T4 review.

## 5. Private view, controls и interest

В `RunS3Request` рядом с read-only `view` добавить отдельную ветку **после CurrentS3Admission**:

```csharp
if(action=="vehicle-cargo-view"){
    SendS3(actor,new JObject{["operation"]=operation.ToString("D"),
        ["type"]="vehicle-cargo",["detail"]=ProjectS4VehicleCargo(actor,S3Id(S3Args(request),"vehicle"))});return;
}
```

View повторяет server cargo rights, lock, distance, stopped/engine checks; UID cargo/parts отправляются только запрашивающему peer. Private control grant также идёт только актуальному seat0 driver. Публичный NGO объект содержит только существующие public motion/seats; session/body/rights/cargo/nonce в него не добавляются.

`s4-vehicle-control`: named message **ровно84байта**: uint32 format1, Guid vehicle, Guid runtimeEpoch, Guid controlGeneration (каждый Guid — два UInt64 из `.ToByteArray()`), UInt64 sequence, шесть float32 throttle/steer/brake/pitch/roll/collective. Все числа через `WriteValueSafe`; Guid words — тот же byte order, что ReadS4ControlGuid. Sender берётся из CustomMessagingManager callback. Motor повторяет live peer/body/seat0/lease, bounds, sequence, nonce и deadman. Новый client sender/клавиши и индикация grant пока не написаны.

Временная конкретная visibility policy: sameworld CurrentS3Admission, радиус400м или своё occupied seat; сначала показываются occupant shells, потом vehicle. Данные cargo/rights не broadcast. При объединении с `S4NetworkInterest` нужно зарегистрировать vehicle+occupied avatars как согласованную publication group и запретить параллельному avatar hide скрывать занятого пассажира. Текущий helper ничего не доказывает о500online и не заменяет будущий единый interest index.

## 6. Оставшиеся блокеры, не маскируемые готовностью исходников

- Нужны authored prefab для каждой реально выбранной категории: Rigidbody/convex hull, wheels/rotor/propeller, точные motor/replica seat+eye anchors, server content registry/stations/водные coverage, collision scenes и реальный initial fleet через `S4VehicleRules.RegisterWorldVehicle` в общем world-admin/content commit. Скрытого seed/покупки/реальных платежей нет.
- Авторитетное правило владельца: «техник с навыком ремонта» означает `S2Skills.Level(actor.Skills.RepairXp)>0`, вычисляется заново из настоящего state на start/complete и каждом continuity sample. Отдельная профессия/лицензия не добавляется. Конкретные пороги body40/engine60 и прочих узлов, мастерская/поле, tools/resources/rights остаются в `S4VehicleWorkRules`. Workshop continuity проверяет настоящий station/residency; для world-машины проверяет actual Rigidbody. Без world motor evacuation/station timers всё равно фиксируются через общую lane.
- Нужны cargo/work/garage меню, bounded client controls, sitting animation/FP fit, узлы/жидкости/инструменты в настоящей экономике, public wheel/rotor motion/VFX/audio, лицензии и происхождение контента. S4 part-loot UID уже переносится на corpse, но take/expiry/разделка corpse должны связать `TakeLootPart` и cleanup в том же store; не удалять только ссылку corpse с бесхозной деталью.
- Сохранения/масштаб: PERSISTENCE_SEAM. Full clone/4MiB global doc и boot128 не готовы для100000UID. Не повышать лимиты ради PASS.
- Никакой compilation, Unity import, gameplay или тест не выполнялся. Единые T4 должны проверить код выше, commit/ACK retry, restart/arrival40, late join/visibility, safe-exit races, fuel/collision/occupant death, global UID/money/parts и нагрузку. «Написано» не означает «собирается» или «проверено в игре».

## Последовательные SHA WorldIntegration

Перед каждым адресным hook сверить именно proposed SHA после immutable WorldIntegration patch; applied=false. Если исходник отличается, сначала заново согласовать этот файл с его writer.

| Target | Required proposed SHA256 |
|---|---|
| `apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Progress.cs` | `c06c17d109fccb5ac075b0f34c14bc1aed3d92f10a2b9c24a7d5195fa77faa43` |
| `apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3Society.cs` | `725d22e1f39dd4c03f3e7846b39a58345d7ff4fe8eb24b2700a052dd2a90cf91` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs` | `9f02bbcd1bc5f176b6298ff199f70e0248109130251432792177b5eaad118d3c` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S2SurvivalServer.cs` | `145035825d42b77ad88ac2e2e111ef7d66717880032ba224961ad214eed0076f` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S3CalendarServer.cs` | `49c16bac6d376b32ab843a8289425a09f117dfaabe558a9c2b5e0e04b36ab7a4` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S3CommandsServer.cs` | `196b72eaef3c9e7cceedd5c63ad483c1c6c636a43c0b204a02cb806e056f1472` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S3EventsServer.cs` | `53858485bee576d66cdf7c94e195dce4e3cbc1458d8046baedd4c3f2dd4e70e9` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S3ProjectionServer.cs` | `fb47b9338a102d579ec2eeb6abfacfa3073c4a94bb7eb9ec5475a98c9a27e2a5` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S3SpawnServer.cs` | `a44dd11f0447f42b72315764ff0f5e8be7a9f89ed7a5a98c4e0af882ec6f15ee` |
| `apps/unity/DevGame/Assets/DevGame/S1/Server/S3WorldServer.cs` | `28698cd055723fe50bd443b8d2fd351a10c6693c8193bcfe0dea9a5bd771b51d` |
