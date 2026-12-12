# C2: отменённая job оставляет timer на тёплом теле

Статус: **подтверждено чтением существующего native evidence и source; минимальный fix только STAGED**. Active source не менялся. Компиляция, тесты, Unity, приложения, native, SQL и сеть не запускались. Runtime retest исправления ещё нужен; T3 остаётся HOLD.

## Что произошло

Partial Native8 `provenance-native/t3-r1-provenance-native-r1-05669786711c` завершился на `8:C2-reservation-only-replay-reject`, failure `NATIVE_PROBE_FAILED`, 186.151с. Пять Gather, C1 craft, настоящая продажа C1 и completed replay перед этим прошли. У C2 наблюдался настоящий nonterminal timer15с и собственный lease cleanup; после reconnect сохранены тот же PublicId, деньги10151 и exact Cloth2/UID/поля. Это bounded native evidence, **не** typed PG proof отсутствия Craft/completion.

Старый `LastActionOperation=541fd698…` найден в actual private-steps: это `gather-interrupted-craft-cloth` и его replay (первый native steps170/172), с result1 и ActionEnds0. Это не WorkbenchWindow: whitelist ACK его не содержит. Затем C2 reservation step194 опубликовал ActionEnds4666.816 при server_time4651.81735, remaining14.99857с; terminal ACK отсутствовал. Во втором native уже boot0 и все steps до13 несли тот же4666.816. Failure seq14 имел server_time4659.28648, оставалось7.52952с до старого due.

Важная точность: текущий `S3GameplayProbe.cs:364` запрещает production attempt при **ActionEnds>0**, а не только при `>ServerTime`. Throw стоит **до** `player.Request`. Поэтому seq14 вообще не отправил C2 replay; ни server reject C2, ни новый ACK C2 не доказаны. Ожидание старого due не исправляет этот stale projection: timer больше некому обнулить. QA guard не меняется и старый Gather ACK за C2 не принимается.

## Точный lifecycle

1. `S1Dedicated.Close` отзывает Authority и ставит `s.Pending=null; s.SurvivalJob=null`, сохраняя `closingJob` для последующей отмены; но не очищает owner NV таймеров.
2. После ожидания Busy/combat Close вызывает прежний `CancelSurvivalJob`, который отменяет `State.Craft` устойчивым WriteSurvivor, сохраняя материалы, и SavePose. `PrepareCharacter` дополнительно отменяет сохранённый Craft при admission. Ни тот, ни другой путь не обнуляет ActionEnds на существующем Player.
3. Тёплый `Admit` переносит State/Version/**Player** detached session в новый Session. Pending/SurvivalJob/WorkbenchWindow туда не переносит; их default пуст. Поэтому старый timer не является восстановленной живой job.
4. `Connected` делает `Despawn(false)` и повторный spawn того же объекта. `S1Player.Project` обновляет персонажа, но ActionEnds/ActionDuration не записывает. `StepSurvival` обнуляет ActionEnds только для существующей job при отмене/завершении; у новой Session её нет.
5. R7 `StartSurvivalCraft` после каждого await и reservation проверяет захваченные session/player/client/Authority и не создаёт job после отзыва. Поэтому исправление не должно возрождать отменённый Craft или трактовать reservation как completion.

## Минимальный staged fix

Единственный файл: `after/apps/unity/DevGame/Assets/DevGame/S1/Server/S1Dedicated.cs`; preimage совпал с Mac23 build source pin. В существующей ветке `Close` сразу после revoke/снятия jobs и **до** Detach/RemoveOwnership очищаются:

```csharp
s.Player.ActionEnds.Value=0;
s.Player.ActionDuration.Value=0;
s.Player.WeaponAction.Value=-1;
```

Сброс WeaponAction относится к уже снятому Pending и не оставляет старую анимацию оружия на reused body. Живая job обычной действующей сессии этим путём не затрагивается: Close уже окончательно отзывает её admission. LastActionOperation/Result и weapon receipt ACK не меняются. Не затронуты авторизация, lease/drain, CancelSurvivalJob/PrepareCharacter, права, таймеры продолжающихся jobs, durable intent fingerprint, receipts, материал/UID/XP/деньги, codec/format/protocol и QA guard. Дополнительного DB запроса/коммита нет.

`staged.patch` применяется только после all-preimage SHA check и независимого review. `before/` и `after/` — точные снимки одного файла. Проверен только узкий source diff: один Close-блок, три projection writes; зависимости и evidence связаны SHA в manifest. Это не compilation/runtime PASS.

## Безопасное продолжение actor8

Не запускать целый fresh `provenance-route.py` повторно на8: supply уже выполнен, C1 продан и получен прогресс; текущий runner не имеет reviewed resume. Actor8 можно сохранить и продолжить **коротким отдельным** маршрутом после согласованной поставки:

1. Root перед запуском читает фактическое сохранение/получает fresh owner view: тот же PublicId/body, baseline всех UID/полей/money10151, exact собственная Cloth2, отсутствие активной Craft; C2 reservation ровно1, D(C2,"complete") и C2 event/result отсутствуют. Здесь SQL не выполнялся. Операция C2 и clothUID находятся только в приватном evidence600.
2. После обычного admission/Continue, вне workbench, перед попыткой должен быть **actual** ActionEnds0 и WeaponAction−1. Послать exact прежний C2 + прежний item/target/bodyPart с `saved_replay=true`; нужен новый owner NV переход с Gather5/1 на **C2/2**, timer0, те же exact UID/количества/деньги. Ничего не очищать клиентом и не ослаблять guard. Полный повтор native8 prefix не нужен.
3. Затем отдельным reviewed continuation можно довести уже активный workshop: прежними предусмотренными operations submit своих Metal2+1, сохранить remainder1/seedMetal6 и complete250. Связать original before44, partial native и continuation в typed readback. До этого full provenance/native_chain_complete не объявлять.

Само холодное обновление dedicated создаст новый Player с NV0 и позволит проверить старый C2 outcome, но **не докажет warm Close fix**. Для его отдельного адресного retest нужна настоящая новая Craft C3 на сохранённой Cloth2: обычный подход к доступному верстаку, reservation с remaining≥8с, свой stop/lease cleanup, тот же publicID warm reconnect до старого due, snapshot timer0, sameC3 → result2 без timer/расхода/нового UID; completion/event отсутствуют. Материалы при cancellation сохраняются. Новый receipt C3 нужно явно добавить в typed план. Не выдумывать C3 как уже состоявшийся и не заменять C2 им молча.

Ordinary9 нужен лишь если root решит заново исполнить всю fresh цепочку: он пока только двигался и требует собственного нового readonly before. Такой прогон сохраняет8, но сам по себе не закрывает exact C2 interrupted replay на8. Предпочтительно адресное продолжение8, без reset/reseed/heal/нового Gather ради повторения prefix. Реальные stock, HP и доступность остаются игровыми условиями.

## Границы

В `private-evidence.json` сохранены только нужные исходные строки/операции/материал и SHA existing artifacts; owner/account/session/tickets/credentials не копируются. Папки0700, файлы0600. Написано и просмотрено source; не собрано и не проверено в игре. Собственных долгоживущих процессов нет.
