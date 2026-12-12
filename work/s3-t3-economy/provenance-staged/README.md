# S3/T3 — staged личная добыча, изготовление и квестовая цепочка

Подготовлены QA helper patch и отдельный native runner. **Не применено, не скомпилировано, не запущено.** Игра/сервисы/сеть/БД/тесты не использовались; active source не менялся. Текущий продукт имеет два ACK blocker ниже. До writer/reviewer handoff и согласованных новых Mac/Linux запуск запрещён. Это продолжение того же T3, не новый gate и не PASS.

## Минимальный hook-контракт

Обычный ещё не использованный ordinal8 (либо явно9) существующего t3-r1, kind=economy-basic, без world-owner/group/completed intro. Initial money10000 и starter/Cloth6/Metal6 — объявленная synthetic fixture, не earned progress. Owner0, fault actor4 и будущие экономические1/2/3 не затрагиваются. Существующая lease не вытесняется.

Prepared chain: `zastava-supply` → `zastava-workshop`. Первое требует Cloth2 и даёт money150/GeneralXP100/Bandage2/TraderRep10; второе требует **лично добытый после accept Metal3** и даёт money250/GeneralXP200/GatheringXP50/RegistrarRep10/access `zastava-supply-repeat`. Objective schema берётся из настоящего owner view после accept; при отличии от подготовленного определения runner останавливается.

Нужны ровно два добавленных helper action:

- S2Action.Gather=6, source_index0 у(-8,.03,−12) даёт Cloth2; source_index1 у(8,.03,−15) даёт Metal2. Реальный target — ulong index0/1; клиент не передаёт произвольный source UID. Authority сама вычисляет `S1InventoryCatalog.DeterministicId(world,"s2-source-"+index)`, проверяет дистанцию2.5м, stock/Busy/состояние. Исходный stock5, успех расходует1; текущее наличие/обычная регенерация не подменяются. Время5с×actual Gathering multiplier.
- S2Action.CraftBandage=7 с UID **новой** Cloth2 из owner inventory. Обычный доступный верстак S2WorldLayout(−4,.03,8), station radius из продукта. Start закрепляет ingredient под C, terminal commit — `DeterministicId(C,"complete")`; результат `DeterministicId(C,"result")`, Bandage1. Время15с×actual skill multiplier, не QA zero-duration.

ExpeditionAction не нужен. Helper посылает настоящий S1Player.Request(S2Action,item,target,operation), один раз на production-команду, без автоматического retry/подделки результата. Его изменения ограничены whitelist+source_index0/1, наблюдением ненулевого ActionEnds/ActionDuration и owner LastActionOperation/Result. Прежние weapon/fire helper blocks неизменны; product/progress/server rules этим QA patch не меняются.

## Запланированный реальный маршрут

Вход/выход мастерской через обычные network waypoints (0,2.4)↔(0,5.2), далее trader(−1.5,6), внутренний проход(0,8)→workbench(−4,8). Существующий Actor.move подтверждает фактическую authority Position и рост accepted network input sequence, не teleport. Стартовая геометрия/проходы всё ещё требуют настоящего run; блокировка движения — failure, не перенос игрока.

1. Accept supply, выйти, Gather Cloth2 source0. Первый успех требует нового exact owner NV и завершённого ненулевого timer; новое UID/qty/template берётся из фактического view. Явный sameG replay обязан показать новый ненулевой server timer cycle и неизменный inventory/money. NV совпадает со старым G/1; **нового owner transport ACK не заявляется**. Однократность stock/event/XP окончательно подтверждается typed readback.
2. Вернуться, submit **собранный UID** Cloth2, same submit operation replay без второго уничтожения. Complete150 и replay без второй выплаты. Claim Bandage1 из права2, replay без дополнительного UID, claim оставшегося1.
3. Accept workshop. Попытка сдать synthetic baseline Metal1 должна получить provenance reject; затем новый view подтверждает неизменность baseline6 и прогресса. Эти старые материалы не объявляются добытыми.
4. Реальный Gather Metal2 два раза на source1, каждый с отдельным stable operation/result UID и явным Gather replay. Реальный Gather ещё Cloth2 на source0 с replay. Все события происходят при активном workshop run; eligibility/provenance позднее читает root.
5. В мастерской CraftBandage из последней **новой** Cloth2. Нужны настоящий timer/новый exact operation ACK, исчезновение ingredient UID и новый Bandage1 UID. Craft не объявляется выполнением Metal objective: подготовленной Bandage/Craft цели нет. Это отдельный фактический Craft event/provenance в том же личном run.
6. Для проверки replay C после завершения отдельный настоящий HandsFood меняет LastAction NV. Same C/item отправляется повторно; только новый owner переход обратно на C/1 без нового timer и без расхода может подтвердить saved success. Если его нет за5с, helper возвращает **production_replay_ack_unavailable**, а runner записывает конкретный gap, не старый ACK. Наблюдение ограничено5с внутри общего30с envelope, gameplay-время не сокращается. Такой gap даёт exit2 после сохранения evidence/cleanup; это не PASS.
7. Submit MetalA2 + MetalB1 у trader, replay каждого submit без второго уничтожения; MetalB1 остаётся. Baseline Metal6 и Cloth6 сохраняются. Complete250+replay, доступ к repeat. Финальные money10400, GeneralXP earned delta325/Gathering70/Crafting5 и rep10/10 ожидаются **по продуктовым defaults**; точных XP в owner projection нет, поэтому native не выдаёт их за измеренные. Итог проверит root typed readback.

Metal source находится рядом с живой AI-зоной. Не отключать/не reset AI, не лечить actor и не пополнять stock ради passed. Реальная угроза, нехватка места/материалов/stock, плохая геометрия или отказ authority останавливают сценарий с сохранением private failure. Повтор не сбрасывает персонажа.

## Обязательные продуктовые зависимости

**Первый Gather/Craft ACK пока отсутствует:** прочитанный S3ActionAckServer.S3UiItemAction разрешает только Hands/Equip/Use, поэтому вызов AckS3UiAction из FinishSurvival не доходит до owner NV для Gather/CraftBandage. Этот QA patch whitelist сервера не расширяет. Runner ещё **до login/native/network** проверяет SHA предоставленного reviewed ACK source и явное присутствие Gather/CraftBandage в фильтре; текущий source даёт `PRODUCTION_GATHER_CRAFT_ACK_CONTRACT_NOT_READY`, не расходуя ordinal8/stock.

**Craft reservation ≠ terminal success:** StartSurvivalCraft находит старый C reservation receipt и возвращает Say без нового ACK/таймера; сам C не доказывает завершение. Product writer/reviewer должен связать terminal outcome с receipt `DeterministicId(C,"complete")`, actor/payload и matching pending job, не с наличием готового UID (его могли передать/использовать). Простого success ACK по старому reservation недостаточно. Эта поставка не чинит server и не принимает такой обход. Отдельный staged product fix поручен координатором; до его review/integration/coherent build runtime блокирован.

## Артефакты, проверка и запуск после release

`staged.patch`, `manifest.json`, `beforeSHA.txt`, `source-sha256.json`; копии before/after. Корень patch — DevGame. Два файла: существующий S3GameplayProbe.cs и новый tools/s3/provenance-route.py. Сверить каждый preimage до применения, сохранить существующий .meta. При чужом изменении active helper сначала rebase, не перезапись файла. Source/enum/точки мира/NGO204 сверяются без импорта приложения:

```sh
python3 work/s3-t3-economy/provenance-staged/assemble.py
```

Это только сборка текстового patch, SHA и AST; никаких приложений/Unity/тестов/БД. --help staged-копии не запускался: её root-relative импорты рассчитаны на применение в корень.

Только после product fix/reviewer ACK, source-window release и согласованной сборки, при уже запущенном координатором собственном t3-r1:

```sh
python3 tools/s3/provenance-route.py --run t3-r1 --route-id personal-provenance-v1 --ordinal 8 --client '<absolute coherent DevGameS3 executable>' --client-sha256 '<64hex нового binary>' --ack-source-sha256 '<64hex reviewed S3ActionAckServer из этой сборки>' --seconds 900
```

Никаких seed/create/reset/DB команд runner не содержит. Deadline≤15мин, отдельная команда≤30с, cleanup reserve35с. Private output `work/s3-t3-economy/provenance-native/<execution>/`, файлы0600/dirs0700. Только собственный native/lease cleanup; controller/world остаются координатору. Credentials передаются существующим NativeClient через private environment/IPC, не печатаются. Summary содержит counters/balance/UID hash и честные gaps, `runtime_fragment_pass=false` до отдельного typed подтверждения, `t3_go=false` всегда.

После cleanup `root-typed-readback-required.json` требует production Format6/store/receipt decode: каждый G имеет один ledger/world receipt, deterministic result/event UID и harvest write, provenance ProducerId/ObtainedUnix/EligibleRunIds; submit уничтожает3 собственных Metal и оставляет1, baseline synthetic металл не получает eligibility; rejected submit отсутствует; C и C* различаются, Craft event/provenance относятся к terminal commit, ingredient retired; reward rights/частичные claims/XP/access/rep однократны. Raw actor IDs/receipts только private. Без этого provenance/XP/replay не объявляются passed. Не проверены interrupted Craft reservation outcome, target damage, recovery/load/soak/Windows; они не маскируются настоящим Gather/Craft.
