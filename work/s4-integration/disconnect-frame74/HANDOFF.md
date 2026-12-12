# T4 E08 / disconnect-frame74 — RELEASED source proposal

Writer освобождён. Один product target: `S1/Server/S4DurableWorldFramesServer.cs`; +3 строки, включая2 комментария. Active/стенд/DB/сцены не менялись; Unity/компиляция/тесты не запускались. PINS закрепляет exact before/after, существующую неизменённую meta и narrow patch. Не называть E08 закрытым до actual retest.

## Факт и граница диагноза

Actual log `work/s3-t3-stand/stands/t4-world-migration-r1/logs/20261122-042626-9abe0ca4-2-s4-world.log:1877–1890` содержит `S4_WORLD_HOST_HOLD InvalidOperationException` и async RunS4DurableWorldFrame stack, **без exception.Message/throw site**. Последняя выбранная метрика712.324с:1session/1body, lane idle; далее SERVER_STOPPED. Native evidence `…/private/native-654e7fa6f54f47d4a3b07a9027b2f986/step-0001–0003.json` показывает обычные arrival_continue/view/snapshot, actual ready/collision/navigation true,7→8residents, shots0. Это согласуется с disconnect race, но не доказывает конкретный скрытый runtime message. Root добавленный SafeS3BootCode/stack лог (`WorldHostSHAca45fa46…`) здесь не изменяется.

Ниже **точный source counterexample**, а не выдуманный извлечённый stack message. Пути/строки относительно `apps/unity/DevGame/Assets/DevGame/`, до patch:

1. `S4DurableWorldFramesServer.cs:91` проверяет simulated bodies после ожидания s3Lane. `92–100` захватывает cut/Busy/body/version/player/authority и immutable position fences.
2. `102` ждёт настоящее `store.ReadEntityAsync(head)`. Пока continuation приостановлен, `S1Dedicated.Disconnected:266` → `Close:690–696` отзывает authority и вызывает `Avatar.DetachServerBody`. Тот немедленно устанавливает **Ready=false** (`packages/com.devgame.prototype/Runtime/Core/PrototypeAvatar.cs:219–227`). Close затем ждёт frame-owned Busy (`S1Dedicated:699`) и сам новый frame state не пишет.
3. После await старая frame array всё ещё содержит session. До `206` её fence не проверяется. `106–124` вызывает bridge Admit/AdvanceWorld/Body. `S4DedicatedZoneAuthority.Capture:21–25` допускает retained detached session, затем вызывает климатический callback. `S4WorldHostServer.SampleS4Environment:155` делает `Single(...S4SimulatedBody)`, а `S4SimulatedBody:162–163` требует Ready=true. Совпадений теперь0: получается `InvalidOperationException` от Single до финального pre-seal fence. Если session уже отсутствует/заменён, Capture может раньше дать `S4_SESSION_NOT_CURRENT`. Обычный исход `«Сессия завершена до принятия действия»` в `206` и его existing catch не достигаются.

Из других fail-closed веток budget/backlog/physics capture ownership/Pending head/geometry errors не превращаются в ordinary cancellation; этот пакет их не ловит и не ослабляет. В старом логе их сообщения отсутствуют — если E08 останется, Root новый bounded log установит actual причину.

## Минимальная delta

Сразу **после** existing проверки loaded head/previous.Pending (`104`), до любого dynamic bridge Capture:

```csharp
if(stopping||s4FrameQuarantined||!fences.All(f=>f()))return;
```

Используется ровно тот же захваченный fence set, что уже защищает seal (`206`); новых видов admission/Ready и исключений нет. На Unity main thread между этой проверкой и синхронными bridge queries нет await. Последующий async PrepareS3EventCommit по-прежнему заканчивается existing final pre-dispatch fence. Pending/неверный world head сначала остаётся ошибкой — disconnect не скрывает незавершённое durable состояние.

Return происходит при sealedAttempted=false, до любого frame write. Existing finally `243–255` завершает owned simulation cut, освобождает capture owners/Busy и s3Lane; caller finally освобождает worldGate. Clock anchor/realm/versions/saved pose/money/UID/operation receipts/coordinator не изменяются. Следующий штатный tick пересчитывает текущий набор тел; уже отозванный Ready не форсируется. Достаточно прервать частное предложение, а не останавливать весь мир. Если seal уже отправлен, новые строки недостижимы: UNKNOWN/retry/persisted plan/quarantine/ACK/finalization остаются дословно прежними. `Close`/SavePose/retained-body policy не переписываются.

## Передача Root

Guard before C# `92bf0147720425936f17e9ba4e01f0a32b90164b8d221f92fd7f9da0c28f06be`; meta exact в PINS. Proposal содержит текущие73bytes плюс только этот hunk; WorldHost/Root observability/UI warning fix не копируются. `preimages/DEPENDENCIES.json` закрепляет фактические прочитанные зависимости, включая WorldHostca45…; остальные target73 не менялись.

Root выполняет адресную compile/integration и ordinary admit→continue/view/snapshot→normal disconnect→reconnect на owned partial server74/existing Mac73 same205, до новой полной тройки. Нужны: мир остаётся READY после выхода, cut/Busy/lane/gate не зависают, coordinator не заменяется, повторный вход восстанавливает тот же body/UID/money, нет новых ACK/once от оборванного private frame. Сравнить с актуальным post-exit baseline, не исходной S3 БД; Root сообщил conservation50 `d3e82b8e1f3f0cb521ca0e2a1079525c27db4d4e596430f7307668511c67f73c` (50money/itemUID/body exact, обычные clock/pose/needs/version transitions). Ничего не откатывать/reset/reseed. Совпадение с этим source counterexample при actual runtime пока не доказано; retest сохраняет Root SafeS3BootCode/stack, если проявится иная причина. Старое UI warning клиента73 не считать исправленным без нового client74.
