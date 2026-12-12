# S3/T3 — staged perimeter14 storage traffic

Статус: **SOURCE-READY к независимому review; runtime НЕ ПРОВЕРЕН.** Только `work/s3-t3-load/service-staged`; active source, Unity, сцены, сохранения, БД, native/сервисы и нагрузка не менялись/не запускались. Исполнитель QA, не независимый reviewer. `CURRENT.md`, `docs/tasks/S3.md`, `agents/verification/AGENTS.md` прочитаны. Один proposed target — `tools/s3/load-clients.py`.

До первого load координатор явно принял новый mixed traffic profile **`perimeter14-fifo-storage-v1`**. Все50 сохраняют исходные localmove/view/bank, actual awake/input/frame/movement/online и30 designated в radius10; thresholds/ресурсы/длительность/health не изменены. Storage выполняют ord **0..10,21,32,42**:14/50; в smoke5 все5. Storage50 не заявляется. Старый all50 прямой ход к(4,6) исключён: это физическая точка Barrel, а не legal stance.

## Что меняет after

Фиксированный профиль принимает только actual Editor report SHA `f52f1d7cca61c0bdcbf440fdf5d94251c75cfce3e7a240264b88f4b4520ebb09`. Existing private report, current scene SHA и exact50 population row guards сохранены; неизвестный report/позы не получают прямой fallback. Для storage-role перед поездкой дополнительно проверяется actual observed local anchor: X в center±(.3+.08), Z в center±.08 и exact роль/центр.

FIFO вмещает до50, выдаёт1 grant. При исходном trigger раз в16 turn выставляет pending latch; следующий turn не теряет запрос. Пока grant нет, actor продолжает прежние localmove/view/nourish/bank, без ожидания lock/искусственного standstill. После grant выполняется настоящий путь:

- Нижний ряд0..10: observed X→Z−4→(9,−4)→(9,3.25).
- Восточные21/32/42: X9 на своём observed Z→(9,3.25).
- Затем общий(7.75,3.25)→(7.75,5.5)→(7.25,6)→(6.5,7)→owner stance(6,6).

Каждый шаг — обычный `move`, walking/tolerance.08. Точные прежние DepositPersonal→authoritative UID removal→WithdrawPersonal→same UID/quantity assertions сохранены. Никакого reset/teleport/fixture mutation. Возврат — reverse достигнутых waypoints к сохранённому observed local anchor, затем обычный localmove. `finally` освобождает grant после actual return; если вернуться не удалось, очередь закрыта для новых grant, failure не превращается в completed roundtrip. Partial/failed транзакции не скрываются: separate observed deposits/withdrawals, completed cycles и failure/return state.

Summary явно содержит профиль, configured/applicable/actual completed ordinals, счётчики реальных storage действий и очередь; per actor — роль/phase/pending/return, count, общий/max wait. `cluster_actual_*` по всем50 и designated30 остаются раздельными и прежними.

**Строгий дополнительный гейт:** фиксируется `measured_deadline = measured_at + args.seconds`. Только после actual reverse/обычного localmove записывается monotonic `storage_first_completed_at`; каждый applicable storage-role должен иметь timestamp≤этого deadline. Иначе `STORAGE_ROLE_CYCLE_NOT_OBSERVED`. Это исправляет P2, когда поздний `await sample()` мог позволить raw counter впервые увеличиться уже после600с. Исходный interval не продлевается; raw cycles/ordinals/deposits/withdrawals и after-deadline/drain counts выделены отдельно и не дают coverage. Для50/30 нужен прежний actual≥600с; smoke имеет собственный явно выбранный `--seconds`.

## Адресная проверка

Предыдущая frozen revision сохранена побайтно в `frozen-433466db/`; SHA её manifest `433466db2d4e6b14bcaac37b69167e6514bac3442e625cabb3025a36990a0142`. `timing-only.patch` показывает только P2 относительно прежнего after.

`before/` pin `0f864c17447c48a123c2272baa7971ea0aa70c6380ca41816950bc70bbfdc076`. `after/`, `changes.patch` и единственный `manifest.json` фиксируют поставку. Active в конце подготовки равен before. Корневой writer применяет только после того же независимого review и освобождения source окна; этот пакет не применяет себя в active.

```sh
python3 -B work/s3-t3-load/service-staged/prepare.py
python3 -B work/s3-t3-load/service-staged/check.py
python3 -B work/s3-t3-load/service-staged/check-geometry.py
python3 -B work/s3-t3-load/service-staged/check-timing.py
```

`source-checks.json`:60 адресных AST/pure Python checks. Полностью неизменны activity/input/motion/command/rest/nourish/CLI limits и run worker/sample/start_actor; cycle до storage, точные storage business calls/guards сохранены. Чистые extracted queue/control-flow проверки:50 slots/idempotence/FIFO/exclusive grant, pending latch, release после return, failure propagation, неуспешный return закрывает очередь и не увеличивает completed. `timing-checks.json`:25 targeted checks из фактического извлечённого source gate: return599/600/601 при неизменном deadline600, поздний sample605 и последующий completed drain610. Timestamp после actual return, boundary600 допускается,601 отвергается при rawcycles1; последующий rawlate цикл не перезаписывает first timestamp. Это проверка Python управления, **не mock gameplay PASS**. Staged `--help` exit0 с подставленным runtime root для чтения helpers; `run()` не вызывался, сеть/native не запускались.

`traffic-policy.json`: exact actual50 report и200 source bounds SHA;3 scene hashes одинаковы. Новые внешние сегменты не имеют expanded AABB overlaps. Между идеальной departure centerline и envelope других X±.38/Z±.08 тел min.740м при body diameter.700м; это узкий4см запас, без доказательства extra lateral deviation. На внешних полосах после своего tolerance.08 запас.140м. Максимум nominal radius9.849м, с.08 —9.929м. Сэмплы/AABB не заменяют Physics capsule sweeps, actual ground height или реальную динамику.

## Что ещё обязательно

Новый actual native5 smoke должен проверить **все5** storage-role поездок, высоты/коллизии/прочие движущиеся тела/возврат и current client/helper pins, затем строгий50/30≥600с с actual14 completed внутри interval. Новый ground/transit вне локальных certified corridors не проверялся Editor. Известный east approach ранее проходил другим маршрутом; новый traffic и tolerance.08 не имеют runtime PASS.

Ни 50active, ни Windows, ни8h, ни durable/recovery здесь не проверены. Прежняя nourish auto-shop ветка strict профиля сохранена буквально и её прямой путь отдельно не исправлялся/не проверялся;600с планируются на existing fresh20Food/8L, в8h rest-profile autoShop уже отключён прежней policy. Если фактически понадобится покупка/путь торговца, это отдельный известный gap, не подтверждённый этим пакетом. Нет фоновых процессов, goal или автоматизаций.
