using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    // Не читает Input, не владеет курсором/транспортом и не вычисляет игровые результаты.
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
        bool initialized, tradeSent, itemSent, quoteFresh;
        public bool IsOpen => shell != null && shell.gameObject.activeSelf;
        public bool HasModal => IsOpen || (trade != null && trade.gameObject.activeSelf);

        public void Initialize(TMP_FontAsset cyrillicFont)
        {
            if (initialized) throw new InvalidOperationException("Presentation already initialized.");
            if (cyrillicFont == null) throw new ArgumentNullException(nameof(cyrillicFont));
            if (!cyrillicFont.HasCharacters("АБВГДЕЁЖЗИЙКЛМНОПРСТУФХЦЧШЩЪЫЬЭЮЯабвгдеёжзийклмнопрстуфхцчшщъыьэюя", out uint[] missing, true, true))
                throw new ArgumentException("Presentation requires full Cyrillic coverage.", nameof(cyrillicFont));
            font = cyrillicFont;
            var canvas = gameObject.AddComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 80;
            var scaler = gameObject.AddComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            gameObject.AddComponent<GraphicRaycaster>();
            hud = T.Rect("HUD", transform, new Vector2(.025f, .025f), new Vector2(.975f, .14f));
            vitalHud = new VitalHud(hud, font);
            shell = T.Rect("Inventory", transform, new Vector2(.035f, .16f), new Vector2(.965f, .94f)); T.Panel(shell, T.Back);
            var title = T.Rect("Header", shell, new Vector2(0, .91f), Vector2.one, new Vector2(24, 0), new Vector2(180, 8));
            T.Text(title, font, "СНАРЯЖЕНИЕ  /  ЛИЧНОЕ ИМУЩЕСТВО", 28);
            var close = T.Rect("Close", shell, new Vector2(.89f, .92f), new Vector2(.985f, .985f));
            T.Button(close, font, "Закрыть", () => CloseRequested?.Invoke());
            equipment = T.Column(shell, "Equipment", new Vector2(0, .08f), new Vector2(.26f, .91f));
            items = T.Column(shell, "InventoryList", new Vector2(.26f, .08f), new Vector2(.69f, .91f));
            details = T.Column(shell, "ItemDetails", new Vector2(.69f, .08f), new Vector2(1, .91f));
            var footer = T.Rect("Status", shell, Vector2.zero, new Vector2(1, .075f), new Vector2(24, 8), new Vector2(24, 0));
            status = T.Text(footer, font, "", 20);
            trade = T.Rect("Trade", transform, new Vector2(.23f, .16f), new Vector2(.77f, .92f)); T.Panel(trade, T.Back);
            initialized = true; shell.gameObject.SetActive(false); trade.gameObject.SetActive(false); RenderInventory();
        }
        public void SetUiScale(float scale)
        {
            RequireReady(); GetComponent<CanvasScaler>().referenceResolution = new Vector2(1920, 1080) / Mathf.Clamp(scale, .85f, 1.35f);
        }
        public void ShowInventory(bool open)
        {
            RequireReady(); shell.gameObject.SetActive(open);
            if (open) { trade.gameObject.SetActive(false); PresentationNavigation.SelectFirst(shell); }
            ModalChanged?.Invoke(HasModal);
        }
        public void CloseAll()
        {
            RequireReady(); shell.gameObject.SetActive(false); trade.gameObject.SetActive(false); ModalChanged?.Invoke(false);
        }
        public void ApplyHud(HudSnapshot value)
        {
            RequireReady(); if (value == null) throw new ArgumentNullException(nameof(value));
            vitalHud.Apply(value);
        }
        public void ApplyInventory(InventorySnapshot value)
        {
            RequireReady(); inventory = value ?? throw new ArgumentNullException(nameof(value));
            // Снятие локальной блокировки только через явный ответ адаптера, не через обновление view.
            RenderInventory();
        }
        public void CompleteItemRequest() { itemSent = false; if (initialized) RenderInventory(); }
        public void CompleteTradeRequest() { tradeSent = false; quoteFresh = false; approvedFingerprint = ""; if (quote != null) RenderTrade(); }
        public void ShowTrade(TradeSnapshot value)
        {
            RequireReady(); quote = value ?? throw new ArgumentNullException(nameof(value));
            approvedFingerprint = ""; quoteFresh = true; shell.gameObject.SetActive(false); trade.gameObject.SetActive(true);
            RenderTrade(); ModalChanged?.Invoke(true); PresentationNavigation.SelectFirst(trade);
        }
        void OnDisable()
        {
            if (!initialized) return;
            shell.gameObject.SetActive(false); trade.gameObject.SetActive(false); ModalChanged?.Invoke(false);
        }
        void RenderInventory()
        {
            var saved = PresentationNavigation.Capture(shell);
            Clear(equipment); Clear(items); Clear(details);
            T.Scroll(equipment, out var slots);
            Row(slots, "ЭКИПИРОВКА", 26, T.Amber, 44);
            Row(slots, "На теле · в руках · крепления", 18, T.Muted, 36);
            var diagramRect = T.Rect("EquipmentDiagram", slots, Vector2.zero, Vector2.one);
            var diagram = diagramRect.gameObject.AddComponent<EquipmentDiagram>(); diagram.raycastTarget = false; T.Height(diagram, 180);
            Row(slots, "Схема экипировки", 17, T.Muted, 28);
            foreach (var slot in inventory.Equipment ?? Array.Empty<EquipmentSnapshot>())
            {
                if (slot == null) continue;
                string id = slot.ItemId;
                var button = T.Button(slots, font, slot.Slot + "\n" + slot.ItemName, () => Select(id), !string.IsNullOrEmpty(id));
                button.name = "slot:" + slot.Slot; T.Height(button, 62);
            }
            T.Scroll(items, out var list);
            Row(list, "ОБЩИЙ ИНВЕНТАРЬ", 26, T.Amber, 44);
            Row(list, Weight(inventory.WeightGrams) + " / " + Weight(inventory.CapacityGrams), 22,
                inventory.WeightGrams > inventory.CapacityGrams ? T.Danger : T.Ink, 36);
            if (inventory.WeightGrams > inventory.CapacityGrams)
                Row(list, "Перевес. Вещи сохранены; новые поступления ограничены сервером.", 19, T.Danger, 68);
            var filters = T.Rect("Filters", list, Vector2.zero, Vector2.one); T.Height(filters, 86);
            int filterIndex = 0;
            foreach (ItemCategory category in Enum.GetValues(typeof(ItemCategory)))
            {
                var captured = category; int column = filterIndex % 3; int row = filterIndex / 3;
                var cell = T.Rect("Filter", filters, new Vector2(column / 3f, .5f - row * .5f), new Vector2((column + 1) / 3f, 1 - row * .5f), new Vector2(2, 2), new Vector2(2, 2));
                var button = T.Button(cell, font, (filter == category ? "• " : "") + CategoryName(category), () => { filter = captured; RenderInventory(); });
                button.name = "filter:" + category; filterIndex++;
            }
            int count = 0;
            foreach (var item in inventory.Items ?? Array.Empty<ItemSnapshot>())
            {
                if (item == null || (filter != ItemCategory.All && item.Category != filter)) continue;
                count++; var captured = item;
                var button = T.Button(list, font, (selected == item.Id ? "• " : "") + item.Name + "  ×" + item.Quantity + "\n" + Weight(item.WeightGrams) + "   " + item.Location, () => Select(captured.Id));
                button.name = "item:" + item.Id; T.Height(button, 78);
                if (item.Icon != null)
                {
                    var iconRect = T.Rect("Icon", button.transform, new Vector2(0, 0), new Vector2(0, 1), new Vector2(8, 12), new Vector2(-58, 12));
                    var icon = iconRect.gameObject.AddComponent<Image>(); icon.sprite = item.Icon; icon.preserveAspect = true; icon.raycastTarget = false;
                    button.GetComponentInChildren<TextMeshProUGUI>().margin = new Vector4(76, 5, 10, 5);
                }
            }
            if (count == 0) Row(list, inventory.State == ViewState.Loading ? "Получаем список вещей…" : "В этом разделе нет предметов.", 22, T.Muted, 78);
            T.Scroll(details, out var card);
            ItemSnapshot current = null;
            foreach (var item in inventory.Items ?? Array.Empty<ItemSnapshot>()) if (item != null && item.Id == selected) { current = item; break; }
            Row(card, "ПРЕДМЕТ", 26, T.Amber, 44);
            if (current == null) Row(card, "Выберите вещь в списке или экипировке.", 22, T.Muted, 90);
            else
            {
                if (current.Icon != null)
                {
                    var art = T.Rect("ItemImage", card, Vector2.zero, Vector2.one); var image = art.gameObject.AddComponent<Image>();
                    image.sprite = current.Icon; image.preserveAspect = true; image.raycastTarget = false; T.Height(image, 150);
                }
                Row(card, current.Name, 30, T.Ink, 86);
                Row(card, current.Condition + "\n" + Weight(current.WeightGrams) + "   ×" + current.Quantity + "\n" + current.Location, 22, T.Muted, 100);
                Row(card, current.Description, 21, T.Ink, 140);
                foreach (var permission in current.Actions ?? Array.Empty<ActionSnapshot>())
                {
                    if (permission == null) continue;
                    var action = permission.Action; var id = current.Id;
                    var button = T.Button(card, font, ActionName(action), () => RequestItem(id, action), permission.Allowed && CanAct() && !itemSent);
                    button.name = "action:" + action; T.Height(button, 46);
                    if (!permission.Allowed) Row(card, string.IsNullOrEmpty(permission.Reason) ? "Действие недоступно в текущем состоянии." : permission.Reason, 18, T.Muted, 64);
                }
            }
            status.text = StateName(inventory.State) + "   " + inventory.Message + (itemSent ? "   Ожидаем ответ мира…" : "");
            if (inventory.State == ViewState.Error || inventory.State == ViewState.Stale)
            {
                var refresh = T.Button(card, font, "Обновить сведения", () => RefreshRequested?.Invoke()); T.Height(refresh, 46);
            }
            PresentationNavigation.Restore(shell, saved);
        }
        void RequestItem(string id, ItemAction action)
        {
            if (!CanAct() || itemSent) return;
            foreach (var item in inventory.Items ?? Array.Empty<ItemSnapshot>())
                if (item != null && item.Id == id)
                    foreach (var permission in item.Actions ?? Array.Empty<ActionSnapshot>())
                        if (permission != null && permission.Action == action && permission.Allowed)
                        {
                            itemSent = true; RenderInventory(); ItemRequested?.Invoke(new ItemIntent(id, action, inventory.Revision)); return;
                        }
        }
        void RenderTrade()
        {
            var saved = PresentationNavigation.Capture(trade);
            Clear(trade); T.Scroll(trade, out var body);
            Row(body, "ТОРГОВЛЯ  /  " + quote.TraderName, 30, T.Amber, 70);
            Row(body, quote.Direction + "\nИсточник оплаты: " + quote.PaymentSource, 22, T.Ink, 80);
            foreach (var line in quote.Lines ?? Array.Empty<TradeLineSnapshot>())
                if (line != null) Row(body, line.Name + " ×" + line.Quantity + "   " + Money(line.Amount) + "\n" + line.Disposition, 22, T.Ink, 76);
            Row(body, "ИТОГО   " + Money(quote.Total), 30, T.Amber, 60);
            Row(body, (quoteFresh ? StateName(quote.State) + "   " + quote.Message : "Расчёт завершён. Для следующей сделки запросите новую котировку."), 21, T.Muted, 96);
            bool ready = quoteFresh && quote.State == ViewState.Ready && quote.CanConfirm && !tradeSent && !string.IsNullOrEmpty(quote.Token) && !string.IsNullOrEmpty(quote.TraderId);
            var approve = T.Button(body, font, approvedFingerprint == Fingerprint(quote) ? "Состав и сумма подтверждены" : "Подтверждаю показанные состав и сумму", () => { approvedFingerprint = Fingerprint(quote); RenderTrade(); }, ready);
            T.Height(approve, 58);
            var commit = T.Button(body, font, tradeSent ? "Ожидаем ответ мира…" : "Отправить сделку", () =>
            {
                if (!quoteFresh || tradeSent || quote.State != ViewState.Ready || !quote.CanConfirm || approvedFingerprint != Fingerprint(quote)) return;
                tradeSent = true; RenderTrade(); TradeConfirmed?.Invoke(new TradeIntent(quote.TraderId, quote.Token, quote.Revision));
            }, ready && approvedFingerprint == Fingerprint(quote)); T.Height(commit, 58);
            var close = T.Button(body, font, "Вернуться в мир", () => CloseRequested?.Invoke()); T.Height(close, 48);
            if (!quoteFresh || quote.State == ViewState.Stale || quote.State == ViewState.Error)
            { var refresh = T.Button(body, font, "Запросить новую котировку", () => RefreshRequested?.Invoke()); T.Height(refresh, 48); }
            PresentationNavigation.Restore(trade, saved);
        }
        static string Fingerprint(TradeSnapshot value)
        {
            // Включаем видимые поля: даже ошибочно повторённый token не переносит согласие.
            var parts = new List<string> { value.TraderId, value.TraderName, value.Token, value.Revision, value.PaymentSource, value.Direction, value.Total.ToString(CultureInfo.InvariantCulture) };
            foreach (var line in value.Lines ?? Array.Empty<TradeLineSnapshot>()) if (line != null) { parts.Add(line.Name); parts.Add(line.Disposition); parts.Add(line.Quantity.ToString(CultureInfo.InvariantCulture)); parts.Add(line.Amount.ToString(CultureInfo.InvariantCulture)); }
            return string.Join("\u001f", parts);
        }
        bool CanAct() => inventory.State == ViewState.Ready || inventory.State == ViewState.Full;
        void Select(string id) { selected = id; RenderInventory(); }
        void Row(Transform parent, string text, float size, Color color, float height)
        { var label = T.Text(parent, font, text, size); label.color = color; T.Height(label, height); label.GetComponent<LayoutElement>().preferredHeight = -1; }
        static void Clear(Transform root)
        {
            for (int i = root.childCount - 1; i >= 0; i--) { var child = root.GetChild(i); child.gameObject.SetActive(false); Destroy(child.gameObject); }
        }
        void RequireReady() { if (!initialized) throw new InvalidOperationException("Call Initialize with a Cyrillic TMP font first."); }
        static string Weight(long grams) => (grams / 1000m).ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")) + " кг";
        static string Money(long amount) => amount.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽";
        static string CategoryName(ItemCategory value) => new[] { "Все вещи", "Экипировка", "Оружие", "Припасы", "Материалы", "Прочее" }[(int)value];
        static string ActionName(ItemAction value) => new[] { "Взять в руки", "Убрать из рук", "Надеть / закрепить", "Снять", "Применить" }[(int)value];
        static string StateName(ViewState value) => new[] { "Актуальные сведения", "Загрузка…", "Ожидаем ответ…", "Не удалось выполнить действие", "Пока пусто", "Сведения устарели", "Вместимость исчерпана", "Доступ ограничен" }[(int)value];
    }
}
