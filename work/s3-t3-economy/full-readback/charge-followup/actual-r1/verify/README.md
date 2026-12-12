# Scoped exact charge readback после ordinary Hands

**Фактический offline результат: `SCOPED_CHARGE_READBACK_EXACT`, exit0, 1933 успешные проверки, actor0/21 предмет.** Report: `result-final/summary.json`. Входы `../actor-0.json`, `../native-stable.json`, `../binding.json` и исходные native evidence не менялись.

Root выполнил реальный Mac23/Linux10 ordinary Hands route `native-43c2bc188d884d79b805fddd021ad124`:10 шагов,9.874с, exit0/lease clean; native summary закреплён SHA `12d3fabc768872dffc4ba927ba52d6efd746e869701dcfc0d9b394965c0e4a2a`. Здесь новые native/Unity/PG/сервисы не запускались. Выполнены только cache restore/build и чтение уже зафиксированных файлов.

`frozen/ScenarioFixture.dll` **скопирован до пересборки main fixture** и имеет exact `binding.fixture_sha256=344be254ee29b37d85af8e68b4c84fb214278a68eda4a395be7e6a8726178e45`. Новый проект ссылается только на эту копию и frozen Newtonsoft.Json. Production template/slot/bolt/chamber enums берутся из неё. Fixture entry point/store/SQL не вызываются; используются уже production-decoded root captures.

Сверено:

- Purpose/run/world/owner/row-account linkage, readonly inspection и foreign namespace missing. Actual native summary10 passed/complete/failure=null/headless/exit0/lease cleanup; source before/Hands/after/settle/stable/finalSnapshot сохранены по SHA.
- `native-stable.json` полностью равен source native stable JSON по всем полям/типам/значениям. Оба файла имеют собственные SHA: форматирование JSON может отличаться, payload/owner/operation/sequence неизменны.
- Настоящий Hands owner ACK/result1 связан с exact operation/owned Rifle из reviewed private route; before ACK не содержит этот operation. Initial empty LastActionOperation допустим. Source payload/ACK не выдумываются.
- Те же21 UID до/после/в stable/PG; exact wallet/publicId. PG↔stable exact production template/slot, parent/quantity, H/M **Single bits**, WaterMl, bolt/chamber и contamination. Charge — **Single bits**, для Water по фактическому projection это WaterMl alias. Origin не передаётся native и не объявлен сверенным; отдельный stored Water ChargeSeconds не объявлен доказанным.
- Existing Rifle: Weapon→Hands; Detector: Hands→Storage; fresh PG и stable уже содержат новые slots. Остальные slots и non-slot/non-charge поля native неизменны, все прочие charges совпадают побитно.
- Battery after≤before≤уже сохранённого меньшего1741.7994; повышения/refill нет. Native after/stable Battery charge совпал побитно после реального wait≥6с, confirmed и по sample time, и по actual wait step elapsed. Более поздний PG charge теперь exact stable native charge.

Это **новый scoped boundary test после ordinary Hands**. Старый full ECON capture и `verify` с4103 passed/1 mismatch сохранены; ретроспективного exact fullECON PASS нет. Старое различие остаётся temporal nonmatch. Прямой `DetectorActive` NV в Mac23 helper отсутствует: device-off здесь source-backed по actual Hands ACK/slots/стабильности, direct NV proof не заявлен. Новый getter из warm-staged этим run не использовался. Persisted original body/history/global ledger/XP и полный T3 этим тестом не проверялись.

Повторение только файлового сравнения из корня repo (новое имя output обязательно):

```sh
DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE=true dotnet restore work/s3-t3-economy/full-readback/charge-followup/actual-r1/verify/Verify.csproj --configfile work/s3-t3-economy/full-readback/charge-followup/actual-r1/verify/NuGet.Config --ignore-failed-sources -p:NuGetAudit=false --nologo
dotnet build work/s3-t3-economy/full-readback/charge-followup/actual-r1/verify/Verify.csproj --no-restore --configuration Release --nologo
dotnet work/s3-t3-economy/full-readback/charge-followup/actual-r1/verify/bin/Release/net10.0/Verify.dll --help
dotnet work/s3-t3-economy/full-readback/charge-followup/actual-r1/verify/bin/Release/net10.0/Verify.dll --input work/s3-t3-economy/full-readback/charge-followup/actual-r1 --out work/s3-t3-economy/full-readback/charge-followup/actual-r1/verify/result-NEW
```

Release build0 warnings/0 errors; help0/CLI reject1. macOS/Linux private inputs/files0600, output dirs0700/files0600, CreateNew output; safe stdout только counts/status/path. `input-sha256.json` — private. `manifest.json` фиксирует source/binary/frozen decoder/input/result SHA, включая original fullECON evidence, без изменения данных. Reviewer тот же `s3_t3_review`.
