# Утверждённый GUI — runtime v1 / 0.3.0

30.10.2026. **Написано и компилируется. В активную игру не подключено, в Unity не просмотрено.** Основание: владелец одобрил VIS-2026-10-30-v1 и 44 GUI ответом «да нормально»; [APPROVAL.json](../../../design-approval/VIS-2026-10-30-v1/APPROVAL.json). Одобренный дизайн-снимок не изменён.

Первый связный комплект: компактный HUD09, inventory10, trader15–16. Это реальные uGUI/TMP-компоненты, а не HTML/картинка поверх игры. HUD не содержит растрового мира/FP-рук: их рендерит настоящая игровая камера. Только разрешённую миникарту/предпросмотр экипировки может дать адаптер как Texture/RenderTexture.

## Подключение в окно gameplay

1. Заменить содержимое одноимённых 9 C# активного presentation, сохраняя их существующие `.meta`/GUID; добавить 4 новых C# из Runtime в ту же assembly. **Не подключать обе копии DevGame.Presentation одновременно.** Новые компоненты имеют отдельные одноимённые файлы. Staged next/next-02 этим переносом автоматически не включаются.
2. Перенести `Runtime/Resources/DevGamePresentation/RobotoCondensed-{Regular,SemiBold}.ttf` с OFL. Importer должен сохранять font data для TMP. `PresentationFont.CreateBundled()` создаёт настоящие SDF atlas/material обоих начертаний; вес 600 подключён к таблице TMP для выделения. Штатные TMP Essential Resources/Distance Field shaders нужны в player, как в прежнем контракте. Импорт и материал в игре ещё не проверены.
3. Прежние `GameplayPresentation.Initialize(font)`, `ApplyHud`, `ApplyInventory`, `ShowInventory`, `ShowTrade`, `CloseAll`, `SetUiScale` и события сохранены. Commerce подключается к тому же Canvas через `Initialize(gameplayRootRect,font)`, `ShowCatalog/ApplyCatalog`, `Close`. Новый EventSystem/input module пакет не создаёт.
4. Существующий адаптер сохраняет owner policy, transport, стабильный Operation/payload и обработку ACK. После определённого результата вызывает CompleteItemRequest/CompleteQuoteRequest/CompleteTradeRequest. Закрытие или обновление read model не снимает pending. Перед ShowTrade каталог закрывается адаптером.
5. Захват управления остаётся OR меню, arrival, warning, voice/rebind. I/Escape/Tab/PTT, курсор и блокировка выстрела — в gameplay-адаптере. Пакет не читает Input. После снятия всех блоков адаптер возвращает управление миру.

## API — добавления без удаления прежних полей

| Модель | Новые необязательные поля | Источник / отсутствие |
| --- | --- | --- |
| HudSnapshot | HeadingDegrees, CompassMarker | Собственный heading и разрешённое назначение; NaN означает отсутствие направления |
| HudSnapshot | MiniMapTexture, MiniMapLabel, MiniMapMessage | Разрешённый renderer NAV; без Texture постоянная рамка 220×155 показывает причину отсутствия |
| HudSnapshot | RadioFrequency, RadioStatus, RadioTransmitting | Настоящие данные голоса/рации; недоступность не заменяется макетным каналом |
| HudSnapshot | ChatLines | Только разрешённые строки; view выводит последние три, richText=false |
| HudSnapshot | InteractionBinding, FireMode, WeaponCondition, AmmoInMagazine, AmmoReserve | Текущие owner-only данные/переназначения; отрицательный боезапас не рисуется |
| InventorySnapshot | CharacterPreview | Готовая Texture/RenderTexture существующего персонажа; отсутствие явно показано |
| CatalogEntrySnapshot / SaleItemSnapshot | WeightGrams, Category | Реальная масса экземпляра/товара, категория; −1 означает неизвестную массу, не 0 кг |
| TradeSnapshot | ItemName, Description, PreviewIcon | Осмотр того же предмета/котировки; финансовый состав остаётся в Lines/Total/PaymentSource |

Существующие Hunger/Thirst/Stamina — 0..1 от текущих максимумов; Blood — готовая строка с единицами. InventoryBinding/VoiceBinding продолжают отображать реальные назначения. Не разбирать текст имени оружия ради определения типа/боезапаса. Не подставлять сведения о чужих игроках или скрытые географические объекты.

ItemRequested и QuoteRequested сохраняют прежние intent types и Revision. QuoteRequested ещё не совершает сделку. TradeConfirmed отдаёт прежние TraderId/Token/Revision только после отдельного согласия. Fingerprint согласия включает видимые строки, сумму, направление, источник оплаты, token/revision и текст осмотра с однозначными границами полей; обновление котировки сбрасывает согласие. Местное нажатие не изменяет деньги/вещи и не рисует успех.

## Ассеты и ограничения

AI-атлас — только дизайн-референс, в Resources его нет. Ни одного производного игрового Sprite из AI не произведено. ItemSnapshot.Icon, CatalogEntrySnapshot.Icon, SaleItemSnapshot.Icon, TradeSnapshot.PreviewIcon принимает только реальный готовый Sprite от игры. Сейчас отсутствие изображения явно видно как «Превью пока недоступно»/«Нет превью»; это **partial**, не готовый предметный арт. Производство нужных превью остаётся у команды root/art. Старый EquipmentDiagram сохранён ради совместимости исходников, в новых экранах не монтируется.

Плоские панели/границы/состояния кнопок — штатные Image/Outline. Шрифт Roboto Condensed 400/600 получен статической инстанциацией настоящего OFL-источника, без перерисовки глифов; [FONT_SOURCE.json](FONT_SOURCE.json). Производных текстур/материалов мира/оружия пакет не содержит. Размеры компактного HUD соответствуют утверждённой композиции: 420×48 компас, 240×130 физиология, 220×65 радио, 450×110 чат, 190×85 боезапас, 350×65 взаимодействие и 220×155 миникарта.

## Проверка и дальше

[COMPILE.md](evidence/COMPILE.md): 13 approved + 21 прежних staged C# компилируются против Unity6000.3.27f1 UI/TMP/TextCore, exit0. Активный пакет сверяется с active-baseline.json и не менялся. Оба статических TTF имеют кириллицу/₽/знаки и веса 400/600; это проверка исходника, не TMP runtime.

Не проверены: Unity import/asmdef/player, TMP shader/atlas/material, реальные Sprite/RenderTexture, композиция/Retina/масштаб, pointer/keyboard/focus/возврат управления и игровые ACK. Native-просмотр и исправления выполняются с gameplay в существующем T3, без нового полного гейта после каждой правки стиля. После открытия первого комплекта — перенос утверждённых композиций staged journal/group/storage на их действующие availability, затем остальных экранов. Совместимая компиляция staged не означает завершение их нового дизайна.
