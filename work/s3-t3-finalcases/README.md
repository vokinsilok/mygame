# Finalcases: staged, без actual запуска

Готов standalone native harness и QA-only server trace. Контракты/ограничения — [CASE_CONTRACT.md](CASE_CONTRACT.md), durable граница — [TYPED_AFTER_PLAN.md](TYPED_AFTER_PLAN.md). Здесь не запускались Unity/C# build, SQL/HTTP/native/apps/services; credentials/private keys не читались. Старые artifacts и active source не менялись.

Сценарии: existing owner1 Squad → real cupboard obligation rejection → ordinary withdraw → dissolve125forfeit/room close/leased equipment retention/replay; existing seller10 Rifle tree → real fixed-price listing → buyers11/12 barrier → **server-observed overlap** → one winner/rejection → saved replay/collect same3UID. Peak3 native clients,4 own leases суммарно; не load50. Native итог всегда typed-after pending. No queue overlap/timeout/неверная причина отказа → FAIL, не частичный race PASS и не автоматическая новая попытка/kit/reset.

Staged targets ровно2, new partial/meta отсутствуют:

| Target | Before SHA | After SHA |
| --- | --- | --- |
| `S3WorldServer.cs` | `e154eddce6a823169c5e5441fd53446b0f60d386b96fd3520b7c93537e8f25c4` | `084309a94bd7bc5a62ddc2699b2068e9563493e719e30d753f25750885f0930f` |
| `tools/s3/run-isolated.py` | `636af33bda59c20dc85a2571ba6fd8d36648c42a3c46ec29709edffed7a001f3` | `6ee6ccdb29e9029697348b95a4ed7af9f922226b261a21a03ac5159575069735` |

Применяет только root после полного current calendar followup/graceful stop и same review. Прежде проверить **оба** active preimage SHA целиком; лишь после общего успеха копировать оба staged after. Diff `trace.patch` — review artifact, не разрешение обходить preimages. Перед/после apply и отдельной Linux13 сборки сверить all311Mac25 hashes из candidate25 и launcher76 inventory digest из manifest. `client-exclusion-proof.json`: все новые C# поля/calls исключены при UNITY_SERVER=false, client token projection exact before==after; это source proof, не compile.

Root собирает только dedicated методом `DevGame.S1.Editor.S3Builder.BuildLinuxArm64Server` с `-buildTarget Linux64 -standaloneBuildSubtarget Server`, своим существующим Unity invocation/Editor lock. Mac25/launcher25 не пересобирать/не перезаписывать. Новый Linux13 executable SHA и отдельный build/source overlay artifact root фиксирует явно; candidate25/build snapshot не переписывать. Данная поставка эти сборки не выполняет.

После нового server build root поднимает **существующий** t3-r1 без prepare/sustain/reset:

```sh
python3 tools/s3/run-isolated.py up --run t3-r1 \
  --qa-auction-race-plan /Users/vokinsilok/DevGame/work/s3-t3-finalcases/private/race-plan.json
```

Plan имеет только fixed UUID5 ops ordinary11/12, bound run/world/population. Controller startup/restart проверяет immutable plan; defaultoff, несовместим с common-only/prepare/calendar/supplies/fault/wrong-world trace. Env добавляется только dedicated; обычный path без opt-in не наследует trace из host env. Fresh runtime JSON содержит `qa_auction_race_trace={purpose,plan_sha256}` и настоящий world_log. Max12 events: original race6, fresh same-buy replay cycles6. Нет delay/dropACK/outcome forcing/extra DTO клиентам. Load/soak запускать обычным controller без этого flag; traceon не performance evidence.

Root выбирает созданный **новый** runtime13 и фактический SHA Linux13; переменные ниже содержат только путь/публичные hashes, не секреты. Автоматического поиска/rebind source/binary нет. Member2 sealed before уже включён (SHA9740e3d…):

```sh
python3 work/s3-t3-finalcases/finalcases.py --execute-owned-qa \
  --runtime "${S3_FINALCASES_RUNTIME13:?нужен новый owned runtime13 artifact}" \
  --runtime-sha256 "${S3_FINALCASES_RUNTIME13_SHA256:?нужен actual SHA runtime13}" \
  --server-sha256 "${S3_FINALCASES_LINUX13_SHA256:?нужен actual SHA нового Linux13}" \
  --member-before /Users/vokinsilok/DevGame/work/s3-t3-stand/stands/t3-r1/evidence/9a0a3f0b-4baf-44df-b11b-f5a61914be69-inspect-final-cases-beforeprep-2.json \
  --member-before-sha256 9740e3d309ea4cee2b067130de7700d8a075a5e41d80495f48497a175bcc4a55
```

До mutation: current active post-apply source pins, Mac25 SHA, server SHA/build-before-runtime order, explicit current runtime SHA/profile/world/trace plan SHA, owner PID/start/log identity, existing common/catalog namespace, exact ordinary actor ownership и initial publicId/money/allUID+qty. Private credentials загружаются только при этом explicit root запуске через существующий SDK. Без execute flag отказ до config/credential/HTTP/native. No blind source rebind.

Reuse: `economic-route.py` Actor/GuardedNative/request/move/paid/enter/exit/heartbeat/cleanup и `gameplay-probe.py` NativeClient/owner IPC/lease. Дополнительный deadline проверяется **после await**; обе race envelopes записаны под own command locks до первого poll. Original phases и replay phases собираются только из bounded current owned world log (≤512KiB); no old log timeout PASS. Обеим fresh ACK нужны correct operation/server/owner/sequence. Bounded25s command,600s total (120s reserved cleanup),180 commands/client, status0.1s,2s trace flush. Микрофон/PTT/Vox/recording/fault не включаются.

В `runs/native-...` CreateNew0700/private0600 сохраняются source/native step refs, barrier dispatch/ACK times, trace rows, итог/cleanup metrics. Source binaries/inputs проверяются повторно; stdout только status/failure/count/path/hash. При partial failure реальные side effects сохраняются, весь сценарий с прежним before не повторять автоматически. Success native не означает durable PG PASS: после cleanup/stop нужен отдельный production typed reader по TYPED_AFTER_PLAN, включая receipt/custody archive. Reader implementation/compile/actual SQL не выполнялись этим пакетом.

Подготовка: AST/helper CLI guards/source inspection; current base preimages, sealed captures, group-room relation, selected3UID и client exclusion проверены офлайн. Функциональные движения из новых initial anchors, actual overlap, обе mutations и durable after остаются непроверенными до root run/review. Полного T3 GO/Windows/native art acceptance здесь нет.
