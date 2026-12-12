# S3/T3 R7 — staged terminal outcome CraftBandage

Только proposed source, **active не изменён, Unity/server runtime/БД не запускались**. Проверки этой поставки — чтение, source ordering, before/after SHA и текстовый diff. Не behavioral PASS. Нужен тот же независимый reviewer, затем coherent Mac/Linux и настоящий native R7. Исходный provenance QA packet остаётся отдельным неизменным артефактом; дополнительная QA v2 передаётся следом.

`staged.patch` меняет ровно S2SurvivalServer.cs и S3ActionAckServer.cs. `manifest.json`, `beforeSHA.txt`, `dependency-sha256.json` фиксируют preimages/after/dependencies. Root проверяет совпадение всех active preimage перед применением. Никаких новых сущностей/таблиц/форматов/store APIs/progress rules.

## Поведение

- В S3UiItemAction добавлены только Gather и CraftBandage. Первый успех/отказ из существующего FinishSurvival теперь может дойти до LastActionOperation/Result; остальных workshop actions изменение не касается. Craft start reservation сам success ACK не посылает.
- Matching live job/request обрабатывается синхронно прежней веткой SurvivalIntent и остаётся pending. Несовпадающий payload получает reject. Проверки auth/owner/Guid/enum/bodyPart и Busy/rate guard сохранены.
- Только CraftBandage направляется в resolver до mutable workbench checks. Resolver захватывает player/client/Authority/body/pending references и держит Busy. Сначала читает receipt `D(C,"complete")`; после каждого await проверяет ту же живую session/owner/Authority. Действительный terminal outcome отдаёт сохранённый success для **C**, без proposal/нового таймера/списания/проверки inventory result UID.
- Actor и action/item/target/bodyPart связывает существующий `ValidateSurvivalReceipt`. C* не принимается как terminal лишь по UUID: новый S3 terminal имеет ожидаемый event-receipt commit ID/version1; совместимые pre-S3 terminal receipts распознаются по уже существующему сохранённому terminal message «Бинт изготовлен». Reservation message иной. Это позволяет отличить случай, когда C* UUID был использован как чей-то новый reservation request, и сохраняет старые завершённые S2 receipts без S3 events. Никакой новый binary schema не вводится.
- Если terminal нет, но есть валидный C reservation и нет matching live job, возвращается reject «Изготовление прервано или не завершено…». Материалы/состояние не меняются, таймер/результат не создаются. PrepareCharacter уже отменяет reserved Craft при admission; cancellation уже сохраняет материал. Наличие/отсутствие готового Bandage не используется как доказательство.
- Только при отсутствии обоих receipts начинается новое изготовление: прежний доступ к верстаку и S2Rules.StartCraftBandage, исходные15с×skill. После lookup проверяются сохранённые references/body/движение/ранение; после durable reservation снова проверяется захваченная session и отсутствие отмены/замены. Новый job не прикрепляется к закрытой либо изменившейся сессии. Отмена после reservation передаёт Busy существующему CancelSurvivalJob, а finally не снимает его чужую блокировку. Close ждёт Busy и сам сохраняет отмену при disconnect.

Durable commit/retry и существующий recipe completion не заменяются. C reservation фиксирует только закрепление ткани; success относится к C* completion. Уже съеденный/переданный/проданный результат не отменяет terminal receipt. Async resolver целиком пока не скомпилирован Unity и не проверен runtime; source checks не доказывают гонки/lifetime.

## Обязательный настоящий retest

Новый обычный actor8/9, только реальные Gather/движение/свои leases, без seed/reset/heal/refill/AI выключения. Изолированный т3-r1, общий deadline≤15мин/команда≤30с. Новая coherent сборка должна включать продуктовый patch и отдельный QA v2, исходные SHA фиксируются перед run.

1. First Gather даёт exact operation/result ACK после настоящего ненулевого timer и один ресурс/event; first Craft C1 даёт ACK только после15с×skill completion, ткань2 уничтожена и Bandage1 создан один раз. C1/C1* — разные receipts.
2. Продать именно crafted Bandage UID обычному NPC через реальный quote/price. Закрепить фактическую сумму и TradeXP отдельно. Выйти из верстака через обычные network waypoints, HandsFood даёт другой LastAction op. Same C1/item → сохранённый success, новый owner NV переход на C1/1, никакого нового timer/расхода/XP/UID. Result UID уже отсутствует в inventory. Никакого direct delete.
3. Собрать дополнительно **новую** Cloth2, начать новый C2. Helper возвращает только nonterminal pending_observed при ActionEnds>0, не success. Немедленно закрыть свой native/lease **до** окончания таймера, reconnect тем же аккаунтом/publicID. PrepareCharacter/Close должны отменить reservation и сохранить Cloth2. Если completion успел до disconnect, это отдельный failed interruption attempt, не сбросить его ради passed.
4. Вне верстака same C2/item → свежий reject2/no timer/no result, новая Cloth2 цела, никакого revived job. После cleanup root typed readback: C2 reservation1, `D(C2,"complete")` отсутствует, материал/UID/XP точны; C1* completion1/Craft event1, результат реально продан, все receipt payload/actor bindings корректны. Matching pending retry не ускоряет job; changed payload/foreign owner отвергаются.

Это план, не выполненный результат. Не подтверждены disconnect barrier timings, lookup cancellation race, server crash/recovery/load/soak/Windows. Вспомогательный pure-stub черновик не исполнялся и исключён из evidence по уточнению координатора; реальный R7 не подменяется моделью if. Общий T3 HOLD.

Сборка текстового packet (без game/test imports):

```sh
python3 work/s3-t3-economy/craft-replay-staged/assemble.py
```
