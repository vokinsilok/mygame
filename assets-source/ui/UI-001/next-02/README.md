# UI-001 next-02 — следующие окна S3

30.10.2026. **Неподключённые исходники C#, не проверенные игровые окна.** Начальная часть — карта/контакты/аукцион. Дополнительно подготовлены оставшиеся независимые формы банка, услуг, управления миром и рангами. Новых backend, проектов, сборок Unity, сетевых команд, Editor/рендеров/сервисов не создавалось.

В `Runtime` 14 новых C# файлов, 9 компонентов представления. Общая тема/навигация — из frozen 0.2.0, frame/поля/UiPermissionSnapshot — из next-01. Ни один из 9 C# файлов 0.2.0 и 7 next-01 не менялся; их хеши проверяет compile-next.py. При согласованном переносе исходники компилируются в той же DevGame.Presentation assembly. Не подключать staged-каталог отдельным UI framework/assembly и не менять активную сцену автоматически.

## Компоненты и точные подключения

| Компонент | Содержание и мост адаптера |
|---|---|
| NavigationPresentation | Известные места/переданные дороги, личные заметки/текущие групповые метки/живые online-позиции. NavigationIntentKind совпадает с society command SavePersonalNote/DeletePersonalNote/SaveGroupMark/DeleteGroupMark; поля mark/text/x/z/destination. GroupScope и Revision — локальный контекст, не новые wire-поля. |
| NavigationHudPresentation | Неинтерактивные миникарта/азимут/назначение. Apply(NavigationHudSnapshot), SetOccluded(menu/warning/capture). Snapshot содержит только разрешённые координаты; направление/расстояние/heading готовит адаптер. Корень ставится позади модальных окон, ничего не читает из сцены/ввода. |
| ContactsPresentation | contacts/contactRequests, society RequestContact/AcceptContact/RemoveContact с recipient PublicId. TransferRecipientSelected — локальный переход к BankPresentation, не перевод денег и не новый command. PM/голос/документы без разрешённой сессии не запрашиваются. |
| AuctionPresentation | Публичный summary, own/recipient, фиксированная цена/ставки, получение/отмена по LotVersion. List→auction-list(item,kind,initial,buyout,duration), Bid→auction-bid(lot,version,amount), Buy/Cancel/Collect→auction-buy/cancel/collect(lot,version). Kind0/1 соответствует текущему контракту. Нет чужих escrow/полного состояния вещи. |
| AuctionWarningPresentation | Отдельный фактический показ warnings; Painted→warning-delivered(lot,kind,token) только после завершённых кадров. Правила ниже. Это не кнопка «прочитано». |
| BankPresentation | Quote→bank-quote(recipient,amount); Resolve(LocalRequestId,snapshot,quote) принимает Token/RecipientCallsign/RecipientPublicId/Amount/Fee/Total из detail.transfer. Transfer→bank-transfer(recipient,amount,token). Получатель, комиссия и полный расход видны до подтверждения; UI проверяет согласованность суммы, не вычисляет тариф. |
| FacilitiesPresentation | Бункер/оснащение/проводник/регистратор, текущая принадлежность/долг/срок в Subject.Status/Description. Контекстные Actions готовит адаптер из конкретных текущих аргументов. Quote/Confirm/ExecuteFree несут ContextKey, а не произвольную строку сетевой команды. Exact action/args/operation хранятся в адаптере; платное предложение должно соответствовать выбранному контексту. |
| AdministrationPresentation | admin-change(revision,key,value,reason), admin-role(revision,recipient,rights,reason), admin-money(revision,recipient,balance,reason). Настоящий числовой Revision идёт в wire. Видны локальный мир, границы/последствия, адресат, «было → стало», основание. Аудит — только из разрешённых записей. Глобальных аккаунтных/release-операций нет. |
| GroupManagementPresentation | Название/набор, DefineRank/AssignRank: society command из GroupManagementIntentKind, group/name/tag/rank/recipient/permissions/mode. Для Recruitment передавать имя enum, не число UI. CreateOfferRequested(GroupCreationDraft) только открывает поток предложения регистратора; **не отправляет бесплатную society Create**. |

NavigationHud — дополнительный компонент к NavigationPresentation; всего компонентов 9: 7 окон, обязательный warning viewer и неинтерактивный навигационный HUD. Окна не являются готовыми prefab/сценами.

## Общий lifecycle и согласие

Интерактивные окна: Initialize(existingCanvas,font) → Show(snapshot), Apply(snapshot), Close(). События CloseRequested/ModalChanged объединяет адаптер через OR с остальными окнами, arrival, warnings, PTT/rebind. Они не создают Canvas/EventSystem, не опрашивают клавиши, не меняют Cursor/микрофон/стрельбу.

Requested содержит LocalRequestId, уникальный только в пределах экземпляра компонента. Адаптер сопоставляет `(view instance, LocalRequestId)` одному Operation GUID и точному payload. Повтор после потери ответа не создаёт нового Requested/Operation. Apply, смена вкладки, закрытие окна не снимают pending. Resolve(id,актуальная модель) освобождает только совпавший текущий запрос. Обновление снимает подготовленное согласие; редактирование формы сразу скрывает старое подтверждение/плату.

Bank и Facilities принимают quote/offer только через Resolve того запроса, который его запросил, и только для того же получателя/суммы или ContextKey. Завершённый offer не остаётся доступным для второго списания. Нет оптимистичных успеха/выплаты/выдачи. При error без модели адаптер сохраняет только ранее допустимые данные с учётом уже известных отзывов.

DTO после Apply не мутировать. Отсутствующее поле wire-ответа — не команда очистки; явная пустая модель отзывает содержимое. Global Denied очищает приватные списки в новых admin/facility/map/contact/auction моделях. Банковский баланс остаётся только собственным. UiPermissionSnapshot по умолчанию запрещает изменение. Наличие строки/кнопки не выдаёт прав.

## Карта, миникарта, компас

Границы и roads передаёт адаптер по канонической открытой географии. Из трёх places не строится выдуманная линия дороги. Маркеры только Place/PersonalNote/GroupMark/GroupMember; скрытые враги/мутанты/тайники/артефакты не запрашиваются. MapGraphic — настоящий uGUI mesh, координаты конечны и проверяются по переданным границам, аспект карты сохранён.

GroupAccess=false/новый GroupScope отзывает групповые метки и их редактирование. GroupMember показывается только при PositionsFresh и до PositionsValidUntilUnscaledTime. Deadline задаёт адаптер по локальным монотонным часам и согласованной допустимой давности. По истечении позиция убирается и из mesh/подписей, даже если новый ответ не пришёл. Мёртвые/отключившиеся отсутствуют в свежей проекции; отсутствующий участник не сохраняется в cache.

Миникарта/компас не перехватывают мышь и скрываются через SetOccluded для модального UI. NavigationHudSnapshot.Map может быть разрешённой выборкой с границами текущего обзора; исходную географию/позиции нельзя получать обходным поиском Unity объектов. HasHeading/HasTarget/TargetFresh ложны при неизвестных данных. GroupScope назначения сверяется с текущим членством; устаревшие расстояния/heading скрываются по сроку координат. Измерения — градусы и метры.

CompassTargetSelected — **локальный** выбор существующего ориентира для своего компаса. Он не требует права редактировать чужую групповую метку и не меняет её. При утрате источника/членства адаптер отзывает цель. MiniMapPreferenceRequested сохраняет локальное предпочтение. Сохранение личной заметки/назначения идёт отдельным society намерением, без автоматического маршрута.

## Аукцион и доказательство показа предупреждения

ListingReviewRequested(localId,draft) — запрос серверных условий через адаптер, **не придуманная auction-quote команда**. ApplyListingTerms(localId,точный draft,terms) отвергает старый номер/другую вещь/цену/срок/revision. Terms.Authoritative=false не показывает фиктивную нулевую плату и не разрешает выставление. Поля Fee/SaleCommission/Terms обязаны иметь достоверный серверный источник. В текущем GAMEPLAY_CONTRACT такого источника для аукциона нет; подключение платного выставления пока блокировано, остальное окно можно передавать отдельно.

Шаг и удержание конкретного лота не вычисляются из незафиксированных глобальных процентов. MinimumBid/HeldForThisLot/StorageDeadline — опциональные тексты с разрешённого источника; при отсутствии не придумываются. Ставка/покупка подтверждаются по версии, собственный лот покупать/ставить нельзя, полное удержание не изображается повторным расходом. Ends — окончание торгов, не срок хранения.

AuctionWarningPresentation.Initialize(canvas,font); Apply(explicitWarningsArray). **null запрещён**, чтобы ошибка/ответ без warnings не снимал блок. Painted отдаёт только LotId/Kind/Token; адаптер хранит один отдельный delivery Operation GUID на этот ключ и повторяет его при потере ответа.

SetDisplayEligibility(true) разрешён только когда адаптер гарантирует верхний, не перекрытый игровой слой. Viewer дополнительно проверяет фокус приложения, активный Canvas, полностью видимый rect, alpha, отсутствие cull, шейдер/глифы, совпадение сообщения и отсутствие overflow. После Canvas/mesh update **до** рендера ждёт WaitForEndOfFrame; сообщение должно оставаться на экране при фокусе две секунды. Только затем Painted. Это доказательство стабильного показа, не утверждение о прочтении человеком. До этого нет delivery события.

Обязательные идут первыми, уведомления показываются последовательно. BlockingChanged/BlocksControl остаются true до явного серверного snapshot без блокирующих warnings, независимо от Painted/OnDisable. Обязательное окно нельзя закрыть кнопкой. Обычное уведомление не блокирует мир. Перед показом mandatory адаптер закрывает/деактивирует нижележащие формы, сбрасывает их keyboard submit и OR-ит серверный S3ControlBlocked; delivery не является разрешением действий. Editor/batch/headless без реального кадра **не даёт подтверждения**. Всё это ещё требует native T3-проверки, включая alt-tab/перекрытие/длинный текст/потерю ответа.

## Платные услуги и админские данные

FacilityAction.ContextKey — ключ конкретного разрешённого action/args, включая предмет/помещение/маршрут/срок/слот/членство. UI его не отображает и не превращает в право. RequiresQuote по умолчанию true. Бесплатное действие требует явного AuthoritativeFree и отдельного просмотра. Названия/сроки/долг/выход/слот показываются в Description/Terms, не выводятся из отсутствующих правил. Quote Personal/Treasury/Total проверяются на неотрицательность/согласованную сумму; источник оплаты задаёт мир.

В актуальном S3Hud/S3ServiceOffersServer уже существует service-quote с detail.service {Action,Args,Title,Personal,Treasury,Total,UsesTreasury,Terms,Token} и token при подтверждении. GAMEPLAY_CONTRACT ещё не описывает это обновление. Согласовать с его владельцем; UI не меняет envelope/домен. Адаптер хранит Args, добавляет Token к **тем же** аргументам; ContextKey/LocalRequestId в wire не идут. Registrar subject связывает GroupCreationDraft с тем же платным потоком; нет автоматического Create из кнопки формы.

Admin TargetReviewRequested — локальный запрос разрешённого before-state адресата, **не новый admin-target command**. ApplyTarget проверяет локальный номер, адресата и revision. В текущем контракте read model текущих прав/баланса чужого адресата отсутствует. Не получать его сканированием чужого S1Player/непривилегированным API. Пока нет источника RightsKnown/BalanceKnown и явных разрешений, изменения адресата запрещены. Без Effect для параметра публикация тоже запрещена. Конфликт revision требует обновления, не скрытого повторного применения. Групповые права используют отдельный GroupRightOptionSnapshot, не admin-роль.

## Конкретные зависимости от gameplay

1. Эффективные action availability/reasons для нелидера и стабильные rank ID участника. Не сравнивать отображаемые имена рангов. Источник групповых Create requirements/allowed и предела полномочий выдающего.
2. Авторитетные terms платы выставления аукциона; минимальная ставка/своё удержание по лоту/срок хранения по необходимости точного показа. Нельзя брать незафиксированный процент и объявлять его сохранённым.
3. Согласовать текущий service-quote в GAMEPLAY_CONTRACT и привязки Facility ContextKey→точные args; не переносить транспорт в UI.
4. Разрешённый target before-state для admin-role/admin-money и описание последствий setting keys. Неизвестное оставлено default-denied.
5. Надёжная частота/давность NAV, границы/дороги, свой heading/позиция и выбранная цель; чистка по членству/смерти/отключению. При 5-секундном view нельзя изображать 1-секундную актуальность.
6. Только игровой координатор подключает package/адаптер, разрешает font/shader/Editor/native rendering/input. До этого финальная игровая готовность всех окон — общий blocker, а не основание объявить исходники проверенной игрой.

## Проверка

`python3 assets-source/ui/UI-001/next-02/compile-next.py --unity /Applications/Unity/Hub/Editor/6000.3.27f1/Unity.app --script-assemblies apps/unity/DevGame/Library/ScriptAssemblies`

PASS: 9 frozen + 7 next-01 + 14 next-02 = 30 C# файлов против фактических Unity6000.3.27f1 Core/UI/TMP/TextCore DLL. Хеши 0.2.0 и next-01 совпали. Нет транспортных imports. Список next-02 исходников и их контрольные суммы — next-02.sha256. Unity import/asmdef/native render/font/focus/gameplay не проверены. Полных тестов/review/нагрузок не запускалось; они остаются частью одного T3.
