--- Mac65
+++ S4-rebased65
@@ -52,5 +52,6 @@
         public S1RuntimeMetrics Metrics { get; private set; }
         public string Status = "Вход через лаунчер";
-        public bool IsShutdownComplete => Network == null || !Network.IsListening;
+        public bool IsShutdownComplete => (Network == null || !Network.IsListening) && (!S4WorldProfile || GetComponent<S4WorldBootstrap>()==null || GetComponent<S4WorldBootstrap>().IsShutdownComplete);
+        bool s4ShutdownRunning,s4QuitRequested;
         public bool Detector { get; private set; }
         public bool MutantProjectionReady { get; private set; }
@@ -80,4 +81,7 @@
         public bool S3Blocking => GetComponent<S3Hud>()?.BlocksControl??false;
         string s3ServerId,s3AdmissionScope;
+        // Только чтение выданного admission: клиент не выбирает world/session/body.
+        public string S3ClientServerId => s3ServerId ?? "";
+        public string S3ClientAdmissionScope => s3AdmissionScope ?? "";
         public DevGame.S2.Communication.S2Communication Communication { get; private set; }
         public DevGame.S2.Communication.S2CommunicationOverlay CommunicationOverlay { get; private set; }
@@ -96,4 +100,5 @@
         void Start()
         {
+            if(S4WorldProfile&&!IsDedicated)Application.wantsToQuit+=S4ClientWantsToQuit;
             S2Controls.Load();
             Metrics = gameObject.AddComponent<S1RuntimeMetrics>(); Metrics.Game = this;
@@ -106,4 +111,6 @@
                 EnableSceneManagement = false, ForceSamePrefabs = true };
             Network.AddNetworkPrefab(playerPrefab);
+            var vehicleContent=GetComponent<S4VehicleContent>()??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED");
+            vehicleContent.RegisterPrefabs(Network,S4VehicleSettings.Initial(Guid.Empty));
             Network.OnClientDisconnectCallback += id => {
                 if (!IsDedicated && id == Network.LocalClientId) { pendingWeaponOperation=Guid.Empty;selected = false; Status = string.IsNullOrEmpty(Network.DisconnectReason) ? "Соединение с миром завершено" : Network.DisconnectReason; }
@@ -111,4 +118,5 @@
             Network.OnClientConnectedCallback += id => {
                 if (!IsDedicated && id == Network.LocalClientId) {
+                    if(S4WorldProfile)(GetComponent<S4WorldClientLifecycle>()??gameObject.AddComponent<S4WorldClientLifecycle>()).Bind(this,Guid.Parse(s3ServerId),s3AdmissionScope);
                     StartCommunication(null);
                     GetComponent<S3Hud>()?.Bind(Network,s3ServerId);
@@ -129,5 +137,5 @@
             Application.targetFrameRate = 60;
             preview = Camera.main;
-            if (!IsDedicated) { gameObject.AddComponent<S2Hud>().Game = this; gameObject.AddComponent<S3Hud>().Game=this; gameObject.AddComponent<S3SpawnPanel>().Game=this; var presentation = GetComponent<S2PresentationController>(); if(presentation!=null)presentation.Game=this; }
+            if (!IsDedicated) { gameObject.AddComponent<S2Hud>().Game = this; gameObject.AddComponent<S3Hud>().Game=this;if(S4WorldProfile)gameObject.AddComponent<S4ZoneClient>().Game=this; gameObject.AddComponent<S3SpawnPanel>().Game=this; var presentation = GetComponent<S2PresentationController>(); if(presentation!=null)presentation.Game=this; }
             SetArtifactVisible(false);
             if (detectorFeedback != null) detectorFeedback.gameObject.SetActive(false);
@@ -170,5 +178,5 @@
                 local.Game = this;
                 if(!controlsApplied){S2Controls.Current.ApplyTo(local.Avatar);controlsApplied=true;}
-                local.Avatar.Streaming = this;
+                local.Avatar.Streaming = S4WorldProfile ? GetComponent<S4WorldClientLifecycle>()?.Streaming : this;
                 UpdateMountedWeapon();
                 if(pendingWeaponOperation!=Guid.Empty){
@@ -201,5 +209,5 @@
                 Detector = local.DetectorActive.Value;
                 // Инвентарь S2 владеет отдельным окном и блокировкой ввода.
-                if (Input.GetKeyDown(S2Controls.Current.Detector)) local.Request(ExpeditionAction.ToggleDetector, Vector3.zero);
+                if (Input.GetKeyDown(S2Controls.Current.Detector)){if(S4WorldProfile)GetComponent<S4ZoneClient>()?.ToggleDetector();else local.Request(ExpeditionAction.ToggleDetector, Vector3.zero);}
                 if (Input.GetKeyDown(S2Controls.Current.Reload)){if(local.WeaponTemplate.Value==(int)S1ItemTemplate.M700)RequestWeapon(ExpeditionAction.LoadFixedRound,Vector3.zero);else local.Request(ExpeditionAction.ReloadMagazine,Vector3.zero);}
                 if(Input.GetKeyDown(S2Controls.Current.OperateBolt)&&local.WeaponTemplate.Value==(int)S1ItemTemplate.M700)RequestWeapon((S3BoltState)local.WeaponBolt.Value==S3BoltState.Open?ExpeditionAction.CloseBolt:ExpeditionAction.OpenBolt,Vector3.zero);
@@ -271,4 +279,5 @@
             s3ServerId=(string)envelope["server_id"];
             s3AdmissionScope=DevGame.S2.Communication.S2Communication.AdmissionScope((string)envelope["session_id"],(string)envelope["generation"]);
+            if(S4WorldProfile){if(!Guid.TryParse(s3ServerId,out var world)){Status="S4_WORLD_ID_REQUIRED";return;}(GetComponent<S4WorldBootstrap>()??throw new InvalidOperationException("S4_AUTHORED_BOOTSTRAP_REQUIRED")).Initialize(world,false);(GetComponent<S4PopulationContent>()??throw new InvalidOperationException("S4_POPULATION_CONTENT_REQUIRED")).ReadRoles(DevGame.S1.Zone.ZonePopulationProfiles.Create(),Network);(GetComponent<S4WorldPropContent>()??throw new InvalidOperationException("S4_WORLD_PROP_AUTHORED_CONTENT_REQUIRED")).Read(Network);}
             Network.NetworkConfig.ConnectionData = System.Text.Encoding.UTF8.GetBytes(envelope.ToString(Newtonsoft.Json.Formatting.None));
             // Первый локальный пакет ограничен loopback до подключения DTLS/release trust.
@@ -331,4 +340,6 @@
         {
             if (local == null || !local.Avatar.Ready.Value) return;
+            if (GetComponent<DevGame.S3.Presentation.S4PopulationClientBridge>()?.TryInteract() == true) return;
+            if (GetComponent<DevGame.S3.Presentation.S4VehicleClientBridge>()?.TryInteract() == true) return;
             Vector3 p = local.transform.position;
             if (S2WorldLayout.TraderDistance(p) < 3)
@@ -386,13 +397,39 @@
             if (local != null) GUI.Label(new Rect(Screen.width / 2f - 5, Screen.height / 2f - 12, 20, 24), "+");
         }
-        public void SetTargets(IReadOnlyList<Transform> targets) { }
+        public bool S4WorldProfile=>Array.IndexOf(Environment.GetCommandLineArgs(),"--s4-world")>=0;
+        public void SetTargets(IReadOnlyList<Transform> targets) { if(S4WorldProfile)GetComponent<S4SurfaceStreaming>()?.SetTargets(targets); }
         public bool IsCollisionReady(Vector3 position, float radius)
         {
             if(IsShutdownComplete)return false;
+            if(S4WorldProfile)return GetComponent<S4WorldBootstrap>()?.CollisionReady(S4InterestIndex.Surface,position,radius)??false;
             if(Mathf.Abs(position.x)+radius<45&&position.z-radius> -70&&position.z+radius<440)return true;
             return GetComponent<S3WorldPresentation>()?.IsRoomCollisionReady(position,radius)??false;
         }
-        public void BeginShutdown() { if (Network != null) Network.Shutdown(); }
-        void OnDestroy() { if (Network != null && Network.IsListening) Network.Shutdown(); }
+        public void BeginShutdown()
+        {
+            if(!S4WorldProfile){if(Network!=null)Network.Shutdown();return;}
+            if(IsDedicated)return; // Dedicated останавливает/сохраняет пользователей своим штатным Shutdown.
+            if(!s4ShutdownRunning){s4ShutdownRunning=true;_ = ShutdownS4Client();}
+        }
+        bool S4ClientWantsToQuit()
+        {
+            if(IsShutdownComplete)return true;
+            s4QuitRequested=true;BeginShutdown();return false;
+        }
+        async Task ShutdownS4Client()
+        {
+            GetComponent<S4WorldClientLifecycle>()?.StopUsers();
+            if(Network!=null)Network.Shutdown();
+            var bootstrap=GetComponent<S4WorldBootstrap>();bootstrap?.BeginShutdown();
+            while(bootstrap!=null&&!bootstrap.IsShutdownComplete)await Task.Delay(25);
+            if(s4QuitRequested&&!Application.isEditor)Application.Quit();
+        }
+        void OnDestroy()
+        {
+            Application.wantsToQuit-=S4ClientWantsToQuit;
+            if(Network!=null&&Network.IsListening)Network.Shutdown();
+            var bootstrap=GetComponent<S4WorldBootstrap>();
+            if(S4WorldProfile&&bootstrap!=null&&!bootstrap.IsShutdownComplete)Debug.LogError("S4_UNEXPECTED_DESTROY_BEFORE_SURFACE_DRAIN");
+        }
     }
 }
