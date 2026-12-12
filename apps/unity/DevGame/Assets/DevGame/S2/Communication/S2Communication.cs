using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S2.Communication
{
    public sealed class S2Communication : MonoBehaviour
    {
        const string VoiceUp = "s2.v.up", VoiceDown = "s2.v.down", TextUp = "s2.t.up", TextDown = "s2.t.down", DeliveryAck = "s2.t.ack", AckConfirmed = "s2.t.confirm", GroupState = "s3.t.groups";
        const int Samples = 320;
        readonly Dictionary<ulong, Budget> budgets = new Dictionary<ulong, Budget>();
        readonly Dictionary<string, float> pendingClientAcks = new Dictionary<string, float>(StringComparer.Ordinal);
        float nextClientAck;
        readonly HashSet<string> seenDeliveries = new HashSet<string>(StringComparer.Ordinal);
        readonly Queue<string> seenDeliveryOrder = new Queue<string>();
        readonly Queue<S2TextMessage> history = new Queue<S2TextMessage>();
        readonly Dictionary<ulong, S2VoicePlayback> voices = new Dictionary<ulong, S2VoicePlayback>();
        readonly RaycastHit[] walls = new RaycastHit[32];
        NetworkManager network;
        IS2CommunicationAuthority authority;
        uint voiceSequence, textSequence;
        int pendingStorage, bindingGeneration;
        string clientServer = "", clientScope = "", squadStamp = "", factionStamp = "";
        uint groupSequence;
        bool hasGroupSequence;
        public S2StoreOfflineMessage StoreOffline;
        public Func<ulong, string, Task> AcknowledgeDelivery;
        // Серверный устойчивый аудит: операция, внутренний peer, SHA256 текста.
        public Func<Guid, ulong, string, Task<bool>> AuditAnonymous;
        public S2Microphone Microphone { get; private set; }
        public IEnumerable<S2TextMessage> History => history;
        public int ClientHistoryGeneration { get; private set; }
        public float RadioVolume = 0.7f;
        public LayerMask OcclusionMask = ~0;
        public event Action<string> Notice;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
        // Только opt-in QA text-only клиент. Эти строки никогда не отправляются по сети.
        [Serializable] public sealed class DiagnosticTextRow
        {
            public int sequence, frame, channel, remaining_bytes, scope_length;
            public string public_id, callsign, text, message_id, anonymous_reference, server, stamp;
            public bool scope_matches;
        }
        [Serializable] public sealed class DiagnosticTextState
        {
            public int protocol=1, received_sequence, history_generation;
            public uint sent_sequence, group_sequence;
            public bool group_state_received, microphone_disabled;
            public string squad_stamp, faction_stamp;
            public DiagnosticTextRow[] wire, history;
            public string[] confirmed_message_ids;
        }
        readonly Queue<DiagnosticTextRow> diagnosticTextWire = new Queue<DiagnosticTextRow>();
        readonly Queue<string> diagnosticTextConfirms = new Queue<string>();
        int diagnosticTextSequence;
        bool DiagnosticTextEnabled => network != null && network.IsClient && !network.IsServer &&
            Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST") == "1" &&
            Environment.GetEnvironmentVariable("DEVGAME_S3_QA_PURPOSE") == "devgame-s3-qa-v1" &&
            Environment.GetEnvironmentVariable("DEVGAME_COMMON_URL") == "http://127.0.0.1:5280" &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s3-gameplay-probe") >= 0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s3-comms-text-only") >= 0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-client") >= 0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-server") < 0;
        public DiagnosticTextState ReadDiagnosticText()
        {
            if (!DiagnosticTextEnabled) return null;
            var cached = new Queue<DiagnosticTextRow>();
            foreach (var row in history)
            {
                cached.Enqueue(new DiagnosticTextRow { channel=(int)row.Channel, public_id=row.PublicId,
                    callsign=row.Callsign, text=row.Text, anonymous_reference=row.AnonymousReference });
                while (cached.Count > 32) cached.Dequeue();
            }
            return new DiagnosticTextState { received_sequence=diagnosticTextSequence, sent_sequence=textSequence,
                group_sequence=groupSequence, group_state_received=hasGroupSequence, squad_stamp=squadStamp,
                faction_stamp=factionStamp, history_generation=ClientHistoryGeneration,
                microphone_disabled=Microphone == null || !Microphone.enabled && !Microphone.UserEnabled,
                wire=diagnosticTextWire.ToArray(), history=cached.ToArray(), confirmed_message_ids=diagnosticTextConfirms.ToArray() };
        }
        void RecordDiagnosticText(int channel, string id, string callsign, string text, string messageId,
            string reference, string server, string scope, string stamp, int remaining)
        {
            if (!DiagnosticTextEnabled) return;
            diagnosticTextWire.Enqueue(new DiagnosticTextRow { sequence=++diagnosticTextSequence,
                frame=Time.frameCount, channel=channel, public_id=id, callsign=callsign, text=text,
                message_id=messageId, anonymous_reference=reference, server=server, stamp=stamp,
                scope_matches=scope==clientScope, scope_length=scope.Length, remaining_bytes=remaining });
            while (diagnosticTextWire.Count > 32) diagnosticTextWire.Dequeue();
        }
#endif
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // Только локальная явно запрошенная fault-проверка; не меняет серверную authority.
        [Serializable] public sealed class VerificationCounters
        {
            public int deliveries, duplicates, displayed, acks_sent, acks_held, confirms_received, confirms_dropped, confirms_accepted;
            public int pending_acks;
        }
        public readonly VerificationCounters Verification = new VerificationCounters();
        bool verificationHoldAcks, verificationDroppedConfirm;
        static bool VerificationEnabled => Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST") == "1" &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s2-comms-probe") >= 0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-client") >= 0 &&
            Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-server") < 0;
        public void VerificationSetAckHold(bool hold)
        {
            if (VerificationEnabled && Array.IndexOf(Environment.GetCommandLineArgs(), "--s2-comms-allow-ack-hold") >= 0)
                verificationHoldAcks = hold;
        }
#endif
        sealed class Budget
        {
            public uint VoiceSeq, TextSeq;
            public bool HasVoice, HasText;
            public float VoiceStart, TextStart, LastRadio;
            public int VoiceFrames, TextCount, AckCount;
            public float AckStart;
            public readonly HashSet<string> Offered = new HashSet<string>(StringComparer.Ordinal);
            public readonly HashSet<string> CompletedAcks = new HashSet<string>(StringComparer.Ordinal);
            public readonly Queue<string> CompletedAckOrder = new Queue<string>();
            public readonly HashSet<string> PendingAcks = new HashSet<string>(StringComparer.Ordinal);
            public string GroupServer, GroupScope, SquadStamp, FactionStamp;
            public uint GroupSequence;
        }
        public void Bind(NetworkManager manager, IS2CommunicationAuthority source)
        {
            Unbind(); network = manager; authority = source;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            verificationHoldAcks = VerificationEnabled && Array.IndexOf(Environment.GetCommandLineArgs(), "--s2-comms-allow-ack-hold") >= 0;
#endif
            if (network == null) return;
            var messaging = network.CustomMessagingManager;
            messaging.RegisterNamedMessageHandler(VoiceUp, ReceiveVoice);
            messaging.RegisterNamedMessageHandler(VoiceDown, PlayVoice);
            messaging.RegisterNamedMessageHandler(TextUp, ReceiveText);
            messaging.RegisterNamedMessageHandler(TextDown, DisplayText);
            messaging.RegisterNamedMessageHandler(DeliveryAck, ReceiveDeliveryAck);
            messaging.RegisterNamedMessageHandler(AckConfirmed, ReceiveAckConfirmed);
            messaging.RegisterNamedMessageHandler(GroupState, ReceiveGroupState);
            network.OnClientDisconnectCallback += Disconnected;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
            // Text-only вообще не создаёт компонент устройства. S2Microphone не имеет Awake/OnEnable;
            // единственный Microphone.Start находится в Update. Существующий компонент отключён до Update.
            if (DiagnosticTextEnabled)
            {
                Microphone=GetComponent<S2Microphone>();
                if (Microphone != null) { Microphone.UserEnabled=false; Microphone.InputAllowed=false; Microphone.enabled=false; }
                return;
            }
#endif
            Microphone = GetComponent<S2Microphone>() ?? gameObject.AddComponent<S2Microphone>();
            Microphone.Frame = SendVoice;
            Microphone.InputAllowed = network.IsConnectedClient;
        }
        void Unbind()
        {
            bindingGeneration++;
            if (network != null && network.CustomMessagingManager != null)
            {
                foreach (var name in new[] { VoiceUp, VoiceDown, TextUp, TextDown, DeliveryAck, AckConfirmed, GroupState }) network.CustomMessagingManager.UnregisterNamedMessageHandler(name);
                network.OnClientDisconnectCallback -= Disconnected;
            }
            if (Microphone != null) { Microphone.InputAllowed = false; Microphone.StopCapture(); }
            foreach (var voice in voices.Values) if (voice != null) Destroy(voice.gameObject);
            voices.Clear(); budgets.Clear(); ResetClientHistory(); network = null;
        }
        void OnDisable() => Unbind();
        void Disconnected(ulong id)
        {
            budgets.Remove(id);
            if (authority != null && network.IsServer) authority.OnRadioTransmit(id, false);
            if (network.LocalClientId == id)
            {
                ResetClientHistory();
                if (Microphone != null) Microphone.StopCapture();
            }
        }
        void Update()
        {
            if (network == null) return;
            RetryClientAcks();
            if (Microphone != null) { Microphone.InputAllowed = network.IsConnectedClient; if (!network.IsConnectedClient) Microphone.StopCapture(); }
            if (!network.IsServer || authority == null) return;
            foreach (var entry in budgets) if (entry.Value.LastRadio > 0 && Time.unscaledTime - entry.Value.LastRadio > .15f)
            { entry.Value.LastRadio = 0; authority.OnRadioTransmit(entry.Key, false); }
        }
        bool Peer(ulong id, out S2Peer peer)
        {
            peer = default;
            return network != null && network.IsServer && authority != null && network.ConnectedClients.ContainsKey(id) && authority.IsAllowed(id) && authority.TryGetPeer(id, out peer);
        }
        Budget GetBudget(ulong id)
        {
            if (!budgets.TryGetValue(id, out var value)) budgets[id] = value = new Budget();
            return value;
        }
        static bool Fresh(uint next, uint previous) => unchecked((int)(next - previous)) > 0;
        void ResetClientHistory()
        {
            ClientHistoryGeneration++;
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
            diagnosticTextWire.Clear(); diagnosticTextConfirms.Clear(); diagnosticTextSequence=0;
#endif
            history.Clear(); pendingClientAcks.Clear(); seenDeliveries.Clear(); seenDeliveryOrder.Clear();
            clientServer = clientScope = squadStamp = factionStamp = ""; hasGroupSequence = false;
        }
        // Вызывать после Bind с контекстом текущего admission; ticket сюда не передаётся.
        public static string AdmissionScope(string sessionId, string generation)
        {
            if (!Guid.TryParse(sessionId, out var session) || session == Guid.Empty ||
                !long.TryParse(generation, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var revision) || revision < 0) return "";
            return session.ToString("D") + ":" + revision.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        public void SetSessionContext(string server, string scope)
        {
            server = server ?? ""; scope = scope ?? "";
            if (Guid.TryParse(server, out var id)) server = id.ToString("D");
            if (server == clientServer && scope == clientScope) return;
            ResetClientHistory();
            if (server.Length > 0 && server.Length <= 96 && scope.Length > 0 && scope.Length <= 160)
            { clientServer = server; clientScope = scope; }
        }
        void ClearGroupHistory(S2TextChannel channel)
        {
            int count = history.Count;
            for (int i = 0; i < count; i++) { var message = history.Dequeue(); if (message.Channel != channel) history.Enqueue(message); }
        }
        public bool SyncGroupChannels(ulong recipient)
        {
            if (!Peer(recipient, out _) || !(authority is IS2FormationPublicationAuthority groups) ||
                !groups.TryGetGroupChannelContext(recipient, S2TextChannel.Squad, out var server, out var scope, out var squad) ||
                !groups.TryGetGroupChannelContext(recipient, S2TextChannel.Faction, out var factionServer, out var factionScope, out var faction) ||
                server != factionServer || scope != factionScope || string.IsNullOrEmpty(server) || server.Length > 96 ||
                string.IsNullOrEmpty(scope) || scope.Length > 160 || squad == null || faction == null || squad.Length > 96 || faction.Length > 96) return false;
            var budget = GetBudget(recipient);
            if (budget.GroupServer == server && budget.GroupScope == scope && budget.SquadStamp == squad && budget.FactionStamp == faction) return true;
            budget.GroupServer = server; budget.GroupScope = scope; budget.SquadStamp = squad; budget.FactionStamp = faction;
            using (var writer = new FastBufferWriter(1536, Allocator.Temp))
            {
                writer.WriteValueSafe(server); writer.WriteValueSafe(scope); writer.WriteValueSafe(++budget.GroupSequence);
                writer.WriteValueSafe(squad); writer.WriteValueSafe(faction);
                network.CustomMessagingManager.SendNamedMessage(GroupState, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            return true;
        }
        void ReceiveGroupState(ulong sender, FastBufferReader reader)
        {
            if (network == null || !network.IsClient || sender != NetworkManager.ServerClientId || reader.Length > 1536) return;
            try
            {
                reader.ReadValueSafe(out string server); reader.ReadValueSafe(out string scope); reader.ReadValueSafe(out uint sequence);
                reader.ReadValueSafe(out string squad); reader.ReadValueSafe(out string faction);
                if (clientServer.Length == 0 || clientScope.Length == 0 || server != clientServer || scope != clientScope ||
                    squad.Length > 96 || faction.Length > 96 || (hasGroupSequence && !Fresh(sequence, groupSequence))) return;
                if (squadStamp != squad) ClearGroupHistory(S2TextChannel.Squad);
                if (factionStamp != faction) ClearGroupHistory(S2TextChannel.Faction);
                squadStamp = squad; factionStamp = faction; groupSequence = sequence; hasGroupSequence = true;
            }
            catch (Exception) { }
        }
        public void SendVoice(short[] pcm, bool radio, S2SpeechMode mode)
        {
            if (network == null || !network.IsConnectedClient || pcm == null || pcm.Length != Samples) return;
            using (var writer = new FastBufferWriter(660, Allocator.Temp))
            {
                writer.WriteValueSafe(++voiceSequence); writer.WriteValueSafe(radio); writer.WriteValueSafe((byte)mode);
                for (int i = 0; i < Samples; i++) writer.WriteValueSafe(pcm[i]);
                network.CustomMessagingManager.SendNamedMessage(VoiceUp, NetworkManager.ServerClientId, writer, NetworkDelivery.UnreliableSequenced);
            }
        }
        void ReceiveVoice(ulong sender, FastBufferReader reader)
        {
            // NGO уже прочитал хеш именованного сообщения; проверяем оставшийся payload.
            if (reader.Length - reader.Position != 646 || !Peer(sender, out var from) || !from.Conscious) return;
            reader.ReadValueSafe(out uint sequence); reader.ReadValueSafe(out bool radio); reader.ReadValueSafe(out byte mode);
            if (mode > 2 || (radio && !from.Radio.Available)) return;
            var budget = GetBudget(sender);
            if (budget.HasVoice && !Fresh(sequence, budget.VoiceSeq)) return;
            if (Time.unscaledTime - budget.VoiceStart >= 1) { budget.VoiceStart = Time.unscaledTime; budget.VoiceFrames = 0; }
            if (++budget.VoiceFrames > 55) return; // максимум 35,5 КБ/с PCM и служебные байты
            budget.HasVoice = true; budget.VoiceSeq = sequence;
            var pcm = new short[Samples]; for (int i = 0; i < Samples; i++) reader.ReadValueSafe(out pcm[i]);
            if (radio) { budget.LastRadio = Time.unscaledTime; authority.OnRadioTransmit(sender, true); }
            foreach (var recipient in network.ConnectedClientsIds)
            {
                if (recipient == sender || !Peer(recipient, out var to)) continue;
                float distance = Vector3.Distance(from.Position, to.Position);
                float range = mode == 0 ? 5 : mode == 1 ? 25 : 60;
                if (radio) { if (!to.Radio.Available || from.Radio.FrequencyKhz != to.Radio.FrequencyKhz || distance > Mathf.Min(from.Radio.Radius, to.Radio.Radius)) continue; }
                else if (distance > range) continue;
                float gain = radio ? 1 : Occlusion(from.Position, to.Position) * Mathf.Clamp01(1 - distance / range);
                using (var writer = new FastBufferWriter(700, Allocator.Temp))
                {
                    writer.WriteValueSafe(sender); writer.WriteValueSafe(sequence); writer.WriteValueSafe(radio);
                    writer.WriteValueSafe(from.Position); writer.WriteValueSafe(gain);
                    for (int i = 0; i < Samples; i++) writer.WriteValueSafe(pcm[i]);
                    network.CustomMessagingManager.SendNamedMessage(VoiceDown, recipient, writer, NetworkDelivery.UnreliableSequenced);
                }
            }
        }
        float Occlusion(Vector3 from, Vector3 to)
        {
            var delta = to - from;
            int count = Physics.RaycastNonAlloc(from + Vector3.up * 1.5f, delta.normalized, walls, delta.magnitude, OcclusionMask, QueryTriggerInteraction.Ignore);
            float gain = 1;
            for (int i = 0; i < count; i++)
            {
                var hit = walls[i];
                if (hit.distance < .6f || hit.distance > delta.magnitude - .6f || hit.collider.GetComponentInParent<CharacterController>() != null) continue;
                gain *= .1258925f;
            }
            return gain;
        }
        void PlayVoice(ulong sender, FastBufferReader reader)
        {
            if (network == null || !network.IsClient || sender != NetworkManager.ServerClientId || reader.Length - reader.Position != 669) return;
            reader.ReadValueSafe(out ulong speaker); reader.ReadValueSafe(out uint sequence); reader.ReadValueSafe(out bool radio);
            reader.ReadValueSafe(out Vector3 position); reader.ReadValueSafe(out float gain);
            ulong key = (speaker << 1) | (radio ? 1UL : 0UL);
            if (!voices.TryGetValue(key, out var voice))
            {
                if (voices.Count >= 64)
                {
                    ulong stale = 0; bool found = false;
                    foreach (var entry in voices) if (entry.Value == null || Time.unscaledTime - entry.Value.LastReceived > 2) { stale = entry.Key; found = true; break; }
                    if (!found) return;
                    if (voices[stale] != null) Destroy(voices[stale].gameObject);
                    voices.Remove(stale);
                }
                var obj = new GameObject("S2 речь"); obj.transform.SetParent(transform);
                voice = obj.AddComponent<S2VoicePlayback>(); voice.Initialize(radio); voices[key] = voice;
            }
            var pcm = new short[Samples]; for (int i = 0; i < Samples; i++) reader.ReadValueSafe(out pcm[i]);
            voice.Push(sequence, pcm, position, Mathf.Clamp01(gain) * (radio ? RadioVolume : 1));
        }
        public bool SendText(S2TextChannel channel, string text, string recipientPublicId = "")
        {
            text = text?.Trim(); recipientPublicId = channel == S2TextChannel.Private ? (recipientPublicId ?? "").Trim() : "";
            if (network == null || !network.IsConnectedClient || (byte)channel > (byte)S2TextChannel.Formation ||
                string.IsNullOrWhiteSpace(text) || text.Length > 500 || recipientPublicId.Length > 96 ||
                (channel == S2TextChannel.Private && recipientPublicId.Length == 0)) return false;
            foreach (char c in text) if (char.IsControl(c) && c != '\n') return false;
            if ((channel == S2TextChannel.Squad && squadStamp.Length == 0) || (channel == S2TextChannel.Faction && factionStamp.Length == 0)) return false;
            using (var writer = new FastBufferWriter(4096, Allocator.Temp))
            {
                writer.WriteValueSafe(++textSequence); writer.WriteValueSafe((byte)channel); writer.WriteValueSafe(recipientPublicId ?? ""); writer.WriteValueSafe(text.Trim());
                network.CustomMessagingManager.SendNamedMessage(TextUp, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            return true;
        }
        async void ReceiveText(ulong sender, FastBufferReader reader)
        {
            if (reader.Length > 4096 || !Peer(sender, out var from)) return;
            uint sequence; byte channel; string recipient, text;
            try { reader.ReadValueSafe(out sequence); reader.ReadValueSafe(out channel); reader.ReadValueSafe(out recipient); reader.ReadValueSafe(out text); }
            catch (Exception) { return; }
            if (channel > (byte)S2TextChannel.Formation || recipient == null || recipient.Length > 96 || string.IsNullOrWhiteSpace(text) || text.Length > 500) return;
            text = text.Trim(); recipient = recipient.Trim();
            foreach (char c in text) if (char.IsControl(c) && c != '\n') return;
            var budget = GetBudget(sender);
            if (budget.HasText && !Fresh(sequence, budget.TextSeq)) return;
            if (Time.unscaledTime - budget.TextStart >= 10) { budget.TextStart = Time.unscaledTime; budget.TextCount = 0; }
            if (++budget.TextCount > 5) { SendNotice(sender, "Лимит: 5 сообщений за 10 секунд."); return; }
            budget.HasText = true; budget.TextSeq = sequence;
            var kind = (S2TextChannel)channel;
            string anonymousReference = "", formationName = "";
            if (kind == S2TextChannel.Formation &&
                (!(authority is IS2FormationPublicationAuthority publisher) || !publisher.TryGetFormationPublisher(sender, out formationName) ||
                 string.IsNullOrWhiteSpace(formationName) || formationName.Length > 96))
            { SendNotice(sender, "Нет текущего права публиковать от имени формирования."); return; }
            if (kind == S2TextChannel.Anonymous)
            {
                if (AuditAnonymous == null || pendingStorage >= 16)
                { SendNotice(sender, "Анонимный канал недоступен: аудит занят или не подключён."); return; }
                bool audited = false;
                int generation = bindingGeneration;
                pendingStorage++;
                try
                {
                    string digest;
                    using (var hash = System.Security.Cryptography.SHA256.Create())
                        digest = Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(text)));
                    var operation = Guid.NewGuid();
                    audited = await AuditAnonymous(operation, sender, digest);
                    if (audited) anonymousReference = operation.ToString("N");
                }
                catch (Exception) { audited = false; }
                finally { pendingStorage--; }
                // После ожидания нельзя отправлять от отключённой/заменённой сессии.
                if (generation != bindingGeneration || !Peer(sender, out var liveSender) || liveSender.PublicId != from.PublicId ||
                    !budgets.TryGetValue(sender, out var liveBudget) || !ReferenceEquals(liveBudget, budget)) return;
                from = liveSender;
                if (!audited) { SendNotice(sender, "Анонимный канал недоступен: аудит не сохранён."); return; }
            }
            if ((kind == S2TextChannel.Squad || kind == S2TextChannel.Faction) && !authority.SharesChannel(sender, sender, kind))
            { SendNotice(sender, "Нет доступа к этому групповому каналу."); return; }
            if (kind == S2TextChannel.Private && string.IsNullOrWhiteSpace(recipient)) { SendNotice(sender, "Укажите публичный ID адресата."); return; }
            bool delivered = false;
            foreach (var target in network.ConnectedClientsIds)
            {
                if (!Peer(target, out var to)) continue;
                bool allowed = kind == S2TextChannel.Server || kind == S2TextChannel.Anonymous || kind == S2TextChannel.Formation ||
                    (kind == S2TextChannel.Local && Vector3.Distance(from.Position, to.Position) <= 50) ||
                    (kind == S2TextChannel.Private && to.PublicId == recipient) ||
                    ((kind == S2TextChannel.Squad || kind == S2TextChannel.Faction) && authority.SharesChannel(sender, target, kind));
                if (!allowed) continue;
                bool hidden = kind == S2TextChannel.Anonymous || kind == S2TextChannel.Formation;
                Deliver(target, kind, hidden ? "" : from.PublicId, kind == S2TextChannel.Anonymous ? "Аноним" : kind == S2TextChannel.Formation ? formationName : from.Callsign, text, anonymousReference: anonymousReference);
                delivered = true;
            }
            if (kind == S2TextChannel.Private && delivered && from.PublicId != recipient) Deliver(sender, kind, from.PublicId, from.Callsign, text);
            if (kind != S2TextChannel.Private || delivered) return;
            if (StoreOffline == null || pendingStorage >= 16) { SendNotice(sender, "Офлайн-PM сейчас недоступно."); return; }
            int offlineGeneration = bindingGeneration;
            pendingStorage++;
            bool stored = false;
            try { stored = await StoreOffline(new S2OfflineMessage { MessageId = Guid.NewGuid().ToString("N"), SenderPublicId = from.PublicId, SenderCallsign = from.Callsign, RecipientPublicId = recipient, Text = text, CreatedUtc = DateTime.UtcNow }); }
            catch (Exception) { stored = false; }
            finally { pendingStorage--; }
            if (offlineGeneration == bindingGeneration && Peer(sender, out var current) && current.PublicId == from.PublicId && budgets.TryGetValue(sender, out var currentBudget) && ReferenceEquals(currentBudget, budget)) SendNotice(sender, stored ? "PM сохранено для доставки." : "PM не сохранено: адресат недоступен или лимит заполнен.");
        }
        void SendNotice(ulong recipient, string text) => Deliver(recipient, S2TextChannel.Server, "", "Система", text);
        public void Deliver(ulong recipient, S2TextChannel channel, string publicId, string callsign, string text, string messageId = "", string anonymousReference = "")
        {
            messageId = messageId ?? ""; anonymousReference = anonymousReference ?? "";
            if (messageId.Length != 0 && !ValidDeliveryId(messageId)) return;
            if (messageId.Length != 0 && channel != S2TextChannel.Private) return;
            if (anonymousReference.Length != 0 && (channel != S2TextChannel.Anonymous || !ValidDeliveryId(anonymousReference))) return;
            if (!Peer(recipient, out _) || (byte)channel > (byte)S2TextChannel.Formation || text == null || text.Length > 500 ||
                (publicId ?? "").Length > 96 || (callsign ?? "").Length > 96) return;
            if (channel == S2TextChannel.Anonymous) { publicId = ""; callsign = "Аноним"; }
            if (channel == S2TextChannel.Formation) publicId = "";
            string server = "", scope = "", stamp = "";
            if (channel == S2TextChannel.Squad || channel == S2TextChannel.Faction)
            {
                if (!SyncGroupChannels(recipient)) return;
                if (!budgets.TryGetValue(recipient, out var access)) return;
                server = access.GroupServer ?? ""; scope = access.GroupScope ?? "";
                stamp = (channel == S2TextChannel.Squad ? access.SquadStamp : access.FactionStamp) ?? "";
                if (stamp.Length == 0) return;
            }
            if (messageId.Length != 0)
            {
                var budget = GetBudget(recipient);
                if (budget.Offered.Count >= 1000 && !budget.Offered.Contains(messageId)) return;
                budget.Offered.Add(messageId);
            }
            using (var writer = new FastBufferWriter(4096, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)channel); writer.WriteValueSafe(publicId ?? ""); writer.WriteValueSafe(callsign ?? ""); writer.WriteValueSafe(text); writer.WriteValueSafe(messageId);
                writer.WriteValueSafe(anonymousReference); writer.WriteValueSafe(server); writer.WriteValueSafe(scope); writer.WriteValueSafe(stamp);
                network.CustomMessagingManager.SendNamedMessage(TextDown, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }
        static bool ValidDeliveryId(string id) => id != null && id.Length <= 64 && Guid.TryParseExact(id, "N", out var parsed) && parsed != Guid.Empty;
        void SendDeliveryAck(string messageId)
        {
            if (!pendingClientAcks.ContainsKey(messageId) && pendingClientAcks.Count < 1000)
                pendingClientAcks.Add(messageId, 0);
        }
        void RetryClientAcks()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (VerificationEnabled) Verification.pending_acks = pendingClientAcks.Count;
#endif
            if (!network.IsConnectedClient || Time.unscaledTime < nextClientAck || pendingClientAcks.Count == 0) return;
            string due = null;
            float earliest = float.MaxValue;
            foreach (var entry in pendingClientAcks)
                if (entry.Value <= Time.unscaledTime && entry.Value < earliest) { due = entry.Key; earliest = entry.Value; }
            if (due == null) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (VerificationEnabled && verificationHoldAcks) { Verification.acks_held = Math.Min(1000000, Verification.acks_held + 1); nextClientAck = Time.unscaledTime + .1f; return; }
            if (VerificationEnabled) Verification.acks_sent = Math.Min(1000000, Verification.acks_sent + 1);
#endif
            // Один ACK/100мс на клиент и повтор через2с, без задач/неограниченных очередей.
            nextClientAck = Time.unscaledTime + .1f;
            pendingClientAcks[due] = Time.unscaledTime + 2;
            using (var writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe(due);
                network.CustomMessagingManager.SendNamedMessage(DeliveryAck, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }
        void ConfirmDeliveryAck(ulong recipient, string messageId)
        {
            using (var writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe(messageId);
                network.CustomMessagingManager.SendNamedMessage(AckConfirmed, recipient, writer, NetworkDelivery.ReliableSequenced);
            }
        }
        void ReceiveAckConfirmed(ulong sender, FastBufferReader reader)
        {
            if (network == null || !network.IsClient || sender != NetworkManager.ServerClientId || reader.Length > 160) return;
            try {
                reader.ReadValueSafe(out string id);
                if (!ValidDeliveryId(id)) return;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (VerificationEnabled) {
                    Verification.confirms_received = Math.Min(1000000, Verification.confirms_received + 1);
                    if (!verificationDroppedConfirm && Array.IndexOf(Environment.GetCommandLineArgs(), "--s2-comms-drop-first-confirm") >= 0) {
                        verificationDroppedConfirm = true; Verification.confirms_dropped++; return;
                    }
                    if (pendingClientAcks.ContainsKey(id)) Verification.confirms_accepted = Math.Min(1000000, Verification.confirms_accepted + 1);
                }
#endif
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
                if (DiagnosticTextEnabled && pendingClientAcks.ContainsKey(id))
                { diagnosticTextConfirms.Enqueue(id); while (diagnosticTextConfirms.Count > 32) diagnosticTextConfirms.Dequeue(); }
#endif
                pendingClientAcks.Remove(id);
            }
            catch (Exception) { }
        }
        async void ReceiveDeliveryAck(ulong sender, FastBufferReader reader)
        {
            if (reader.Length > 160 || !Peer(sender, out _) || AcknowledgeDelivery == null || pendingStorage >= 16) return;
            string messageId;
            try { reader.ReadValueSafe(out messageId); } catch (Exception) { return; }
            if (!ValidDeliveryId(messageId)) return;
            var budget = GetBudget(sender);
            if ((!budget.Offered.Contains(messageId) && !budget.CompletedAcks.Contains(messageId)) || budget.PendingAcks.Contains(messageId)) return;
            if (Time.unscaledTime - budget.AckStart >= 1) { budget.AckStart = Time.unscaledTime; budget.AckCount = 0; }
            if (++budget.AckCount > 100) return;
            if (budget.CompletedAcks.Contains(messageId)) { ConfirmDeliveryAck(sender, messageId); return; }
            budget.PendingAcks.Add(messageId); pendingStorage++;
            int generation = bindingGeneration;
            try
            {
                // Callback обязан связать recipient с текущим actor и удалить только его inbox запись.
                await AcknowledgeDelivery(sender, messageId);
                if (generation == bindingGeneration && Peer(sender, out _) && budgets.TryGetValue(sender, out var live) && ReferenceEquals(live, budget))
                {
                    budget.Offered.Remove(messageId);
                    if (budget.CompletedAcks.Add(messageId)) budget.CompletedAckOrder.Enqueue(messageId);
                    while (budget.CompletedAckOrder.Count > 1000) budget.CompletedAcks.Remove(budget.CompletedAckOrder.Dequeue());
                    ConfirmDeliveryAck(sender, messageId);
                }
            }
            catch (Exception) { /* Запись остаётся для повторной доставки после reconnect. */ }
            finally { pendingStorage--; budget.PendingAcks.Remove(messageId); }
        }
        void DisplayText(ulong sender, FastBufferReader reader)
        {
            if (network == null || !network.IsClient || sender != NetworkManager.ServerClientId || reader.Length > 4096) return;
            try
            {
                reader.ReadValueSafe(out byte channel); reader.ReadValueSafe(out string id); reader.ReadValueSafe(out string callsign); reader.ReadValueSafe(out string text); reader.ReadValueSafe(out string messageId);
                string anonymousReference = "", server = "", scope = "", stamp = "";
                if (reader.Position < reader.Length)
                { reader.ReadValueSafe(out anonymousReference); reader.ReadValueSafe(out server); reader.ReadValueSafe(out scope); reader.ReadValueSafe(out stamp); }
                if (messageId.Length != 0 && !ValidDeliveryId(messageId)) return;
                if (channel > (byte)S2TextChannel.Formation || text.Length > 500 || id.Length > 96 || callsign.Length > 96 || server.Length > 96 || scope.Length > 160 || stamp.Length > 96) return;
                if (messageId.Length != 0 && channel != (byte)S2TextChannel.Private) return;
                if (anonymousReference.Length != 0 && (channel != (byte)S2TextChannel.Anonymous || !ValidDeliveryId(anonymousReference))) return;
                if (channel == (byte)S2TextChannel.Squad || channel == (byte)S2TextChannel.Faction)
                {
                    string current = channel == (byte)S2TextChannel.Squad ? squadStamp : factionStamp;
                    if (!hasGroupSequence || clientServer.Length == 0 || server != clientServer || scope != clientScope || current.Length == 0 || stamp != current) return;
                }
#if (UNITY_EDITOR || DEVELOPMENT_BUILD) && !UNITY_SERVER
                // Снимок фактически декодированного wire DTO ДО принудительного UI scrub.
                RecordDiagnosticText(channel,id,callsign,text,messageId,anonymousReference,server,scope,stamp,reader.Length-reader.Position);
#endif
                if (channel == (byte)S2TextChannel.Anonymous) { id = ""; callsign = "Аноним"; }
                if (channel == (byte)S2TextChannel.Formation) id = "";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                if (VerificationEnabled && messageId.Length != 0) Verification.deliveries = Math.Min(1000000, Verification.deliveries + 1);
                if (VerificationEnabled && messageId.Length != 0 && seenDeliveries.Contains(messageId)) Verification.duplicates = Math.Min(1000000, Verification.duplicates + 1);
#endif
                if (messageId.Length != 0 && seenDeliveries.Contains(messageId)) { SendDeliveryAck(messageId); return; }
                history.Enqueue(new S2TextMessage { Channel = (S2TextChannel)channel, PublicId = id, Callsign = callsign, Text = text, AnonymousReference = anonymousReference });
                while (history.Count > 100) history.Dequeue();
                if (messageId.Length != 0)
                {
                    seenDeliveries.Add(messageId); seenDeliveryOrder.Enqueue(messageId);
                    while (seenDeliveryOrder.Count > 1000) seenDeliveries.Remove(seenDeliveryOrder.Dequeue());
                    SendDeliveryAck(messageId);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    if (VerificationEnabled) Verification.displayed = Math.Min(1000000, Verification.displayed + 1);
#endif
                }
                Notice?.Invoke(text);
            }
            catch (Exception) { }
        }
    }
}
