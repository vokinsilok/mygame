Адресный one-word guard fix после сохранённого actual after-v3: compile exit0/helper b72044bd…, readonly201 checks пройдены, отказ `STOCK_CLOCK_TYPED_ENTITY_KIND_FORMAT_VERSION_NO_NAMED_DOCUMENT`. Все предыдущие warning/quote/receipt проверки уже прошли. `after-composite-96261a0608e345f6af010e4e9db4f0a9` и исходный after-v3 immutable.

В C# изменено только `harvest-stock` → `harvest`. Production `S2PersistenceServer.cs:79–80` читает exact kinds harvest/npc-stock/corpse и добавляет в stockAnchors только harvest/npc-stock. `FlushStocks:174–180` сохраняет исходный record.Kind с format2 и fixed UTF8 `S2_STOCK_CLOCK_SAVED`. Corpse не разрешён новым guard. One-word diff приложен; receipt bytes20/SHA/count42, один actor (в том числе offline),1–2 разных entities, nonTombstone/currentVersion≥receiptVersion и все остальные ограничения неизменны.

Shared before-v4 exact, C#321 строк, fresh wrapper-v4 — адресная копия previous185line wrapper с новым stage/ownmanifest names. INPUT/UUID/7leases/counts80=10business+24played+4Continue+42stock не меняются. Historical stock payload exact/full Wtx rehash не заявляются. Полный прежний scoped contract описан в immutable `../after-v3/README.md`. Это подготовленный исходник, не actual typed PASS; здесь только source/XML/AST/SHA проверки, без compile/SQL/native/apps/services.

Root после того же review выполняет cache-only сборку и сохраняет actual helper SHA:

```sh
dotnet restore work/s3-t3-finalcases/typed-staged/after-v4/TypedFinalCases.After.csproj --configfile work/s3-t3-finalcases/typed-staged/after-v4/NuGet.Config --ignore-failed-sources
dotnet build work/s3-t3-finalcases/typed-staged/after-v4/TypedFinalCases.After.csproj -c Release --no-restore
shasum -a 256 work/s3-t3-finalcases/typed-staged/after-v4/bin/Release/net10.0/TypedFinalCases.After.dll
```

Затем exact readonly вызов по `../README-composite-v4.md`: required actual helper SHA и новый reviewed manifest SHA, прежние frozen before58/D1partial/prelistpartial/A1-only. World/common уже остановлены root; ни новые game actions, ни новый native/reset не нужны. Both actual readonly flags/isolation/canonical namespace/private evidence/120с+150с deadlines/prepost SHA guards остаются прежними.
