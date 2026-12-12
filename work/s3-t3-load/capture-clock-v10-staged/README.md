# V10 — host receipt clock для input_hz

**SOURCE-ONLY, не скомпилирован, не импортирован и не исполнен.** Новые driver и offline runner находятся только здесь. Product C#/Unity40/common R2, approved SDKd1fc…/route5155… и V9d481… не менялись. Все прежние FAIL сохраняются.

Подтверждённая причина: actor18 status→step5 при wall+0.694/frame+38/accepted+13 получил NGO ServerTime547.7677374983455→547.1498368576355 (−0.617900641s). Ready/owner/body были стабильны. Probe пишет клиентский game.Network.ServerTime.Time, а не серверный счётчик. В [официальном NGO2.13.3 NetworkTimeSystem](https://raw.githubusercontent.com/Unity-Technologies/com.unity.netcode.gameobjects/v2.13.3/com.unity.netcode.gameobjects/Runtime/Timing/NetworkTimeSystem.cs) ServerTime — time+offset; Advance при hard reset добавляет desired offset, включая отрицательный. Точный sync-event runtime не записан, но монотонность этого clock не гарантирована. Это отдельная причина от прежнего WALL_CLOCK_JUMP collectors до traffic.

V10 сохраняет fatal guards accepted/frame и identity/freshness. ServerTime обязателен, finite/nonnegative и сохраняется raw; обратные коррекции считаются в bounded count/max/first/last numeric proofs, не вызывая CounterRegression. Никакого clamp/max для server_time, очистки baseline или reset live counters нет.

History сохраняет captureUnix, rawNGOtime и добавляет host time.monotonic() в момент приёма **нового client frame**. Только strictly new frame с новым capture timestamp добавляет history point/movement; старый periodic status возвращает latest, repeated frame не продлевает progress receipt. Accepted/frame сравниваются также с latest, поэтому новая запись не может скрыть их регрессию.

Input_hz — accepted delta / host-monotonic RECEIPT span в прежнем60s окне. Никакой частоты от NGO estimated time. Active clock-progress bit теперь host_receipt_time; остальные ready/life/awake/arrival/control/freshness/accepted/frame/motion/view/min5 gates прежние. Sleeping progress требует host receipt+frame+accepted forward.

Host wall и monotonic anchors фиксируются один раз в constructor и никогда не сбрасываются. Cumulative |wall elapsed−mono elapsed|>5s (прежний collectors threshold) или mono regression/nonfinite дают FAIL. Отдельный sample future freshness−.5s остаётся прежним. Это не изменение gameplay timers/deadlines/caps. Root physical-ready gate и жизнеспособность collectors всё ещё обязательны до actual50.

Сохранены count50/cluster30, mininput5, stage20/ramp420, measured240/600/28800, FIFO/storage14roles, precision0.08, cleanup/rest/BUSY/parking/heartbeat/ресурсные лимиты. Профиль честно помечен V10.

Offline runner явно импортирует pinned V9/V10 и безопасные определения immutable SDK/isolated/metrics. Actor создаётся через __new__ только как parser fixture; runtime constructor, mkdir native session, NativeClient, сеть, процессы, SQL и gameplay не вызываются. Два исходных числовых snapshot взяты из сохранённого trace; host receipt values100.0/100.694 — контролируемый offline clock, исторические реальные receipt times не сохранены. Runner проверяет старый FAIL, новый ingest+actualactive+13/.694Hz, accepted/frame regressions, nonfinite/negative server clock, hostjump>5, mono regression,20repeated frames безprogress и old status беззаменыbaseline.

После source-review Root может явно запустить:

```sh
python3 /Users/vokinsilok/DevGame/work/s3-t3-load/capture-clock-v10-staged/offline-capture-clock-regression.py --execute-offline-source-regression --output /Users/vokinsilok/DevGame/work/s3-t3-load/capture-clock-v10-staged/offline-result-<unique>.json
```

Output новый0600,≤64KiB. Offline PASS — только source regression, не реальная нагрузка/50PASS/T3. Здесь runner ещё не запускался; будущие outer/guard/once/phase bindings делает Root после review.
