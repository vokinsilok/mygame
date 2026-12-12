# Typed world readback: существующий Fixture, ограниченный wrapper

**Написано SOURCE ONLY.** Не выполнялись SQL, CLI/helper/import, compile, tests или services; actual bindings и namespace не создавались. Root выполняет actual после review. Этот пакет не даёт durable/T3/50capacity/8h PASS и не повторяет Common API14/14.

`capture_typed_world.py` запускает ровно один закреплённый Fixture с action `inspect-world`. В `tests/s3/ScenarioFixture/Program.cs:208–228` эта ветка читает семь документов и возвращается **до** `--population`/seed path. Environment содержит две собственные loopback DB connection strings с startup `default_transaction_read_only=on`, `statement_timeout=5000`, connection timeout3s, command timeout5s, pooling=false. Env/пароли, stderr и raw argv не выводятся. Других CLI actions и произвольных дополнительных args нет.

## Существующий binary/source contract

Cache13 уже имеет Root compile proof `4dc96ef7…`: Fixture `debaf6f2…`, Npgsql `e2bcafe1…`, Newtonsoft `7292d3eb…`. Все13 exact file pins и адресные source pins проверяются до и после. Wrapper ничего не ищет по latest и не достраивает кэш. В этом кэше нет собственного `ScenarioFixture.runtimeconfig.json`, поэтому invocation фиксирован:

```text
<explicit pinned dotnet> exec
  --runtimeconfig <explicit cache_root>/FreshBaselineDecoder.runtimeconfig.json
  --depsfile <explicit cache_root>/FreshBaselineDecoder.deps.json
  <explicit cache_root>/ScenarioFixture.dll inspect-world
```

Existing deps содержит ScenarioFixture/Npgsql. Main вызывается у **ScenarioFixture.dll**, не FreshBaselineDecoder.dll. Переиспользование runtimeconfig/deps принято Root как source approach; этот конкретный invocation до первого Root actual остаётся непроверенным. В packet не заявлены новый build или запуск. Старый SceneFixed Fixture `d31f79de…` с11files имеет отдельный proof, но автоматически не выбирается: тут сохраняется тот же Fixture SHA, что у decoder50/metadata sidecar.

Source association сохранена через current Fixture source `669a9953…`, original immutable association в `fixture-scene-fix-staged/manifest-source.json`, decoder compile proof и точные production source pins. Это существующие локальные proofs, а не новая воспроизведённая сборка. Changed source/cache — отказ; менять expected hashes для получения успеха нельзя.

## Явный Root binding и запуск после review

Root создаёт NEW0600 config непосредственно в собственном `work/s3-t3-stand/stands/<run>/private/` (сама private0700). Только существующие `t3-load-meshy-r1` или отдельный `t3-soak-meshy-r1`, exact run_id/server/foreignServer, config purpose/root/ready и собственные DB/role `s3qa_<runid>_{common,world}` на127.0.0.1:55432. Default world запрещён. Пароли берутся из pinned existing namespace config, новые не создаются. Fixture сам проверяет marker purpose/run/server/kind/current_database/current_user для обеих DB; wrapper не добавляет SQL и не импортирует isolated-world.py.

Обязательные поля Root config:

| Поле | Значение/тип |
| --- | --- |
| purpose | `ROOT_TYPED_WORLD_READBACK_V1` |
| source_review_accepted | `true` после независимого source review |
| run, expected_run_id, expected_server | Exact собственная существующая namespace identity |
| cache_root | Explicit absolute existing13cache path из compile proof |
| namespace_config, quiescence, population, after_decoder | `{path:absolute, sha256:exact64hex}` |
| metadata_config, metadata_private, metadata_assessment | Та же форма refs на existing postload metadata run |
| wrapper_source, wrapper_manifest | Refs на эти неизменные файлы пакета |
| dotnet, compile_proof | Refs на actual dotnet executable и существующий13cache proof |

Placeholder config здесь намеренно не создаётся. Root CLI contract: `python3 <this wrapper> --execute-owned-readonly <NEW private Root config path> <exact config SHA256>`. Никаких дефолтных actual namespaces/refs/autoexecute.

`quiescence` — pinned Root witness с exact `run_id`, `server_id` и true `world_stopped`, `common_stopped`, `native_cleanup_complete`, `resource_collectors_final`. Wrapper не опрашивает сервисы/OS и не превращает witness в независимое наблюдение. До actual Root отдельно подтверждает, что world/common больше не пишут. Нельзя запускать capture при продолжающемся gameplay/publication. Изменение любого input/witness/source/cache до postcheck — отказ.

## Связь typed7 ↔ metadata sidecar ↔ production decoded50

Переиспользуется **неизменный** `postload-durable-audit-staged/capture_postload_metadata.py` `77e0f5f8…` (SQL `1d1c52cf…`). Exact metadata config связывает namespace/quiescence/population/after_decoder refs; ASSESSMENT связывает config SHA и metadata SHA. Проверяются actual metadata RO/RR marker,50character IDs/versions/format6/stateSHA и seven canonical document records. Для **каждого** actual Fixture doc проверяются persisted/foreign missing, EntityId/Kind/Version/FormatVersion/payloadSHA/typed ServerId против того же metadata capture. Progress typed object дополнительно exact сравнивается с `after_decoder.whole_typed_progress` и его payloadSHA/version.

Existing Fixture `Decode` вызывает:

| Документ | Существующая проверка |
| --- | --- |
| economy | `S3EconomyState.Validate()` |
| auction | `S3AuctionState.Validate()` |
| society | `S3SocietyRules.Validate()` |
| storage | `S3StorageRules.Validate()` |
| progress | `S3ProgressRules.ValidateForPersistence()` |
| administration | Existing Fixture checks ServerId, nonnull Values/Roles/RecentAudit; **не полный domain validator** |
| spawn | `S3SpawnRules.Validate(state, CreateDefaultSettings(server))` |

Персонажи повторно не декодируются: используются existing pinned output decoder `4b9260ce…`/Fixture `debaf6…`, совпавший с actual metadata SHA/version50. Это inherited production validation, не новый binary codec. Полный typed stdout сохраняется, не редуцируется до invented fields. Envelope Fixture исторически всегда содержит `synthetic_initial_state=true`; wrapper не использует это поле как доказательство fresh state или успешного gameplay.

Семь readings Fixture используют разные соединения, не одну общую RR transaction. Startup RO/statement limits заданы wrapper, но Fixture не выводит SHOW этих settings. Отчёт честно различает **requested startup settings** и уже доказанный metadata RO/RR. Quiesce и exact hashes/versions связывают capture с frozen metadata; нет заявления об одном transaction snapshot всех Fixture reads.

## Физические UID без второй схемы/codec

Адресная Python projection читает только `after_decoder.characters[].items[].Id`, typed `storage.Containers[].Items[].Id` и `auction.Lots[].Item.Items[].Id` для nonnull Item. Считаются **все** storage containers, включая personal/group. Auction Active/Pending Item — текущая физическая custody, включая ожидающую выдачу получателю; терминальные Issued/Deleted имеют null Item по existing validator. В current typed7 нет отдельного mail inventory. Money escrow/PendingCredits, NPC aggregate stock, progress reward definitions и provenance ItemId — ссылки/права/шаблоны, не дополнительные физические копии.

Отчёт содержит фактические counts по трём domains, distinct count, число повторных occurrences и SHA256 отсортированного canonical UID set (UTF8, один UID+LF, завершающий LF). Повтор внутри/между domains даёт exit2; typed output и finding сохраняются. UID/Origin не печатаются и не выгружаются вторым отдельным списком. Tool limit131072occurrences, character64 каждый уже соответствует existing decoder bound; overflow — unavailable/refusal без усечения.

**200/2200 не подставляются.** Count именно текущего universe зависит от выбранного baseline, Food/Water removal, minted purchases и storage/custody. Старые13/Origin/floatbits и законное consumption проверяет existing sidecar; этот wrapper не объявляет count-conservation только из совпадения чисел. Сверка `before + mints − consumed` и полнота custody scope остаются Root review artifacts. Corpse/ground/другие world entities вне этих7 и исторические custody archives здесь не просмотрены; это scoped cross-domain uniqueness, не доказательство всей истории мира. Для intended driver без соответствующих действий Root отдельно подтверждает профиль/исходную пустоту иных custody domains.

## Время, evidence и отказ

Statement5000ms, connection3s, command5s. Один own process: work budget13s + до2s terminate/kill/reap (≤15s budget), общий work58s + own cleanup reserve2s (≤60s budget). Пределы — source budgets для cooperative OS/process APIs, не hardware real-time guarantee. Глобальный Unix SIGALRM закрывает долгие file/hash/JSON phases. Cleanup только собственного unreaped Popen child; нет PID searches, signals чужим процессам, broadkill или background work.

NEW0700 directory `private/typed-world-readback-<UUID>/` содержит NEW0600 `typed-world-private.json` до14MiB и `ASSESSMENT.json` до2MiB, суммарно≤16MiB.14MiB — **tool cap**, не обещание, что любой production-valid seven-state всегда влезет: семь documents + Newtonsoft typed pretty output имеют переменный размер/escaping/indentation, а реальные текущие семь sizes здесь не снимались. Root может заранее оценить `metadata.documents[].payload_bytes`; payload sum не доказывает размер pretty output. Overflow отказывается, ничего не truncate для зачёта; ограниченный incomplete prefix сохраняется privately как failure evidence. При раннем отказе до output creation печатается только safe code. Нет raw error message/env/connection strings.

Exit0 означает завершённый typed7↔metadata match и отсутствие повторов в указанном UID scope; это **не PASS нагрузки/durability**. Exit2 — complete capture с UID duplicates. Exit1 — source/config/pins/limits/process/typed linkage refused. Неудачные evidence/DB не удаляются, defaults/seed/retry/repair отсутствуют. Старые metadata packet/source и actual bindings не меняются.

## Один возможный receipt CLI: предложение Root, исходник не создан

Уже есть public `Task<WorldTransactionResult> PostgreSqlCharacterStore.LoadWorldOperationAsync(Guid serverId, Guid operationId, CancellationToken token)` в `packages/com.devgame.world/Runtime/Server/PostgreSqlWorldTransactions.cs:137`. Метод делает только SELECT primary `character_id,result,world_receipt WHERE server_id=@server AND operation_id=@op`; missing→null, legacy single-character commit с null world_receipt→ошибка, затем private canonical `DecodeReceipt(...,replayed:true)`. Этот путь **не вызывает commit/upsert**, но сам класс store обладает write methods: будущий CLI должен вызывать только этот public load и защищаться server-enforced startup RO. CancellationToken передаётся Open/ExecuteReader/Read.

Typed return: `ActorCharacterId`, `Characters` и `Entities` как `{Id,Version}`, defensive-copy `Result` bytes, `Replayed`. DecodeReceipt проверяет binary format1, bounds1..MaximumCharacters/0..MaximumEntities, actor membership, exactEOF. Это reuseproduction без hand-written BinaryReader. Дополнительные semantic checks distinct IDs/positive versions/namespace/expected participants нужны caller: наличие typed return само по себе их не обещает.

Предлагается **один маленький C# CLI**, только после решения Root: references на exact cached ScenarioFixture/Npgsql/Newtonsoft, без product edit/second codec, без build/restore on execution. stdin NEW0600 pinned target manifest (≤128 exact operation IDs, duplicates reject; никакого all-history dump/auto discovery), env own world connection c startup RO/stmt5000/command5s, actual own isolation marker check; CancellationToken work13s + wrapper own reap2s, whole60s/evidence≤16MiB. Для каждого target — только LoadWorldOperationAsync, output private typed participants/versions + SHA256(Result), result length и missing/legacy classification. Public report — counts/status/input/output/source/deps SHA, без IDs/bytes/credentials. Count/size/timeout exceeded — incomplete, без обрезания и retry-for-PASS. Source/deps pins в manifest этого packet уже включают public method/types и имеющиеся13cache deps; Root до compile должен закрепить CLI source/project/build proof и этот конкретный compiled entrypoint. Существующий Fixture CLI не экспонирует этот method, готового executable action receipt probe в исследованном packet нет.

**Ответ на вопрос о полном proof mutations:** этот метод позволяет structural proof только заданных receipts и сверку их actor/participants/positive versions≤current AFTER versions. Receipt не содержит character state/entity payload hashes, before state или полный action intent. Более ранние receipt versions законно меньше AFTER; equality допустима лишь для отдельно доказанного last-writer данного record. Поэтому одним этим методом нельзя проверить все decoded state mutations against AFTER payloadSHA, восстановить полный business journal или доказать историческую causality. Actual AFTER hashes берутся metadata/typed captures; полнота набора операций, commit chain/last-writer и semantic expectations требуют отдельных явных evidence. Старые processed IDs могут быть derived progress IDs или лежать в validated history archive: их нельзя blindly передать как primary root operation IDs. Текущий metadata sidecar уже делает адресную lineage; его нельзя заменить all-cache→primary assertion.
