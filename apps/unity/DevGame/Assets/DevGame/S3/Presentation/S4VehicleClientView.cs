using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using T = DevGame.Presentation.PresentationTheme;

namespace DevGame.S3.Presentation
{
    // Canvas/TMP получает человеческий текст и callbacks; вводом, правами, transport и ledger не владеет.
    internal sealed class S4VehicleClientView : IDisposable
    {
        internal sealed class Row
        {
            internal string Caption, Description;
            internal bool Allowed;
            internal System.Action Click;
            internal static Row Info(string text) => new Row { Caption = text };
            internal static Row Action(string caption, System.Action click, bool allowed, string description)
                => new Row { Caption = caption, Click = click, Allowed = allowed, Description = description };
        }
        readonly RectTransform shell, body, detail, hintRoot;
        readonly TextMeshProUGUI title, status, hint;
        readonly TMP_FontAsset font;
        readonly System.Action confirm, cancel;
        readonly List<GameObject> rowObjects = new List<GameObject>();
        readonly List<GameObject> detailObjects = new List<GameObject>();
        string signature = "";
        public bool IsOpen => shell.gameObject.activeSelf;

        internal S4VehicleClientView(RectTransform canvas, TMP_FontAsset approvedFont, System.Action close,
            System.Action<string> page, System.Action refresh, System.Action confirmAction, System.Action cancelAction)
        {
            font = approvedFont != null ? approvedFont : throw new ArgumentNullException(nameof(approvedFont));
            confirm = confirmAction; cancel = cancelAction;
            hintRoot = T.Rect("VehicleInteraction", canvas, new Vector2(.5f, 0), new Vector2(.5f, 0));
            hintRoot.pivot = new Vector2(.5f, 0); hintRoot.sizeDelta = new Vector2(500, 54); hintRoot.anchoredPosition = new Vector2(0, 170);
            hint = T.Text(hintRoot, font, "", 20); hint.alignment = TextAlignmentOptions.Center;
            shell = T.Rect("Vehicle", canvas, Vector2.zero, Vector2.one, new Vector2(32, 32), new Vector2(32, 32));
            T.Panel(shell, T.Back);
            var header = T.Rect("Header", shell, new Vector2(0, 1), Vector2.one, new Vector2(20, -102), new Vector2(20, 20));
            T.Panel(header, T.Surface);
            title = T.Text(T.Rect("Title", header, Vector2.zero, Vector2.one, new Vector2(24, 16), new Vector2(190, 16)), font, "Транспорт", 30);
            title.alignment = TextAlignmentOptions.MidlineLeft;
            T.Button(T.Rect("Close", header, new Vector2(1, 0), Vector2.one, new Vector2(-154, 14), new Vector2(14, 14)), font, "Закрыть", () => close());
            var content = T.Rect("Content", shell, Vector2.zero, Vector2.one, new Vector2(20, 72), new Vector2(20, 120));
            var navigation = T.Rect("Navigation", content, Vector2.zero, new Vector2(0, 1), default, new Vector2(-276, 0));
            T.Panel(navigation, T.Surface);
            var navBody = T.Rect("NavigationBody", navigation, Vector2.zero, Vector2.one, new Vector2(16, 16), new Vector2(16, 16));
            Column(navBody);
            foreach (var pair in new[] { new[] { "drive", "Места и управление" }, new[] { "cargo", "Груз" },
                new[] { "nodes", "Узлы машины" }, new[] { "work", "Работы" }, new[] { "garage", "Гараж" }, new[] { "market", "Покупка и выдача" } })
            {
                string key = pair[0]; var button = T.Button(navBody, font, pair[1], () => page(key)); T.Height(button, 58);
            }
            var reload = T.Button(navBody, font, "Обновить", () => refresh()); T.Height(reload, 58);
            var center = T.Rect("Center", content, Vector2.zero, Vector2.one, new Vector2(292, 0), new Vector2(506, 0));
            T.Panel(center, T.Surface); T.Scroll(center, out body);
            var right = T.Rect("Details", content, new Vector2(1, 0), Vector2.one, new Vector2(-490, 0));
            T.Panel(right, T.Surface); T.Scroll(right, out detail);
            status = T.Text(T.Rect("Status", shell, Vector2.zero, new Vector2(1, 0), new Vector2(24, 16), new Vector2(24, -58)), font, "", 18);
            status.color = T.Muted;
            Hint(""); shell.gameObject.SetActive(false);
        }
        static void Column(RectTransform root)
        {
            var layout = root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 12; layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true; layout.childForceExpandHeight = false;
        }
        internal void Hint(string text) { hint.text = text ?? ""; hintRoot.gameObject.SetActive(!string.IsNullOrEmpty(text)); }
        internal void Open() { signature = ""; shell.gameObject.SetActive(true); Hint(""); }
        internal void Close() { shell.gameObject.SetActive(false); signature = ""; }

        internal void Render(string name, string page, string message, List<Row> rows, JObject confirmation, bool pending)
        {
            title.text = name;
            status.text = pending ? "Дожидаемся подтверждения мира. При потере ответа повтор сохранит то же действие." : message ?? "";
            string stamp = name + "|" + page + "|" + pending + "|" + (confirmation?.ToString() ?? "");
            foreach (var row in rows) stamp += "|" + row.Caption + "|" + row.Description + "|" + row.Allowed;
            if (stamp == signature) return;
            bool first = signature.Length == 0;
            int rowFocus = SelectedIndex(rowObjects), detailFocus = SelectedIndex(detailObjects);
            bool newConfirmation = confirmation != null && detailFocus < 0 && rowFocus >= 0;
            signature = stamp;
            Clear(rowObjects); Clear(detailObjects);
            foreach (var row in rows)
            {
                if (row.Click == null) AddLabel(body, row.Caption, rowObjects);
                else
                {
                    var button = T.Button(body, font, row.Caption, () => row.Click(), row.Allowed && !pending);
                    T.Height(button, 64); rowObjects.Add(button.gameObject);
                    if (!string.IsNullOrEmpty(row.Description)) AddLabel(body, row.Description, rowObjects, true);
                }
            }
            if (confirmation == null)
            {
                AddLabel(detail, "Действие и последствия", detailObjects);
                AddLabel(detail, "Выберите действие. Работы, доступ к грузу и гаражу зависят от вашего состояния, инструментов и состояния машины.", detailObjects, true);
            }
            else
            {
                AddLabel(detail, (string)confirmation["caption"] ?? "Подтверждение", detailObjects);
                AddLabel(detail, (string)confirmation["consequence"] ?? "", detailObjects, true);
                if (confirmation["token"] != null)
                {
                    AddLabel(detail, "Оплата: " + ((long?)confirmation["costMoney"] ?? 0).ToString(CultureInfo.InvariantCulture) + " ₽", detailObjects);
                    foreach (var material in confirmation["materials"] as JArray ?? new JArray())
                        AddLabel(detail, ((string)material["name"] ?? "Материал") + " ×" + ((int?)material["quantity"] ?? 0), detailObjects, true);
                    foreach(var part in confirmation["parts"] as JArray??new JArray())
                        AddLabel(detail,((string)part["name"]??"Узел")+" · "+((float?)part["health"]??0).ToString("F0",CultureInfo.InvariantCulture)+"/"+
                            ((float?)part["maximum"]??0).ToString("F0",CultureInfo.InvariantCulture)+
                            (((int?)part["capacityMl"]??0)>0?" · "+((int?)part["fillMl"]??0)+" / "+((int?)part["capacityMl"]??0)+" мл":""),detailObjects,true);
                    AddLabel(detail, "При изменении условий мир отменит расчёт до оплаты.", detailObjects, true);
                }
                var yes = T.Button(detail, font, confirmation["token"] != null ? "Подтверждаю состав и оплату" : "Подтверждаю действие", () => confirm(), !pending);
                T.Height(yes, 64); detailObjects.Add(yes.gameObject);
                var no = T.Button(detail, font, "Отмена", () => cancel(), !pending);
                T.Height(no, 56); detailObjects.Add(no.gameObject);
            }
            // Обновление состояния/таймера сохраняет keyboard focus и существующую прокрутку.
            if (newConfirmation) SelectFirst(detailObjects);
            else if (detailFocus >= 0) RestoreFocus(detailObjects, detailFocus);
            else if (rowFocus >= 0) RestoreFocus(rowObjects, rowFocus);
            else if (first) SelectFirst(rowObjects);
        }
        void AddLabel(RectTransform parent, string text, List<GameObject> owned, bool muted = false)
        {
            var label = T.Text(parent, font, text, muted ? 18 : 22); label.color = muted ? T.Muted : T.Ink;
            label.overflowMode = TextOverflowModes.Overflow;
            var layout = label.gameObject.AddComponent<LayoutElement>(); layout.minHeight = 36; layout.preferredHeight = -1;
            owned.Add(label.gameObject);
        }
        static void Clear(List<GameObject> objects)
        { foreach (var obj in objects) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); } objects.Clear(); }
        static int SelectedIndex(List<GameObject> objects)
        {
            var selected = EventSystem.current?.currentSelectedGameObject;
            if (selected == null) return -1;
            for (int i = 0; i < objects.Count; i++) if (selected == objects[i] || selected.transform.IsChildOf(objects[i].transform)) return i;
            return -1;
        }
        static void RestoreFocus(List<GameObject> objects, int index)
        {
            if (index < objects.Count && objects[index].TryGetComponent<Button>(out var target) && target.interactable)
                EventSystem.current?.SetSelectedGameObject(target.gameObject);
            else SelectFirst(objects);
        }
        static void SelectFirst(List<GameObject> objects)
        {
            foreach (var obj in objects) if (obj.TryGetComponent<Button>(out var button) && button.interactable)
            { EventSystem.current?.SetSelectedGameObject(obj); return; }
        }
        public void Dispose()
        { UnityEngine.Object.Destroy(shell.gameObject); UnityEngine.Object.Destroy(hintRoot.gameObject); rowObjects.Clear(); detailObjects.Clear(); }
    }
}
