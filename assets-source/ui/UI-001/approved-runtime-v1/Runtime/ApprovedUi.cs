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
        internal static readonly Color Selected = new Color32(25, 56, 39, 255);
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
            var image = T.Panel(r, color);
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
            T.Panel(Box(frame, "Accent", 0, 0, 1336, 3), Green).raycastTarget = false;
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
        internal static RectTransform ScrollPanel(RectTransform panel, TMP_FontAsset font, string title)
        {
            var header = T.Rect("Heading", panel, new Vector2(0, 1), Vector2.one, new Vector2(0, -60));
            var text = T.Text(Inset(header, "Caption", 20, 12, 20, 12), font, title, 20);
            text.alignment = TextAlignmentOptions.MidlineLeft; text.fontStyle = FontStyles.Bold;
            var area = Inset(panel, "Body", 0, 60, 0, 0); T.Scroll(area, out var content); return content;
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
            var r = T.Rect("Preview", parent, Vector2.zero, Vector2.one); T.Height(r, height); Surface(r, new Color32(7, 14, 9, 255)).raycastTarget = false;
            if (sprite == null) { var missing = T.Text(Inset(r, "Partial", 12, 8, 12, 8), font, "Превью пока недоступно", 15); missing.color = T.Muted; missing.alignment = TextAlignmentOptions.Center; return; }
            var image = Inset(r, "Image", 8, 8, 8, 8).gameObject.AddComponent<Image>(); image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
        }
        internal static Button Card(Transform parent, TMP_FontAsset font, string id, string name, string top, string bottom, Sprite icon, bool selected, Action action)
        {
            var button = T.Button(parent, font, "", () => action?.Invoke()); button.name = id;
            button.targetGraphic.color = selected ? Selected : (Color)new Color32(20, 33, 25, 255);
            var outline = button.gameObject.AddComponent<Outline>(); outline.effectColor = selected ? Green : Line; outline.effectDistance = new Vector2(1, -1); outline.useGraphicAlpha = false;
            var old = button.GetComponentInChildren<TextMeshProUGUI>(); old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject);
            var caption = T.Text(Box(button.transform, "Top", 13, 12, 235, 20), font, top, 12); caption.color = Green;
            var art = T.Rect("Art", button.transform, new Vector2(0, .43f), new Vector2(1, .82f), new Vector2(13, 0), new Vector2(13, 0));
            if (icon == null) { var label = T.Text(art, font, "Нет превью", 14); label.color = T.Muted; label.alignment = TextAlignmentOptions.Center; }
            else { var image = art.gameObject.AddComponent<Image>(); image.sprite = icon; image.preserveAspect = true; image.raycastTarget = false; }
            var title = T.Text(T.Rect("Name", button.transform, new Vector2(0, .20f), new Vector2(1, .41f), new Vector2(13, 0), new Vector2(13, 0)), font, name, 21); title.fontStyle = FontStyles.Bold;
            var detail = T.Text(T.Rect("Facts", button.transform, Vector2.zero, new Vector2(1, .20f), new Vector2(13, 8), new Vector2(13, 0)), font, bottom, 14); detail.color = T.Muted;
            return button;
        }
        internal static string Weight(long grams) => grams < 0 ? "Не указана" : (grams / 1000m).ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")) + " кг";
        internal static string Money(long amount) => amount.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽";
        internal static void Clear(Transform root)
        { for (int i = root.childCount - 1; i >= 0; i--) { var child = root.GetChild(i); child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); } }
    }

}
