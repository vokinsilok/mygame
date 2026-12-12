# Pure self-check календарного initial profile

30.10.2026. **PASS только подготовки synthetic fixture.** Добавлен `self-check-calendar` в `tests/s3/ScenarioFixture/Program.cs`, до всех `Env/Open/Store`. В `Snapshot` добавлены typed item `bolt/chamber` из production BoltState/ChamberState, без изменения bytes сохранений. LastCombat остаётся в существующем typed inspect-world storage.Combat; новый DBread не добавлялся. Другие активные исходники не менялись; `CalendarFixture.cs` после исходной root правки скобки не потребовал исправлений.

Один связный сценарий создаёт50 ordinary `Initial`, применяет synthetic opening balances, создаёт7 default документов и вызывает настоящий `CalendarFixture.Prepare`. Production Validate и codec roundtrip подтвердили Format6,900 уникальных UID между персонажами/лотами/шкафами, escrow100/150, стандартные86400/604800/86400 сроки, пустые кошельки4/5/6/казну, два оплаченных помещения, два шкафа Cloth6 и три сохранённых визита. На отдельной копии тот же production `SettleDue` начислил seller142, refund100 проигравшему и0 дополнительного списания победителю; повтор не изменил результат, исходная подготовленная fixture сохранилась. Времена переданы pure rules как аргументы; системные/серверные часы не менялись.

Проверка:

```sh
dotnet build tests/s3/ScenarioFixture/ScenarioFixture.csproj -c Release --no-restore --nologo --disable-build-servers -p:UseSharedCompilation=false
dotnet tests/s3/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll self-check-calendar
dotnet tests/s3/ScenarioFixture/bin/Release/net10.0/ScenarioFixture.dll self-check
```

Оба исполнения прошли с удалёнными из дочернего окружения `DEVGAME_*`, `PG*`, `ASPNETCORE_*`. При достижении обычного bootstrap границы `Env` они отказали бы до открытия соединения. Оба pure case возвращаются до этой границы, API Store не вызывают. Обычный self-check подтвердил прежние Format6/7docs/50sustain и `ordinary_profile_unchanged=true`. Итоговая Release сборка (`build-r3.log`): exit0,0warnings/0errors; calendar-r2 и baseline-r2 exit0. Первая неудачная сборка сохранена: новые локальные now/progress конфликтовали с нижним scope top-level Program; исправлены только имена self-check (`calendarNow/calendarProgress`).

`summary.json` содержит факт проверок и SHA binary; `before/after`, `beforeSHA.json`, `afterSHA.json`, `sourceSHA.json`, `pure-check.patch` фиксируют исходники. Все stdout/stderr/build логи сохранены, включая первый failed build; `evidenceSHA.json` фиксирует доказательства. Долгоживущих процессов не запускалось, все собственные dotnet subprocess завершены; оставшиеся собственные процессы — none. MSBuild/compiler servers отключены.

БД, сеть, сервисы, Unity, Docker и native не запускались. `t3-calendar-r1` не создан/не seeded; существующие run/сохранения не изменены. Календарный runtime, рестарт dedicated, доставка warning/actualRepaint, игровой показ и T3 GO **не подтверждены**.
