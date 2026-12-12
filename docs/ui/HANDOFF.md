# UI-001 — передача игровому координатору

30.10.2026. **Дизайн VIS-2026-10-30-v1/44 GUI принят владельцем. Первый approved runtime написан и компилируется; в активную игру не подключён.** [Решение](../../assets-source/design-approval/VIS-2026-10-30-v1/APPROVAL.json). Активные сцены, адаптеры, manifest и package0.2.0 — у gameplay.

## Новая поставка

[approved-runtime-v1 / 0.3.0](../../assets-source/ui/UI-001/approved-runtime-v1/README.md): 13 C# и настоящие Roboto Condensed400/600 + OFL. Компактный HUD09, трёхколоночный inventory10, сетка trader15 и отдельное согласие trader16. Runtime не использует AI-картинки, HTML или растровый world/FP overlay. Нет второго транспорта/кошелька/framework.

**Не добавлять параллельную assembly.** В согласованное окно заменить 9 одноимённых исходников активного пакета с сохранением `.meta`/GUID, добавить 4 новых C# и шрифтовые Resources. Полная таблица добавленных необязательных полей, жизненный цикл, ассеты и маршрут компиляции — в README поставки. Старые события/intent types/методы сохранены; новый контракт не требует изменения wire/save/server rules.

- `GameplayPresentation`: Initialize/ApplyHud/ApplyInventory/ShowInventory/ShowTrade/CloseAll/SetUiScale и ItemRequested/TradeConfirmed/RefreshRequested/CloseRequested/ModalChanged.
- `CommercePresentation`: Initialize на существующем Canvas, ShowCatalog/ApplyCatalog/Close, QuoteRequested/RefreshRequested/CloseRequested/ModalChanged.
- Pending снимается CompleteItemRequest/CompleteQuoteRequest/CompleteTradeRequest только после определённого ответа. Один Operation и точный payload хранит адаптер. Новая котировка сбрасывает согласие; показанная сумма/состав/источник защищены fingerprint до TradeConfirmed. Успех требует durable receipt.
- HUD heading/NAV/radio/chat/ammo и Sprite/RenderTexture подключаются из настоящих разрешённых read models. Unknown не превращается в макетное значение. Отсутствующие item/character previews — явно partial. Root/art готовит реальные ассеты, владелец их вручную производить не должен.
- I/Escape/Tab, PTT/rebind, EventSystem, курсор, блокировка выстрела и OR arrival/warnings — у существующего игрового адаптера. Пакет Input не читает и чужую блокировку не снимает.

## Проверка и окно T3

13 approved + 21 staged C# против Unity6000.3.27f1 UI/TMP/TextCore: exit0. Активный пакет совпал с active-baseline.json; данные/сохранения не изменялись. Оба статических TTF содержат нужную кириллицу/₽. [Факт компиляции](../../assets-source/ui/UI-001/approved-runtime-v1/evidence/COMPILE.md), хеши — `approved-runtime-v1/SUPPLY.json`.

Нужно в том же T3: TMP import/atlas/shader/material, отсутствие дубля старого HUD, реальная карта/рация/боезапас, Sprite/персонаж, читаемость и масштаб/Retina; pointer/keyboard/focus/возврат в мир; owner policy, quote→новое согласие→ACK, reject/stale/pending/retry без повторной операции. Не запускать новый полный gate после каждого стиля. Пока это не native-tested и не принятие реализации владельцем.

## Сохранённые staged экраны

[Next-01](../../assets-source/ui/UI-001/next/README.md): Journal/GroupDesk/Storage (7 C#). [Next-02](../../assets-source/ui/UI-001/next-02/README.md): Navigation/Contacts/Auction/Warning/Bank/Facilities/Administration/GroupManagement (14 C#). Они компилируются с новым API, но их прежняя композиция ещё не перенесена в утверждённый дизайн. Не включать весь набор вместе с первой заменой автоматически.

Следующий комплект — журнал/частичные награды и group/storage на актуальных availability, затем остальные экраны. Источник конкретных команд, прав, fees/rank IDs/NAV freshness/admin before-state — [GAMEPLAY_CONTRACT](GAMEPLAY_CONTRACT.md), не старые preview/исследования. Staged LocalRequestId остаётся корреляцией view, не Operation GUID; Resolve прежнего запроса не снимает новый pending. Mandatory warning заменяется только после достоверного кадра/фокуса и server receipt в native-просмотре.
