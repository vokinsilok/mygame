Новая v3-копия wrapper для fixed `after-v3/TypedFinalCases.After.dll`. Frozen wrapper185lines41f6eec5…/manifesta27d09b7…/README и failed `after-composite-bd259afa…` не менялись. В новом Python только after-v2→after-v3, filename собственного manifest-v3 и `operations['10:list-quote']` по исходному UUID5. Эта quote уже исполнена: authentic native step11/operation b0d02aed-e8ef-523f-854e-f2e8d455c66e; native_steps и ACK не переписывались.

Причина отдельного after-v3: v2 actual readonly дошёл до77 checks и отказал на Lot.Version3 вместо actual4. Root выявил настоящий normalArrival HUD ACK между pending2 и Collect: ACK меняет publicpending на3, Collect завершает4. C# writer отдельно классифицирует точные сохранённые warning/quote/clock/checkpoint receipts; Python не разрешает неизвестные строки и не выдумывает ACK. Их проверки и final C# source review — пакет after-v3, не этот wrapper.

`composite-wrapper-manifest-v3.json` закрепляет исходный wrapper/manifest/README, старые failed input/observed/failure/helperoutput, actual successful A1summary96541bd6…/all78steps/2traces и прежние D1/prelist. OriginalD1fad5… и prelistc1fd… остаются whole FAILED. INPUT7leases/42extra runprefixedsteps и elapsed/continue контракт прежний. Required explicit reviewed aftermanifest64hex SHA, fixed after-v3 path, helper SHA, source/decoder/copied/actuallyloaded/pre-post checks и binding сохранены; ownmanifest не содержит afterconstant/null, автопоиска/rebind нет.

Подготовка: только AST/source guards + офлайн equality UUID5 metadata/actual quote ACK. Compile/SQL/apps/native/services не запускались; новые game actions не разрешены. Root сначала same review C#after-v3 + этого source, затем cache-only compile по README after-v3 и actual helperSHA. Остановленные world/common оставить остановленными; новое readonly выполнение использует те же реальные данные, failed capture сохраняется. Внутренний helper120с/subprocess150с/private0700/0600 и шесть ordinary roles прежние.

```sh
python3 work/s3-t3-finalcases/typed-staged/readback-final-composite-v3.py \
  --execute-owned-read-only --confirm-world-stopped \
  --helper-sha256 "${S3_FINAL_COMPOSITE_V3_HELPER_SHA256:?actual reviewed compiled after-v3 helper SHA}" \
  --after-manifest-sha256 "${S3_FINAL_COMPOSITE_V3_AFTER_MANIFEST_SHA256:?actual reviewed after-v3 manifest SHA}" \
  --before /Users/vokinsilok/DevGame/work/s3-t3-finalcases/typed-staged/runs/before-4667db4c2b9a4d708973eea622a64e8b/capture.json \
  --before-sha256 aee25371b46ca7b3f34b2f7e100c7ad2b4c6205c2dcc087f8670df2de80fd12d \
  --dissolve-native /Users/vokinsilok/DevGame/work/s3-t3-finalcases/runs/native-91ca2a29d1304717a4af345abf7446eb/summary.json \
  --dissolve-native-sha256 fad5e5aa17e3cf3b40e6e34d8a3ac19f2406324e733c352604ca6afe976b174e \
  --pre-race-native /Users/vokinsilok/DevGame/work/s3-t3-finalcases/runs/native-9679e4cb363d41b98f69c7eafcbae31c/summary.json \
  --pre-race-native-sha256 c1fd5424432cd802cf943a96b2613db3cdec238a735552e21940e09edec94877 \
  --native /Users/vokinsilok/DevGame/work/s3-t3-finalcases/runs/native-18cdd06187ce42fc8a70691e49056acc/summary.json \
  --native-sha256 96541bd61195f7c7c608a43a1d6cd1a197449131d11dd1012a595599b856c546 \
  --server-build-artifact /Users/vokinsilok/DevGame/work/s3-t3-integration/candidate-25-server13/BUILD_HASHES.json \
  --server-build-artifact-sha256 bc6047b5b066fee49a9a8bf8ec80bf5bd71ed814f99aa889b7532982308dc784
```

Новый output всегда `runs/after-composite-<UUID>`; прежний failed output не заменять. Binding содержит actual source/helper/input/step/trace hashes и исходные FAIL; whole combinednativePASS/T3GO не заявляются. Linux13 full956/GameAssembly root preflight остаётся отдельным authentic record, bootstrap5c86… один не различает Linux12/13. Сведения о native request/receipt reconstruction source-bound; raw outbound envelopes/full Wtx rehash не заявляются. Actual readonly verdict и новые classifying C# checks ещё не выполнены этой подготовкой.
