using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEngine;

namespace DevGame.S3.Presentation
{
    // Один approved Canvas и S3 transport. Ни собственного курсора, ни клиентских прав/кошелька.
    public sealed class S4ZoneMenuBridge : MonoBehaviour
    {
        S1Game game;
        S3Hud hud;
        S4ZoneClient zone;
        S4ZoneMenuView view;
        string scope = "", selected = "", holder = "", page = "search", notice = "";
        int slot;
        float nextPaint;
        Request pending;
        sealed class Request
        {
            public Guid Operation;
            public string Action, Json, Scope;
            public float Sent;
            public bool Retry;
        }
        public bool IsOpen => view != null && view.IsOpen;
        public bool Available => game != null && game.S4WorldProfile;
        public void Initialize(S1Game source, RectTransform canvas, TMP_FontAsset font, Action close)
        {
            if (view != null) throw new InvalidOperationException("S4_ZONE_MENU_INITIALIZED");
            game = source ?? throw new ArgumentNullException(nameof(source));
            view = new S4ZoneMenuView(canvas, font, close, ChangePage);
            Observe();
        }
        public void Show() { if (!Available) return; Observe(); view.Show(); Paint(); }
        public void Close() { view?.Close(); }
        void ChangePage(string value) { page = value; Paint(); }
        void Update()
        {
            if (view == null) return;
            Observe();
            if (pending != null && !pending.Retry && Time.unscaledTime - pending.Sent >= 5) SendPending();
            if (Time.unscaledTime < nextPaint) return;
            nextPaint = Time.unscaledTime + .25f;
            var frame = zone?.Current;
            view.Hud(Available && game.LocalPlayer != null && !game.S3Blocking ? Hazard(frame) : "");
            if (IsOpen) Paint();
        }
        void Observe()
        {
            var next = game?.GetComponent<S3Hud>();
            if (hud != next)
            {
                if (hud != null) { if (pending != null) hud.CancelRequest(pending.Operation); hud.ResponseReceived -= Receive; }
                hud = next; if (hud != null) hud.ResponseReceived += Receive;
            }
            zone = game?.GetComponent<S4ZoneClient>();
            var actor = game?.LocalPlayer;
            bool live = actor != null && actor.IsSpawned && actor.IsOwner && actor.Avatar != null && actor.Avatar.Ready.Value &&
                actor.Life.Value == (int)S2LifeState.Conscious && !actor.ArrivalSelectionAllowed.Value && !actor.S3ControlBlocked.Value && !game.S3Blocking;
            string owner = live ? hud?.OwnerProfileScope(actor) ?? "" : "";
            string current = owner.Length == 0 ? "" : owner + ":" + actor.Avatar.NetworkObjectId + ":" + (zone?.Current?.AdmissionId.ToString("D") ?? "");
            if (scope == current) return;
            bool unknown = pending != null;
            if (pending != null) hud?.CancelRequest(pending.Operation);
            scope = current; pending = null; selected = holder = ""; slot = 0;
            notice = unknown ? "Связь изменилась. Проверьте состояние вещей: прежнее действие могло сохраниться." : "";
            view?.Close(); view?.Hud("");
        }
        void Receive(JObject message)
        {
            Observe();
            if ((string)message["type"] != "zone-command" || pending == null ||
                !Guid.TryParse((string)message["operation"], out var id) || id != pending.Operation || pending.Scope != scope) return;
            string outcome = (string)message["outcome"];
            if ((bool?)message["accepted"] == true && outcome == "committed")
            { pending = null; notice = "Действие сохранено."; }
            else if (outcome == "rejected")
            { pending = null; notice = HumanError((string)message["error"]); }
            else
            { pending.Retry = true; notice = "Результат ещё не подтверждён. Повтор сохранит прежнее действие."; }
            if (IsOpen) Paint();
        }
        void Begin(string action, JObject args)
        {
            string previous = scope;
            Observe();
            if (previous != scope || pending != null || string.IsNullOrEmpty(scope) || zone?.Current == null || hud == null) return;
            pending = new Request { Operation = Guid.NewGuid(), Action = action, Json = args.ToString(Newtonsoft.Json.Formatting.None), Scope = scope };
            notice = ""; SendPending(); Paint();
        }
        void SendPending()
        {
            if (pending == null || pending.Scope != scope || hud == null) return;
            pending.Retry = false; pending.Sent = Time.unscaledTime;
            hud.Request(pending.Action, JObject.Parse(pending.Json), pending.Operation);
        }
        static string Hazard(S4ZonePublicFrame frame)
        {
            if (frame == null) return "";
            var parts = new List<string>();
            if (frame.Symptoms) parts.Add($"Радиация {frame.Radiation:F0} · пси {frame.Psi:F0}");
            if (frame.Impairment) parts.Add("Действия замедлены");
            if (frame.WarningDistance >= 0) parts.Add("Аномальная опасность рядом");
            if (frame.EventId != Guid.Empty)
            {
                string name = frame.EventKind == S4ZoneEventKind.Emission ? "Выброс" : "Пси-буря";
                long milliseconds = Math.Max(0, frame.EventPhaseEndsMilliseconds - frame.RunningMilliseconds);
                parts.Add(name + " · " + (int)Math.Ceiling(milliseconds / 1000d) + " с · найдите защиту");
            }
            return string.Join("\n", parts);
        }
        static string HumanError(string error)
        {
            if (string.IsNullOrWhiteSpace(error)) return "Условия действия не выполнены.";
            switch (error)
            {
                case "S4_DETECTOR_HAND_OR_POWER": return "Возьмите исправный заряженный детектор в руки.";
                case "S4_DETECTOR_OFFHAND": return "Выбранный предмет несовместим с детектором.";
                case "S4_CHARGER_UNAVAILABLE": return "Возьмите батарею в руки и подойдите к работающей зарядной станции.";
                case "S4_MEDICINE_UNAVAILABLE": return "Проверьте препарат в руках, состояние персонажа и уже действующее лечение.";
                default: return error.StartsWith("S4_", StringComparison.Ordinal) ? "Условия изменились. Проверьте снаряжение и доступные действия." : error;
            }
        }
        void Paint()
        {
            if (!IsOpen) return;
            var rows = new List<S4ZoneMenuView.Row>();
            var details = new List<S4ZoneMenuView.Row>();
            var frame = zone?.Current;
            bool allowed = pending == null && frame != null;
            if (pending != null)
            {
                details.Add(S4ZoneMenuView.Row.Info("Дожидаемся сохранения. Закрытие окна не отменяет отправленное действие."));
                details.Add(S4ZoneMenuView.Row.Button("Повторить прежнее действие", SendPending, true));
            }
            if (frame == null) rows.Add(S4ZoneMenuView.Row.Info("Дождитесь сведений от игрового мира."));
            else if (page == "search")
            {
                rows.Add(S4ZoneMenuView.Row.Info(frame.DetectorWorking ? "Детектор работает" : "Детектор убран или не получает питание"));
                rows.Add(S4ZoneMenuView.Row.Button(frame.DetectorWorking ? "Выключить детектор" : "Включить детектор с болтом", () => Begin("zone-detector", new JObject { ["enabled"] = !frame.DetectorWorking, ["boltOffhand"] = true }), allowed));
                if (game.LocalPlayer != null)
                {
                    foreach (var item in game.LocalPlayer.Items)
                    {
                        if ((S1ItemTemplate)item.Template == S1ItemTemplate.Detector)
                            details.Add(S4ZoneMenuView.Row.Info($"Детектор · заряд {item.Charge:F0} с · состояние {item.Condition:F0}/{item.Maximum:F0}"));
                        if ((S1ItemTemplate)item.Template != S1ItemTemplate.Knife || item.Condition <= 0 ||
                            (S1ItemSlot)item.Slot != S1ItemSlot.Storage && (S1ItemSlot)item.Slot != S1ItemSlot.Sheath) continue;
                        string uid = item.Id.ToString();
                        rows.Add(S4ZoneMenuView.Row.Button("Включить детектор с ножом", () => Begin("zone-detector", new JObject { ["enabled"] = true, ["boltOffhand"] = false, ["offhand"] = uid }), allowed));
                    }
                }
                if (frame.DetectorSignals.Count > 0) rows.Add(S4ZoneMenuView.Row.Info("Ближайший сигнал · " + frame.DetectorSignals.Min(s => s.DistanceMeters).ToString("F1") + " м"));
                foreach (var artifact in frame.PhysicalArtifacts)
                {
                    Guid uid = artifact.ItemUid;
                    rows.Add(S4ZoneMenuView.Row.Button("Подобрать проявленный артефакт", () => Begin("zone-pickup", new JObject { ["item"] = uid.ToString("D") }), allowed));
                }
                details.Add(S4ZoneMenuView.Row.Info("Поиск идёт в реальном мире. Детектор расходует заряд. Болт проверяет направление взгляда; скрытые артефакты на карте не показываются."));
                details.Add(S4ZoneMenuView.Row.Info("Перед включением вручную возьмите детектор в руки через снаряжение."));
                details.Add(S4ZoneMenuView.Row.Info("Болт бросается из игры штатной кнопкой. Пока меню открыто, управление оружием и персонажем заблокировано."));
            }
            else
            {
                var items = new List<S2ItemView>();
                if (game.LocalPlayer != null) foreach (var item in game.LocalPlayer.Items) items.Add(item);
                var available = items.Where(i => Relevant((S1ItemTemplate)i.Template, page)).ToArray();
                if (available.Length == 0) rows.Add(S4ZoneMenuView.Row.Info("Подходящих вещей в снаряжении нет."));
                foreach (var item in available)
                {
                    string uid = item.Id.ToString();
                    string caption = (selected == uid ? "✓ " : "") + S2Hud.Name((S1ItemTemplate)item.Template) + " ×" + item.Quantity;
                    rows.Add(S4ZoneMenuView.Row.Button(caption, () => { selected = uid; holder = ""; Paint(); }, pending == null));
                }
                if (available.Any(i => i.Id.ToString() == selected))
                {
                    var chosen = available.First(i => i.Id.ToString() == selected);
                    var template = (S1ItemTemplate)chosen.Template;
                    details.Add(S4ZoneMenuView.Row.Info(S2Hud.Name(template) + $"\nСостояние {chosen.Condition:F0}/{chosen.Maximum:F0}\nЗаряд / свойства {chosen.Charge:F0}"));
                    if (template == S1ItemTemplate.ArtifactBelt || template == S1ItemTemplate.EmissionProtection || template == S1ItemTemplate.PsiProtection)
                    {
                        bool protection = template != S1ItemTemplate.ArtifactBelt;
                        details.Add(S4ZoneMenuView.Row.Button("Надеть", () => Begin("zone-equip", new JObject { ["item"] = selected, ["enabled"] = true, ["protection"] = protection }), allowed));
                        details.Add(S4ZoneMenuView.Row.Button("Снять", () => Begin("zone-equip", new JObject { ["item"] = selected, ["enabled"] = false, ["protection"] = protection }), allowed));
                    }
                    if (template == S1ItemTemplate.Artifact)
                    {
                        foreach (var container in items.Where(i => (S1ItemTemplate)i.Template == S1ItemTemplate.ArtifactBelt || (S1ItemTemplate)i.Template == S1ItemTemplate.ArtifactCase))
                        {
                            string uid = container.Id.ToString();
                            details.Add(S4ZoneMenuView.Row.Button((holder == uid ? "✓ " : "") + S2Hud.Name((S1ItemTemplate)container.Template), () => { holder = uid; slot = 0; Paint(); }, pending == null));
                        }
                        details.Add(S4ZoneMenuView.Row.Button("Активное место пояса · " + (slot + 1), () => { slot = (slot + 1) % 6; Paint(); }, pending == null));
                        details.Add(S4ZoneMenuView.Row.Button("Установить в выбранное крепление", () => Begin("zone-artifact", new JObject { ["item"] = selected, ["parent"] = holder, ["index"] = slot }), allowed && holder.Length > 0));
                        details.Add(S4ZoneMenuView.Row.Button("Убрать в общий инвентарь", () => Begin("zone-artifact", new JObject { ["item"] = selected, ["index"] = 0 }), allowed));
                        details.Add(S4ZoneMenuView.Row.Info("Число доступных мест определяют пояс и навык. Мир проверит совместимость. Без защитного футляра радиоактивный артефакт опасен и в инвентаре."));
                    }
                    if (template == S1ItemTemplate.RadiationMedicine || template == S1ItemTemplate.PsiMedicine)
                    {
                        details.Add(S4ZoneMenuView.Row.Info("Сначала вручную возьмите препарат в руки через снаряжение."));
                        details.Add(S4ZoneMenuView.Row.Button("Применить препарат из рук", () => Begin("zone-medicine", new JObject { ["item"] = selected, ["psi"] = template == S1ItemTemplate.PsiMedicine }), allowed));
                    }
                    if (template == S1ItemTemplate.Battery)
                    {
                        details.Add(S4ZoneMenuView.Row.Info("Нужна работающая зарядная станция рядом; батарея должна быть в руках."));
                        details.Add(S4ZoneMenuView.Row.Button("Начать зарядку", () => Begin("zone-recharge", new JObject { ["item"] = selected }), allowed));
                    }
                }
                else details.Add(S4ZoneMenuView.Row.Info("Выберите вещь, чтобы увидеть состояние и доступные действия."));
            }
            if (frame != null) details.Add(S4ZoneMenuView.Row.Info($"Радиация · {frame.Radiation:F1}\nПси · {frame.Psi:F1}"));
            view.Render(page, pending != null ? "Ожидаем ответ мира…" : notice, rows, details);
        }
        static bool Relevant(S1ItemTemplate type, string page) => page == "artifacts" ?
            type == S1ItemTemplate.Artifact || type == S1ItemTemplate.ArtifactCase || type == S1ItemTemplate.ArtifactBelt :
            type == S1ItemTemplate.RadiationMedicine || type == S1ItemTemplate.PsiMedicine || type == S1ItemTemplate.Battery || type == S1ItemTemplate.EmissionProtection || type == S1ItemTemplate.PsiProtection;
        void OnDestroy() { if (hud != null) { if (pending != null) hud.CancelRequest(pending.Operation); hud.ResponseReceived -= Receive; } view?.Dispose(); }
    }
}
