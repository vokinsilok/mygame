using System;
using System.Globalization;
using System.Linq;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S3.Presentation
{
    [DefaultExecutionOrder(-170), DisallowMultipleComponent]
    public sealed class S4PopulationClientBridge : MonoBehaviour
    {
        S1Game game;
        S3Hud hud;
        S4PopulationClientView view;
        S1Player owner;
        NetworkManager network;
        string admission = "", body = "", character = "", server = "", job = "", tool = "";
        ulong peer = ulong.MaxValue, injury;
        Guid carcass;
        bool initialized, active, cancelWanted, releaseRequired = true;
        float nextHold, nextRay, messageUntil, effectSeen, lastHoldReply;
        double effectClock = -1;
        float progress, required;
        string message = "";
        S4PopulationReplica aimed;
        readonly RaycastHit[] hits = new RaycastHit[128];

        sealed class Request
        {
            public Guid Operation, Carcass;
            public string Action, Body, Admission, Server, Character;
            public float Sent;
            public bool Recovering;
        }
        Request pending;
        public void Initialize(S1Game current, RectTransform canvas, TMP_FontAsset font)
        {
            if (initialized || current == null || current.IsDedicated) throw new InvalidOperationException("S4_POPULATION_CLIENT_INITIALIZE");
            game = current; view = new S4PopulationClientView(canvas, font); initialized = true; BindHud();
        }
        void BindHud()
        {
            var next = game.GetComponent<S3Hud>(); if (next == hud) return;
            if (hud != null) { hud.ResponseReceived -= Receive; if (pending != null) hud.CancelRequest(pending.Operation); }
            hud = next; if (hud != null) hud.ResponseReceived += Receive;
            if (pending != null) { pending.Sent = 0; pending.Recovering = true; }
        }
        bool SameOwner() => owner != null && owner == game.LocalPlayer && owner.IsOwner && owner.IsSpawned && network != null
            && network == game.Network && network.IsConnectedClient && network.LocalClientId == peer
            && owner.PublicId.Value.ToString() == character && admission == game.S3ClientAdmissionScope && server == game.S3ClientServerId
            && body == owner.PopulationOwner.Value.Body.ToString() && admission == owner.PopulationOwner.Value.Admission.ToString();
        bool Live() => SameOwner() && owner.Avatar != null && owner.Avatar.IsSpawned && owner.Avatar.Ready.Value && owner.Avatar.Health.Value > 0
            && owner.Life.Value == (int)S2LifeState.Conscious && !owner.Sleeping.Value && !owner.ArrivalSelectionAllowed.Value;
        bool InputAllowed() => Live() && !owner.S3ControlBlocked.Value && !game.S3Blocking && !(game.Presentation?.BlocksInput ?? false)
            && !(game.GetComponent<S2Hud>()?.Open ?? false) && !S2SettingsPanel.IsCapturing && !(game.CommunicationOverlay?.IsCapturing ?? false)
            && !game.VerificationOwnsGameplayInput && Application.isFocused && Cursor.lockState == CursorLockMode.Locked;
        bool KnifeReady() => owner != null && owner.ItemViews.Any(i => i.Id.ToString() == owner.Hands.Value.ToString()
            && i.Template == (byte)S1ItemTemplate.Knife && i.Condition > 0 && i.Parent.ToString() == Guid.Empty.ToString("D"));

        void Update()
        {
            if (!initialized) return; BindHud();
            var next = game.LocalPlayer; var net = game.Network;
            string scope = game.S3ClientAdmissionScope, world = game.S3ClientServerId, id = next?.PublicId.Value.ToString() ?? "";
            var projection = next == null ? default : next.PopulationOwner.Value;
            string nextBody = projection.Body.ToString(); ulong connected = net != null && net.IsConnectedClient ? net.LocalClientId : ulong.MaxValue;
            if (next != owner || net != network || scope != admission || world != server || id != character || connected != peer || body != nextBody)
            {
                StopForScopeChange(); owner = next; network = net; admission = scope; server = world; character = id; peer = connected; body = nextBody;
                effectClock = -1; aimed = null; view.Disorientation(0);
            }
            bool held = Input.GetKey(S2Controls.Current.Interact);
            if (!held) releaseRequired = false;
            if (!Live())
            {
                if (active || pending != null) StopForScopeChange();
                view.Disorientation(0); ShowMessage(); return;
            }
            RenderEffect(projection);
            bool allowed = InputAllowed();
            if (active && (!held || !allowed || !KnifeReady() || owner.Hands.Value.ToString() != tool || projection.InjuryRevision != injury)) Interrupt();
            if (pending != null)
            {
                if (active && !cancelWanted && held && allowed && Time.unscaledTime >= nextHold)
                { nextHold = Time.unscaledTime + .3f; hud?.SendPopulationHold(carcass, owner, admission, body); }
                // При reconnect/new body повторяет только exact старый immutable payload. Старые fences запрещают новое apply.
                if (pending.Server == server && pending.Character == character && Time.unscaledTime - pending.Sent >= 1) SendSame();
                ShowMessage(); return;
            }
            if (active && !cancelWanted && job.Length > 0 && Time.unscaledTime - lastHoldReply > 1.25f) Interrupt();
            if (active && cancelWanted) { Begin("population-harvest-cancel"); ShowMessage(); return; }
            if (active && held && allowed && Time.unscaledTime >= nextHold)
            { nextHold = Time.unscaledTime + .3f; hud?.SendPopulationHold(carcass, owner, admission, body); }
            if (!active && allowed && Time.unscaledTime >= nextRay) { nextRay = Time.unscaledTime + .1f; aimed = Pick(); }
            if (active) ShowMessage();
            else if (Time.unscaledTime < messageUntil) ShowMessage();
            else view.Show(allowed && aimed != null ? KnifeReady()
                ? "Удерживайте [" + S2Controls.Current.Interact + "] — разделать"
                : "Для разделки возьмите исправный нож в руки" : "", 0, 0);
        }
        void StopForScopeChange()
        {
            if (pending != null)
            { hud?.CancelRequest(pending.Operation); pending.Recovering = true; pending.Sent = 0; message = "Исход прежнего действия пока неизвестен. Ждём подтверждения мира."; messageUntil = float.PositiveInfinity; }
            else if (active) { message = "Разделка прервана сменой состояния. Мир прекратит удержание."; messageUntil = Time.unscaledTime + 6; }
            active = false; cancelWanted = false; releaseRequired = true; job = ""; progress = required = 0;
        }
        public void Interrupt()
        {
            if (!initialized || !active) return;
            cancelWanted = true; releaseRequired = true;
            message = "Разделка прервана. Отпустите клавишу взаимодействия."; messageUntil = Time.unscaledTime + 6;
            // Durable begin/complete с потерянным ACK сначала разрешается тем же operation; heartbeat уже прекращён.
            if (pending == null && Live()) Begin("population-harvest-cancel");
        }
        public bool TryInteract()
        {
            if (!initialized || !InputAllowed()) return false;
            if (active || pending != null) return true;
            var target = Pick(); if (target == null) return false;
            if (releaseRequired) { Notice("Отпустите клавишу взаимодействия перед новой разделкой."); return true; }
            if (!KnifeReady()) { Notice("Для разделки возьмите исправный нож в руки."); return true; }
            if (!Guid.TryParse(target.CarcassUID.Value.ToString(), out carcass) || carcass == Guid.Empty) return true;
            active = true; cancelWanted = false; releaseRequired = true; tool = owner.Hands.Value.ToString();
            injury = owner.PopulationOwner.Value.InjuryRevision; progress = required = 0; job = ""; nextHold = 0;
            Begin("population-harvest-begin"); return true;
        }
        S4PopulationReplica Pick()
        {
            var camera = owner?.GetComponentInChildren<Camera>(); if (camera == null) return null;
            var physics = camera.gameObject.scene.GetPhysicsScene(); if (!physics.IsValid()) return null;
            int count = physics.Raycast(camera.transform.position, camera.transform.forward, hits, 3.5f, ~0, QueryTriggerInteraction.Collide);
            if (count == hits.Length) return null; // Не выбирать за возможным неучтённым препятствием.
            Array.Sort(hits, 0, count, System.Collections.Generic.Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance)));
            for (int i = 0; i < count; i++)
            {
                var collider = hits[i].collider; if (collider == null || collider.transform.IsChildOf(owner.transform)) continue;
                var replica = collider.GetComponentInParent<S4PopulationReplica>();
                if (collider.isTrigger && replica == null) continue;
                return replica != null && replica.IsSpawned && replica.OwnerClientId == NetworkManager.ServerClientId && replica.Carcass.Value && !replica.Decoy.Value
                    && replica.CarcassUID.Value.Length > 0 && Vector3.Distance(owner.transform.position, replica.transform.position) <= 2.5f ? replica : null;
            }
            return null;
        }
        void Begin(string action)
        {
            if (pending != null || !Live() || carcass == Guid.Empty) return;
            pending = new Request { Operation = Guid.NewGuid(), Carcass = carcass, Action = action, Body = body, Admission = admission, Server = server, Character = character };
            SendSame();
        }
        void SendSame()
        {
            if (pending == null || !Live() || pending.Server != server || pending.Character != character || hud == null) return;
            pending.Sent = Time.unscaledTime;
            hud.RequestPopulation(pending.Action, pending.Carcass, pending.Operation, pending.Body, pending.Admission);
            if (active && !cancelWanted && InputAllowed() && Input.GetKey(S2Controls.Current.Interact) && pending.Action == "population-harvest-begin")
            { hud.SendPopulationHold(carcass, owner, admission, body); nextHold = Time.unscaledTime + .3f; }
        }
        void Receive(JObject response)
        {
            if (!initialized || !Live() || Text(response, "server") != server || Text(response, "type") != "population-command"
                || Text(response, "admission") != admission || Text(response, "body") != body || (ulong?)response["avatar"] != owner.NetworkObjectId) return;
            string command = Text(response, "command"), status = Text(response, "status"), outcome = Text(response, "outcome");
            Guid.TryParse(Text(response, "operation"), out var operation);
            bool accepted = (bool?)response["accepted"] == true;
            if (pending != null && operation == pending.Operation)
            {
                if (outcome != "committed" && outcome != "rejected")
                { message = "Исход действия пока не подтверждён. Повторяем тот же запрос."; return; }
                var done = pending; pending = null;
                bool recovery = done.Recovering || done.Body != body || done.Admission != admission;
                if (recovery)
                { active = false; cancelWanted = false; releaseRequired = true; Notice(accepted ? "Прежнее действие сохранено. Проверьте инвентарь; для нового действия отпустите клавишу." : "Прежнее намерение не применено. Отпустите клавишу перед новым действием."); return; }
                if (!accepted)
                {
                    Notice(Human(Text(response, "error"))); releaseRequired = true;
                    if (done.Action != "population-harvest-begin" && done.Action != "population-harvest-cancel") { cancelWanted = true; return; }
                    active = false; cancelWanted = false; progress = required = 0; return;
                }
                if (done.Action == "population-harvest-complete" || status == "complete")
                { active = false; cancelWanted = false; releaseRequired = true; progress = required = 0; Notice("Разделка завершена. Полученное сохранено в инвентаре."); return; }
                if (done.Action == "population-harvest-cancel" || status == "cancelled" || status == "interrupted")
                { active = false; cancelWanted = false; releaseRequired = true; progress = required = 0; Notice("Разделка прекращена. Отпустите клавишу взаимодействия."); return; }
                job = Text(response, "job"); ReadProgress(response); lastHoldReply = Time.unscaledTime;
                if (job.Length == 0) { Interrupt(); return; }
                if (cancelWanted || !Input.GetKey(S2Controls.Current.Interact) || !InputAllowed()) { Interrupt(); return; }
                nextHold = 0;
            }
            else if (command == "population-harvest-hold" && active && pending == null && Text(response, "carcass") == carcass.ToString("D") && Text(response, "job") == job && job.Length > 0)
            {
                if (!accepted) { Interrupt(); return; }
                ReadProgress(response); lastHoldReply = Time.unscaledTime;
            }
            else return;
            if (status == "ready" && active && pending == null && !cancelWanted && InputAllowed() && Input.GetKey(S2Controls.Current.Interact)) Begin("population-harvest-complete");
        }
        void ReadProgress(JObject response)
        { progress = Mathf.Max(0, (float?)response["progress"] ?? 0); required = Mathf.Max(0, (float?)response["required"] ?? 0); }
        void RenderEffect(S4PopulationOwnerState projection)
        {
            if (projection.WorkingSeconds != effectClock) { effectClock = projection.WorkingSeconds; effectSeen = Time.unscaledTime; }
            // Нет blur, изменения камеры/FOV или накопления. При потере свежей owner projection статус консервативно гаснет.
            bool fresh = Time.unscaledTime - effectSeen <= Mathf.Min(1.25f, projection.RemainingSeconds);
            view.Disorientation(fresh ? Mathf.Clamp01(projection.Intensity) : 0);
        }
        void ShowMessage()
        {
            string text = pending != null ? cancelWanted ? "Прекращаем удержание. Ждём исхода сохранения." : "Ожидаем подтверждения мира. Повтор сохраняет то же действие."
                : active && !cancelWanted ? "Разделка · " + progress.ToString("0.0", CultureInfo.InvariantCulture) + " / " + required.ToString("0.0", CultureInfo.InvariantCulture) + " с\nУдерживайте [" + S2Controls.Current.Interact + "]"
                : Time.unscaledTime < messageUntil ? message : "";
            view.Show(text, active && !cancelWanted ? progress : 0, active && !cancelWanted ? required : 0);
        }
        void Notice(string text) { message = text; messageUntil = Time.unscaledTime + 7; ShowMessage(); }
        static string Text(JToken token, string key) => (string)token?[key] ?? "";
        static string Human(string error)
        {
            switch (error)
            {
                case "POPULATION_CARCASS_BUSY": return "Этот труп уже разделывают.";
                case "POPULATION_CARVING_UNAVAILABLE": case "POPULATION_CARVING_INTENT": return "Разделка недоступна: подойдите ближе с исправным ножом и удерживайте клавишу.";
                case "ZONE_CARVING_NOT_CONTINUOUS": return "Разделка ещё не закончена или была прервана.";
                default: return string.IsNullOrEmpty(error) || error.StartsWith("S4_") || error.StartsWith("ZONE_") || error.StartsWith("POPULATION_")
                    ? "Мир отклонил разделку. Проверьте нож, свободное место и состояние персонажа." : error;
            }
        }
        void OnDisable() { if (initialized) { Interrupt(); view?.Disorientation(0); view?.Show("", 0, 0); } }
        void OnDestroy()
        {
            if (hud != null) { hud.ResponseReceived -= Receive; if (pending != null) hud.CancelRequest(pending.Operation); }
            view?.Dispose(); initialized = false;
        }
    }
}
