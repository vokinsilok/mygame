# Контракт подключения UI к игре

30.10.2026. Владелец принял S2 и поручил S3. VIS-2026-10-30-v1 одобрен «да нормально». По опубликованной инструкции approved-runtime-v1 импортирован UI0.3.0:13C#/Roboto400/600/OFL, прежние GUID/meta сохранены, baseline и все supplySHA сверены. [Снимок импорта](../../work/s3-start/ui-approved-import/import.json). С этого момента пакет фиксирован для согласованной сборки и nativeпрогона; новые staged journal/group/storage ещё не подключены. Это sourceimport, не Unity/nativePASS. IMGUI сохраняет операции, которых ещё нет в новой оболочке. Координация: [UI_GAMEPLAY](../coordination/UI_GAMEPLAY.md), [UI-001](../tasks/UI-001.md).

## Владение и окно импорта

На текущем nativepolish окне общий координатор временно владеет activeadapter/Editor/native, UIветка — presentationRuntime только для найденных ошибок. Игровой writer эти области не меняет до release; R5/R6 и QAfault instrumentation пока только staged вне active. CURRENT/ART_WINDOW содержат фактические процессы.

**Различать pointerfailure инструмента и UI:** в прежнем S2 оконном прогоне владелец вручную подтвердил «Профиль открывается», тогда как диагностика CUA при отпущенном cursor передавала координатные клики в центр. В S3Mac12 два CUAcoordinateclick завершались noWindowsAvailable при работающих AX/screenshot; это не доказало игровой отказ. Реальный uGUIbinding route при этом прошёл с ownerACK. Поэтому текущий closeclick нельзя приписывать layout/raycast без проверки, пришёл ли pointer в ожидаемую позицию и какой объект реально получил EventSystem raycast. Программный Button.onClick не объявляется физическим кликом. Новый GUI отдельно проверяется после исправления его подтверждённых scroll/portrait проблем.

**Stamp с настоящими preview:** текущие ApplyInventory/ApplyCatalog сравнивают JsonConvert.SerializeObject(readmodel). После заполнения Sprite/Texture/RenderTexture нельзя сериализовать UnityEngine.Object рекурсивно: эти поля должны входить в локальный stamp как стабильный instanceID/assetrevision либо быть исключены и учитываться отдельно. CharacterPreview в исходном адаптере намеренно назначен после вычисления JSONstamp; новые ItemSnapshot.Icon/Catalog/Sale/Trade previews требуют той же защиты. Это касается только локального подавления лишних redraw, не сетевых/финансовых fingerprints.

Gameplay-координатор: активные Assets/сцена, DTO/серверные адаптеры, Packages/ProjectSettings, CURRENT, карточка S3, этот файл и единственный основной Unity Editor.
UI-ветка: packages/com.devgame.presentation, assets-source/ui, собственные STATUS/HANDOFF. Frozen 0.2.0 подключён через локальный manifest. Next-01 и next-02 пока вне активного пакета, их перенос согласуется отдельным окном.
Адаптер: Assets/DevGame/S3/Presentation/S3GameplayPresentationAdapter.cs. Подключены IS3GameplayPresentation, owner ACK LastActionOperation/LastActionResult и S3Hud.ResponseReceived/ReadSection. HUD, инвентарь и NPC-каталог/котировка — первые реальные экраны для Unity/T3. I открывает новое снаряжение; F8 сохраняет остальные действия.
Unity compile4/5 обнаружили ошибки GUID/API, исправлены; compile6 выполняется. Активная S3-сцена/player ещё не созданы. Один основной Editor на projectPath.

## Активные файлы

- apps/unity/DevGame/Assets/DevGame/S1/Runtime/S1Game.cs: Bootstrap/NGO, LocalPlayer, IsDedicated, S3Blocking; StartCommunication.
- Runtime/S1Player.cs: владелец readonly NetworkVariables/NetworkList; Request(S2Action,item,target,bodyPart), ConfigureProfile и legacy expedition actions.
- Runtime/S2Hud.cs: основное меню, I/Escape, вкладки F1–F8; F8 вызывает S3Hud.Draw(). Старые руки/лечение/изготовление не удалять.
- Runtime/S2HudNavigation.cs: клавиатурный выбор, Enter, scroll/focus; текстовые control names начинаются S2Text.
- Runtime/S3Hud.cs: действующий потребитель хозяйственной проекции, MonoBehaviour Game; Bind(NetworkManager,string serverId), Draw(), Request(string,JObject,Guid?), Receive(string), BlocksControl, LastMessage.
- Runtime/S2ItemView.cs: владелец получает ItemViews/Items, не чужой полный инвентарь.
- Server/S3WorldServer.cs: authenticated command lane, блокировки/commit/receipt, ответ только владельцу.
- Server/S3CommandsServer.cs: authoritative intentions/permissions; Server/S3ProjectionServer.cs: разрешённые read models.
- Server/S3CalendarServer.cs: аренда/аукцион/безопасные переходы; Server/S3EventsServer.cs создаётся для событий S1/S2.
- Runtime/S3WorldPresentation.cs: ApplyRooms(IEnumerable<S3StorageBunker>), ApplyEquipment(IEnumerable<S3StorageEquipment>); это геометрия, не UI-права.

Все Runtime/Server пути выше относительно apps/unity/DevGame/Assets/DevGame/S1. Код UI не импортирует Server assembly.

## Состояние персонажа и предметов

Сеть S3: NGO203, профиль s3.0.0-dev; HTTP/IPC s1-v1. Сохранения Format5 с чтением1–4. Эти детали в обычных игровых меню не показывать.
S1Player проецирует Money, Level, Weight/CarryLimit (граммы), Hunger/Thirst/Stamina, Blood (мл), здоровье частей/кровотечения, Hands, Life/Sleeping, ArrivalSelectionAllowed, S3ControlBlocked, ActionEnds/Duration, Callsign/PublicId, owned ItemViews.
S2ItemView содержит UID, Parent/слот, template/quantity, H/M, charge/water/contamination и доступные свойства. Дерево/занятые руки/резервы проверяет сервер. Клиент не создаёт UID и не меняет вес/прочность/баланс.
StaminaMaximum и WeaponSwayMultiplier подключены; максимум выносливости брать из NV, не из константы100.

## Хозяйственный read model

Подробный wire shape/формы: work/s3-start/ui-contract.md. Текущий ответ s3-result — JObject:
`{server,operation,message,error,replayed,self,traders,lots,questDefinitions,runs,rewards,group,groups,contacts,contactRequests,points,bunkers,equipment,containers,map,settings,audit,warnings,detail,pages}`.
self: publicId/callsign/money/level/reserved; деньги целые. PublicId — неизменный ID для банка/PM, не UUID аккаунта.
traders: id/name/near/rows(id/name/stock/sell/buy). sell/buy — разрешённые направления, не цены. Итог только из подтверждаемой котировки detail.trade.
lots: опубликованный summary, version, title/seller, kind0fixed/1bid, status0active/1pending/2issued/3deleted, initial/bid/buyout/end, own/recipient. Чужие escrow/полное состояние предмета не передаются.
quests: определения, текущие личные/групповые runs с objective progress, собственные reward rights и remaining items; деньги/XP фиксируются раньше предметного получения.
group: только актуальная группа, разрешённые ранги/состав/заявки/приглашения/казна; документы/контакты показывают publicId/callsign. После выхода старый group cache отзывается.
containers: содержимое только при текущем физическом доступе/членстве/праве. Свои equipment metadata сохраняются и после снятия/выхода; это не доступ к чужому содержимому.
map: открытая география3опорных точек, личные заметки/назначение, текущие group marks/members; не показывать автоматически мутантов/тайники/артефакты.
settings/audit: только по текущей отдельной локальной компетенции. Отсутствующая панель не выдаёт права; сервер отклоняет старое окно.
rooms/roomEquipment: scoped geometry текущего посещения, передавать S3WorldPresentation; не трактовать как открытый список чужих помещений.
pages.hasMore обозначает ограниченный вывод; не скрывать это от игрока. Полноценная пагинация при больших списках ещё требует интеграции.

## Команды

Envelope s3-command: `{server,operation,action,args}`; operation — стабильный Guid одного намерения. Sender связывается с действующей lease/персонажем сервером.
Банк: bank-quote / bank-transfer (recipient publicId, amount, затем token). Показывать позывной/ID, сумму, комиссию и общий расход до подтверждения.
NPC: shop-quote/shop-buy, shop-sale-quote/shop-sell (trader, catalog/quantity либо item, token). Пересчёт состава/цены/возвращаемых частей требует новой котировки.
Аукцион: auction-list(item,kind,initial,buyout,duration); auction-bid(lot,version,amount); auction-buy/cancel/collect(lot,version).
Задания: quest-accept(quest,group); quest-submit(run,objective,item,quantity); quest-complete(run); quest-claim(reward,item,quantity).
Общество: society с command enum и явными полями; текущие варианты в Runtime/S3Society.cs. Согласие на контакт/вступление — отдельное намерение адресата.
Хранение/бункер/проводник: storage с command из S3StorageAction, bunker/equipment/item/point/route/destination/permanent/slot. Положение, доступ и цена проверяются сервером.
Админ: admin-change(revision,key,value,reason), admin-role(revision,recipient,rights,reason), admin-money(revision,recipient,balance,reason). Разница/границы/основание до подтверждения, конфликт revision требует обновления.
warning-delivered(lot,kind,token) отправляется автоматически после реального Repaint обязательного предупреждения, а не после кнопки «прочитано».
Не посылать server event/eligibility/права/чужой state, внутренний UUID персонажа или новую физическую позу как намерение клиента.

## Pending, ошибки, фокус

Показывать ожидание и сохранять прежний operation + точный payload для повтора после потери ответа. Новый operation для повтора может создать вторую законную покупку.
Окончательный успех — durable receipt сервера; локальная анимация/нажатие не меняют имущество. Отказ сохраняет прежние значения.
error/message передавать игроку понятным русским текстом; не подменять ошибку успехом/красивой анимацией. Не оставлять устаревшую котировку подтверждаемой после отказа.
Полученный snapshot заменяет его явные поля, пустые group/marks/rooms отзывает кэш. Пакет error без модели сохраняет прежний допустимый cache.
View refresh — отдельное чтение; текущий IMGUI обновляет примерно раз5с и после команды. Для NAV координат нужен1с (ещё подключается).
I/Escape и обычный ввод передаются avatar только когда игровой интерфейс не захватывает фокус. Открытый UI/arrival/обязательные warnings объединяются через OR, закрытие одного окна не снимает другой блок.
Серверный S3ControlBlocked запрещает движение и игровые intents до устойчивой фиксации warning delivery; локальный BlocksControl удерживается до нового snapshot без blocks.
Текстовый ввод не должен случайно стрелять/использовать предмет/двигать персонажа; voice capture и rebinding также сохраняют собственный фокус.

## Ещё меняется / проверка

Сейчас связываются S1/S2 event commits, XP/боевой период, paid station/reservations, group chat, игровые часы и точки появления. UI не замораживает отсутствующий контракт догадкой.
Нужны предварительные server offers/цены услуг бункера/оснащения/регистратора/проводника; текущая форма их не выдумывает. Координатор дополнит read model до игрового показа.
Новый UI принимает те же read models/команды через адаптер; смена wire/сохранений/механики ради оформления не разрешена.
До интеграционного снимка — необходимая компиляция/адресный просмотр. Игровая проверка, исправления/повтор, независимое review и нагрузка остаются внутри одного T3. Экспорт UI не означает проверку в игре.

## Read models и ближайшее окно

`inventory` содержит owner version и точный fingerprint каждого корня, массу полного дерева, reserved и actions{kind,can,reason}; старый/отсутствующий fingerprint запрещает действие. `traders[].ownedSaleItems` содержит id/name/canQuote/reason по реальным QuoteSale. Транспортный ACK завершает исходный устойчивый item operation, включая длительное применение. Pending/retry не создаёт новый operation.
`spawns` — доступные points/kits и offers, DrawArrival/DrawRespawn/DrawPurchases используют только его. Вход продолжает тело; комплект только при устойчивом рождении.
`self.pendingAuctionCredit` — лишь собственное не поместившееся в Int32-кошелёк начисление; оно сохранено, отдельно получаемо `auction-money`, не исчезает на restart.
`groupAvailability`/`storageAvailability` готовятся отдельным bounded readonly helper: эффективные права из HasPermission, точные proposals для известных аргументов, unknown→needsInput. Paid→canQuote и обязательный service-quote; capacity/pendingRefunds не выводить из rank/name. До интеграции этих полей UI default-denied.

Первое адресное окно — текущий frozen HUD/инвентарь/торговля: font/input/click, actual owner policy, quote→confirm, pending/reject, fallback F8 и arrival/warnings. Затем staged quest/group/storage на настоящих availability. Это часть единого T3, не отдельный повтор полного gate.

## Адресный checkpoint подключения next-01/next-02

T3, 30.10.2026: первые выбранные реальные экраны — frozen 0.2.0 HUD, снаряжение и торговля. Native Mac5 прошёл owner/admission, обязательный экран и spawn-select continue; новое меню упало при runtime TMP initialization. Проверка не засчитана; Mac7 импортирует официальный UGUI2.0 TMP Essential Resources/settings и включает три TMP shaders. Пакет0.2.0 и его14хешей не менялись. До подтверждённого открытия этих экранов staged next-01/next-02 не переносить в активный пакет, чтобы не смешать дефекты импорта и новых адаптеров.

Готовые source readmodels: groupAvailability/storageAvailability уже подключены в projection; members[].rankId добавлен (rank остаётся только подписью). Эффективные rights/capacity/pendingRefunds — из availability.current, не из rank. Конкретные unknown target/amount → needsInput, VIEW_LIMIT — отдельный отказ. Подробнее shape/budget: work/s3-start/availability-handoff.md.

Аукцион: source auctionTerms={listingFeePercent,saleFeePercent,bidStepPercent,durations,maximumActiveLots}. Для новой вещи обязательно service-quote {action:"auction-list",params:{item,kind,initial,buyout,duration}}, затем отдельный auction-list с теми же Args и Token. Detail.service сохраняет точную Personal/Total и Terms о комиссии/шаге; commit повторно считает по pure List, token включает live revision. Обычная отмена возвращает вещь, плата не возвращается; техническая отмена — отдельное полномочие. Это source изменение после Mac5, требуется общий rebuild/server-runtime.

Service ContextKey остаётся локальным идентификатором UI. Wire params точны как Runtime/S3Hud.Storage()/Server.ApplyS3Storage; сначала context→конкретные args, затем service-quote, никакого исполнения по одному выбору. Root не добавляет transport в UI-пакет.

Оставшиеся конкретные зависимости staged UI: quest per-action can/reason (личный submit/claim зависит от live UID/веса/жизни; общий Complete может требовать загруженных offline получателей); разрешённый target before-state admin-money/admin-role; точная минимальная ставка/собственное удержание/конец хранения по каждому lot; признак полного набора географии/дорог и давность NAV, чтобы частичный view не выдавался за полную карту. Пока этих полей нет — действия default-denied и fallback F8. NAV push уже1Гц, групповые координаты/marks только текущим членам; UI обязан отзывать кэш по смене group и не оживлять stale позиции. Новые поля не выдумывать по опубликованному имени/инвентарю/типу вещи.

Ближайшее окно переноса next: после passed открытия frozen экранов и checkout UI package supply, первыми журнал заданий/частичная награда и group/storage на готовых availability; их доменная логика уже доступна через F8. Полный новый UI пока не объявлен готовым/проверенным/принятым.

TMP support: официальный Essentials archive из установленного com.unity.ugui2.0 импортирован отдельным async batch `S3Builder.ImportPresentationResources` (без -quit; callback/90sdeadline). Assets/TextMesh Pro/Resources/TMP Settings.asset и bundled shaders входят в проект; GraphicsSettings always includes Mobile/Distance Field, Distance Field, Sprite. LiberationSans fallback сохраняет Fonts/LiberationSans - OFL.txt; интерфейс по-прежнему использует PT Sans frozenпакета/OFL. Compile build guard `EnsurePresentationSupport` проверяет наличие; author S2/S3 сцен не сохраняет. Unity-tmp-import-1: S3_TMP_SUPPORT_READY; Mac8 сейчас проверяет player.

## Прямое изменение владельца: visual approval pending

Дальнейшая интеграция нового визуала/GUI заморожена до одобрения полного visual design pack. Frozen0.2.0 уже подключён как provisional functional view; его текущие кадры — техническое evidence, не принятый дизайн. Staged next-01/next-02 и новый DayZ-style GUI не переносить в player до approval. Сохраняются WIP/source/data, продолжаются только функциональные T3 и исправления прав/денег/UID/ошибок текущего маршрута.

Найденные реальные исходники нашего DayZ для design-only: /Users/vokinsilok/PycharmProjects/MGStalkerMods/src/ClientMods/MG_StalkerPDA/gui/layouts/pda.layout и minimap_zones.layout; соседние gui/layouts/guides/*.layout. Они служат референсами, архитектуру/данные старой платформы не восстанавливать. В DevGame найдены технические реальные кадры S3 в work/s3-t3-stand/stands/t3-r1/private/native-e67a2a4f2c27495195974944aad685e3 (не DayZ референсы); DayZ screenshot files здесь не подтверждены. Искать весьчужойпроект/публиковатьдампыдляэтогоненужно.

Технический T3 checkpoint: Mac9/Linux5 route19steps (вход/актуальныйинвентарь/каталог/реальныесон+Wake) passed. Физические клики CUA не подтверждены: актуальныйAX/screenshot доступны, input возвращает noWindowsAvailable после Raise; это не засчитано. Mac12 отдельно выполнил связь существующей uGUI-кнопки с адаптером и настоящим owner server ACK (не аппаратный клик): выбор карабина→«Убратьизрук», последующий кадр и итоговыйNV. Новый дизайн/визуал не внедрялся; он ждёт approval designpack assets-source/design-approval/VIS-2026-10-30-v1/index.html, docs/art/VISUAL_DESIGN_APPROVAL.md.
