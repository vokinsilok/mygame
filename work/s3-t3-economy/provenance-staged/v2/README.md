# S3/T3 provenance QA v2 — C1 terminal и C2 interrupted-only

Отдельная delta к неизменному QA v1 `../staged.patch` SHA39cc43279def2ab4edd8bdd31dfd3ad6770cde4949abc18bd5982fc672729306. Меняет **только** S3GameplayProbe.cs и tools/s3/provenance-route.py. Ранние v1 артефакты не переписаны. Before этой delta — **v1 after**, не текущий active helper. Полные конечные копии — after/. `manifest.json`/beforeSHA/dependency SHA фиксируют порядок.

Product R7 SHA707f085996aaf06a6fa00ed858687030b081e29e5743c747a00ca077255b1beb уже SOURCE-READY по тому же reviewer и применён root в двух product файлах. Их текущие SHA должны совпадать с **after**, откат к прежним before запрещён. Active QA helper пока остаётся v1 original preimage. Интеграция: сохранить текущий product after → QA v1 → QA v2 либо взять точные конечные QA after копии после всех preimage checks. Нужен один coherent Mac22/Linux9 или более новый candidate по решению root. Старый Linux8/manual preview не содержит этого ACK-контракта; source SHA на диске сам по себе не доказывает версию запущенного мира.

## Что добавлено

Первый C1 по-прежнему изготавливается из настоящей новой Cloth2 у верстака, с ненулевым15с×skill и завершённым result/ACK. Затем **именно созданный Bandage UID** продаётся NPC через shop-sale-quote→shop-sell; фактический положительный Total, отсутствие UID и деньги сверяются, same sale operation replay не платит второй раз. Никакого direct delete. Выйдя из верстака обычными waypoints(0,5.2)→(0,2.4), настоящий HandsFood создаёт другую LastAction пару. Same C1 с исходным ingredient UID должен дать **новый owner NV переход на C1/1**, без нового timer/result/XP. Crafted result к этому моменту уже отсутствует в inventory, workbench недоступен по расстоянию. Неизменное старое NV не выдаётся за свежий ACK.

Для C2 собирается дополнительная **новая** Cloth2 на production source0 с отдельным operation/event/UID и обычным Gather replay. В мастерской посылается C2 с `stop_after_pending=true`, разрешённым только для нового CraftBandage. Helper отправляет один настоящий Request и возвращает `production_pending_observed` лишь при наблюдаемом owner ActionEnds>0; response имеет `terminal=false` и **никакого success result**. Если C2/1 уже появился до terminal completion, статус `production_premature_success_ack` заставляет runner отказать. Для штатного прерывания требуется не менее8с остатка настоящего таймера.

Runner немедленно закрывает **свой** client/lease, проверяет cleanup, затем reconnect тем же ordinary account/publicID через существующий Actor.boot(reconnect=True). При изменившемся publicID или занятости lease — failure без вытеснения. Close/PrepareCharacter отменяют C2 reservation; полный UID/parent/template/qty/H/M inventory и деньги сравниваются с состоянием до C2, Cloth2 цела. Выйдя из верстака, same C2/item должен дать **fresh reject2**, никакого timer/result/расхода. Отсутствие reject ACK здесь — failure, не мягкий gap. Если C2 успел завершиться до disconnect, это failed timing attempt; персонаж не reset и время не подкручивается.

У completed C1 отсутствие fresh ACK пока фиксируется старым явным v1 диагностическим gap за5с/exit2, никогда PASS. У C2 обязательны фактические pending/reconnect/reject. Полный runtime вердикт требует обеих веток и post-cleanup typed readback. Дополнительный живой matching C retry остаётся pending по product source; forced cancellation/lookup races этим сценарным timing не подменяются.

## Изменившийся typed план

Вся исходная личная chain supply→workshop, реальные Metal2+2/submit2+1 и reward replays сохранены. Добавлены C1 sale metadata и C2 exact operation/ingredient mapping, captured pending response и expected absence `D(C2,"complete")`. По defaults итоговые **earned deltas**: GeneralXP335/GatheringXP75/CraftingXP5/TradingXP5; money400 + **actual** NPC sale Total, trader reputation10+floor(Total/1000), registrar10. C2 completion отсутствует и Craft XP не даёт. Это ожидаемые значения из источника, а не наблюдённый XP: owner projection точного XP не передаёт.

Raw crafted provenance после NPC sale может быть правомерно удалён из active progress. Root должен читать `s3-history-provenance` reason npc-sale и ProofBefore/RetiredQuantity вместе с неизменным Craft event/receipt; runner не требует оставления уничтоженного active proof. Для C2: reservation C2 один, C2* отсутствует, нового Craft event/result нет, новая Cloth2/UID сохранена. Для C1: C1/C1* по одному, Craft event один, sale receipt один, actual price и trade reward однократны, replay после исчезновения result UID без дубликата. Остаток лично добытого Metal1 и baseline synthetic Metal6/Cloth6 сохранены; новый C2 Cloth2 остаётся отдельно. Native folder/lease evidence включает две свои sessions и обе cleanup metrics.

## Подготовка и будущий запуск

Выполнены только AST/source/diff/hash проверки. **Нет compile/runtime/сети/БД/Unity/тестового запуска и нет PASS.** Parent всё ещё выбирает coherent candidate и штатно закрывает прежние процессы. QA v2 active source не меняет. Нельзя запускать v2 прямо из staged after/: root-relative импорты рассчитаны на применение в корень.

```sh
python3 work/s3-t3-economy/provenance-staged/v2/assemble.py
```

После согласованной интеграции и сборки команда остаётся v1 с SHA нового binary и **reviewed product after** ACK source:

```sh
python3 tools/s3/provenance-route.py --run t3-r1 --route-id personal-provenance-r7-v2 --ordinal 8 --client '<absolute coherent DevGameS3>' --client-sha256 '<64hex binary>' --ack-source-sha256 '<64hex S3ActionAckServer after>' --seconds 900
```

Неиспользованный ordinary8 либо явно9; owner0/actor4/123 не затрагиваются. Никаких seed/reset/heal/refill/отключения AI/настройки нулевого времени. Movement — настоящие accepted network inputs по тем же entrance waypoints; опасность у Metal/stock/вес проверяет authority. Bounded deadline≤15мин/cmd≤30с/cleanup reserve35с, private0600/dirs0700. Только свои native/leases; world/controller не останавливает runner. Не подтверждены target damage, forced disconnect barriers, pending cancellation races, process crash/recovery/load/soak/Windows. Общий T3 HOLD.
