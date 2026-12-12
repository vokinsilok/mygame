# S3/T3 R5/R6 — read-only checkpoint после native cleanup

30.10.2026. **PASS44**, отдельный текущий readback после настоящего Mac18/Linux8 native-прогона34.456с, NGO204/Format6. Ни world/common/native/Unity/Docker, ни миграции/seed не запускались; БД не изменялась. Helper завершён, своих оставшихся процессов нет. Это адресный фрагмент того же T3, не полный suite и не T3 GO.

Итог: `readback-24bbb32c8b60470899a22eb2ce669656/summary.json`, SHA256 `7a3b65f1e680d6a95b86c4838d729c09989b8c8f344fff5a715e01017e6580fc`. Raw evidence/receipts/actor ID — только `private-readback.json`0600 в директории0700. Safe summary не содержит account/password/ключей/connection strings. Исходное native evidence сохранено неизменным: `work/s3-t3-economy/fault-native/t3-r1-r5r6-v1-f816e8cc6d89/`. Его прежний `durable_typed_readback_by_root_pending=true` относится к моменту завершения runner; отдельный настоящий readback теперь завершён.

Подтверждено:

- Decode actor4 Format6, точное совпадение всех23 UID/template/parent/slot/quantity/H/M/charge/water/bolt/chamber с native R6 final, без epsilon либо пересоздания. Money22744 совпадает с native до/после Fire и финалом.
- M700 Open/Empty, HandsM700, Wake; .308 loose4/magazine1/chamber0, всего5. Повторного расхода/износа поверх native финала нет.
- F и L принадлежат actor4. Каждый имеет ровно одну строку ledger и корректный world receipt. Rejected L2 отсутствует в обоих production read API и ledger.
- `S3WeaponReceipt.Read` из текущего продукта успешно декодировал F с известным camera aim настоящего native шага и L/LoadFixedRound с zero aim. Raw `Result` одиночного и world receipt совпадают; новый schema/самодельный декодер не использовались.
- F actor version26, L32, финальный character43. Все42 ledger actor4 version уникальны; максимальная совпадает с character43. Первоначальная synthetic seed version1 не считается новым игровым ledger commit.
- Единственный F WorldAction/fire event имеет ожидаемый deterministic ID, version1, входит в F world receipt; production typed progress содержит processed event. Это WorldAction без ItemId, соответствующего item provenance нет и не ожидается. Target damage не заявлено.

Доступ: `NpgsqlConnectionStringBuilder.Options` принудительно устанавливает `default_transaction_read_only=on`, statement timeout15с и lock timeout2с на **каждое** соединение, pooling отключён. Сервер ответил `default_transaction_read_only=on` и `transaction_read_only=on`. Guard проверяет127.0.0.1:55432, purpose/run32hex/server, точные QA database/user по run, actor4 по private population и native cleanup. Connections/credentials передаются через существующий `isolated.child_environment`; не печатаются. Production store используется только через LoadAsync/LoadOperationAsync/LoadWorldOperationAsync/ReadEntityAsync/ReadEntitiesPageByKindAsync. Две собственные SQL-команды — SELECT read-only settings и ограниченный SELECT actor4 ledger. Commit/seed/migration методов в исполняемом пути нет.

Helper отдельный: production CompileInclude взяты из известного ScenarioFixture.csproj; active fixture/источники не менялись, его bin/obj не записывались. Offline NuGet.Config имеет пустой package source list, используются уже имеющиеся зависимости. Точные SHA helper/production/evidence сохранены рядом с readback; `manifest.json` указывает итоговые артефакты.

Выполненные команды из корня проекта:

```sh
/Users/vokinsilok/.dotnet/dotnet restore work/s3-t3-economy/typed-readback/TypedReadback.csproj --configfile work/s3-t3-economy/typed-readback/NuGet.Config --verbosity quiet
/Users/vokinsilok/.dotnet/dotnet build work/s3-t3-economy/typed-readback/TypedReadback.csproj -c Release --no-restore --verbosity quiet
python3 work/s3-t3-economy/typed-readback/run.py --run t3-r1 --evidence work/s3-t3-economy/fault-native/t3-r1-r5r6-v1-f816e8cc6d89
```

Для shell использовался umask077. Restore/build logs сохранены локально; сборка:0errors/13warnings (nullable annotations и Unix-platform analyzer). Это сборка readback console, не Unity client/server. Первые два локально ограниченных запуска остановились **до SQL**: NpgsqlException→SocketException AccessDenied. Их private failed evidence сохранены в отдельных readback-директориях; доступ к уже порученной localhost QA PG затем разрешён через elevated CLI. Успешный запуск выше выполнил только чтение. Никакие данные ради passed не исправлялись.

Непроверенное: target impact/damage, disconnect/revoke barrier до preDispatchGuard, disconnect после commit, pending/lookup cancellation race, full process crash/in-flight projectile, restart/load/recovery/soak. Также этот фрагмент не доказывает полностью M7005+1/hip/ADS/анимацию/Windows или весь хозяйственный маршрут.
