# Проверка T4 на двух клиентах — подготовлено, не исполнено

Только копия t4-world-migration-r1, world627b1fae-7420-4177-9128-3ad5e7bab657. Candidate71/QA16. Перед runtime worldtables аф5c9… exact; два typed actorbaseline сохранены private.

1. Один rendered initial71: обычный вход/continue, view/snapshot, реальный frame readback, штатный exit. Проверить результат и сцену до дальнейших действий.
2. Ordinal1 — headless observer normalarrival/view/snapshot/wait, максимум432с. Не запускать третий клиент.
3. После фактического view/snapshot B: ordinal0 quote-transfer7 к фактическому publicId B. Confirm использует Token фактической сметы и explicit stableoperation из bank-fault-plan69.json. World был запущен с соответствующим development-only workfault seam.
4. После actualtrace S4_T4_ACK_FAULT_AFTER_ADOPTION: readonly read-ack-evidence с matching ownedworldlog. Требуется ровно два written characters, trace onlineRAMMatches, точные receipt versions/PG bytes. Сохранить исходный quoteToken/payload/op в private evidence. Неполученный ACK или остановившийся native route не объявлять PASS.
5. Остановить два принадлежащих клиента, restart того же мира без reset/reseed. Тот же confirm/op/token после reconnect. Readback доказывает один перевод/комиссию и неизменность UID; повтор не тратит/начисляет вторично.
6. Combat priorreceipt — отдельная адресная проверка: duplicate fireintent до создания Round не доказывает trusted combat readback. Рецепт уточняется по реальному serverpath; прогон/результат ещё отсутствуют.

Никаких fixtureprogress, forcepose, noAI, forcedReady, refund, стирания once/FAIL/сохранений. Native Windows и нагрузка не приписываются.
