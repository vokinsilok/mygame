using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using A = DevGame.Presentation.ApprovedUi;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    // Временное место исходников следующих окон. Переносится в пакет одним checkpoint.
    internal static class DraftUi
    {
        internal sealed class Frame
        {
            internal RectTransform Root, Left, Center, Right;
            internal TextMeshProUGUI Footer, Title;
        }
        internal static Frame Window(RectTransform parent, TMP_FontAsset font, string key, string title, Action close)
        {
            if (parent == null || parent.GetComponentInParent<Canvas>() == null) throw new ArgumentException("A gameplay canvas is required.", nameof(parent));
            if (font == null) throw new ArgumentNullException(nameof(font));
            var root = A.Frame(parent, font, title, close, out var body, out var footer, "ЖИЗНЬ МИРА"); root.name = key;
            A.ThreeColumns(body, out var left, out var center, out var right);
            var frame = new Frame { Root = root, Left = left, Center = center, Right = right, Footer = footer,
                Title = root.Find("Header/Title/Text").GetComponent<TextMeshProUGUI>() };
            root.gameObject.SetActive(false); return frame;
        }
        internal static RectTransform List(RectTransform panel, TMP_FontAsset font = null, string title = "")
        {
            for (int i = panel.childCount - 1; i >= 0; i--) { var child = panel.GetChild(i); child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
            if (font != null && !string.IsNullOrEmpty(title)) return A.ScrollPanel(panel, font, title);
            T.Scroll(panel, out var content); return content;
        }
        internal static TextMeshProUGUI Row(Transform parent, TMP_FontAsset font, string text, float height = 52, float size = 18, bool accent = false)
        {
            var label = T.Text(parent, font, text, size); label.color = accent ? A.Green : T.Ink; label.overflowMode = TextOverflowModes.Overflow; if (accent) label.fontStyle = FontStyles.Bold;
            T.Height(label, height); label.GetComponent<LayoutElement>().preferredHeight = -1; return label;
        }
        internal static Button Button(Transform parent, TMP_FontAsset font, string key, string text, Action action, bool allowed = true, float height = 50)
        {
            text = text ?? ""; bool selected = text.StartsWith("• ", StringComparison.Ordinal);
            var button = T.Button(parent, font, selected ? text.Substring(2) : text, () => action(), allowed); button.name = key; T.Height(button, height);
            button.GetComponentInChildren<TextMeshProUGUI>().fontSize = 18;
            if (selected) { button.targetGraphic.color = A.Selected; var line = button.gameObject.AddComponent<Outline>(); line.effectColor = A.Green; line.effectDistance = new Vector2(1, -1); }
            if (key == "claim" || key == "accept" || key.EndsWith("-review", StringComparison.Ordinal) || key == "first-deposit")
            { button.targetGraphic.color = A.Green; button.GetComponentInChildren<TextMeshProUGUI>().color = T.Back; }
            if (key == "confirm" || key == "confirm-proposal" || key == "transfer-confirm" || key == "submit-confirm")
            { button.targetGraphic.color = T.Amber; button.GetComponentInChildren<TextMeshProUGUI>().color = T.Back; }
            return button;
        }
        internal static TMP_InputField Input(Transform parent, TMP_FontAsset font, string key, string value, Action<string> changed, bool integer = true, bool allowed = true, int maximumLength = 10)
        {
            var rect = T.Rect(key, parent, Vector2.zero, Vector2.one); var background = T.Panel(rect, T.Raised);
            var input = rect.gameObject.AddComponent<TMP_InputField>(); T.Height(input, 48);
            input.targetGraphic = background; input.characterLimit = maximumLength;
            input.contentType = integer ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.Standard;
            var viewport = T.Rect("TextArea", rect, Vector2.zero, Vector2.one, new Vector2(14, 5), new Vector2(14, 5));
            viewport.gameObject.AddComponent<RectMask2D>();
            var label = T.Text(viewport, font, "", 23); label.alignment = TextAlignmentOptions.MidlineLeft;
            input.textViewport = viewport; input.textComponent = label; input.SetTextWithoutNotify(value); input.interactable = allowed;
            input.onValueChanged.AddListener(text => changed(text)); rect.gameObject.AddComponent<ApprovedFocusRing>(); return input;
        }
        internal static Button DataRow(Transform parent, TMP_FontAsset font, string key, string[] cells, float[] widths, Action selected, bool active = false, bool allowed = true, float height = 66)
        {
            var button = Button(parent, font, key, "", selected, allowed, height);
            button.targetGraphic.color = active ? A.Selected : T.Surface;
            var old = button.GetComponentInChildren<TextMeshProUGUI>(); old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject);
            float x = 0;
            for (int i = 0; i < cells.Length; i++)
            {
                float w = widths[i]; var r = T.Rect("Cell" + i, button.transform, new Vector2(x, 0), new Vector2(x + w, 1), new Vector2(12, 8), new Vector2(8, 8));
                var label = T.Text(r, font, cells[i], i == 0 ? 20 : 17); label.alignment = TextAlignmentOptions.MidlineLeft; label.color = i == 0 ? T.Ink : T.Muted;
                x += w;
            }
            return button;
        }
        internal static Button Tile(Transform parent, TMP_FontAsset font, string key, string name, string subtitle, Action selected, bool active = false, bool allowed = true)
        {
            var button = Button(parent, font, key, "", selected, allowed, 142); button.targetGraphic.color = active ? A.Selected : T.Surface;
            var outline = button.gameObject.AddComponent<Outline>(); outline.effectColor = active ? A.Green : A.Line; outline.effectDistance = new Vector2(1, -1);
            var old = button.GetComponentInChildren<TextMeshProUGUI>(); old.gameObject.SetActive(false); UnityEngine.Object.Destroy(old.gameObject);
            T.Text(A.Inset(button.transform, "Name", 16, 16, 16, 44), font, name, 23).fontStyle = FontStyles.Bold;
            var caption = T.Text(T.Rect("Count", button.transform, Vector2.zero, new Vector2(1, 0), new Vector2(16, 12), new Vector2(16, -38)), font, subtitle, 17); caption.color = A.Green;
            return button;
        }
        internal static RectTransform Grid(Transform parent, float height, float cellHeight = 232)
        {
            var viewport = T.Rect("ItemGrid", parent, Vector2.zero, Vector2.one); T.Height(viewport, height); viewport.gameObject.AddComponent<RectMask2D>();
            T.Panel(viewport, new Color(0, 0, 0, .01f));
            var content = T.Rect("GridContent", viewport, new Vector2(0, 1), Vector2.one); content.pivot = new Vector2(.5f, 1);
            var layout = content.gameObject.AddComponent<GridLayoutGroup>(); layout.spacing = new Vector2(16, 16); layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount; layout.constraintCount = 2;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>(); scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 35;
            content.gameObject.AddComponent<S3ItemGrid>().Configure(cellHeight); return content;
        }
        internal static bool Positive(string value, out int count) => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0;
        internal static bool Writable(ViewState state) => state == ViewState.Ready || state == ViewState.Full;
        internal static string Money(long value) => value.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽";
        internal static string Weight(long value) => (value / 1000m).ToString("0.##", CultureInfo.GetCultureInfo("ru-RU")) + " кг";
        internal static string Status(ViewState state) => new[] { "Актуальные сведения", "Загрузка…", "Ожидаем ответ…", "Не удалось выполнить действие", "Пока пусто", "Сведения устарели", "Вместимость исчерпана", "Доступ ограничен" }[(int)state];
    }
    [Serializable] public sealed class UiPermissionSnapshot
    {
        // Не задано явно — запрещено. Права и условия формирует игровой адаптер.
        public bool Allowed;
        public string Reason = "";
    }
}
