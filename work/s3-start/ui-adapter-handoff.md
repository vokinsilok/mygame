# S3 — передача игрового адаптера UI 0.2.0

30.10.2026. Статус: **написано, не скомпилировано и не проверено в игре**. Пакет `packages/com.devgame.presentation` только прочитан; manifest, сцена, ProjectSettings, существующие S1/S2/S3 файлы не менялись. Unity, сервисы и тесты исполнителем не запускались.

## Файлы

- `apps/unity/DevGame/Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs` + meta.
- `apps/unity/DevGame/Assets/DevGame/S3/Presentation/DevGame.S3.Presentation.asmdef` + meta; meta новых S3/Presentation каталогов.
- `apps/unity/DevGame/Assets/DevGame/S1/Runtime/S3PresentationContract.cs` + meta: `DevGame.S1.IS3GameplayPresentation`.

## Подключение координатором

Локальный presentation package подключает только координатор. Новая assembly зависит от `DevGame.S1`, `DevGame.Presentation`, `DevGame.Prototype.Core`, `DevGame.S2.Communication`, NGO/Collections, `UnityEngine.UI`, `Unity.TextMeshPro`, Newtonsoft.Json. В S1 не нужна обратная ссылка на адаптер: интерфейс лежит в S1.

Нужны оговорённые root hooks:

1. `S1Game.Presentation: public IS3GameplayPresentation` с доступной записью; `SuppressActionsUntilReleased()`. `S3Blocking` остаётся только серверной блокировкой предупреждений, иначе возникнет рекурсия.
2. `S2Hud.Close()` и `OpenTab(int)`. При активном адаптере клавиша I/Escape обрабатывается адаптером; прежний S2Hud продолжает свою навигацию/вкладки, обязательные предупреждения и arrival. Блокировка S2Hud и S1Game должна учитывать `Presentation.BlocksInput`; при новом HUD не рисовать дублированный HUD S2, сохранив его специальные формы.
3. `S1Player.Request(S2Action, Guid item=default, ulong target=ulong.MaxValue, S2BodyPart bodyPart=Chest, Guid operation=default)`. Owner NV `LastActionOperation` (`FixedString64Bytes`) и `LastActionResult` (`byte`: 1 success, 2 reject); `Message` — текст результата. ACK должен завершать именно это устойчивое намерение, включая повторы; начало длительной работы не объявлять окончательным результатом.
4. `S3Hud.ResponseReceived: event Action<JObject>` после проверки sender/server и обновления read cache/LastMessage; `ReadSection(key)` возвращает clone. Адаптер не регистрирует собственный сетевой маршрут.

После SceneLoad адаптер находит S1Game, добавляется автоматически и устанавливает Presentation. `UNITY_SERVER`/IsDedicated исключают UI. Один runtime Canvas с GameplayPresentation/CommercePresentation и bundled PT Sans. Существующий EventSystem/input module имеет приоритет; при отсутствии создаётся один StandaloneInputModule. Runtime font уничтожается вместе с views.

## Ожидаемая server projection

`inventory: {version:long, items:[{id,parent,template,slot,quantity,condition,maximum,charge,weightGrams,waterMl,contaminated,reserved,actions:[{kind,can,reason}]}]}`.

`id,parent` — Guid D, остальные fingerprint поля ровно соответствуют S2ItemView; charge — WaterMl для воды, ChargeSeconds для прочих. `weightGrams` уже включает дерево этого UID: адаптер не суммирует его повторно. При перестановке custom message и NetworkList все fingerprint поля сравниваются с текущим owner NetworkList. Отсутствующая/устаревшая policy запрещает действия до актуального view. Новые UID без массы не рисуются с выдуманными нулевыми граммами; общий вес/лимит остаётся из NV. Разрешения берутся только из actions, reserved дополнительно блокирует кнопки.

`traders[].ownedSaleItems:[{id,name,canQuote,reason}]` пересекается с owner top-level UID. Разрешение продажи не выводится из категории или строкового имени. `rows.sell/buy` — направления; покупка использует явный sell/stock/near. Каталог никогда не выдаёт цену до котировки.

`detail.trade` — точные Token/Total/UsesTreasury/Lines (Template/Quantity/Total/Sold/Reason). ActorId не требуется. Непринятые части явно помечены «Возвращается» с причиной; платёж из казны — вся сумма. Потеря близости/группового финансирования отзывает подтверждение. Отказ завершает запрос и запрещает повтор старого токена.

## Маршруты и pending

I открывает снаряжение; на новом окне есть кнопки «Снаряжение», «Торговля», «Другие действия · F8». F8 открывает прежнюю вкладку7 и оставляет доступ к F1–F8: глубокое лечение, изготовление, рация, персонажи, связь, профиль, настройки и остальные S3 операции сохранены координатором. Новый Use использует прежний self/Chest запрос, что явно подписано у медицинских предметов. Срока годности у S1InventoryItem нет; у батареи/артефакта показаны только фактические оставшиеся секунды, у воды — мл.

Адаптер хранит item и commerce operation/payload до определённого ACK; retry каждые5с повторяет тот же ID. Refresh не снимает pending. Котировка не исполняется автоматически. Подтверждение создаёт один buy/sell operation и один payload с сохранённым токеном; повторный клик нового намерения не создаёт. Закрытие/смена окна увеличивает локальный контекст, поэтому поздняя котировка не открывается самопроизвольно. Намерение другого PublicId никогда не пересылается от нового персонажа.

Итоговый захват — OR новых modal, legacy.Open, arrival, NV S3ControlBlocked, raw S3Blocking, переназначения управления/голоса и фактического фокуса TMP/uGUI/S2 текста. ModalChanged вызывает SuppressActionsUntilReleased; Escape не снимает чужую блокировку. При arrival/обязательном warning новые оболочки закрываются, pending остаётся. Микрофон получает GameplayInputAllowed=false при захваченном вводе; разрешение на запись не меняется.

## Осталось проверить в общем T3

Координатор: подключение hooks/пакета и Unity compile; реальные HUD/inventory/catalog/quote, current actor и полный fallback F8. Проверить клики/клавиатуру и ввод количества, динамический TMP atlas/shader в player, 1080p/Retina/длинные строки, перехват fire/use на закрытии и порядок S1Game/S2Hud/Avatar, наложение arrival/warnings, late response и повторы, отзыв прав, смену персонажа/соединения, веса вложенных деревьев и связь fingerprint двух каналов. Затем реальный игровой показ с версией и независимое review интеграционного среза. Ни одна из этих проверок здесь не объявлена выполненной.
