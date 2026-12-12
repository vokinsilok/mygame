# T4 E09 / frame-fairness75 — RELEASED source proposal

Writer освобождён. Один target `S1/Server/S4WorldHostServer.cs`, один narrow hunk в finally RunS4WorldTick; existing meta/header/SafeS3BootCode catch сохранены. Active, Editor, стенд, DB, сцены не писались/не запускались. До actual retest это source counterexample/fix, не доказанный runtime trace и не T4 PASS.

## Достижимое starvation

Строки до patch, пути от `apps/unity/DevGame/Assets/DevGame/`:

- `S1Dedicated.SimulateWorldFrame:336` вызывает RequestS4FrameCut **до** ordinary work. `S4FrameSchedulingServer:15–18` ставит requested, когда наступил s4NextWorldStep и есть живое simulated body.
- `S4WorldHostServer:171` при requested устанавливает следующий deadline = **sampled start +.025с**. Frame держит requested/pending/cut во время asyncPG и после нормального ACK освобождает flags/Busy/cut/lane (`S4DurableWorldFramesServer:236–258`), но не переносит cadence.
- Контрпример: началоt=0, deadline=.025; frame заканчиваетсяt=.080. Следующий Updatet=.10 сначала снова ставит requested. Гейты `SimulateWorldFrame:338,366,368` опять закрыты. Повторяющиеся frames по80мс способны бесконечно вытеснять ordinary population/S3/projectiles/vehicle steps при вполне здоровых network ticks/CPU/свободном lane между tasks.
- `S4PopulationHostServer:137–155`: population anchor двигается только исполненным ordinary population step. Пока cut непрерывно requested, step не вызывается; после снятия последнего simulated body при disconnect он наконец получает шанс, но elapsed уже>10 и штатно даёт **S4_POPULATION_MONOTONIC_BACKLOG**. Disconnect может обнаружить накопленный backlog, не быть причиной паузы процесса.

Actual bounded evidence: log `work/s3-t3-stand/stands/t4-world-migration-r1/logs/20261122-072102-a6b490d7-2-s4-world.log:527` содержит именно этот hold. Метрики517/522: elapsed167.64/169.65,1session/1body, p99frame29.75/29.67мс, CPU1.28мс, network maxgap50.34/45.00мс, lane idle/queue0. Они согласуются с source starvation, но не содержат sequence всех cut transitions. Сведения Root о native-767cb7… owner ready/25с continue timeout/cleanup сохранены как факты прогона, не доказательство точного исполнения counterexample.

## Исправление и неизменённые guards

После RunS4WorldTick и существующего cleanup/release:

```csharp
if(!stopping&&!s4WorldFailed&&!s4FrameQuarantined&&!s4FrameRequested&&!s4FramePending)
    s4NextWorldStep=Time.realtimeSinceStartupAsDouble+1;
```

Нормальный интервал1с отсчитывается **от завершения**, когда frame действительно завершён/до-seal отменён и очистил flags. Следующие Update получают реальное окно ordinary работы; StepS4WorldHost в этом окне не захватывает worldGate раньше population. Нового worker/таймера/очереди/семафора нет. Main-thread finally не имеет await между release, проверкой и deadline.

Когда frame только ждёт Busy/combat/offline lock и возвращается с **requested=true**, либо есть pending, новый код не меняет deadline: прежний быстрый .025 retry и первоначальный s4FrameBegan сохраняются. Quarantine/stopping/ошибка мира также запрещают перенос. Pre-seal abort74/нормальный finalized cleanup уже снимают flags в existing finally — получают fair interval; Frame21e6… не пишется. Empty-world completion получает тот же обычный1с интервал, без invent session/coordinator.

| Исход RunS4DurableWorldFrame | Состояние на finally WorldHost | Cadence |
| --- | --- | --- |
| Busy/combat/stock lock до lane/cut | requested=true | Прежний быстрый retry .025; began/deadline не обновляются |
| In-flight seal/UNKNOWN или quarantine | pending/requested/quarantine остаётся | Нового ordinary окна нет; прежний hold/recovery |
| Pre-seal abort, включая поздний Busy после lane и disconnect74 | Existing finally очистил flags/cut/owners/lane | Полный1с ordinary window после cleanup |
| Finalized ACK + успешный cleanup | flagsfalse, мир здоров | Полный1с ordinary window после cleanup |
| Empty-world completion | flagsfalse | Обычный1с после completion; clock/coordinator прежние |

Startup recovery старого Pending не вызывает этот finally и выполняется до обычного host scheduling; его сохранённые requests/cursor/versions здесь не меняются.

**Меняется только scheduler deadline s4NextWorldStep.** Игровые s4ClockAnchor/s4PopulationAnchor/working clock и elapsed не clamp/reset/advance. Monotonic>10, frame deadline10, request lifetime, body/space/admission fences, seal/immutable UNKNOWN/retry/receipts/pureACK и restart recovery прежнего Pending не изменяются. Сначала existing cleanup, потом cadence; при оставшемся UNKNOWN flags/quarantine не дают создать окно продолжения. Чрезмерно долгий реальный I/O по-прежнему может исчерпать10с budget; новый интервал не маскирует такую перегрузку.

## Guards и адресный retest Root

Exact active соответствует selected frozen74 pins: WorldHostca45fa46… / Frame21e6be3d… / Scheduling03279f92…. `preimages/DEPENDENCIES.json` закрепляет источник candidate-74/source-pins.json (26324/source34d4c453…) и прочитанные зависимости; PINS — before/after/meta/patch SHA. Root SafeS3BootCode+bounded stack и прежняя E08 recheck остаются дословно. Здесь проверены только hashes/единственный hunk/неизменённый остальной source; компиляции/тестов нет.

Root предпочёл первую проверку на **same-source pair75 (ARM58+Mac75)** до Win51/full QA19. Для ответа о совместимости: focused **server75 + unchanged Mac74** технически допустим для адресного E09 сравнения: меняется private scheduler в assembly DevGame.S1.Server (`UNITY_SERVER || UNITY_EDITOR`); Version=s4.0.0-dev/protocol205, RPC/DTO/NetworkHash/content/scene/runtime manifest не меняются. Root runner должен явно закрепить actual server75 source/build hash и frozen client74/content/protocol, обычные auth/admission/catalog guards сохранить. Это частичный retest, **не coherent triple75/новый QA/game PASS**. Runner этот пакет не создаёт.

Назначенный Root bounded маршрут, max1client: ordinary admission→Continue→16с online→world-content-view→snapshot/capture→normal exit→idle world→reconnect. Новых probes/инструментов этот пакет не содержит. Нужны progress, а не только Ready/pongs: continue получает настоящий результат без25с timeout; между cut растут ordinary S3/Survival metrics и population working clock; world/body durable clock продолжает штатно фиксироваться, lane/Busy/cut/gate освобождаются. Если проверяется Fire, owner Shots ACK один не доказывает движение/попадание projectile — требуется фактический runtime эффект обычного выстрела. Не менять anchors/AI/Ready ради этого. После exit/reconnect мир остаётся READY без POPULATION_MONOTONIC_BACKLOG/WORLD_HOST_HOLD, сохраняются тот же body/UID/money/once и coordinator; сравнивать с актуальным post-native74 baseline, ничего не откатывать. Actual backlog/phase sequence, сохранность и полная согласованная тройка остаются за Root.
