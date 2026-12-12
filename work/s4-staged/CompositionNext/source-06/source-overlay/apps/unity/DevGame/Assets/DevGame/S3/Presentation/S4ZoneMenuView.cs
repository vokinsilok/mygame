using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.S3.Presentation
{
    internal sealed class S4ZoneMenuView : IDisposable
    {
        internal sealed class Row
        {
            internal string Caption;
            internal Action Click;
            internal bool Allowed;
            internal static Row Info(string caption) => new Row { Caption = caption };
            internal static Row Button(string caption, Action click, bool allowed) => new Row { Caption = caption, Click = click, Allowed = allowed };
        }
        readonly RectTransform root, body, detail, hudRoot;
        readonly TextMeshProUGUI status, hazard;
        readonly TMP_FontAsset font;
        string signature = "";
        internal bool IsOpen => root.gameObject.activeSelf;
        internal S4ZoneMenuView(RectTransform canvas, TMP_FontAsset cyrillic, Action close, Action<string> page)
        {
            font = cyrillic ?? throw new ArgumentNullException(nameof(cyrillic));
            root = T.Rect("ZoneEquipment", canvas, Vector2.zero, Vector2.one, new Vector2(32, 32), new Vector2(32, 32));
            T.Panel(root, T.Back);
            var header = T.Rect("Header", root, new Vector2(0, 1), Vector2.one, new Vector2(20, -102), new Vector2(20, 20));
            T.Panel(header, T.Surface);
            T.Text(T.Rect("Title", header, Vector2.zero, Vector2.one, new Vector2(24, 16), new Vector2(190, 16)), font, "ЗОНА / ПОИСК И ЗАЩИТА", 30);
            T.Button(T.Rect("Close", header, new Vector2(1, 0), Vector2.one, new Vector2(-154, 14), new Vector2(14, 14)), font, "Закрыть", () => close());
            var area = T.Rect("Content", root, Vector2.zero, Vector2.one, new Vector2(20, 72), new Vector2(20, 120));
            var nav = T.Rect("Navigation", area, Vector2.zero, new Vector2(0, 1), default, new Vector2(-276, 0));
            T.Panel(nav, T.Surface); T.Scroll(nav, out var buttons);
            foreach (var pair in new[] { new[] { "search", "Поиск артефактов" }, new[] { "artifacts", "Артефакты и пояс" }, new[] { "protection", "Защита и питание" } })
            { string key = pair[0]; var button = T.Button(buttons, font, pair[1], () => page(key)); T.Height(button, 64); }
            var center = T.Rect("Center", area, Vector2.zero, Vector2.one, new Vector2(292, 0), new Vector2(506, 0));
            T.Panel(center, T.Surface); T.Scroll(center, out body);
            var right = T.Rect("Detail", area, new Vector2(1, 0), Vector2.one, new Vector2(-490, 0));
            T.Panel(right, T.Surface); T.Scroll(right, out detail);
            status = T.Text(T.Rect("Status", root, Vector2.zero, new Vector2(1, 0), new Vector2(24, 16), new Vector2(24, -58)), font, "", 18); status.color = T.Muted;
            hudRoot = T.Rect("ZoneHazard", canvas, new Vector2(0, 0), new Vector2(0, 0));
            hudRoot.pivot = Vector2.zero; hudRoot.anchoredPosition = new Vector2(28, 150); hudRoot.sizeDelta = new Vector2(520, 130);
            hazard = T.Text(hudRoot, font, "", 18); hazard.color = T.Amber;
            root.gameObject.SetActive(false); hudRoot.gameObject.SetActive(false);
        }
        internal void Show() { signature = ""; root.gameObject.SetActive(true); }
        internal void Close() { root.gameObject.SetActive(false); }
        internal void Hud(string text) { hazard.text = text; hudRoot.gameObject.SetActive(!string.IsNullOrEmpty(text) && !IsOpen); }
        internal void Render(string page, string message, List<Row> rows, List<Row> details)
        {
            status.text = message ?? "";
            string next = page;
            foreach (var row in rows) next += "|" + row.Caption + "|" + row.Allowed;
            foreach (var row in details) next += "|" + row.Caption + "|" + row.Allowed;
            if (signature == next) return;
            signature = next;
            var focused = EventSystem.current?.currentSelectedGameObject;
            string saved = focused != null && focused.transform.IsChildOf(root) ? focused.name : null;
            Clear(body); Clear(detail); Populate(body, rows); Populate(detail, details);
            if (saved != null && EventSystem.current != null)
            {
                var options = root.GetComponentsInChildren<Button>().Where(b => b.interactable && b.isActiveAndEnabled).ToArray();
                var selected = options.FirstOrDefault(b => b.name == saved) ?? options.FirstOrDefault();
                EventSystem.current.SetSelectedGameObject(selected?.gameObject);
            }
        }
        void Populate(RectTransform parent, List<Row> rows)
        {
            foreach (var row in rows)
            {
                if (row.Click != null)
                { var button = T.Button(parent, font, row.Caption, () => row.Click(), row.Allowed); button.name = parent.name + ":" + row.Caption; T.Height(button, 64); }
                else
                {
                    var label = T.Text(parent, font, row.Caption, 19); label.color = T.Muted;
                    label.overflowMode = TextOverflowModes.Overflow;
                    T.Height(label, Mathf.Max(64, label.GetPreferredValues(row.Caption, 420, 1000).y + 20));
                }
            }
        }
        static void Clear(Transform parent)
        { for (int i = parent.childCount - 1; i >= 0; i--) { var child = parent.GetChild(i).gameObject; child.SetActive(false); UnityEngine.Object.Destroy(child); } }
        public void Dispose() { if (root != null) UnityEngine.Object.Destroy(root.gameObject); if (hudRoot != null) UnityEngine.Object.Destroy(hudRoot.gameObject); }
    }
}
