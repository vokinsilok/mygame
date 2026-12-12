using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using DevGame.S2.Communication;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using DevGame.Prototype.Core;
using DevGame.World.Server;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated : MonoBehaviour, IS1Dedicated
    {
        sealed class Session
        {
            public JObject Ticket;
            public Guid Character;
            public int SpawnSlot;
            public ExpeditionState State;
            public long Version;
            public S1Player Player;
            public AuthorityWindow Authority;
            public bool Busy, Renewing, Closing, Detached, Freezing, StopAckSending;
            public double NextStopAck;
            public double VulnerableUntil, NlrEnteredAt=-1, NextNlrCheck;
            public bool Detector;
            public double DetectorChargedAt, CapturedAt;
            public PendingAction Pending;
            public S2ActionJob SurvivalJob;
            public ulong ExternalDamageRevision;
            public double LastSimulation, NextSimulationSave, NextIntent, RadioTransmitUntil, NextRadioHint, WorkbenchWindowUntil;
            public double S3PlayedAnchor;
            public float RadioTxPending;
            public bool SimulationDirty;
            public double NextRenew, NextSave, NextFire, NextSnapshot;
            public JObject Snapshot;
            public long SnapshotVersion;
            public bool Publishing;
        }
        sealed class PendingAction
        {
            public Guid Operation;
            public ExpeditionAction Action;
            public Vector3 Position, Aim;
            public ulong ExternalDamageRevision;
            public double Due;
        }
        sealed class LeaseRejected : Exception
        {
            public readonly int StatusCode;
            public LeaseRejected(int statusCode) { StatusCode = statusCode; }
        }
        readonly Dictionary<ulong, Session> sessions = new Dictionary<ulong, Session>();
        const int MaximumPendingStopAcknowledgements = 64;
        readonly HashSet<Session> pendingStopAcknowledgements = new HashSet<Session>();
        readonly HashSet<Guid> heldAccounts = new HashSet<Guid>();
        readonly HashSet<Guid> arrivalChosenThisRun = new HashSet<Guid>();
        readonly HashSet<Guid> stockActorLocks = new HashSet<Guid>();
        readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        S1Game game;
        PostgreSqlCharacterStore store;
        Guid worldId;
        const string FieldKey = "zone.s1.pump-field";
        WorldResourceSnapshot field;
        string serverId, commonUrl;
        bool stopping, quitAllowed;
        sealed class Round { public Vector3 Position, Velocity; public float Age; public Guid Operation, Shooter; public bool ShooterProtectedAtAttack; public double BlockedAt; }
        readonly List<Round> rounds = new List<Round>(64);
        const float MuzzleSpeed = 750, BulletDamage = 55, DragPerMetre = .0006f;
        float mutantHealth = 90, nextAttack;
        Vector3 mutantPosition;
        double nextMutantSend, nextHeartbeat;
        bool heartbeating;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-server") < 0) return;
            var game = UnityEngine.Object.FindFirstObjectByType<S1Game>();
            if (game != null) game.Dedicated = game.gameObject.AddComponent<S1Dedicated>();
        }
        public void Boot(S1Game owner)
        {
            game = owner;
            Application.wantsToQuit += WantsToQuit;
            try
            {
                serverId = Required("DEVGAME_SERVER_ID"); worldId = Guid.Parse(serverId);
                commonUrl = Required("DEVGAME_COMMON_URL").TrimEnd('/');
                var uri = new Uri(commonUrl);
                if (uri.Scheme != "https" && !uri.IsLoopback && !(uri.Host == "host.docker.internal" && Environment.GetEnvironmentVariable("DEVGAME_LOCAL_CONTAINER") == "1")) throw new InvalidOperationException("S1_COMMON_HTTPS_REQUIRED");
                http.DefaultRequestHeaders.Add("X-Server-Key", Required("DEVGAME_SERVER_KEY"));
                store = NpgsqlWorldStore.Create(Required("DEVGAME_WORLD_DATABASE"));
                ushort port = ushort.Parse(Environment.GetEnvironmentVariable("DEVGAME_GAME_PORT") ?? "7777");
                ((UnityTransport)game.Network.NetworkConfig.NetworkTransport).SetConnectionData("127.0.0.1", port, Environment.GetEnvironmentVariable("DEVGAME_GAME_BIND") ?? "127.0.0.1");
                S2TransportSecurity.ConfigureServer((UnityTransport)game.Network.NetworkConfig.NetworkTransport);
                game.Network.ConnectionApprovalCallback += Approve;
                game.Network.OnClientConnectedCallback += Connected;
                game.Network.OnClientDisconnectCallback += Disconnected;
                mutantPosition = game.mutantSpawn.position;
                _ = RestoreWorldAndStart();
            }
            catch (Exception exception) { game.Status = "S1_SERVER_BOOT_FAILED"; Debug.LogError(game.Status + " " + exception.GetType().Name); }
        }
        async Task RestoreWorldAndStart()
        {
            try {
                field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token);
                await RestoreSurvivalWorld();
                await RestoreCombatWorld();
                await RestoreS3World();
                if (field == null) field = await store.EnsureResourceAsync(worldId, FieldKey, lifetime.Token);
                if (stopping) return;
                if (!game.Network.StartServer()) throw new InvalidOperationException("S1_SERVER_START_FAILED");
                InstallS3Messages();
                game.StartCommunication(this);
                game.Status = "Мир S1 запущен · " + S1Game.Version;
                Debug.Log("S1_SERVER_READY " + S1Game.Version);
            }
            catch (Exception exception) {
                game.Status = "S1_SERVER_BOOT_FAILED";
                Debug.LogError(game.Status + " " + (SafeS3BootCode(exception)));
            }
        }

        static string SafeS3BootCode(Exception error)
        {
            string value=error.Message??"";int length=0;while(length<value.Length&&length<96&&(value[length]>='A'&&value[length]<='Z'||value[length]>='0'&&value[length]<='9'||value[length]=='_'))length++;
            string code=value.Substring(0,length);return code.StartsWith("S1_",StringComparison.Ordinal)||code.StartsWith("S2_",StringComparison.Ordinal)||code.StartsWith("S3_",StringComparison.Ordinal)?code:error.GetType().Name;
        }
        static string Required(string key) => Environment.GetEnvironmentVariable(key) ?? throw new InvalidOperationException(key + "_REQUIRED");
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved = false; response.CreatePlayerObject = false; response.Reason = "S1_ADMISSION_REJECTED";
            if (pendingStopAcknowledgements.Count >= MaximumPendingStopAcknowledgements)
            {
                response.Reason = "Сервер временно занят. Повторите вход позже.";
                return;
            }
            if (stopping || sessions.Values.Count(s=>!s.Closing) >= 50 || request.Payload == null || request.Payload.Length > 4096) return;
            try
            {
                var ticket = JObject.Parse(Encoding.UTF8.GetString(request.Payload));
                string account = (string)ticket["account_id"];
                if ((string)ticket["server_id"] != serverId || (string)ticket["profile_version"] != S1Game.Version ||
                    !Guid.TryParse(account, out Guid id) || !Guid.TryParse((string)ticket["session_id"], out _) ||
                    (long?)ticket["generation"] <= 0 || string.IsNullOrEmpty((string)ticket["ticket"]) ||
                    !heldAccounts.Add(id)) return;
                ticket.Remove("profile_version"); ticket.Remove("expires_at");
                response.Pending = true;
                int slot=Enumerable.Range(0,100).Where(n=>!sessions.Values.Any(v=>v.SpawnSlot==n)).DefaultIfEmpty(-1).First();
                if(slot<0){heldAccounts.Remove(id);response.Pending=false;response.Reason="S2_BODY_CAPACITY";return;}
                var session = new Session { Ticket = ticket, Character = id, Busy = true, SpawnSlot=slot };
                sessions.Add(request.ClientNetworkId, session);
                _ = Admit(request.ClientNetworkId, session, response);
            }
            catch (Exception) { response.Reason = "S1_ADMISSION_INVALID"; }
        }
        async Task Admit(ulong client, Session session, NetworkManager.ConnectionApprovalResponse response)
        {
            try
            {
                while(stockActorLocks.Contains(session.Character)){if(stopping)throw new OperationCanceledException();await Task.Delay(25,lifetime.Token);}
                var ban=await store.ReadEntityAsync(worldId,S1InventoryCatalog.DeterministicId(session.Character,"s2-nlr-ban"),lifetime.Token);
                if(ban!=null&&!ban.Tombstone&&ban.ExpiresAt>DateTimeOffset.UtcNow)throw new InvalidOperationException("S2_WORLD_BANNED");
                JObject lease = await Call("validate", session);
                double deadline = Deadline(lease);
                if (deadline <= Time.realtimeSinceStartupAsDouble) throw new InvalidOperationException("LEASE_EXPIRED");
                session.Authority = new AuthorityWindow(deadline);
                var detached=sessions.FirstOrDefault(v=>v.Value!=session&&v.Value.Character==session.Character&&v.Value.Detached);
                if(detached.Value!=null){
                    var previous=detached.Value;while(previous.Busy||HasQueuedCombat(previous))await Task.Delay(25);
                    session.State=previous.State;session.Version=previous.Version;session.Player=previous.Player;session.SpawnSlot=previous.SpawnSlot;
                    previous.Player=null;sessions.Remove(detached.Key);
                }
                CharacterSnapshot saved = session.State==null?await store.LoadAsync(worldId, session.Character, lifetime.Token):null;
                if(session.State!=null){ await PrepareCharacter(session,false); }
                else if (saved == null)
                {
                    Vector3 spawn = new Vector3(-4+2*(session.SpawnSlot%5),game.spawnA.position.y,-2-2*(session.SpawnSlot/5));
                    session.State = ExpeditionState.Create(session.Character, spawn.x, spawn.y + .15f, spawn.z);
                    arrivalChosenThisRun.Add(session.Character);
                    session.Version = 0;
                    await PrepareCharacter(session, true);
                }
                else
                {
                    if (saved.FormatVersion < 1 || saved.FormatVersion > ExpeditionState.Format) throw new InvalidOperationException("SAVE_VERSION");
                    session.State = ExpeditionState.Decode(saved.State); session.Version = saved.Version;
                    if (session.State.CharacterId != session.Character || session.State.SourceFormat != saved.FormatVersion) throw new InvalidOperationException("SAVE_OWNER_FORMAT");
                    await PrepareCharacter(session, false);
                }
                if (session.Closing || !session.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || stopping) throw new InvalidOperationException("ADMISSION_EXPIRED");
                session.LastSimulation = Time.realtimeSinceStartupAsDouble;
                session.S3PlayedAnchor=Time.realtimeSinceStartupAsDouble;
                RememberS3Identity(session.State);
                session.NextRenew = Time.realtimeSinceStartupAsDouble + 5;
                session.NextSave = Time.realtimeSinceStartupAsDouble + 2;
                session.Busy = false; response.Approved = true; response.Pending = false;
            }
            catch (Exception) { response.Pending = false; response.Approved = false; session.Busy = false; Close(client, session); }
        }
        void Connected(ulong client)
        {
            if (!sessions.TryGetValue(client, out Session session) || session.Closing || session.State == null) return;
            var obj = session.Player!=null?session.Player.gameObject:Instantiate(game.playerPrefab);
            var networkObject=obj.GetComponent<NetworkObject>();
            if(networkObject.IsSpawned)networkObject.Despawn(false);
            networkObject.DontDestroyWithOwner=true;
            var avatar = obj.GetComponent<PrototypeAvatar>();
            avatar.Streaming = game; avatar.Authority = session.Authority;
            avatar.ExtendedLocomotion=true;avatar.ServerTrySpendStamina=amount=>SpendMovementStamina(session,amount);
            avatar.InitializeServerBeforeSpawn(game.Network, new Vector3(session.State.X, session.State.Y, session.State.Z), 180, session.State.Vitals.Life==S2LifeState.Dead?0:session.State.Health);
            session.Player = obj.GetComponent<S1Player>(); session.Player.Game = game;
            obj.GetComponent<NetworkObject>().SpawnAsPlayerObject(client, true);
            session.Player.InteractionClient.Value=client;
            session.Player.S3ControlBlocked.Value=S3Auction.RequiresStorageWarningBeforeControl(s3Realm.Auction,session.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            session.Player.ArrivalSelectionAllowed.Value=session.State.Vitals.Life!=S2LifeState.Dead&&!arrivalChosenThisRun.Contains(session.Character);
            session.Player.Project(session.State, session.State.Quest == 2 ? "Вылазка завершена. Результат восстановлен." :
                session.State.ArtifactId != Guid.Empty ? "Артефакт в контейнере. Возвращайтесь к торговцу." :
                session.State.Quest == 1 ? "Продолжите поиск у насосной." : "Застава. Подойдите к торговцу и нажмите E.");
            _ = PublishSnapshot(session); _ = DeliverOffline(session); BroadcastField();
            communication?.SyncGroupChannels(client);
            SendS3(session,ProjectS3(session,Guid.Empty));
        }
        void Disconnected(ulong client) { if (sessions.TryGetValue(client, out Session session)) Close(client, session); }
        async Task<JObject> Call(string endpoint, Session session)
        {
            using (var body = new StringContent(session.Ticket.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json"))
            using (HttpResponseMessage response = await http.PostAsync(commonUrl + "/s1/v1/server/" + endpoint, body, lifetime.Token))
            {
                if (!response.IsSuccessStatusCode) throw new LeaseRejected((int)response.StatusCode);
                return JObject.Parse(await response.Content.ReadAsStringAsync());
            }
        }
        async Task Heartbeat()
        {
            heartbeating = true;
            try {
                var value = new JObject { ["server_id"] = serverId, ["online"] = game.Network.ConnectedClients.Count,
                    ["capacity"] = 50, ["profile_version"] = S1Game.Version, ["protocol_version"] = "s1-v1" };
                using (var body = new StringContent(value.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await http.PostAsync(commonUrl + "/s1/v1/server/heartbeat", body, lifetime.Token)) { }
            }
            catch (Exception) { }
            finally { heartbeating = false; }
        }
        async Task PublishSnapshot(Session s)
        {
            if (s.Publishing || s.State == null || s.Version<=0) return;
            s.Publishing = true;
            try {
                if (s.Snapshot == null || s.SnapshotVersion != s.Version) {
                    ExpeditionState state = s.State;
                    s.Snapshot = new JObject {
                        ["server_id"] = serverId, ["account_id"] = s.Character.ToString("D"), ["character_id"] = state.CharacterId.ToString("D"),
                        ["revision"] = s.Version, ["captured_at"] = DateTimeOffset.UtcNow.ToString("O"),
                        ["view"] = new JObject { ["health"] = state.Health, ["money"] = state.Money, ["ammunition"] = state.Ammunition,
                            ["quest"] = state.Quest == 0 ? "не получено" : state.Quest == 1 ? "поиск артефакта" : "выполнено",
                            ["rifle_id"] = state.RifleId==Guid.Empty?null:state.RifleId.ToString("D"), ["detector_id"] = state.DetectorId==Guid.Empty?null:state.DetectorId.ToString("D"),
                            ["artifact_id"] = state.ArtifactId == Guid.Empty ? null : state.ArtifactId.ToString("D"),
                            ["view_version"] = 2, ["life_state"] = state.Vitals.Life.ToString().ToLowerInvariant(),
                            ["hunger"] = state.Vitals.Hunger, ["thirst"] = state.Vitals.Thirst, ["stamina"] = state.Vitals.Stamina,
                            ["blood_ml"] = state.Vitals.BloodMl,
                            ["equipped_hands_template"] = state.Items.FirstOrDefault(i=>i.Id==state.HandsId)?.Template.ToString()??"None",
                            ["carried_weight_kg"] = state.WeightGrams/1000f, ["level"] = Math.Min(50,1+(int)Math.Sqrt(state.Skills.GeneralXp/1000d)),
                            ["stash_taken"] = state.StashTaken }
                    };
                    s.SnapshotVersion = s.Version;
                }
                using (var body = new StringContent(s.Snapshot.ToString(Newtonsoft.Json.Formatting.None), Encoding.UTF8, "application/json"))
                using (var response = await http.PostAsync(commonUrl + "/s1/v1/server/snapshots", body, lifetime.Token)) {
                    // Копия просмотра не является gameplay commit. Сбой повторяется, но не откатывает имущество.
                    if (!response.IsSuccessStatusCode) s.NextSnapshot = Time.realtimeSinceStartupAsDouble + 5;
                }
            }
            catch (Exception) { s.NextSnapshot = Time.realtimeSinceStartupAsDouble + 5; }
            finally { s.Publishing = false; }
        }
        static double Deadline(JObject value)
        {
            DateTimeOffset expiry = DateTimeOffset.Parse((string)value["expires_at"], System.Globalization.CultureInfo.InvariantCulture);
            return Time.realtimeSinceStartupAsDouble + Math.Max(0, (expiry - DateTimeOffset.UtcNow).TotalSeconds - 1);
        }
        void Update()
        {
            if(game==null||!game.Network.IsServer||stopping)return;
            long began=System.Diagnostics.Stopwatch.GetTimestamp();
            try{SimulateWorldFrame();}
            finally{MeasureWorldFrame(began);}
        }
        void SimulateWorldFrame()
        {
            if (game == null || !game.Network.IsServer || stopping) return;
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (Session closed in new List<Session>(pendingStopAcknowledgements))
                if (!closed.StopAckSending && now >= closed.NextStopAck) _ = AcknowledgeStopped(closed);
            StepCombatDamage();
            if (CombatPersistenceFailed) { Debug.LogError("S2_COMBAT_PERSISTENCE_FAILED"); _ = Shutdown(); return; }
            if (!heartbeating && now >= nextHeartbeat) { nextHeartbeat = now + 5; _ = Heartbeat(); }
            foreach (var pair in new List<KeyValuePair<ulong, Session>>(sessions))
            {
                Session s = pair.Value;
                if (s.Closing || s.Authority == null) continue;
                if(!s.Busy&&!HasQueuedCombat(s)&&s.Player!=null&&now>=s.NextNlrCheck){s.NextNlrCheck=now+.2;CheckNlr(s,now);if(s.Busy)continue;}
                if (!s.Authority.IsActive(now)) { Close(pair.Key, s); continue; }
                if (s.Pending != null && s.Player != null) {
                    var pending = s.Pending;
                    if (Vector3.Distance(s.Player.transform.position, pending.Position) > .15f || s.ExternalDamageRevision != pending.ExternalDamageRevision || s.State.Vitals.Life != S2LifeState.Conscious ||
                        (pending.Action == ExpeditionAction.SearchStash && Vector3.Distance(s.Player.transform.position, game.stash.position) > 3)) {
                        s.Pending = null; s.Player.Message.Value = new FixedString512Bytes("Действие прервано");
                    } else if (!s.Busy && !HasQueuedCombat(s) && now >= pending.Due) {
                        s.Pending = null; _ = Execute(s, pending.Operation, pending.Action, pending.Aim);
                    }
                }
                if (!s.Publishing && now >= s.NextSnapshot && s.State != null) { s.NextSnapshot = now + 5; _ = PublishSnapshot(s); }
                if (!s.Renewing && now >= s.NextRenew) { s.NextRenew = now + 5; _ = Renew(pair.Key, s); }
                if (!s.Busy && !HasQueuedCombat(s) && s.Player != null && s.Player.Avatar.Ready.Value && now >= s.NextSave)
                { s.NextSave = now + 2; _ = SavePose(pair.Key, s); }
            }
            if (File.Exists(Path.Combine(Path.GetTempPath(), "devgame-s1.stop"))) { _ = Shutdown(); return; }
            StepSurvival();
            StepS3();
            StepProjectiles();
            StepMutant();
        }
        async Task Renew(ulong client, Session s)
        {
            s.Renewing = true;
            try { JObject lease = await Call("renew", s); if (!s.Authority.TryExtend(Time.realtimeSinceStartupAsDouble, Deadline(lease))) Close(client, s); }
            catch (LeaseRejected) { Close(client, s); }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            catch (Exception) { Close(client, s); }
            finally { s.Renewing = false; }
        }
        void Capture(Session s, ExpeditionState state)
        {
            if (s.Player != null) {
                Vector3 p = s.Player.transform.position; state.X = p.x; state.Y = p.y; state.Z = p.z;
                // Здоровье — проекция сохранённой физиологии; avatar не меняет агрегат.
            }
            s.CapturedAt = Time.realtimeSinceStartupAsDouble;
            if (s.Detector) state.ConsumeDetectorCharge((float)Math.Max(0, s.CapturedAt - s.DetectorChargedAt));
        }
        async Task<bool> SavePose(ulong client, Session s)
        {
            s.Busy = true;
            try {
                var next = s.State.Copy(); Capture(s, next);
                if (!s.SimulationDirty && next.X == s.State.X && next.Y == s.State.Y && next.Z == s.State.Z && next.Health == s.State.Health && next.DetectorChargeSeconds == s.State.DetectorChargeSeconds) return true;
                var result = await CommitCharacterDurableAsync(new CharacterCommit(worldId, s.Character, Guid.NewGuid(), s.Version,
                    ExpeditionState.Format, next.Encode(), Array.Empty<byte>()), lifetime.Token);
                s.State = next; s.Version = result.Version; s.NextSnapshot = 0; s.SimulationDirty = false;
                s.DetectorChargedAt = s.CapturedAt;
                if (next.DetectorChargeSeconds <= 0) s.Detector = false;
                if (s.Player != null) { s.Player.DetectorActive.Value = s.Detector; s.Player.Project(next, s.Player.Message.Value.ToString()); }
                return true;
            }
            catch (Exception) { Close(client, s); return false; }
            finally { s.Busy = false; }
        }
        public void Intent(S1Player player, string operation, int action, Vector3 aim)
        {
            if (!sessions.TryGetValue(player.OwnerClientId, out Session s) || s.Busy || HasQueuedCombat(s) || s.Closing ||
                s.Authority == null || !s.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || !Guid.TryParse(operation, out Guid id) ||
                !Enum.IsDefined(typeof(ExpeditionAction), action)) return;
            if(s.State.Vitals.Life!=S2LifeState.Conscious||s.State.Vitals.Sleeping||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value)return;
            var kind = (ExpeditionAction)action;
            if (kind == ExpeditionAction.ToggleDetector) {
                if (s.Pending != null) { s.Pending = null; player.Message.Value = new FixedString512Bytes("Действие прервано"); }
                SurvivalIntent(player,operation,(int)S2Action.Hands,(s.Detector?s.State.RifleId:s.State.DetectorId).ToString("D"),0,0); return;
            }
            if(s.SurvivalJob!=null){var cancelled=s.SurvivalJob;s.SurvivalJob=null;_ = CancelSurvivalJob(s,cancelled);return;}
            if (kind == ExpeditionAction.Fire && (s.State.RifleId == Guid.Empty || s.State.HandsId != s.State.RifleId)) { player.Message.Value = new FixedString512Bytes("Возьмите К-1 в руки"); return; }
            if (kind == ExpeditionAction.Fire && s.Detector) { player.Message.Value = new FixedString512Bytes("Уберите детектор: К-1 требует обе руки"); return; }
            if (kind == ExpeditionAction.RecoverArtifact && !s.Detector) { player.Message.Value = new FixedString512Bytes("Возьмите работающий детектор в руки"); return; }
            if (s.Pending != null) {
                if (kind == ExpeditionAction.Fire) s.Pending = null;
                else return;
            }
            Vector3 target;
            switch (kind) {
                case ExpeditionAction.TakeQuest: case ExpeditionAction.CompleteQuest: target = S2WorldLayout.Nearest(player.transform.position,S2WorldLayout.Traders); break;
                case ExpeditionAction.SearchStash: target = game.stash.position; break;
                case ExpeditionAction.RecoverArtifact: target = game.artifact.position; break;
                default: target = player.transform.position; break;
            }
            if (Vector3.Distance(player.transform.position, target) > 3 ||
                float.IsNaN(aim.sqrMagnitude) || float.IsInfinity(aim.sqrMagnitude)) return;
            if (kind == ExpeditionAction.Fire) {
                if (rounds.Count >= 64 || Time.realtimeSinceStartupAsDouble < s.NextFire || aim.sqrMagnitude < .9f || aim.sqrMagnitude > 1.1f ||
                    Vector3.Dot(Quaternion.Euler(0, player.Avatar.Yaw.Value, 0) * Vector3.forward, new Vector3(aim.x, 0, aim.z).normalized) < .5f) return;
                Vector3 shoulder = player.Avatar.ServerEyePosition - Vector3.up * .205f;
                if (Physics.Linecast(shoulder, Muzzle(player, aim), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) {
                    player.Message.Value = new FixedString512Bytes("Опустите ствол: перед оружием препятствие"); return;
                }
                s.NextFire = Time.realtimeSinceStartupAsDouble + .22 * Math.Min(2,s.State.Vitals.ArmStabilityMultiplier());
            }
            double duration = kind == ExpeditionAction.SearchStash ? 5 : kind == ExpeditionAction.ReloadMagazine ? 3 : kind == ExpeditionAction.LoadSpareRound ? .8 : 0;
            if (duration > 0) {
                if (s.Detector) { player.Message.Value = new FixedString512Bytes("Сначала уберите детектор"); return; }
                s.Pending = new PendingAction { Operation = id, Action = kind, Position = player.transform.position, ExternalDamageRevision = s.ExternalDamageRevision,
                    Aim = aim, Due = Time.realtimeSinceStartupAsDouble + duration };
                player.Message.Value = new FixedString512Bytes(kind == ExpeditionAction.SearchStash ? "Обыск: 5 с…" : kind == ExpeditionAction.ReloadMagazine ? "Смена магазина: 3 с…" : "Снаряжение патрона: 0,8 с…");
                return;
            }
            _ = Execute(s, id, kind, aim);
        }
        async Task Execute(Session s, Guid operation, ExpeditionAction action, Vector3 aim)
        {
            s.Busy = true;
            try
            {
                PersistedOperation old = await store.LoadOperationAsync(worldId, operation, lifetime.Token);
                if (old != null) {
                    if (old.CharacterId != s.Character) throw new InvalidOperationException("S1_OPERATION_OWNER");
                    string prior = ReadReceipt(old.Result, action, aim);
                    if (!s.Closing && s.Player != null) s.Player.Project(s.State, prior);
                    return;
                }
                ExpeditionState current = s.State.Copy(); Capture(s, current);
                WorldResourceMutation resourceChange = null;
                Guid sourceItem = Guid.Empty;
                if (action == ExpeditionAction.RecoverArtifact || action == ExpeditionAction.CompleteQuest) {
                    var resource = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token);
                    if (resource == null) throw new InvalidOperationException("Поле ещё не подготовлено");
                    if (action == ExpeditionAction.RecoverArtifact) {
                        if (resource.State != WorldResourceState.Unclaimed) throw new InvalidOperationException("Артефакт уже забрал другой игрок");
                        sourceItem = resource.ItemId;
                        resourceChange = WorldResourceMutation.Claim(FieldKey, resource.Generation, resource.ItemId);
                    } else {
                        if (current.Quest != 1 || current.ArtifactId == Guid.Empty || resource.State != WorldResourceState.Owned || resource.OwnerCharacterId != s.Character || resource.ItemId != current.ArtifactId)
                            throw new InvalidOperationException("Для сдачи нужен найденный артефакт");
                        // Подготовленное событие перезапуска поля после исследовательского задания, не таймер.
                        resourceChange = WorldResourceMutation.ConsumeAndReform(FieldKey, resource.Generation, resource.ItemId, operation, Guid.NewGuid());
                    }
                }
                ExpeditionState next = ExpeditionRules.Propose(current, action, out string message, sourceItem);
                if (action == ExpeditionAction.Fire) { next = S2Rules.ProposeWeaponWear(next, next.RifleId); MarkS3Combat(next,DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
                Vector3 shotOrigin = action == ExpeditionAction.Fire ? Muzzle(s.Player, aim) : Vector3.zero;
                if (action == ExpeditionAction.Fire && Physics.Linecast(s.Player.Avatar.ServerEyePosition - Vector3.up * .205f, shotOrigin, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException("Опустите ствол: перед оружием препятствие");
                var events=new List<S3AuthoritativeEvent>();
                if(action==ExpeditionAction.RecoverArtifact||action==ExpeditionAction.SearchStash){
                    var item=next.Items.First(i=>!current.Items.Any(oldItem=>oldItem.Id==i.Id));
                    next.AwardGeneralXp(5);next.AddSkillXp(action==ExpeditionAction.RecoverArtifact?S3Skill.ArtifactSearch:S3Skill.Gathering,5);
                    var evt=ResultEvent(operation,next,S3ProgressEventKind.Gather,action==ExpeditionAction.RecoverArtifact?S3Skill.ArtifactSearch:S3Skill.Gathering,item.Quantity,action==ExpeditionAction.RecoverArtifact?"artifact-recovered":"stash-recovered");evt.ItemId=item.Id;evt.ItemTemplate=item.Template;events.Add(evt);
                }else if(action==ExpeditionAction.Fire)events.Add(ResultEvent(operation,next,S3ProgressEventKind.WorldAction,S3Skill.None,1,"fire"));
                var result=await CommitS3EventsAsync(new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},Array.Empty<EntityWrite>(),Receipt(action,aim,message),resourceChange),new Dictionary<Guid,ExpeditionState>{{s.Character,next}},events);
                next=result.Characters[s.Character];s.State = next; s.Version = result.Versions[s.Character]; s.NextSnapshot = 0; s.SimulationDirty = false;
                s.DetectorChargedAt = s.CapturedAt;
                if (next.DetectorChargeSeconds <= 0) s.Detector = false;
                if (s.Player != null) { s.Player.DetectorActive.Value = s.Detector; s.Player.Project(next, s.Player.Message.Value.ToString()); }
                if (resourceChange != null) { field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token); BroadcastField(); }
                if (!s.Closing && s.Authority.IsActive(Time.realtimeSinceStartupAsDouble) && s.Player != null) {
                    s.Player.Project(next, message);
                    if (action == ExpeditionAction.Fire && !result.Replayed) { s.Player.Shots.Value++; float instability=(.1f+Math.Max(0,s.State.Vitals.ArmStabilityMultiplier()-1))*s.State.WeaponInstabilityMultiplier; var shotAim=Quaternion.AngleAxis(Mathf.Sin(s.Player.Shots.Value*2.399f)*.3f*instability,Vector3.up)*aim; Shoot(shotOrigin, shotAim, s.Character, operation, S2WorldLayout.TraderDistance(s.Player.transform.position)<=12); }
                }
            }
            catch (System.Data.DBConcurrencyException exception) when (exception.Message == "WORLD_RESOURCE_CONFLICT") {
                try { field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token); BroadcastField(); } catch (Exception) { }
                if (s.Player != null) s.Player.Message.Value = new FixedString512Bytes("Артефакт уже забрал другой игрок");
            }
            catch (InvalidOperationException exception) { if (s.Player != null) s.Player.Message.Value = new FixedString512Bytes(exception.Message); }
            catch (Exception) { Close(s.Player == null ? ulong.MaxValue : s.Player.OwnerClientId, s); }
            finally { s.Busy = false; }
        }
        static byte[] Receipt(ExpeditionAction action, Vector3 aim, string message)
        {
            using (var stream = new MemoryStream()) using (var writer = new BinaryWriter(stream, Encoding.UTF8, true)) {
                writer.Write((int)action); writer.Write(aim.x); writer.Write(aim.y); writer.Write(aim.z); writer.Write(message);
                writer.Flush(); return stream.ToArray();
            }
        }
        static string ReadReceipt(byte[] bytes, ExpeditionAction action, Vector3 aim)
        {
            using (var stream = new MemoryStream(bytes, false)) using (var reader = new BinaryReader(stream)) {
                if (reader.ReadInt32() != (int)action || reader.ReadSingle() != aim.x || reader.ReadSingle() != aim.y || reader.ReadSingle() != aim.z)
                    throw new InvalidOperationException("S1_OPERATION_PAYLOAD_CHANGED");
                string result = reader.ReadString();
                if (stream.Position != stream.Length) throw new InvalidOperationException("S1_OPERATION_FORMAT");
                return result;
            }
        }
        static Vector3 Muzzle(S1Player player, Vector3 aim)
        {
            Vector3 right = Quaternion.Euler(0, player.Avatar.Yaw.Value, 0) * Vector3.right;
            return player.Avatar.ServerEyePosition - Vector3.up * .205f + right * .22f + aim.normalized * 1.37f;
        }
        void Shoot(Vector3 origin, Vector3 aim, Guid shooter, Guid operation, bool protectedAtAttack)
        {
            // К-1 / BAL-031: серверная пуля, не конус попадания из камеры.
            rounds.Add(new Round { Position = origin, Velocity = aim.normalized * MuzzleSpeed, Shooter=shooter, Operation=operation, ShooterProtectedAtAttack=protectedAtAttack });
        }
        void StepProjectiles()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            for (int i = rounds.Count - 1; i >= 0; i--) {
                Round round = rounds[i]; if(round.BlockedAt==0)round.Age += dt;
                try {
                Vector3 delta = round.Velocity * dt + Physics.gravity * (.5f * dt * dt);
                float length = delta.magnitude;
                if (length <= .00001f || round.Age > 2) { rounds.RemoveAt(i); continue; }
                Vector3 direction = delta / length;
                bool wall = Physics.Raycast(round.Position, direction, out RaycastHit hit, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                Vector3 offset = round.Position - (mutantPosition + Vector3.up * .65f);
                float b = Vector3.Dot(offset, direction), c = offset.sqrMagnitude - .65f * .65f;
                float disc = b * b - c;
                float bodyDistance = disc < 0 ? -1 : -b - Mathf.Sqrt(disc);
                if (c < 0) bodyDistance = 0;
                if (mutantHealth > 0 && bodyDistance >= 0 && bodyDistance <= length && (!wall || bodyDistance < hit.distance)) {
                    float energy = round.Velocity.sqrMagnitude / (MuzzleSpeed * MuzzleSpeed);
                    HandleMutantImpact(round,energy); rounds.RemoveAt(i); continue;
                }
                if (wall) { float energy=round.Velocity.sqrMagnitude/(MuzzleSpeed*MuzzleSpeed); if(HandlePlayerImpact(round,hit,direction,energy)){rounds.RemoveAt(i);continue;} if(HandleWorldImpact(round,hit,direction,energy))continue; rounds.RemoveAt(i); continue; }
                round.Position += delta;
                round.Velocity = round.Velocity * Mathf.Exp(-DragPerMetre * length) + Physics.gravity * dt;
                } catch(InvalidOperationException e) when(e.Message=="S2_COMBAT_QUEUE_FULL") { if(round.BlockedAt==0)round.BlockedAt=Time.realtimeSinceStartupAsDouble; if(Time.realtimeSinceStartupAsDouble-round.BlockedAt>5){CombatPersistenceFailed=true;return;} }
            }
        }
        bool AttackLineClear(PrototypeAvatar target)
        {
            if (!Physics.Linecast(mutantPosition + Vector3.up * .65f, target.transform.position + Vector3.up * .9f, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return true;
            return hit.collider.GetComponentInParent<PrototypeAvatar>() == target;
        }
        void MoveMutant(Vector3 desired)
        {
            float step = 3 * Mathf.Min(Time.deltaTime, .05f);
            Vector3 origin = mutantPosition + Vector3.up * .55f;
            Vector3 direction = desired.normalized;
            if (!Physics.SphereCast(origin, .4f, direction, out _, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) mutantPosition += direction * step;
            else {
                Vector3 side = Vector3.Cross(Vector3.up, direction);
                if (!Physics.SphereCast(origin, .4f, side, out _, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) mutantPosition += side * step;
                else if (!Physics.SphereCast(origin, .4f, -side, out _, step, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) mutantPosition -= side * step;
            }
        }
        void StepMutant()
        {
            if (mutantHealth > 0) {
                Session nearest = null; float distance = 18;
                foreach (Session s in sessions.Values) if (s.Player != null && ((!s.Closing && s.Player.Avatar.HasServerAuthority()) || (s.Detached && Time.realtimeSinceStartupAsDouble < s.VulnerableUntil))) {
                    float d = Vector3.Distance(s.Player.transform.position, mutantPosition);
                    if (d < distance && S2WorldLayout.TraderDistance(s.Player.transform.position) > 12) { distance = d; nearest = s; }
                }
                if (nearest != null) {
                    Vector3 delta = nearest.Player.transform.position - mutantPosition; delta.y = 0;
                    if (distance > 1.6f) MoveMutant(delta);
                    else if (Time.time >= nextAttack && AttackLineClear(nearest.Player.Avatar)) { nextAttack = Time.time + 1.4f; _ = DamageSurvivor(nearest, 12); }
                }
            }
            if (Time.realtimeSinceStartupAsDouble >= nextMutantSend) { nextMutantSend = Time.realtimeSinceStartupAsDouble + .1; BroadcastMutant(); BroadcastField(); }
        }
        void BroadcastField()
        {
            if (field == null || !game.Network.IsServer || game.Network.ConnectedClients.Count == 0) return;
            using (var writer = new FastBufferWriter(16, Unity.Collections.Allocator.Temp)) {
                writer.WriteValueSafe(field.State == WorldResourceState.Unclaimed); writer.WriteValueSafe(field.Generation);
                game.Network.CustomMessagingManager.SendNamedMessageToAll("s1-field", writer, NetworkDelivery.ReliableSequenced);
            }
        }
        void BroadcastMutant()
        {
            if (game.Network.ConnectedClients.Count == 0) return;
            using (var writer = new FastBufferWriter(20, Unity.Collections.Allocator.Temp)) {
                writer.WriteValueSafe(mutantPosition); writer.WriteValueSafe(mutantHealth); writer.WriteValueSafe(Time.time < nextAttack - .7f);
                game.Network.CustomMessagingManager.SendNamedMessageToAll("s1-mutant", writer, NetworkDelivery.UnreliableSequenced);
            }
        }
        async void Close(ulong client, Session s)
        {
            if(s.Closing)return;var closingJob=s.SurvivalJob;s.Closing=true;s.Authority?.Revoke();s.Pending=null;s.SurvivalJob=null;
            if(s.Player!=null&&s.State!=null){s.Detached=true;s.VulnerableUntil=Time.realtimeSinceStartupAsDouble+120;}
            if(s.Player!=null){s.Player.Avatar.DetachServerBody();var networkObject=s.Player.GetComponent<NetworkObject>();networkObject.DontDestroyWithOwner=true;if(networkObject.IsSpawned)networkObject.RemoveOwnership();}
            while((s.Busy||HasQueuedCombat(s))&&!lifetime.IsCancellationRequested)await Task.Delay(25);
            if(s.State!=null&&!lifetime.IsCancellationRequested){
                if(s.State.Craft!=null||closingJob!=null)await CancelSurvivalJob(s,closingJob);
                await SavePose(client,s);
            }
            if(game.Network.IsServer&&game.Network.ConnectedClients.ContainsKey(client))game.Network.DisconnectClient(client);
            pendingStopAcknowledgements.Add(s);
            await AcknowledgeStopped(s);
            heldAccounts.Remove(s.Character);
            if(s.Player!=null&&s.State!=null){s.Detached=true;}
            else sessions.Remove(client);
        }
        async Task AcknowledgeStopped(Session s)
        {
            if (s.StopAckSending || !pendingStopAcknowledgements.Contains(s)) return;
            s.StopAckSending = true;
            s.NextStopAck = Time.realtimeSinceStartupAsDouble + 2;
            try
            {
                await Call("stopped", s);
                pendingStopAcknowledgements.Remove(s);
            }
            catch (LeaseRejected rejected)
            {
                // Прежний ticket не может остановить уже заменившее его поколение.
                if (rejected.StatusCode == 401) pendingStopAcknowledgements.Remove(s);
            }
            catch (HttpRequestException) { }
            catch (TaskCanceledException) { }
            catch (Exception) { Debug.LogWarning("S1_STOP_ACK_RETRY_PENDING"); }
            finally { s.StopAckSending = false; }
        }
        bool WantsToQuit()
        {
            if (quitAllowed) return true;
            if (!stopping) _ = Shutdown();
            return false;
        }
        async Task Shutdown()
        {
            stopping = true;
            foreach (Session s in sessions.Values) { s.Authority?.Revoke(); if (s.Player != null) s.Player.Avatar.StopServerSimulation(); }
            double drainUntil=Time.realtimeSinceStartupAsDouble+15;
            while(combatHits.Count>0 && Time.realtimeSinceStartupAsDouble<drainUntil){StepCombatDamage();await Task.Delay(25);}
            if(combatHits.Count>0||CombatPersistenceFailed){Debug.LogError("S2_STOP_COMBAT_UNSAVED");return;}
            foreach (Session s in new List<Session>(sessions.Values)) {
                double began = Time.realtimeSinceStartupAsDouble;
                while (s.Busy && Time.realtimeSinceStartupAsDouble - began < 10) await Task.Delay(25);
                if (s.Busy) { Debug.LogError("S1_SHUTDOWN_PENDING_COMMIT"); return; }
                if (s.Player != null && s.State != null && !await SavePose(s.Player.OwnerClientId, s)) { Debug.LogError("S2_STOP_SAVE_FAILED"); return; }
                try { await Call("stopped", s); } catch (Exception) { Debug.LogWarning("S1_STOP_ACK_PENDING_LEASE"); }
            }
            try { await FlushStocks(); } catch(Exception exception) { Debug.LogError("S2_STOCK_STOP_SAVE_FAILED " + exception.GetType().Name); }
            if (game.Network.IsListening) game.Network.Shutdown();
            Debug.Log("S1_METRICS " + game.Metrics.CaptureJson());
            Debug.Log("S1_SERVER_STOPPED");
            quitAllowed = true; Application.Quit();
        }
        void OnDestroy()
        {
            stopping = true;
            foreach (Session s in sessions.Values) { s.Authority?.Revoke(); if (s.Player != null) s.Player.Avatar.StopServerSimulation(); }
            Application.wantsToQuit -= WantsToQuit;
            lifetime.Cancel(); http.Dispose(); lifetime.Dispose();
        }
    }
}
