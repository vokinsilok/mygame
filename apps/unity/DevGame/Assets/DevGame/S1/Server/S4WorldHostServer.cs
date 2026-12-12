using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.World.Server;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Только отдельный S4 candidate. S3 не открывает новые документы и не меняет restore/геометрию.
        bool S4WorldEnabled=>Array.IndexOf(Environment.GetCommandLineArgs(),"--s4-world")>=0;
        readonly Guid s4WorldBoot=Guid.NewGuid();
        readonly SemaphoreSlim s4WorldGate=new SemaphoreSlim(1,1);
        readonly HashSet<Session> s4WorldCaptureOwners=new HashSet<Session>();
        readonly HashSet<Guid> s4ActiveWorldBodies=new HashSet<Guid>();
        readonly Dictionary<Guid,S4ZoneBodyStep> s4LastBodySteps=new Dictionary<Guid,S4ZoneBodyStep>();
        S4ZoneHostContent s4ZoneContent;
        S4ClimateSettings s4ClimateAuthored,s4ClimatePublishedSettings;
        S4PublishedProfile s4ClimatePublishedProfile;
        S4ClimateSettings s4ClimateSettings
        {
            get
            {
                if(s3Realm==null)return s4ClimateAuthored;
                var profile=S4Profile(s3Realm);
                if(!ReferenceEquals(profile,s4ClimatePublishedProfile)){s4ClimatePublishedSettings=profile.Climate();s4ClimatePublishedProfile=profile;}
                return s4ClimatePublishedSettings;
            }
        }
        S4ZoneServerBridge s4ZoneBridge;
        S4ClimateState s4SamplingClimate;
        bool s4WorldRunning,s4WorldFailed;
        Guid s4WorldCoordinator;
        double s4ClockAnchor,s4NextWorldStep;
        S4ZoneHostContent S4HostContent=>s4ZoneContent??(s4ZoneContent=game.GetComponent<S4ZoneHostContent>()??throw new InvalidOperationException("S4_ZONE_HOST_CONTENT_REQUIRED"));
        uint S4WorldSeed(string purpose)
        {uint seed=BitConverter.ToUInt32(S1InventoryCatalog.DeterministicId(worldId,purpose).ToByteArray(),0);return seed==0?1:seed;}
        S4ClimateState RestoreS4ClimateDocument(WorldEntityRecord record,S3AdministrationState administration=null)
        {
            if(!S4WorldEnabled)return null;
            s4ClimateAuthored=s4ClimateAuthored??S4HostContent.ReadClimate();
            var settings=S4ZoneClimateConfiguration.Climate(administration??s3Realm.Administration,s4ClimateAuthored);
            var state=S3Decode<S4ClimateState>(record)??S4ClimateRules.Create(worldId,S4WorldSeed("s4-climate-seed"),settings);
            if(state.ServerId!=worldId)throw new InvalidDataException("S4_CLIMATE_WORLD");
            S4ClimateRules.Sample(state,settings,0,0,0);return state;
        }
        S4ZoneState RestoreS4ZoneDocument(WorldEntityRecord record,S4ClimateState climate)
        {
            if(!S4WorldEnabled)return null;
            var state=S3Decode<S4ZoneState>(record)??S4HostContent.CreateZone(worldId,S4WorldSeed("s4-zone-seed"),climate.RunningMilliseconds);
            state.Validate();if(state.ServerId!=worldId||state.RunningMilliseconds!=climate.RunningMilliseconds)throw new InvalidDataException("S4_ZONE_SHARED_CLOCK");
            // Смена авторской геометрии требует миграции. Не подменять saved stocks/UID/таймеры новым definition.
            var definition=S4HostContent.ReadDefinition();
            string savedGeometry=S3Json(new {anomalies=state.Anomalies.OrderBy(a=>a.Id).Select(a=>new{a.Id,a.Family,a.Center,a.TriggerRadius,a.DamageRadius}),fields=state.Fields.OrderBy(f=>f.Id).Select(f=>new{f.Id,f.Family,f.SpawnPoints})});
            string authoredGeometry=S3Json(new {anomalies=definition.Anomalies.OrderBy(a=>a.Id).Select(a=>new{a.Id,a.Family,a.Center,a.TriggerRadius,a.DamageRadius}),fields=definition.Fields.OrderBy(f=>f.Id).Select(f=>new{f.Id,f.Family,f.SpawnPoints})});
            if(savedGeometry!=authoredGeometry)throw new InvalidDataException("S4_ZONE_CONTENT_MIGRATION_REQUIRED");
            return state;
        }
        async Task RestoreS4WorldHost()
        {
            if(!S4WorldEnabled)return;
            await s3Lane.WaitAsync(lifetime.Token);
            try
            {
                // Настоящий durable персонаж, без нового coordinator-body и без его движения/обнуления.
                Guid coordinator;long version;ExpeditionState character;
                if(Guid.TryParse(Environment.GetEnvironmentVariable("DEVGAME_WORLD_OWNER_CHARACTER_ID"),out coordinator)&&coordinator!=Guid.Empty)
                {var saved=await store.LoadAsync(worldId,coordinator,lifetime.Token);if(saved==null){var existing=await store.ReadCharactersPageAsync(worldId,null,1,lifetime.Token);if(existing.Count!=0)throw new InvalidDataException("S4_BOOT_COORDINATOR_MISSING");DeferS4PristineWorldBootstrap();return;}version=saved.Version;character=ExpeditionState.Decode(saved.State);}
                else if(s4FirstAdmissionCoordinator!=Guid.Empty)
                {coordinator=s4FirstAdmissionCoordinator;var saved=await store.LoadAsync(worldId,coordinator,lifetime.Token)??throw new InvalidDataException("S4_FIRST_ADMISSION_COORDINATOR_MISSING");version=saved.Version;character=ExpeditionState.Decode(saved.State);}
                else
                {var first=await store.ReadCharactersPageAsync(worldId,null,1,lifetime.Token);if(first.Count==0){DeferS4PristineWorldBootstrap();return;}coordinator=first[0].CharacterId;version=first[0].Snapshot.Version;character=ExpeditionState.Decode(first[0].Snapshot.State);}
                s4WorldCoordinator=coordinator;
                if(character.CharacterId!=coordinator)throw new InvalidDataException("S4_BOOT_COORDINATOR_IDENTITY");
                var zone=s3Realm.Zone;
                if(!zone.LegacyFieldImported)
                {
                    var definition=S4HostContent.ReadDefinition();var custody=await ScanS4LegacyCustody(field.ItemId);
                    zone=S4ZoneLegacyImport.Propose(zone,field,definition.LegacyFieldId,definition.LegacyPosition,custody);
                }
                zone=await PruneS4MetadataDuringRestore(zone);
                zone=S4ZoneClimateConfiguration.Reconfigure(zone,S4Profile(s3Realm).Zone());
                zone=S4ZoneEventRules.Restore(zone,s4WorldBoot);
                var writes=new[]{new EntityWrite(S3Entity("zone"),"s3-zone",s3Versions["zone"],1,S3Bytes(zone)),
                    new EntityWrite(S3Entity("climate"),"s3-climate",s3Versions["climate"],1,S3Bytes(s3Realm.Climate))};
                var operation=S1InventoryCatalog.DeterministicId(worldId,"s4-world-restore:"+s4WorldBoot.ToString("N"));
                var result=await CommitWorldDurableAsync(new WorldTransaction(worldId,coordinator,operation,
                    new[]{new CharacterWrite(coordinator,version,ExpeditionState.Format,character.Encode())},writes,Encoding.UTF8.GetBytes("S4_WORLD_RESTORE_1")),lifetime.Token);
                AcceptS4BootstrapCoordinatorVersion(coordinator,version,character,result);
                s4AwaitingFirstCharacter=false;
                s3Realm.Zone=zone;foreach(var entity in result.Entities){if(entity.Id==S3Entity("zone"))s3Versions["zone"]=entity.Version;if(entity.Id==S3Entity("climate"))s3Versions["climate"]=entity.Version;}
                s4ZoneBridge=new S4ZoneServerBridge(new S4DedicatedZoneAuthority(this,SampleS4Environment,S4PoweredCharger,SampleS4LocalExposure),
                    new S4ShelterQuery(S4GeometryReady,S4PhysicsScene,S4HostContent.BuildingLayers.value),S4GeometryReady,S4PhysicsScene,S4HostContent.OpaqueLayers.value);
                s4ClockAnchor=Time.realtimeSinceStartupAsDouble;s4NextWorldStep=s4ClockAnchor+1;
            }
            finally{s3Lane.Release();}
        }
        async Task<List<S3StorageItem>> ScanS4LegacyCustody(Guid uid)
        {
            // Закрытый admission: полный durable scan, не online inventory list. Храним лишь искомый UID.
            var found=new List<S3StorageItem>();Guid? cursor=null;
            for(;;){var page=await store.ReadCharactersPageAsync(worldId,cursor,256,lifetime.Token);if(page.Count==0)break;
                foreach(var row in page){var state=ExpeditionState.Decode(row.Snapshot.State);if(state.CharacterId!=row.CharacterId)throw new InvalidDataException("S4_CUSTODY_CHARACTER_IDENTITY");foreach(var item in state.Items.Where(i=>i.Id==uid))found.Add(S4Stored(item));}cursor=page[page.Count-1].CharacterId;}
            cursor=null;
            for(;;){var page=await store.ReadEntitiesPageByKindAsync(worldId,new[]{"corpse"},cursor,256,lifetime.Token);if(page.Count==0)break;
                foreach(var row in page){if(row.Tombstone)continue;var corpse=DecodeStoredCorpse(row);foreach(var item in corpse.Items.Where(i=>i.Id==uid))found.Add(S4Stored(item));}cursor=page[page.Count-1].EntityId;}
            foreach(var item in s3Realm.Storage.Containers.SelectMany(c=>c.Items).Where(i=>i.Id==uid))found.Add(S4ZoneItems.Copy(item));
            foreach(var item in s3Realm.Auction.Lots.Where(l=>l.Item!=null).SelectMany(l=>l.Item.Items).Where(i=>i.Id==uid))
                found.Add(new S3StorageItem{Id=item.Id,ParentId=item.ParentId,Template=item.Template,Slot=item.Slot,Quantity=item.Quantity,WaterMl=item.WaterMl,Origin=item.Origin,ChargeSeconds=item.ChargeSeconds,H=item.H,M=item.M,Contaminated=item.Contaminated,BoltState=item.BoltState,ChamberState=item.ChamberState});
            return found;
        }
        static S3StorageItem S4Stored(S1InventoryItem i)=>new S3StorageItem{Id=i.Id,ParentId=i.ParentId,Template=i.Template,Slot=i.Slot,Quantity=i.Quantity,WaterMl=i.WaterMl,Origin=i.Origin,ChargeSeconds=i.ChargeSeconds,H=i.H,M=i.M,Contaminated=i.Contaminated,BoltState=i.BoltState,ChamberState=i.ChamberState};
        // Совместимый surface-only seam для NPC/vehicles. Никогда не угадывает room по XYZ.
        bool S4GeometryReady(Vector3 point,float radius)=>S4GeometryReady(S4InterestIndex.Surface,point,radius);
        bool S4GeometryReady(string space,Vector3 point,float radius)
        {
            if(space==S4InterestIndex.Surface)return S4Content.CollisionReady(space,point,radius);
            return S4Content.RoomGeometryReady(space)&&S4Content.CollisionReady(space,point,0);
        }
        void SetS4HostStreamingTargets(){if(S4WorldEnabled)UpdateS4PhysicsTargets();}
        bool S4PoweredCharger(string space,Vector3 point)
        {
            if(!S4GeometryReady(space,point,3))return false;
            var physics=S4PhysicsScene(space);
            foreach(var collider in S4HostContent.PoweredChargers)
                if(collider!=null&&collider.enabled&&collider.gameObject.activeInHierarchy&&collider.gameObject.scene.GetPhysicsScene()==physics)
                {var closest=collider.ClosestPoint(point);if(Vector3.Distance(point,closest)<=2.5f&&!S4PhysicsQuery.Linecast(physics,point+Vector3.up,closest+Vector3.up*.05f,out _,S4HostContent.OpaqueLayers.value))return true;}
            return false;
        }
        S4ZoneExposure SampleS4LocalExposure(string space,Vector3 point)
        {
            if(!S4GeometryReady(space,point,1))throw new InvalidOperationException("S4_LOCAL_EXPOSURE_GEOMETRY_UNKNOWN");
            var exposure=new S4ZoneExposure();var physics=S4PhysicsScene(space);
            foreach(var source in S4HostContent.ExposureVolumes)
            {
                if(source==null||source.Volume==null||source.Volume.gameObject.scene.GetPhysicsScene()!=physics||!source.Volume.enabled||!source.Volume.gameObject.activeInHierarchy)continue;
                if(float.IsNaN(source.RadiationPerSecond)||float.IsInfinity(source.RadiationPerSecond)||source.RadiationPerSecond<0||source.RadiationPerSecond>100||
                    float.IsNaN(source.PsiPerSecond)||float.IsInfinity(source.PsiPerSecond)||source.PsiPerSecond<0||source.PsiPerSecond>100)throw new InvalidOperationException("S4_EXPOSURE_CONTENT");
                if((source.Volume.ClosestPoint(point)-point).sqrMagnitude>.0001f)continue;
                exposure.RadiationPerSecond+=source.RadiationPerSecond;exposure.PsiPerSecond+=source.PsiPerSecond;exposure.PsiSource|=source.PsiPerSecond>0;
            }
            return exposure;
        }
        S2Environment SampleS4Environment(Guid actor,S2Environment environment)
        {
            var session=sessions.Values.Single(s=>s.Character==actor&&S4SimulatedBody(s));var point=session.Player.Avatar.ServerEyePosition;
            string space=S4CharacterSpace(actor);
            if(!S4GeometryReady(space,point,32))throw new InvalidOperationException("S4_CLIMATE_GEOMETRY_UNKNOWN");
            bool covered=S4PhysicsScene(space).Raycast(point,Vector3.up,out _,32,S4HostContent.OpaqueLayers.value,QueryTriggerInteraction.Ignore);
            var sample=S4ClimateRules.Sample(s4SamplingClimate??s3Realm.Climate,s4ClimateSettings,point.x,point.y,point.z);
            return S4ClimateRules.SurvivalEnvironment(sample,covered,environment.Sprinting,environment.Swimming,environment.Submerged,environment.HeavyLoad,session.State.Vitals.Sleeping);
        }
        bool S4SimulatedBody(Session s)=>s?.State!=null&&s.Player?.Avatar!=null&&s.Player.Avatar.Ready.Value&&!s.Freezing&&
            (CurrentS3Admission(s)||s.Detached&&Time.realtimeSinceStartupAsDouble<s.VulnerableUntil);
        bool S4WorldBodyFence(Session s,S1Player player,object authority,Guid body,long version)=>
            ReferenceEquals(s.Player,player)&&ReferenceEquals(s.Authority,authority)&&s.State?.BodyId==body&&s.Version==version&&S4SimulatedBody(s);
        void StepS4WorldHost()
        {
            WatchS4WorldEdit();
            if(!S4WorldEnabled||s4WorldFailed||s4WorldRunning||s4ZoneBridge==null||stopping)return;
            double now=Time.realtimeSinceStartupAsDouble;if(now<s4NextWorldStep)return;
            RequestS4FrameCut(now);s4NextWorldStep=now+(s4FrameRequested ? .025 : 1);s4WorldRunning=true;_ = RunS4WorldTick(now);
        }
        async Task RunS4WorldTick(double sampledNow,bool gateHeld=false)
        {
            if(!gateHeld)await s4WorldGate.WaitAsync(lifetime.Token);
            try
            {
                await RunS4DurableWorldFrame(sampledNow);
            }
            catch(DBConcurrencyException){if(!s4FrameQuarantined)await ReloadS4WorldDocuments();}
            catch(InvalidOperationException error) when(error.Message=="Сессия завершена до принятия действия"){}
            catch(OperationCanceledException){}
            catch(Exception error){s4WorldFailed=true;string trace=error.StackTrace??"";Debug.LogError("S4_WORLD_HOST_HOLD "+SafeS3BootCode(error)+" "+error.GetType().Name+"\n"+trace.Substring(0,Math.Min(trace.Length,2048)));if(!s4FrameQuarantined)_ = Shutdown();}
            finally
            {
                s4SamplingClimate=null;if(!gateHeld)s4WorldGate.Release();s4WorldRunning=false;
                // После завершённого/отменённого до seal cut обычные шаги получают полный интервал.
                // Незавершённый requested/pending сохраняет прежний быстрый retry и свой deadline.
                if(!stopping&&!s4WorldFailed&&!s4FrameQuarantined&&!s4FrameRequested&&!s4FramePending)
                    s4NextWorldStep=Time.realtimeSinceStartupAsDouble+1;
            }
        }
        async Task AdvanceS4EmptyWorld(double sampledNow)
        {
            // Clock пустого мира идёт и во время реальной подготовки аватара, без фиктивного Ready.
            // Проверяем и retained тело, и ещё не подготовленный вход того же персонажа.
            var coordinatorSessions=sessions.Values.Where(s=>s.Character==s4WorldCoordinator).ToArray();
            if(coordinatorSessions.Any(s=>s.State==null||s.Busy||s.Freezing||HasQueuedCombat(s)))return;
            var live=coordinatorSessions.FirstOrDefault();
            bool offline=live==null;
            if(BodyAdmissionReserved(s4WorldCoordinator))return;
            if(offline&&!stockActorLocks.Add(s4WorldCoordinator))return;
            if(live!=null)live.Busy=true;
            try
            {
                double elapsed=sampledNow-s4ClockAnchor;if(elapsed<=0)return;
                if(elapsed>10)throw new InvalidOperationException("S4_EMPTY_WORLD_MONOTONIC_BACKLOG");
                long ms=(long)Math.Floor(elapsed*1000);if(ms<1)return;
                ExpeditionState character;long version;
                if(offline){var saved=await store.LoadAsync(worldId,s4WorldCoordinator,lifetime.Token)??throw new InvalidDataException("S4_CLOCK_COORDINATOR_MISSING");character=ExpeditionState.Decode(saved.State);version=saved.Version;}
                else{character=live.State.Copy();version=live.Version;}
                var climate=S4ClimateRules.Advance(s3Realm.Climate,ms,s4ClimateSettings);
                var frame=s4ZoneBridge.AdvanceWorld(s3Realm.Zone,climate.RunningMilliseconds,DateTimeOffset.UtcNow.ToUnixTimeSeconds(),checked(s3Realm.Zone.TickSequence+1),Array.Empty<Guid>());
                var raw=new WorldTransaction(worldId,s4WorldCoordinator,S1InventoryCatalog.DeterministicId(worldId,"s4-empty-step:"+s4WorldBoot.ToString("N")+":"+frame.TickSequence),
                    new[]{new CharacterWrite(s4WorldCoordinator,version,ExpeditionState.Format,character.Encode())},
                    new[]{new EntityWrite(S3Entity("zone"),"s3-zone",s3Versions["zone"],1,S3Bytes(frame.Zone)),new EntityWrite(S3Entity("climate"),"s3-climate",s3Versions["climate"],1,S3Bytes(climate))},Encoding.UTF8.GetBytes("S4_EMPTY_WORLD_STEP_1:"+frame.TickSequence));
                var result=await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{s4WorldCoordinator,character}},Array.Empty<S3AuthoritativeEvent>(),
                    preDispatchGuard:()=>offline?!sessions.Values.Any(s=>s.Character==s4WorldCoordinator):sessions.Values.Any(s=>ReferenceEquals(s,live))&&live.Version==version&&live.State.BodyId==character.BodyId);
                if(live!=null)AcceptSurvivor(live,result.Characters[s4WorldCoordinator],result.Versions[s4WorldCoordinator],live.Player?.Message.Value.ToString()??"");
                s4ClockAnchor+=ms/1000d;s4ActiveWorldBodies.Clear();
            }
            finally{if(offline)stockActorLocks.Remove(s4WorldCoordinator);else live.Busy=false;}
        }

        async Task<bool> DrainS4WorldHost()
        {
            if(!S4WorldEnabled||s4ZoneBridge==null)return true;
            if(s4FrameQuarantined){Debug.LogError("S4_STOP_DURABLE_FRAME_RECOVERY_REQUIRED");return false;}
            if(!await s4WorldGate.WaitAsync(TimeSpan.FromSeconds(10),lifetime.Token)){if(s4FramePending)QuarantineS4DurableWorldFrame();Debug.LogError("S4_STOP_WORLD_COMMIT_PENDING");return false;}
            try
            {
                foreach(var session in sessions.Values.Where(S4SimulatedBody).ToArray())
                {
                    if(!s4ActiveWorldBodies.Contains(session.State.BodyId)||!s3Realm.Zone.Bodies.TryGetValue(session.State.BodyId,out var body)||body.LastTickMilliseconds>=s3Realm.Zone.RunningMilliseconds)continue;
                    if(session.Busy||HasQueuedCombat(session)){Debug.LogError("S4_STOP_BODY_COMMIT_PENDING");return false;}
                    throw new InvalidDataException("S4_STOP_BODY_CLOCK_NOT_ATOMIC");
                }
                return true;
            }
            catch(Exception e){Debug.LogError("S4_STOP_WORLD_UNSAVED "+e.GetType().Name);return false;}
            finally{s4WorldGate.Release();}
        }
        async Task ReloadS4WorldDocuments()
        {
            await s3Lane.WaitAsync(lifetime.Token);
            try{var climate=await store.ReadEntityAsync(worldId,S3Entity("climate"),lifetime.Token);var zone=await store.ReadEntityAsync(worldId,S3Entity("zone"),lifetime.Token);
                if(climate==null||zone==null)throw new InvalidDataException("S4_WORLD_RELOAD_MISSING");
                var restored=RestoreS4ClimateDocument(climate);s3Realm.Zone=RestoreS4ZoneDocument(zone,restored);s3Realm.Climate=restored;s3Versions["zone"]=zone.Version;s3Versions["climate"]=climate.Version;}
            finally{s3Lane.Release();}
        }
        // Raw Zone/Climate writes проходят тот же realm CAS; нельзя добавить дубликат EntityWrite из Documents().
        void StageS4WorldRaw(S3Work work,WorldTransaction raw)
        {
            if(!S4WorldEnabled)return;
            foreach(var write in raw.Entities)
            {
                if(write.EntityId!=S3Entity("zone")&&write.EntityId!=S3Entity("climate"))continue;
                string name=write.EntityId==S3Entity("zone")?"zone":"climate";
                if(write.Kind!="s3-"+name||write.ExpectedVersion!=s3Versions[name]||write.FormatVersion!=1||write.Tombstone)throw new DBConcurrencyException("S4_WORLD_RAW_FENCE");
                if(name=="zone")work.Realm.Zone=JsonConvert.DeserializeObject<S4ZoneState>(Encoding.UTF8.GetString(write.Payload));
                else work.Realm.Climate=JsonConvert.DeserializeObject<S4ClimateState>(Encoding.UTF8.GetString(write.Payload));
            }
            work.Realm.Zone.Validate();if(work.Realm.Zone.ServerId!=worldId||work.Realm.Climate.ServerId!=worldId||work.Realm.Zone.RunningMilliseconds!=work.Realm.Climate.RunningMilliseconds)throw new InvalidDataException("S4_WORLD_RAW_CLOCK");
        }
        void SendS4WorldProjection(Session session,Guid operation=default,bool replayed=false)
        {
            if(!CurrentS3Admission(session)||session.Busy)return;
            s4LastBodySteps.TryGetValue(session.State.BodyId,out var step);var zone=s4ZoneBridge.Projection(s3Realm.Zone,session.Character,step);var p=session.Player.transform.position;
            SendS3(session,new JObject{["operation"]=operation.ToString("D"),["type"]="zone-state",["clientContext"]=S3ClientProjectionContext(session),["replayed"]=replayed,
                ["zone"]=JObject.FromObject(zone),["climate"]=JObject.FromObject(S4ClimateRules.Sample(s3Realm.Climate,s4ClimateSettings,p.x,p.y,p.z))});
        }
    }
}
