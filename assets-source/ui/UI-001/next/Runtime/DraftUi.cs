using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    // Временное место исходников следующих окон. Переносится в пакет одним checkpoint.
    internal static class DraftUi
    {
        internal sealed class Frame
        {
            internal RectTransform Root, Left, Center, Right;
            internal TextMeshProUGUI Footer;
        }
        internal static Frame Window(RectTransform parent, TMP_FontAsset font, string key, string title, Action close)
        {
            if (parent == null || parent.GetComponentInParent<Canvas>() == null) throw new ArgumentException("A gameplay canvas is required.", nameof(parent));
            if (font == null) throw new ArgumentNullException(nameof(font));
            var root = T.Rect(key, parent, new Vector2(.035f, .16f), new Vector2(.965f, .94f)); T.Panel(root, T.Back);
            var header = T.Rect("Header", root, new Vector2(0, .91f), Vector2.one, new Vector2(24, 8), new Vector2(200, 8));
            T.Text(header, font, title, 28);
            var exit = T.Rect("Close", root, new Vector2(.89f, .92f), new Vector2(.985f, .985f));
            T.Button(exit, font, "Закрыть", () => close());
            var frame = new Frame { Root = root };
            frame.Left = T.Column(root, "Navigation", new Vector2(0, .08f), new Vector2(.25f, .91f));
            frame.Center = T.Column(root, "Content", new Vector2(.25f, .08f), new Vector2(.65f, .91f));
            frame.Right = T.Column(root, "Actions", new Vector2(.65f, .08f), new Vector2(1, .91f));
            var footer = T.Rect("Status", root, Vector2.zero, new Vector2(1, .075f), new Vector2(24, 8), new Vector2(24, 0));
            frame.Footer = T.Text(footer, font, "", 20);
            root.gameObject.SetActive(false); return frame;
        }
        internal static RectTransform List(RectTransform panel)
        {
            for (int i = panel.childCount - 1; i >= 0; i--) { var child = panel.GetChild(i); child.gameObject.SetActive(false); UnityEngine.Object.Destroy(child.gameObject); }
            T.Scroll(panel, out var content); return content;
        }
        internal static TextMeshProUGUI Row(Transform parent, TMP_FontAsset font, string text, float height = 52, float size = 21, bool accent = false)
        {
            var label = T.Text(parent, font, text, size); label.color = accent ? T.Amber : T.Ink;
            T.Height(label, height); label.GetComponent<LayoutElement>().preferredHeight = -1; return label;
        }
        internal static Button Button(Transform parent, TMP_FontAsset font, string key, string text, Action action, bool allowed = true, float height = 50)
        {
            var button = T.Button(parent, font, text, () => action(), allowed); button.name = key; T.Height(button, height); return button;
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
            input.onValueChanged.AddListener(text => changed(text)); return input;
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
