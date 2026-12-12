# Адресное продолжение partial actor8

**Только STAGED, runtime не запускался.** Исполнение ждёт отдельного разрешённого root окна и нового coherent Mac/Linux с reviewed Close fix. Active files, сохранения и прежние evidence не менялись; приложений/Unity/сервисов/SQL/тестов не запускалось. Это не универсальный resume и не fresh полный runner8.

`followup8.py` делает один обычный новый admission actor8 в прежний `t3-r1`; ordinary lease guard не вытесняет занятую сессию. Затем только:

1. Тот же owner PublicId, current money10151 и exact core всех UID/полей совпадают с последним partial. Workshop — тот же actual run с прежним objective count0. Actual ActionEnds0/WeaponAction−1 обязательны.
2. Exact старый C2 + собственная Cloth2, `saved_replay=true` → **fresh C2/2 owner NV transition**, без нового timer/UID/расхода/денег. Old ACK не считается подтверждением; helper guard не меняется.
3. Обычное сетевое движение от front через `(0,2.4)→(0,5.2)→(-1.5,6)` существующим `services`; submit собственных MetalA2 и MetalB1, оба с replay; complete250 и replay. Должны остаться MetalB1 и synthetic seedMetal6, Cloth2, точный ожидаемый core; money10401, следующая repeat-chain доступна, наградных items pending нет.

Все пять Gather, Supply, C1 Craft/продажа/повтор **не вызываются**. C3 не добавлен. Вызываются существующие `ProvenanceRoute.intent/services/submit/complete`; fresh `execute()` нигде не вызывается. Новые read-only view labels включают уникальное имя попытки; mutating submit/complete сохраняют прежний namespace `personal-provenance:provenance-native-r1:8:<old-label>`. UUID старого C2 берётся из actual seq14 control, cloth/metal UID — из разности exact before/after соответствующих Gather artifacts; workshop ID — из actual `accept-workshop` response и сверяется с current view.

## Связь с фактическим partial

Заморожен partial summary SHA `e2a5719b3a6a6d5b7f1563e8afd838552d63bd78fbd909ecc9ad78b01f007f48`: failure `NATIVE_PROBE_FAILED`, step `8:C2-reservation-only-replay-reject`. Фактический summary содержит **31 check-name /164 успешных check invocations**, а `private-steps` —209 успешных command rows, не38. Оба transports подтверждают lease cleanup/native exit0. Полный фактический checks map и22 нужных старых JSON artifacts связаны SHA в приватном `linked-inputs.json`; source before==after, C1 sale1, C1 fresh replay ACK gap=false. Сохранён и исходный readonly before44 actor8 SHA `23016f57…` для последующего typed proof.

Seq14 helper остановился локально на `PRODUCTION_ACTION_ALREADY_PENDING` до `player.Request`; старый ACK принадлежит Gather5. C2 reservation существовал и Cloth2 сохранилась при reconnect, но C2 reject тогда **не был отправлен/доказан**. Здесь old successful C2 pending sample, failed control/status и current material/core обязательны; никакого нового reservation под старым C2 нет.

До создания native процесса проверяются immutable artifacts/source/bundle/build/runtime namespace и существующий lock. **Current owner core** получить без SQL или нового native view невозможно: он проверяется сразу после normal admission и до C2/quest мутаций. Init/view не объявляются pre-native current-state proof. Несовпадение core, identity, исходного workshop count или timer приводит к отказу. Ни bootstrap owner, ни ordinary9 не используются.

## Обязательный новый build/runtime

Root передаёт SHA-frozen новый `BUILD_HASHES.json`, соответствующий `source-hashes-before-build.json` и **новый** current owned controller `runtime-SESSION-N.json`. Проверяются:

- NGO204, Character6/Corpse3, compile_pass обоих builds, MacN>23/LinuxARM64rN>10; fixed `S1Dedicated.cs` SHA `652bd1bb9aec55a76fd99812147fc4f91b6a7ae75015a44b0bc9f6ec9b4f3224` в current source и source snapshot. Остальные approved dependencies остаются заморожены. При дополнительном source изменении нужен адресный review/rebind; автоматического принятия SHA нет.
- client executable SHA из нового coherent manifest и реальный Managed Assembly-CSharp.dll; серверные executable/GameAssembly.so/global-metadata.dat и точный readonly controller mount `Builds/S1/linux-arm64`. SHA одного Unity executable сам по себе недостаточен: он может сохраняться между сборками, поэтому сверяются и game-code artifacts.
- source manifest SHA связан с build manifest; actual source совпадает со snapshot. Новый приватный runtime принадлежит exact `t3-r1` run/server/profile204, имеет live PID, canonical world log600 и bounded READY строку. Runtime artifact должен быть создан **после** build manifest и после старого failure. Старый Linux10 runtime отказывается. Это связывание с обычными owned controller artifacts, не новая серверная attestation/RPC схема.

После сбора root **в отдельном разрешённом окне**, подставив реальные пути/SHA/build names:

```sh
python3 -B work/s3-t3-economy/c2-followup/followup8.py --execute --run t3-r1 \
  --client "$COHERENT_MAC_CLIENT" --client-sha256 "$COHERENT_MAC_SHA" --client-build Mac24 \
  --server-build LinuxARM64r11 \
  --build-manifest "$COHERENT_BUILD_MANIFEST" --build-manifest-sha256 "$COHERENT_BUILD_MANIFEST_SHA" \
  --source-manifest "$COHERENT_SOURCE_MANIFEST" --source-manifest-sha256 "$COHERENT_SOURCE_MANIFEST_SHA" \
  --world-runtime "$NEW_OWNED_WORLD_RUNTIME" --world-runtime-sha256 "$NEW_OWNED_WORLD_RUNTIME_SHA" \
  --seconds 300
```

Имена Mac24/Linux11 приведены как ожидаемый следующий candidate, существование этих сборок не заявляется. `--help` ничего не импортирует/не запускает. Без `--execute` runner отказывается. Пока согласование запуска pending, эту команду не выполнять.

Общий бюджет120..600с, default300; каждый IPC≤30с, отдельный cleanup reserve35с. Heartbeat/accepted movement/operation binding/Busy retry и cleanup взяты из существующего economy Actor. Работа только со своим одним native/lease; общий controller не стартует и не останавливается. Существующий `.provenance-route.lock` открывается readonly, old private/control/evidence не переписываются. Новые собственные native IPC создаёт штатный NativeClient. Если был частичный **новый** followup, не запускать его вслепую второй раз: строгий core guard после submit/complete откажет; если C2/2 уже есть в owner NV, fresh-ACK baseline guard также откажет. Нового общего resume framework нет.

## Evidence и оставшиеся границы

Новые `runs/followup8-<UUID>/` и native IPC приватны700/600. Summary содержит counters, exact money/UID hash, operation UUID и hash links, без account/password/tickets; raw final core/NV/C2/quest args и transports — только private evidence. До и после проверяются source SHA/неизменность старых artifacts. `root-typed-readback-required.json` связывает original before44 + partial22 artifacts + actual new quest requests/final core; полного after typed PASS до реального PG readback не обещает. Exact XP не выводится из owner level/NV.

Холодный новый dedicated создаёт NV0 независимо от Close fix. Поэтому успешный sameC2 здесь докажет terminal outcome старого cancelled reservation и окончание сохранённой цепочки, **но не тёплую очистку timer в Close**. Warmfix/C3 на сохранённой Cloth2 либо fresh ordinary9 полный сценарий остаются отдельным будущим адресным retest. Target damage, AI/stock, disconnect race, recovery/load/soak/Windows не проверяются. S3/T3 GO не выдаётся.
