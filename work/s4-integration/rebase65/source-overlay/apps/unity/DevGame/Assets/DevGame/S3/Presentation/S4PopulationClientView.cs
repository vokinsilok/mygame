using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.S3.Presentation
{
    // Nonmodal HUD на approved Canvas/TMP; никогда не захватывает cursor или клавиши меню.
    internal sealed class S4PopulationClientView : IDisposable
    {
        readonly RectTransform root, effectRoot, track, fill;
        readonly TextMeshProUGUI text, effect;
        internal S4PopulationClientView(RectTransform canvas, TMP_FontAsset font)
        {
            if (canvas == null || font == null) throw new ArgumentNullException();
            root = T.Rect("PopulationInteraction", canvas, new Vector2(.5f, 0), new Vector2(.5f, 0));
            root.pivot = new Vector2(.5f, 0); root.sizeDelta = new Vector2(640, 98); root.anchoredPosition = new Vector2(0, 234);
            Passive(root);
            text = T.Text(T.Rect("Text", root, Vector2.zero, Vector2.one, new Vector2(12, 24), new Vector2(12, 4)), font, "", 20);
            text.alignment = TextAlignmentOptions.Center; text.raycastTarget = false;
            track = T.Rect("Progress", root, Vector2.zero, new Vector2(1, 0), new Vector2(54, 6), new Vector2(54, -14));
            T.Panel(track, T.Surface);
            fill = T.Rect("Value", track, Vector2.zero, Vector2.one); T.Panel(fill, T.Amber);
            effectRoot = T.Rect("PopulationOwnerEffect", canvas, new Vector2(1, 1), Vector2.one);
            effectRoot.pivot = Vector2.one; effectRoot.sizeDelta = new Vector2(370, 50); effectRoot.anchoredPosition = new Vector2(-28, -100);
            Passive(effectRoot);
            effect = T.Text(effectRoot, font, "", 19); effect.alignment = TextAlignmentOptions.MidlineRight;
            effect.color = new Color(.88f, .78f, .57f, 1); effect.raycastTarget = false;
            Show("", 0, 0); Disorientation(0);
        }
        static void Passive(RectTransform root)
        { var group = root.gameObject.AddComponent<CanvasGroup>(); group.interactable = false; group.blocksRaycasts = false; }
        internal void Show(string message, float progress, float required)
        {
            text.text = message ?? ""; root.gameObject.SetActive(text.text.Length > 0);
            bool timed = required > 0; track.gameObject.SetActive(timed);
            fill.anchorMax = new Vector2(timed ? Mathf.Clamp01(progress / required) : 0, 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
        }
        internal void Disorientation(float intensity)
        {
            effectRoot.gameObject.SetActive(intensity > .001f);
            effect.text = intensity >= .5f ? "Сильная дезориентация · пси-воздействие" : "Дезориентация · пси-воздействие";
        }
        public void Dispose()
        { if (root != null) UnityEngine.Object.Destroy(root.gameObject); if (effectRoot != null) UnityEngine.Object.Destroy(effectRoot.gameObject); }
    }
}
