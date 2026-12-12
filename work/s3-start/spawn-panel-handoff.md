# S3 — панель точек и комплектов

30.10.2026. Writer завершён, новые `Runtime/S3SpawnPanel.cs` и `.meta` свободны координатору. Existing S3Hud/S2Hud/S1Game/server, сцена/Editor и parent UI package не менялись. Unity, сервисы и тесты не запускались; выполнен адресный статический просмотр.

API `S3SpawnPanel : MonoBehaviour`:

- `public S1Game Game` — root привязывает при AddComponent.
- `bool DrawArrival(S1Player player)` — собственная центрированная GUILayout area с прокруткой. Вызвать в OnGUI **до** старого arrival блока; при true старый блок не рисовать. false возвращается, если у игрока нет ArrivalSelectionAllowed либо отсутствует projection/Hud.
- `bool DrawRespawn(S1Player player)` — inline внутри текущего GUILayout меню смерти; при true старые кнопки respawn не рисовать. false, если игрок не dead либо ещё нет projection.
- `void DrawPurchases()` — inline в странице группы/хранения S3Hud, root выбирает одно место вызова.

Панель читает `Game.GetComponent<S3Hud>().ReadSection("spawns") as JObject`; root добавляет публичный `ReadSection` с clone. Собственных Update/OnGUI/network handler/polling нет. Используется принятый lowercase projection: points/kits [{id,name,base,group,expires}], offers [{kind,id,name,price,duration,group,available,reason}], arrivalAllowed/respawnAt/canRespawn/dead.

Выбор point/kit сохраняется локально, но всегда сверяется с текущим Available projection. Исчезнувший/истёкший вариант заменяется базовым из того же списка; при пустых списках подтверждение отключено. ID только в transport/control keys, на экране имена, источники права и срок. Выбор листается по8; входящая коллекция ограничена256.

Arrival:

- «Продолжить на месте выхода» отправляет `Request("spawn-select",{point:"continue",kit:selectedKit})`.
- «Войти в выбранной точке» — тот же запрос с выбранным point ID.
- Прямое пояснение: «Комплект выдаётся только с новым телом. Вход не восстанавливает вещи».
- Кнопки требуют серверного arrivalAllowed и отсутствия mandatory block; настоящую выдачу/права проверяет сервер.

Respawn показывает остаток до `respawnAt` по UTC (fallback network Player.RespawnAt), доступные точки/комплекты. Подтверждение требует dead, canRespawn, наступивший срок, обе выбранные строки и отсутствие mandatory block; запрос `spawn-select`. Никаких локальных предметов, физики, body proof или валюты.

Покупки показывают тариф, личный/казённый источник оплаты, длительность/бессрочное групповое право и reason текущего допуска. Кнопка отправляет `Request("spawn-purchase",{kind:"Point"|"Kit",id,group})`; root S3Hud перехватывает в service-quote/confirmation. Панель не создаёт собственного pending/receipt и не сообщает об успешной оплате до ответа. Server errors/status выводятся непосредственно из S3Hud.LastMessage. Сроки доступа показаны по местному времени устройства с подписью.

Кнопки проходят S2HudNavigation.ButtonWithKey; вне активной navigation существующий helper сам использует GUILayout.Button. Скромные GUI.skin стили, font scale S2Controls, richText=false; новой art оболочки нет.

Важное root wiring: старый `S2Hud.Update` отдельно обрабатывает Enter/1/2 и отправляет legacy ChooseArrival. При наличии новой spawns projection этот старый keyboard route надо отключить/перенаправить, иначе он останется активен независимо от нового OnGUI и обойдёт выбор комплекта. Панель сама старые обработчики не меняет.

Не проверено: существование ReadSection до root wiring, общий Unity compiler после добавления, layout на реальном окне/keyboard focus/scroll, quote confirmation, server arrival/respawn и T3. Заявления passed нет.
