# S3/T3 — staged native COM/NAV и изоляция

Состояние: **написано, только STAGED; не скомпилировано и не запущено**. Active исходники, сцены, prefab, server/core/settings, stand, БД и процессы этим исполнителем не менялись. Единственный дополнительный communication файл разрешён root отдельным сообщением; независимый review остаётся у `s3_t3_review`.

Пакет содержит proposed `tools/s3/comms-isolation-route.py`, минимальные QA-only additions в `S3GameplayProbe.cs` и `S2Communication.cs`, полные before/after, SHA-manifest и `changes.patch`. Сохранён helper preimage `cf6e0e680995f957d32642ce3886b81a57e9325302a3cfe981aab24466738120`. Baseline Mac22 executable `5a300f43c3c7d8e8a295dc7434a856d6f0edd307f21726a558a56a53248b9689` **не содержит** новых hooks и будет отклонён до первой gameplay mutation.

## Область реального сценария

Только существующий `t3-r1`,50 synthetic accounts, common5280/world7977, NGO204, actors0/1/2/3. До групповых изменений проверяются реальные owner/publicId, living body, фактический отряд1↔2 с leader1, отсутствие группы у3 и реальные Audit rights у0/отсутствие у2. При требуемом admission selection используется только публичное `spawn-select continue` для живого тела с неизменными UID/деньгами. `S3SpawnServer.ApplyS3SpawnSelection` применяет kit только при `dead=true`; мёртвый actor отвергается до этого intent. Seed/reset/respawn/purchase/выдач денег нет.

Маршрут использует настоящие public S3 requests и `S2Communication.SendText`, не пишет gameplay state:

1. Leader1 определяет обычный ранг Publish64 и назначает2; фактический rank/rights readback, публикация от формирования и доставка outsider3 с реальным именем группы. После обычного отзыва Publish0 записывается свежий системный denial wire DTO. Notice не имеет operation/send-sequence, поэтому строгий request-bound отказ не объявляется PASS.
2. Настоящий Squad message наполняет cache2; свежий view ДО kick откладывает normal refresh на5с. После actual Kick operation ACK проверяется first cache2 без forced view: новый server group sequence, пустой stamp, нет Squad history, group=null, map.members/groupMarks пусты, максимум2с. Затем public SendText(Squad) должен отказать локально. Обычный invite не возвращает членство до explicit AcceptInvitation; новое membership stamp/GPS и реальная доставка восстанавливаются. Original rank2 возвращается обычным AssignRank. Новый QA rank остаётся с0 permissions (domain не имеет удаления ранга).
3. Анонимная публикация проверяется на ordinary2 по декодированному `s2.t.down` **до client scrub**, включая raw ID/callsign, reference и отсутствие непрочитанного trailer. Обычный2 получает свежий operation-bound отказ `admin-reveal`. Admin0 раскрывает отдельной командой, reference+unique reason присутствуют в audit projection, exact operation replay возвращает того же автора при неизменном revision и одном matching audit. Публичная audit projection не имеет id/operation; receipt связывается точным operation/replay, audit — reference/reason, выдуманных полей нет.
4. Client2 штатно завершает native/свою lease;1 отправляет PM его прежнему publicId. Свежий generic offline-saved notice сохраняется как unbound observation. Тот же2 reconnect; реальный PM delivery с устойчивым messageId, тем же sender ID/callsign и настоящий `s2.t.confirm` подтверждают доставку после offline. Admin0 получает отдельный fresh view ACK/audit; отсутствие этого PM в его last32 wire — лишь bounded observation, не универсальный privacy PASS.
5. COM-003 RequestContact1→3 и explicit AcceptContact3→1, обе projections. Выполняется при actual distance≤3м, либо после заданных root реальных waypoints. Существующие контакты не удаляются ради нового consent PASS. Без близости — честный not-executed gap.
6. Optional `physical-plan.storage`: оба actor реально подходят к указанной PersonalStorage точке. Actor3 сначала подтверждает работающий deposit/withdraw СВОЕГО UID; затем1 хранит свой leaf UID,3 получает operation-bound отказ его withdraw, fresh owner1 readback подтверждает сохранённые UID/quantity, затем1 штатно забирает тот же UID без duplicate в container. Без проверенного пути эта часть остаётся not-executed.

## Микрофон и наблюдение

`TextNative` добавляет только явный `--s3-comms-text-only` к тому же guarded NativeClient launcher IPC. В QA Development client этот флаг вместе с existing synthetic purpose/common/owner envelope включает bounded observation. В `Bind` выполняется отдельная ветка **до создания** S2Microphone: отсутствующий компонент не создаётся; предсуществующий выключается до Update. В самом `S2Microphone` нет Awake/OnEnable, единственный `Microphone.Start` находится в Update. Обычные запуски без флага и dedicated server неизменны. В headless `Application.isBatchMode` и до этих hooks первым действием Update делал return без захвата; в GUI без PTT захват возможен при `UserEnabled && Vox`.

Наблюдение не добавляет сетевые поля обычному клиенту и не раскрывает автора из server store. Записываются только уже доставленные этому клиенту DTO, last32 history/DTO/confirmed IDs, opaque membership stamp и local send sequence. Admission scope не сохраняется: только его длина и boolean совпадения с собственным scope. Anonymous проверка требует нулевой длины scope и пустых server/stamp/messageId; непрочитанный trailer запрещён. QA helper имеет отдельный `communication` intent с synthetic ASCII payload и явно помечает `server_ack=false`: local SendText return не превращается в серверное подтверждение.

## Что root должен сделать перед запуском

1. Передать **этот же** пакет текущему reviewer; runtime ещё не разрешён самому staged исполнителю. Проверить исходный drift: экономический writer во время подготовки поменял свой physical path; старый baseline сохранён в before, текущий dependency SHA — в manifest. Ни одна его правка не включена в patch.
2. В освобождённом active окне проверить все preimage и after SHA. Без `--apply` команда только читает:

```sh
cd /Users/vokinsilok/DevGame
python3 -B work/s3-t3-comms-isolation/staged/apply-staged.py
```

После source review конкретных трёх файлов root может применить пакет:

```sh
python3 -B work/s3-t3-comms-isolation/staged/apply-staged.py --apply
```

`ACTIVE_CHANGED_REBASE_REQUIRED` означает остановку: не копировать after поверх параллельной работы, а выполнить адресный merge/review и обновить manifest. Применение не запускает Unity/сервисы. Существующие `.meta` не меняются. Нового Unity asset нет.

3. Собрать новый Development native клиент с этими hooks, сохранить нормальный source/build manifest и новый executable SHA. При неизменном product source dedicated Linux9 может оставаться сервером; QA instrumentation удаляется `!UNITY_SERVER`. При отдельном product fix нужен coherent candidate по обычному root workflow. `manifest.json.runtime_sources` —15 source pins, **не свидетельство сборки**. Любой изменившийся dependency должен пройти адресный review; manifest нельзя слепо обновлять ради зелёной проверки.
4. Завершить экономический controller/native actors0..3 и подтвердить cleanup. Этот runner берёт **тот же** `.economic-route.lock`, GuardedNative отклоняет живую чужую lease и не вытесняет её. Root должен иметь уже работающий собственный stand; runner его не создаёт и не чинит.
5. Передать новый уникальный route-id; повтор того же ID отклоняется собственным private attempt marker. Задать путь и фактический SHA **нового** binary:

```sh
python3 -B tools/s3/comms-isolation-route.py \
  --run t3-r1 \
  --client /ABSOLUTE/PATH/TO/NEW/DevGameS3 \
  --client-sha256 NEW_64_LOWERCASE_HEX_SHA256 \
  --source-manifest work/s3-t3-comms-isolation/staged/manifest.json \
  --route-id comms-r1-attempt1 \
  --seconds 600 \
  --cache-seconds 2
```

При наличии проверенного offline geometry плана добавить `--physical-plan /ABSOLUTE/PATH/plan.json`. Формат: объект `contacts` и/или `storage`, в каждом ключи `"1"`, `"3"` — массивы `[x,z]` последовательных **реальных** move intents, максимум32 на actor; storage также содержит `"point":"storage-main"` либо фактическую другую разрешённую точку. Например `{"contacts":{"1":[],"3":[]}}` означает отсутствие движения и проверку нынешней близости, а не teleport. Готовых безопасных путей пакет не выдумывает; root получает их из уже идущей Editor geometry/path подготовки.

## Ограничения, требующие product решения

**NAV-002:** source inspection указывает возможный stale map cache. `CommitS3Work` вызывает `SyncS3CommunicationMemberships`; `S2Communication.ReceiveGroupState` чистит chat history/stamp. `S3Hud.Receive` меняет map/group по `s3-result`, nextView=+5с; kick response идёт инициатору, отдельного push target map в прочитанном пути нет. Это **гипотеза до runtime**, новый helper её не чинит и2с окно не расширяется до refresh5с ради PASS. На fail сценарий останавливается; остаточное членство/rank/UID указаны в summary для normal owner recovery, reset запрещён.

**COM-003:** в просмотренных `S2Hud` nearby interaction, `S1Player`/ProfileRpc, `S2Action`, S2 communication, `S3CommandsServer`/`S3Hud` нет пути «показать свои документы». `S3SocietyRules.ShowDocuments(state,characters,actor,target,settings)` в runtime/S3Society.cs:345 означает conscious viewer=actor, owner=target, eligibility обоих, distance≤3м и возвращает owner publicId/callsign/biography. Owner intent/consent метод не проверяет. Это возможная недореализованная COM-003, переданная root, а не просто недоступный тест. Минимальный proposed product путь: явная nearby UI кнопка владельца → owner intent с recipient → dedicated проверяет обе admissions/мир/близость и передаёт лишь собственные добровольные RP-поля конкретному получателю плюс operation ACK владельцу. Не подключать этот domain метод как произвольное чтение чужой biography. Product API пакет не меняет.

**Foreign world:** `S3Hud.Request` всегда ставит свой server; `S3WorldServer.InstallS3Messages` молча возвращается на foreign server до RunS3Request. Нынешний транспорт не даёт явного server rejection receipt. Foreign view не отправляется и timeout не превращается в PASS; root решит, нужна ли узкая server-side rejected-envelope наблюдаемость.

**Не покрыто:** strict notice→send operation binding, универсальное PM administration privacy, full documents/callsign propagation, faction channel, unconscious/dead/disconnect NAV matrix кроме PM reconnect, anomaly discovery,50active/load/soak, Windows. Summary всегда `full_com_nav_verified=false` и `full_t3_complete=false`; exit0 означает только окончание поддержанного ограниченного пути с сохранёнными gaps.

## Evidence, остановка и проведённые проверки

Runner ограничен180..900с (35с резерв cleanup),256 command/клиент, отдельными command≤30с и ожиданиями5/10с. Не более4chat/10.5с на sender, spam лимит продукта не меняется. Private evidence directory0700/files0600; last32 IPC steps/клиент, last128 s3 owner replies с точным actor/owner/action/args/operation/readback/SHA, last128 observations, source before/after SHA и executable SHA. Полные логи/credentials в отчёт не печатаются. SIGTERM/SIGINT завершают только собственные процессы и leases, никакого kill чужих процессов. На частичном fail gameplay изменения не откатываются: `residual_state` описывает необходимый обычный recovery. Контакт по согласию и QA rank0 остаются явно в `retained_changes`.

Здесь выполнены только Python AST, безопасный `--help` и source inspection. `apply-staged.py` проверен без `--apply`. **Не запускались** runtime/tests/Unity/компиляция/apps/native/сеть/БД/сервисы; игровой PASS отсутствует.
