# S3/T3 — staged fault retest R5/R6

Подготовлен исполнимый QA-фрагмент; **patch не применён, C# не компилировался, игра/сервисы/сеть/тесты не запускались**. AST трёх Python-файлов разобран без импорта. R5/R6 и общий T3 остаются HOLD. Активное source/native/UI окно принадлежит координатору.

## Применение и исходные SHA

Сначала применить product v2 `work/s3-m700/review-fixes/staged.patch`, SHA256 `44a42776d5d8bd4988c31ecfac0a8c32c1c8761251fcf8540a26d569a08ca929`. Затем сверить **каждый** preimage из `beforeSHA.txt` и отсутствие новых файлов, применить этот `staged.patch`. Его SHA и полный набор before/after — в `manifest.json`; первоначальные active SHA — `initial-active-before-sha256.json`, последние — `active-before-sha256.json`. `integration-base-sha256.json` отличается от active у S1Dedicated: QA накладывается на **after product v2**, а не на старый active. Независимые правки координатора manualInput/ui_pointer/ui-button button_name сохранены в staged; см. `rebase-note.json`. Не применять поверх несовпадающих исходников без адресного rebase.

Полные копии исходников находятся в `before/` и `after/`; корень путей patch — DevGame. Новые файлы: server `S3QaWeaponFault.cs` с отдельным `.meta`, runner `tools/s3/weapon-fault-route.py`. Остальные изменения — четыре hooks, расширение действующего helper и optional параметр существующего controller. Normal Store/APIs не меняются. Продуктовый S3EventsServer принадлежит M700 v2 и в этом patch отсутствует.

После source-window release нужны **новые согласованные Development Mac/native + Linux dedicated** с product v2 и QA patch, NGO204, Format6. Изменять либо останавливать нынешний controller/native0 до release нельзя. Новую инструментированную сборку не публиковать как обычный release.

## Механизм и защита

Один `IOException` бросается только **после успешного настоящего** `store.CommitWorldAsync(F)` внутри существующего uncertainty retry. Следующая попытка использует тот же immutable WorldTransaction. Для инъекции одновременно требуются Development/Editor и `Debug.isDebugBuild`, `DEVGAME_SYNTHETIC_TEST=1`, явные локальные env и CLI с одним F, purpose `devgame-s3-qa-v1`, ненулевой run32hex, совпадающий QA server/world namespace, локальный common5280 и actor из плана ordinal4. Обычный default server отвергнут. Нет remote activation или нового способа обойти авторизацию.

Проверяется typed receipt Fire (int action + три float aim + BinaryWriter string), actor, F, `!Replayed`, M700 в сохранённом state с Closed/Spent и действительный `s3-event-receipt` WorldAction/fire в том же request. Не подходят произвольный платёж либо просто UUID. Отдельно только один первый успешный ACK L/LoadFixedRound подавляется после реального commit. При выключенных флагах hooks не вмешиваются; Release wrappers — no-op.

`S3_QA_NATIVE_TRACE` пишет ограниченные JSON-строки в **уже захватываемый stdout/world.log**: version/run/server/time, instance/sequence, actor hash, operation/action/payload hash/result, replay и launch SourceOperation. Ключей/билетов/connection strings нет. Лимит 4096 строк и 512 intent contexts; отказ от инъекции/подавления при исчерпанном trace budget. Новых Docker binds, пользователей либо файловых прав на сервере нет.

Существующие два журнала при чтении были regular/current uid/nlink1, 0600 в logs0700, размером 4267609 и 587496 байт. Collector проверяет эти свойства заново, начинает с EOF, читает только новые данные, отбрасывает все строки без QA-маркера. Начальный размер ≤128MiB, общий incremental scan ≤32MiB, строка ≤8192 байт, ≤4096 QA-строк. Идентичность/instance/монотонный sequence/свежесть ≤30с проверяются до записи. Только выбранные строки передаются в собственную native-папку 0700 отдельными файлами 0600, затем обновляется context. Весь world.log не копируется и не печатается.

Новый helper `kind=weapon-action` разрешает OpenBolt/CloseBolt/LoadFixedRound/Fire и один настоящий `player.Request(ExpeditionAction, aim, operation)`. Он не повторяет запрос. Первый Fire использует настоящий camera.forward; сохранённый aim возвращается для точного replay. Карта NGO204: Fire4/OpenBolt8/CloseBolt9/LoadFixedRound10; AimWeapon11 исключён. Runner использует именованную карту, `assemble.py` сверяет её непосредственно с enum ExpeditionAction и ProtocolVersion исходников без импорта приложения.

Для каждого вызова фиксируются baseline trace sequence и **оба значения owner NV до отправки**. Свежая строка exact operation/action/payload/result выше baseline подтверждает серверный исход: `fresh_server_ack_trace=true`. Совпадение owner LastWeaponOperation/Result отдельно отражает `owner_nv_matches`. `owner_nv_changed` означает, что после отправки наблюдалось отличие NV от исходной пары; `transport_transition_observed` требует наблюдаемого изменения на точную подтверждённую пару. Before/after включены в ответ. Точный replay F может повторно записать прежнее F/1 на сервере без передачи того же значения по NGO: тогда свежий server ACK trace и совпадение NV подтверждают replay outcome, а **owner_nv_changed=false/transport_transition_observed=false**, нового owner transport ACK не заявляется.

Для намеренно потерянного ACK отдельно возвращается `weapon_action_ack_lost` и `fresh_server_ack_suppression_trace=true`; `fresh_server_ack_trace=false`, совпадение с L/1 и owner-переход отсутствуют. Повтор L после смены рук/сна обязан дать свежий server trace **и** наблюдаемый переход прежнего другого NV на L/1. Обобщённого `ack_observed` у weapon-action нет; статусы confirmed/rejected означают доказанный серверный исход с подходящим текущим owner NV. Фиксируются любой наблюдавшийся таймер и maximum ActionEnds. Прежний `kind=fire`, S2 UI ACK и policy не меняются.

## Запуск координатором после release

Использовать уже подготовленный изолированный stand с seeded population, не создавать/обнулять fixtures. Ordinal4 должен быть неиспользованным society-ready: money100000, без группы/runs/rewards/M700; иначе runner завершится с ошибкой **без reset**. Ordinal0 и будущие хозяйственные1/2/3 не запускаются и не изменяются.

1. После применения и согласованной сборки создать только локальный план. Это отдельная команда без сервиса/native/DB:

   ```sh
   python3 tools/s3/weapon-fault-route.py prepare --run standt3-r1 --case-id r5r6-v1
   ```

   Она печатает путь private `weapon-fault-plan-<32hex>.json`, содержащий F/L и actor4. Повторное создание плана запрещено. Для нового case после неуспешного расхода actor4 потребуется отдельное решение координатора; переименование case не очищает персонажа.

2. Штатно завершить прежние собственные native/controller **после освобождения окна**. Запустить существующий lifecycle с планом, без `--prepare-population`, без seed/reset. Этот controller сам включает нужные env и добавляет локальный CLI target F; обычный запуск без плана остаётся прежним:

   ```sh
   python3 tools/s3/run-isolated.py up --run standt3-r1 --qa-weapon-fault-plan '<путь private плана из шага1>'
   ```

   Держать controller открытым. Его новый закрытый `runtime-*.json` содержит совпадающие run/server/NGO204 и qa_weapon_fault {F,L,ordinal4,case}. Выбрать именно этот файл. Один серверный процесс используется на весь прогон: once-флаги не переживают restart, поэтому restart в середине сценария не разрешён.

3. Запустить ordinal4 headless с SHA **фактического нового** Mac executable и новым runtime-файлом:

   ```sh
   python3 tools/s3/weapon-fault-route.py run --run standt3-r1 --case-id r5r6-v1 --client '<absolute DevGameS3.app/Contents/MacOS/DevGameS3>' --client-sha256 '<64hex нового binary>' --world-runtime '<absolute private runtime-*.json>' --seconds 900
   ```

   Общий deadline ≤1200с (default900), отдельная команда ≤30с, резерв cleanup35с. Lock ограничивает runner одной копией; существующая lease actor4 не отзывается. Collector должен увидеть `armed`, а не старый фрагмент журнала. Не вводить F/L вручную либо через чужую сессию до runner.

4. Runner завершает **только свой native4 и его lease**, сохраняет evidence 0700/0600 и оставляет controller живым. Затем координатор штатно делает `quit` собственному controller и выполняет существующий **read-only typed inspector** для actor4/мировых receipts по `root-typed-readback-required.json`. `ScenarioFixture inspect --account-id …` читает character; чтение F/L/event receipts требует существующего read-only API store/адресного inspector у координатора. Сам runner DB не открывает. Сравнить сохранённые UID/H/M/боеприпасы/кошелёк с native readback после cleanup. До этого durable итог остаётся pending. Секретные env передавать через существующий isolated environment, не печатать в команду/отчёт.

`python3 tools/s3/weapon-fault-route.py --help` доступен **после применения в корень**. Staged-копия использует root-relative импорты; запускать её прямо из `after/` не следует. В этой подготовке --help не исполнялся: сохранена только AST-проверка без импорта.

## Проверяемый маршрут

Реальное arrival, движение к торговцу, shop-quote/buy M700 и шести .308, Hands M700, движение для camera yaw. OpenBolt→LoadFixedRound→CloseBolt через обычные intents. Никаких teleport, snapshot/DB mutations либо выдачи оружия helper’ом.

- F: настоящий Fire под once fault; суммарно .308−1, Closed/Spent, M700 H−0.05 и магазин H−0.02, M/UID/кошелёк сохранены, owner Shots+1. Trace требует store success `Replayed=false`, fault-after-real-commit, store success `Replayed=true`, launch SourceOperation F ровно один.
- Точный повтор F: свежий server ACK trace success и owner NV по-прежнему F/1; owner_nv_changed=false/transport_transition_observed=false. Shots без приращения, без нового таймера/расхода/H/UID изменения/launch. Тот же F с изменённым нормализованным aim: свежий reject trace и наблюдаемый переход результата F/1→F/2, без эффекта.
- OpenBolt после spent; L: настоящая загрузка, первый ACK подавлен ровно один раз, один .308 перенесён из loose в fixed magazine без потери. Затем Hands Food и Sleep.
- Точный повтор L при изменённых руках и сне: свежий success server ACK trace и наблюдаемый owner NV переход с другого operation на L/1, ActionEnds0/WeaponAction−1, нового таймера/расхода нет. Новый L2 в тех же условиях: свежий reject trace и owner NV переход на L2/2, состояние не изменено. Commit L один, fresh server replay ACK L один. Wake и возврат M700 в руки.
- Финал: за весь сценарий один Shot и один launch, loose .308=4/magazine=1/chamberEmpty/boltOpen, первоначальные UID сохраняются. Evidence содержит фактические до/после и ожидаемое read-only typed сравнение, а не fabricated DB outcome.

При отсутствии транспорта, каталога, условий или свежего подтверждения выполнение прекращается с адресной ошибкой. Маршрут не отыгрывается mock’ом. Перезапуск/повтор после частичного расхода не чинит состояние ради passed.

## Evidence, проверка подготовки и незакрытые пункты

Private runtime evidence: `work/s3-t3-economy/fault-native/<run-case-execution>/` — exact private steps, server-trace, native R5/R6 readbacks, source SHA before/after, cleanup и необходимые typed сравнения. `summary.json` содержит счётчики/operation IDs/балансы/UID hash, `weapon_ack_evidence` с раздельными fresh_server_ack_trace/owner_nv_matches/owner_nv_changed/transport_transition_observed и before/after для каждого шага; отдельное `durable_typed_readback_by_root_pending=true`, `t3_go=false` всегда. Собственные credentials/keys не выводятся и не публикуются.

Воспроизводимая **статическая** проверка подготовки:

```sh
python3 work/s3-t3-economy/fault-probe-staged/assemble.py
```

Команда разбирает Python AST, сверяет SHA и реальный wire-контракт NGO204 (включая исключение AimWeapon11), собирает patch/manifest; не импортирует helper, не запускает приложения либо тесты. `staged-inspection.json` перечисляет сделанное и непроверенное. `.meta` GUID отдельный, исходные Unity GUID сохранены.

**Не реализованы и не засчитаны:** controlled disconnect/revoke barrier непосредственно ДО preDispatchGuard; disconnect ПОСЛЕ принятого commit; delayed-lookup/pending cancellation race; потеря всего server process/in-flight projectile; фактическое попадание в цель. Протокол для будущего before-dispatch барьера — отдельный bounded QA await **до** preDispatchGuard в CommitS3EventsAsync; инъекция внутри durable retry для этой цели неверна, так как request уже отправлен. В этом patch барьера нет. Непроверены Windows, нагрузка, recovery и8hsoak. Обязательные runtime и typed evidence не заменяются этой подготовкой.
