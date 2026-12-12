# S4 → финальная S3 Mac65: исходники для Root

21.11.2026. **Writer завершён и освобождён. Active не менялся. Это source artifact: не скомпилировано, не проверено тестами/в игре, не интегрировано и не принято.** Editor, runtime, сцены, БД и сервисы исполнитель не запускал/не менял.

Готовы `source-overlay/` — 248 файлов; `preimages/` — 34 точных current-before; `bases/` — 34 точных до-S4 основания; `patches/` — 34 адресные дельты current65→результат. `REBASE.json` содержит target/before65SHA/afterSHA/основание/восстановление базы и решения конфликтов. Source set результата: **09770ab1383eaf3752419fce5415d889a85f42c07b48839dcf380c64f5ffa58b**. SHA `REBASE.json`: **185f778041a420c73747691d9c8258edaa28157878a0444a0a75d80b0a8a910d**.

Сверены все 248 immutable source21 pins и все 621 current Mac65 pins с pinfile SHA672b501f…; активные621 по-прежнему точны. Классификация: **214 NEW / 18 exact-base-change / 16 3way-change**. Три существующих targets не входят в621 build inputs: `Server/DevGame.S1.Server.asmdef`, `S2PersistenceServer.cs`, `S2ProjectionServer.cs`. Для них отдельно зафиксированы совпадающие current/frozen-before SHA в `supplemental-current65-pins.json`; это не утверждение об их компиляции в Mac65.

`source03` не принят за Root41: его22 исходных base SHA и12 первых before SHA восстановлены через существующие frozen bytes/точные обратные patch edges. Для составных sibling изменений основание допускается только при полном совпадении восстановленных bytes с независимым исходным Root41 SHA. Для `S3WorldServer` требовалось разобрать точные изменённые участки sibling patches; полный результат проверен по историческому SHA519ba61b… . Диагностика первоначального отсутствия сохранена в `diagnostics/MISSING_BASES-resolved.json` как история, открытых missing bases нет.

В пяти файлах17 конфликтных блоков разрешены явно: `S1Dedicated`, `S2SurvivalServer`, `S3CalendarServer`, `S3EventsServer`, `S3WorldServer`. `resolutions/` сохраняет все base/ours/theirs/resolved SHA и адресные причины. Сохранены custom queue, 8ms budget и publication fence Mac65; timings, прямой survival Task перед Accept, независимые NextS3Message/NextIntent, save/replay, focus/font reflow и новая model runtime работа. Ранний S4 harvest heartbeat остаётся до общих throttle в своём конечном200ms/1s input gate; view не расходует action cooldown. S4 UNKNOWN/quarantine не освобождает lane/physics.

Отдельная осмысленная compatibility-дельта сверх чистого3way: `S3MainThreadLane.WaitAsync(TimeSpan,CancellationToken)` нужен вызову `S4DurableWorldFramesServer`. Он использует тот же FIFO ticket и linked deadline. Timeout возвращаетfalse без ownership; lifetime cancellation пробрасывается; при гонке grant/cancel победитель определяется существующими TrySetResult/TrySetCanceled. Если grant победил, возвращаетсяtrue и caller освобождает permit. Отдельного осиротевшего acquire/Task.WhenAny нет. Полный контракт — `REBASE.json/compatibilityDeltas`; **гонки и реальное исполнение не проверены**.

Root может повторить только preflight:

```sh
python3 work/s4-integration/rebase65/guarded_apply.py
```

Исполнитель выполнил этот read-only preflight:624 current pins точны,34 preimages/bases точны,214 NEW bytes совпадают сsource21,107 новых GUID сохранены и не конфликтуют со всеми metadata авторских Assets/своих packages, пары script/meta присутствуют, conflictmarkers отсутствуют. Это сверка артефакта, не тесты C#/игры.

После просмотра Root — единственный интегратор — может применить конкретный отчёт:

```sh
python3 work/s4-integration/rebase65/guarded_apply.py --execute --expected-report-sha 185f778041a420c73747691d9c8258edaa28157878a0444a0a75d80b0a8a910d
```

По умолчанию helper только читает. С `--execute` он сначала проверяет все621+3 before pins, отсутствие214 NEW, целостность overlay/preimages/bases, GUID и точный SHA отчёта, затем заменяет248 файлов и сохраняет `APPLY_RECEIPT.json`. Уже интегрированные или изменённые inputs вызывают отказ; слепое копирование поверх WIP не требуется. Часть файлов может быть уже записана при системной ошибке диска; preimages сохранены. После интеграции `rebase.py` не перезапускать: историческая сверка intentionally требует current65.

Далее Root: необходимая первая компиляция, адресные исправления и content/scene integration. Заранее замеченная upstream связь `Runtime/S4VehicleContent.cs`→`DevGame.S1.Server/S4VehicleServerMotor` против направления asmdef — вероятное препятствие компиляции; здесь asmdefs/архитектура ради него не менялись, решать по фактическому compiler report. В единыйТ4 войдут значимые проверки timeout/cancel/release, save/replay/UNKNOWN/restart, scene/NGO/physics/модели/UI и реальная игра. Массовые нагрузки/soak перенесены владельцем вТ5; никаких capacity/Т4 PASS отсюда не следует.
