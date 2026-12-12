using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S3Realm
        {
            public S3EconomyState Economy;
            public S3AuctionState Auction;
            public S3SocietyState Society;
            public S3StorageState Storage;
            public S3ProgressState Progress;
            public S3AdministrationState Administration;
            public S3SpawnState Spawn;
            public S4TerritoryState Territories;
            public S4VehicleState Vehicles;
            public S4ZoneState Zone;
            public S4ClimateState Climate;
            public S3Realm Copy()=>JsonConvert.DeserializeObject<S3Realm>(JsonConvert.SerializeObject(this));
            public object[] Documents()=>Zone==null?new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn,Territories,Vehicles}:new object[]{Economy,Auction,Society,Storage,Progress,Administration,Spawn,Territories,Vehicles,Zone,Climate};
        }
        static readonly string[] S3BaseDocumentNames={"economy","auction","society","storage","progress","administration","spawn","territories","vehicles"};
        static readonly string[] S4WorldDocumentNames={"economy","auction","society","storage","progress","administration","spawn","territories","vehicles","zone","climate"};
        string[] S3DocumentNames=>S4WorldEnabled?S4WorldDocumentNames:S3BaseDocumentNames;
        readonly Dictionary<string,long> s3Versions=new Dictionary<string,long>();
        readonly S3MainThreadLane s3Lane=new S3MainThreadLane(()=>Time.frameCount,System.Diagnostics.Stopwatch.GetTimestamp,System.Diagnostics.Stopwatch.Frequency);
        // Только main thread меняет очередь/владение. Отмена ticket потокобезопасно завершает лишь его Task.
        sealed class S3MainThreadLane
        {
            sealed class Ticket
            {
                public readonly TaskCompletionSource<bool> Completion=new TaskCompletionSource<bool>();
                public CancellationTokenRegistration Cancellation;
            }
            readonly Queue<Ticket> pending=new Queue<Ticket>();
            readonly Func<int> frame;
            readonly Func<long> clock;
            readonly long frameBudgetTicks;
            int mainThread,budgetFrame,yieldFrame;
            long spentTicks;
            bool held,pumping,reserved,yieldRequested,closed;

            public S3MainThreadLane(Func<int> frame,Func<long> clock,long frequency)
            {
                this.frame=frame??throw new ArgumentNullException(nameof(frame));
                this.clock=clock??throw new ArgumentNullException(nameof(clock));
                if(frequency<=0)throw new ArgumentOutOfRangeException(nameof(frequency));
                frameBudgetTicks=Math.Max(1,frequency/125); // 8 ms на добавленную передачу queued owners за кадр.
            }
            void Main()
            {
                int current=Thread.CurrentThread.ManagedThreadId;
                if(mainThread==0)mainThread=current;
                else if(mainThread!=current)throw new InvalidOperationException("S3_LANE_MAIN_THREAD_REQUIRED");
            }
            int RefreshBudget()
            {
                int current=frame();
                if(current!=budgetFrame){budgetFrame=current;spentTicks=0;}
                return current;
            }
            public Task WaitAsync(CancellationToken token)
            {
                if(SynchronizationContext.Current==null)throw new InvalidOperationException("S3_LANE_MAIN_CONTEXT_REQUIRED");
                Main();
                if(closed)return Task.FromCanceled(new CancellationToken(true));
                if(token.IsCancellationRequested)return Task.FromCanceled(token);
                if(!held&&!pumping&&!reserved&&pending.Count==0){held=true;return Task.CompletedTask;}
                var ticket=new Ticket();pending.Enqueue(ticket);
                if(token.CanBeCanceled)ticket.Cancellation=token.Register(()=>ticket.Completion.TrySetCanceled(token));
                return ticket.Completion.Task;
            }
            // S4 durable deadline использует ту же очередь: отменённый ticket не получает ownership.
            public async Task<bool> WaitAsync(TimeSpan timeout,CancellationToken token)
            {
                if(timeout==Timeout.InfiniteTimeSpan){await WaitAsync(token);return true;}
                if(timeout<TimeSpan.Zero)throw new ArgumentOutOfRangeException(nameof(timeout));
                using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    deadline.CancelAfter(timeout);
                    try{await WaitAsync(deadline.Token);return true;}
                    catch(OperationCanceledException) when(!token.IsCancellationRequested){return false;}
                }
            }
            // Events публикуют Session в вызывающем await-коде. Их обычный Release всегда оставляет fence.
            public void Release()=>ReleaseCore(false);
            // Только Request/Calendar: подтверждённые Session/Realm и cleanup уже опубликованы до вызова.
            public void ReleaseInline()=>ReleaseCore(true);
            void ReleaseCore(bool inline)
            {
                Main();
                if(!held)throw new InvalidOperationException("S3_LANE_RELEASE_WITHOUT_OWNER");
                held=false;reserved=true;
                if(closed){reserved=false;return;}
                if(!inline){yieldRequested=true;yieldFrame=frame();}
                if(pumping||!inline)return;
                Drain();
            }
            // LateUpdate идёт после Unity delayed tasks; same-frame calls не снимают publication/budget fence.
            public void Tick()
            {
                if(closed)return;
                Main();RefreshBudget();
                if(held||pumping||!reserved&&pending.Count==0)return;
                Drain();
            }
            void Drain()
            {
                if(pumping)return;
                pumping=true;reserved=true;
                try
                {
                    while(true)
                    {
                        int current=RefreshBudget();
                        if(closed){reserved=false;return;}
                        if(held){reserved=false;return;}
                        if(yieldRequested)
                        {
                            if(current==yieldFrame)return;
                            yieldRequested=false;
                        }
                        if(spentTicks>=frameBudgetTicks){yieldRequested=true;yieldFrame=current;return;}
                        while(pending.Count>0&&pending.Peek().Completion.Task.IsCanceled)
                        {var canceled=pending.Dequeue();canceled.Cancellation.Dispose();}
                        if(pending.Count==0){reserved=false;return;}
                        var ticket=pending.Dequeue();held=true;reserved=false;
                        long began=clock();
                        try
                        {
                            // Cancel до этой линейризации побеждает grant; cancel после неё не отзывает owner.
                            if(!ticket.Completion.TrySetResult(true)){held=false;reserved=true;}
                        }
                        finally
                        {
                            long elapsed=clock()-began;
                            if(elapsed>0)spentTicks=elapsed>=frameBudgetTicks-spentTicks?frameBudgetTicks:spentTicks+elapsed;
                            ticket.Cancellation.Dispose();
                        }
                        // Синхронный следующий owner вызывает Release внутри TrySetResult. Trampoline не растит stack.
                    }
                }
                finally{pumping=false;}
            }
            public void Close()
            {
                Main();
                if(closed)return;
                closed=true;reserved=false;yieldRequested=false;
                while(pending.Count>0)
                {var ticket=pending.Dequeue();ticket.Completion.TrySetCanceled(new CancellationToken(true));ticket.Cancellation.Dispose();}
                // Уже выданный owner освобождает свой permit в обычном finally.
            }
        }

        S3Realm s3Realm;
        bool s3Ready,s3MaintenanceRunning,s3WeaponCatalogPending;
        double s3NextMaintenance;
        int s3Queued;

        // Ограниченные замеры времени: без аргументов запросов, идентификаторов и сохранённых данных.
        enum S3TimingPart { RequestWait,RequestHold,Lookup,Resolve,LockWork,Apply,Commit,CalendarWait,CalendarHold,CalendarMaintain,PlayedCheckpoint,EventsWait,EventsHold,Projection,Spawns,Inventory,Availability,SendSerialize,SendDispatch,Navigation,PoseSave,Survival,StepS3,ProjectionRequestView,ProjectionRequestReply,ProjectionAdmission,ProjectionCalendar,ProjectionOther,LaneHandoff,ProjectionSetup,ProjectionSociety,ProjectionStorage,ProjectionTrade,ProjectionProgress,ProjectionAdministration,ProjectionDataEditors,ProjectionFinalBudget,Count }
        [Serializable] sealed class S3TimingRow { public string name;public long count;public double elapsed_ms_total,elapsed_ms_max; }
        [Serializable] sealed class S3TimingReport {
            public bool valid;public int queue_current,queue_max;public long queue_rejected,serialized_json_chars,serialized_json_utf8_bytes;
            public string lane_owner;public double lane_current_age_ms;public S3TimingRow[] parts;
            public int waiters_current;public long synchronous_waits,asynchronous_waits,handoff_frame_gaps_total,handoff_frame_gap_max;public bool handoff_pending;
        }
        readonly long[] s3TimingCounts=new long[(int)S3TimingPart.Count],s3TimingTicks=new long[(int)S3TimingPart.Count],s3TimingMaxTicks=new long[(int)S3TimingPart.Count];
        bool s3TimingValid=true;int s3TimingQueueMax,s3TimingOwner=-1;long s3TimingRejected,s3TimingJsonChars,s3TimingUtf8Bytes,s3TimingOwnedAt;
        int s3TimingWaiters,s3TimingReleasedFrame;bool s3TimingHandoffPending;long s3TimingReleasedAt,s3TimingSyncWaits,s3TimingAsyncWaits,s3TimingHandoffFrames,s3TimingHandoffFramesMax;
        static long S3TimingBegin()=>System.Diagnostics.Stopwatch.GetTimestamp();
        void S3TimingEnd(S3TimingPart part,long began) {
            try { long ticks=S3TimingBegin()-began;if(ticks<0){s3TimingValid=false;return;}int i=(int)part;
                unchecked{s3TimingCounts[i]++;s3TimingTicks[i]+=ticks;}if(ticks>s3TimingMaxTicks[i])s3TimingMaxTicks[i]=ticks;
            }catch(Exception){s3TimingValid=false;}
        }
        // Счётчики handoff наблюдают только передачу при уже ожидающих tasks, не свободное время lane.
        void S3TimingWaiting(Task wait){try{s3TimingWaiters++;if(wait.IsCompletedSuccessfully)unchecked{s3TimingSyncWaits++;}else unchecked{s3TimingAsyncWaits++;}}catch(Exception){s3TimingValid=false;}}
        void S3TimingOwn(S3TimingPart part,long began){
            s3TimingOwner=(int)part;s3TimingOwnedAt=began;
            try{if(s3TimingWaiters>0)s3TimingWaiters--;
                if(s3TimingHandoffPending){S3TimingEnd(S3TimingPart.LaneHandoff,s3TimingReleasedAt);long frames=Math.Max(0,Time.frameCount-s3TimingReleasedFrame);unchecked{s3TimingHandoffFrames+=frames;}if(frames>s3TimingHandoffFramesMax)s3TimingHandoffFramesMax=frames;s3TimingHandoffPending=false;}
            }catch(Exception){s3TimingValid=false;}
        }
        void S3TimingRelease(S3TimingPart part,long began){S3TimingEnd(part,began);s3TimingOwner=-1;s3TimingOwnedAt=0;
            try{s3TimingHandoffPending=s3TimingWaiters>0;s3TimingReleasedAt=S3TimingBegin();s3TimingReleasedFrame=Time.frameCount;}catch(Exception){s3TimingValid=false;s3TimingHandoffPending=false;}
        }
        void S3TimingReject(){unchecked{s3TimingRejected++;}}
        void S3TimingQueue(){if(s3Queued>s3TimingQueueMax)s3TimingQueueMax=s3Queued;}
        void S3TimingJson(int chars,int bytes){unchecked{s3TimingJsonChars+=chars;s3TimingUtf8Bytes+=bytes;}}
        S3TimingReport CaptureS3Timing() {
            try {
                double ms=1000d/System.Diagnostics.Stopwatch.Frequency;
                var report=new S3TimingReport{valid=s3TimingValid,queue_current=s3Queued,queue_max=Math.Max(s3Queued,s3TimingQueueMax),queue_rejected=s3TimingRejected,
                    serialized_json_chars=s3TimingJsonChars,serialized_json_utf8_bytes=s3TimingUtf8Bytes,
                    lane_owner=s3TimingOwner<0?"":((S3TimingPart)s3TimingOwner).ToString(),lane_current_age_ms=s3TimingOwnedAt==0?0:Math.Max(0,(S3TimingBegin()-s3TimingOwnedAt)*ms),
                    waiters_current=s3TimingWaiters,synchronous_waits=s3TimingSyncWaits,asynchronous_waits=s3TimingAsyncWaits,handoff_pending=s3TimingHandoffPending,handoff_frame_gaps_total=s3TimingHandoffFrames,handoff_frame_gap_max=s3TimingHandoffFramesMax,
                    parts=new S3TimingRow[(int)S3TimingPart.Count]};
                for(int i=0;i<report.parts.Length;i++){report.parts[i]=new S3TimingRow{name=((S3TimingPart)i).ToString(),count=s3TimingCounts[i],elapsed_ms_total=s3TimingTicks[i]*ms,elapsed_ms_max=s3TimingMaxTicks[i]*ms};s3TimingCounts[i]=s3TimingTicks[i]=s3TimingMaxTicks[i]=0;}
                s3TimingSyncWaits=s3TimingAsyncWaits=s3TimingHandoffFrames=s3TimingHandoffFramesMax=0;
                s3TimingQueueMax=s3Queued;s3TimingRejected=s3TimingJsonChars=s3TimingUtf8Bytes=0;return report;
            }catch(Exception){s3TimingValid=false;return null;}
        }

        sealed class S3Work
        {
            public Guid Actor,Operation;
            public long Now;
            public JObject Request,Detail=new JObject();
            public S3Realm Realm;
            public Dictionary<Guid,ExpeditionState> Characters=new Dictionary<Guid,ExpeditionState>();
            public Dictionary<Guid,long> Versions=new Dictionary<Guid,long>();
            public Dictionary<Guid,byte[]> Before=new Dictionary<Guid,byte[]>();
            public List<Session> Sessions=new List<Session>();
            public List<Guid> OfflineLocks=new List<Guid>();
            public List<Guid> CorpseLocks=new List<Guid>();
            public List<EntityWrite> AdditionalEntities=new List<EntityWrite>();
            public List<GameObject> Reservations=new List<GameObject>();
            public List<Guid> S4CollisionPins=new List<Guid>();
            public Dictionary<Guid,Guid> S4BeforeRooms=new Dictionary<Guid,Guid>();
            public HashSet<Guid> RequiredCharacterWrites=new HashSet<Guid>();
            public S4TerritoryContext S4Context;
            public bool S3AcknowledgedAdopted;
            public bool S4MenuDurableAcknowledged;
            public WorldTransactionResult S4MenuDurableResult;
            public long S4AdvancedThrough=-1;
            public List<S4TerritoryNotice> S4Notices=new List<S4TerritoryNotice>();
            public S4VehicleCommitPlan S4Vehicles;
            public bool S4VehicleAcquisition,S4ResourceMutation;
            public S4ResourceHold S4ResourceFence;
            public List<GameObject> S4AcquisitionReservations;
            public S4VehicleQuote VehicleConfirmation;
            public S4VehicleSettings VehicleRequestSettings;
            public S4VehicleRequestFence VehicleRequestFence;
            public string Message="Сохранено";
        }
        Guid S3Entity(string name)=>S1InventoryCatalog.DeterministicId(worldId,"s3-"+name);
        static string S3Json(object value)=>JsonConvert.SerializeObject(value,Formatting.None);
        static byte[] S3Bytes(object value)=>Encoding.UTF8.GetBytes(S3Json(value));
        static string S3Hash(string value){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();}
        static T S3Decode<T>(WorldEntityRecord record) where T:class
        {
            if(record==null)return default;
            if(record.Tombstone||record.FormatVersion!=1)throw new InvalidOperationException("S3_WORLD_DOCUMENT_FORMAT");
            return JsonConvert.DeserializeObject<T>(Encoding.UTF8.GetString(record.Payload))??throw new InvalidOperationException("S3_WORLD_DOCUMENT_EMPTY");
        }
        async Task RestoreS3World()
        {
            var records=new List<WorldEntityRecord>();
            foreach(var name in S3DocumentNames){var record=await store.ReadEntityAsync(worldId,S3Entity(name),lifetime.Token);if(record!=null&&record.Kind!="s3-"+name)throw new InvalidOperationException("S3_WORLD_DOCUMENT_KIND");records.Add(record);s3Versions[name]=record?.Version??0;}
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            s3Realm=CreateS3Realm(records,now);
            await ImportS2TradingStock(records[0]==null,now);
            await RestoreS3Deadlines();
            await RestoreS4Territories();
            await RestoreS4Vehicles(game.GetComponent<S4VehicleContent>()??throw new InvalidOperationException("S4_VEHICLE_CONTENT_REQUIRED"),
                game.GetComponent<S4SurfaceStreaming>()??throw new InvalidOperationException("S4_VEHICLE_STREAMING_REQUIRED"));
            s3Ready=true;
            await RecoverS3EventReservations();
        }
#if DEVELOPMENT_BUILD || UNITY_EDITOR
        const string S3WrongWorldPurpose="devgame-s3-qa-v1",S3WrongWorldMarker="s3-wrong-world-view-v1",S3WrongWorldDefaultServer="75e6925e-44e7-4786-9a25-6cb21ff6f904";
        static readonly object s3WrongWorldTraceGate=new object();
        static readonly Dictionary<string,double> s3WrongWorldTraceLast=new Dictionary<string,double>(StringComparer.Ordinal);
        static int s3WrongWorldTraceSequence;
        static string S3WrongWorldEnv(string key)=>Environment.GetEnvironmentVariable(key)??"";
        // Readonly QA-наблюдение только уже отвергнутого namespace; не меняет response/authority.
        void ObserveS3WrongWorldProbe(Session session,JObject request)
        {
            try
            {
                if(!Debug.isDebugBuild||S3WrongWorldEnv("DEVGAME_SYNTHETIC_TEST")!="1"||S3WrongWorldEnv("DEVGAME_S3_QA_WRONG_WORLD_TRACE")!="1"||
                    S3WrongWorldEnv("DEVGAME_S3_QA_PURPOSE")!=S3WrongWorldPurpose||S3WrongWorldEnv("DEVGAME_S3_QA_RUN_NAME")!="t3-r1"||
                    S3WrongWorldEnv("DOTNET_ENVIRONMENT")!="Development"||Array.IndexOf(Environment.GetCommandLineArgs(),"--s1-server")<0||
                    !CurrentS3Admission(session)||game.Network.NetworkConfig.ProtocolVersion!=204)return;
                string common=S3WrongWorldEnv("DEVGAME_COMMON_URL");
                if(common!="http://host.docker.internal:5280"&&common!="http://127.0.0.1:5280")return;
                string run=S3WrongWorldEnv("DEVGAME_S3_QA_RUN_ID"),expected=worldId.ToString("D"),supplied=(string)request["server"];
                if(!System.Text.RegularExpressions.Regex.IsMatch(run,"^[0-9a-f]{32}$")||run==new string('0',32)||
                    worldId==Guid.Empty||expected==S3WrongWorldDefaultServer||serverId!=expected||S3WrongWorldEnv("DEVGAME_S3_QA_SERVER_ID")!=expected||
                    S3WrongWorldEnv("DEVGAME_WORLD_ID")!=expected||S3WrongWorldEnv("DEVGAME_SERVER_ID")!=expected)return;
                string foreign=S3WrongWorldEnv("DEVGAME_S3_QA_FOREIGN_SERVER_ID");
                if(!Guid.TryParseExact(foreign,"D",out var foreignId)||foreignId==Guid.Empty||foreignId==worldId||
                    foreignId.ToString("D")!=foreign||foreign==S3WrongWorldDefaultServer||supplied!=foreign)return;
                var args=request["args"] as JObject;
                if(request.Count!=4||(string)request["action"]!="view"||args==null||args.Count!=2||
                    args["qaNamespaceProbe"]?.Type!=JTokenType.String||(string)args["qaNamespaceProbe"]!=S3WrongWorldMarker||
                    args["qaRunId"]?.Type!=JTokenType.String||(string)args["qaRunId"]!=run||
                    !Guid.TryParseExact((string)request["operation"],"D",out var operation)||operation==Guid.Empty||
                    operation.ToString("D")!=(string)request["operation"])return;
                string actorHash=S3Hash("s3-qa-wrong-world-actor-v1:"+run+":"+expected+":"+session.Character.ToString("D"));
                double real=Time.realtimeSinceStartupAsDouble;
                lock(s3WrongWorldTraceGate)
                {
                    if(s3WrongWorldTraceSequence>=32||s3WrongWorldTraceLast.TryGetValue(actorHash,out double last)&&real-last<1)return;
                    s3WrongWorldTraceLast[actorHash]=real;
                    var row=new JObject{["purpose"]=S3WrongWorldPurpose,["run_id"]=run,["profile"]=S1Game.Version,["protocol"]=204,
                        ["sequence"]=++s3WrongWorldTraceSequence,["unix_ms"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        ["operation"]=operation.ToString("D"),["actor_hash"]=actorHash,["expected_world_hash"]=S3Hash("s3-qa-world-v1:"+expected),
                        ["supplied_world_hash"]=S3Hash("s3-qa-world-v1:"+supplied),["code"]="namespace_rejected"};
                    Debug.Log("S3_QA_NAMESPACE_TRACE "+row.ToString(Formatting.None));
                }
            }
            catch(Exception){ } // Диагностика не заменяет прежний silent return ни при какой ошибке.
        }
#endif
#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)
        readonly object s3AuctionRaceTraceGate=new object();
        int s3AuctionRaceTraceSequence;
        void ObserveS3AuctionRace(Session session,Guid operation,JObject request,string phase)
        {
            try{
                string E(string key)=>Environment.GetEnvironmentVariable(key)??"";
                if(E("DEVGAME_S3_QA_AUCTION_RACE_TRACE")!="1"||E("DEVGAME_SYNTHETIC_TEST")!="1"||
                    E("DEVGAME_S3_QA_PURPOSE")!="devgame-s3-qa-v1"||E("DEVGAME_S3_QA_RUN_NAME")!="t3-r1"||
                    E("DOTNET_ENVIRONMENT")!="Development"||!Debug.isDebugBuild||S1Game.Version!="s3.0.0-dev"||
                    Array.IndexOf(Environment.GetCommandLineArgs(),"--s1-server")<0||game?.Network?.NetworkConfig==null||
                    game.Network.NetworkConfig.ProtocolVersion!=204)return;
                string common=E("DEVGAME_COMMON_URL");
                if(common!="http://host.docker.internal:5280"&&common!="http://127.0.0.1:5280")return;
                string run=E("DEVGAME_S3_QA_RUN_ID"),world=worldId.ToString("D");
                if(!Guid.TryParseExact(run,"N",out var runGuid)||runGuid==Guid.Empty||runGuid.ToString("N")!=run||
                    worldId==Guid.Empty||world==S3WrongWorldDefaultServer||serverId!=world||
                    E("DEVGAME_S3_QA_SERVER_ID")!=world||E("DEVGAME_WORLD_ID")!=world||E("DEVGAME_SERVER_ID")!=world)return;
                var pairs=new Dictionary<Guid,Guid>();
                foreach(string role in new[]{"11","12"}){
                    string op=E("DEVGAME_S3_QA_RACE_OP"+role),actor=E("DEVGAME_S3_QA_RACE_ACTOR"+role);
                    if(!Guid.TryParseExact(op,"D",out var opId)||opId==Guid.Empty||opId.ToString("D")!=op||
                        !Guid.TryParseExact(actor,"D",out var actorId)||actorId==Guid.Empty||actorId.ToString("D")!=actor||
                        actor==E("DEVGAME_WORLD_OWNER_CHARACTER_ID")||pairs.ContainsKey(opId)||pairs.ContainsValue(actorId))return;
                    pairs.Add(opId,actorId);
                }
                if(session==null||!pairs.TryGetValue(operation,out var expectedActor)||session.Character!=expectedActor||
                    request==null||request.Count!=4||(string)request["server"]!=world||
                    (string)request["operation"]!=operation.ToString("D")||(string)request["action"]!="auction-buy")return;
                var args=request["args"] as JObject;
                if(args==null||args.Count!=2||args["lot"]?.Type!=JTokenType.String||args["version"]?.Type!=JTokenType.Integer||
                    !Guid.TryParseExact((string)args["lot"],"D",out var lot)||lot==Guid.Empty||lot.ToString("D")!=(string)args["lot"]||
                    (long)args["version"]<1)return;
                lock(s3AuctionRaceTraceGate){
                    if(s3AuctionRaceTraceSequence>=12)return;
                    var row=new JObject{["purpose"]="devgame-s3-qa-v1",["run_id"]=run,["profile"]=S1Game.Version,["protocol"]=204,
                        ["sequence"]=++s3AuctionRaceTraceSequence,["unix_ms"]=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                        ["server_monotonic"]=Time.realtimeSinceStartupAsDouble,["operation"]=operation.ToString("D"),
                        ["actor_hash"]=S3Hash("s3-qa-auction-race-actor-v1:"+run+":"+world+":"+session.Character.ToString("D")),
                        ["lot_hash"]=S3Hash("s3-qa-auction-race-lot-v1:"+run+":"+world+":"+lot.ToString("D")),
                        ["version"]=(long)args["version"],["payload_sha256"]=S3Hash(request.ToString(Formatting.None)),
                        ["phase"]=phase,["queue_depth_before"]=s3Queued};
                    Debug.Log("S3_QA_AUCTION_RACE_TRACE "+row.ToString(Formatting.None));
                }
            }catch(Exception){ } // Наблюдение никогда не меняет request/экономику/lane/ACK.
        }
#endif
        void InstallS3Messages()
        {
            InstallS3DocumentAcknowledgements();
            game.Network.CustomMessagingManager.RegisterNamedMessageHandler("s3-command",(sender,reader)=>{
                if(!s3Ready||!sessions.TryGetValue(sender,out var session)||session.Closing||session.State==null||session.Player==null||session.Authority==null||!session.Authority.IsActive(Time.realtimeSinceStartupAsDouble))return;
                if(reader.Length-reader.Position>32768)return;
                JObject request=null;Guid operation=Guid.Empty;
                try{reader.ReadValueSafe(out string json);if(json==null||json.Length>12000)return;request=JObject.Parse(json);
                    if((string)request["server"]!=serverId||!Guid.TryParse((string)request["operation"],out operation)||operation==Guid.Empty){
#if DEVELOPMENT_BUILD || UNITY_EDITOR
                        if((string)request["server"]!=serverId)ObserveS3WrongWorldProbe(session,request);
#endif
                        return;
                    }
                    if((string)request["action"]=="population-harvest-hold"){ReceiveS4PopulationHold(session,operation,request);return;}
                    if(Time.realtimeSinceStartupAsDouble<session.NextS3Message)return;
                    session.NextS3Message=Time.realtimeSinceStartupAsDouble+.15;
                    if((string)request["action"]!="view"){
                        if(Time.realtimeSinceStartupAsDouble<session.NextIntent)return;
                        session.NextIntent=Time.realtimeSinceStartupAsDouble+.15;
                    }
                    TraceSurvivalCooldownQa(session.Player,operation.ToString("D"),(string)request["action"]=="view");
                    if(s3Queued>=64){S3TimingReject();SendS3(session,IsS4PopulationCommand((string)request["action"])?S4PopulationQueueReply(session,operation,"Мир занят. Повторите действие"):S4MenuQueueReply(session,operation,request,"Мир занят. Повторите действие"));return;}
#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)
                    ObserveS3AuctionRace(session,operation,request,"enqueue");
#endif
                    var vehicleFence=CaptureS4VehicleRequestFence(session,request);
                    s3Queued++;S3TimingQueue();
                    if(IsS4PopulationCommand((string)request["action"]))_ = RunS4PopulationRequest(session,operation,request);
                    else if(IsS4ZoneCommand((string)request["action"]))_ = RunS4ZoneRequest(session,operation,request);
                    else _ = RunS3Request(session,operation,request,vehicleFence);
                }catch(Exception e){
                    if(operation!=Guid.Empty&&IsS4VehicleRequestAction((string)request?["action"]))
                        SendS3(session,new JObject{["operation"]=operation.ToString("D"),["error"]=e is InvalidOperationException?HumanS4VehicleReason(e.Message):"Недопустимая команда транспорта"});
                    else if(operation!=Guid.Empty&&IsS4MenuCommand((string)request?["action"]))
                    {try{SendS3(session,S4MenuQueueReply(session,operation,request,"Операция не подтверждена. Повторите с тем же идентификатором"));}catch(Exception){}}
                    else SendS3(session,new JObject{["error"]="Недопустимая команда"});}
            });
        }
        Task RunS3Request(Session actor,Guid operation,JObject request,bool s4BoundaryHeld)
            =>RunS3Request(actor,operation,request,null,s4BoundaryHeld);
        async Task RunS3Request(Session actor,Guid operation,JObject request,S4VehicleRequestFence vehicleFence=null,bool s4BoundaryHeld=false)
        {
            if(!s4BoundaryHeld&&IsS4VehicleAcquisitionCommit((string)request["action"]))
            {await RunS4VehicleAcquisitionRequest(actor,operation,request,vehicleFence);return;}
            if(!s4BoundaryHeld&&S4WorldEnabled&&IsS4WorldEdit((string)request["action"]))
            {await RunS4WorldEdit(actor,operation,request);return;}
            if(!await PrepareS4RequestPhysics(actor,operation,request)){s3Queued--;return;}
            long timingWait=S3TimingBegin();
            try{var timingLaneWait=s3Lane.WaitAsync(lifetime.Token);S3TimingWaiting(timingLaneWait);await timingLaneWait;S3TimingEnd(S3TimingPart.RequestWait,timingWait);}
            catch(OperationCanceledException){ReleaseS4RequestPhysics(operation);s3Queued--;return;}
            long timingHold=S3TimingBegin();S3TimingOwn(S3TimingPart.RequestHold,timingHold);
#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)
            ObserveS3AuctionRace(actor,operation,request,"lane_start");
#endif
            S3Work work=null;bool acknowledgedReplay=false;string acknowledgedMessage=null;
            try{
                if(stopping||s3AcknowledgementQuarantined||actor.Closing||actor.Player==null||!actor.Authority.IsActive(Time.realtimeSinceStartupAsDouble))return;
                string action=(string)request["action"]??"";
                if(action.Length>64)throw new InvalidOperationException("Неизвестное действие");
                if(action=="vehicle-market"||action=="vehicle-buy-quote")
                {RequireS4VehicleRequestFence(actor,vehicleFence);RunS4VehicleAcquisitionView(actor,operation,request);return;}
                if(action=="vehicle-control-view"||action=="vehicle-inspect-view"||action=="vehicle-quote")
                {RequireS4VehicleRequestFence(actor,vehicleFence);RunS4VehiclePrivateView(actor,operation,request);return;}
                if(action=="vehicle-cargo-view"){
                    if(!CurrentS3Admission(actor))return;
                    RequireS4VehicleRequestFence(actor,vehicleFence);
                    SendS3(actor,new JObject{["operation"]=operation.ToString("D"),["type"]="vehicle-cargo",["detail"]=ProjectS4VehicleCargo(actor,S3Id(S3Args(request),"vehicle"))});return;
                }
                if(action=="view"){BindS3ClientProjection(actor,request);SendS3(actor,ProjectS3(actor,operation,S3TimingPart.ProjectionRequestView));return;}
                if(action=="territory-view"){BindS4TerritoryView(actor,S3Args(request));SendS3(actor,ProjectS4MenuPage(actor,operation));return;}
                if(IsS4MenuCommand(action)){await RunS4MenuCommand(actor,operation,request);return;}
                string intent=S3Hash(request.ToString(Formatting.None));
                RejectS3DocumentOperationReuse(operation,action);
                long timingStage=S3TimingBegin();var previous=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);S3TimingEnd(S3TimingPart.Lookup,timingStage);
                if(previous!=null){var old=JObject.Parse(Encoding.UTF8.GetString(previous.Result));if(previous.ActorCharacterId!=actor.Character||(string)old["kind"]!="S3_INTENT_1"||(string)old["intent"]!=intent)throw new InvalidOperationException("Идентификатор операции уже принадлежит другому действию");acknowledgedReplay=true;acknowledgedMessage=(string)old["message"];await ReloadS3EventCommit(previous.Characters.Select(v=>v.Id),previous,operation);var replay=ProjectS3(actor,operation,S3TimingPart.ProjectionRequestReply);replay["message"]=(string)old["message"];replay["replayed"]=true;if(old["vehicleAcquisition"] is JObject acquisition)replay["detail"]=new JObject{["vehicleAcquisition"]=acquisition.DeepClone()};if(action=="admin-corpse-scope-resolve")await RefreshResolvedCorpse(S3Id(S3Args(request),"corpse"));if(action=="admin-reveal")replay["detail"]=new JObject{["anonymous_author"]=await ReplayS3AnonymousReveal(actor,operation,request)};SendS3(actor,S4WorldEditReply(request,operation,replay,"Accepted"));return;}
                if(action=="show-documents"){ShowS3OwnDocuments(actor,operation,request,intent);return;}
                // Исходный точный request hash/receipt проверен выше, ДО lookup/expiry token.
                if(vehicleFence!=null)RequireS4VehicleRequestFence(actor,vehicleFence);
                S4VehicleQuote vehicleConfirmation=null;
                var vehicleRequest=request;
                if(action=="vehicle-confirm")vehicleRequest=ResolveS4VehicleConfirmation(actor,request,out vehicleConfirmation);
                if(action=="vehicle-buy-confirm")vehicleRequest=ResolveS4VehiclePurchaseConfirmation(actor,request,out vehicleConfirmation);
                timingStage=S3TimingBegin();var resolved=await ResolveS3Request(vehicleRequest);S3TimingEnd(S3TimingPart.Resolve,timingStage);
                var affected=S3AffectedCharacters(actor.Character,resolved).Append(actor.Character).Distinct().ToArray();
                PrepareS4VehicleRequest(resolved);
                timingStage=S3TimingBegin();work=await LockS3Work(actor.Character,operation,resolved,affected);S3TimingEnd(S3TimingPart.LockWork,timingStage);
                work.VehicleConfirmation=vehicleConfirmation;work.VehicleRequestFence=vehicleFence;
                if(vehicleFence!=null)RequireS4VehicleRequestFence(actor,vehicleFence);
                timingStage=S3TimingBegin();bool readOnly=await ApplyS3Command(work);S3TimingEnd(S3TimingPart.Apply,timingStage);
                if(!readOnly){
                    if(actor.Closing||!actor.Authority.IsActive(Time.realtimeSinceStartupAsDouble))throw new InvalidOperationException("Сессия завершена до подтверждения");
                    timingStage=S3TimingBegin();await CommitS3Work(work,intent);S3TimingEnd(S3TimingPart.Commit,timingStage);
                }
                if(work.S4MenuDurableAcknowledged&&s3AcknowledgementQuarantined){SendS3AcknowledgedTerminal(actor,operation,request,work,work.S4MenuDurableResult?.Replayed??false,work.Message);return;}
                var reply=ProjectS3(actor,operation,S3TimingPart.ProjectionRequestReply);if(work.Detail["transfer"] is JObject transfer){transfer.Remove("SenderId");transfer.Remove("RecipientId");}if(work.Detail["trade"] is JObject trade)trade.Remove("ActorId");reply["detail"]=work.Detail;reply["message"]=work.Message;SendS3(actor,S4WorldEditReply(request,operation,reply,"Accepted",work));
            }catch(Exception error) when(work?.S4MenuDurableAcknowledged==true||acknowledgedReplay)
            {QuarantineS3Acknowledgement(operation,error);SendS3AcknowledgedTerminal(actor,operation,request,work,acknowledgedReplay||work?.S4MenuDurableResult?.Replayed==true,work?.Message??acknowledgedMessage);}
            catch(InvalidOperationException e){SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]=e.Message},"Rejected",work));}
            catch(DBConcurrencyException){SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]="Объект изменился. Обновите окно и подтвердите заново"},"Rejected",work));}
            catch(OperationCanceledException){}
            catch(Exception e){Debug.LogWarning("S3_REQUEST_FAILED "+e.GetType().Name);SendS3(actor,S4WorldEditReply(request,operation,new JObject{["operation"]=operation.ToString("D"),["error"]="Операция не подтверждена. Повторите с тем же идентификатором"},"RetrySameOperation",work));}
            finally{
#if UNITY_SERVER && (DEVELOPMENT_BUILD || UNITY_EDITOR)
                ObserveS3AuctionRace(actor,operation,request,"terminal");
#endif
                try
                {
                    if(!s4WorldEditQuarantined){UnlockS3Work(work);if(!s3AcknowledgementQuarantined)ReleaseS4RequestPhysics(operation);}
                }
                catch(Exception error) when(work?.S4MenuDurableAcknowledged==true||acknowledgedReplay){QuarantineS3Acknowledgement(operation,error);}
                finally
                {
                    s3Queued--;
                    // Async lane ownership is released; quarantined Busy/physics fences stay held.
                    if(!s4WorldEditQuarantined||s3AcknowledgementQuarantined)
                    {S3TimingRelease(S3TimingPart.RequestHold,timingHold);if(s3AcknowledgementQuarantined)s3Lane.Release();else s3Lane.ReleaseInline();}
                }}
        }
        async Task<S3Work> LockS3Work(Guid actor,Guid operation,JObject request,IEnumerable<Guid> affected)
        {
            if(S4WorldCaptureRequested)throw new InvalidOperationException("Мир занят. Повторите действие");
            var ids=affected.Where(id=>id!=Guid.Empty).Distinct().OrderBy(id=>id).ToArray();
            if(ids.Length<1||ids.Length>WorldTransaction.MaximumCharacters)throw new InvalidOperationException("Слишком много участников одной операции");
            CaptureS4VehiclesBeforeWork(ids);
            var work=new S3Work{Actor=actor,Operation=operation,Request=request,Now=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),Realm=s3Realm.Copy()};
            try{
                // Единственный Unity main thread захватывает все блокировки без await между проверкой и установкой.
                while(true){
                    if(ids.Any(BodyAdmissionReserved))throw new InvalidOperationException("Участник входит в мир. Повторите позже");
                    var online=ids.Select(id=>sessions.Values.FirstOrDefault(s=>s.Character==id&&s.State!=null)).Where(s=>s!=null).ToArray();
                    if(!sessions.Values.Any(s=>ids.Contains(s.Character)&&(s.Busy||HasQueuedCombat(s)||s.Freezing))&&!ids.Any(stockActorLocks.Contains)){
                        foreach(var s in online){s.Busy=true;if(s.Player!=null)s.Player.Avatar.ServerMovementAllowed=false;work.Sessions.Add(s);}
                        foreach(var id in ids.Except(online.Select(s=>s.Character))){stockActorLocks.Add(id);work.OfflineLocks.Add(id);}
                        break;
                    }
                    throw new InvalidOperationException("Участник занят другим действием. Повторите позже");
                }
                foreach(var id in ids){
                    var live=work.Sessions.FirstOrDefault(s=>s.Character==id);ExpeditionState state;long version;
                    if(live!=null){state=live.State.Copy();if(live.Player!=null)Capture(live,state);version=live.Version;}
                    else{var saved=await store.LoadAsync(worldId,id,lifetime.Token);if(saved==null)throw new InvalidOperationException("Персонаж отсутствует в этом мире");state=ExpeditionState.Decode(saved.State);version=saved.Version;}
                    if(state.CharacterId!=id)throw new InvalidOperationException("S3_CHARACTER_NAMESPACE");
                    if(S4WorldEnabled)S4ZoneArtifactRules.Bind(state,S4Profile(work.Realm).Zone());
                    work.Characters.Add(id,state);work.Versions.Add(id,version);work.Before.Add(id,state.Encode());work.S4BeforeRooms[id]=CurrentBunkerId(s3Realm,id);
                }
                return work;
            }catch{UnlockS3Work(work);throw;}
        }
        void UnlockS3Work(S3Work work)
        {if(work==null||s3AcknowledgementQuarantined)return;try{foreach(var reservation in work.Reservations){if(reservation==null)continue;foreach(var collider in reservation.GetComponents<Collider>())collider.enabled=false;Destroy(reservation);}foreach(var s in work.Sessions){s.Busy=false;if(s.Player!=null)s.Player.Project(s.State,s.Player.Message.Value.ToString());}foreach(var id in work.OfflineLocks)stockActorLocks.Remove(id);foreach(var id in work.CorpseLocks)busyEntities.Remove(id);AbortS4VehicleWork(work);ProjectS4VehicleSeatsAfterUnlock(work);ReleaseS4WorkPins(work);}catch(Exception error) when(work.S4MenuDurableAcknowledged){QuarantineS3Acknowledgement(work.Operation,error);}}
        async Task CommitS3Work(S3Work work,string intent)
        {
            StageS4FactoryArtifactMetadata(work);
            ValidateS4VehicleCommit(work);
            S4TerritoryRules.Validate(work.Realm.Territories,work.Realm.Society);
            ApplyS3CompletionSpawnRights(work);
            var resourceMutation=await PrepareS3ResourceCustody(work);
            await PrepareS3History(work);
            var characterWrites=new List<CharacterWrite>();
            foreach(var pair in work.Characters){byte[] data=pair.Value.Encode();if(pair.Key==work.Actor||work.RequiredCharacterWrites.Contains(pair.Key)||!data.SequenceEqual(work.Before[pair.Key]))characterWrites.Add(new CharacterWrite(pair.Key,work.Versions[pair.Key],ExpeditionState.Format,data));}
            var entities=new List<EntityWrite>();var before=s3Realm.Documents();var after=work.Realm.Documents();
            for(int i=0;i<S3DocumentNames.Length;i++)if((i==0&&s3WeaponCatalogPending)||s3Versions[S3DocumentNames[i]]==0||S3Json(before[i])!=S3Json(after[i]))entities.Add(new EntityWrite(S3Entity(S3DocumentNames[i]),"s3-"+S3DocumentNames[i],s3Versions[S3DocumentNames[i]],1,S3Bytes(after[i])));
            entities.AddRange(work.AdditionalEntities);
            var outcome=new JObject{["kind"]="S3_INTENT_1",["intent"]=intent,["message"]=work.Message};
            if(work.S4VehicleAcquisition)outcome["vehicleAcquisition"]=work.Detail["vehicleAcquisition"].DeepClone();
            var receipt=S3Bytes(outcome);
            var request=PrepareCorpseScopes(new WorldTransaction(worldId,work.Actor,work.Operation,characterWrites,entities,receipt,resourceMutation),s3Realm.Storage,work.Characters);
            if(work.VehicleRequestFence!=null)RequireS4VehicleRequestFence(work.Sessions.Single(s=>s.Character==work.Actor),work.VehicleRequestFence);
            WorldTransactionResult result;
            if(work.S4ResourceFence!=null)RequireS4ResourceFence(work.S4ResourceFence);
            var acknowledgement=PrepareS3Acknowledgement(request,work,CaptureS3AcknowledgementScope(request.Characters.Select(c=>c.CharacterId),work.Sessions));
            try{result=await CommitWorldDurableAsync(request,lifetime.Token);}
            catch(Exception error)when((work.S4VehicleAcquisition||work.S4ResourceMutation)&&(error is OperationCanceledException||UncertainStoreFailure(error)))
            {if(work.S4ResourceMutation)QuarantineS4WorldResources();else QuarantineS4VehicleAcquisition();throw;}
            work.S4MenuDurableAcknowledged=true; // До публикации/presentation/Complete: durable ACK уже получен.
            work.S4MenuDurableResult=result;
            var adopted=AdoptS3Acknowledgement(acknowledgement,result);
            // Replay того же immutable request также подтверждает исход при потере ответа commit.
            try
            {
                if(s4WorldEditQuarantined)throw new InvalidOperationException("S4_ADMIN_COMMIT_RECOVERY_REQUIRED");
                FaultS3AcknowledgedPublication(work.Operation,result.Replayed,"work",adopted);
                PublishS4ZoneClimateAfterAck();
                ReleaseS4AcquisitionReservationsAfterAck(work);
                CompleteS4VehicleCommit(work);
                PresentS3Geometry(s3Realm); // Durable realm уже принят; новое помещение создаётся до physical transfer.
                foreach(var live in adopted.Online){var saved=result.Characters.Single(v=>v.Id==live.Character);
                    var next=work.Characters[saved.Id];var previous=ExpeditionState.Decode(work.Before[saved.Id]);bool moved=Math.Abs(next.X-previous.X)>.1f||Math.Abs(next.Y-previous.Y)>.1f||Math.Abs(next.Z-previous.Z)>.1f;
                    bool spaceChanged=BindS4CommittedSpace(live);
                    bool actorSpawnSelection=saved.Id==work.Actor&&(string)work.Request["action"]=="spawn-select";
                    if(actorSpawnSelection){arrivalChosenThisRun.Add(saved.Id);if(live.Player!=null)live.Player.ArrivalSelectionAllowed.Value=false;}
                    bool system=(string)work.Request["action"]=="played-time"||((string)work.Request["action"]??"").StartsWith("calendar-",StringComparison.Ordinal);
                    AcceptSurvivor(live,next,saved.Version,system?live.Player?.Message.Value.ToString()??"":saved.Id==work.Actor?work.Message:"Имущество обновлено");
                    if(live.Player!=null&&(moved||spaceChanged||(actorSpawnSelection&&!live.Player.Avatar.Ready.Value)))live.Player.Avatar.SetServerState(new Vector3(next.X,next.Y,next.Z),next.Health);
                }
                PresentS3Geometry(s3Realm);
                CompleteS4WorldTransfer(work);
                SyncS3CommunicationMemberships();
                CompleteS4TerritoryCommit(work);
                if(resourceMutation!=null){var r=resourceMutation;var formed=field!=null&&field.Generation==r.ExpectedGeneration?field.PreparedEventId:null;field=new WorldResourceSnapshot(r.Key,r.ExpectedGeneration,r.ExpectedItemId,r.Kind==WorldResourceMutationKind.TransferOwnership?(Guid?)r.NewOwnerCharacterId:r.ExpectedOwnerCharacterId,r.Kind==WorldResourceMutationKind.TransferOwnership?WorldResourceState.Owned:WorldResourceState.Consumed,formed);if(game.Network.IsListening)BroadcastField();}
                await RefreshS4VehicleCorpsesAfterAck(work);
                await RefreshResolvedCorpses(work);
            }
            catch(Exception error){QuarantineS3Acknowledgement(work.Operation,error);}
        }
        void SendS3(Session session,JObject message)
        {
            if(session?.Player==null||session.Closing||!game.Network.IsListening)return;
            JObject s4Terminal=message["territoryCommand"] is JObject?S4MenuTerminalOnly(message):null;
            try{SanitizeS3CommunicationReply(session,message);}
            catch(Exception) when(s4Terminal!=null){message=s4Terminal;}
            long timingSerialize=S3TimingBegin();message["server"]=serverId;string json;
            try{json=message.ToString(Formatting.None);}
            catch(Exception) when(s4Terminal!=null){message=s4Terminal;json=message.ToString(Formatting.None);}
            int utf8Bytes=Encoding.UTF8.GetByteCount(json);int size=utf8Bytes*2+32;
            if(size>512000){
                if(s4Terminal==null){S3TimingJson(json.Length,utf8Bytes);S3TimingEnd(S3TimingPart.SendSerialize,timingSerialize);Debug.LogWarning("S3_PROJECTION_LIMIT");return;}
                message=s4Terminal;json=message.ToString(Formatting.None);utf8Bytes=Encoding.UTF8.GetByteCount(json);size=utf8Bytes*2+32;
            }
            S3TimingJson(json.Length,utf8Bytes);S3TimingEnd(S3TimingPart.SendSerialize,timingSerialize);
            long timingDispatch=S3TimingBegin();try{using(var writer=new FastBufferWriter(size,Allocator.Temp)){writer.WriteValueSafe(json);game.Network.CustomMessagingManager.SendNamedMessage("s3-result",session.Player.OwnerClientId,writer,NetworkDelivery.ReliableFragmentedSequenced);}}finally{S3TimingEnd(S3TimingPart.SendDispatch,timingDispatch);}
        }
    }
}
