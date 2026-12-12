using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using DevGame.S1;
using Newtonsoft.Json.Linq;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S3.Presentation
{
    // Только ввод/намерения своего персонажа. Поза, владение, деньги и груз остаются на dedicated server.
    [DefaultExecutionOrder(-180), DisallowMultipleComponent]
    public sealed class S4VehicleClientBridge : MonoBehaviour
    {
        const float SendSeconds = .05f;
        S1Game game;
        S3Hud hud;
        S4VehicleClientView view;
        S1Player owner;
        NetworkManager network;
        string admission = "", server = "", character = "";
        ulong peer;
        S4VehicleReplica selected, aimed, seated;
        int ownSeat = -1;
        float nextRay, nextRender, nextControl, nextGrantRequest, nextInspection, collective;
        double lastControlTime;
        bool wasLive, armed, initialized;
        string message = "";
        JObject inspection, cargo, confirmation, market;
        string inspectionVehicle = "", cargoVehicle = "", targetUid = "";
        Guid knownBody;
        string page = "drive";

        sealed class Request
        {
            public Guid Operation;
            public string Action, Admission, Character, Server;
            public JObject Args;
            public S1Player Owner;
            public float Sent;
        }
        sealed class Grant
        {
            public Guid Vehicle, Epoch, Generation, Body;
            public ulong Sequence, Avatar, Peer;
            public S4VehicleCategory Category;
            public S1Player Owner;
            public NetworkManager Network;
            public string Admission, Server;
            public float Deadman, Interval;
        }
        Request request;
        Grant grant, closingGrant;
        Guid lastSentGeneration;
        ulong lastSentSequence;
        float neutralUntil, nextNeutral;
        public bool IsOpen => initialized && view.IsOpen;
        public event Action<bool> ModalChanged;

        public void Initialize(S1Game current, RectTransform canvas, TMP_FontAsset font)
        {
            if (initialized || current == null || current.IsDedicated) throw new InvalidOperationException("S4_CLIENT_INITIALIZE");
            game = current;
            view = new S4VehicleClientView(canvas, font, Close, Page, Refresh, Confirm, CancelConfirmation);
            initialized = true;
            BindHud();
        }

        void BindHud()
        {
            var next = game.GetComponent<S3Hud>();
            if (next == hud) return;
            if (hud != null) hud.ResponseReceived -= Receive;
            ForgetRequest();
            CloseGrant(true);
            hud = next;
            if (hud != null) hud.ResponseReceived += Receive;
            request = null; knownBody = Guid.Empty;
        }

        bool Live(S1Player actor) => actor != null && actor.IsOwner && actor.IsSpawned && actor.Avatar != null
            && actor.Avatar.IsSpawned && actor.Avatar.Ready.Value && actor.Avatar.Health.Value > 0
            && actor.Life.Value == (int)S2LifeState.Conscious && !actor.Sleeping.Value
            && !actor.ArrivalSelectionAllowed.Value && !actor.S3ControlBlocked.Value && !game.S3Blocking;

        bool SameContext() => network != null && network == game.Network && network.IsConnectedClient
            && network.LocalClientId == peer && owner == game.LocalPlayer && owner != null && owner.IsSpawned && owner.IsOwner
            && owner.PublicId.Value.ToString() == character && game.S3ClientAdmissionScope == admission && game.S3ClientServerId == server;

        void Update()
        {
            if (!initialized) return;
            BindHud();
            DrainNeutral();
            var next = game.LocalPlayer;
            var net = game.Network;
            string scope = game.S3ClientAdmissionScope;
            string world = game.S3ClientServerId;
            string publicId = next == null ? "" : next.PublicId.Value.ToString();
            ulong connectedPeer = net != null && net.IsConnectedClient ? net.LocalClientId : ulong.MaxValue;
            if (owner != next || network != net || admission != scope || server != world || character != publicId || peer != connectedPeer)
            {
                // Старый grant никогда не отправляется через другое admission или нового transport peer.
                CloseGrant(true); Close(); ForgetRequest(); knownBody = Guid.Empty;
                inspection = cargo = null; selected = aimed = seated = null; targetUid = ""; ownSeat = -1;
                owner = next; network = net; admission = scope; server = world; character = publicId; peer = connectedPeer;
                wasLive = false; message = "";
            }
            if (!SameContext() || admission.Length == 0 || server.Length == 0)
            { CloseGrant(false); Close(); ForgetRequest(); view.Hint(""); return; }
            bool live = Live(owner);
            if (!live)
            {
                CloseGrant(true); Close(); ForgetRequest(); knownBody = Guid.Empty;
                inspection = cargo = null; seated = null; ownSeat = -1; wasLive = false; view.Hint(""); return;
            }
            if (!wasLive) { knownBody = Guid.Empty; armed = false; }
            wasLive = true;
            var previousSeat = seated;
            FindOwnSeat();
            if (previousSeat != null && previousSeat != seated && request != null
                && (request.Action == "vehicle-control-view" || request.Action == "vehicle" &&
                    new[] { "Exit", "StartEngine", "StopEngine" }.Contains(Text(request.Args, "command")))) ForgetRequest();
            if (grant != null && (!DriverConfirmed(grant.Vehicle) || grant.Owner != owner || grant.Avatar != owner.Avatar.NetworkObjectId))
                CloseGrant(true);
            bool inputAllowed = !IsOpen && !(game.Presentation?.BlocksInput ?? false) && Application.isFocused
                && Cursor.lockState == CursorLockMode.Locked && !game.VerificationOwnsGameplayInput
                && !S2SettingsPanel.IsCapturing && !(game.CommunicationOverlay?.IsCapturing ?? false);
            if (!inputAllowed)
            {
                CloseGrant(true);
                if (request?.Action == "vehicle-control-view") ForgetRequest();
            }
            if (request != null && Time.unscaledTime - request.Sent >= 5) SendSameRequest();
            if (Time.unscaledTime >= nextRay)
            { nextRay = Time.unscaledTime + .1f; aimed = PickVehicle(); }
            view.Hint(IsOpen || !inputAllowed ? "" : seated != null
                ? S2Controls.Current.Interact + " · транспорт / выход" : aimed != null ? S2Controls.Current.Interact + " · транспорт" : "");
            if (inputAllowed && seated != null && ownSeat == 0 && request == null)
            {
                if (grant == null && Time.unscaledTime >= nextGrantRequest)
                { nextGrantRequest = Time.unscaledTime + 1; BeginRequest("vehicle-control-view", new JObject { ["vehicle"] = Uid(seated) }); }
                else Drive();
            }
            if (IsOpen && page != "drive" && page != "cargo" && request == null && confirmation == null && Time.unscaledTime >= nextInspection)
            { nextInspection = Time.unscaledTime + 1.5f; Refresh(); }
            if (IsOpen && Time.unscaledTime >= nextRender) { nextRender = Time.unscaledTime + .25f; Render(); }
        }

        void FindOwnSeat()
        {
            seated = null; ownSeat = -1;
            if (owner?.Avatar == null || !owner.Avatar.VehicleSeated.Value || network?.SpawnManager == null) return;
            ulong avatar = owner.Avatar.NetworkObjectId;
            foreach (var obj in network.SpawnManager.SpawnedObjects.Values)
            {
                var replica = obj.GetComponent<S4VehicleReplica>();
                if (replica == null || !replica.IsSpawned || replica.OccupiedSeats == null) continue;
                for (int i = 0; i < replica.OccupiedSeats.Count; i++)
                    if (replica.OccupiedSeats[i].AvatarNetworkId == avatar)
                    { if (seated != null) { seated = null; ownSeat = -1; return; } seated = replica; ownSeat = replica.OccupiedSeats[i].SeatIndex; }
            }
        }

        S4VehicleReplica PickVehicle()
        {
            var camera = owner?.GetComponentInChildren<Camera>();
            if (camera == null) return null;
            // Первый реальный collider закрывает луч: нет выбора сквозь стену или по введённому UID.
            var hits = Physics.RaycastAll(camera.transform.position, camera.transform.forward, 4, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider.transform.IsChildOf(owner.transform)) continue;
                var replica = hit.collider.GetComponentInParent<S4VehicleReplica>();
                return replica != null && replica.IsSpawned && replica.OwnerClientId == NetworkManager.ServerClientId
                    && Guid.TryParse(Uid(replica), out var uid) && uid != Guid.Empty ? replica : null;
            }
            return null;
        }

        public bool TryInteract()
        {
            if (!initialized || !SameContext() || !Live(owner) || IsOpen || (game.Presentation?.BlocksInput ?? false)
                || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked) return false;
            FindOwnSeat();
            selected = seated != null ? seated : PickVehicle();
            if (selected == null) return false;
            targetUid = Uid(selected);
            game.Presentation?.CloseAll();
            CloseGrant(true); page = "drive"; inspection = cargo = confirmation = null;
            inspectionVehicle = cargoVehicle = "";
            message = "Выберите место или действие. Доступ и безопасный выход проверяет мир.";
            view.Open(); game.SuppressActionsUntilReleased(); ModalChanged?.Invoke(true);
            Refresh(); Render();
            return true;
        }

        public void ShowMarket()
        {
            if(!initialized||!SameContext()||!Live(owner)||!game.S4WorldProfile)return;
            game.Presentation?.CloseAll();CloseGrant(true);selected=null;page="market";market=null;confirmation=null;
            message="Покупки и выдача доступны у физической станции. Условия и деньги проверяет мир.";
            view.Open();game.SuppressActionsUntilReleased();ModalChanged?.Invoke(true);
            if(request==null)Refresh();Render();
        }
        public void Close()
        {
            if (!initialized) return;
            bool opened = IsOpen;
            confirmation = null; inspection = cargo = null; inspectionVehicle = cargoVehicle = "";
            view.Close();
            if (opened) { game.SuppressActionsUntilReleased(); ModalChanged?.Invoke(false); }
        }
        void Page(string key) { page = key; confirmation = null; Refresh(); Render(); }
        void Refresh()
        {
            if(!IsOpen||request!=null)return;
            if(page=="market"){BeginRequest("vehicle-market",new JObject());return;}
            if(targetUid.Length==0)return;
            if (page == "cargo") BeginRequest("vehicle-cargo-view", new JObject { ["vehicle"] = targetUid });
            else BeginRequest("vehicle-inspect-view", new JObject { ["vehicle"] = targetUid });
        }

        void BeginRequest(string action, JObject args, Guid operation=default)
        {
            if (!SameContext() || !Live(owner) || request != null || hud == null) return;
            request = new Request { Operation = operation==Guid.Empty?Guid.NewGuid():operation, Action = action, Args = (JObject)args.DeepClone(),
                Admission = admission, Character = character, Server = server, Owner = owner };
            SendSameRequest();
        }
        void ForgetRequest()
        {
            if (request != null) hud?.CancelRequest(request.Operation);
            request = null;
        }
        void SendSameRequest()
        {
            if (request == null || !SameContext() || !Live(owner) || request.Admission != admission || request.Character != character
                || request.Server != server || request.Owner != owner) { ForgetRequest(); return; }
            request.Sent = Time.unscaledTime;
            hud.Request(request.Action, (JObject)request.Args.DeepClone(), request.Operation);
        }

        void Receive(JObject response)
        {
            if (!SameContext() || !Live(owner) || Text(response, "server") != server) return;
            string type = Text(response, "type");
            Guid.TryParse(Text(response, "operation"), out var operation);
            var completed = request != null && request.Operation == operation ? request : null;
            if (type == "vehicle-control")
            {
                // Generation случайны и не упорядочены: запоздавшая rotation не заменяет свежий grant.
                // Rotation только отменяет grant; nonce/body ставит лишь ответ своего текущего запроса.
                if (completed?.Action == "vehicle-control-view") AcceptGrant(response, completed);
                else
                {
                    if (grant != null && Text(response, "admission") == admission && (ulong?)response["avatar"] == owner.Avatar.NetworkObjectId
                        && Guid.TryParse(Text(response, "vehicle"), out var changedVehicle) && changedVehicle == grant.Vehicle
                        && (Text(response, "generation") != grant.Generation.ToString("D") || Text(response, "body") != knownBody.ToString("D")))
                    { CloseGrant(true); nextGrantRequest = 0; }
                    return;
                }
            }
            if (completed == null) return;
            string error = Text(response, "error");
            if ((completed.Action == "vehicle" || completed.Action == "vehicle-confirm" || completed.Action == "vehicle-buy-confirm" || completed.Action == "admin-vehicle-content-activate")
                && (Text(response["worldEdit"],"outcome")=="RetrySameOperation"||error == "Мир занят. Повторите действие" || error.Contains("Повторите с тем же идентификатором")))
            {
                // Нет окончательного результата: не подменяем возможный commit новой оплатой/передачей.
                completed.Sent = Time.unscaledTime; message = "Мир ещё не подтвердил результат. Продолжаем ждать то же действие.";
                CloseGrant(true); if (IsOpen) Render(); return;
            }
            request = null;
            if (response["error"] != null && error.Length > 0)
            {
                CloseGrant(true);
                message = HumanError(error);
                if (completed.Action == "vehicle-cargo-view") { cargo = null; cargoVehicle = ""; }
                if (completed.Action == "vehicle-inspect-view") { inspection = null; inspectionVehicle = ""; }
            }
            else if(type=="vehicle-market"&&completed.Action=="vehicle-market"&&IsOpen&&page=="market"&&
                Text(response["detail"],"contract")=="VAC1"&&Text(response["detail"],"admission")==admission&&
                Text(response["detail"],"body")==owner.PopulationOwner.Value.Body.ToString())
            {market=(JObject)response["detail"].DeepClone();message="Выберите модель, станцию и собственника. Оплата произойдёт после отдельного подтверждения.";}
            else if(type=="vehicle-buy-quote"&&completed.Action=="vehicle-buy-quote"&&IsOpen&&page=="market"&&
                Text(response["detail"],"kind")=="purchase"&&Text(response["detail"],"admission")==admission&&
                Text(response["detail"],"body")==owner.PopulationOwner.Value.Body.ToString()&&Text(response["detail"],"token").Length>0)
            {confirmation=(JObject)response["detail"].DeepClone();message="Проверьте собственника, узлы и полную цену.";}
            else if(completed.Action=="vehicle-buy-confirm"||completed.Action=="admin-vehicle-content-activate")
            {confirmation=null;market=null;message=Text(response,"message");if(IsOpen){page="market";Refresh();}}
            else if (type == "vehicle-cargo" && IsOpen && Text(response["detail"], "vehicle") == targetUid)
            {
                cargo = (JObject)response["detail"].DeepClone(); cargoVehicle = targetUid;
                message = "Груз доступен при остановленном двигателе, рядом с машиной и с действующим правом доступа.";
            }
            else if (type == "vehicle-inspection" && IsOpen && Text(response["detail"], "contract") == "VCS1"
                && Text(response["detail"], "vehicle") == targetUid && Text(response["detail"], "admission") == admission)
            {
                inspection = (JObject)response["detail"].DeepClone(); inspectionVehicle = targetUid;
                message = Text(inspection, "message");
            }
            else if (type == "vehicle-quote" && completed.Action == "vehicle-quote" && IsOpen
                && Text(response["detail"], "vehicle") == Text(completed.Args, "vehicle")
                && Text(response["detail"], "admission") == admission
                && Guid.TryParse(Text(response["detail"], "body"), out var quoteBody) && quoteBody != Guid.Empty
                && Text(response["detail"], "token").Length > 0)
            { confirmation = (JObject)response["detail"].DeepClone(); message = "Проверьте состав, оплату и последствия перед подтверждением."; }
            else if (completed.Action == "vehicle" || completed.Action == "vehicle-confirm")
            {
                CloseGrant(true); confirmation = null; cargo = inspection = null;
                cargoVehicle = inspectionVehicle = "";
                message = "Мир сохранил действие. Состояние обновляется.";
                if (Text(completed.Args, "command") == "Enter" || Text(completed.Args, "command") == "Exit") Close();
                else Refresh();
            }
            if (IsOpen) Render();
        }

        void AcceptGrant(JObject response, Request completed)
        {
            if (Text(response, "contract") != "VCS1") return;
            if (IsOpen || (game.Presentation?.BlocksInput ?? false) || !Application.isFocused
                || Cursor.lockState != CursorLockMode.Locked || game.VerificationOwnsGameplayInput) return;
            if (!Guid.TryParse(Text(response, "vehicle"), out var id) || !DriverConfirmed(id)
                || !Guid.TryParse(Text(response, "epoch"), out var epoch) || epoch == Guid.Empty
                || !Guid.TryParse(Text(response, "generation"), out var generation) || generation == Guid.Empty
                || !Guid.TryParse(Text(response, "body"), out var body) || body == Guid.Empty
                || Text(response, "admission") != admission || (ulong?)response["avatar"] != owner.Avatar.NetworkObjectId
                || !Enum.TryParse(Text(response, "category"), out S4VehicleCategory category) || !Enum.IsDefined(typeof(S4VehicleCategory), category)) return;
            if (completed != null && (completed.Action != "vehicle-control-view" || Text(completed.Args, "vehicle") != id.ToString("D"))) return;
            if (completed == null && knownBody != body) return;
            float deadman = (float?)response["deadmanSeconds"] ?? 0;
            float interval = (float?)response["inputIntervalSeconds"] ?? 0;
            if (!float.IsFinite(deadman) || !float.IsFinite(interval) || deadman <= SendSeconds * 2 || deadman > 2 || interval <= 0 || interval > SendSeconds) return;
            ulong sequence = (ulong?)response["sequence"] ?? 0;
            if (generation == lastSentGeneration) sequence = Math.Max(sequence, lastSentSequence);
            if (sequence == ulong.MaxValue) return;
            if (grant != null && grant.Generation == generation && grant.Vehicle == id)
            { grant.Sequence = Math.Max(grant.Sequence, sequence); return; }
            CloseGrant(true); knownBody = body;
            closingGrant = null;
            grant = new Grant { Vehicle = id, Epoch = epoch, Generation = generation, Body = body, Avatar = owner.Avatar.NetworkObjectId,
                Sequence = sequence, Category = category, Owner = owner, Network = network, Admission = admission, Server = server, Peer = peer,
                Deadman = deadman, Interval = Math.Max(SendSeconds, interval) };
            armed = false; collective = 0; nextControl = 0; lastControlTime = Time.realtimeSinceStartupAsDouble;
        }

        bool DriverConfirmed(Guid id) => seated != null && seated.IsSpawned && seated.Motion.Value.Sequence > 0 && !seated.ReplicaStale && ownSeat == 0
            && owner?.Avatar != null && owner.Avatar.VehicleSeated.Value && Guid.TryParse(Uid(seated), out var actual) && actual == id;

        void Drive()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (grant == null || !DriverConfirmed(grant.Vehicle)) return;
            // После задержанного кадра не оживляем просроченный nonce ускоряющим пакетом.
            if (now < lastControlTime || now - lastControlTime > grant.Deadman)
            { CloseGrant(true); return; }
            var movement = S2Controls.Current.Movement;
            if (!armed)
            {
                if (!Held(movement.Forward) && !Held(movement.Backward) && !Held(movement.Left) && !Held(movement.Right)
                    && !Held(movement.LeanLeft) && !Held(movement.LeanRight) && !Held(movement.JumpAscend) && !Held(movement.Walk)
                    && !Held(movement.Crouch)) armed = true;
                if (Time.unscaledTime >= nextControl) SendControl(0, 0, 1, 0, 0, 0);
                return;
            }
            if (Time.unscaledTime < nextControl) return;
            float forward = Axis(movement.Forward, movement.Backward), side = Axis(movement.Right, movement.Left);
            bool helicopter = grant.Category == S4VehicleCategory.Helicopter;
            float elapsed = Mathf.Clamp((float)(now - lastControlTime), 0, SendSeconds * 2);
            collective = helicopter ? Mathf.Clamp01(collective + Axis(movement.JumpAscend, movement.Walk) * elapsed * .5f) : 0;
            SendControl(helicopter ? 0 : forward, helicopter ? Axis(movement.LeanRight, movement.LeanLeft) : side,
                Held(movement.Crouch) ? 1 : 0, helicopter ? forward : 0, helicopter ? side : 0, collective);
        }
        static bool Held(KeyCode key) => key != KeyCode.None && Input.GetKey(key);
        static float Axis(KeyCode positive, KeyCode negative) => Mathf.Clamp((Held(positive) ? 1 : 0) - (Held(negative) ? 1 : 0), -1, 1);

        bool GrantTransportCurrent(Grant value) => value != null && SameContext() && value.Owner == owner && value.Network == network
            && value.Admission == admission && value.Server == server && value.Peer == peer && owner.Avatar != null && value.Avatar == owner.Avatar.NetworkObjectId;
        void SendControl(float throttle, float steer, float brake, float pitch, float roll, float lift)
        {
            var value = grant;
            if (!GrantTransportCurrent(value) || value.Sequence == ulong.MaxValue) { grant = null; armed = false; return; }
            EmitControl(value, throttle, steer, brake, pitch, roll, lift);
        }
        void EmitControl(Grant value, float throttle, float steer, float brake, float pitch, float roll, float lift)
        {
            if (!GrantTransportCurrent(value) || value.Sequence == ulong.MaxValue) return;
            try
            {
                // Точный source03 server ABI: 4 + 3*16 + 8 + 6*4 = 84 байта; без client actor/body/session/pose.
                var writer = new FastBufferWriter(84, Allocator.Temp);
                try
                {
                    writer.WriteValueSafe((uint)1); WriteGuid(ref writer, value.Vehicle); WriteGuid(ref writer, value.Epoch); WriteGuid(ref writer, value.Generation);
                    value.Sequence++; writer.WriteValueSafe(value.Sequence);
                    lastSentGeneration = value.Generation; lastSentSequence = value.Sequence;
                    writer.WriteValueSafe(Mathf.Clamp(throttle, -1, 1)); writer.WriteValueSafe(Mathf.Clamp(steer, -1, 1)); writer.WriteValueSafe(Mathf.Clamp01(brake));
                    writer.WriteValueSafe(Mathf.Clamp(pitch, -1, 1)); writer.WriteValueSafe(Mathf.Clamp(roll, -1, 1)); writer.WriteValueSafe(Mathf.Clamp01(lift));
                    value.Network.CustomMessagingManager.SendNamedMessage("s4-vehicle-control", NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);
                }
                finally { writer.Dispose(); }
                if (ReferenceEquals(value, grant))
                { lastControlTime = Time.realtimeSinceStartupAsDouble; nextControl = Time.unscaledTime + value.Interval; }
            }
            catch (Exception) { grant = null; armed = false; collective = 0; }
        }
        static void WriteGuid(ref FastBufferWriter writer, Guid id)
        { var bytes = id.ToByteArray(); writer.WriteValueSafe(BitConverter.ToUInt64(bytes, 0)); writer.WriteValueSafe(BitConverter.ToUInt64(bytes, 8)); }
        void CloseGrant(bool neutral)
        {
            if (neutral && GrantTransportCurrent(grant))
            {
                // Немедленное отпускание может попасть в minimum interval предыдущего server input.
                // Короткий neutral tail не создаёт тягу и не пересекает границу admission.
                closingGrant = grant; neutralUntil = Time.unscaledTime + .2f;
                nextNeutral = Mathf.Max(Time.unscaledTime + SendSeconds, nextControl);
                EmitControl(grant, 0, 0, 1, 0, 0, 0);
            }
            grant = null; armed = false; collective = 0;
        }
        void DrainNeutral()
        {
            if (closingGrant == null) return;
            if (!GrantTransportCurrent(closingGrant) || Time.unscaledTime > neutralUntil) { closingGrant = null; return; }
            if (Time.unscaledTime < nextNeutral) return;
            EmitControl(closingGrant, 0, 0, 1, 0, 0, 0); nextNeutral = Time.unscaledTime + closingGrant.Interval;
        }

        void Command(S4VehicleAction action, JObject fields = null)
        {
            if (!IsOpen || request != null || !SameContext() || !Live(owner) || targetUid.Length == 0) return;
            var args = fields == null ? new JObject() : (JObject)fields.DeepClone();
            args["command"] = action.ToString();
            if (args["vehicle"] == null) args["vehicle"] = targetUid;
            CloseGrant(true); confirmation = null;
            BeginRequest("vehicle", args); message = "Дожидаемся ответа мира…"; Render();
        }

        void Confirm()
        {
            var action = confirmation; confirmation = null;
            if(action==null||request!=null||!SameContext()||!Live(owner))return;
            if(Text(action,"kind")=="purchase")
            {
                if(Text(action,"admission")!=admission||Text(action,"body")!=owner.PopulationOwner.Value.Body.ToString()||
                    ((long?)action["expiresUnixSeconds"]??0)<=DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                {message="Смета устарела. Получите новую.";Render();return;}
                BeginRequest("vehicle-buy-confirm",new JObject{["token"]=Text(action,"token")});Render();return;
            }
            if(Text(action,"kind")=="found-content")
            {
                if(!Guid.TryParse(Text(action,"operation"),out var stableOperation)||stableOperation==Guid.Empty)return;
                BeginRequest("admin-vehicle-content-activate",(JObject)action["args"].DeepClone(),stableOperation);Render();return;
            }
            if(inspectionVehicle!=targetUid)return;
            if (Text(action, "token").Length > 0)
            {
                if (Text(action, "admission") != admission || ((long?)action["expiresUnixSeconds"] ?? 0) <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                { message = "Срок расчёта истёк. Выберите действие заново."; Render(); return; }
                BeginRequest("vehicle-confirm", new JObject { ["token"] = Text(action, "token") }); Render(); return;
            }
            if (!Enum.TryParse(Text(action, "command"), out S4VehicleAction command)) return;
            if (!CurrentAction(action)) { message = "Условия изменились. Выберите действие заново."; Render(); return; }
            Command(command, action["args"] as JObject);
        }
        void CancelConfirmation() { confirmation = null; Render(); }

        bool CurrentAction(JObject action) => inspection != null && inspectionVehicle == targetUid
            && (inspection["actions"] as JArray ?? new JArray()).Any(row => JToken.DeepEquals(row, action)) && (bool?)action["enabled"] == true;
        void SelectAction(JObject action)
        {
            if (request != null || !CurrentAction(action)) return;
            if ((bool?)action["requiresQuote"] == true || ((long?)action["costMoney"] ?? 0) > 0)
            {
                var args = action["args"] as JObject;
                if (args == null || Text(args, "vehicle").Length == 0 || Text(args, "command") != Text(action, "command")) return;
                BeginRequest("vehicle-quote", args); confirmation = null; message = "Получаем расчёт состава и оплаты…";
            }
            else confirmation = (JObject)action.DeepClone();
            Render();
        }

        void Render()
        {
            if (!IsOpen) return;
            if(page=="market"){RenderMarket();return;}
            if (selected == null || !selected.IsSpawned)
            {
                var privateRows = new List<S4VehicleClientView.Row>();
                if (page == "garage" && inspectionVehicle == targetUid) RenderInspection(privateRows);
                else privateRows.Add(S4VehicleClientView.Row.Info("Машина больше не видна. Для сохранённого транспорта откройте «Гараж» у станции."));
                view.Render("Гараж", page, message, privateRows, confirmation, request != null); return;
            }
            FindOwnSeat();
            bool sameSeat = seated == selected;
            var rows = new List<S4VehicleClientView.Row>();
            var motion = selected.Motion.Value;
            rows.Add(S4VehicleClientView.Row.Info((motion.Wreck ? "Остов" : motion.EngineOn ? "Двигатель работает" : "Двигатель выключен")
                + " · " + (motion.LinearVelocity.magnitude * 3.6f).ToString("F0", CultureInfo.InvariantCulture) + " км/ч"));
            if (selected.ReplicaStale) rows.Add(S4VehicleClientView.Row.Info("Сведения о движении устарели. Дождитесь восстановления связи с машиной."));
            if (page == "drive")
            {
                if (sameSeat)
                {
                    rows.Add(S4VehicleClientView.Row.Action("Выйти", () => Command(S4VehicleAction.Exit), request == null, "Мир выберет свободное безопасное место рядом."));
                    if (ownSeat == 0) rows.Add(S4VehicleClientView.Row.Action(motion.EngineOn ? "Остановить двигатель" : "Запустить двигатель",
                        () => Command(motion.EngineOn ? S4VehicleAction.StopEngine : S4VehicleAction.StartEngine), request == null, "Требуется подтверждённое водительское место."));
                }
                else if (seated == null)
                    for (int seat = 0; seat < selected.ClientSeatCount; seat++)
                    {
                        int index = seat; bool occupied = false;
                        for (int j = 0; j < selected.OccupiedSeats.Count; j++) if (selected.OccupiedSeats[j].SeatIndex == index) occupied = true;
                        rows.Add(S4VehicleClientView.Row.Action(index == 0 ? "Сесть за руль" : "Пассажирское место " + index,
                            () => Command(S4VehicleAction.Enter, new JObject { ["seat"] = index }), !occupied && request == null && !motion.Wreck,
                            occupied ? "Место занято." : "Мир проверит замок, право доступа и скорость машины."));
                    }
                var m = S2Controls.Current.Movement;
                rows.Add(S4VehicleClientView.Row.Info("Движение: " + m.Forward + "/" + m.Backward + ", поворот: " + m.Left + "/" + m.Right + ", тормоз: " + m.Crouch
                    + ". Вертолёт: тангаж " + m.Forward + "/" + m.Backward + ", крен " + m.Left + "/" + m.Right + ", рыскание " + m.LeanLeft + "/" + m.LeanRight
                    + ", общий шаг ↑ " + m.JumpAscend + " / ↓ " + m.Walk + ". Мышь — взгляд. После меню отпустите клавиши движения."));
                if (inspection != null && inspectionVehicle == targetUid) RenderInspection(rows);
            }
            else if (page == "cargo") RenderCargo(rows);
            else RenderInspection(rows);
            string name = inspectionVehicle == targetUid ? Text(inspection, "name") : "";
            view.Render(name.Length > 0 ? name : "Транспорт", page, message, rows, confirmation, request != null);
        }

        void RenderMarket()
        {
            var rows=new List<S4VehicleClientView.Row>();
            if(market==null||Text(market,"admission")!=admission||Text(market,"body")!=owner.PopulationOwner.Value.Body.ToString())
                rows.Add(S4VehicleClientView.Row.Info("Условия станции ещё не получены. Нажмите «Обновить»."));
            else
            {
                var offers=market["offers"] as JArray??new JArray();
                if(offers.Count==0)rows.Add(S4VehicleClientView.Row.Info("Подойдите к действующему гаражу или пристани: продажа доступна только у станции поддерживаемой категории."));
                foreach(var token in offers)
                {
                    var offer=token as JObject;if(offer==null)continue;
                    string caption=Text(offer,"name")+" · "+((long?)offer["price"]??0).ToString(CultureInfo.InvariantCulture)+" ₽";
                    rows.Add(S4VehicleClientView.Row.Action(caption+" · лично",()=>SelectPurchase(offer,"Character"),(bool?)offer["personalAllowed"]==true&&request==null,
                        Text(offer,"stationName")+". Личная собственность; оплата из кошелька."));
                    rows.Add(S4VehicleClientView.Row.Action(caption+" · объединению",()=>SelectPurchase(offer,"Group"),(bool?)offer["groupAllowed"]==true&&request==null,
                        Text(offer,"stationName")+". Оплата из казны с правом на услуги; доступ назначает руководитель."));
                }
                rows.Add(S4VehicleClientView.Row.Info("Сохраняемый транспорт с вашим правом гаража"));
                foreach(var token in market["owned"] as JArray??new JArray())
                {
                    var row=token as JObject;if(row==null)continue;string id=Text(row,"vehicle");
                    rows.Add(S4VehicleClientView.Row.Action(Text(row,"model")+" · "+LocationName(Text(row,"location")),()=>OpenOwned(id),
                        (bool?)row["accessible"]==true&&request==null,"Для сведений о машине в мире подойдите к ней; для сохранённой — к её станции."));
                }
                if(market["found"] is JObject found)
                {
                    bool applied=(bool?)found["applied"]==true;
                    rows.Add(S4VehicleClientView.Row.Action(applied?"Изготовленный набор уже активирован":"Активировать найденный транспорт · "+((int?)found["count"]??0)+" шт.",
                        ()=>SelectFoundContent(found),!applied&&request==null,"Административное действие по подготовленному набору карты. Один раз; существующие машины и имущество сохраняются."));
                }
            }
            view.Render("Транспорт и гараж",page,message,rows,confirmation,request!=null);
        }
        void SelectPurchase(JObject offer,string kind)
        {
            if(request!=null||market==null||!(market["offers"] as JArray??new JArray()).Any(row=>JToken.DeepEquals(row,offer)))return;
            confirmation=null;BeginRequest("vehicle-buy-quote",new JObject{["model"]=Text(offer,"model"),["station"]=Text(offer,"station"),["ownerKind"]=kind});Render();
        }
        void SelectFoundContent(JObject found)
        {
            if(request!=null||market==null||!JToken.DeepEquals(market["found"],found)||(bool?)found["applied"]==true)return;
            string revision=Text(found,"contentRevision");
            confirmation=new JObject{["kind"]="found-content",["operation"]=Text(found,"operation"),["caption"]="Активация изготовленного транспорта",
                ["consequence"]="Будет добавлено "+((int?)found["count"]??0)+" общих машин из набора "+revision+". Существующие машины, деньги и предметы сохранятся. Повтор подтверждения не создаёт копий.",
                ["args"]=new JObject{["signature"]=Text(found,"signature"),["contentRevision"]=revision,["revision"]=(long?)found["revision"]??0,
                    ["reason"]="Активация изготовленного набора транспорта: "+revision}};Render();
        }
        void OpenOwned(string id)
        {
            if(request!=null)return;selected=null;targetUid=id;page="garage";confirmation=null;inspection=null;inspectionVehicle="";Refresh();Render();
        }
        static string LocationName(string location)
        {
            switch(location){case "World":return "в мире";case "Garage":return "в гараже";case "Evacuating":return "эвакуируется";
                case "Workshop":return "в мастерской";case "ClearedWreck":return "сохраняемый остов";default:return "обновляется";}
        }

        void RenderCargo(List<S4VehicleClientView.Row> rows)
        {
            if (cargo == null || cargoVehicle != targetUid)
            { rows.Add(S4VehicleClientView.Row.Info("Остановите двигатель. Для груза нужны близость к машине, открытый замок и действующее право доступа. Нажмите «Обновить».")); return; }
            rows.Add(S4VehicleClientView.Row.Info("Масса груза: " + (((long?)cargo["grams"] ?? 0) / 1000d).ToString("F2", CultureInfo.InvariantCulture) + " кг"));
            foreach (var token in cargo["cargo"] as JArray ?? new JArray())
            {
                var item = token.ToObject<S3StorageItem>(); if (item == null || item.ParentId != Guid.Empty) continue;
                Guid id = item.Id;
                rows.Add(S4VehicleClientView.Row.Action("Забрать · " + S2Hud.Name(item.Template) + " ×" + item.Quantity + " · " + item.H.ToString("F0") + "/" + item.M.ToString("F0"),
                    () => Command(S4VehicleAction.TakeCargo, new JObject { ["item"] = id.ToString("D") }), request == null, "Вложенные части перемещаются вместе с предметом. Мир проверит переносимый вес."));
            }
            foreach (var token in cargo["parts"] as JArray ?? new JArray())
            {
                var part = token.ToObject<S4VehiclePart>(); if (part == null) continue;
                Guid id = part.Id;
                rows.Add(S4VehicleClientView.Row.Action("Забрать · " + PartName(part.Kind) + " · " + (part.WeightGrams / 1000d).ToString("F2") + " кг · " + part.Health.ToString("F0") + "/" + part.Maximum.ToString("F0"),
                    () => Command(S4VehicleAction.TakePart, new JObject { ["part"] = id.ToString("D") }), request == null, "Мир проверит массу и доступ."));
            }
            rows.Add(S4VehicleClientView.Row.Info("Из вашего снаряжения · " + (owner.Weight.Value / 1000d).ToString("F2")
                + " / " + (owner.CarryLimit.Value / 1000d).ToString("F2") + " кг"));
            foreach (var item in owner.ItemViews)
            {
                if (!Guid.TryParse(item.Id.ToString(), out var id) || item.Parent.ToString() != Guid.Empty.ToString("D") || item.Slot != (byte)S1ItemSlot.Storage) continue;
                Guid itemId = id;
                rows.Add(S4VehicleClientView.Row.Action("Погрузить · " + S2Hud.Name((S1ItemTemplate)item.Template) + " ×" + item.Quantity,
                    () => Command(S4VehicleAction.LoadCargo, new JObject { ["item"] = itemId.ToString("D") }), request == null, "Погружается весь выбранный предмет; мир проверит лимит груза."));
            }
        }

        void RenderInspection(List<S4VehicleClientView.Row> rows)
        {
            if (inspection == null || inspectionVehicle != targetUid)
            { rows.Add(S4VehicleClientView.Row.Info("Сведения о состоянии, работах и гараже ещё не получены. Нажмите «Обновить».")); return; }
            foreach (var item in inspection[page] as JArray ?? new JArray())
                rows.Add(S4VehicleClientView.Row.Info(Text(item, "name") + "\n" + Text(item, "description")));
            foreach (var item in inspection["actions"] as JArray ?? new JArray())
            {
                if (Text(item, "page") != page || !Enum.TryParse(Text(item, "command"), out S4VehicleAction command)) continue;
                var action = item as JObject; if (action == null) continue;
                bool enabled = (bool?)action["enabled"] == true && request == null;
                rows.Add(S4VehicleClientView.Row.Action(Text(action, "caption"), () => SelectAction(action), enabled, Text(action, "reason")));
            }
        }
        static string PartName(S4VehiclePartKind kind)
        {
            switch (kind) { case S4VehiclePartKind.Body: return "Кузов"; case S4VehiclePartKind.Wheel: return "Колесо";
                case S4VehiclePartKind.Battery: return "Аккумулятор"; case S4VehiclePartKind.Engine: return "Двигатель";
                case S4VehiclePartKind.Fuel: return "Топливный узел"; case S4VehiclePartKind.Fluid: return "Жидкостный узел";
                case S4VehiclePartKind.WaterPropulsor: return "Гребной движитель"; case S4VehiclePartKind.Rotor: return "Несущий винт"; default: return "Деталь"; }
        }
        static string Uid(S4VehicleReplica replica) => replica == null ? "" : replica.VehicleUid.Value.ToString();
        static string Text(JToken value, string key) => (string)((value as JObject)?[key]) ?? "";
        static string HumanError(string value)
        {
            bool human = value.Length > 0 && value.Length <= 240 && value.Any(c => c >= 'А' && c <= 'я' || c == 'ё' || c == 'Ё')
                && !value.Contains("_") && !value.Contains("{");
            return human ? value : "Мир не подтвердил действие. Проверьте доступ, неподвижность машины и свободное место рядом.";
        }
        void OnApplicationFocus(bool focused) { if (!focused) CloseGrant(true); }
        void OnDisable() { if (initialized) { CloseGrant(true); Close(); ForgetRequest(); knownBody = Guid.Empty; } }
        void OnDestroy()
        {
            CloseGrant(true);
            ForgetRequest();
            if (hud != null) hud.ResponseReceived -= Receive;
            view?.Dispose(); initialized = false;
        }
    }
}
