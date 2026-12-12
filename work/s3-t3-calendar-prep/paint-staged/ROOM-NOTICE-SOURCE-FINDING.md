# Source-only: cached UI message может скрыть предупреждение комнаты

30.10.2026. **PRE-HUD-notice-v2 source finding**, runtime не проверялся. Исполнитель adapter/S1Player/S1Game/S2Hud/server не менял. Во время подготовки root сообщил, что product HUD notice v2 уже применён; его compilation/runtime и независимая проверка ещё pending. Новая версия adapter этим исполнителем не перечитывалась и не принималась. Ни finding, ни эта поставка не объявляют defect остающимся в текущем v2.

Фактический источник: `S3CalendarServer.cs:137` после `CommitS3Work` вызывает `Say(session, ...)` с текстом предупреждения «Доступ к комнате закрыт. Выход через N с» либо «Вы выведены в безопасную точку». `S2SurvivalServer.cs:254` записывает текст в owner-only `S1Player.Message.Value` (`S1Player.cs:40`). Это отдельный канал, не `S3Hud.LastMessage`.

Active approved HUD использует `S3GameplayPresentationAdapter.ApplyHud()` (`:293–329`). В `VisibleHudMessage()` (`:66–75`) значение вычисляется как `message.Length > 0 ? message : actor.Message.Value.ToString()`. При изменении выбранного current ставится `hudMessageUntil = Time.unscaledTime + 8`. По окончании8с функция возвращает пустую строку, **cached message при этом не очищается**.

Воспроизводимый по source путь:

1. Для того же actor успешный `PollItemReceipt()` (`:433`) сохраняет непустой `actor.Message` в поле `message`; либо commerce response (`:536`) сохраняет `transport.LastMessage`. Ошибки/инвалидация (`:408,501,604,623`) также присваивают непустой cached message.
2. Новый календарный `Say` меняет только `actor.Message.Value`. Выбранный current остаётся прежним cached message, поэтому новая строка notice не выбирается и не обновляет `hudMessageUntil`.
3. До истечения8с HUD показывает старое сообщение; после8с может показывать пустую строку вместо нового notice. При pending item/commerce `ApplyHud():327` дополнительно выбирает текст ожидания ответа.
4. Cached message очищается при смене actor (`:200`) и новых item/quote submission (`:418,509`). Автоматического очищения по8с нет. В idle с прежним actor новый `Say` не обязан попасть в approved HUD.

Legacy-путь не устраняет дефект approved HUD: `S1Game.OnGUI():344–346` возвращается при active presentation и не рисует fallback Message; `S2Hud.OnGUI():71,96` рисует raw Message в arrival/open legacy окне, а при закрытом меню возвращается (`:73–84`). Тест через открытие legacy меню доказал бы другой renderer.

`BUN-006` требует предупреждение перед выходом. Grace30с задаёт время до eviction; это **не требование непрерывно показывать текст30с**. Для runtime достаточно хотя бы одного фактического focused кадра notice после потери доступа, сохранённого `InvalidSince`, и eviction не ранее `InvalidSince + 30` по реальному времени. Snapshot `actor_message` докажет получение owner NV, но не факт его отображения. Нужен кадр approved HUD с этим текстом и последующий кадр/position + durable readback безопасного выхода.

Текущий пакет добавляет только readonly `actor_message` в native Snapshot, без автоматического room render trace. После исправления adapter владелец среза должен отдельно выполнить этот runtime checkpoint. История auction actualRepaint не является evidence показа room notice.

Для адресного runtime retest v2 доD нужно сначала заполнить cached message через настоящий uGUI item intent и устойчивый ACK, обработанный adapter (`itemPending → PollItemReceipt`), затем дождаться >8с. Прямой item RPC/`kind=item-action` этого precondition не доказывает. Сохранить button binding/owner ACK, начальный текст/кадр, время ACK и >8с интервал, затем реальный notice послеD и безопасный eviction не ранее persisted InvalidSince+30. Это будущий retest; исполнителем не выполнялся.
