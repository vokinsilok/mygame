# Postload durable audit — план и ограниченный metadata sidecar

**SOURCE ONLY, не PASS.** Здесь нет SQL/runtime/tests/compile, новых namespace/bindings и правок production/старых readers. Common API14/14 и review907 не повторяются. Пакет предназначен для будущих фактических50/600 и отдельного50connected mixed-rest8h.

## Переиспользуемые contracts

- Driver V9 `d481b8d3…`: успешные ACK/action counts, fees, purchases, supply aggregates, storage returns,100pinned cleanup snapshots. Обычная deque8 удаляет старые step files: это **не полный business journal**.
- Fresh RO reader `9087e429…`: обе собственные DB, marker/role, RO/RR, stmt5s/process15s/whole60s, whole50 character bytes + progress, common generations/leases/snapshot metadata. Применим и после нагрузки: не требует gen0/seed1. Исходник не меняется.
- Fresh offline decoder `4b9260ce…`, existing13cache compile proof `4dc96ef7…`, decoder DLL `ebf4a735…`/Fixture `debaf6f2…`: production `ExpeditionState.Decode/Validate`, whole50, все typed items/Origin/floatbits/skills/XP и whole progress. Перед actual Root заново связывает exact input/output/cache pins; cache build proof не является выполнением decode. Существуют caps2MiB input/output,16KiB character,1MiB progress,64items/actor и30s: превышение означает tool-unavailable, не потерю данных и не разрешение truncate.
- В текущем `ScenarioFixture/Program.cs` нет `LoadReadback`: CLI actions — seed/inspect/inspect-world/self-check/calendar. **Не писать второй codec.** Existing `inspect-world` читает7документов и вызывает их production validators, выводит versions/payload SHA/typed_state. Его Root может использовать с pinned cache/source proof и bounded wrapper после quiesce; этот package его не запускает.

V9 — source basis именно activity/business accounting. Будущий V10 с исправлением capture clock/Hz допускается только через exact Root driver refs и отдельный reviewed equivalence proof, что эти activity/counter meanings не изменились. Новые failed50, NGO clock regression и collectors после sleep не получают credit этим планом. Старые reader/decoder остаются неизменными.

## Маршрут Root

1. До retake зафиксировать именно текущий production-decoded baseline50 и sealed population SHA; никаких reset/refund/reseed. Сохранить raw decoder input с DB `world_capture.captured_at`: это cutline для новых commit metadata. Для cutline перед baseline и после нагрузки нужен stopped/quiescent world; не использовать timestamp live capture как доказательство отсутствия параллельных commits.
2. После whole outcome дождаться штатного cleanup всех50native/leases и финалов всех resource collectors. Сохранить summary, counters и закреплённые100snapshot refs; после eight-hour tail actual coverage оценивается отдельно. Root останавливает только свои world/common и фиксирует PID/start/exit/source audit. Никакой принудительной позиции, лечения, компенсации еды/денег, удаления once/FAIL.
3. Root выполняет существующий fresh reader с exact `--run`, expected run/server, population SHA. Common proof:50identities, leases stopped/expired, без предположения generation0. Затем существующий decoder CLI8 по exact13cache + raw input; вывод NEW0600, не печатать wholetyped. До/после namespace и population должны совпасть.
4. Root подготавливает explicit config для нового metadata sidecar и запускает его только после source review. Sidecar делает один owned world RO/RR query, затем сверяет актуальные state SHA/version/format50 и progress SHA с after decoder: snapshot mismatch не лечится и не маскируется.
5. Для полной world UID conservation получить typed7 через **existing production `inspect-world` contract**. Root wrapper должен обеспечить own-role/marker, connection options `default_transaction_read_only=on`, statement5s, process≤15s, bounded stdout/no raw dump; на frozen world версии/payload SHA7 должны совпасть с metadata sidecar. Сам current Fixture не объявляет один общий RO/RR transaction: его `readonly_inspection=true` не выдавать за SQL proof. Если такой verified invocation/cache contract недоступен, оставить global storage/auction UID proof **не проверено**; новый6doc decoder без отдельного поручения не писать.
6. Тот же independent review сопоставляет typed50, typed7, summary/retained ACKs, metadata and resource windows. Exit0 означает только совпадение ограниченных comparisons/наличие minimum new primary; при расхождении или отсутствии non-vacuous new primary helper сохраняет assessment и выходит2. Ни один exit code не заменяет durable/T3/50capacity/8h/owner acceptance.

При whole FAIL всё равно сохранить/снять existing RO+production decode50 после безопасного cleanup. Точный summary-derived business balance **не кредитовать**: commit мог состояться при потерянном ACK. Новый sidecar намеренно отказывается от exact expectations на FAIL; это не препятствует обычному диагностическому capture9087.

## Деньги, XP, предметы

Для complete50 источник переводит ровно1 от actor i к ordinal `(i+1)%50`; measured bank действует только при полном live50. Counts учитывают один successful logical request, retry использует тот же operation. `fees` и `purchases` — суммы фактических подтверждённых quote totals; это численные totals, а не количество покупок. Sidecar требует finite exact integers, не округляет.

`wallet_after[i] = wallet_before[i] − fees[i] − purchases[i] − bank_success_count[i] + bank_success_count[(i−1)%50]`.

Глобально ring principals сокращаются, остаются fees/purchases; это тот же conservation contract driver1194–1198, дополненный per-actor входящим переводом. Сторонние quest/auction/admin/trade actions требуют нового expectation plan; source-sidecar их не допускает. ACK fee/price не пересчитывается по нынешней цене NPC. Потраченные через treasury деньги не подменяются wallet расходом: такой случай требует отдельного business proof; complete driver уже проверяет aggregate cash и не должен скрывать это расхождение.

Для предусмотренных600s и свежего8h с достаточными исходными20Food/8Water ожидаются purchases0. В rest-profile missing supplies вообще приводит к FAIL, не refill. Это expectation по фактическому baseline и canonical consumption, не жёсткая подстановка0: реальные ненулевые summary counts/totals сохраняются и требуют отдельного receipt/causality review, а не удаления новых UID или «возврата денег».

Успешная positive-turnover shop trade создаёт authoritative event: +5general/+5Trading, с canonical caps2,401,000/500,000. Food/Water Use XP не даёт, bank/storage/rest/played time в данном driver XP не начисляют. Sidecar использует новые trade-event receipts, связанные с primary commit и DB cutline, а не blindly `5×expenses`: сравнивает реальные event counts/turnover с summary shop-buy count/expenses. Complete quest rewards и другие XP paths не угадываются.

PlayedSeconds delta выводится отдельно и не должен уменьшаться; минимум полного600/28800s требует сопоставления canonical played-time batching/flush и actual connected timeline, а не одного нового primary. Поле primary `result.intent` — hash исходного request, не строка action: из него нельзя восстановить business journal или бездоказательно классифицировать операции.

Items сравниваются как **целые typed dictionaries**, включая Origin и H/M/Charge singlebits; клиентское `charge` для воды отражает WaterMl и не заменяет binary ChargeSeconds.

- Food: `Quantity_before − Σexpected_food_units`; UID исчезает только при0. Для seeded supplies это20отдельных UID×quantity1, не один stack20.
- Water: `WaterMl_before − Σexpected_water_ml`, quantity=`ceil(remainingMl/1000)`; при0 `DrinkS2` удаляет UID. Portion≤250ml, последние неполные portions допустимы. Before-existing UID должен совпасть с ACK first_preQuantity/first_preWaterMl.
- Hands: только canonical swap Storage0↔Hands9 при фактических Hands actions; новый Hands — последний supply UID, старый Hands может вернуться вStorage. Weapon1 не является Storage. Остальные old fields/Origin/floatbits сохраняются; неизвестные изменения — finding, не «естественно допустимо».
- Важное уточнение: NPC purchase Origin в актуальном `S3Economy.Template` — literal `"npc"`, **не operation tuple**. Нельзя извлечь операцию из Origin. UID Food/Water quantity1 выводится production recipe `DeterministicId(operation,"s3-npc:Food:0"|"s3-npc:Water:0")`; matching new trade event→primary metadata и actor дают bounded causality. Source helper не парсит выдуманный Origin4. Полностью съеденный новый UID связывается также через summary ACK key. Полнота initial/default fields купленного предмета и production receipt structure остаются review, а не codec-копией в Python.
- Sidecar проверяет обе standing0/fullXYZ±.08 закреплённые snapshots каждого actor, own namespace/path/hash/sequence и final native cleanup. Для14storage roles требуется completed first return в deadline и согласованные deposit/withdraw/roundtrip counters. `storage_pending=true` после cutoff сам по себе не FAIL: очередь может оставаться без нового grant. Durable material UID/quantity/Origin проверяется в typed50; отсутствие копии в personal storage/auction требует typed7, не одного client ACK.

Для существующего Fixture inspect-world CLI — `dotnet <pinned ScenarioFixture.dll> inspect-world`; run/server/foreign UUID, QA purpose и две собственные connection strings приходят только через memory/env (`DEVGAME_S3_QA_RUN_ID`, `DEVGAME_S3_QA_SERVER_ID`, `DEVGAME_S3_QA_FOREIGN_SERVER_ID`, `DEVGAME_SERVER_ID`, `DEVGAME_WORLD_ID`, `DEVGAME_S3_QA_PURPOSE`, `DEVGAME_PLATFORM_DB`, `DEVGAME_WORLD_DATABASE`). Env/IDs/raw typed output в чат не печатать. Source action не пишет seed: ранний inspect-world return стоит до чтения population/seed branch. Root обязан подтвердить фактический compiled CLI/source contract; один DLL hash не доказывает его invocation или RO startup settings.

## ProcessedOperations и history

Это HashSet membership, не sequence/prefix и не hard4096 validation. Production history пытается оставить4096cache IDs, но budget32writes и другие history kinds могут временно ограничивать prune. Before cache8192, union probes16384, matched history16384 и trade metadata8192 — **tool caps**, не production maxima. +1sentinel выявляет превышение; никакое truncation не получает credit. History query фильтруется только old IDs, отсутствующими в after cache. При empty old set archive scan выключен; весь history/ledger не выгружается. Даже большая world history допустима, если targeted capture успевает в5s и укладывается в bounds; иначе tool-unavailable и отдельный план Root.

Old ID сохраняется в current cache **или** valid `s3-history-operations.rows` с root primary lineage. Envelope `operation` — work transaction UUID, не архивируемый row UUID. Проверяются format/server/kind/rows shape, canonical nonzero UUIDs/uniqueness, entity lineage `DeterministicId(workOperation,"s3-history:operations:index")`, index0..31, immutable history version1/format1, root primary actor/version/fingerprint length/world_receipt presence.

Есть derived IDs: shop event work operation O добавляет в progress **D(O,"progress")**. Для такого ID прямой primary PK O′ отсутствует штатно. Sidecar связывает его через validated trade `s3-event-receipt` entity D(O,"s3-event-receipt"), EventId/Actor/Skill/Kind и root primary O; не reverse-угадывает hash. SQL target-filter сравнивает first16SHA256 bytes с wanted UUID bytes_le — буквальная metadata-проекция прочитанной `S1InventoryCatalog.DeterministicId`, не новый gameplay decoder. Другие неизвестные derived paths не принимаются автоматически.

Свежий eight-hour baseline имеет empty old cache: результат `old_retention_nonvacuous=false`, это **не meaningful retention PASS**. Дополнительно обязателен минимум один новый проверенный primary commit из new current cache/ACK/trade-root probes; report показывает его число. Это minimum non-vacuity, а не доказательство каждого business operation: старые native step files удалены, полного journal нет.

`world_receipt` nonnull/length и positive actor version — **metadata**, не production `DecodeReceipt`. Для заявления о структуре receipt можно переиспользовать public `PostgreSqlCharacterStore.LoadWorldOperationAsync`, который вызывает canonical DecodeReceipt; готового CLI этого шага в ScenarioFixture нет. Отдельный небольшой Root helper/compiled contract нужен только если review требует именно такое утверждение. Нельзя объявлять full historical fingerprint rehash: новый SQL проверяет presence/length лишь targeted primary rows.

## Root config / CLI / limits

Новый config0600 непосредственно в собственном stand/private0700:

```text
purpose: ROOT_POSTLOAD_DURABLE_METADATA_V1
source_review_accepted: true
run: t3-load-meshy-r1 | t3-soak-meshy-r1
expected_run_id: EXACT32LOWERHEX
expected_server: EXACTCANONICALUUID
namespace_config: ref private/config.json
population: ref sealed private/population.json
before_decoder: ref production-decoded before JSON
after_decoder: ref production-decoded after JSON
before_raw_input: ref exact decoder-input.json before (DB timestamp cutline)
after_raw_input: ref exact decoder-input.json after
common_after: ref current-common-readonly.json after
load_summary: ref actual complete summary.json
quiescence: ref Root witness JSON0600
psql: ref resolved actual psql executable
sql_template: ref metadata.sql
helper_source: ref capture_postload_metadata.py
helper_manifest: ref manifest.json
source_refs: [explicit relevant reader/decoder/cacheproof/driver/domain source refs,1..32]
```

Каждый ref — ровно absolute `path`/SHA256, без symlink, regular own/root-owned file/nlink1/no group/world write. Quiescence witness содержит exact run_id/server_id и true `world_stopped`, `common_stopped`, `native_cleanup_complete`, `resource_collectors_final`; это Root proof, не OS sampling самим sidecar. Source pin ещё не доказывает выполнение upstream decoder: Root хранит actual invocation/cache bindings отдельно.

```text
python3 /Users/vokinsilok/DevGame/work/s3-t3-load/postload-durable-audit-staged/capture_postload_metadata.py --execute-owned-readonly ABSOLUTE_ACTUAL_CONFIG_JSON CONFIG_SHA256
```

Helper только читает own world role по127.0.0.1:55432, PG password только env, startup readonly и actual BEGIN RO/RR/stmt5s проверяются. Process15s включает nonblocking stdin/stdout; work alarm58s оставляет≤2s для reap собственного psql. Нет services/signals чужим процессам/DDL/temp tables/restore/refund/forceposition. Вывод metadata≤14MiB + assessment/failure≤2MiB =≤16MiB, input файл≤16MiB, rendered SQL≤2MiB, pinned parking files суммарно≤8MiB. Переполнение/timeout отказ, без расширения caps. Все outputs NEW private0600, каталог0700; stdout только path/SHA/counts, без ID arrays. Targeted UUID metadata хранится только в private capture, не является whole-history dump.

Непроверенное: actual SQL/PG16 `sha256(bytea)`/timings, все invocation pins, metadata→production receipt structure, typed7/global UID proof, полное соответствие незафиксированного business journal. Source helper сохраняет факты/расхождения и всегда `whole_gameplay_or_T3_PASS=false`; автоматически лечить/сбрасывать данные он не умеет.
