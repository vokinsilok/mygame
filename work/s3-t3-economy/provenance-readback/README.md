# S3/T3 provenance/R7 — before/after read-only typed helper

31.10.2026, **v2 после адресного review**. Helper подготовлен и собирается, net10 Release:0errors/0warnings. Локальный codec/guard selfcheck **11 PASS**, без БД/сети/server calls. К QA PG в этой подготовке **не подключались**; native/Unity/services не запускались. Actual typed before/after до команды root не выполняется. Это не подтверждение provenance runtime и не T3 GO. Прежние manifests сохранены как v1-pre-review-*.

Write scope изолирован здесь; active fixture/product/старый fault44 helper не изменены. `manifest.json` и `build-manifest.json` фиксируют source/binary/codec SHA. `prepare-codec.py` извлекает реальные синхронные SurvivalReceipt/ValidateSurvivalReceipt из S2PersistenceServer.cs, меняет только обращения к DTO-параметрам на примитивные параметры. Mapping и before/after method SHA — `codec-source.json`. Нет async server stub/модели resolver/новой receipt-схемы. Selfcheck проверяет настоящий body codec: roundtrip, owner/action/item binding, truncation/trailing rejection и production decode Format5/6; это не R7 lifetime proof.

## Команды root

Сначала **до Native8** (либо явно ordinal9). Нужен уже существующий owned t3-r1; helper не поднимает процессы/БД и не мигрирует:

```sh
python3 work/s3-t3-economy/provenance-readback/run.py before --run t3-r1 --ordinal 8 --execute-owned-read-only
```

Команда напечатает только safe status/check count/path/SHA. Сохранить её `before-…/snapshot.json` для after. Передаётся канонический private config/population и выбранная seed declaration из существующего `evidence/population-seed.json`. Actor ordinary8/9, не owner/4/123. Before проверяет **stored1–6**, SourceFormat==storedFormat, decoded seed UID/поля/money/XP и отсутствие начатой/завершённой личной цепочки. Byte hash может отличаться от seed после законной миграции; сравнение semantic fields/XP/UID по seed обязательно, version1/Format6 не навязываются. Никакой Encode/UPDATE/migration before не выполняется. Если actor меняется во время snapshot, helper отказывает — повторить readonly before после стабилизации, не исправлять данные.

После настоящего provenance runner v2, двух own native/lease cleanup и сохранения фактического evidence:

```sh
python3 work/s3-t3-economy/provenance-readback/run.py after --run t3-r1 --ordinal 8 --before '<absolute before-…/snapshot.json>' --evidence '<absolute work/s3-t3-economy/provenance-native/execution>' --execute-owned-read-only
```

Без явного флага wrapper отказывает **до подключения**. `--run` имеет единственный choice=t3-r1 и дополнительный require до load/любого PG; имя загруженного config тоже обязано быть t3-r1. Ordinal row должен отличаться от bootstrap owner из canonical config. C# независимо проверяет input.run==t3-r1 и actor!=bootstrap_owner_id до создания соединения; before snapshot также помечен каноническим run, cross-run snapshot отвергается. C# требует отдельный private enable env, который ставит только wrapper. Credentials/connection strings идут через существующий isolated.child_environment, не через CLI и не в stdout. При ограничении localhost-сети root может разрешить **тот же** readonly CLI; namespaces/read-only guards не обходить. Helper сам никакой escalation не запрашивает и до root команды не подключается.

Каждое новое Npgsql соединение имеет startup `default_transaction_read_only=on`, statement_timeout15с/lock_timeout2с, pooling=false. Серверные `default_transaction_read_only` и `transaction_read_only` проверяются как on. Host127.0.0.1/port55432/database+user `s3qa_<run32hex>_world`, purpose/server/world/actor и private file identity проверены. Вызываются только production LoadAsync/LoadOperationAsync/LoadWorldOperationAsync/ReadEntityAsync/ReadEntitiesPageByKindAsync и два SELECT: read-only flags и ограниченный actor ledger. Никаких Commit/seed/reset/admin/API/server start вызовов.

## Что before сохраняет и after проверяет

- Raw binary actor snapshot + production decode, UID graph/core и точный typed XP, progress/economy documents, actor ledger с настоящими32-byte fingerprints/result+world-receipt hashes, собственные event/history rows и source0/1 entity payload/version hashes. Все raw/account IDs только private0600 в dirs0700; safe summary не содержит account/password/keys/raw payload.
- После cleanup actor Format6/Craft=null, тот же body/publicID; все UID/template/parent/slot/quantity/H/M/charge/water/bolt/chamber/money точно равны **фактическому native-final** и native plan. Before отдельно сопоставляется с initial native и seed declaration. Owner NV level не используется как exact XP.
- Before ledger prefix неизменен, actor versions уникальны и конечная version совпадает с последней записью. Каждый G/C/C*/quest/sale проверяется через production receipt APIs: actor, byte result, версии и наличие ровно одной ledger строки. Replayed=true у read API не выдаётся за новый replay commit.
- Для S3 quest/claim/sale дополнительно пересчитывается **существующий production intent hash** из точного wire server/operation/action/args порядка S3Hud.Make и S3Hash. Run IDs выводятся production DeterministicId(accept,"s3-quest"), reward/claim/result/event IDs также выводятся по реальным правилам, не берутся на веру из плана. Actual operation UUID и quote/token/price берутся из конкретных private native steps.
- Supply→workshop completed личные runs, PersonalAcquisitionOnly, submit cloth2/metal2+1, один раз consumed собственные новые UID; rejected synthetic submit receipt отсутствует, starter материалы сохранены. Metal1 remainder содержит ProducerId/EventId/EligibleRunIds собственного workshop; полностью consumed UID отсутствуют, события и exact submission fingerprints подтверждают историю.
- Пять настоящих Gather: codec action6/target0/1, deterministic result/event IDs, typed Gather eventqty2, accepted run time, atomic event+harvest entity version в world receipt. Native первый/replay timer evidence и отсутствие второго accepted G/события/XP проверяются вместе с конечным состоянием.
- C1 reservation и deterministic completion C1* различаются, codec action7/source cloth bound, один Craft event; NPC sale quote/actual price/intent/Trade event совпадают. Crafted UID отсутствует, active proof закономерно pruned, `s3-history-provenance` npc-sale сохраняет typed ProofBefore/RetiredQuantity/physical0. Fresh C1 replay owner transition без timer сверяется с native.
- C2 reservation1/completion0, нет Craft event/result UID, новая Cloth2/привязанный proof сохранены: Qty2/Producer actor/Template Cloth/**EventId=D(fifthGather,"s3-result")**/EligibleRun workshop; после reconnect state.Craft=null. Native nonterminal pending и fresh reject2/no timer должны реально присутствовать. Два cleanup/тот же publicID обязательны.
- Два immutable reward rights равны reward snapshot runs, group bonus0, предметы claim2 с deterministic UID; completed IDs/access/reputation/TradeRemainder устойчивы. Exact General/Gather/Crafting/Trading и money вычисляются от **typed before**, сохранённых reward rights и действительных event/sale records. План runner — лишь дополнительная запись, ожидаемые335/75/5/5/400+sale не принимаются вместо данных.

## Честные границы

Полный исторический WorldTransaction fingerprint нельзя заново вычислить из latest-state API без утраченных payloads предыдущих poststates. Реальные persisted32-byte hashes/immutable prefix, S3 intent hash/action/args, S2 production codec/actor, world receipt versions проверяются; полный rehash не заявляется.

Exact raw harvest count delta по before/after не отделяется от обычных checkpoint/regeneration. Helper не regex-парсит blobs: сохраняет raw stock entity/hash/versions и доказывает один harvest write на accepted G по immutable world receipt/event/ledger. Полные consumed provenance rows могут быть pruned; остаются immutable event/run time/exact submit receipt, remainder proof и NPC history archive. Исторические полные progress-document снимки не изобретаются.

Нет доказательства target damage, forced disconnect barriers/pending cancellation race, full server crash/recovery/load/soak/Windows. После всех конкретных проверок summary имеет scoped PASS с явным coverage_limits и `t3_go=false`.

## Воспроизведение локальной подготовки

Только следующие команды были выполнены в подготовке; umask077, NuGet sources очищены, используются уже имеющиеся пакеты. Известный Newtonsoft DLL берётся по явному пути из прежнего fixture csproj; Library/bin/obj поиском не сканируются.

```sh
python3 work/s3-t3-economy/provenance-readback/prepare-codec.py
/Users/vokinsilok/.dotnet/dotnet restore work/s3-t3-economy/provenance-readback/ProvenanceReadback.csproj --configfile work/s3-t3-economy/provenance-readback/NuGet.Config --verbosity quiet
/Users/vokinsilok/.dotnet/dotnet build work/s3-t3-economy/provenance-readback/ProvenanceReadback.csproj -c Release --no-restore --verbosity quiet
/Users/vokinsilok/.dotnet/dotnet work/s3-t3-economy/provenance-readback/bin/Release/net10.0/ProvenanceReadback.dll self-check tests/s3/DomainProbe/Fixtures/legacy-format5.bin
python3 work/s3-t3-economy/provenance-readback/freeze-build.py
```

Подготовка не вызывала before/after. Остальных процессов helper после build/selfcheck нет. При изменении source/binary wrapper требует regenerate/rebuild/freeze; прежние snapshots не перезаписывает. Failed readback сохраняется отдельно, данные ради passed не исправляются.
