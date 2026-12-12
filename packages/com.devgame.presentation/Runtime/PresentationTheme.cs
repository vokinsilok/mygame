using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DevGame.Presentation
{
    // Шрифт предоставляет адаптер: пакет не подменяет кириллицу системным fallback.
    public static class PresentationTheme
    {
        public static readonly Color Back = new Color32(8, 13, 10, 255);
        public static readonly Color Surface = new Color32(15, 21, 18, 255);
        public static readonly Color Raised = new Color32(21, 33, 26, 255);
        public static readonly Color Ink = new Color32(218, 229, 221, 255);
        public static readonly Color Muted = new Color32(151, 168, 156, 255);
        public static readonly Color Amber = new Color32(217, 158, 69, 255);
        public static readonly Color Danger = new Color32(217, 102, 91, 255);

        public static RectTransform Rect(string name, Transform parent, Vector2 min, Vector2 max,
            Vector2 insetMin = default, Vector2 insetMax = default)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = min; rect.anchorMax = max;
            rect.offsetMin = insetMin; rect.offsetMax = -insetMax;
            return rect;
        }
        public static Image Panel(RectTransform rect, Color color)
        { var image = rect.gameObject.AddComponent<Image>(); image.color = color; return image; }
        public static TextMeshProUGUI Text(Transform parent, TMP_FontAsset font, string text, float size = 22)
        {
            var rect = Rect("Text", parent, Vector2.zero, Vector2.one);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font; label.text = text; label.fontSize = size; label.color = Ink;
            label.richText = false; label.textWrappingMode = TextWrappingModes.Normal;
            label.raycastTarget = false; label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }
        public static Button Button(Transform parent, TMP_FontAsset font, string caption, UnityEngine.Events.UnityAction action, bool allowed = true)
        {
            var rect = Rect("Button", parent, Vector2.zero, Vector2.one);
            rect.name = caption;
            var image = Panel(rect, Raised);
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            var colors = button.colors; colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.22f, 1.19f, 1.10f);
            colors.selectedColor = Color.white; colors.pressedColor = new Color(.75f, .72f, .65f);
            colors.disabledColor = new Color(.48f, .48f, .48f); button.colors = colors;
            button.interactable = allowed;
            var label = Text(rect, font, caption, 20); label.alignment = TextAlignmentOptions.MidlineLeft;
            label.margin = new Vector4(14, 5, 14, 5);
            button.onClick.AddListener(action);
            rect.gameObject.AddComponent<ApprovedFocusRing>();
            return button;
        }
        public static RectTransform Column(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var panel = Rect(name, parent, min, max, new Vector2(8, 8), new Vector2(8, 8));
            Panel(panel, Surface); return panel;
        }
        public static RectTransform Scroll(Transform parent, out RectTransform content)
        {
            var root = Rect("Scroll", parent, Vector2.zero, Vector2.one, new Vector2(16, 16), new Vector2(16, 16));
            var viewport = Rect("Viewport", root, Vector2.zero, Vector2.one);
            viewport.gameObject.AddComponent<RectMask2D>();
            Panel(viewport, new Color(0, 0, 0, .01f));
            content = Rect("Content", viewport, new Vector2(0, 1), Vector2.one);
            content.pivot = new Vector2(.5f, 1);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 8; layout.childControlHeight = true; layout.childControlWidth = true;
            layout.childForceExpandHeight = false; layout.childForceExpandWidth = true;
            var fit = content.gameObject.AddComponent<ContentSizeFitter>(); fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.content = content; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 30; scroll.verticalNormalizedPosition = 1;
            return root;
        }
        public static void Height(Component component, float value)
        { var layout = component.gameObject.AddComponent<LayoutElement>(); layout.minHeight = value; layout.preferredHeight = value; }
    }
}
