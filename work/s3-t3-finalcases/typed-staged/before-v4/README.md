# Before-v4: root readonly baseline до D1/A1

Отдельный immutable source пакет. Capture.cs затем подключается source-link в after-v2; before-v4 после freeze не править. Перед actual native обязательно снять этот before, исходные beforeprep captures не обновлять. Здесь не запускались compile/SQL/apps/native/services и не читались credentials/private keys.

Читает только six actors1/2/3/10/11/12 (fiveaffected+actor3witness), семь production typed docs, ≤4096 их ledger rows и ≤1024 custody/society history entities. PostgreSqlCharacterStore/ExpeditionState/enum validators из pinned compiled ScenarioFixture; никакого fake binary codec. Common account ownership и обе фактические readonly flags/isolation markers проверяются на настоящих подключениях. Все соединения стартуют с default_transaction_read_only=on/timeouts; init/write API отсутствуют. Scoped rowdigest до/после и после дополнительных receipt reads фиксирует стабильную границу, не подменяет SQL transaction. World должен быть штатно остановлен root.

Сравнивает новое before с sealed beforeprep core: body/publicId/money/GeneralXP/skills/allUID fields, Single bits H/M/charge, production enums; exact current active Squad+group/personalroom relation. Все fixed future case ops обязаны отсутствовать. Новый before сохраняет полные readonly state bytes+typedcore+docs+ledger rowSHA/history для after. Biography/identity фиксируются только внутри private PG capture; обычным клиентам новых полей нет.

После source review root выполняет cache-only build (author этого пакета не запускал):

```sh
dotnet restore work/s3-t3-finalcases/typed-staged/before-v4/TypedFinalCases.Before.csproj \
  --configfile work/s3-t3-finalcases/typed-staged/before-v4/NuGet.Config
dotnet build work/s3-t3-finalcases/typed-staged/before-v4/TypedFinalCases.Before.csproj \
  -c Release --no-restore
```

Никаких PackageReference/источников NuGet: только3 exact existing DLL refs. После build root фиксирует actual helper SHA и запускает (DB/config читает wrapper только после explicit flag):

```sh
python3 work/s3-t3-finalcases/typed-staged/readback-v4.py --mode before \
  --execute-owned-read-only \
  --helper-sha256 "${S3_FINALCASES_BEFORE_DLL_SHA256:?нужен SHA actual compiled helper}"
```

Проверяет source/input/исходные DLL SHA и реально скопированные+загруженные decoder DLL SHA. Пароли только в private child env, не в аргументах/JSON/stdout. New runs/before-...0700, CreateNew input/capture/summary/binding0600, bounded helper stdout/stderr private. stdout — status/count/path/hash. БД/store не инициализируются. Передать сохранённый `capture.json`+SHA в after-v2; Source_ready не означает compile/PG PASS.

Linux bootstrap executable SHA/mtime **не доказывают Linux13**: bootstrap11/12 совпадает. До **первого native Dissolve** root отдельно проверяет весь956file server13 inventory, changed GameAssembly, buildexit0 и source88 overlay. Из сообщения root: server13 manifest SHA `bc6047b5b066fee49a9a8bf8ec80bf5bd71ed814f99aa889b7532982308dc784`, GameAssembly SHA `d24a5cc5e05f0c1bff30586fee7bbbd0297dba4044b72beba085e8986e10ea45`; authoritative файлы `work/s3-t3-integration/candidate-25-server13`. Это обязательный внешний root preflight, frozen native harness сам проверяет только bootstrap SHA+startup и позднее настоящие trace events. Mac25all311/launcher76 должны остаться побайтно exact. До before capture сборка server13 не нужна: этот helper читает остановленный r1 PG напрямую readonly.

After implementation готовится отдельно; пока `--mode after` не имеет готового helper/manifest и не является разрешением выдать after PASS.

Addressed revision: v1 root compile CS0102 из-за поля Run и метода Run. Только метод→Execute, Program call и wrapper mapping; семантика SQL/guards не менялась. V1 sources/build log сохранены.

V3 добавляет только safe error code/SQLSTATE/type +lastcheck/counts, private failure.json и ограниченный stderr. Соединения/SQL/гейты не ослаблены; V2 actual failed artifact и compiled files сохранены.

V4: ровно wire-equivalent typed_state normalization JsonConvert.SerializeObject→JToken.Parse, чтобы сравнивать GUID как JSON strings. Никакие поля/ожидания/validators не удалены. Root independent readonly inspect-world подтвердил exact всех7документов кbeforeprep (SHA934953b0…). V3 failed capture/log сохранены.
