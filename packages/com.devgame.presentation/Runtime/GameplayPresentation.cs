using System;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;
using U = DevGame.Presentation.ApprovedUi;

namespace DevGame.Presentation
{
    // Клиентское представление: намерения и read models, без транспорта/кошелька/Input.
    public sealed class GameplayPresentation : MonoBehaviour
    {
        public event Action<ItemIntent> ItemRequested;
        public event Action<TradeIntent> TradeConfirmed;
        public event Action RefreshRequested, CloseRequested;
        public event Action<bool> ModalChanged;
        TMP_FontAsset font;
        RectTransform hud, shell, equipment, items, details, trade;
        TextMeshProUGUI status;
        VitalHud vitalHud;
        InventorySnapshot inventory = new InventorySnapshot { State = ViewState.Loading };
        TradeSnapshot quote;
        string selected = "", approvedFingerprint = "";
        ItemCategory filter;
        bool initialized, tradeSent, itemSent, quoteFresh, resetInspector;
        string inventoryView = "";
        public bool IsOpen => shell != null && shell.gameObject.activeSelf;
        public bool HasModal => IsOpen || (trade != null && trade.gameObject.activeSelf);

        public void Initialize(TMP_FontAsset cyrillicFont)
        {
            if (initialized) throw new InvalidOperationException("Presentation already initialized.");
            if (cyrillicFont == null) throw new ArgumentNullException(nameof(cyrillicFont));
            if (!cyrillicFont.HasCharacters("АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя", out uint[] missing, true, true))
                throw new ArgumentException("Presentation requires full Cyrillic coverage.", nameof(cyrillicFont));
            font = cyrillicFont;
            var canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 80; canvas.vertexColorAlwaysGammaSpace = true;
            var scaler = gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();
            hud = T.Rect("HUD09", transform, Vector2.zero, Vector2.one); vitalHud = new VitalHud(hud, font);
            shell = U.Frame(transform, font, "СНАРЯЖЕНИЕ", () => CloseRequested?.Invoke(), out var body, out status);
            U.ThreeColumns(body, out equipment, out items, out details);
            trade = T.Rect("Trade16", transform, Vector2.zero, Vector2.one);
            initialized = true; RenderInventory(); shell.gameObject.SetActive(false); trade.gameObject.SetActive(false);
        }
        public void SetUiScale(float scale)
        { RequireReady(); GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080) / Mathf.Clamp(scale, .85f, 1.35f); }
        public void ShowInventory(bool open)
        {
            RequireReady(); shell.gameObject.SetActive(open);
            if (open) { trade.gameObject.SetActive(false); resetInspector = true; RenderInventory(); PresentationNavigation.SelectFirst(shell); }
            ModalChanged?.Invoke(HasModal);
        }
        public void CloseAll()
        { RequireReady(); shell.gameObject.SetActive(false); trade.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        public void ApplyHud(HudSnapshot value)
        { RequireReady(); vitalHud.Apply(value ?? throw new ArgumentNullException(nameof(value))); }
        public void SetHudVisible(bool visible)
        { RequireReady(); hud.gameObject.SetActive(visible); }
        public void ApplyInventory(InventorySnapshot value)
        {
            RequireReady(); inventory = value ?? throw new ArgumentNullException(nameof(value));
            if (IsOpen && inventoryView != PresentationViewSignature.Inventory(inventory)) RenderInventory(); // Модель/Revision обновлены даже без пересборки view.
        }
        public void CompleteItemRequest() { itemSent = false; if (initialized && IsOpen) RenderInventory(); }
        public void CompleteTradeRequest()
        { tradeSent = false; quoteFresh = false; approvedFingerprint = ""; if (initialized && quote != null) RenderTrade(); }
        public void ShowTrade(TradeSnapshot value)
        {
            RequireReady(); quote = value ?? throw new ArgumentNullException(nameof(value)); approvedFingerprint = ""; quoteFresh = true;
            shell.gameObject.SetActive(false); trade.gameObject.SetActive(true); RenderTrade(); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(trade);
        }
        void OnDisable()
        { if (!initialized) return; shell.gameObject.SetActive(false); trade.gameObject.SetActive(false); ModalChanged?.Invoke(false); }

        void RenderInventory()
        {
            var saved = PresentationNavigation.Capture(shell); string previousSelected = selected;
            inventoryView = PresentationViewSignature.Inventory(inventory);
            U.Clear(equipment); U.Clear(items); U.Clear(details);
            bool visible = inventory.State != ViewState.Denied && inventory.State != ViewState.Loading;
            U.Heading(equipment, font, "СНАРЯЖЕНИЕ");
            RectTransform listBody;
            if (!visible)
            {
                var loading = U.Inset(equipment, "State", 0, 60, 0, 0); T.Scroll(loading, out var slotsState);
                listBody = U.ScrollPanel(details, font, "КАРТОЧКА ПРЕДМЕТА");
                selected = ""; Row(slotsState, StateName(inventory.State), 21, T.Muted, 72);
                Row(listBody, inventory.Message, 18, T.Muted, 100);
                status.text = StateName(inventory.State) + "   " + inventory.Message;
                PresentationNavigation.Restore(shell, saved); return;
            }
            var preview = T.Rect("CharacterPreview", equipment, new Vector2(0, 1), Vector2.one, new Vector2(20, -320), new Vector2(20, 80)); U.Surface(preview, T.Back);
            if (inventory.CharacterPreview != null)
            {
                var image = U.Inset(preview, "Model", 1, 1, 1, 1).gameObject.AddComponent<RawImage>(); image.texture = inventory.CharacterPreview; image.raycastTarget = false;
                var aspect = image.gameObject.AddComponent<AspectRatioFitter>(); aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
                aspect.aspectRatio = (float)inventory.CharacterPreview.width / Math.Max(1, inventory.CharacterPreview.height);
            }
            else { var label = T.Text(U.Inset(preview, "Partial", 12, 12, 12, 12), font, "Предпросмотр экипировки\nпока недоступен", 16); label.alignment = TextAlignmentOptions.Center; label.color = T.Muted; }
            var slotArea = U.Inset(equipment, "EquipmentSlots", 0, 336, 0, 0); T.Scroll(slotArea, out var slots);
            // Сначала занятые слоты; пустые остаются доступны для просмотра ниже.
            for (int pass = 0; pass < 2; pass++)
                foreach (var slot in inventory.Equipment ?? Array.Empty<EquipmentSnapshot>())
                {
                    if (slot == null || (string.IsNullOrEmpty(slot.ItemId) ? 1 : 0) != pass) continue; string id = slot.ItemId;
                    U.EquipmentRow(slots, font, slot, () => Select(id, true));
                }
            Row(slots, "Вес включает надетое, руки и установленные части без двойного учёта.", 16, T.Muted, 80);
            var heading = U.Box(items, "Heading", 20, 14, 850, 32); T.Text(heading, font, "ОБЩИЙ ИНВЕНТАРЬ", 20);
            var metrics = T.Rect("Metrics", items, new Vector2(0, 1), Vector2.one, new Vector2(16, -128), new Vector2(16, 60));
            Metric(metrics, 0, "МАССА / ЛИМИТ", U.Weight(inventory.WeightGrams) + " / " + U.Weight(inventory.CapacityGrams));
            Metric(metrics, 1, "ПОЗИЦИИ", (inventory.Items?.Length ?? 0).ToString(CultureInfo.InvariantCulture));
            Metric(metrics, 2, "СВОБОДНО", U.Weight(Math.Max(0, inventory.CapacityGrams - inventory.WeightGrams)));
            var filters = T.Rect("Filters", items, new Vector2(0, 1), Vector2.one, new Vector2(16, -184), new Vector2(16, 140));
            int index = 0;
            foreach (ItemCategory category in Enum.GetValues(typeof(ItemCategory)))
            {
                var capture = category; int i = index++;
                var cell = T.Rect("Filter", filters, new Vector2(i / 6f, 0), new Vector2((i + 1) / 6f, 1), new Vector2(2, 0), new Vector2(2, 0));
                var button = T.Button(cell, font, CategoryName(category), () => { filter = capture; RenderInventory(); }); button.name = "filter:" + category;
                button.targetGraphic.color = category == filter ? U.Selected : T.Raised; button.GetComponentInChildren<TextMeshProUGUI>().fontSize = 15;
            }
            var gridArea = U.Inset(items, "Items", 16, 200, 16, 16); var grid = U.Grid(gridArea);
            ItemSnapshot current = null, first = null; int count = 0;
            foreach (var item in inventory.Items ?? Array.Empty<ItemSnapshot>())
            {
                if (item == null || (filter != ItemCategory.All && item.Category != filter)) continue;
                if (first == null) first = item; if (item.Id == selected) current = item; count++;
            }
            if (current == null) { current = first; selected = current == null ? "" : current.Id; }
            foreach (var item in inventory.Items ?? Array.Empty<ItemSnapshot>())
            {
                if (item == null || (filter != ItemCategory.All && item.Category != filter)) continue; string id = item.Id;
                U.Card(grid, font, "item:" + id, item.Name, "ЛИЧНЫЙ ПРЕДМЕТ  ·  ×" + item.Quantity, item.Location + "\nМасса  " + U.Weight(item.WeightGrams), item.Icon, id == selected, () => Select(id));
            }
            if (count == 0) { var empty = T.Text(gridArea, font, "В этом разделе нет вещей.", 21); empty.color = T.Muted; empty.alignment = TextAlignmentOptions.Center; }
            if (current == null)
            {
                listBody = U.ScrollPanel(details, font, "КАРТОЧКА ПРЕДМЕТА"); Row(listBody, "Выберите вещь в списке или экипировке.", 21, T.Muted, 90);
            }
            else
            {
                listBody = U.Inspector(details, font, "КАРТОЧКА ПРЕДМЕТА", current.Icon, (current.Name ?? "").ToUpperInvariant(), current.Location, current.Condition,
                    "Масса / количество  " + U.Weight(current.WeightGrams) + " / " + current.Quantity + " шт.");
                Row(listBody, current.Description, 18, T.Muted, 90);
                for (int pass = 0; pass < 2; pass++)
                foreach (var permission in current.Actions ?? Array.Empty<ActionSnapshot>())
                {
                    if (permission != null && (permission.Allowed ? 0 : 1) != pass) continue;
                    if (permission == null) continue; var action = permission.Action; string id = current.Id;
                    var button = T.Button(listBody, font, ActionName(action), () => RequestItem(id, action), permission.Allowed && CanAct() && !itemSent);
                    button.name = "action:" + action; T.Height(button, 48);
                    if (action == ItemAction.Use) { button.targetGraphic.color = U.Green; button.GetComponentInChildren<TextMeshProUGUI>().color = T.Back; }
                    if (!permission.Allowed) Row(listBody, string.IsNullOrEmpty(permission.Reason) ? "Действие недоступно в текущем состоянии." : permission.Reason, 16, T.Muted, 62);
                }
            }
            status.text = StateName(inventory.State) + "   " + inventory.Message + (inventory.WeightGrams > inventory.CapacityGrams ? "   Перевес: новые поступления ограничены." : "") + (itemSent ? "   Ожидаем ответ…" : "");
            if (inventory.State == ViewState.Error || inventory.State == ViewState.Stale)
            { if (!string.IsNullOrEmpty(inventory.Message)) Row(listBody, inventory.Message, 18, T.Muted, 72); T.Height(T.Button(listBody, font, "Обновить сведения", () => RefreshRequested?.Invoke()), 46); }
            PresentationNavigation.Restore(shell, saved);
            if (resetInspector || previousSelected != selected)
            {
                PresentationNavigation.Top(details);
                foreach (var button in items.GetComponentsInChildren<Button>())
                    if (button.name == "item:" + selected) { PresentationNavigation.Reveal(button.transform); break; }
            }
            resetInspector = false;
        }
        void Metric(Transform parent, int index, string label, string value)
        {
            var r = T.Rect("Metric", parent, new Vector2(index / 3f, 0), new Vector2((index + 1) / 3f, 1), new Vector2(4, 0), new Vector2(4, 0)); U.Surface(r, T.Raised);
            T.Text(U.Box(r, "Label", 12, 8, 260, 18), font, label, 12).color = T.Muted;
            T.Text(U.Box(r, "Value", 12, 28, 285, 34), font, value, 25);
        }
        void RequestItem(string id, ItemAction action)
        {
            if (!CanAct() || itemSent) return;
            foreach (var item in inventory.Items ?? Array.Empty<ItemSnapshot>())
                if (item != null && item.Id == id)
                    foreach (var permission in item.Actions ?? Array.Empty<ActionSnapshot>())
                        if (permission != null && permission.Action == action && permission.Allowed)
                        { itemSent = true; RenderInventory(); ItemRequested?.Invoke(new ItemIntent(id, action, inventory.Revision)); return; }
        }
        void RenderTrade()
        {
            var saved = PresentationNavigation.Capture(trade); U.Clear(trade);
            U.Frame(trade, font, "ПОДТВЕРЖДЕНИЕ СДЕЛКИ", () => CloseRequested?.Invoke(), out var body, out var state, "ЭКОНОМИКА");
            U.ThreeColumns(body, out var offer, out var composition, out var confirmation);
            var left = U.ScrollPanel(offer, font, "ПРЕДЛОЖЕНИЕ"); Row(left, quote.TraderName, 25, T.Ink, 44);
            U.Preview(left, font, quote.PreviewIcon, quote.PreviewIcon != null ? 180 : 76); Row(left, quote.ItemName, 23, T.Ink, 54);
            if (!string.IsNullOrEmpty(quote.Description)) Row(left, quote.Description, 17, T.Muted, 72);
            var lines = U.ScrollPanel(composition, font, "ПРОВЕРЬТЕ СОСТАВ И ЦЕНУ");
            Row(lines, quote.Direction, 23, U.Green, 36);
            U.QuoteHeading(lines, font);
            foreach (var line in quote.Lines ?? Array.Empty<TradeLineSnapshot>())
                if (line != null) U.QuoteLine(lines, font, line);
            Row(lines, "ИТОГО  " + U.Money(quote.Total), 32, T.Amber, 60);
            var confirm = U.ScrollPanel(confirmation, font, "ПОДТВЕРЖДЕНИЕ");
            Row(confirm, "Источник оплаты\n" + quote.PaymentSource, 20, T.Ink, 64);
            Row(confirm, "Изменение цены или состава требует нового согласия.", 18, T.Muted, 60);
            if (!string.IsNullOrEmpty(quote.Message)) Row(confirm, quote.Message, 18, quote.State == ViewState.Error || quote.State == ViewState.Denied ? T.Danger : quote.State == ViewState.Stale ? T.Amber : T.Muted, 60);
            bool ready = quoteFresh && quote.State == ViewState.Ready && quote.CanConfirm && !tradeSent && !string.IsNullOrEmpty(quote.Token) && !string.IsNullOrEmpty(quote.TraderId);
            var approve = T.Button(confirm, font, approvedFingerprint == Fingerprint(quote) ? "Состав и сумма подтверждены" : "Подтверждаю состав и сумму", () => { approvedFingerprint = Fingerprint(quote); RenderTrade(); }, ready); approve.name = "trade:approve"; T.Height(approve, 58);
            var consent = U.Box(approve.transform, "Consent", 14, 18, 22, 22); U.Surface(consent, approvedFingerprint == Fingerprint(quote) ? U.Green : T.Back).raycastTarget = false;
            approve.GetComponentInChildren<TextMeshProUGUI>().margin = new Vector4(48, 5, 14, 5);
            bool canCommit = ready && approvedFingerprint == Fingerprint(quote);
            var commit = T.Button(confirm, font, tradeSent ? "Ожидаем ответ…" : "Подтвердить сделку", () =>
            {
                if (!quoteFresh || tradeSent || quote.State != ViewState.Ready || !quote.CanConfirm || approvedFingerprint != Fingerprint(quote)) return;
                tradeSent = true; RenderTrade(); TradeConfirmed?.Invoke(new TradeIntent(quote.TraderId, quote.Token, quote.Revision));
            }, canCommit); commit.name = "trade:confirm"; commit.targetGraphic.color = canCommit ? T.Amber : T.Raised; commit.GetComponentInChildren<TextMeshProUGUI>().color = canCommit ? T.Back : T.Muted; T.Height(commit, 54);
            T.Height(T.Button(confirm, font, "Отмена", () => CloseRequested?.Invoke()), 48);
            if (!quoteFresh || quote.State == ViewState.Stale || quote.State == ViewState.Error) T.Height(T.Button(confirm, font, "Обновить сведения", () => RefreshRequested?.Invoke()), 48);
            state.text = (quoteFresh ? StateName(quote.State) + "   " + quote.Message : "Для следующей сделки запросите новый расчёт.");
            PresentationNavigation.Restore(trade, saved);
        }
        static string Fingerprint(TradeSnapshot value)
        {
            var key = new StringBuilder();
            void Add(string text) { text = text ?? ""; key.Append(text.Length).Append(':').Append(text); }
            Add(value.ItemName); Add(value.Description); Add(value.TraderId); Add(value.TraderName); Add(value.Token); Add(value.Revision); Add(value.PaymentSource); Add(value.Direction); Add(value.Total.ToString(CultureInfo.InvariantCulture));
            foreach (var line in value.Lines ?? Array.Empty<TradeLineSnapshot>()) if (line != null) { Add(line.Name); Add(line.Disposition); Add(line.Quantity.ToString(CultureInfo.InvariantCulture)); Add(line.Amount.ToString(CultureInfo.InvariantCulture)); }
            return key.ToString();
        }
        bool CanAct() => inventory.State == ViewState.Ready || inventory.State == ViewState.Full;
        void Select(string id, bool fromSlot = false) { if (fromSlot) filter = ItemCategory.All; resetInspector = selected != id; selected = id; RenderInventory(); }
        void Row(Transform parent, string text, float size, Color color, float height) => U.Label(parent, font, text, size, color, height);
        void RequireReady() { if (!initialized) throw new InvalidOperationException("Call Initialize with a Cyrillic TMP font first."); }
        static string CategoryName(ItemCategory value) => new[] { "Все вещи", "Экипировка", "Оружие", "Припасы", "Материалы", "Прочее" }[(int)value];
        static string ActionName(ItemAction value) => new[] { "Взять в руки", "Убрать из рук", "Надеть / закрепить", "Снять", "Применить" }[(int)value];
        static string StateName(ViewState value) => new[] { "Актуальные сведения", "Загрузка…", "Ожидаем ответ…", "Не удалось выполнить действие", "Пока пусто", "Сведения устарели", "Вместимость исчерпана", "Доступ ограничен" }[(int)value];
    }
}
