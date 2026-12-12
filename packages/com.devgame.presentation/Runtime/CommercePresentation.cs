using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;
using U = DevGame.Presentation.ApprovedUi;

namespace DevGame.Presentation
{
    // Выбор до котировки; окончательная сделка остаётся в GameplayPresentation.ShowTrade.
    public sealed class CommercePresentation : MonoBehaviour
    {
        public event Action<QuoteIntent> QuoteRequested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => root != null && root.gameObject.activeSelf;
        TMP_FontAsset font;
        RectTransform root, tradersPanel, catalogPanel, detailPanel, catalogGrid;
        TextMeshProUGUI status, validation, catalogEmpty;
        Button quoteButton;
        TradeCatalogSnapshot model = new TradeCatalogSnapshot { State = ViewState.Loading };
        string traderId = "", entryId = "", quantity = "1", query = "";
        ItemCategory category;
        TradeDirection direction;
        bool pending, resetDetail;
        string catalogView = "";

        public void Initialize(RectTransform canvasRoot, TMP_FontAsset cyrillicFont)
        {
            if (root != null) throw new InvalidOperationException("Commerce already initialized.");
            if (canvasRoot == null || canvasRoot.GetComponentInParent<Canvas>() == null) throw new ArgumentException("Commerce needs the gameplay UI canvas.", nameof(canvasRoot));
            font = cyrillicFont != null ? cyrillicFont : throw new ArgumentNullException(nameof(cyrillicFont));
            root = U.Frame(canvasRoot, font, "ТОРГОВЕЦ", () => CloseRequested?.Invoke(), out var body, out status, "ЭКОНОМИКА");
            U.ThreeColumns(body, out tradersPanel, out catalogPanel, out detailPanel);
            root.gameObject.SetActive(false); Render();
        }
        public void ShowCatalog(TradeCatalogSnapshot snapshot)
        { ApplyCatalog(snapshot); root.gameObject.SetActive(true); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(root); }
        public void ApplyCatalog(TradeCatalogSnapshot snapshot)
        {
            RequireReady(); model = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            if (model.State == ViewState.Denied || model.State == ViewState.Loading) { traderId = ""; entryId = ""; }
            else if (SelectedTrader() == null)
            {
                traderId = ""; entryId = "";
                foreach (var trader in model.Traders ?? Array.Empty<TraderSnapshot>()) if (trader != null) { traderId = trader.Id; break; }
            }
            if (!HasSelection()) entryId = "";
            EnsureSelection();
            if (catalogView != PresentationViewSignature.Catalog(model)) Render(); // Revision/policy обновляются, одинаковое содержимое не пересобирается.
        }
        public void CompleteQuoteRequest() { pending = false; if (root != null) Render(); }
        public void Close() { RequireReady(); root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable() { if (root != null) { root.gameObject.SetActive(false); ModalChanged?.Invoke(false); } }
        void Render()
        {
            var saved = PresentationNavigation.Capture(root); catalogView = PresentationViewSignature.Catalog(model); EnsureSelection(); U.Clear(tradersPanel); U.Clear(catalogPanel); U.Clear(detailPanel);
            var traders = U.ScrollPanel(tradersPanel, font, "ТОРГОВЛЯ");
            bool readable = model.State != ViewState.Denied && model.State != ViewState.Loading;
            if (!readable)
            {
                Row(traders, Status(model.State), 21, T.Muted, 72); status.text = Status(model.State) + "   " + model.Message;
                catalogGrid = null; quoteButton = null; validation = null; PresentationNavigation.Restore(root, saved); return;
            }
            foreach (TradeDirection value in Enum.GetValues(typeof(TradeDirection)))
            {
                var captured = value; var button = T.Button(traders, font, value == TradeDirection.Buy ? "Покупка у торговца" : "Продажа своих вещей", () => SwitchDirection(captured), !pending);
                button.name = "direction:" + value; T.Height(button, 48); button.targetGraphic.color = direction == value ? U.Selected : T.Raised;
            }
            Row(traders, "ТОРГОВЦЫ", 13, T.Muted, 32);
            foreach (var trader in model.Traders ?? Array.Empty<TraderSnapshot>())
            {
                if (trader == null) continue; var capture = trader;
                var button = T.Button(traders, font, trader.Name + "\n" + (trader.Near ? "В зоне взаимодействия" : "Подойдите ближе"), () => { traderId = capture.Id; entryId = ""; quantity = "1"; Render(); }, !pending);
                button.name = "trader:" + trader.Id; button.targetGraphic.color = traderId == trader.Id ? U.Selected : T.Raised; T.Height(button, 74);
            }
            Row(traders, "Перед покупкой проверьте состав, количество и итоговую цену.", 16, T.Muted, 88);
            T.Height(T.Button(traders, font, "Обновить сведения", () => RefreshRequested?.Invoke(), !pending), 46);
            T.Text(U.Box(catalogPanel, "Heading", 20, 14, 800, 32), font, direction == TradeDirection.Buy ? "КАТАЛОГ ТОВАРОВ" : "ВАШИ ПРЕДМЕТЫ", 20);
            var searchRect = T.Rect("Search", catalogPanel, new Vector2(0, 1), Vector2.one, new Vector2(16, -112), new Vector2(16, 60));
            var search = CreateSearch(searchRect);
            var filters = T.Rect("Categories", catalogPanel, new Vector2(0, 1), Vector2.one, new Vector2(16, -172), new Vector2(16, 128));
            int index = 0;
            foreach (ItemCategory value in Enum.GetValues(typeof(ItemCategory)))
            {
                int i = index++; var capture = value;
                var rect = T.Rect("Filter", filters, new Vector2(i / 6f, 0), new Vector2((i + 1) / 6f, 1), new Vector2(2, 0), new Vector2(2, 0));
                var button = T.Button(rect, font, new[] { "Все", "Экипировка", "Оружие", "Припасы", "Материалы", "Прочее" }[i], () => { category = capture; Render(); }, !pending);
                button.name = "category:" + value; button.targetGraphic.color = category == value ? U.Selected : T.Raised; button.GetComponentInChildren<TextMeshProUGUI>().fontSize = 15;
            }
            var gridArea = U.Inset(catalogPanel, "Grid", 16, 188, 16, 16); catalogGrid = U.Grid(gridArea);
            catalogEmpty = T.Text(gridArea, font, "В этом разделе нет предметов.", 21); catalogEmpty.color = T.Muted; catalogEmpty.alignment = TextAlignmentOptions.Center;
            RenderEntries(); RenderSelection();
            status.text = Status(model.State) + "   " + model.Message + (pending ? "   Ожидаем ответ…" : "") + (model.HasMore ? "   Показана часть каталога." : "");
            PresentationNavigation.Restore(root, saved);
            if (resetDetail) PresentationNavigation.Top(detailPanel); resetDetail = false;
        }
        void RenderSelection()
        {
            U.Clear(detailPanel); SelectionInfo(out string name, out string description, out Sprite icon);
            var details = U.Inspector(detailPanel, font, "ОСМОТР / РАСЧЁТ", icon,
                string.IsNullOrEmpty(name) ? "ВЫБЕРИТЕ ПРЕДМЕТ" : name.ToUpperInvariant(), direction == TradeDirection.Buy ? "ПОКУПКА У ТОРГОВЦА" : "ПРОДАЖА СВОИХ ВЕЩЕЙ", "", "", 92);
            if (!string.IsNullOrEmpty(description)) Row(details, description, 18, T.Muted, 72);
            if (direction == TradeDirection.Buy) { Row(details, "Количество", 18, T.Muted, 30); T.Height(CreateQuantity(details), 48); }
            else Row(details, "Перед продажей проверьте принимаемые и возвращаемые части.", 18, T.Muted, 64);
            Row(details, "Цена / источник оплаты — после расчёта.", 18, T.Muted, 54);
            validation = T.Text(details, font, "", 17); validation.color = T.Muted; validation.overflowMode = TextOverflowModes.Overflow; T.Height(validation, 54); validation.GetComponent<LayoutElement>().preferredHeight = -1;
            var footer = T.Rect("QuoteAction", detailPanel, Vector2.zero, new Vector2(1, 0), new Vector2(20, 20), new Vector2(20, -72));
            quoteButton = T.Button(footer, font, pending ? "Ожидаем расчёт…" : "Запросить котировку", RequestQuote); quoteButton.name = "quote:request";
            quoteButton.targetGraphic.color = T.Amber; quoteButton.GetComponentInChildren<TextMeshProUGUI>().color = T.Back;
            UpdateValidation();
        }
        bool EnsureSelection()
        {
            string before = entryId, first = ""; bool found = false; var trader = SelectedTrader();
            if (trader != null && direction == TradeDirection.Buy)
                foreach (var row in trader.Catalog ?? Array.Empty<CatalogEntrySnapshot>())
                    if (row != null && Matches(row.Name, row.Category)) { if (string.IsNullOrEmpty(first)) first = row.Id; if (row.Id == entryId) found = true; }
            if (trader != null && direction == TradeDirection.Sell)
                foreach (var row in trader.SaleItems ?? Array.Empty<SaleItemSnapshot>())
                    if (row != null && Matches(row.Name, row.Category)) { if (string.IsNullOrEmpty(first)) first = row.ItemId; if (row.ItemId == entryId) found = true; }
            if (!found) entryId = first;
            if (before == entryId) return false;
            quantity = "1"; resetDetail = true; return true;
        }
        void SelectEntry(string id)
        {
            resetDetail = entryId != id; entryId = id; quantity = "1"; RenderEntries(); RenderSelection();
            if (resetDetail) PresentationNavigation.Top(detailPanel); resetDetail = false;
        }
        TMP_InputField CreateSearch(RectTransform rect)
        {
            var input = rect.gameObject.AddComponent<TMP_InputField>(); input.targetGraphic = U.Surface(rect, T.Back); input.targetGraphic.raycastTarget = true;
            var viewport = U.Inset(rect, "TextArea", 14, 8, 14, 8); viewport.gameObject.AddComponent<RectMask2D>();
            input.textComponent = T.Text(viewport, font, "", 20); input.textViewport = viewport; input.characterLimit = 80; input.lineType = TMP_InputField.LineType.SingleLine;
            var hint = T.Text(viewport, font, "Найти предмет…", 20); hint.color = T.Muted; input.placeholder = hint;
            input.SetTextWithoutNotify(query); input.interactable = !pending; input.onValueChanged.AddListener(text => { query = text; EnsureSelection(); RenderEntries(); RenderSelection(); if (resetDetail) PresentationNavigation.Top(detailPanel); resetDetail = false; });
            rect.gameObject.AddComponent<ApprovedFocusRing>(); return input;
        }
        void RenderEntries()
        {
            if (catalogGrid == null) return; U.Clear(catalogGrid); var trader = SelectedTrader(); int count = 0;
            if (trader != null && direction == TradeDirection.Buy)
                foreach (var entry in trader.Catalog ?? Array.Empty<CatalogEntrySnapshot>())
                {
                    if (entry == null || !Matches(entry.Name, entry.Category)) continue; string id = entry.Id; count++;
                    var button = U.Card(catalogGrid, font, "entry:" + id, entry.Name, entry.Stock + " В НАЛИЧИИ", "Масса  " + U.Weight(entry.WeightGrams) + "\nЦена  После расчёта", entry.Icon, entryId == id, () => SelectEntry(id)); button.interactable = !pending;
                }
            if (trader != null && direction == TradeDirection.Sell)
                foreach (var entry in trader.SaleItems ?? Array.Empty<SaleItemSnapshot>())
                {
                    if (entry == null || !Matches(entry.Name, entry.Category)) continue; string id = entry.ItemId; count++;
                    var button = U.Card(catalogGrid, font, "entry:" + id, entry.Name, "ЛИЧНЫЙ ПРЕДМЕТ", "Масса  " + U.Weight(entry.WeightGrams) + "\nОценка  После расчёта", entry.Icon, entryId == id, () => SelectEntry(id)); button.interactable = !pending;
                }
            if (catalogEmpty != null) catalogEmpty.gameObject.SetActive(count == 0);
        }
        bool Matches(string name, ItemCategory value) => (category == ItemCategory.All || category == value) && (string.IsNullOrEmpty(query) || (name ?? "").IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0);
        TMP_InputField CreateQuantity(Transform parent)
        {
            var rect = T.Rect("Quantity", parent, Vector2.zero, Vector2.one); var background = T.Panel(rect, T.Raised);
            var input = rect.gameObject.AddComponent<TMP_InputField>();
            input.targetGraphic = background; input.contentType = TMP_InputField.ContentType.IntegerNumber; input.characterLimit = 9;
            var viewport = T.Rect("TextArea", rect, Vector2.zero, Vector2.one, new Vector2(14, 5), new Vector2(14, 5));
            viewport.gameObject.AddComponent<RectMask2D>();
            var label = T.Text(viewport, font, "", 24); label.alignment = TextAlignmentOptions.MidlineLeft;
            input.textViewport = viewport; input.textComponent = label; input.SetTextWithoutNotify(quantity); input.interactable = !pending;
            input.onValueChanged.AddListener(value => { quantity = value; UpdateValidation(); });
            rect.gameObject.AddComponent<ApprovedFocusRing>();
            return input;
        }
        void RequestQuote()
        {
            if (!Eligible(out _)) return;
            int amount = direction == TradeDirection.Buy ? int.Parse(quantity, CultureInfo.InvariantCulture) : 1;
            var intent = new QuoteIntent(direction, traderId, direction == TradeDirection.Buy ? entryId : "", direction == TradeDirection.Sell ? entryId : "", amount, model.Revision);
            pending = true; Render(); QuoteRequested?.Invoke(intent);
        }
        void UpdateValidation()
        {
            bool allowed = Eligible(out string reason);
            if (validation != null)
            {
                validation.text = reason;
                validation.color = model.State == ViewState.Error || model.State == ViewState.Denied ? T.Danger : model.State == ViewState.Stale || pending ? T.Amber : T.Muted;
            }
            if (quoteButton != null)
            {
                quoteButton.interactable = allowed;
                quoteButton.targetGraphic.color = allowed ? T.Amber : T.Raised;
                quoteButton.GetComponentInChildren<TextMeshProUGUI>().color = allowed ? T.Back : T.Muted;
            }
        }
        bool Eligible(out string reason)
        {
            if (pending || model.State == ViewState.Pending) { reason = "Дождитесь ответа на предыдущий запрос."; return false; }
            if (model.State != ViewState.Ready && model.State != ViewState.Full && model.State != ViewState.Empty)
            { reason = string.IsNullOrEmpty(model.Message) ? Status(model.State) : model.Message; return false; }
            var trader = SelectedTrader();
            if (trader == null) { reason = "Выберите торговца."; return false; }
            if (!trader.Near) { reason = string.IsNullOrEmpty(trader.AccessReason) ? "Подойдите к выбранному торговцу." : trader.AccessReason; return false; }
            if (direction == TradeDirection.Buy)
            {
                foreach (var entry in trader.Catalog ?? Array.Empty<CatalogEntrySnapshot>())
                    if (entry != null && entry.Id == entryId)
                    {
                        if (!entry.CanQuote) { reason = string.IsNullOrEmpty(entry.DeniedReason) ? "Товар недоступен для покупки." : entry.DeniedReason; return false; }
                        if (!int.TryParse(quantity, NumberStyles.None, CultureInfo.InvariantCulture, out int amount) || amount < 1)
                        { reason = "Укажите целое количество от 1."; return false; }
                        if (amount > entry.Stock) { reason = "Недостаточно товара у торговца. Уменьшите количество или обновите сведения."; return false; }
                        reason = "Просмотрите итоговые цену и условия перед покупкой."; return true;
                    }
            }
            else foreach (var entry in trader.SaleItems ?? Array.Empty<SaleItemSnapshot>())
                if (entry != null && entry.ItemId == entryId)
                {
                    if (!entry.CanQuote) { reason = string.IsNullOrEmpty(entry.DeniedReason) ? "Для этого предмета продажа недоступна." : entry.DeniedReason; return false; }
                    reason = "Сначала просмотрите состав и условия продажи."; return true;
                }
            reason = "Выберите предмет для расчёта."; return false;
        }
        bool HasSelection()
        {
            var trader = SelectedTrader(); if (trader == null) return false;
            if (direction == TradeDirection.Buy) { foreach (var row in trader.Catalog ?? Array.Empty<CatalogEntrySnapshot>()) if (row != null && row.Id == entryId) return true; }
            else foreach (var row in trader.SaleItems ?? Array.Empty<SaleItemSnapshot>()) if (row != null && row.ItemId == entryId) return true;
            return false;
        }
        void SelectionInfo(out string name, out string description, out Sprite icon)
        {
            name = ""; description = ""; icon = null; var trader = SelectedTrader(); if (trader == null) return;
            if (direction == TradeDirection.Buy) { foreach (var row in trader.Catalog ?? Array.Empty<CatalogEntrySnapshot>()) if (row != null && row.Id == entryId) { name = row.Name; description = row.Description; icon = row.Icon; return; } }
            else foreach (var row in trader.SaleItems ?? Array.Empty<SaleItemSnapshot>()) if (row != null && row.ItemId == entryId) { name = row.Name; description = row.Description; icon = row.Icon; return; }
        }
        TraderSnapshot SelectedTrader()
        { foreach (var trader in model.Traders ?? Array.Empty<TraderSnapshot>()) if (trader != null && trader.Id == traderId) return trader; return null; }
        void SwitchDirection(TradeDirection value) { direction = value; entryId = ""; quantity = "1"; Render(); }
        void Row(Transform parent, string text, float size, Color color, float height)
        { var label = T.Text(parent, font, text, size); label.color = color; label.overflowMode = TextOverflowModes.Overflow; T.Height(label, height); label.GetComponent<LayoutElement>().preferredHeight = -1; }
        static void Clear(Transform panel)
        { for (int i = panel.childCount - 1; i >= 0; i--) { var child = panel.GetChild(i); child.gameObject.SetActive(false); Destroy(child.gameObject); } }
        void RequireReady() { if (root == null) throw new InvalidOperationException("Call CommercePresentation.Initialize first."); }
        static string Status(ViewState state) => new[] { "Актуальные сведения", "Загрузка…", "Ожидаем ответ…", "Не удалось получить сведения", "Пока пусто", "Сведения устарели", "Вместимость исчерпана", "Доступ ограничен" }[(int)state];
    }
}
