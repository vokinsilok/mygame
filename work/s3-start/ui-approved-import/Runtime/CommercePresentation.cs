using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    // Только выбор до котировки. Подтверждение detail.trade — GameplayPresentation.ShowTrade.
    public sealed class CommercePresentation : MonoBehaviour
    {
        public event Action<QuoteIntent> QuoteRequested;
        public event Action CloseRequested, RefreshRequested;
        public event Action<bool> ModalChanged;
        public bool IsOpen => root != null && root.gameObject.activeSelf;
        TMP_FontAsset font;
        RectTransform root, tradersPanel, catalogPanel, detailPanel;
        TextMeshProUGUI status, validation;
        Button quoteButton;
        TradeCatalogSnapshot model = new TradeCatalogSnapshot { State = ViewState.Loading };
        string traderId = "", entryId = "", quantity = "1";
        TradeDirection direction;
        bool pending;

        public void Initialize(RectTransform canvasRoot, TMP_FontAsset cyrillicFont)
        {
            if (root != null) throw new InvalidOperationException("Commerce already initialized.");
            if (canvasRoot == null || canvasRoot.GetComponentInParent<Canvas>() == null)
                throw new ArgumentException("Commerce needs the gameplay UI canvas.", nameof(canvasRoot));
            font = cyrillicFont != null ? cyrillicFont : throw new ArgumentNullException(nameof(cyrillicFont));
            root = T.Rect("Commerce", canvasRoot, new Vector2(.035f, .16f), new Vector2(.965f, .94f)); T.Panel(root, T.Back);
            var heading = T.Rect("Header", root, new Vector2(0, .91f), Vector2.one, new Vector2(24, 8), new Vector2(200, 8));
            T.Text(heading, font, "ТОРГОВЛЯ  /  СНАБЖЕНИЕ", 28);
            var close = T.Rect("Close", root, new Vector2(.89f, .92f), new Vector2(.985f, .985f));
            T.Button(close, font, "Закрыть", () => CloseRequested?.Invoke());
            tradersPanel = T.Column(root, "Traders", new Vector2(0, .08f), new Vector2(.24f, .91f));
            catalogPanel = T.Column(root, "Catalog", new Vector2(.24f, .08f), new Vector2(.68f, .91f));
            detailPanel = T.Column(root, "Selection", new Vector2(.68f, .08f), new Vector2(1, .91f));
            var footer = T.Rect("Status", root, Vector2.zero, new Vector2(1, .075f), new Vector2(24, 8), new Vector2(24, 0));
            status = T.Text(footer, font, "", 20);
            root.gameObject.SetActive(false); Render();
        }
        public void ShowCatalog(TradeCatalogSnapshot snapshot)
        {
            ApplyCatalog(snapshot); root.gameObject.SetActive(true); ModalChanged?.Invoke(true);
            PresentationNavigation.SelectFirst(root);
        }
        public void ApplyCatalog(TradeCatalogSnapshot snapshot)
        {
            RequireReady(); model = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            // Замена списка целиком отзывает чужие/потерянные данные. Pending не снимается чтением.
            if (SelectedTrader() == null)
            {
                traderId = ""; entryId = "";
                foreach (var trader in model.Traders ?? Array.Empty<TraderSnapshot>())
                    if (trader != null) { traderId = trader.Id; break; }
            }
            if (!HasSelection()) entryId = "";
            Render();
        }
        public void CompleteQuoteRequest() { pending = false; if (root != null) Render(); }
        public void Close()
        { RequireReady(); root.gameObject.SetActive(false); ModalChanged?.Invoke(false); }
        void OnDisable()
        { if (root != null) { root.gameObject.SetActive(false); ModalChanged?.Invoke(false); } }
        void Render()
        {
            var saved = PresentationNavigation.Capture(root);
            Clear(tradersPanel); Clear(catalogPanel); Clear(detailPanel);
            T.Scroll(tradersPanel, out var traders);
            Row(traders, "ПОСТАВЩИКИ", 25, T.Amber, 44);
            foreach (var trader in model.Traders ?? Array.Empty<TraderSnapshot>())
            {
                if (trader == null) continue;
                var captured = trader;
                var button = T.Button(traders, font, (traderId == trader.Id ? "• " : "") + trader.Name + "\n" + (trader.Near ? "В зоне взаимодействия" : "Подойдите ближе"), () =>
                { traderId = captured.Id; entryId = ""; quantity = "1"; Render(); }, !pending);
                button.gameObject.name = "trader:" + trader.Id; T.Height(button, 82);
            }
            if ((model.Traders?.Length ?? 0) == 0)
                Row(traders, model.State == ViewState.Loading ? "Ищем доступных торговцев…" : "Доступных торговцев пока нет.", 21, T.Muted, 110);
            T.Scroll(catalogPanel, out var catalog);
            var tabs = T.Rect("Direction", catalog, Vector2.zero, Vector2.one); T.Height(tabs, 48);
            var buy = T.Rect("Buy", tabs, Vector2.zero, new Vector2(.5f, 1), default, new Vector2(4, 0));
            var sell = T.Rect("Sell", tabs, new Vector2(.5f, 0), Vector2.one, new Vector2(4, 0));
            T.Button(buy, font, (direction == TradeDirection.Buy ? "• " : "") + "Купить", () => SwitchDirection(TradeDirection.Buy), !pending);
            T.Button(sell, font, (direction == TradeDirection.Sell ? "• " : "") + "Продать", () => SwitchDirection(TradeDirection.Sell), !pending);
            var current = SelectedTrader();
            Row(catalog, direction == TradeDirection.Buy ? "КАТАЛОГ ТОРГОВЦА" : "ВАШИ ПРЕДМЕТЫ", 25, T.Amber, 48);
            if (current != null)
            {
                if (direction == TradeDirection.Buy)
                    foreach (var entry in current.Catalog ?? Array.Empty<CatalogEntrySnapshot>())
                    {
                        if (entry == null) continue;
                        Entry(catalog, entry.Id, entry.Name, "В наличии: " + entry.Stock, entry.Icon);
                    }
                else
                    foreach (var entry in current.SaleItems ?? Array.Empty<SaleItemSnapshot>())
                    {
                        if (entry == null) continue;
                        Entry(catalog, entry.ItemId, entry.Name, "Состав и оценка после расчёта", entry.Icon);
                    }
                if ((direction == TradeDirection.Buy ? current.Catalog?.Length ?? 0 : current.SaleItems?.Length ?? 0) == 0)
                    Row(catalog, "В этом разделе нет предметов.", 22, T.Muted, 88);
            }
            if (model.HasMore) Row(catalog, "Показана часть списка. Обновите сведения для доступной выборки.", 20, T.Amber, 82);
            T.Scroll(detailPanel, out var details);
            Row(details, "РАСЧЁТ СДЕЛКИ", 25, T.Amber, 48);
            SelectionInfo(out string name, out string description, out Sprite icon);
            if (icon != null)
            {
                var rect = T.Rect("ItemImage", details, Vector2.zero, Vector2.one);
                var art = rect.gameObject.AddComponent<Image>(); art.sprite = icon; art.preserveAspect = true; art.raycastTarget = false; T.Height(art, 140);
            }
            Row(details, string.IsNullOrEmpty(name) ? "Выберите предмет" : name, 28, T.Ink, 90);
            Row(details, description, 21, T.Muted, 108);
            if (direction == TradeDirection.Buy)
            {
                Row(details, "Количество", 20, T.Muted, 32);
                var input = CreateQuantity(details); T.Height(input, 48);
            }
            else Row(details, "Сервер оценит весь выбранный экземпляр и покажет продаваемые / возвращаемые части.", 21, T.Muted, 108);
            Row(details, "Итоговая цена и источник оплаты будут показаны после расчёта. Запрос не совершает сделку.", 20, T.Muted, 106);
            validation = T.Text(details, font, "", 20); T.Height(validation, 86);
            quoteButton = T.Button(details, font, pending ? "Ожидаем расчёт…" : "Запросить расчёт", RequestQuote); T.Height(quoteButton, 54);
            var refresh = T.Button(details, font, "Обновить сведения", () => RefreshRequested?.Invoke(), !pending); T.Height(refresh, 46);
            status.text = Status(model.State) + "   " + model.Message + (pending ? "   Ожидаем ответ мира…" : "");
            UpdateValidation(); PresentationNavigation.Restore(root, saved);
        }
        void Entry(Transform parent, string id, string name, string subtitle, Sprite icon)
        {
            var button = T.Button(parent, font, (entryId == id ? "• " : "") + name + "\n" + subtitle, () => { entryId = id; quantity = "1"; Render(); }, !pending);
            button.gameObject.name = "entry:" + id; T.Height(button, 88);
            if (icon == null) return;
            var rect = T.Rect("Icon", button.transform, Vector2.zero, new Vector2(0, 1), new Vector2(8, 12), new Vector2(-62, 12));
            var image = rect.gameObject.AddComponent<Image>(); image.sprite = icon; image.preserveAspect = true; image.raycastTarget = false;
            button.GetComponentInChildren<TextMeshProUGUI>().margin = new Vector4(78, 5, 10, 5);
        }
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
        { bool allowed = Eligible(out string reason); if (validation != null) validation.text = reason; if (quoteButton != null) quoteButton.interactable = allowed; }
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
                        reason = "Расчёт проверит текущие цену, вес и доступность."; return true;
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
        { var label = T.Text(parent, font, text, size); label.color = color; T.Height(label, height); label.GetComponent<LayoutElement>().preferredHeight = -1; }
        static void Clear(Transform panel)
        { for (int i = panel.childCount - 1; i >= 0; i--) { var child = panel.GetChild(i); child.gameObject.SetActive(false); Destroy(child.gameObject); } }
        void RequireReady() { if (root == null) throw new InvalidOperationException("Call CommercePresentation.Initialize first."); }
        static string Status(ViewState state) => new[] { "Актуальные сведения", "Загрузка…", "Ожидаем ответ…", "Не удалось получить сведения", "Пока пусто", "Сведения устарели", "Вместимость исчерпана", "Доступ ограничен" }[(int)state];
    }
}
