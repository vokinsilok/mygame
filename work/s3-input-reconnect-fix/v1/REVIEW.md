# S3/T3 — повторный вход: исходящий movement sequence

Статус: подготовлено staged-only; active source, сохранения и runtime не изменялись. Компиляция, тесты, Editor и сервисы не запускались.

## Причина

`S1Dedicated.Admit` (строки 180–185) переносит `Player` отключённого персонажа в новую сессию. `Connected` (215–225) выполняет `Despawn(false)` и `SpawnAsPlayerObject` того же server body. `MovementIntentGate` и owner NetworkVariable `LastAcceptedInputSequence` сохраняются; у нового клиентского экземпляра `inputSequence` был 0. Server gate отклоняет последовательности не новее последней принятой, включая serial arithmetic при uint wrap.

В исходном failed evidence `step-0004 → step-0005`: sent 15→474, accepted 543→543, rejected 28→948, position неизменна (≈0; .32; 5.8176), Ready=true и controlBlocked=false. Это соответствует устаревшему input sequence. Источник: `work/s3-t3-stand/stands/t3-r1/private/native-5656a5f2c00647239824c61c6d7f2481/`.

## Предложение

Один active файл в proposed-копии: `PrototypeAvatar.cs`. В существующем owner/client `OnNetworkSpawn` исходящий counter получает authoritative `LastAcceptedInputSequence.Value`, а `nextInput=0` позволяет отправить первый обычный intent без унаследованной клиентской задержки. Следующий counter increment теперь явно unchecked.

- Новый server body: ACK=0, первый intent=1; обычное начальное поведение.
- Сохранившийся server body: ACK=N, первый intent=N+1; gate сохраняет свою память и отклоняет replay N и старше.
- ACK=uint.MaxValue: первый intent=0; `unchecked((int)(0-uint.MaxValue))=1`, поэтому существующий gate принимает переход. Это присваивание при bind, а не числовой Max, который ломал бы wrap.
- Новые owner-only данные, server epoch и сброс gate не вводятся. Sender/owner, lease/Ready, finite/range, token bucket (40/s; burst 10) и input lifetime .25s не меняются. Прежние queued RPC старого owner по-прежнему отклоняет SenderClientId.

В этом S1 lifecycle привязка нового owner происходит через despawn/spawn, поэтому достаточно существующего `OnNetworkSpawn`; чистый `ChangeOwnership` без respawn не заявляется исправленным. Начальная синхронизация NetworkVariable должна предоставлять owner ACK до `OnNetworkSpawn`; это необходимо подтвердить адресным native сценарием.

В `PrototypeAvatarLocomotion.cs` существует независимый retained gate, а два RPC unreliable. Его lastSequence может чуть опережать movement ACK из-за отдельных потерь, поэтому первые locomotion-пакеты могут кратко догонять его. Из этого ACK не следует точная последняя locomotion sequence; не следует заявлять отсутствие любого rejected. Jump/vault имеют отдельные счётчики: данным movement fix их reconnect-семантика не проверена. Это не повод сбрасывать gate или повышать timeout; в адресном прогоне проверить обычное движение/stance и отсутствие устойчивого роста rejected при текущем sent.

## Применение и один адресный native reconnect

Перед интеграцией сравнить active SHA с `beforeSHA.json`; при отличии не затирать чужой WIP. Diff: `reconnect-input.patch`. Proposed содержит только изменённый файл, `.meta` и GUID не менялись.

Общий координатор компилирует своим текущим Editor/build окном. На том же QA-персонаже и том же живом Linux world без reset выполнить короткое валидное движение, зафиксировать accepted N, штатно выйти и сразу повторно войти новым native client. До/после движения записать sent/accepted/rejected, Ready/controlBlocked и position. Ожидается первый штатный sent после bind >N в serial arithmetic, затем рост accepted и фактическое смещение позиции в пределах обычного действия; не ждать, пока counter с нуля догонит N. Переключить crouch/standing, чтобы увидеть живую locomotion проекцию. После прекращения движения убедиться, что retained input не двигает тело дольше прежнего .25s. Обычные UID/деньги/состояние сохранены, никаких heal/refill/reset для получения passed.

В тот же адресный gate, если доступен raw diagnostic, можно отправить повтор последнего принятого sequence и невалидный vector/NaN и убедиться в rejected без движения, затем следующий валидный sequence — в accepted. Отдельные тестовые программы здесь не запускались. uint wrap проверен только чтением существующей арифметики; native wrap не выполнен.
