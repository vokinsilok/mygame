using System.Linq;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using DevGame.Prototype.Core;
using DevGame.S1.Content;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

namespace DevGame.S1
{
    public interface IS1Dedicated : DevGame.S2.Communication.IS2CommunicationAuthority
    {
        void Boot(S1Game game);
        void Intent(S1Player player, string operation, int action, Vector3 aim);
        void ConfigureProfile(S1Player player, string operation, string callsign, string biography, int appearance, int skin, int hair);
        void CommunicationReady(DevGame.S2.Communication.S2Communication module);
        void SurvivalIntent(S1Player player, string operation, int action, string item, ulong target, int bodyPart);
        void ObserveSurvivalRpc(string phase,S1Player player,string operation,int action,ulong sender);
    }

    public sealed class S1Game : MonoBehaviour, IPrototypeWorldStreaming
    {
        public const string Version = "s5.0.0-dev";
        public const ushort NetworkProtocol = 211;
        public GameObject playerPrefab;
        public Transform trader, stash, artifact, mutantSpawn, spawnA, spawnB;
        public GameObject mutantVisual;
        public GameObject gunPrefab;
        public GameObject m700Prefab;
        public GameObject MountedWeapon=>mountedGun;
        public S1ItemTemplate MountedWeaponTemplate {get;private set;}
        public Transform MountedMuzzle {get;private set;}
        public static Vector3 M700AdsOffset=>new Vector3(-.16f,.087f,-.24f);
        // Art v4 не содержит законченных ручных bolt/reload clips.
        public bool M700ManualAnimationReady=>mountedGun!=null&&mountedGun.GetComponent<S3M700Animation>()?.Ready==true;
        Guid pendingWeaponOperation;
        string pendingWeaponHand,pendingWeaponBody;
        ExpeditionAction pendingWeaponAction;
        Vector3 pendingWeaponAim;
        double nextWeaponRetry,nextAutomaticShot,nextFirearmLook;
        Unity.Collections.FixedString64Bytes automaticHand,automaticBody;
        S1ItemTemplate automaticTemplate;
        bool automaticScopeReady;
        bool gunMounted, detectorMounted;
        GameObject mountedGun, mountedWeaponPivot;
        GunFeedback gunFeedback;
        public DetectorFeedback detectorFeedback;
        double nextDetectorPing;
        uint priorShots;
        public NetworkManager Network { get; private set; }
        public IS1Dedicated Dedicated { get; set; }
        public S1RuntimeMetrics Metrics { get; private set; }
        public string Status = "Вход через лаунчер";
        public bool IsShutdownComplete => (Network == null || !Network.IsListening) && (!S4WorldProfile || GetComponent<S4WorldBootstrap>()==null || GetComponent<S4WorldBootstrap>().IsShutdownComplete);
        bool s4ShutdownRunning,s4QuitRequested;
        public bool Detector { get; private set; }
        public bool MutantProjectionReady { get; private set; }
        public Vector3 MutantProjectedPosition { get; private set; }
        public float MutantProjectedHealth { get; private set; }
        bool fieldAvailable;
        bool paused, actionsArmed, showInventory;
        public bool IsDedicated => Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-server") >= 0;
        readonly ConcurrentQueue<string> incoming = new ConcurrentQueue<string>();
        readonly object outputLock = new object();
        string nonce;
        StreamWriter pipeOutput;
        StreamReader pipeInput;
        JArray servers;
        bool selected;
        volatile bool pipeClosed;
        bool pipeStarted, pipeFailure;
        double lastPing;
        double nextPing;
        Camera preview;
        S1Player local;
        bool controlsApplied;
        public S1Player LocalPlayer => local;
        public IS3GameplayPresentation Presentation {get;set;}
        public bool VerificationOwnsGameplayInput {get;set;}
        public void SuppressActionsUntilReleased(){actionsArmed=false;}
        public bool S3Blocking => GetComponent<S3Hud>()?.BlocksControl??false;
        string s3ServerId,s3AdmissionScope;
        // Только чтение выданного admission: клиент не выбирает world/session/body.
        public string S3ClientServerId => s3ServerId ?? "";
        public string S3ClientAdmissionScope => s3AdmissionScope ?? "";
        public DevGame.S2.Communication.S2Communication Communication { get; private set; }
        public DevGame.S2.Communication.S2CommunicationOverlay CommunicationOverlay { get; private set; }
        public void StartCommunication(DevGame.S2.Communication.IS2CommunicationAuthority authority)
        {
            if (Communication == null) Communication = gameObject.AddComponent<DevGame.S2.Communication.S2Communication>();
            Communication.Bind(Network, authority);
            if(!IsDedicated)Communication.SetSessionContext(s3ServerId,s3AdmissionScope);
            if (IsDedicated) Dedicated.CommunicationReady(Communication);
            else {
                if (CommunicationOverlay == null) CommunicationOverlay = gameObject.AddComponent<DevGame.S2.Communication.S2CommunicationOverlay>();
                CommunicationOverlay.Communication = Communication;
            }
        }

        void Start()
        {
            // NetworkManager.OnEnable moves this root to DontDestroyOnLoad immediately.
            if(S4WorldProfile)(GetComponent<S4WorldBootstrap>()??throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).CaptureAuthoredScene();
            if(S4WorldProfile&&!IsDedicated)Application.wantsToQuit+=S4ClientWantsToQuit;
            S2Controls.Load();
            Metrics = gameObject.AddComponent<S1RuntimeMetrics>(); Metrics.Game = this;
            Network = gameObject.AddComponent<NetworkManager>();
            var transport = gameObject.AddComponent<UnityTransport>();
            // Ограниченные очереди пакетов для одновременных входов и репликации мира.
            transport.MaxPacketQueueSize = IsDedicated ? 1024 : 256;
            Network.NetworkConfig = new NetworkConfig { NetworkTransport = transport, TickRate = 30,
                ProtocolVersion = NetworkProtocol, ConnectionApproval = true, ClientConnectionBufferTimeout = 20,
                EnableSceneManagement = false, ForceSamePrefabs = true };
            Network.AddNetworkPrefab(playerPrefab);
            var vehicleContent=GetComponent<S4VehicleContent>()??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED");
            vehicleContent.RegisterPrefabs(Network,S4VehicleSettings.Initial(Guid.Empty));
            Network.OnClientDisconnectCallback += id => {
                if (!IsDedicated && id == Network.LocalClientId) { pendingWeaponOperation=Guid.Empty;automaticScopeReady=false;nextAutomaticShot=0;selected = false; Status = string.IsNullOrEmpty(Network.DisconnectReason) ? "Соединение с миром завершено" : Network.DisconnectReason; }
            };
            Network.OnClientConnectedCallback += id => {
                if (!IsDedicated && id == Network.LocalClientId) {
                    if(S4WorldProfile)(GetComponent<S4WorldClientLifecycle>()??gameObject.AddComponent<S4WorldClientLifecycle>()).Bind(this,Guid.Parse(s3ServerId),s3AdmissionScope);
                    StartCommunication(null);
                    GetComponent<S3Hud>()?.Bind(Network,s3ServerId);
                    Network.CustomMessagingManager.RegisterNamedMessageHandler("s2-corpse", (sender, reader) => { if(sender!=NetworkManager.ServerClientId)return;reader.ReadValueSafe(out string json); GetComponent<S2Hud>()?.ReceiveLoot(json); });
                    Network.CustomMessagingManager.RegisterNamedMessageHandler("s2-corpses", (sender, reader) => { if(sender!=NetworkManager.ServerClientId)return;reader.ReadValueSafe(out string json); GetComponent<S2PresentationController>()?.ReceiveCorpses(json); });
                }
                if (!IsDedicated && id == Network.LocalClientId) Network.CustomMessagingManager.RegisterNamedMessageHandler("s1-field", (_, reader) => {
                    reader.ReadValueSafe(out bool available); reader.ReadValueSafe(out long generation); fieldAvailable = available;
                });
                if (!IsDedicated && id == Network.LocalClientId) Network.CustomMessagingManager.RegisterNamedMessageHandler("s1-mutant", (sender, reader) => {
                    if(sender!=NetworkManager.ServerClientId)return;
                    reader.ReadValueSafe(out Vector3 position); reader.ReadValueSafe(out float health); reader.ReadValueSafe(out bool attack);
                    MutantProjectedPosition=position;MutantProjectedHealth=health;MutantProjectionReady=true;
                    if (mutantVisual != null) { var motion = mutantVisual.GetComponent<MutantMotion>();
                        if (motion != null) motion.SetProjection(position, health, attack); }
                });
            };
            Application.targetFrameRate = 60;
            preview = Camera.main;
            if (!IsDedicated) { gameObject.AddComponent<S2Hud>().Game = this; gameObject.AddComponent<S3Hud>().Game=this;if(S4WorldProfile)gameObject.AddComponent<S4ZoneClient>().Game=this; gameObject.AddComponent<S3SpawnPanel>().Game=this; var presentation = GetComponent<S2PresentationController>(); if(presentation!=null)presentation.Game=this; }
            SetArtifactVisible(false);
            if (detectorFeedback != null) detectorFeedback.gameObject.SetActive(false);
            if (IsDedicated)
            {
                if (Dedicated == null) { Status = "S1_DEDICATED_MODULE_MISSING"; Debug.LogError(Status); return; }
                Dedicated.Boot(this); return;
            }
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--s1-client") < 0)
            { Status = "Запустите S1 из лаунчера"; return; }
            lastPing = Time.realtimeSinceStartupAsDouble;
            pipeOutput = new StreamWriter(Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false)) { AutoFlush = true };
            pipeInput = new StreamReader(Console.OpenStandardInput(), System.Text.Encoding.UTF8);
            pipeStarted = true;
            Task.Run(() => {
                try { string line; while ((line = pipeInput.ReadLine()) != null) {
                    if (line.Length > 32768) break;
                    incoming.Enqueue(line);
                } } finally { pipeClosed = true; }
            });
        }

        void Update()
        {
            if (Network == null || IsDedicated) return;
            if (Application.isFocused && Input.GetKeyDown(S2Controls.Current.Capture)) StartCoroutine(CaptureFrame());
            if (local == null && servers != null && servers.Count == 1 && Application.isFocused && Input.GetKeyDown(KeyCode.Return)) SelectWorld((JObject)servers[0]);
            while (incoming.TryDequeue(out string line))
            {
                try { Handle(JObject.Parse(line)); }
                catch (Exception) { FailPipe("Ошибка локальной связи с лаунчером"); }
            }
            if (nonce != null && Time.realtimeSinceStartupAsDouble >= nextPing)
            { nextPing = Time.realtimeSinceStartupAsDouble + 2; Send(new JObject { ["kind"] = "ping" }); }
            if (pipeStarted && (pipeClosed || Time.realtimeSinceStartupAsDouble - lastPing > 10))
            { FailPipe("Связь с лаунчером потеряна"); return; }
            if (Network.IsConnectedClient && Network.LocalClient.PlayerObject != null)
            {
                local = Network.LocalClient.PlayerObject.GetComponent<S1Player>();
                local.Game = this;
                if(!controlsApplied){S2Controls.Current.ApplyTo(local.Avatar);controlsApplied=true;}
                local.Avatar.Streaming = S4WorldProfile ? GetComponent<S4WorldClientLifecycle>()?.Streaming : this;
                var automaticNow=(S1ItemTemplate)local.WeaponTemplate.Value;
                if(!automaticScopeReady||!automaticHand.Equals(local.Hands.Value)||!automaticBody.Equals(local.PopulationOwner.Value.Body))
                {
                    if(automaticNow==S1ItemTemplate.S9||automaticTemplate==S1ItemTemplate.S9)actionsArmed=false;
                    automaticScopeReady=true;automaticHand=local.Hands.Value;automaticBody=local.PopulationOwner.Value.Body;
                    automaticTemplate=automaticNow;nextAutomaticShot=0;
                }
                UpdateMountedWeapon();
                if(pendingWeaponOperation!=Guid.Empty){
                    if(local.LastWeaponOperation.Value.ToString()==pendingWeaponOperation.ToString("D")||
                        local.Life.Value!=(int)S2LifeState.Conscious||local.Sleeping.Value||local.ArrivalSelectionAllowed.Value||
                        local.Hands.Value.ToString()!=pendingWeaponHand||local.PopulationOwner.Value.Body.ToString()!=pendingWeaponBody)pendingWeaponOperation=Guid.Empty;
                    else if(Time.realtimeSinceStartupAsDouble>=nextWeaponRetry){local.Request(pendingWeaponAction,pendingWeaponAim,pendingWeaponOperation);nextWeaponRetry=Time.realtimeSinceStartupAsDouble+.8;}
                }
                if (!detectorMounted && detectorFeedback != null) {
                    Camera camera = local.GetComponentInChildren<Camera>();
                    if (camera != null) {
                        detectorFeedback.transform.SetParent(camera.transform, false);
                        detectorFeedback.transform.localPosition = new Vector3(.18f, -.29f, .42f);
                        detectorFeedback.transform.localRotation = Quaternion.Euler(12, -12, 0);
                        detectorFeedback.transform.localScale = Vector3.one;
                        detectorMounted = true;
                    }
                }
                Detector = local.DetectorActive.Value;
                if (mountedGun != null){mountedGun.SetActive(!Detector&&local.WeaponTemplate.Value==(int)MountedWeaponTemplate);if(MountedWeaponTemplate==S1ItemTemplate.M700)mountedGun.transform.localPosition=local.WeaponAiming.Value?M700AdsOffset:Vector3.zero;}
                if (detectorMounted) detectorFeedback.gameObject.SetActive(Detector);
                if (preview != null) preview.enabled = false;
                #if !UNITY_SERVER
                paused = Cursor.lockState != CursorLockMode.Locked || (Presentation?.BlocksInput??false) || (Presentation?.IsActive==true&&Input.GetKeyDown(S2Controls.Current.Inventory));
#endif
                if(gunFeedback!=null&&local.Shots.Value!=priorShots)gunFeedback.PlayShot();priorShots=local.Shots.Value;
                if (paused || !Application.isFocused || VerificationOwnsGameplayInput) { if(local.WeaponAiming.Value&&!VerificationOwnsGameplayInput)local.Request(ExpeditionAction.LowerWeapon,Vector3.zero);actionsArmed = false; return; }
                if (!actionsArmed) {
                    if (!Input.GetKey(S2Controls.Current.Fire) && !Input.GetKey(S2Controls.Current.Interact) && !Input.GetKey(S2Controls.Current.Detector) && !Input.GetKey(S2Controls.Current.Reload) && !Input.GetKey(S2Controls.Current.LoadRound)&&!Input.GetKey(S2Controls.Current.OperateBolt)&&!Input.GetKey(S2Controls.Current.Aim)) actionsArmed = true;
                    return;
                }
                Detector = local.DetectorActive.Value;
                // Инвентарь S2 владеет отдельным окном и блокировкой ввода.
                if (Input.GetKeyDown(S2Controls.Current.Detector)){if(S4WorldProfile)GetComponent<S4ZoneClient>()?.ToggleDetector();else local.Request(ExpeditionAction.ToggleDetector, Vector3.zero);}
                if (Input.GetKeyDown(S2Controls.Current.Reload)){if(local.WeaponTemplate.Value==(int)S1ItemTemplate.M700)RequestWeapon(ExpeditionAction.LoadFixedRound,Vector3.zero);else RequestWeapon(ExpeditionAction.ReloadMagazine,Vector3.zero);}
                if(Input.GetKeyDown(S2Controls.Current.OperateBolt)&&S3WeaponCatalog.IsFirearm((S1ItemTemplate)local.WeaponTemplate.Value))RequestWeapon((S3BoltState)local.WeaponBolt.Value==S3BoltState.Jammed?ExpeditionAction.ClearWeaponMalfunction:(S3BoltState)local.WeaponBolt.Value==S3BoltState.Open?ExpeditionAction.CloseBolt:ExpeditionAction.OpenBolt,Vector3.zero);
                if(Input.GetKey(S2Controls.Current.Aim)&&(local.WeaponTemplate.Value==(int)S1ItemTemplate.M700||local.WeaponTemplate.Value==(int)S1ItemTemplate.P9||local.WeaponTemplate.Value==(int)S1ItemTemplate.S9)&&Time.realtimeSinceStartupAsDouble>=nextFirearmLook)
                {
                    var aimCamera=local.GetComponentInChildren<Camera>();
                    if(aimCamera!=null){local.Request(ExpeditionAction.AimWeapon,aimCamera.transform.forward);nextFirearmLook=Time.realtimeSinceStartupAsDouble+.1;}
                }
                if(Input.GetKeyUp(S2Controls.Current.Aim))local.Request(ExpeditionAction.LowerWeapon,Vector3.zero);
                if (Input.GetKeyDown(S2Controls.Current.LoadRound)) RequestWeapon(ExpeditionAction.LoadSpareRound, Vector3.zero);
                SetArtifactVisible(Detector && fieldAvailable && local.Quest.Value == 1);
                if (Detector && fieldAvailable && local.Quest.Value == 1 && detectorFeedback != null && Time.realtimeSinceStartupAsDouble >= nextDetectorPing) {
                    float distance = Vector3.Distance(local.transform.position, artifact.position);
                    nextDetectorPing = Time.realtimeSinceStartupAsDouble + Mathf.Clamp(distance / 16, .18f, 1.8f);
                    if (distance < 35) detectorFeedback.PlayPing();
                }
                if (Input.GetKeyDown(S2Controls.Current.Interact)) Interact();
                if(Input.GetKeyDown(S2Controls.Current.UseHands)&&Guid.TryParse(local.Hands.Value.ToString(),out var hand))local.Request(S2Action.Use,hand);
                var slots=new[]{S1ItemTemplate.Rifle,S1ItemTemplate.Knife,S1ItemTemplate.Food,S1ItemTemplate.Water,S1ItemTemplate.Bandage,S1ItemTemplate.Medkit};
                for(int i=0;i<slots.Length;i++)if(Input.GetKeyDown(KeyCode.Alpha1+i)){
                    var view=local.ItemViews.FirstOrDefault(x=>(S1ItemTemplate)x.Template==slots[i]&&x.Parent.ToString()==Guid.Empty.ToString("D"));
                    if(Guid.TryParse(view.Id.ToString(),out var item))local.Request(S2Action.Hands,item);
                }
                bool heldAutomatic=automaticNow==S1ItemTemplate.S9&&Input.GetKey(S2Controls.Current.Fire)&&
                    pendingWeaponOperation==Guid.Empty&&Time.realtimeSinceStartupAsDouble>=nextAutomaticShot&&
                    local.Life.Value==(int)S2LifeState.Conscious&&!local.Sleeping.Value&&!local.ArrivalSelectionAllowed.Value&&!local.S3ControlBlocked.Value&&
                    local.WeaponBolt.Value==(byte)S3BoltState.Closed&&local.WeaponChamber.Value==(byte)S3ChamberState.Live&&
                    local.WeaponAction.Value<0&&local.ActionEnds.Value<=Network.ServerTime.Time&&
                    mountedGun!=null&&MountedWeaponTemplate==S1ItemTemplate.S9&&
                    mountedWeaponPivot?.GetComponent<S5LongWeaponPresentation>()?.Obstructed==false;
                if (Input.GetKeyDown(S2Controls.Current.Fire)||heldAutomatic) {
                    Camera camera = local.GetComponentInChildren<Camera>();
                    var handItem=local.ItemViews.FirstOrDefault(x=>x.Id.ToString()==local.Hands.Value.ToString());
                    if(local.Hands.Value.ToString()==Guid.Empty.ToString("D")||(S1ItemTemplate)handItem.Template==S1ItemTemplate.Knife)local.Request(S2Action.Melee);
                    else if (camera != null){
                        bool newIntent=pendingWeaponOperation==Guid.Empty;
                        RequestWeapon(ExpeditionAction.Fire,camera.transform.forward);
                        if(newIntent&&automaticNow==S1ItemTemplate.S9)
                        {
                            float instability=float.IsFinite(local.WeaponInstability.Value)?Mathf.Clamp(local.WeaponInstability.Value,1,2):2;
                            nextAutomaticShot=Time.realtimeSinceStartupAsDouble+S3WeaponCatalog.FireIntervalSeconds(automaticNow)*instability+.02;
                        }
                    }
                }
            }
        }

        void RequestWeapon(ExpeditionAction action,Vector3 aim)
        {if(pendingWeaponOperation!=Guid.Empty)return;pendingWeaponOperation=Guid.NewGuid();pendingWeaponHand=local.Hands.Value.ToString();pendingWeaponBody=local.PopulationOwner.Value.Body.ToString();pendingWeaponAction=action;pendingWeaponAim=aim;nextWeaponRetry=Time.realtimeSinceStartupAsDouble+.8;local.Request(action,aim,pendingWeaponOperation);}
        void UpdateMountedWeapon()
        {
            var type=(S1ItemTemplate)local.WeaponTemplate.Value;
            if(!S3WeaponCatalog.IsFirearm(type))return;
            if(mountedGun!=null&&MountedWeaponTemplate==type)return;
            if(mountedWeaponPivot!=null)Destroy(mountedWeaponPivot);else if(mountedGun!=null)Destroy(mountedGun);
            mountedWeaponPivot=null;mountedGun=null;gunFeedback=null;MountedMuzzle=null;gunMounted=false;MountedWeaponTemplate=type;
            var prefab=type==S1ItemTemplate.S9?Resources.Load<GameObject>("DevGameWeapons/S9/S9View"):type==S1ItemTemplate.P9?Resources.Load<GameObject>("DevGameWeapons/P9/P9View"):type==S1ItemTemplate.M700?m700Prefab:gunPrefab;
            var camera=local.GetComponentInChildren<Camera>();if(prefab==null||camera==null)return;
            camera.cullingMask&=~(1<<31);
            mountedWeaponPivot=new GameObject("Упор оружия");mountedWeaponPivot.transform.SetParent(camera.transform,false);
            mountedWeaponPivot.AddComponent<S5LongWeaponPresentation>().Configure(local,camera);
            mountedGun=Instantiate(prefab,mountedWeaponPivot.transform,false);
            mountedGun.transform.localPosition=type==S1ItemTemplate.M700||type==S1ItemTemplate.P9||type==S1ItemTemplate.S9?Vector3.zero:new Vector3(.22f,-.25f,.5f);
            if(type==S1ItemTemplate.M700){mountedGun.transform.localRotation=Quaternion.identity;mountedGun.transform.localScale=Vector3.one;mountedGun.AddComponent<S3M700Animation>().Configure(this,local);}
            if(type==S1ItemTemplate.P9){mountedGun.transform.localRotation=Quaternion.identity;mountedGun.transform.localScale=Vector3.one;mountedGun.AddComponent<S5P9OwnerPose>().Configure(this,local);}
            if(type==S1ItemTemplate.S9){mountedGun.transform.localRotation=Quaternion.identity;mountedGun.transform.localScale=Vector3.one;mountedGun.AddComponent<S5S9OwnerPose>().Configure(this,local);}
            gunFeedback=mountedGun.GetComponentInChildren<GunFeedback>();MountedMuzzle=gunFeedback?.Muzzle;
            priorShots=local.Shots.Value;gunMounted=true;
        }
        void Handle(JObject value)
        {
            string kind = (string)value["kind"];
            if (kind == "bootstrap" && nonce == null)
            {
                string candidate = (string)value["nonce"];
                if (candidate == null || candidate.Length < 32 || candidate.Length > 128) throw new InvalidDataException();
                nonce = candidate;
                // Access token не нужен симуляции: каталог и admission выдаёт launcher.
                Send(new JObject { ["kind"] = "catalog" });
                return;
            }
            if (nonce == null || (string)value["nonce"] != nonce) return;
            lastPing = Time.realtimeSinceStartupAsDouble;
            if (kind == "ping") { Send(new JObject { ["kind"] = "pong" }); return; }
            if (kind == "pong") return;
            if (kind == "stop") { BeginShutdown(); if (!Application.isEditor) Application.Quit(); return; }
            if (kind == "catalog") { servers = (JArray)value["servers"]; Status = "Выберите мир"; return; }
            if (kind == "error") { selected = false; Status = (string)value["error"]; return; }
            if (kind != "admission" || Network.IsListening) return;
            if ((string)value["profile_version"] != Version) { Status = "Несовместимая версия игры"; return; }
            var envelope = new JObject();
            foreach (string name in new[] { "account_id", "server_id", "session_id", "generation", "expires_at", "ticket", "profile_version" })
                envelope[name] = value[name]?.DeepClone();
            s3ServerId=(string)envelope["server_id"];
            s3AdmissionScope=DevGame.S2.Communication.S2Communication.AdmissionScope((string)envelope["session_id"],(string)envelope["generation"]);
            if(S4WorldProfile){if(!Guid.TryParse(s3ServerId,out var world)){Status="S4_WORLD_ID_REQUIRED";return;}(GetComponent<S4WorldBootstrap>()??throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).Initialize(world,false);(GetComponent<S4PopulationContent>()??throw new InvalidOperationException("S4_POPULATION_CONTENT_REQUIRED")).ReadRoles(DevGame.S1.Zone.ZonePopulationProfiles.Create(),Network);(GetComponent<S4WorldPropContent>()??throw new InvalidOperationException("S4_WORLD_PROP_AUTHORED_CONTENT_REQUIRED")).Read(Network);}
            Network.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None));
            // Первый локальный пакет ограничен loopback до подключения DTLS/release trust.
            string host = (string)value["host"];
            if (host != "127.0.0.1" && host != "::1") { Status = "S1_LOCAL_TRANSPORT_ONLY"; return; }
            ((UnityTransport)Network.NetworkConfig.NetworkTransport).SetConnectionData(host, (ushort)(int)value["port"]);
            S2TransportSecurity.ConfigureClient((UnityTransport)Network.NetworkConfig.NetworkTransport);
            Status = Network.StartClient() ? "Подключение к миру…" : "Не удалось подключиться";
        }

#if DEVELOPMENT_BUILD || UNITY_EDITOR
        public void CaptureVerificationFrame(){if(!IsDedicated&&Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")=="1")StartCoroutine(CaptureFrame());}
        public bool TrySelectSyntheticWorld()
        {
            if(IsDedicated||Environment.GetEnvironmentVariable("DEVGAME_SYNTHETIC_TEST")!="1"||!new[]{"--s2-synthetic-driver","--s2-comms-probe","--s2-gameplay-probe","--s2-voice-probe","--s2-boundary-probe","--s3-gameplay-probe","--s3-synthetic-driver"}.Any(flag=>Array.IndexOf(Environment.GetCommandLineArgs(),flag)>=0))return false;
            if(selected)return true;if(nonce==null||servers==null||servers.Count==0)return false;
            SelectWorld((JObject)servers[0]);return selected;
        }
#endif
        void SelectWorld(JObject server)
        {
            if (selected || server == null) return;
            selected = true; Status = "Запрос доступа к миру…";
            Send(new JObject { ["kind"] = "select", ["server_id"] = server["server_id"]?.DeepClone() });
        }

        void Send(JObject value)
        {
            value["nonce"] = nonce;
            lock (outputLock) { pipeOutput?.WriteLine(value.ToString(Newtonsoft.Json.Formatting.None)); }
        }

        System.Collections.IEnumerator CaptureFrame()
        {
            yield return new WaitForEndOfFrame();
            var frame = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try {
                frame.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0); frame.Apply();
                string path = Path.Combine(Application.persistentDataPath, "S1-" + Version + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + ".png");
                File.WriteAllBytes(path, frame.EncodeToPNG());
                File.WriteAllText(Path.ChangeExtension(path, ".json"), Metrics.CaptureJson()); Debug.Log("S1_CAPTURE_WRITTEN " + path);
            } finally { Destroy(frame); }
        }

        void FailPipe(string reason)
        {
            if (pipeFailure) return;
            pipeFailure = true; Status = reason; BeginShutdown();
            if (!Application.isEditor) Application.Quit();
        }

        void SetArtifactVisible(bool visible)
        {
            if (artifact == null) return;
            foreach (var renderer in artifact.GetComponentsInChildren<Renderer>()) renderer.enabled = visible;
            foreach (var light in artifact.GetComponentsInChildren<Light>()) light.enabled = visible;
        }

        void Interact()
        {
            if (local == null || !local.Avatar.Ready.Value) return;
            if (Presentation?.TryWorldInteraction() == true) return;
            Vector3 p = local.transform.position;
            if (S2WorldLayout.TraderDistance(p) < 3)
            {
                if(Presentation?.IsActive==true)Presentation.ShowTradeCatalog();
                else local.Request(local.Quest.Value == 0 ? ExpeditionAction.TakeQuest : ExpeditionAction.CompleteQuest, Vector3.zero);
            }
            else if (Vector3.Distance(p, stash.position) < 2.5f) local.Request(ExpeditionAction.SearchStash, Vector3.zero);
            else if (Detector && Vector3.Distance(p, artifact.position) < 2.5f) local.Request(ExpeditionAction.RecoverArtifact, Vector3.zero);
        }

        void OnGUI()
        {
            if(GetComponent<S2Hud>()?.Open==true)return;
            if (IsDedicated||S3Blocking) return;
            if(local!=null&&Presentation?.IsActive==true){
                if(!Presentation.BlocksInput&&!paused)GUI.Label(new Rect(Screen.width/2f-5,Screen.height/2f-12,20,24),"+");
                return;
            }
            GUI.skin.label.fontSize = S2Controls.Current.FontSize; GUI.skin.label.wordWrap = true;
            GUI.skin.label.normal.textColor = new Color(.9f, .94f, .85f);
            GUI.skin.button.fontSize = S2Controls.Current.FontSize;
            GUI.color = new Color(.025f, .045f, .035f, .94f);
            GUI.DrawTexture(new Rect(20, 20, 480, 280), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(36, 25, 440, 28), "ЗАСТАВА · " + Version);
            GUILayout.BeginArea(new Rect(36, 60, 448, 260));
            if (local == null)
            {
                GUILayout.Label(Status);
                if (servers != null && servers.Count == 1) GUILayout.Label("Enter — войти в выбранный мир");
                if (servers != null) foreach (JObject server in servers)
                    if (GUILayout.Button((string)server["name"]) && !selected)
                    { SelectWorld(server); }
            }
            else
            {
                GUILayout.Label(local.WeaponTemplate.Value==(int)S1ItemTemplate.M700?"M700 · .308 · J затвор · R один патрон":"К-1 · 5,45×39 мм");
                GUILayout.Label("Здоровье " + Mathf.RoundToInt(local.Avatar.Health.Value) + "  ·  Магазин " + local.LoadedAmmo.Value + "/"+local.WeaponCapacity.Value+" · Патронник "+S3WeaponCatalog.ChamberLabel((S3ChamberState)local.WeaponChamber.Value)+" · Всего " + local.Ammo.Value + "  ·  " + local.Money.Value + " ₽");
                GUILayout.Label(local.Message.Value.ToString());
                GUILayout.Label("WASD · ЛКМ огонь · E действие · Q детектор · R магазин · T патрон · I вещи");
                GUILayout.Label("Вес " + (local.Weight.Value / 1000f).ToString("F1") + "/" + (local.CarryLimit.Value / 1000f).ToString("F0") + " кг · Свободных патронов " + local.LooseAmmo.Value + " · Батарея " + Mathf.CeilToInt(local.Battery.Value) + " с");
                if (Detector && local.Quest.Value == 1 && !fieldAvailable) GUILayout.Label("Поле опустело. Нужен новый цикл переформирования.");
                if (Detector && local.Quest.Value == 1 && fieldAvailable) GUILayout.Label("Детектор: " + (Vector3.Distance(local.transform.position, artifact.position) < 15 ? "сильный сигнал" : "поиск…"));
                if (local.Quest.Value == 2) GUILayout.Label("Вылазка завершена. Можно выйти и проверить возвращение.");
            }
            GUILayout.EndArea();
            if (local != null && showInventory) {
                GUI.color = new Color(.025f, .045f, .035f, .96f);
                GUI.DrawTexture(new Rect(Screen.width - 440, 20, 420, Screen.height - 40), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(Screen.width - 424, 32, 390, Screen.height - 64), "Вещи · I закрыть\n" + local.Inventory.Value.ToString());
            }
            if (paused && GUI.Button(new Rect(20, 310, 220, 42), "Покинуть мир")) { BeginShutdown(); if (!Application.isEditor) Application.Quit(); }
            if (local != null) GUI.Label(new Rect(Screen.width / 2f - 5, Screen.height / 2f - 12, 20, 24), "+");
        }
        public bool S4WorldProfile=>Array.IndexOf(Environment.GetCommandLineArgs(),"--s4-world")>=0;
        public void SetTargets(IReadOnlyList<Transform> targets) { if(S4WorldProfile)GetComponent<S4SurfaceStreaming>()?.SetTargets(targets); }
        public bool IsCollisionReady(Vector3 position, float radius)
        {
            if(IsShutdownComplete)return false;
            if(S4WorldProfile)return GetComponent<S4WorldBootstrap>()?.CollisionReady(S4InterestIndex.Surface,position,radius)??false;
            if(Mathf.Abs(position.x)+radius<45&&position.z-radius> -70&&position.z+radius<440)return true;
            return GetComponent<S3WorldPresentation>()?.IsRoomCollisionReady(position,radius)??false;
        }
        public void BeginShutdown()
        {
            if(!S4WorldProfile){if(Network!=null)Network.Shutdown();return;}
            if(IsDedicated)return; // Dedicated останавливает/сохраняет пользователей своим штатным Shutdown.
            if(!s4ShutdownRunning){s4ShutdownRunning=true;_ = ShutdownS4Client();}
        }
        bool S4ClientWantsToQuit()
        {
            if(IsShutdownComplete)return true;
            s4QuitRequested=true;BeginShutdown();return false;
        }
        async Task ShutdownS4Client()
        {
            GetComponent<S4WorldClientLifecycle>()?.StopUsers();
            if(Network!=null)Network.Shutdown();
            var bootstrap=GetComponent<S4WorldBootstrap>();bootstrap?.BeginShutdown();
            while(bootstrap!=null&&!bootstrap.IsShutdownComplete)await Task.Delay(25);
            if(s4QuitRequested&&!Application.isEditor)Application.Quit();
        }
        void OnDestroy()
        {
            Application.wantsToQuit-=S4ClientWantsToQuit;
            if(Network!=null&&Network.IsListening)Network.Shutdown();
            var bootstrap=GetComponent<S4WorldBootstrap>();
            if(S4WorldProfile&&bootstrap!=null&&!bootstrap.IsShutdownComplete)Debug.LogError("S4_UNEXPECTED_DESTROY_BEFORE_SURFACE_DRAIN");
        }
    }
}
