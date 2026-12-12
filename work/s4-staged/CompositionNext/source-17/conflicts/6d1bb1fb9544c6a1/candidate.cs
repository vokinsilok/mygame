using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using DevGame.S1.Zone;
using DevGame.S1.Zone.Server;
using DevGame.World.Population;
using DevGame.World.Server;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        PopulationState s4Population;
        PopulationSimulation s4PopulationSimulation;
        ZonePopulationWorldAdapter s4PopulationScene;
        IPopulationWorld s4PopulationWorld;
        S4PopulationContent s4PopulationContent;
        IReadOnlyDictionary<string,PopulationProfile> s4PopulationProfiles;
        Dictionary<string,GameObject> s4PopulationPrefabs;
        readonly Dictionary<Guid,long> s4PopulationVersions=new Dictionary<Guid,long>();
        readonly Dictionary<Guid,Guid> s4PopulationBodyOwners=new Dictionary<Guid,Guid>();
        readonly Dictionary<Guid,GameObject> s4PopulationReplicas=new Dictionary<Guid,GameObject>();
        readonly Dictionary<Guid,(Guid Agent,double End)> s4PopulationPendingPublication=new Dictionary<Guid,(Guid Agent,double End)>();
        Func<Guid,GameObject,bool,bool> s4PopulationPublication;
        public event Action<Guid,GameObject,bool> PopulationReplicaChanged;
        public IEnumerable<Transform> PopulationCollisionTargets=>s4PopulationReplicas.Values.Where(o=>o!=null&&o.GetComponent<NetworkObject>().IsSpawned).Select(o=>o.transform).Concat(s4PropReplicas.Values.Where(o=>o!=null&&o.IsSpawned).Select(o=>o.transform));
        public void SetPopulationPublication(Func<Guid,GameObject,bool,bool> publication)
        {if(s4PopulationActive)throw new InvalidOperationException("S4_POPULATION_PUBLICATION_ALREADY_ACTIVE");s4PopulationPublication=publication??throw new ArgumentNullException(nameof(publication));}
        public void StopPopulationReplicaPhysics(Guid uid)
        {StopS4WorldPropPhysics(uid);if(s4PopulationReplicas.TryGetValue(uid,out var root)&&root!=null)root.GetComponent<S4PopulationReplica>().StopPhysics();}
        bool s4PopulationRunning,s4PopulationActive,s4PopulationFailed;
        double s4PopulationAnchor,s4PopulationSavedAt;
        string s4PopulationContentSignature;
        public string PopulationContentBlocker=>s4PropContent==null?"S4_WORLD_PROP_AUTHORED_CONTENT_REQUIRED":"";
        Guid PopulationOperation(string purpose)=>PopulationIds.Derive(worldId,"population:"+s4WorldBoot.ToString("N")+":"+purpose);

        void PrepareS4PopulationContent()
        {
            if(!S4WorldEnabled||s4PopulationWorld!=null)return;
            s4PopulationContent=game.GetComponent<S4PopulationContent>()??throw new InvalidDataException("S4_POPULATION_CONTENT_REQUIRED");
            s4PopulationProfiles=ZonePopulationProfiles.Create();s4PopulationSimulation=new PopulationSimulation(s4PopulationProfiles);
            var dens=s4PopulationContent.ReadDens(s4PopulationProfiles);s4PopulationContentSignature=S4PopulationContent.Signature(dens);
            s4PopulationPrefabs=s4PopulationContent.ReadRoles(s4PopulationProfiles,game.Network);
            PrepareS4WorldPropContent();
            s4PopulationScene=new ZonePopulationWorldAdapter(s4PopulationContent.OpaqueLayers.value,s4PopulationContent.NavMeshAreaMask,ReadS4PopulationCarver,S4PhysicsScene(S4InterestIndex.Surface));
            s4PopulationWorld=new S4PopulationSceneFence(this,s4PopulationScene);
        }
        async Task RestoreS4PopulationHost()
        {
            if(!S4WorldEnabled)return;PrepareS4PopulationContent();
            var dens=s4PopulationContent.ReadDens(s4PopulationProfiles);
            await ReloadS4Population();
            if(s4WorldCoordinator==Guid.Empty)
            {if(s4Population!=null||s4WorldProps!=null)throw new InvalidDataException("S4_POPULATION_ORPHAN_FIRST_WORLD");s4PopulationDeferred=true;return;}
            if(s4Population==null)
            {
                if(!s4PopulationContent.ConfirmedSeed(worldId,out var confirmed))throw new InvalidDataException("S4_POPULATION_EXPLICIT_CONTENT_SEED_REQUIRED");
                Guid operation=PopulationIds.Derive(confirmed,"population-seed:"+worldId.ToString("D"));
                if(await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token)!=null)throw new InvalidDataException("S4_POPULATION_SEED_RECEIPT_WITHOUT_ROOT");
                var initial=s4PopulationSimulation.Create(worldId,dens);
                if(!await CommitS4PopulationCheckpoint(initial,operation,Encoding.UTF8.GetBytes("S4_POPULATION_CONFIRMED_SEED_1:"+s4PopulationContentSignature)))throw new InvalidDataException("S4_POPULATION_SEED_COORDINATOR_BUSY");
            }
            else
            {
                // Сохранившиеся claim привязаны к умершему session epoch; не возобновляем их после crash.
                var restored=s4Population.Copy();bool orphan=false;
                foreach(var a in restored.Agents)if(a.Carcass?.Carving!=null){a.Carcass.Carving=null;orphan=true;}
                if(orphan){restored.Revision=checked(restored.Revision+1);if(!await CommitS4PopulationCheckpoint(restored,PopulationOperation("recover-claims"),Encoding.UTF8.GetBytes("S4_POPULATION_RECOVER_CLAIMS_1")))throw new InvalidDataException("S4_POPULATION_RECOVERY_COORDINATOR_BUSY");}
            }
            // Единственный cold scan для durable attack BodyId -> CharacterId, включая offline victim.
            Guid? cursor=null;
            for(;;){var page=await store.ReadCharactersPageAsync(worldId,cursor,256,lifetime.Token);if(page.Count==0)break;
                foreach(var row in page){var state=ExpeditionState.Decode(row.Snapshot.State);if(state.CharacterId!=row.CharacterId)throw new InvalidDataException("S4_POPULATION_BODY_OWNER_ID");if(state.BodyId!=Guid.Empty){if(s4PopulationBodyOwners.TryGetValue(state.BodyId,out var old)&&old!=row.CharacterId)throw new InvalidDataException("S4_POPULATION_DUPLICATE_BODY");s4PopulationBodyOwners[state.BodyId]=row.CharacterId;}}cursor=page[page.Count-1].CharacterId;}
            await RestoreS4WorldProps();
            s4PopulationSavedAt=s4Population.WorkingSeconds;
        }
        async Task ReloadS4Population()
        {
            var root=await store.ReadEntityAsync(worldId,S4PopulationSnapshot.Root(worldId),lifetime.Token);
            var chunks=new WorldEntityRecord[S4PopulationSnapshot.Chunks];s4PopulationVersions.Clear();
            if(root!=null)s4PopulationVersions[root.EntityId]=root.Version;
            for(int i=0;i<chunks.Length;i++)
            {chunks[i]=await store.ReadEntityAsync(worldId,S4PopulationSnapshot.Chunk(worldId,i),lifetime.Token);if(chunks[i]!=null){if(chunks[i].Kind!=S4PopulationSnapshot.ChunkKind||chunks[i].Tombstone||chunks[i].FormatVersion!=1)throw new InvalidDataException("S4_POPULATION_CHUNK_KIND");s4PopulationVersions[chunks[i].EntityId]=chunks[i].Version;}}
            if(root==null&&chunks.Any(c=>c!=null))throw new InvalidDataException("S4_POPULATION_ORPHAN_SHARDS");
            s4Population=S4PopulationSnapshot.Read(worldId,root,chunks,s4PopulationProfiles,s4PopulationContentSignature,s4PopulationBodyOwners);
            if(root?.FormatVersion==PopulationState.Format)
            {
                var authored=s4PopulationContent.ReadDens(s4PopulationProfiles).ToDictionary(d=>PopulationIds.Derive(worldId,"den:"+d.Id.ToString("D")));
                if(s4Population.Dens.Count!=authored.Count||s4Population.Dens.Any(d=>!authored.TryGetValue(d.Id,out var definition)||d.Profile!=definition.Profile||d.Capacity!=definition.Capacity||!d.Migration.SequenceEqual(definition.Migration)||!d.Position.Equals(definition.Position)&&!definition.Migration.Contains(d.Position)))throw new InvalidDataException("S4_POPULATION_LEGACY_CONTENT_MIGRATION_REQUIRED");
            }
            if(s4Population!=null){PopulationPersistence.Validate(s4Population,s4PopulationProfiles);foreach(var a in s4Population.Agents)a.Materialized=s4PopulationReplicas.ContainsKey(a.Id);s4PopulationSavedAt=s4Population.WorkingSeconds;}
            await ReloadS4WorldProps();
        }
        void ActivateS4PopulationHost()
        {
            if(!S4WorldEnabled||s4PopulationDeferred)return;
            if(s4Population==null||s4WorldProps==null||s4PopulationPublication==null||!game.Network.IsServer)throw new InvalidOperationException("S4_POPULATION_LIFECYCLE_REQUIRED");
            s4PopulationAnchor=Time.realtimeSinceStartupAsDouble;s4PopulationActive=true;
            if(!string.IsNullOrEmpty(PopulationContentBlocker))throw new InvalidOperationException(PopulationContentBlocker);
        }
        void RefreshS4PopulationScene()
        {
            double now=Time.realtimeSinceStartupAsDouble;
            ProjectS4PopulationOwners();
            foreach(var old in s4PopulationHolds.Keys.Where(s=>!sessions.Values.Contains(s)||s.Closing||s.Detached||s.Authority==null||!s.Authority.IsActive(now)||s4PopulationHolds[s].Until<now||s4PopulationHolds[s].Body!=s.State?.BodyId).ToArray())s4PopulationHolds.Remove(old);
            var targets=new List<PopulationTarget>();var observers=new List<PopulationObserver>();var bodies=new List<PopulationSceneBody>();
<<<<<<< work/s4-staged/CompositionNext/source-17/conflicts/6d1bb1fb9544c6a1/ours.cs
            foreach(var session in sessions.Values.Where(s=>S4SimulatedBody(s)&&S4CharacterSpace(s.Character)==S4InterestIndex.Surface))
=======
            foreach(var session in sessions.Values.Where(S4PopulationSurfaceSession))
>>>>>>> work/s4-staged/CompositionNext/source-17/conflicts/6d1bb1fb9544c6a1/theirs.cs
            {
                var player=session.Player;var point=player.transform.position;var body=session.State.BodyId;s4PopulationBodyOwners[body]=session.Character;
                bool damageable=Vulnerable(session)&&session.State.Vitals.Life!=S2LifeState.Dead&&!S4PopulationProtected(point);
                targets.Add(new PopulationTarget{Body=body,Position=S4PopulationContent.Point(point),Forward=S4PopulationContent.Point(Quaternion.Euler(0,player.Avatar.Yaw.Value,0)*Vector3.forward),Alive=session.State.Vitals.Life!=S2LifeState.Dead,Attackable=damageable,Faction=0,Noisy=player.Avatar.ServerIsSprinting||session.RadioTransmitUntil>Time.realtimeSinceStartupAsDouble});
                bodies.Add(new PopulationSceneBody{Body=body,Root=player.transform,Damageable=damageable});
                if(CurrentS3Admission(session))observers.Add(new PopulationObserver{Position=S4PopulationContent.Point(point),Eye=S4PopulationContent.Point(player.Avatar.ServerEyePosition),Forward=S4PopulationContent.Point(player.transform.forward),CameraCertified=false});
            }
            foreach(var a in s4Population.Agents.Where(a=>a.Materialized))if(s4PopulationReplicas.TryGetValue(a.Id,out var root)&&root!=null)
                bodies.Add(new PopulationSceneBody{Body=a.Id,Root=root.transform,Damageable=a.Health>0});
            s4PopulationScene.RefreshFrame(targets,observers,bodies,S4WorldPropScene());
        }
        bool S4PopulationProtected(Vector3 point)=>S2WorldLayout.TraderDistance(point)<=12;
        void StepS4PopulationHost()
        {
            if(!S4WorldEnabled||!s4PopulationActive||s4PopulationRunning||s4PopulationFailed||stopping)return;
            if(!s4WorldGate.Wait(0))return;
            s4PopulationRunning=true;_ = RunS4PopulationFrame();
        }
        async Task RunS4PopulationFrame()
        {
            try
            {
                double now=Time.realtimeSinceStartupAsDouble,elapsed=now-s4PopulationAnchor;
                if(elapsed>10)throw new InvalidOperationException("S4_POPULATION_MONOTONIC_BACKLOG");
                RefreshS4PopulationScene();
                ProjectS4WorldProps();
                if(!await DrainS4WorldPropContacts())return;
                RefreshS4PopulationScene();
                // Сначала доставляем durable outbox; пока victim занят — он остаётся в snapshot.
                if(s4Population.PendingImpacts.Count>0){await DeliverS4PopulationImpact(s4Population.PendingImpacts[0]);RefreshS4PopulationScene();}
                while(elapsed>.000001)
                {
                    float dt=(float)Math.Min(.25,elapsed);var before=s4Population;var proposal=s4PopulationSimulation.ProposeStep(before,dt,s4PopulationWorld);
                    bool durable=PopulationSimulation.RequiresDurableCommit(before,proposal)||proposal.WorkingSeconds-s4PopulationSavedAt>=10;
                    if(durable)
                    {
                        if(!await CommitS4PopulationCheckpoint(proposal,PopulationOperation("step:"+proposal.Revision),Encoding.UTF8.GetBytes("S4_POPULATION_STEP_1:"+proposal.Revision)))break;
                    }
                    else s4Population=proposal;
                    // Критичные birth/HP/death/ammo/carcass/outbox сначала ACK, затем presentation.
                    s4PopulationAnchor+=dt;elapsed-=dt;ProjectS4Population();
                }
            }
            catch(Exception e){s4PopulationFailed=true;FreezeS4WorldPropsForShutdown();Debug.LogError("S4_POPULATION_HOLD "+e.GetType().Name+" "+e.Message);_ = Shutdown();}
            finally{s4PopulationRunning=false;s4WorldGate.Release();}
        }
        async Task<S3EventCommitResult> CommitS4PopulationState(PopulationState next,Guid actor,long version,ExpeditionState character,Guid operation,byte[] receipt,
            IList<S3AuthoritativeEvent> events=null,IEnumerable<EntityWrite> extra=null,Action<S3Realm> edit=null,Func<bool> guard=null,ExpeditionState consumedBefore=null,S4WorldPropState props=null)
        {
            PopulationPersistence.Validate(next,s4PopulationProfiles);
            var entities=S4PopulationSnapshot.Writes(next,s4PopulationProfiles,s4PopulationContentSignature,s4PopulationVersions,s4PopulationBodyOwners);if(extra!=null)entities.AddRange(extra);
            var nextProps=PrepareS4WorldPropTransition(next,props);
            if(nextProps!=null){S4WorldPropSnapshot.Validate(nextProps,worldId,s4PropSignature,s4PropDefinitions,s4PopulationProfiles,next);entities.Add(S4WorldPropSnapshot.Write(nextProps,s4WorldPropsVersion));}
            // Резерв остаётся у existing progress/history; нет truncation writes при переполнении.
            if(entities.Count>WorldTransaction.MaximumEntities-48)throw new InvalidOperationException("S4_POPULATION_ENTITY_BUDGET");
            var raw=new WorldTransaction(worldId,actor,operation,new[]{new CharacterWrite(actor,version,ExpeditionState.Format,character.Encode())},entities,receipt);
            var result=await CommitS3EventsAsync(raw,new Dictionary<Guid,ExpeditionState>{{actor,character}},events??Array.Empty<S3AuthoritativeEvent>(),
                consumedBefore==null?null:new Dictionary<Guid,ExpeditionState>{{actor,consumedBefore}},edit,guard);
            if(result.CommitAttempted)
            {foreach(var row in entities)s4PopulationVersions[row.EntityId]=result.EntityVersions[row.EntityId];s4Population=next;s4PopulationSavedAt=next.WorkingSeconds;if(nextProps!=null){s4WorldProps=nextProps;s4WorldPropsVersion=result.EntityVersions[S4WorldPropSnapshot.Root(worldId)];}}
            else await ReloadS4Population();
            return result;
        }
        async Task<bool> CommitS4PopulationCheckpoint(PopulationState next,Guid operation,byte[] receipt,S4WorldPropState props=null)
        {
            var live=sessions.Values.FirstOrDefault(s=>s.Character==s4WorldCoordinator);
            bool offline=live==null;bool bootstrap=live!=null&&ReferenceEquals(live,s4PopulationBootstrapSession);
            if(offline){if(heldAccounts.Contains(s4WorldCoordinator)||!stockActorLocks.Add(s4WorldCoordinator))return false;}
            else if((live.Busy&&!bootstrap)||HasQueuedCombat(live)||live.State==null)return false;
            else if(!bootstrap)live.Busy=true;
            try
            {
                var snapshot=offline?await store.LoadAsync(worldId,s4WorldCoordinator,lifetime.Token):null;
                if(offline&&snapshot==null)throw new InvalidDataException("S4_POPULATION_COORDINATOR_MISSING");
                var character=offline?ExpeditionState.Decode(snapshot.State):live.State.Copy();long version=offline?snapshot.Version:live.Version;
                var player=live?.Player;var authority=live?.Authority;
                if(!offline)Capture(live,character);
                var result=await CommitS4PopulationState(next,s4WorldCoordinator,version,character,operation,receipt,
                    guard:()=>offline?!sessions.Values.Any(s=>s.Character==s4WorldCoordinator):ReferenceEquals(live.Player,player)&&ReferenceEquals(live.Authority,authority)&&live.Version==version&&live.State.BodyId==character.BodyId,props:props);
                if(!offline)AcceptSurvivor(live,result.Characters[live.Character],result.Versions[live.Character],live.Player?.Message.Value.ToString()??"");
                return true;
            }
            finally{if(offline)stockActorLocks.Remove(s4WorldCoordinator);else if(!bootstrap)live.Busy=false;}
        }
        string S4PopulationAdmission(Session session)=>session.Ticket==null?"":DevGame.S2.Communication.S2Communication.AdmissionScope((string)session.Ticket["session_id"],(string)session.Ticket["generation"]);
        void ProjectS4PopulationOwners()
        {
            foreach(var session in sessions.Values)
            {
                var player=session.Player;if(player==null||!player.IsSpawned)continue;
                bool live=s4PopulationActive&&!s4PopulationFailed&&CurrentS3Admission(session)&&session.State!=null&&session.State.Vitals.Life==S2LifeState.Conscious&&!session.State.Vitals.Sleeping;
                Guid body=session.State?.BodyId??Guid.Empty;
                var effect=live?s4Population?.BodyEffects.FirstOrDefault(e=>e.Body==body&&e.ExpiresAt>s4Population.WorkingSeconds):null;
                player.ProjectPopulationOwner(new S4PopulationOwnerState{Body=new Unity.Collections.FixedString64Bytes(body.ToString("D")),
                    Admission=new Unity.Collections.FixedString128Bytes(live?S4PopulationAdmission(session):""),InjuryRevision=session.ExternalDamageRevision,
                    WorkingSeconds=s4Population?.WorkingSeconds??0,Intensity=effect==null?0:Mathf.Clamp01(effect.Intensity),
                    RemainingSeconds=effect==null?0:(float)Math.Max(0,effect.ExpiresAt-s4Population.WorkingSeconds)});
            }
        }
        void ProjectS4Population()
        {
<<<<<<< work/s4-staged/CompositionNext/source-17/conflicts/6d1bb1fb9544c6a1/ours.cs
            ProjectS4PopulationOwners();
=======
            ProjectS4WorldProps();
>>>>>>> work/s4-staged/CompositionNext/source-17/conflicts/6d1bb1fb9544c6a1/theirs.cs
            var frames=ZonePopulationProjection.Read(s4Population,s4PopulationProfiles).ToDictionary(f=>f.Id);var agents=s4Population.Agents.ToDictionary(a=>a.Id);
            foreach(var pending in s4PopulationPendingPublication.ToArray())
                if(!agents.TryGetValue(pending.Value.Agent,out var pendingSource)||pending.Value.End<=s4Population.WorkingSeconds||!s4PopulationWorld.NearObserver(pendingSource.Position,PopulationSimulation.DematerializeDistance)||pendingSource.Health<=0&&pendingSource.Carcass?.Remaining==0)
                {if(!s4PopulationPublication(pending.Key,null,false))throw new InvalidOperationException("S4_POPULATION_PRELOAD_RELEASE_UNCONFIRMED");s4PopulationPendingPublication.Remove(pending.Key);}
            foreach(var old in s4PopulationReplicas.Keys.Where(id=>!frames.ContainsKey(id)).ToArray())
            {var root=s4PopulationReplicas[old];if(!s4PopulationPublication(old,root,false))throw new InvalidOperationException("S4_POPULATION_DESPAWN_UNCONFIRMED");s4PopulationReplicas.Remove(old);PopulationReplicaChanged?.Invoke(old,root,false);Destroy(root);}
            foreach(var frame in frames.Values)
            {
                if(frame.Decoy&&!s4PopulationReplicas.ContainsKey(frame.RealAgent))continue;
                if(!s4PopulationReplicas.TryGetValue(frame.Id,out var root))
                {
                    if(!S4GeometryReady(V(frame.Position),s4PopulationProfiles[frame.Profile].Radius+1))continue;
                    root=Instantiate(s4PopulationPrefabs[frame.Profile],V(frame.Position),Quaternion.identity);var replica=root.GetComponent<S4PopulationReplica>();replica.PrepareServer(game.Network,frame,agents[frame.RealAgent]);
                    // Callback видит collider root до регистрации; NPC не физичен до actual Spawn.
                    s4PopulationReplicas.Add(frame.Id,root);
                    bool published=false;try{published=s4PopulationPublication(frame.Id,root,true);}finally{if(!published){s4PopulationReplicas.Remove(frame.Id);Destroy(root);}}
                    if(!published){s4PopulationPendingPublication[frame.Id]=(frame.RealAgent,frame.Decoy?frame.StageEndsAt:double.MaxValue);if(!frame.Decoy)agents[frame.RealAgent].Materialized=false;continue;}s4PopulationPendingPublication.Remove(frame.Id);PopulationReplicaChanged?.Invoke(frame.Id,root,true);
                }
                root.GetComponent<S4PopulationReplica>().Write(frame,agents[frame.RealAgent]);
            }
        }
        async Task<bool> FlushS4PopulationForShutdown()
        {
            if(!S4WorldEnabled||s4Population==null)return true;s4PopulationActive=false;ProjectS4PopulationOwners();
            if(!await s4WorldGate.WaitAsync(TimeSpan.FromSeconds(10),lifetime.Token)){Debug.LogError("S4_STOP_POPULATION_PENDING");return false;}
            try
            {FreezeS4WorldPropsForShutdown();if(!await DrainS4WorldPropContacts())return false;
                foreach(var pending in s4PopulationPendingPublication.Keys.ToArray()){if(!s4PopulationPublication(pending,null,false))return false;s4PopulationPendingPublication.Remove(pending);}
                foreach(var uid in s4PopulationReplicas.Keys)StopPopulationReplicaPhysics(uid);
                if(!await CommitS4PopulationCheckpoint(s4Population.Copy(),PopulationOperation("shutdown:"+s4Population.Revision),Encoding.UTF8.GetBytes("S4_POPULATION_SHUTDOWN_1")))return false;
                ReleaseS4WorldPropsForShutdown();return true;
            }
            catch(Exception e){Debug.LogError("S4_STOP_POPULATION_UNSAVED "+e.GetType().Name);return false;}
            finally{s4WorldGate.Release();}
        }
        static Vector3 V(PopulationPoint p)=>new Vector3(p.X,p.Y,p.Z);
        sealed class S4PopulationSceneFence : IPopulationWorld,IPopulationMaterialization,IPopulationPhysicalProps
        {
            readonly S1Dedicated owner;readonly IPopulationWorld scene;
            public S4PopulationSceneFence(S1Dedicated owner,IPopulationWorld scene){this.owner=owner;this.scene=scene;}
            public IReadOnlyList<PopulationTarget> Targets=>scene.Targets;
            public bool IsPublished(Guid agent)=>owner.s4PopulationReplicas.TryGetValue(agent,out var root)&&root!=null&&root.GetComponent<NetworkObject>().IsSpawned;
            bool Ready(PopulationPoint p,float radius)=>owner.S4GeometryReady(V(p),radius);
            public bool ClearLine(Guid agent,PopulationPoint from,PopulationPoint to,Guid body)=>Ready(from,1)&&Ready(to,1)&&scene.ClearLine(agent,from,to,body);
            public bool TryMove(Guid agent,PopulationPoint from,PopulationPoint desired,float radius,float height,bool aerial,out PopulationPoint accepted,bool sweep=false)
            {accepted=from;float distance=PopulationPoint.Distance(from,desired);if(!Ready(from,radius+distance+1)||!Ready(desired,radius+1))return false;return scene.TryMove(agent,from,desired,radius,height,aerial,out accepted,sweep);}
            public bool CanMaterialize(PopulationPoint p,float r,float h)=>Ready(p,r+1)&&scene.CanMaterialize(p,r,h);
            public bool NearObserver(PopulationPoint p,float d)=>scene.NearObserver(p,d);
            public bool TryCover(Guid id,PopulationPoint from,PopulationPoint threat,float r,float h,out PopulationPoint point)
            {point=from;return Ready(from,8)&&scene.TryCover(id,from,threat,r,h,out point)&&Ready(point,r+1);}
            public bool TryProp(Guid id,PopulationPoint p,out PopulationProp prop)
            {prop=null;return Ready(p,12)&&scene.TryProp(id,p,out prop)&&Ready(prop.Position,prop.Radius+2);}
            public bool PropStillAvailable(Guid prop)=>owner.s4WorldProps!=null&&owner.s4WorldProps.Props.Any(p=>p.Id==prop&&p.Stage==S4WorldPropStage.Held);
            public bool PropGranted(Guid prop,Guid agent,Guid attack)=>owner.S4WorldPropGrant(prop,agent,attack);
            public bool PropInUseBy(Guid agent)=>owner.S4WorldPropInUse(agent);
            public bool TryCarver(Guid character,out PopulationCarver carver)=>scene.TryCarver(character,out carver);
        }
    }
}
