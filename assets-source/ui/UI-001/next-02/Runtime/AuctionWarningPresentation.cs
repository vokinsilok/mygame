using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.Presentation
{
    public sealed class AuctionWarningPresentation : MonoBehaviour
    {
        public event Action<WarningPaintedIntent> Painted;
        public event Action<bool> BlockingChanged;
        public bool BlocksControl { get; private set; }
        public bool IsVisible => panel != null && panel.gameObject.activeInHierarchy;
        RectTransform panel;
        TextMeshProUGUI title, message, status;
        AuctionWarningSnapshot[] warnings = Array.Empty<AuctionWarningSnapshot>();
        readonly HashSet<string> notified = new HashSet<string>(StringComparer.Ordinal);
        AuctionWarningSnapshot current;
        Coroutine observer;
        bool displayEligible; // Только когда адаптер подтверждает верхний, не перекрытый UI слой.
        string visibleKey = "", paintedMessage = "";
        float stableSince = -1;
        public void Initialize(RectTransform canvas, TMP_FontAsset cyrillicFont)
        {
            if (panel != null) throw new InvalidOperationException("Warning view already initialized.");
            if (canvas == null || canvas.GetComponentInParent<Canvas>() == null || cyrillicFont == null) throw new ArgumentException("Warning requires gameplay canvas and font.");
            panel = T.Rect("AuctionWarning", canvas, new Vector2(.12f, .15f), new Vector2(.88f, .9f));
            var background = T.Panel(panel, T.Back); background.raycastTarget = false;
            title = T.Text(T.Rect("Title", panel, new Vector2(0, .82f), Vector2.one, new Vector2(36, 0), new Vector2(36, 20)), cyrillicFont, "", 28);
            message = T.Text(T.Rect("Message", panel, new Vector2(0, .20f), new Vector2(1, .81f), new Vector2(36, 10), new Vector2(36, 0)), cyrillicFont, "", 26);
            message.enableAutoSizing = true; message.fontSizeMin = 18; message.fontSizeMax = 26; message.overflowMode = TextOverflowModes.Overflow;
            status = T.Text(T.Rect("Status", panel, Vector2.zero, new Vector2(1, .18f), new Vector2(36, 16), new Vector2(36, 0)), cyrillicFont, "", 20);
            panel.gameObject.SetActive(false); StartObserver();
        }
        public void Apply(AuctionWarningSnapshot[] snapshot)
        {
            if (panel == null) throw new InvalidOperationException("Initialize warning view first.");
            warnings = snapshot ?? throw new ArgumentNullException(nameof(snapshot));
            var keys = new HashSet<string>(StringComparer.Ordinal); bool blocks = false;
            foreach (var warning in warnings) if (warning != null) { keys.Add(Key(warning)); blocks |= warning.Blocks; }
            notified.RemoveWhere(key => !keys.Contains(key));
            BlocksControl = blocks; BlockingChanged?.Invoke(blocks); Render(); StartObserver();
        }
        public void SetDisplayEligibility(bool eligible)
        { if (displayEligible == eligible) return; displayEligible = eligible; stableSince = -1; }
        void Render()
        {
            current = null;
            foreach (bool blocking in new[] { true, false })
            {
                foreach (var warning in warnings)
                    if (warning != null && warning.Blocks == blocking && !notified.Contains(Key(warning))) { current = warning; break; }
                if (current != null) break;
            }
            // После показа ждём серверный receipt; локальная отрисовка сама не снимает блок.
            if (current == null && BlocksControl) foreach (var warning in warnings) if (warning?.Blocks == true) { current = warning; break; }
            panel.gameObject.SetActive(current != null);
            if (current == null) { visibleKey = paintedMessage = ""; stableSince = -1; return; }
            bool modal = BlocksControl;
            panel.anchorMin = modal ? new Vector2(.12f, .15f) : new Vector2(.66f, .02f);
            panel.anchorMax = modal ? new Vector2(.88f, .9f) : new Vector2(.985f, .38f);
            panel.offsetMin = panel.offsetMax = Vector2.zero; panel.SetAsLastSibling();
            title.text = modal ? "АУКЦИОН  /  ПРЕДУПРЕЖДЕНИЕ О ХРАНЕНИИ" : "АУКЦИОН  /  ХРАНЕНИЕ";
            message.text = current.Message;
            status.text = notified.Contains(Key(current)) ? "Ожидаем сохранение доставки миром…" : modal ? "Доставка будет сохранена автоматически после показа. Управление вернётся после ответа мира." : "Условия и сроки определяются игровым миром.";
            string key = Key(current);
            if (key != visibleKey || paintedMessage != current.Message) { stableSince = -1; visibleKey = key; paintedMessage = current.Message; }
        }
        IEnumerator Observe()
        {
            while (true)
            {
                if (!Eligible()) { stableSince = -1; yield return null; continue; }
                // Обновляем геометрию ДО рендера, затем проверяем то же сообщение ПОСЛЕ кадра.
                Canvas.ForceUpdateCanvases(); message.ForceMeshUpdate();
                string key = visibleKey, text = paintedMessage;
                bool completeText = !message.isTextOverflowing;
                yield return new WaitForEndOfFrame();
                if (!completeText || !Eligible() || key != visibleKey || text != paintedMessage || message.isTextOverflowing)
                { stableSince = -1; continue; }
                if (stableSince < 0) { stableSince = Time.unscaledTime; continue; }
                if (Time.unscaledTime - stableSince < 2 || notified.Contains(key)) continue;
                var shown = current;
                notified.Add(key); stableSince = -1;
                Painted?.Invoke(new WarningPaintedIntent(shown.LotId, shown.Kind, shown.Token));
                Render();
            }
        }
        bool Eligible()
        {
            if (!displayEligible || !Application.isFocused || panel == null || !panel.gameObject.activeInHierarchy || current == null || string.IsNullOrEmpty(current.Token) || string.IsNullOrWhiteSpace(current.Message) || message.text != current.Message) return false;
            var canvas = panel.GetComponentInParent<Canvas>();
            if (message.fontSharedMaterial == null || message.fontSharedMaterial.shader == null || !message.fontSharedMaterial.shader.isSupported || !message.font.HasCharacters(current.Message, out uint[] missing, true)) return false;
            if (canvas == null || !canvas.isActiveAndEnabled || message.canvasRenderer.cull || message.canvasRenderer.GetInheritedAlpha() < .99f) return false;
            if (panel.GetSiblingIndex() != panel.parent.childCount - 1) return false;
            var corners = new Vector3[4]; message.rectTransform.GetWorldCorners(corners);
            Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            foreach (var corner in corners) if (!canvas.rootCanvas.pixelRect.Contains(RectTransformUtility.WorldToScreenPoint(camera, corner))) return false;
            return true;
        }
        void StartObserver() { if (observer == null && isActiveAndEnabled) observer = StartCoroutine(Observe()); }
        void OnEnable() { if (panel != null) { Render(); StartObserver(); } }
        void OnDisable() { if (observer != null) StopCoroutine(observer); observer = null; stableSince = -1; if (panel != null) panel.gameObject.SetActive(false); }
        static string Key(AuctionWarningSnapshot value) => value.LotId + ":" + value.Kind + ":" + value.Token;
    }
}
