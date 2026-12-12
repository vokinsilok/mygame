using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    // Общие детали утверждённых экранов. Никакого домена, Input или транспорта.
    internal static class ApprovedUi
    {
        internal static readonly Color Line = new Color32(42, 58, 49, 255);
        internal static readonly Color Green = new Color32(37, 184, 121, 255);
        internal static readonly Color Selected = new Color32(23, 48, 32, 255);
        internal static readonly Color HudInk = new Color32(227, 233, 223, 255);

        internal static RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            var r = T.Rect(name, parent, new Vector2(0, 1), new Vector2(0, 1));
            r.pivot = new Vector2(0, 1); r.anchoredPosition = new Vector2(x, -y); r.sizeDelta = new Vector2(width, height); return r;
        }
        internal static RectTransform Inset(Transform parent, string name, float left, float top, float right, float bottom)
            => T.Rect(name, parent, Vector2.zero, Vector2.one, new Vector2(left, bottom), new Vector2(right, top));
        internal static Image Surface(RectTransform r, Color color)
        {
            var image = T.Panel(r, color); image.raycastTarget = false;
            var line = r.gameObject.AddComponent<Outline>(); line.effectColor = Line; line.effectDistance = new Vector2(1, -1); line.useGraphicAlpha = false;
            return image;
        }
        internal static TextMeshProUGUI Label(Transform parent, TMP_FontAsset font, string value, float size, Color color, float height)
        {
            var text = T.Text(parent, font, value, size); text.color = color; text.overflowMode = TextOverflowModes.Overflow; T.Height(text, height); text.GetComponent<LayoutElement>().preferredHeight = -1; return text;
        }
        internal static RectTransform Frame(Transform parent, TMP_FontAsset font, string title, Action close, out RectTransform body, out TextMeshProUGUI status, string section = "ЛИЧНОЕ ИМУЩЕСТВО")
        {
            var frame = Inset(parent, title, 32, 32, 32, 32); Surface(frame, T.Back);
            T.Panel(T.Rect("Accent", frame, new Vector2(0, 1), new Vector2(.72f, 1), new Vector2(0, -3)), Green).raycastTarget = false;
            T.Panel(T.Rect("AccentAmber", frame, new Vector2(.72f, 1), Vector2.one, new Vector2(0, -3)), T.Amber).raycastTarget = false;
            var header = T.Rect("Header", frame, new Vector2(0, 1), Vector2.one, new Vector2(20, -102), new Vector2(20, 20));
            Surface(header, new Color32(16, 26, 19, 255));
            var eyebrow = T.Text(Box(header, "Eyebrow", 24, 12, 800, 18), font, "DEVGAME / " + section, 12); eyebrow.color = Green;
            T.Text(Box(header, "Title", 24, 32, 1150, 38), font, title, 30).fontStyle = FontStyles.Bold;
            var closeRect = T.Rect("Close", header, new Vector2(1, 0), Vector2.one, new Vector2(-142, 16), new Vector2(16, 16));
            T.Button(closeRect, font, "Закрыть", () => close?.Invoke());
            body = Inset(frame, "Body", 20, 120, 20, 64);
            var statusRect = T.Rect("Status", frame, Vector2.zero, new Vector2(1, 0), new Vector2(24, 14), new Vector2(24, -50));
            status = T.Text(statusRect, font, "", 16); status.color = T.Muted; return frame;
        }
        internal static void ThreeColumns(RectTransform body, out RectTransform left, out RectTransform center, out RectTransform right)
        {
            left = T.Rect("Navigation", body, Vector2.zero, new Vector2(0, 1), default, new Vector2(-276, 0));
            right = T.Rect("Details", body, new Vector2(1, 0), Vector2.one, new Vector2(-490, 0));
            center = Inset(body, "Content", 292, 0, 506, 0);
            Surface(left, T.Surface); Surface(center, T.Surface); Surface(right, T.Surface);
        }
        internal static void Heading(RectTransform panel, TMP_FontAsset font, string title)
        {
            var header = T.Rect("Heading", panel, new Vector2(0, 1), Vector2.one, new Vector2(0, -60));
            var text = T.Text(Inset(header, "Caption", 20, 12, 20, 12), font, title, 20);
            text.alignment = TextAlignmentOptions.MidlineLeft; text.fontStyle = FontStyles.Bold;
        }
        internal static RectTransform ScrollPanel(RectTransform panel, TMP_FontAsset font, string title)
        { Heading(panel, font, title); var area = Inset(panel, "Body", 0, 60, 0, 0); T.Scroll(area, out var content); return content; }
        internal static RectTransform Inspector(RectTransform panel, TMP_FontAsset font, string heading, Sprite icon, string name, string context, string condition, string facts, float footer = 0)
        {
            Heading(panel, font, heading);
            float artHeight = icon != null ? 180 : 76;
            PreviewInto(Inset(panel, "FixedPreview", 20, 80, 20, 0), font, icon, artHeight);
            float contextY = 80 + artHeight + 14;
            var category = T.Text(Box(panel, "Context", 20, contextY, 450, 22), font, context, 13); category.color = T.Muted;
            var titleRect = Box(panel, "SelectedName", 20, contextY + 30, 450, 68);
            var title = T.Text(titleRect, font, name, 29); title.fontStyle = FontStyles.Bold;
            float titleHeight = Mathf.Clamp(title.preferredHeight + 6, 46, 80); titleRect.sizeDelta = new Vector2(450, titleHeight);
            float y = contextY + 30 + titleHeight + 12;
            if (!string.IsNullOrEmpty(condition)) { var label = T.Text(Box(panel, "Condition", 20, y, 450, 30), font, "Состояние  " + condition, 18); label.color = T.Muted; y += 38; }
            if (!string.IsNullOrEmpty(facts)) { var label = T.Text(Box(panel, "Facts", 20, y, 450, 38), font, facts, 18); label.color = T.Ink; y += 46; }
            var area = Inset(panel, "DetailsBody", 4, y, 4, footer); T.Scroll(area, out var content); return content;
        }
        internal static void PreviewInto(RectTransform r, TMP_FontAsset font, Sprite sprite, float height)
        {
            r.anchorMin = new Vector2(0, 1); r.anchorMax = Vector2.one; r.offsetMin = new Vector2(20, -(80 + height)); r.offsetMax = new Vector2(-20, -80);
            FillPreview(r, font, sprite);
        }
        internal static Button EquipmentRow(Transform parent, TMP_FontAsset font, EquipmentSnapshot slot, Action selected)
        {
            var button = T.Button(parent, font, "", () => selected?.Invoke(), !string.IsNullOrEmpty(slot.ItemId)); button.name = "slot:" + slot.Slot; T.Height(button, 70);
            var old = button.GetComponentInChildren<TextMeshProUGUI>(); old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject);
            var name = T.Text(Inset(button.transform, "Item", 14, 10, 12, 30), font, slot.ItemName, 19); name.fontStyle = FontStyles.Bold; if (string.IsNullOrEmpty(slot.ItemId)) name.color = T.Muted;
            var label = T.Text(T.Rect("Slot", button.transform, Vector2.zero, new Vector2(1, 0), new Vector2(14, 8), new Vector2(12, -30)), font, slot.Slot, 14); label.color = T.Muted; return button;
        }
        internal static RectTransform Grid(Transform parent)
        {
            var viewport = T.Rect("GridViewport", parent, Vector2.zero, Vector2.one); viewport.gameObject.AddComponent<RectMask2D>();
            T.Panel(viewport, new Color(0, 0, 0, .01f));
            var content = T.Rect("GridContent", viewport, new Vector2(0, 1), Vector2.one); content.pivot = new Vector2(.5f, 1);
            var layout = content.gameObject.AddComponent<GridLayoutGroup>(); layout.spacing = new Vector2(16, 16);
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount; layout.constraintCount = 3;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 35;
            content.gameObject.AddComponent<ApprovedItemGrid>(); return content;
        }
        internal static void Preview(Transform parent, TMP_FontAsset font, Sprite sprite, float height)
        {
            var r = T.Rect("Preview", parent, Vector2.zero, Vector2.one); T.Height(r, height); FillPreview(r, font, sprite);
        }
        static void FillPreview(RectTransform r, TMP_FontAsset font, Sprite sprite)
        {
            Surface(r, new Color32(7, 14, 9, 255));
            if (sprite == null) { var missing = T.Text(Inset(r, "Partial", 12, 8, 12, 8), font, "Превью пока недоступно", 14); missing.color = T.Muted; missing.alignment = TextAlignmentOptions.Center; return; }
            var image = Inset(r, "Image", 8, 8, 8, 8).gameObject.AddComponent<Image>(); image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
        }
        internal static Button Card(Transform parent, TMP_FontAsset font, string id, string name, string top, string bottom, Sprite icon, bool selected, Action action)
        {
            var button = T.Button(parent, font, "", () => action?.Invoke()); button.name = id;
            button.targetGraphic.color = selected ? Selected : (icon == null ? T.Surface : (Color)new Color32(20, 33, 25, 255));
            var outline = button.gameObject.AddComponent<Outline>(); outline.effectColor = selected ? Green : Line; outline.effectDistance = selected ? new Vector2(2, -2) : new Vector2(1, -1); outline.useGraphicAlpha = false;
            var old = button.GetComponentInChildren<TextMeshProUGUI>(); old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject);
            var caption = T.Text(T.Rect("Top", button.transform, new Vector2(0, 1), Vector2.one, new Vector2(13, -32), new Vector2(13, 12)), font, top, 12); caption.color = T.Muted;
            if (icon != null)
            {
                var art = T.Rect("Art", button.transform, new Vector2(0, .46f), new Vector2(1, .82f), new Vector2(13, 0), new Vector2(13, 0));
                T.Panel(art, new Color32(9, 14, 11, 255)).raycastTarget = false;
                var image = Inset(art, "Image", 0, 0, 0, 0).gameObject.AddComponent<Image>(); image.sprite = icon; image.preserveAspect = true; image.raycastTarget = false;
            }
            else
            {
                var missing = T.Text(T.Rect("Partial", button.transform, new Vector2(0, .34f), new Vector2(1, .46f), new Vector2(13, 0), new Vector2(13, 0)), font, "Изображение пока недоступно", 13); missing.color = T.Muted;
            }
            var nameMin = icon != null ? .22f : .49f; var nameMax = icon != null ? .45f : .78f;
            var title = T.Text(T.Rect("Name", button.transform, new Vector2(0, nameMin), new Vector2(1, nameMax), new Vector2(13, 0), new Vector2(13, 0)), font, name, 21); title.fontStyle = FontStyles.Bold;
            var detail = T.Text(T.Rect("Facts", button.transform, Vector2.zero, new Vector2(1, .21f), new Vector2(13, 8), new Vector2(13, 0)), font, bottom, 14); detail.color = T.Muted;
            return button;
        }
        internal static void QuoteHeading(Transform parent, TMP_FontAsset font)
            => QuoteCells(parent, font, "ПОЗИЦИЯ / РЕШЕНИЕ", "КОЛИЧЕСТВО", "СУММА", true);
        internal static void QuoteLine(Transform parent, TMP_FontAsset font, TradeLineSnapshot line)
            => QuoteCells(parent, font, line.Name + (string.IsNullOrEmpty(line.Disposition) ? "" : "\n" + line.Disposition), line.Quantity.ToString(CultureInfo.InvariantCulture), Money(line.Amount), false);
        static void QuoteCells(Transform parent, TMP_FontAsset font, string name, string quantity, string amount, bool heading)
        {
            var r = T.Rect(heading ? "QuoteColumns" : "QuoteLine", parent, Vector2.zero, Vector2.one);
            T.Height(r, heading ? 32 : 76); r.GetComponent<LayoutElement>().preferredHeight = -1;
            var layout = r.gameObject.AddComponent<HorizontalLayoutGroup>(); layout.spacing = 12; layout.padding = new RectOffset(12, 12, 10, 10);
            layout.childControlWidth = layout.childControlHeight = true; layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
            if (!heading) Surface(r, T.Raised);
            string[] values = { name, quantity, amount }; float[] widths = { .6f, .16f, .24f };
            for (int i = 0; i < values.Length; i++)
            {
                var label = T.Text(r, font, values[i], heading ? 12 : 20); label.color = heading ? T.Muted : T.Ink;
                label.overflowMode = TextOverflowModes.Overflow; label.alignment = i == 0 ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.TopRight;
                var cell = label.gameObject.AddComponent<LayoutElement>(); cell.minWidth = cell.preferredWidth = 0; cell.flexibleWidth = widths[i];
            }
        }
        internal static string Weight(long grams) => grams < 0 ? "Не указана" : (grams / 1000m).ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")) + " кг";
        internal static string Money(long amount) => amount.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽";
        internal static void Clear(Transform root)
        { for (int i = root.childCount - 1; i >= 0; i--) { var child = root.GetChild(i); child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); } }
    }

}
