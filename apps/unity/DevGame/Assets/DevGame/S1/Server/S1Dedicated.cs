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
            public S3AcknowledgedState Acknowledged;
            public long Version;
            public S1Player Player;
            public AuthorityWindow Authority;
            public bool Busy, Renewing, Closing, Detached, Freezing, StopAckSending;
            public double NextStopAck;
            public double VulnerableUntil, NlrEnteredAt=-1, NextNlrCheck;
            public S5NlrWarning NlrDurableWarning;
            public long NlrDurableVersion;
            public bool NlrWarningLoaded;
            public long NlrWarningStartedUnixSeconds;
            public Vector3 NlrWarningPosition;
            public Guid[] NlrWarningZoneIds=Array.Empty<Guid>();
            public bool Detector;
            public double DetectorChargedAt, CapturedAt;
            public PendingAction Pending;
            public S2ActionJob SurvivalJob;
            public ulong ExternalDamageRevision;
            public double LastSimulation, NextSimulationSave, NextIntent, NextS3Message, RadioTransmitUntil, NextRadioHint, WorkbenchWindowUntil;
            public double S3PlayedAnchor;
            public int S4HistoryOffset,S4ScheduleOffset,S4RewardsOffset,S4AllianceOffset;
            public string S4SelectedBattle="",S4AllianceQuery="";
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
            public Guid Weapon;
            public string WeaponStamp;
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
        sealed class Round { public Vector3 Position, Velocity; public float Age; public double PlayerRewindSeconds; public readonly Dictionary<Collider,S5RewoundPlayerHit> PlayerHitPoses=new Dictionary<Collider,S5RewoundPlayerHit>(); public Guid Operation, Shooter, ShooterBody; public bool ShooterProtectedAtAttack; public double BlockedAt, StreamingBlockedAt; public Guid CollisionPin; public string Space; public S3WeaponProfile Profile; }
        readonly List<Round> rounds = new List<Round>(64);
        readonly S5ProjectileBudget projectileBudget = new S5ProjectileBudget();
        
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
                InitializeS4WorldLifecycle();
                if(S4WorldEnabled)PrepareS4WorldPropContent();
                PrepareS4WorldServices();
                field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token);
                await RecoverS4DurableWorldFrameBeforeRestore();
                await RestoreSurvivalWorld();
                if(!S4WorldEnabled)await RestoreCombatWorld();
                await RestoreS3World();
                if (field == null) field = await store.EnsureResourceAsync(worldId, FieldKey, lifetime.Token);
                if(S4WorldEnabled)
                    await (game.GetComponent<S4PopulationContent>()??throw new InvalidDataException("S4_POPULATION_CONTENT_REQUIRED"))
                        .PrepareNavigationAsync(S4Content,DevGame.S1.Zone.ZonePopulationProfiles.Create(),lifetime.Token);
                PrepareS4PopulationContent();
                await RestoreS4WorldHost();
                await RestoreS4PopulationHost();
                if (stopping) return;
                // NGO also auto-spawns registered prefabs instantiated during restore.
                // Keep restored hulls out of that synchronous sweep; the normal interest
                // publisher must prepare every object before its first Spawn.
                var coldVehicles=SuspendS4VehiclesForNetworkStart();
                try
                {
                    if (!game.Network.StartServer()) throw new InvalidOperationException("S1_SERVER_START_FAILED");
                    ActivateS4WorldInterest();
                }
                finally { ResumeS4VehiclesAfterNetworkStart(coldVehicles); }
                ActivateS4Vehicles();
                ActivateS4PopulationHost();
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
            string code=value.Substring(0,length);return code.StartsWith("S1_",StringComparison.Ordinal)||code.StartsWith("S2_",StringComparison.Ordinal)||code.StartsWith("S3_",StringComparison.Ordinal)||code.StartsWith("S4_",StringComparison.Ordinal)?code:error.GetType().Name;
        }
        static string Required(string key) => Environment.GetEnvironmentVariable(key) ?? throw new InvalidOperationException(key + "_REQUIRED");
        void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved = false; response.CreatePlayerObject = false; response.Reason = "S1_ADMISSION_REJECTED";
            if(s4VehicleBooting||!s4VehiclesActivated||S4WorldCaptureRequested||s4FrameQuarantined)return;
            if (pendingStopAcknowledgements.Count >= MaximumPendingStopAcknowledgements)
            {
                response.Reason = "Сервер временно занят. Повторите вход позже.";
                return;
            }
            if (stopping || (!S4WorldEnabled && sessions.Values.Count(s=>!s.Closing) >= 50) || request.Payload == null || request.Payload.Length > 4096) return;
            try
            {
                var ticket = JObject.Parse(Encoding.UTF8.GetString(request.Payload));
                string account = (string)ticket["account_id"];
                if ((string)ticket["server_id"] != serverId || (string)ticket["profile_version"] != S1Game.Version ||
                    !Guid.TryParse(account, out Guid id) || !Guid.TryParse((string)ticket["session_id"], out _) ||
                    (long?)ticket["generation"] <= 0 || string.IsNullOrEmpty((string)ticket["ticket"]) ||
                    !CanAdmitS4Body(id)) return;
                if(!heldAccounts.Add(id))return;
                ticket.Remove("profile_version"); ticket.Remove("expires_at");
                response.Pending = true;
                _ = AdmitAfterBodyWrite(request.ClientNetworkId,id,ticket,response);
            }
            catch (Exception) { response.Reason = "S1_ADMISSION_INVALID"; }
        }
        bool BodyWritePending(Guid id)=>stockActorLocks.Contains(id)||sessions.Values.Any(s=>s.Character==id&&
            (s.State==null||s.Busy||s.Freezing||HasQueuedCombat(s)));
        // A reserved account has no placeholder until the previous immutable write drains.
        // Background writers yield this account; admission never clears their locks or changes data.
        bool BodyAdmissionReserved(Guid id)=>heldAccounts.Contains(id)&&!sessions.Values.Any(s=>s.Character==id&&!s.Closing);
        async Task AdmitAfterBodyWrite(ulong client,Guid id,JObject ticket,NetworkManager.ConnectionApprovalResponse response)
        {
            bool registered=false;
            try
            {
                double until=Time.realtimeSinceStartupAsDouble+5;
                while(S4WorldEnabled&&BodyWritePending(id))
                {
                    if(stopping||s3AcknowledgementQuarantined||s4FrameQuarantined||Time.realtimeSinceStartupAsDouble>=until)
                    {response.Reason="Сервер завершает действие персонажа. Повторите вход позже.";return;}
                    await Task.Delay(25,lifetime.Token);
                }
                if(stopping||s3AcknowledgementQuarantined||s4FrameQuarantined||!CanAdmitS4Body(id))return;
                int slot=Enumerable.Range(0,S4SpawnSlotLimit).Where(n=>!sessions.Values.Any(v=>v.SpawnSlot==n)).DefaultIfEmpty(-1).First();
                if(slot<0){response.Reason="S2_BODY_CAPACITY";return;}
                var session=new Session{Ticket=ticket,Character=id,Busy=true,SpawnSlot=slot};
                sessions.Add(client,session);registered=true;
                await Admit(client,session,response);
            }
            catch(OperationCanceledException){response.Reason="S1_ADMISSION_REJECTED";}
            catch(Exception){response.Reason="S1_ADMISSION_INVALID";}
            finally{if(!registered){heldAccounts.Remove(id);response.Pending=false;}}
        }
        async Task Admit(ulong client, Session session, NetworkManager.ConnectionApprovalResponse response)
        {
            string nlrDenial=null;
            try
            {
                RequireS4InitialOwnerAdmission(session);
                while(stockActorLocks.Contains(session.Character)){if(stopping)throw new OperationCanceledException();await Task.Delay(25,lifetime.Token);}
                var ban=await store.ReadEntityAsync(worldId,S1InventoryCatalog.DeterministicId(session.Character,"s2-nlr-ban"),lifetime.Token);
                if(ban!=null&&!ban.Tombstone&&ban.ExpiresAt>DateTimeOffset.UtcNow){
                    nlrDenial="Нарушение NLR: вход в этот мир закрыт до "+ban.ExpiresAt.Value.ToUniversalTime().ToString("dd.MM.yyyy HH:mm 'UTC'",System.Globalization.CultureInfo.InvariantCulture)+". Другие миры доступны.";
                    throw new InvalidOperationException("S2_WORLD_BANNED");
                }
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
                    Vector3 spawn = S4WorldEnabled ? await ChooseS4InitialArrival(client,session) : new Vector3(-4+2*(session.SpawnSlot%5),game.spawnA.position.y,-2-2*(session.SpawnSlot/5));
                    session.State = ExpeditionState.Create(session.Character, spawn.x, S4WorldEnabled ? spawn.y : spawn.y + .15f, spawn.z);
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
                await RestoreNlrWarning(session,false);
                await WaitS4DurableFrameAdmission();
                await EnsureS4FirstWorldForAdmission(session);
                await EnsureS4PopulationForAdmission(session);
                if (session.Closing || !session.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || stopping) throw new InvalidOperationException("ADMISSION_EXPIRED");
                session.LastSimulation = Time.realtimeSinceStartupAsDouble;
                session.S3PlayedAnchor=Time.realtimeSinceStartupAsDouble;
                RememberS3Identity(session.State);
                session.NextRenew = Time.realtimeSinceStartupAsDouble + 5;
                session.NextSave = Time.realtimeSinceStartupAsDouble + 2;
                session.Busy = false; response.Approved = true; response.Pending = false;
            }
            catch (Exception) { if(nlrDenial!=null)response.Reason=nlrDenial; response.Pending = false; response.Approved = false; session.Busy = false; Close(client, session); }
        }
        void Connected(ulong client)
        {
            if(s4FramePending){_ = ConnectAfterS4DurableFrame(client);return;}
            if (!sessions.TryGetValue(client, out Session session) || session.Closing || session.State == null) return;
            if(S4WorldEnabled){BeginS4PlayerConnection(client,session);return;}
            PublishConnectedPlayer(client,session);
        }
        void PublishConnectedPlayer(ulong client,Session session)
        {
            var obj = session.Player!=null?session.Player.gameObject:Instantiate(game.playerPrefab);
            var networkObject=obj.GetComponent<NetworkObject>();
            if(networkObject.IsSpawned){networkObject.Despawn(false);ForgetS4Despawn(networkObject);}
            networkObject.DontDestroyWithOwner=true;
            var avatar = obj.GetComponent<PrototypeAvatar>();
            avatar.Streaming = S4WorldEnabled ? S4StreamingFor(session) : game; avatar.Authority = session.Authority;
            avatar.ExtendedLocomotion=true;avatar.ServerTrySpendStamina=amount=>SpendMovementStamina(session,amount);
            if(S4WorldEnabled)S4Content.PhysicsSpaces.BindActor(obj,S4CharacterSpace(session.Character),true);
            avatar.InitializeServerBeforeSpawn(game.Network, new Vector3(session.State.X, session.State.Y, session.State.Z), 180, session.State.Vitals.Life==S2LifeState.Dead?0:session.State.Health);
            session.Player = obj.GetComponent<S1Player>(); session.Player.Game = game;
            S4NetworkInterest.Publication publication=S4WorldEnabled?s4Interest.PrepareSpawn(networkObject):null;
            try { networkObject.SpawnAsPlayerObject(client,true);if(S4WorldEnabled)CompleteS4AvatarSpawn(client,session,publication); }
            catch { if(networkObject.IsSpawned){networkObject.Despawn(false);ForgetS4Despawn(networkObject);}else if(S4WorldEnabled)s4Interest.AbortUnspawned(publication);throw; }
            session.Player.InteractionClient.Value=client;
            session.Player.S3ControlBlocked.Value=S3Auction.RequiresStorageWarningBeforeControl(s3Realm.Auction,session.Character,DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            session.Player.ArrivalSelectionAllowed.Value=session.State.Vitals.Life!=S2LifeState.Dead&&!arrivalChosenThisRun.Contains(session.Character);
            session.Player.Project(session.State, S4WorldEnabled ? "Осмотритесь. Услуги доступны в поселениях." : session.State.Quest == 2 ? "Вылазка завершена. Результат восстановлен." :
                session.State.ArtifactId != Guid.Empty ? "Артефакт в контейнере. Возвращайтесь к торговцу." :
                session.State.Quest == 1 ? "Продолжите поиск у насосной." : "Застава. Подойдите к торговцу и нажмите E.");
            _ = PublishSnapshot(session); _ = DeliverOffline(session); BroadcastField();
            communication?.SyncGroupChannels(client);
            SendS3(session,ProjectS3(session,Guid.Empty,S3TimingPart.ProjectionAdmission));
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
                    ["capacity"] = S4AdmissionLimit, ["profile_version"] = S1Game.Version, ["protocol_version"] = "s1-v1" };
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
            WatchS4DurableWorldFrame();
            if(game==null||!game.Network.IsServer||stopping)return;
            long began=System.Diagnostics.Stopwatch.GetTimestamp();
            try{SimulateWorldFrame();}
            finally{MeasureWorldFrame(began);}
        }
        void SimulateWorldFrame()
        {
            if (game == null || !game.Network.IsServer || stopping) return;
            RequestS4FrameCut(Time.realtimeSinceStartupAsDouble);
            UpdateS4PhysicsTargets();
            if(!S4WorldCaptureRequested){SampleS4TerritoryBoundary();StepS4VehicleRuntime();RefreshS4WorldLifecycle();}
            double now = Time.realtimeSinceStartupAsDouble;
            foreach (Session closed in new List<Session>(pendingStopAcknowledgements))
                if (!closed.StopAckSending && now >= closed.NextStopAck) _ = AcknowledgeStopped(closed);
            StepCombatDamage();
            if (CombatPersistenceFailed) { Debug.LogError("S2_COMBAT_PERSISTENCE_FAILED"); _ = Shutdown(); return; }
            if (game.Network.IsServer && !s4FrameQuarantined && !heartbeating && now >= nextHeartbeat) { nextHeartbeat = now + 5; _ = Heartbeat(); }
            foreach (var pair in new List<KeyValuePair<ulong, Session>>(sessions))
            {
                Session s = pair.Value;
                // A disconnected body remains subject to its persisted ten-second deadline.
                if (s.Detached && s.Closing && !S4WorldCaptureRequested && !s.Busy && !HasQueuedCombat(s) && s.Player!=null && now>=s.NextNlrCheck)
                { s.NextNlrCheck=now+.2; CheckNlr(s,now); if(s.Busy)continue; }
                if (s.Closing || s.Authority == null) continue;
                if(!S4WorldCaptureRequested&&!s.Busy&&!HasQueuedCombat(s)&&s.Player!=null&&now>=s.NextNlrCheck){s.NextNlrCheck=now+.2;CheckNlr(s,now);if(s.Busy)continue;}
                if (!s.Authority.IsActive(now)) { Close(pair.Key, s); continue; }
                if (s.Pending != null && s.Player != null) {
                    var pending = s.Pending;
                    if (Vector3.Distance(s.Player.transform.position, pending.Position) > .15f || s.ExternalDamageRevision != pending.ExternalDamageRevision || s.State.Vitals.Life != S2LifeState.Conscious || s.State.Vitals.Sleeping || !WeaponPendingValid(s,pending) ||
                        (pending.Action == ExpeditionAction.SearchStash && Vector3.Distance(s.Player.transform.position, game.stash.position) > 3)) {
                        CancelExpeditionPending(s,"Действие прервано");
                    } else if (!S4WorldCaptureRequested && !s.Busy && !HasQueuedCombat(s) && now >= pending.Due) {
                        s.Pending = null;s.Player.ActionEnds.Value=0;s.Player.WeaponAction.Value=-1; _ = Execute(s, pending.Operation, pending.Action, pending.Aim,pending.Weapon,pending.WeaponStamp,
                            expectedPose:pending.Action==ExpeditionAction.ClearWeaponMalfunction?(Vector3?)pending.Position:null,
                            expectedDamageRevision:pending.Action==ExpeditionAction.ClearWeaponMalfunction?(ulong?)pending.ExternalDamageRevision:null);
                    }
                }
                if (!s.Publishing && now >= s.NextSnapshot && s.State != null) { s.NextSnapshot = now + 5; _ = PublishSnapshot(s); }
                if (!s.Renewing && now >= s.NextRenew) { s.NextRenew = now + 5; _ = Renew(pair.Key, s); }
                if (!S4WorldCaptureRequested && !s.Busy && !HasQueuedCombat(s) && s.Player != null && s.Player.Avatar.Ready.Value && now >= s.NextSave)
                { s.NextSave = now + 2; _ = SavePose(pair.Key, s); }
            }
            if (File.Exists(Path.Combine(Path.GetTempPath(), "devgame-s1.stop"))) { _ = Shutdown(); return; }
            long timingStep=S3TimingBegin();if(!S4WorldCaptureRequested)StepSurvival();S3TimingEnd(S3TimingPart.Survival,timingStep);
            StepS4WorldHost();
            if(!S4WorldCaptureRequested){StepS4PopulationHost();timingStep=S3TimingBegin();StepS3();S3TimingEnd(S3TimingPart.StepS3,timingStep);SyncS5PlayerQueries();StepProjectiles();}
            if(!S4WorldEnabled)StepMutant(); // S4 использует PopulationHost; legacy actor не симулируется.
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
            if (s.Detector&&!S4WorldEnabled) state.ConsumeDetectorCharge((float)Math.Max(0, s.CapturedAt - s.DetectorChargedAt));
        }
        async Task<bool> SavePose(ulong client, Session s)
        {
            // Подтверждённое state/version нельзя сохранить поверх старой физической позиции после failed publication.
            if(s3AcknowledgementQuarantined)return false;
            long timingPose=S3TimingBegin();s.Busy = true;
            try {
                var next = s.State.Copy(); Capture(s, next);
                if (!s.SimulationDirty && next.X == s.State.X && next.Y == s.State.Y && next.Z == s.State.Z && next.Health == s.State.Health && next.DetectorChargeSeconds == s.State.DetectorChargeSeconds) return true;
                var result = await CommitCharacterDurableAsync(new CharacterCommit(worldId, s.Character, Guid.NewGuid(), s.Version,
                    ExpeditionState.Format, next.Encode(), Array.Empty<byte>()), lifetime.Token);
                if(s3AcknowledgementQuarantined)return false; // In-flight store request уже был отправлен; старую physical projection не публикуем.
                s.State = next; s.Version = result.Version; s.NextSnapshot = 0; s.SimulationDirty = false;
                s.DetectorChargedAt = s.CapturedAt;
                if (next.DetectorChargeSeconds <= 0) s.Detector = false;
                if (s.Player != null) { s.Player.DetectorActive.Value = s.Detector; s.Player.Project(next, s.Player.Message.Value.ToString()); }
                return true;
            }
            catch (Exception) { Close(client, s); return false; }
            finally { if(!s3AcknowledgementQuarantined)s.Busy = false;S3TimingEnd(S3TimingPart.PoseSave,timingPose); }
        }
        public void Intent(S1Player player, string operation, int action, Vector3 aim)
        {
            if (stopping || !sessions.TryGetValue(player.OwnerClientId,out Session s) || !ReferenceEquals(s.Player,player) ||
                s.State==null || S4WorldCaptureRequested || s.Busy || HasQueuedCombat(s) || s.Closing || s.Authority==null ||
                !s.Authority.IsActive(Time.realtimeSinceStartupAsDouble) || !Guid.TryParse(operation,out Guid id) || id==Guid.Empty ||
                !Enum.IsDefined(typeof(ExpeditionAction),action) || float.IsNaN(aim.sqrMagnitude) || float.IsInfinity(aim.sqrMagnitude))return;
            var kind=(ExpeditionAction)action;
            S3QaWeaponFault.Intent(worldId,s.Character,id,kind,aim);
            var pendingAtEntry=s.Pending;
            // Retry активного pending не должен пересекать await: movement cancellation остаётся окончательной.
            if(pendingAtEntry!=null&&pendingAtEntry.Operation==id){
                if(!SamePendingIntent(pendingAtEntry,kind,aim)){Say(s,"S1_OPERATION_PAYLOAD_CHANGED");AckWeapon(s,id,true);}return;
            }
            if(S4WorldEnabled&&kind==ExpeditionAction.ToggleDetector){Say(s,"Воспользуйтесь действиями Зоны");AckWeapon(s,id,true);return;}
            // Поза и переключение S2 не являются этим durable Expedition intent.
            if(kind==ExpeditionAction.AimWeapon||kind==ExpeditionAction.LowerWeapon||kind==ExpeditionAction.ToggleDetector){
                if(s.State.Vitals.Life!=S2LifeState.Conscious||s.State.Vitals.Sleeping||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value){AckWeapon(s,id,true);return;}
                if(kind!=ExpeditionAction.ToggleDetector){
                    if(kind==ExpeditionAction.AimWeapon&&aim!=Vector3.zero&&!S5FirearmMotion.TryPitch(aim,player.Avatar.Yaw.Value,out _))return;
                    player.WeaponAiming.Value=kind==ExpeditionAction.AimWeapon&&(s.State.HeldFirearm?.Template==S1ItemTemplate.M700||s.State.HeldFirearm?.Template==S1ItemTemplate.P9||s.State.HeldFirearm?.Template==S1ItemTemplate.S9)&&s.State.HeldFirearm.H>0&&s.Pending==null;
                    if(aim!=Vector3.zero)player.ProjectFirearmLook(aim,game.Network.ServerTime.Time);
                    return;
                }
                if(s.Pending!=null)CancelExpeditionPending(s,"Действие прервано");
                SurvivalIntent(player,operation,(int)S2Action.Hands,(s.Detector?s.State.RifleId:s.State.DetectorId).ToString("D"),0,0);return;
            }
            double receivedAt=Time.realtimeSinceStartupAsDouble;
            ulong serverRtt=kind==ExpeditionAction.Fire?game.Network.NetworkConfig.NetworkTransport.GetCurrentRtt(player.OwnerClientId):0;
            _ = ResolveExpeditionIntent(s,player,player.OwnerClientId,s.Authority,id,kind,aim,pendingAtEntry,receivedAt,serverRtt);
        }
        static bool SamePendingIntent(PendingAction pending,ExpeditionAction kind,Vector3 aim)
        {return pending.Action==kind&&pending.Aim.x==aim.x&&pending.Aim.y==aim.y&&pending.Aim.z==aim.z;}
        bool IntentSessionActive(Session s,S1Player player,ulong client,AuthorityWindow authority)
        {
            return !stopping && player!=null && !s.Closing && s.State!=null &&
                sessions.TryGetValue(client,out var current) && ReferenceEquals(current,s) && ReferenceEquals(s.Player,player) &&
                player.OwnerClientId==client && ReferenceEquals(s.Authority,authority) && authority!=null && authority.IsActive(Time.realtimeSinceStartupAsDouble);
        }
        async Task ResolveExpeditionIntent(Session s,S1Player player,ulong client,AuthorityWindow authority,Guid id,ExpeditionAction kind,Vector3 aim,PendingAction pendingAtEntry,double fireReceivedAt,ulong fireRttMilliseconds)
        {
            // До первого await захватываем Busy: lookup не открывает гонку с новой мутацией/сменой сессии.
            s.Busy=true;bool busyTransferred=false;
            try{
                var old=await store.LoadOperationAsync(worldId,id,lifetime.Token);
                if(!IntentSessionActive(s,player,client,authority))return;
                if(old!=null){
                    if(old.CharacterId!=s.Character)throw new InvalidOperationException("S1_OPERATION_OWNER");
                    string prior=ReadReceipt(old.Result,kind,aim);
                    player.Project(s.State,prior);AckWeapon(s,id,false);return;
                }
                if(s.State.Vitals.Life!=S2LifeState.Conscious||s.State.Vitals.Sleeping||player.ArrivalSelectionAllowed.Value||player.S3ControlBlocked.Value){AckWeapon(s,id,true);return;}
                if(s.State.HeldFirearm?.Template==S1ItemTemplate.M700&&(kind==ExpeditionAction.ReloadMagazine||kind==ExpeditionAction.LoadSpareRound)){Say(s,"M700 снаряжается по одному патрону при открытом затворе");AckWeapon(s,id,true);return;}
                if(s.SurvivalJob!=null){var cancelled=s.SurvivalJob;s.SurvivalJob=null;busyTransferred=true;_ = CancelSurvivalJob(s,cancelled);return;}
                if (kind == ExpeditionAction.Fire && (s.State.HeldFirearmId == Guid.Empty)) { player.Message.Value = new FixedString512Bytes("Возьмите огнестрельное оружие в руки");AckWeapon(s,id,true); return; }
                if (kind == ExpeditionAction.Fire && s.Detector) { player.Message.Value = new FixedString512Bytes("Уберите детектор: оружие требует обе руки");AckWeapon(s,id,true); return; }
                if (kind == ExpeditionAction.RecoverArtifact && !s.Detector) { player.Message.Value = new FixedString512Bytes("Возьмите работающий детектор в руки"); return; }
                if(pendingAtEntry!=null&&kind!=ExpeditionAction.Fire)return;
                if (s.Pending != null) {
                    if(s.Pending.Operation==id){if(!SamePendingIntent(s.Pending,kind,aim)){Say(s,"S1_OPERATION_PAYLOAD_CHANGED");AckWeapon(s,id,true);}return;}
                    if (kind == ExpeditionAction.Fire) CancelExpeditionPending(s,"Действие прервано выстрелом");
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
                    float.IsNaN(aim.sqrMagnitude) || float.IsInfinity(aim.sqrMagnitude)){AckWeapon(s,id,true);return;}
                if (kind == ExpeditionAction.Fire) {
                    if (Time.realtimeSinceStartupAsDouble < s.NextFire || aim.sqrMagnitude < .9f || aim.sqrMagnitude > 1.1f ||
                        Vector3.Dot(Quaternion.Euler(0, player.Avatar.Yaw.Value, 0) * Vector3.forward, new Vector3(aim.x, 0, aim.z).normalized) < .5f){AckWeapon(s,id,true);return;}
                    if (S5WeaponGeometry.Blocked(S4ActorPhysics(s),player.Avatar.ServerEyePosition,Muzzle(player,aim),player.transform)) {
                        player.Message.Value = new FixedString512Bytes("Опустите ствол: перед оружием препятствие");AckWeapon(s,id,true); return;
                    }
                    s.NextFire = Time.realtimeSinceStartupAsDouble + S3WeaponCatalog.FireIntervalSeconds(s.State.HeldFirearm.Template) * Math.Min(2,s.State.Vitals.ArmStabilityMultiplier());
                }
                if(kind==ExpeditionAction.ReloadMagazine&&(s.State.HeldFirearm==null||!S3WeaponCatalog.IsSelfLoading(s.State.HeldFirearm.Template))){AckWeapon(s,id,true);Say(s,"Возьмите исправное самозарядное оружие в руки");return;}
                if(kind==ExpeditionAction.ClearWeaponMalfunction&&s.State.HeldFirearm?.BoltState!=S3BoltState.Jammed){Say(s,"В оружии нет задержки");AckWeapon(s,id,true);return;}
                double duration = kind==ExpeditionAction.ClearWeaponMalfunction?S3WeaponCatalog.MalfunctionClearSeconds:S3WeaponRules.IsM700Action(kind)?(kind==ExpeditionAction.LoadFixedRound?S3WeaponCatalog.LoadRoundSeconds:S3WeaponCatalog.BoltSeconds):kind == ExpeditionAction.SearchStash ? 5 : kind == ExpeditionAction.ReloadMagazine ? 3 : kind == ExpeditionAction.LoadSpareRound ? .8 : 0;
                if (duration > 0) {
                    if (s.Detector) { player.Message.Value = new FixedString512Bytes("Сначала уберите детектор");AckWeapon(s,id,true); return; }
                    if(S3WeaponRules.IsM700Action(kind)&&(s.State.HeldFirearm==null||!S3WeaponCatalog.IsFirearm(s.State.HeldFirearm.Template)||s.State.HeldFirearm.H<=0||kind==ExpeditionAction.LoadFixedRound&&s.State.HeldFirearm.Template!=S1ItemTemplate.M700)){AckWeapon(s,id,true);Say(s,"Возьмите совместимое исправное оружие в руки");return;}
                    player.WeaponAiming.Value=false;
                    s.Pending = new PendingAction { Operation = id, Action = kind, Position = player.transform.position, ExternalDamageRevision = s.ExternalDamageRevision,
                        Aim = aim, Due = Time.realtimeSinceStartupAsDouble + duration,Weapon=(S3WeaponRules.IsM700Action(kind)||kind==ExpeditionAction.ReloadMagazine)?s.State.HeldFirearmId:Guid.Empty,WeaponStamp=(S3WeaponRules.IsM700Action(kind)||kind==ExpeditionAction.ReloadMagazine)?s.State.S3ExportTree(s.State.HeldFirearmId).Stamp():null };
                    player.ActionDuration.Value=(float)duration;player.ActionEnds.Value=(float)(game.Network.ServerTime.Time+duration);player.WeaponAction.Value=S3WeaponRules.IsM700Action(kind)||kind==ExpeditionAction.ReloadMagazine?(int)kind:-1;
                    player.Message.Value = new FixedString512Bytes(kind==ExpeditionAction.ClearWeaponMalfunction?"Устранение задержки: 2,5 с…":S3WeaponRules.IsM700Action(kind)?(kind==ExpeditionAction.LoadFixedRound?"Снаряжение .308: 1,9 с…":"Затвор: 1,9 с…"):kind == ExpeditionAction.SearchStash ? "Обыск: 5 с…" : kind == ExpeditionAction.ReloadMagazine ? "Смена магазина: 3 с…" : "Снаряжение патрона: 0,8 с…");
                    return;
                }
                busyTransferred=true;_ = Execute(s,id,kind,aim,receiptChecked:true,fireReceivedAt:fireReceivedAt,fireRttMilliseconds:fireRttMilliseconds);
            }
            catch(InvalidOperationException exception){if(IntentSessionActive(s,player,client,authority)){Say(s,exception.Message);AckWeapon(s,id,true);}}
            catch(Exception){Close(client,s);}
            finally{if(!busyTransferred)s.Busy=false;}
        }
        async Task Execute(Session s, Guid operation, ExpeditionAction action, Vector3 aim,Guid expectedWeapon=default,string expectedStamp=null,bool receiptChecked=false,Vector3? expectedPose=null,ulong? expectedDamageRevision=null,double fireReceivedAt=double.NaN,ulong fireRttMilliseconds=0)
        {
            s.Busy = true;
            var requestPlayer=s.Player;var requestAuthority=s.Authority;
            ulong requestClient=requestPlayer==null?ulong.MaxValue:requestPlayer.OwnerClientId;
            S5ProjectileBudget.Reservation projectileReservation=null;
            try
            {
                if(!IntentSessionActive(s,requestPlayer,requestClient,requestAuthority))return;
                if(!receiptChecked){
                    PersistedOperation old=await store.LoadOperationAsync(worldId,operation,lifetime.Token);
                    if(!IntentSessionActive(s,requestPlayer,requestClient,requestAuthority))return;
                    if(old!=null){
                        if(old.CharacterId!=s.Character)throw new InvalidOperationException("S1_OPERATION_OWNER");
                        string prior=ReadReceipt(old.Result,action,aim);
                        requestPlayer.Project(s.State,prior);AckWeapon(s,operation,false);return;
                    }
                }
                if(S4WorldEnabled&&(action==ExpeditionAction.RecoverArtifact||action==ExpeditionAction.CompleteQuest||action==ExpeditionAction.ToggleDetector))
                    throw new InvalidOperationException("Используйте действия Зоны: добытый UID продаётся/сдаётся обычным путём без перезапуска поля");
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
                if(expectedWeapon!=Guid.Empty&&(current.HandsId!=expectedWeapon||!current.Items.Any(i=>i.Id==expectedWeapon)||current.S3ExportTree(expectedWeapon).Stamp()!=expectedStamp))throw new InvalidOperationException("Оружие изменилось; действие прервано");
                string message;
                ExpeditionState next;
                bool projectile=action==ExpeditionAction.Fire;
                if(action==ExpeditionAction.Fire){
                    next=S3WeaponRules.ProposeFire(current,operation,DrawS5WeaponMalfunctionSample(),out projectile);
                    if(ForceS5WeaponMalfunction(s,operation)){next=S3WeaponRules.ProposeFailureToFire(current,operation);projectile=false;}
                    message=projectile?S3WeaponRules.Message(action):"Задержка оружия";
                }
                else if(S3WeaponRules.IsM700Action(action)){next=S3WeaponRules.Propose(current,action,operation);message=S3WeaponRules.Message(action);}
                else next=ExpeditionRules.Propose(current, action, out message, sourceItem);
                S3WeaponProfile shotProfile=action==ExpeditionAction.Fire?S3WeaponCatalog.Profile(current.HeldFirearm.Template):null;
                if (projectile) { next = S2Rules.ProposeWeaponWear(next, next.HeldFirearmId); MarkS3Combat(next,DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
                Vector3 shotOrigin = action == ExpeditionAction.Fire ? Muzzle(requestPlayer,aim,shotProfile) : Vector3.zero;
                Vector3 shotAim=aim;uint shotSequence=0;bool shotProtected=false;
                if(projectile){
                    shotSequence=unchecked(requestPlayer.Shots.Value+1u);
                    float instability=(.1f+Math.Max(0,current.Vitals.ArmStabilityMultiplier()-1))*current.WeaponInstabilityMultiplier;
                    shotAim=Quaternion.AngleAxis(Mathf.Sin(shotSequence*2.399f)*.3f*instability,Vector3.up)*aim;
                    shotProtected=S4PlayerProtected(requestPlayer.transform.position,S4CharacterSpace(s.Character));
                }
                if (action == ExpeditionAction.Fire && S4PhysicsQuery.Linecast(S4ActorPhysics(s),s.Player.Avatar.ServerEyePosition-Vector3.up*.205f,shotOrigin,out _,Physics.DefaultRaycastLayers))
                    throw new InvalidOperationException("Опустите ствол: перед оружием препятствие");
                // Reserve before the durable Fire mutation; concurrent commits count as occupied.
                // Replay and failure-to-fire paths never consume a projectile slot.
                if(projectile){
                    projectileReservation=projectileBudget.TryReserve(rounds.Count);
                    if(projectileReservation==null)throw new InvalidOperationException("Сервер занят обработкой выстрелов; патрон не израсходован");
                }
                var events=new List<S3AuthoritativeEvent>();
                if(action==ExpeditionAction.RecoverArtifact||action==ExpeditionAction.SearchStash){
                    var item=next.Items.First(i=>!current.Items.Any(oldItem=>oldItem.Id==i.Id));
                    next.AwardGeneralXp(5);next.AddSkillXp(action==ExpeditionAction.RecoverArtifact?S3Skill.ArtifactSearch:S3Skill.Gathering,5);
                    var evt=ResultEvent(operation,next,S3ProgressEventKind.Gather,action==ExpeditionAction.RecoverArtifact?S3Skill.ArtifactSearch:S3Skill.Gathering,item.Quantity,action==ExpeditionAction.RecoverArtifact?"artifact-recovered":"stash-recovered");evt.ItemId=item.Id;evt.ItemTemplate=item.Template;events.Add(evt);
                }else if(projectile)events.Add(ResultEvent(operation,next,S3ProgressEventKind.WorldAction,S3Skill.None,1,"fire"));
                if(!IntentSessionActive(s,requestPlayer,requestClient,requestAuthority))return;
                var result=await CommitS3EventsAsync(new WorldTransaction(worldId,s.Character,operation,new[]{new CharacterWrite(s.Character,s.Version,ExpeditionState.Format,next.Encode())},Array.Empty<EntityWrite>(),Receipt(action,aim,message),resourceChange),new Dictionary<Guid,ExpeditionState>{{s.Character,next}},events,preDispatchGuard:()=>IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)&&s.State.BodyId==current.BodyId&&
                        (!expectedPose.HasValue||Vector3.Distance(requestPlayer.transform.position,expectedPose.Value)<=.15f)&&
                        (!expectedDamageRevision.HasValue||s.ExternalDamageRevision==expectedDamageRevision.Value)&&
                        (expectedWeapon==Guid.Empty||s.State.HandsId==expectedWeapon&&s.State.S3ExportTree(expectedWeapon).Stamp()==expectedStamp));
                try
                {
                    next=result.Characters[s.Character];
                    if(!IsS3AcknowledgedAcceptance(s,next,result.Versions[s.Character]))throw new InvalidOperationException("S3_ACK_EXECUTE_ADOPTION_MISSING");
                    // Receipt уже был исключён до proposal; CommitAttempted означает подтверждённый
                    // исход отправленного здесь immutable request, в том числе после потерянного DB response.
                    // Accepted выстрел не отменяется последующим disconnect/revoke: pose/profile/protection захвачены до I/O.
                    if(projectile&&result.CommitAttempted){
                        Shoot(shotOrigin,shotAim,current.CharacterId,operation,shotProtected,shotProfile,current.BodyId,S5BallisticHistory.RewindSeconds(fireRttMilliseconds,fireReceivedAt,Time.realtimeSinceStartupAsDouble),projectileReservation);
                        if(requestPlayer!=null){requestPlayer.Shots.Value=shotSequence;requestPlayer.ProjectFirearmShot(current.BodyId,current.HeldFirearmId,shotAim,game.Network.ServerTime.Time);}
                    }
                    if(IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)){requestPlayer.DetectorActive.Value=s.Detector;requestPlayer.Project(next,requestPlayer.Message.Value.ToString());}
                    if(resourceChange!=null){field=await store.LoadResourceAsync(worldId,FieldKey,lifetime.Token);BroadcastField();}
                    if(!IsS3AcknowledgedAcceptance(s,next,result.Versions[s.Character]))throw new InvalidOperationException("S3_ACK_EXECUTE_ADOPTION_MISSING");
                    if(IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)){requestPlayer.Project(next,message);AckWeapon(s,operation,false);}
                }
                catch(Exception error){QuarantineS3Acknowledgement(operation,error);throw new S3CommittedRecoveryRequired(operation,result.Replayed,error);}
            }
            catch(S3CommittedRecoveryRequired error){Debug.LogError("S1_ACTION_COMMITTED_RECOVERY_REQUIRED "+error.Operation.ToString("D"));}
            catch (System.Data.DBConcurrencyException exception) when (exception.Message == "WORLD_RESOURCE_CONFLICT") {
                try { field = await store.LoadResourceAsync(worldId, FieldKey, lifetime.Token); BroadcastField(); } catch (Exception) { }
                if (s.Player != null) s.Player.Message.Value = new FixedString512Bytes("Артефакт уже забрал другой игрок");
            }
            catch(InvalidOperationException exception){if(IntentSessionActive(s,requestPlayer,requestClient,requestAuthority)){AckWeapon(s,operation,true);Say(s,exception.Message);}}
            catch(Exception){Close(requestClient,s);}
            finally { projectileReservation?.Dispose(); if(!s3AcknowledgementQuarantined)s.Busy = false; }
        }
        static byte[] Receipt(ExpeditionAction action,Vector3 aim,string message)=>S3WeaponReceipt.Encode(action,aim.x,aim.y,aim.z,message);
        static string ReadReceipt(byte[] bytes,ExpeditionAction action,Vector3 aim)=>S3WeaponReceipt.Read(bytes,action,aim.x,aim.y,aim.z);
        static void AckWeapon(Session s,Guid operation,bool rejected)
        {if(s.Player==null)return;byte result=(byte)(rejected?2:1);if(S3QaWeaponFault.SuppressAck(s.Character,operation,result))return;s.Player.LastWeaponResult.Value=result;s.Player.LastWeaponOperation.Value=new FixedString64Bytes(operation.ToString("D"));S3QaWeaponFault.Ack(s.Character,operation,result);}
        static bool WeaponPendingValid(Session s,PendingAction pending)
        {return pending.Weapon==Guid.Empty||s.State.HandsId==pending.Weapon&&s.State.Items.Any(i=>i.Id==pending.Weapon)&&s.State.S3ExportTree(pending.Weapon).Stamp()==pending.WeaponStamp;}
        static void CancelExpeditionPending(Session s,string message)
        {var pending=s.Pending;s.Pending=null;if(s.Player==null)return;s.Player.ActionEnds.Value=0;s.Player.WeaponAction.Value=-1;if(pending!=null)AckWeapon(s,pending.Operation,true);Say(s,message);}
        static Vector3 Muzzle(S1Player player, Vector3 aim,S3WeaponProfile profile=null)
        {
            profile=profile??S3WeaponCatalog.Profile((S1ItemTemplate)player.WeaponTemplate.Value);
            return S5WeaponGeometry.Muzzle(player.Avatar.ServerEyePosition,player.Avatar.Yaw.Value,aim,player.WeaponAiming.Value,profile);
        }
        void Shoot(Vector3 origin, Vector3 aim, Guid shooter, Guid operation, bool protectedAtAttack,S3WeaponProfile profile,Guid shooterBody,double playerRewindSeconds,S5ProjectileBudget.Reservation reservation)
        {
            if(!projectileBudget.Holds(reservation))throw new InvalidOperationException("S5_PROJECTILE_RESERVATION_REQUIRED");
            // Профиль неизменяем: смена оружия после launch не меняет уже летящую пулю.
            rounds.Add(new Round { Position=origin,Velocity=aim.normalized*profile.MuzzleSpeed,Shooter=shooter,ShooterBody=shooterBody,Operation=operation,ShooterProtectedAtAttack=protectedAtAttack,Space=S4WorldEnabled?S4CharacterSpace(shooter):S4InterestIndex.Surface,Profile=profile,PlayerRewindSeconds=playerRewindSeconds });
            S3QaWeaponFault.Launch(worldId,shooter,operation);
            TraceS5Launch(operation,origin,aim,playerRewindSeconds);
        }
        void StepProjectiles()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            for (int i = rounds.Count - 1; i >= 0; i--) {
                Round round = rounds[i];
                try {
                Vector3 delta = round.Velocity * dt + Physics.gravity * (.5f * dt * dt);
                if(!PrepareS4ProjectileSweep(round,delta))continue;
                if(round.BlockedAt==0)round.Age += dt;
                float length = delta.magnitude;
                if (length <= .00001f || round.Age > S5ProjectileBudget.MaximumFlightSeconds) { RemoveRoundAt(i); continue; }
                Vector3 direction = delta / length;
                bool wall = RaycastS4Projectile(round,direction,length,out RaycastHit hit);
                Vector3 offset = round.Position - (mutantPosition + Vector3.up * .65f);
                float b = Vector3.Dot(offset, direction), c = offset.sqrMagnitude - .65f * .65f;
                float disc = b * b - c;
                float bodyDistance = disc < 0 ? -1 : -b - Mathf.Sqrt(disc);
                if (c < 0) bodyDistance = 0;
                if (!S4WorldEnabled && mutantHealth > 0 && bodyDistance >= 0 && bodyDistance <= length && (!wall || bodyDistance < hit.distance)) {
                    float energy = round.Velocity.sqrMagnitude / (round.Profile.AmmunitionProfile.ReferenceSpeed * round.Profile.AmmunitionProfile.ReferenceSpeed);
                    HandleMutantImpact(round,energy); RemoveRoundAt(i); continue;
                }
                if (wall) { float energy=round.Velocity.sqrMagnitude/(round.Profile.AmmunitionProfile.ReferenceSpeed*round.Profile.AmmunitionProfile.ReferenceSpeed); if(HandleS4PopulationImpact(round,hit,energy)||HandlePlayerImpact(round,hit,direction,energy)){RemoveRoundAt(i);continue;} if(HandleWorldImpact(round,hit,direction,energy))continue; RemoveRoundAt(i); continue; }
                round.Position += delta;
                round.Velocity = round.Velocity * Mathf.Exp(-round.Profile.DragPerMetre * length) + Physics.gravity * dt;
                } catch(InvalidOperationException e) when(e.Message=="S2_COMBAT_QUEUE_FULL"||e.Message=="S4_BALLISTIC_QUERY_BUDGET"||e.Message=="S4_PHYSICS_RAY_RESULT_BUDGET"||e.Message=="S5_PLAYER_QUERY_BUDGET"||e.Message=="S5_PLAYER_QUERY_BINDING") { if(round.BlockedAt==0)round.BlockedAt=Time.realtimeSinceStartupAsDouble; if(Time.realtimeSinceStartupAsDouble-round.BlockedAt>5){CombatPersistenceFailed=true;return;} }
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
            if (S4WorldEnabled || field == null || !game.Network.IsServer || game.Network.ConnectedClients.Count == 0) return;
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
            if(s.Closing)return;ClearS4MenuSession(s);SampleS4TerritoryBoundary();var closingJob=s.SurvivalJob;s.Closing=true;SampleS4TerritoryBoundary();s.Authority?.Revoke();s.Pending=null;s.SurvivalJob=null;
            MarkS4VehicleClosing(s);
            if(s.Player!=null&&s.State!=null){s.Detached=true;s.VulnerableUntil=Time.realtimeSinceStartupAsDouble+120;}
            if(s.Player!=null){
                // The revoked admission has no live jobs; a warm reconnect may reuse this detached body.
                s.Player.ActionEnds.Value=0;s.Player.ActionDuration.Value=0;s.Player.WeaponAction.Value=-1;
                s.Player.Avatar.DetachServerBody();var networkObject=s.Player.GetComponent<NetworkObject>();networkObject.DontDestroyWithOwner=true;if(networkObject.IsSpawned)networkObject.RemoveOwnership();
                RefreshS4WorldLifecycle(true);
            }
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
            PrepareS4VehicleShutdown();
            stopping = true;SampleS4TerritoryBoundary();s4SamplingStopped=true;
            if(!await DrainS4WorldHost())return;
            if(!await FlushS4PopulationForShutdown())return;
            if(!await FlushS4VehiclesForShutdown())return;
            foreach (Session s in sessions.Values) { s.Authority?.Revoke(); if (s.Player != null) s.Player.Avatar.StopServerSimulation(); }
            try{await DrainS4TerritoriesForShutdown();}catch(Exception e){Debug.LogError("S4_STOP_TERRITORIES_UNSAVED "+e.GetType().Name);return;}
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
            await DrainS4SurfaceAfterUsersStopped();
            if (game.Network.IsListening) game.Network.Shutdown();
            Debug.Log("S1_METRICS " + game.Metrics.CaptureJson());
            Debug.Log("S1_SERVER_STOPPED");
            quitAllowed = true; Application.Quit();
        }
        void LateUpdate(){s3Lane.Tick();}

        void OnDestroy()
        {
            stopping = true;ClearS4MenuConfirmations();
            foreach (Session s in sessions.Values) { s.Authority?.Revoke(); if (s.Player != null) s.Player.Avatar.StopServerSimulation(); }
            Application.wantsToQuit -= WantsToQuit;
            lifetime.Cancel(); s3Lane.Close(); http.Dispose(); lifetime.Dispose();
        }
    }
}
