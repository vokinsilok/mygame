# S3/R8 — typed readonly свидетель профиля actor1

**Собран helper; фактическое чтение БД здесь не выполнялось.** Scope — только эта папка. Active product/helper, Unity, native/app, PG/сервисы, данные и GUI не менялись. Wrapper не вызывает SQL, login/session/HTTP, ProfileRpc или Save: единственная разрешённая backend операция после явного flag — запуск предоставленного C# readonly helper.

`Program.cs` использует production `PostgreSqlCharacterStore.LoadAsync` и `ExpeditionState.Decode` из существующего compiled `ScenarioFixture.dll`, а не собственный codec. Npgsql session startup принудительно задаёт readonly/statement/lock timeouts; helper проверяет оба actual readonly settings и isolation purpose/run/world, затем читает ровно actor1. Каждая factory connection получает тот же readonly startup. Никаких initialize/write API нет. C# source/csproj не потребовали изменений; тот же reviewer предварительно не нашёл нового C# blocker.

`run.py` фиксирует `t3-r1`, ordinal1, `world_owner=false`. До subprocess проверяются canonical isolated namespace, nonzero run/world/owner/account, private seeded50 population, соответствие owner0 config и synthetic credential01: owner/0600/no symlink/hardlink, известная схема login/email/password. Credentials не передаются helper и не печатаются. Это filesystem/fixture provenance, а не login verification; сетевой login wrapper не делает.

**Без `--execute-owned-read-only` отказ происходит до helper, загрузки project dependency, stand config и создания phase directories.** `--help` безопасен. Значения run/ordinal/actor/DB нельзя переопределить CLI. Helper запускается напрямую через frozen dotnet host и cached DLL, без build/restore из wrapper. Source/binary/read-decoder SHA проверяются до и после чтения; drift требует review/rebind, а не автоматического обновления.

## Четыре неизменяемые фазы

Одна серия требует порядок `before → nonempty → unchanged → clear`. Каждая phase directory создаётся только CreateNew; существующая фаза, включая failed, не перезаписывается. Успешный previous snapshot и его SHA/source-freeze проверяются перед следующей фазой. Новая попытка — новое имя серии, старые evidence сохраняются.

- `before` сохраняет **реальные** исходные Identity/Biography/body/publicId/money/XP/items; исходная Biography не предполагается пустой.
- `nonempty` требует сохранённый текст ровно `Проверка профиля S3 R8`.
- `unchanged` требует тот же текст после отдельного настоящего unchanged GUI Save.
- `clear` требует ровно пустую строку после намеренной GUI очистки/сохранения/reconnect.

Все три последующие фазы требуют точного совпадения с before: body, publicId, money, GeneralXp, весь typed items array (UID, parent/slot/template/quantity, H/M/charge/water/bolt/chamber/contamination/origin) и остальных Identity fields, кроме Biography и **узкого** правила для двух timestamps ниже. Callsign/ServerCode/Appearance/SkinTone/Hair и деньги не получают исключений. Версия snapshot/format записываются; версия может расти от обычных durable операций и сама по себе не является потерей данных. Проверяются состояния, а не существование человеческого Save: `profile_write_or_gui_action_verified=false` всегда, actual GUI evidence остаётся у root.

### Первая законная инициализация timestamps

В production `S2Rules.ProposeIdentityChange` первый Save при **обеих** исходных `LastCallsignChangeUnixSeconds=0` и `LastAppearanceChangeUnixSeconds=0` устанавливает обе одним Unix-second `now`, даже при одном biography-only изменении и без платы. Поэтому только фаза nonempty для такого before принимает **две равные integer T>0** в замкнутом окне `floor(before.read_completed_unix) ≤ T ≤ floor(nonempty.read_completed_unix)`. Float lower bound напрямую не используется: Save в той же секунде законен. Если хотя бы одна before timestamp ненулевая, initial=false и обе должны оставаться точными before уже в nonempty.

После принятой nonempty обе timestamps в unchanged и clear должны **точно** совпадать с принятой nonempty Identity; повторное изменение/обнуление не игнорируется. Каждая successful phase записывает finite UTC read-start/completion, completion≥start и elapsed по monotonic. Это наблюдаемое время чтений на том же хосте, **не доказательство actual GUI Save**. Сохранены все прежние UID/body/money/XP/namespace/readonly/immutable guards.

Прежний released packet сохранён в `revisions/initial-v1/` с собственными SHA; C# source сохранён как `.snapshot`, чтобы не попасть в default compile glob. Program/csproj/helper DLL не изменены и не пересобирались для этой Python-only delta. Actual phase evidence на момент смены контракта отсутствовали; старые phase directories никогда не переименовываются и не подменяются. Новый contract `actor1-four-readonly-phases-v2-initial-time` требует новую серию/freeze и откажет старому phase chain.

## Команды только для actual root прогона

После source review/freeze, на своём существующем t3-r1 и новом coherent candidate root снимает before, затем выполняет настоящие GUI действия между остальными командами. `--series` должен быть одинаковым и новым для всех четырёх фаз:

```sh
cd /Users/vokinsilok/DevGame
python3 -B work/s3-profile-qa/typed/run.py before --series r8-gui-ts-v2-r1 --execute-owned-read-only
```

После настоящего nonempty Save и подтверждения его durable результата:

```sh
python3 -B work/s3-profile-qa/typed/run.py nonempty --series r8-gui-ts-v2-r1 --execute-owned-read-only
```

После fresh reopen/unchanged Save:

```sh
python3 -B work/s3-profile-qa/typed/run.py unchanged --series r8-gui-ts-v2-r1 --execute-owned-read-only
```

После intentional clear/Save/reconnect:

```sh
python3 -B work/s3-profile-qa/typed/run.py clear --series r8-gui-ts-v2-r1 --execute-owned-read-only
```

Это **не** команды для автоматического выполнения исполнителем этой подготовки: здесь PG/helper не вызывались. Если поле уже имело synthetic nonempty значение в before, snapshot это честно сохраняет; сам readonly witness не доказывает переход/Save без GUI evidence. Wrapper не ждёт/не повторяет profile writes и не исправляет состояние ради passed.

## Evidence и проверка сборки

Actual output идёт только в `evidence/<series>/<phase>/snapshot.json` и `helper-stderr.log`0600, директории0700; summary/binding также0600. Никаких raw profile/IDs/password/connection strings в stdout — только короткий verdict и путь к private summary. Один helper ограничен45с; при timeout/interruption завершается только собственный child. Максимальный JSON read1МиБ; production save decoder ограничивает state16КиБ/64items. Setup/ошибка или state mismatch не стирают evidence и не меняют исходную БД.

Выполнены cache-only restore с `<packageSources><clear/></packageSources>` и отключённым NuGet audit, затем `dotnet build --no-restore -c Release`: **0warnings/0errors**. Package feeds не использовались. `ScenarioFixture.dll` здесь не пересобирался; frozen manifest отдельно фиксирует его реальные bytes и наблюдённые source inputs/read decoders. Это не новая build attestation стороннего fixture assembly. Runtime dependency closure Newtonsoft/Npgsql/Logging/DependencyInjection скопирована SDK из существующего fixture output; network restore не нужен.

Также выполнены AST, safe help и CLI reject без execution flag (exit2, evidence не создан). **Не выполнялись** actual helper execution, DB reads, тесты, fake-runtime self-check, Unity/apps/native/GUI, сеть или сервисы. Source/binary/read-decoder hashes находятся в `freeze.json`; не обновлять их слепо после изменения Program/decoder/build. Для нового reviewed источника нужен адресный cache-only rebuild и новый freeze до начала новой серии.
