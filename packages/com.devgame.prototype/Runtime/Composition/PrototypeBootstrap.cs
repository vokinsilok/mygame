using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using DevGame.Prototype.Core;
using DevGame.Prototype.Gameplay;
using DevGame.Prototype.Zone;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DevGame.Prototype.Composition
{
    public sealed class PrototypeBootstrap : MonoBehaviour
    {
        public GameObject avatarPrefab;
        public GameObject secondAvatarPrefab;
        public bool presentationHud;
        private bool showDiagnostics;
        public GameObject worldStatePrefab;
        public MonoBehaviour streamingComponent;
        public bool allowEditorDevelopment;
        private const string CharacterOne = "40000000-0000-0000-0000-000000000001";
        private const string CharacterTwo = "40000000-0000-0000-0000-000000000002";
        private const string PayloadPrefix = "devgame-prototype-v1:";
        private readonly Dictionary<ulong, PendingAdmission> admissions = new Dictionary<ulong, PendingAdmission>();
        private readonly Dictionary<ulong, SessionRecord> sessions = new Dictionary<ulong, SessionRecord>();
        private readonly HashSet<string> heldCharacters = new HashSet<string>();
        private readonly List<Transform> targets = new List<Transform>(2);
        private readonly List<ulong> cleanup = new List<ulong>(2);
        private readonly string ownerId = Guid.NewGuid().ToString();
        private NetworkManager network;
        private IPrototypeWorldStreaming streaming;
        private IPrototypeWorldLayout layout;
        private PrototypeWorldState world;
        private PrototypeDanger danger;
        private GameplayApiClient api;
        private Transform anchor;
        private bool devEnabled;
        private bool stopping;
        private bool startingServer;
        private bool quitAllowed;
        private string identity = CharacterOne;
        private string status = "Локальный тестовый прототип";
        private ushort port = 17777;
        private double nextVisualRefresh;
        private Vector2 inventoryScroll;
        private readonly Dictionary<string, GameObject> itemVisuals = new Dictionary<string, GameObject>();
        private readonly List<string> visualCleanup = new List<string>();
        private Material itemMaterial;

        public string DiagnosticStatus => status;
        public bool IsConnected => network != null && network.IsConnectedClient;
        public bool IsDedicated => network != null && network.IsServer && !network.IsClient;
        public int ActiveSessionCount => sessions.Count;
        public PrototypeWorldState WorldState => world;
        public PrototypeAvatar LocalAvatar => network != null && network.IsConnectedClient && network.LocalClient.PlayerObject != null
            ? network.LocalClient.PlayerObject.GetComponent<PrototypeAvatar>() : null;

        private sealed class PendingAdmission
        {
            public string Character;
            public NetworkManager.ConnectionApprovalResponse Response;
            public LeaseDto Lease;
            public double RequestedAt;
            public double ApprovedAt;
            public bool Abandoned;
        }
        private sealed class SessionRecord
        {
            public string Character;
            public PrototypeAvatar Avatar;
            public PrototypeSession Session;
        }

        private IEnumerator Start()
        {
            // Все scene providers заканчивают Start до чтения каталога и сетевого автозапуска.
            yield return null;
            Initialize();
        }

        private void Initialize()
        {
            streaming = streamingComponent as IPrototypeWorldStreaming;
            layout = streamingComponent as IPrototypeWorldLayout;
            if (streaming == null || layout == null || avatarPrefab == null || worldStatePrefab == null)
            { status = "PROTO_BOOTSTRAP_CONFIGURATION_MISSING"; Debug.LogError(status); enabled = false; return; }
            if (layout.TryGetDangerZone(out Vector3 center, out Vector2 radii) && radii.x > 0 && radii.y > 0)
                danger = new PrototypeDanger(center, radii);
            else { status = "PROTO_DANGER_CONFIGURATION_MISSING"; Debug.LogError(status); enabled = false; return; }
            var anchorObject = new GameObject("PrototypeStreamingAnchor");
            anchor = anchorObject.transform;
            anchor.position = layout.SpawnPosition;
            network = gameObject.AddComponent<NetworkManager>();
            UnityTransport transport = gameObject.AddComponent<UnityTransport>();
            transport.MaxPacketQueueSize = 128;
            transport.MaxSendQueueSize = 262144;
            transport.MaxPayloadSize = 65536;
            transport.ConnectTimeoutMS = 1000;
            transport.MaxConnectAttempts = 5;
            transport.DisconnectTimeoutMS = 10000;
            network.NetworkConfig = new NetworkConfig {
                ProtocolVersion = 1, NetworkTransport = transport, TickRate = 30,
                ConnectionApproval = true, ClientConnectionBufferTimeout = 20,
                EnableSceneManagement = false, ForceSamePrefabs = true };
            network.AddNetworkPrefab(avatarPrefab);
            if (secondAvatarPrefab != null) network.AddNetworkPrefab(secondAvatarPrefab);
            network.AddNetworkPrefab(worldStatePrefab);
            network.ConnectionApprovalCallback += Approve;
            network.OnClientConnectedCallback += Connected;
            network.OnClientDisconnectCallback += Disconnected;
            Application.wantsToQuit += WantsToQuit;
            string[] arguments = Environment.GetCommandLineArgs();
            devEnabled = Array.IndexOf(arguments, "--prototype-dev") >= 0 || (Application.isEditor && allowEditorDevelopment);
            string portText = Argument(arguments, "--prototype-port");
            if (portText != null && (!ushort.TryParse(portText, out port) || port == 0))
            { status = "PROTO_PORT_INVALID"; enabled = false; return; }
            string requestedIdentity = Argument(arguments, "--prototype-character");
            if (requestedIdentity != null) identity = requestedIdentity;
            string role = Argument(arguments, "--prototype-role");
#if UNITY_SERVER
            role = role ?? "server";
#endif
            if (role == "server") StartDedicated();
            else if (role == "client") StartClient();
            else if (role != null) status = "PROTO_ROLE_INVALID";
        }

        private static string Argument(string[] arguments, string name)
        {
            int index = Array.IndexOf(arguments, name);
            return index >= 0 && index + 1 < arguments.Length ? arguments[index + 1] : null;
        }

        public void StartDedicated()
        {
            if (network == null || network.IsListening || stopping || startingServer) return;
            if (!devEnabled) { status = "Для теста нужен --prototype-dev"; return; }
            string environment = Environment.GetEnvironmentVariable("PROTO_ENV");
            if (environment != "prototype" && environment != "test") { status = "PROTO_ENV_REQUIRED"; Debug.LogError(status); return; }
            try { api = new GameplayApiClient(Environment.GetEnvironmentVariable("PROTO_API_URL") ?? "http://127.0.0.1:18761",
                Environment.GetEnvironmentVariable("PROTO_SERVICE_TOKEN")); }
            catch (ArgumentException exception) { status = exception.Message; Debug.LogError(status); return; }
            StartCoroutine(StartServerRoutine());
        }

        private IEnumerator StartServerRoutine()
        {
            startingServer = true;
            status = "Чтение постоянных предметов…";
            ApiResult<ItemsDto> result = null;
            yield return api.Send<ItemsDto>("GET", api.ServerPath + "/items?limit=512", null, value => result = value);
            if (result == null || !result.Success || result.Value.items == null || result.Value.items.Length > 512 || result.Value.truncated)
            { status = result?.Code ?? "PROTO_ITEMS_INVALID_OR_TRUNCATED"; Debug.LogError(status); startingServer = false; yield break; }
            foreach (ItemDto item in result.Value.items)
                if (!PrototypeSession.ValidItem(item) || item.location != "ground")
                { status = "PROTO_ITEMS_INVALID"; Debug.LogError(status); startingServer = false; yield break; }
            // Headless без лимита рисовал тысячи пустых кадров в секунду; симуляция остаётся 30 Hz.
            Application.targetFrameRate = 60;
            Time.fixedDeltaTime = 1f / 30;
            ((UnityTransport)network.NetworkConfig.NetworkTransport).SetConnectionData("127.0.0.1", port, "127.0.0.1");
            if (!network.StartServer()) { status = "PROTO_SERVER_START_FAILED"; startingServer = false; yield break; }
            world = Instantiate(worldStatePrefab).GetComponent<PrototypeWorldState>();
            world.GetComponent<NetworkObject>().Spawn();
            foreach (ItemDto item in result.Value.items) world.ApplyGroundItem(PrototypeSession.ToGround(item), true);
            status = "Выделенный тестовый сервер: 127.0.0.1:" + port;
            startingServer = false;
            Debug.Log("PROTO_SERVER_STARTED");
        }

        public void StartClient()
        {
            if (network == null || network.IsListening || stopping) return;
            if (!devEnabled || (identity != CharacterOne && identity != CharacterTwo))
            { status = "PROTO_LOCAL_DEV_IDENTITY_REQUIRED"; return; }
            ((UnityTransport)network.NetworkConfig.NetworkTransport).SetConnectionData("127.0.0.1", port);
            network.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(PayloadPrefix + identity);
            status = network.StartClient() ? "Подключение к выделенному серверу…" : "PROTO_CLIENT_START_FAILED";
        }

        private void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
        {
            response.Approved = false;
            response.CreatePlayerObject = false;
            response.Reason = "PROTO_ADMISSION_REJECTED";
            if (stopping || api == null || world == null || request.Payload == null || request.Payload.Length > 96 ||
                admissions.Count + sessions.Count >= 2) return;
            string payload = Encoding.UTF8.GetString(request.Payload);
            if (!payload.StartsWith(PayloadPrefix, StringComparison.Ordinal)) return;
            string character = payload.Substring(PayloadPrefix.Length);
            if ((character != CharacterOne && character != CharacterTwo) || !heldCharacters.Add(character))
            { response.Reason = "PROTO_CHARACTER_BUSY"; return; }
            response.Pending = true;
            var admission = new PendingAdmission { Character = character, Response = response,
                RequestedAt = Time.realtimeSinceStartupAsDouble };
            admissions.Add(request.ClientNetworkId, admission);
            StartCoroutine(Acquire(request.ClientNetworkId, admission));
        }

        private IEnumerator Acquire(ulong clientId, PendingAdmission admission)
        {
            ApiResult<LeaseDto> result = null;
            yield return api.Send<LeaseDto>("POST", api.ServerPath + "/characters/" + admission.Character + "/lease",
                new LeaseRequest { operation_id = Guid.NewGuid().ToString(), owner_id = ownerId }, value => result = value);
            bool valid = result != null && result.Success && Guid.TryParse(result.Value.lease_id, out _) &&
                result.Value.generation > 0 && PrototypeSession.ValidSnapshot(result.Value.snapshot, admission.Character);
            bool timely = Time.realtimeSinceStartupAsDouble < admission.RequestedAt + SessionSafety.LeaseSafetySeconds;
            if (!valid || !timely || stopping || admission.Abandoned)
            {
                admission.Response.Reason = valid ? "PROTO_ADMISSION_CANCELLED" : result?.Code ?? "PROTO_LEASE_INVALID";
                admission.Response.Pending = false;
                if (valid) yield return ReleaseUnused(result.Value, admission.Character);
                admissions.Remove(clientId);
                heldCharacters.Remove(admission.Character);
                yield break;
            }
            admission.Lease = result.Value;
            admission.ApprovedAt = Time.realtimeSinceStartupAsDouble;
            admission.Response.Approved = true;
            admission.Response.Pending = false;
        }

        private IEnumerator ReleaseUnused(LeaseDto lease, string character)
        {
            yield return api.Send<ReleaseDto>("POST", api.ServerPath + "/characters/" + character + "/lease/release",
                new LeaseMutationRequest { operation_id = Guid.NewGuid().ToString(), lease_id = lease.lease_id, generation = lease.generation },
                result => { if (!result.Success) Debug.LogWarning("PROTO_UNUSED_LEASE_RELEASE_UNCONFIRMED"); });
        }

        private void Connected(ulong clientId)
        {
            if (!network.IsServer) { status = "Соединение установлено"; return; }
            if (!admissions.TryGetValue(clientId, out PendingAdmission admission) || admission.Lease == null || stopping ||
                Time.realtimeSinceStartupAsDouble >= admission.RequestedAt + SessionSafety.LeaseSafetySeconds)
            { network.DisconnectClient(clientId, "PROTO_ADMISSION_MISSING"); return; }
            admissions.Remove(clientId);
            GameObject selectedPrefab = admission.Character == CharacterTwo && secondAvatarPrefab != null ? secondAvatarPrefab : avatarPrefab;
            PrototypeAvatar avatar = Instantiate(selectedPrefab, admission.Lease.snapshot.position.ToVector(), Quaternion.identity).GetComponent<PrototypeAvatar>();
            avatar.Streaming = streaming;
            avatar.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId);
            var session = new PrototypeSession(api, world, avatar, admission.Lease, admission.RequestedAt);
            sessions.Add(clientId, new SessionRecord { Character = admission.Character, Avatar = avatar, Session = session });
            StartCoroutine(session.Run());
            Debug.Log("PROTO_CHARACTER_JOINED");
        }

        private void Disconnected(ulong clientId)
        {
            if (sessions.TryGetValue(clientId, out SessionRecord record))
            {
                record.Session.BeginClose();
                record.Avatar = null;
                Debug.Log("PROTO_CHARACTER_DISCONNECTED");
            }
            if (admissions.TryGetValue(clientId, out PendingAdmission admission))
            {
                admission.Abandoned = true;
                if (admission.Lease != null)
                {
                    admissions.Remove(clientId);
                    StartCoroutine(ReleaseAbandoned(admission));
                }
            }
            if (network != null && !network.IsServer)
            {
                status = "Отключено: " + network.DisconnectReason;
                ClearItemVisuals();
                world = null;
            }
        }

        private IEnumerator ReleaseAbandoned(PendingAdmission admission)
        {
            yield return ReleaseUnused(admission.Lease, admission.Character);
            heldCharacters.Remove(admission.Character);
        }

        private void Update()
        {
            if (network == null || streaming == null) return;
#if !UNITY_SERVER
            if (presentationHud && devEnabled && Application.isFocused && Input.GetKeyDown(KeyCode.F3)) showDiagnostics = !showDiagnostics;
#endif
            targets.Clear();
            cleanup.Clear();
            if (network.IsServer)
            {
                foreach (KeyValuePair<ulong, SessionRecord> pair in sessions)
                {
                    SessionRecord record = pair.Value;
                    if (record.Session.Complete) { cleanup.Add(pair.Key); continue; }
                    record.Session.CheckAuthority();
                    if (record.Session.Faulted && record.Avatar != null)
                    { network.DisconnectClient(pair.Key, "PROTO_SESSION_FAILED"); record.Session.BeginClose(); record.Avatar = null; }
                    if (record.Avatar != null) targets.Add(record.Avatar.transform);
                }
                foreach (ulong id in cleanup) { heldCharacters.Remove(sessions[id].Character); sessions.Remove(id); }
                cleanup.Clear();
                foreach (KeyValuePair<ulong, PendingAdmission> pair in admissions)
                    if (pair.Value.Lease != null && Time.realtimeSinceStartupAsDouble - pair.Value.ApprovedAt > 10)
                        cleanup.Add(pair.Key);
                foreach (ulong id in cleanup)
                {
                    PendingAdmission admission = admissions[id];
                    admissions.Remove(id);
                    StartCoroutine(ReleaseAbandoned(admission));
                }
            }
            else if (network.IsConnectedClient && network.LocalClient.PlayerObject != null)
            {
                PrototypeAvatar avatar = network.LocalClient.PlayerObject.GetComponent<PrototypeAvatar>();
                avatar.Streaming = streaming;
                targets.Add(avatar.transform);
#if !UNITY_SERVER
                if (!presentationHud && Application.isFocused && !avatar.PresentationBlocked && Cursor.lockState == CursorLockMode.Locked && Input.GetKeyDown(KeyCode.E)) RequestNearest(avatar);
#endif
            }
            if (targets.Count == 0 && !stopping && network.IsListening) targets.Add(anchor);
            if (!stopping) streaming.SetTargets(targets);
#if !UNITY_SERVER
            if (network.IsClient && Time.realtimeSinceStartupAsDouble >= nextVisualRefresh)
            {
                nextVisualRefresh = Time.realtimeSinceStartupAsDouble + 0.25;
                RefreshItemVisuals();
            }
#endif
        }

        private void FixedUpdate()
        {
            if (network == null || !network.IsServer || stopping) return;
            foreach (SessionRecord record in sessions.Values)
                if (record.Avatar != null) danger.Tick(record.Avatar, Time.fixedDeltaTime);
        }

        public void Disconnect()
        {
            if (network != null && network.IsClient && !network.IsServer)
            {
                network.Shutdown();
                ClearItemVisuals();
                targets.Clear();
                streaming.SetTargets(targets);
            }
        }

        private bool WantsToQuit()
        {
            if (quitAllowed || network == null || !network.IsServer) return true;
            if (!stopping) StartCoroutine(ShutdownRoutine());
            return false;
        }

        private IEnumerator ShutdownRoutine()
        {
            stopping = true;
            foreach (PendingAdmission admission in admissions.Values) admission.Abandoned = true;
            cleanup.Clear();
            foreach (KeyValuePair<ulong, PendingAdmission> pair in admissions)
                if (pair.Value.Lease != null) cleanup.Add(pair.Key);
            foreach (ulong id in cleanup)
            {
                PendingAdmission admission = admissions[id];
                admissions.Remove(id);
                StartCoroutine(ReleaseAbandoned(admission));
            }
            foreach (SessionRecord record in sessions.Values) record.Session.BeginClose();
            double began = Time.realtimeSinceStartupAsDouble;
            while ((sessions.Count > 0 || admissions.Count > 0) && Time.realtimeSinceStartupAsDouble - began < 45) yield return null;
            if (sessions.Count > 0 || admissions.Count > 0) Debug.LogError("PROTO_SHUTDOWN_PERSISTENCE_INCOMPLETE");
            network.Shutdown();
            api.Cancelled = true;
            streaming.BeginShutdown();
            double streamBegan = Time.realtimeSinceStartupAsDouble;
            while (!streaming.IsShutdownComplete && Time.realtimeSinceStartupAsDouble - streamBegan < 10) yield return null;
            quitAllowed = true;
            Application.Quit();
        }

        private void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            if (network != null)
            {
                network.ConnectionApprovalCallback -= Approve;
                network.OnClientConnectedCallback -= Connected;
                network.OnClientDisconnectCallback -= Disconnected;
            }
            if (anchor != null) Destroy(anchor.gameObject);
            ClearItemVisuals();
            if (itemMaterial != null) Destroy(itemMaterial);
        }

        private void ClearItemVisuals()
        {
            foreach (GameObject visual in itemVisuals.Values) if (visual != null) Destroy(visual);
            itemVisuals.Clear();
        }

#if !UNITY_SERVER
        private void RequestNearest(PrototypeAvatar avatar)
        {
            if (world == null) world = FindFirstObjectByType<PrototypeWorldState>();
            if (world == null) return;
            GroundItemEntry nearest = default;
            float distance = PrototypeAvatar.InteractionDistance;
            bool found = false;
            foreach (GroundItemEntry item in world.GroundItems)
            {
                float candidate = Vector3.Distance(avatar.transform.position, item.Position);
                if (candidate > distance) continue;
                found = true; nearest = item; distance = candidate;
            }
            if (found) avatar.RequestItem(nearest.Item.Id.ToString(), nearest.Item.Version, false);
        }

        private void RefreshItemVisuals()
        {
            if (world == null) world = FindFirstObjectByType<PrototypeWorldState>();
            if (world == null) return;
            visualCleanup.Clear();
            foreach (string id in itemVisuals.Keys) if (!world.TryFind(id, out _)) visualCleanup.Add(id);
            foreach (string id in visualCleanup) { Destroy(itemVisuals[id]); itemVisuals.Remove(id); }
            foreach (GroundItemEntry item in world.GroundItems)
            {
                string id = item.Item.Id.ToString();
                if (!itemVisuals.TryGetValue(id, out GameObject visual))
                {
                    visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    visual.name = "PrototypeItem_" + item.Item.Type;
                    Destroy(visual.GetComponent<Collider>());
                    visual.transform.localScale = Vector3.one * 0.3f;
                    if (itemMaterial == null)
                    {
                        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                        if (shader != null) { itemMaterial = new Material(shader); itemMaterial.color = new Color(0.9f, 0.7f, 0.2f); }
                    }
                    if (itemMaterial != null) visual.GetComponent<Renderer>().sharedMaterial = itemMaterial;
                    itemVisuals.Add(id, visual);
                }
                visual.transform.position = item.Position;
            }
        }

        private static string ItemName(string type) => type == "scrap" ? "Металлолом" : type == "medkit" ? "Аптечка" : type == "ration" ? "Паёк" : type;

        private void OnGUI()
        {
            if (presentationHud && !showDiagnostics) return;
            GUILayout.BeginArea(new Rect(12, 12, 580, 560), GUI.skin.box);
            GUILayout.Label("Ранний сетевой прототип • тестовый интерфейс");
            GUILayout.Label(status);
            if (network != null && !network.IsListening && !stopping)
            {
                GUILayout.Label("Тестовая личность (только два seed-персонажа)");
                identity = GUILayout.TextField(identity, 36);
                if (GUILayout.Button("Игрок 1")) identity = CharacterOne;
                if (GUILayout.Button("Игрок 2")) identity = CharacterTwo;
                GUI.enabled = devEnabled;
                if (GUILayout.Button("Подключиться к отдельному серверу")) StartClient();
                GUI.enabled = true;
                if (!devEnabled) GUILayout.Label("Запуск: --prototype-dev --prototype-role client");
            }
            if (network != null && network.IsConnectedClient && network.LocalClient.PlayerObject != null)
            {
                PrototypeAvatar avatar = network.LocalClient.PlayerObject.GetComponent<PrototypeAvatar>();
                GUILayout.Label($"Здоровье: {avatar.Health.Value:0.0}/100 • {(avatar.InDanger.Value ? "ОПАСНАЯ ЗОНА H2" : "вне опасной зоны")}");
                GUILayout.Label($"Позиция: {avatar.Position.Value.x:0.0}, {avatar.Position.Value.y:0.0}, {avatar.Position.Value.z:0.0}");
                GUILayout.Label(avatar.Status.Value.ToString());
                GUILayout.Label("WASD — движение; Shift — бег; E — подобрать ближайшее; Esc — курсор");
                GUILayout.Label("Инвентарь: " + avatar.Inventory.Count + "/128");
                inventoryScroll = GUILayout.BeginScrollView(inventoryScroll, GUILayout.Height(240));
                foreach (InventoryEntry item in avatar.Inventory)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(ItemName(item.Type.ToString()) + " • " + item.Id.ToString().Substring(28));
                    if (GUILayout.Button("Выбросить", GUILayout.Width(110))) avatar.RequestItem(item.Id.ToString(), item.Version, true);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndScrollView();
                if (GUILayout.Button("Отключиться и сохранить")) Disconnect();
            }
            GUILayout.EndArea();
        }
#endif
    }
}
