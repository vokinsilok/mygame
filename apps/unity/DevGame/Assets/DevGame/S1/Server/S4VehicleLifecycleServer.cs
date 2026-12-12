using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.S2.Communication;
using System.Threading.Tasks;
using DevGame.Prototype.Core;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using Unity.Netcode;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        // Boot ещё ДО StartServer/приёма admission. Hull уже настоящий, motor остаётся unbound.
        async Task RestoreS4Vehicles(S4VehicleContent content,IPrototypeWorldStreaming streaming)
        {
            if(content==null||streaming==null||!content.IsRegistered(game.Network))throw new InvalidOperationException("S4_VEHICLE_CONTENT_NOT_REGISTERED");
            s4VehicleContent=content;s4VehicleStreaming=streaming;s4VehicleBaseSettings=content.CreateSettings(worldId);
            s4PublishedProfile=null;s4VehiclePublishedProfile=null;s4VehiclePublishedSettings=null;
            S4VehicleRules.Validate(s3Realm.Vehicles,s4VehicleSettings);RefreshS4VehicleIndex();
            s4VehicleClockOrigin=S4Uptime;
            foreach(var vehicle in s3Realm.Vehicles.Vehicles.Where(v=>v.Location==S4VehicleLocation.World))
            {
                Guid pin=Guid.NewGuid();
                try
                {
                    if(S4WorldEnabled){var p=vehicle.Pose;var definition=content.Resolve(vehicle.ModelId);await WaitS4Collision(pin,S4InterestIndex.Surface,new Vector3(p.X,p.Y,p.Z),definition.IssueHalfExtents.magnitude+1);}
                    CreateS4VehicleObject(vehicle);UpdateS4PhysicsTargets();
                }
                finally{if(S4WorldEnabled)S4Content.Release(pin);}
            }
            // Сохраняем bindings ДО BeginRuntime, который очищает seats. Ни один не теряется молча.
            var occupied=s3Realm.Vehicles.Vehicles.SelectMany(v=>v.Seats.Where(s=>s.CharacterId!=Guid.Empty)
                .Select(s=>new {Vehicle=v.Id,Character=s.CharacterId,Body=s.BodyId})).ToArray();
            Guid actor=occupied.Select(s=>s.Character).FirstOrDefault();if(actor==Guid.Empty)actor=await S4CommitCharacter();
            if(actor==Guid.Empty)
            {
                if(s3Realm.Vehicles.Vehicles.Count>0)throw new InvalidOperationException("S4_VEHICLE_BOOT_ACTOR_MISSING");
                // Нет ни UID, ни seats, ни прежних control grants. Первый созданный UID получает новые nonce.
                s4VehicleEpoch=s3Realm.Vehicles.RuntimeEpoch;
                return;
            }
            var affected=occupied.Select(s=>s.Character).Append(actor).Distinct().ToArray();
            if(affected.Length>WorldTransaction.MaximumCharacters)throw new InvalidOperationException("S4_VEHICLE_BOOT_128_MIGRATION_REQUIRED");
            await s3Lane.WaitAsync(lifetime.Token);S3Work work=null;
            try
            {
                Guid operation=S1InventoryCatalog.DeterministicId(s4VehicleEpoch,"s4-vehicle-runtime");string intent=S3Hash("S4_VEHICLE_RUNTIME_1:"+operation);
                work=await LockS3Work(actor,operation,new JObject{["action"]="calendar-s4-vehicle-boot"},affected);
                StageS4TerritoryBoundary(work);
                foreach(var old in occupied)
                {
                    var character=work.Characters[old.Character];
                    if(character.BodyId!=old.Body)throw new InvalidOperationException("S4_VEHICLE_BOOT_BODY_FENCE");
                    StageS4VehicleRelease(work,old.Character,old.Body,old.Vehicle,true);
                }
                // Атомарно вместе со всеми safe character positions; не отдельная запись epoch.
                S4VehicleRules.BeginRuntime(work.Realm.Vehicles,s4VehicleEpoch,s4VehicleSettings);
                work.Message="Транспорт и безопасные положения пассажиров восстановлены";await CommitS3Work(work,intent);
            }
            finally{UnlockS3Work(work);s3Lane.Release();}
        }
        void CreateS4VehicleObject(S4Vehicle vehicle)
        {
            if(s4LiveVehicles.ContainsKey(vehicle.Id))throw new InvalidOperationException("S4_VEHICLE_DUPLICATE_MOTOR");
            var definition=s4VehicleContent.Resolve(vehicle.ModelId);definition.Validate(s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId));
            var ballistic=definition.Prefab.GetComponent<S4VehicleBallisticRig>()??throw new InvalidOperationException("S4_VEHICLE_BALLISTIC_BINDING_REQUIRED");
            ballistic.Validate(s4VehicleSettings.Models.Single(m=>m.Id==vehicle.ModelId));
            var p=vehicle.Pose;Vector3 position=new Vector3(p.X,p.Y,p.Z);
            if(!s4VehicleStreaming.IsCollisionReady(position,definition.IssueHalfExtents.magnitude+1))throw new InvalidOperationException("S4_VEHICLE_COLLISION_NOT_READY");
            var obj=Instantiate(definition.Prefab,position,Quaternion.Euler(p.Pitch,p.Yaw,p.Roll));
            var live=new S4LiveVehicle{Id=vehicle.Id,Content=definition,Object=obj,Body=obj.GetComponent<Rigidbody>(),Network=obj.GetComponent<NetworkObject>(),
                Motor=obj.GetComponent<S4VehicleServerMotor>(),Replica=obj.GetComponent<S4VehicleReplica>(),BallisticRig=obj.GetComponent<S4VehicleBallisticRig>(),Frozen=true};
            live.Body.isKinematic=true;live.Network.SpawnWithObservers=false;live.Network.CheckObjectVisibility=peer=>S4VehicleObserver(vehicle.Id,peer);
            live.Replica.ServerSeatLost+=EnqueueS4VehicleSeatLoss;s4LiveVehicles.Add(vehicle.Id,live);
        }
        S4LiveVehicle[] SuspendS4VehiclesForNetworkStart()
        {
            if(!S4WorldEnabled)return Array.Empty<S4LiveVehicle>();
            if(game.Network.IsListening||s4VehiclesActivated||!s4VehicleBooting)
                throw new InvalidOperationException("S4_VEHICLE_COLD_SPAWN_ORDER");
            var restored=s4LiveVehicles.Values.ToArray();
            // Hulls stayed active throughout collision preloading and durable seat-exit
            // recovery. Only StartServer's non-inactive object sweep is suppressed.
            foreach(var live in restored)
                if(live.Object==null||!live.Object.activeSelf||live.Network==null||live.Network.IsSpawned||live.Body==null||!live.Body.isKinematic)
                    throw new InvalidOperationException("S4_VEHICLE_COLD_SPAWN_STATE");
            foreach(var live in restored)live.Object.SetActive(false);
            return restored;
        }
        void ResumeS4VehiclesAfterNetworkStart(S4LiveVehicle[] restored)
        {
            if(!S4WorldEnabled)return;
            if(restored.Length!=s4LiveVehicles.Count)throw new InvalidOperationException("S4_VEHICLE_COLD_SPAWN_SET_CHANGED");
            foreach(var live in restored)
            {
                if(!s4LiveVehicles.TryGetValue(live.Id,out var current)||!ReferenceEquals(current,live)||live.Object==null||live.Object.activeSelf||live.Network==null||live.Network.IsSpawned)
                    throw new InvalidOperationException("S4_VEHICLE_COLD_SPAWN_SWEEP");
                live.Object.SetActive(true);
                if(live.Network.IsSpawned)throw new InvalidOperationException("S4_VEHICLE_COLD_SPAWN_ENABLE");
            }
            // No await or physics frame occurs while the restored roots are inactive.
            Physics.SyncTransforms();
            Debug.Log("S4_VEHICLE_COLD_SPAWN_STAGED "+restored.Length);
        }
        // После StartServer, до сообщения READY и разрешения admission.
        void ActivateS4Vehicles()
        {
            if(!game.Network.IsServer||!game.Network.IsListening||s4VehicleSettings==null)throw new InvalidOperationException("S4_VEHICLE_SERVER_NOT_STARTED");
            RefreshS4VehicleIndex();
            try
            {
                foreach(var live in s4LiveVehicles.Values)
                {
                    live.Motor.BindServer(game.Network,this,s4VehicleStreaming,live.Id);SpawnS4VehicleNetworkObject(live);
                    live.Replica.ServerBind(live.Motor,s3Realm.Vehicles.RuntimeEpoch,live.PoseRevision);live.Frozen=false;live.ProjectionPending=true;
                    UpdateS4VehicleMass(live,s3Realm.Vehicles,null);
                }
                InstallS4VehicleMessages();s4VehiclesActivated=true;s4VehicleBooting=false;
            }
            catch
            {
                s4VehiclesActivated=false;s4VehicleBooting=true;
                foreach(var live in s4LiveVehicles.Values)live.Motor.UnbindServer();
                if(game.Network.IsListening)game.Network.Shutdown();throw;
            }
        }
        void MarkS4VehicleClosing(Session session)
        {
            if(session.State!=null&&s3Realm?.Vehicles!=null&&s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId==session.Character&&s.BodyId==session.State.BodyId)))
                s4VehicleReconcileCharacters.Add(session.Character);
        }
        void ReconcileS4VehicleObjects()
        {
            if(!s4VehiclesActivated)return;
            RefreshS4VehicleIndex();
            foreach(var vehicle in s3Realm.Vehicles.Vehicles)
            {
                if(vehicle.Location==S4VehicleLocation.World&&!s4LiveVehicles.ContainsKey(vehicle.Id))
                {
                    CreateS4VehicleObject(vehicle);var live=s4LiveVehicles[vehicle.Id];live.Motor.BindServer(game.Network,this,s4VehicleStreaming,vehicle.Id);
                    SpawnS4VehicleNetworkObject(live);live.Replica.ServerBind(live.Motor,s4VehicleEpoch,live.PoseRevision);live.Frozen=false;live.ProjectionPending=true;UpdateS4VehicleMass(live,s3Realm.Vehicles,null);
                }
                if(vehicle.Location!=S4VehicleLocation.World&&s4LiveVehicles.TryGetValue(vehicle.Id,out var removed))
                {
                    if(vehicle.Seats.Any(s=>s.CharacterId!=Guid.Empty))throw new InvalidOperationException("S4_VEHICLE_DESPAWN_OCCUPIED");
                    removed.Replica.ServerSeatLost-=EnqueueS4VehicleSeatLoss;removed.Motor.UnbindServer();
                    if(removed.Network.IsSpawned){removed.Network.Despawn(true);ForgetS4Despawn(removed.Network);}else Destroy(removed.Object);s4LiveVehicles.Remove(vehicle.Id);
                }
            }
        }
        void PrepareS4VehicleShutdown()
        {
            if(!s4VehiclesActivated)return;
            // Все объекты читаются в одном main-thread turn ДО stopping/authority revoke.
            long cut=S4VehicleNow;
            foreach(var live in s4LiveVehicles.Values)
            {
                if(!live.Frozen&&live.Motor.TryCaptureTrustedSample(out var sample))
                {
                    sample.Observation.SimulationMilliseconds=cut;((IS4VehiclePhysicsAuthority)this).PublishPhysics(sample);
                }
                live.Frozen=true;
                if(s4VehicleIndex.TryGetValue(live.Id,out var vehicle))foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))s4VehicleReconcileCharacters.Add(seat.CharacterId);
            }
        }
        async Task<bool> FlushS4VehiclesForShutdown()
        {
            if(!s4VehiclesActivated)return true;
            double deadline=Time.realtimeSinceStartupAsDouble+15;
            while(s4VehiclePumpRunning&&Time.realtimeSinceStartupAsDouble<deadline)await Task.Delay(25,lifetime.Token);
            while((s4PendingVehicleContacts.Count>0||s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId!=Guid.Empty)))&&Time.realtimeSinceStartupAsDouble<deadline)
            {
                s4VehiclePumpRunning=true;await PumpS4VehicleCommit();
                if(s4PendingVehicleContacts.Count>0||s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId!=Guid.Empty)))await Task.Delay(25,lifetime.Token);
            }
            if(s4PendingVehicleContacts.Count>0||s4WorldEditQuarantined)
            {Debug.LogError("S4_VEHICLE_STOP_UNSAVED_CONTACTS");return false;}
            if(s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId!=Guid.Empty)))
            {Debug.LogError("S4_VEHICLE_STOP_UNSAVED_OCCUPANTS");return false;}
            foreach(var live in s4LiveVehicles.Values)live.Motor.UnbindServer();
            return true;
        }
        static bool S4ContactDamagesCharacter(S4MotionCause cause,S4ContactCharacter target,Guid epoch)
        {
            if(cause.Kind==S4MotionKind.Unknown)return false;
            if(cause.Kind==S4MotionKind.Environment)return true;
            if(cause.Epoch!=epoch||cause.Character==Guid.Empty||cause.Body==Guid.Empty||string.IsNullOrEmpty(cause.Admission))return false;
            return cause.Character==target.Character||!cause.ProtectedAtAttack&&!target.ProtectedAtImpact;
        }
        static bool S4ContactDamagesProperty(S4MotionCause cause,S4ContactVehicle target,Guid epoch)
        {
            if(target.OwnerKind==S4VehicleOwnerKind.Common)return true;
            if(cause.Kind==S4MotionKind.Unknown)return false;
            if(cause.Kind==S4MotionKind.Environment)return true;
            if(cause.Epoch!=epoch||cause.Character==Guid.Empty||cause.Body==Guid.Empty||string.IsNullOrEmpty(cause.Admission))return false;
            return target.OwnerKind==S4VehicleOwnerKind.Character&&target.Owner==cause.Character||!cause.ProtectedAtAttack&&!target.ProtectedAtImpact;
        }
        bool S4ContactBodyCurrent(S3Work work,S4ContactCharacter target)
        {
            if(!work.Characters.TryGetValue(target.Character,out var state)||state.BodyId!=target.Body||state.Vitals.Life==S2LifeState.Dead||
                S4WorldEnabled&&CurrentBunkerId(work.Realm,target.Character)!=Guid.Empty)return false;
            var current=work.Sessions.FirstOrDefault(s=>s.Character==target.Character);
            // Offline исходное тело всё ещё может получить принятый удар. Новый avatar/admission — другое поколение.
            return current==null||current.Player?.Avatar!=null&&current.Player.Avatar.NetworkObjectId==target.Avatar&&
                S2Communication.AdmissionScope((string)current.Ticket?["session_id"],(string)current.Ticket?["generation"])==target.Admission;
        }
        void StageS4ContactCharacterDamage(S3Work work,S4CollisionContact contact,S4ContactCharacter target,S4MotionCause cause,float amount,Guid damageOperation)
        {
            if(amount<=0||!S4ContactDamagesCharacter(cause,target,contact.Epoch)||!S4ContactBodyCurrent(work,target))return;
            var before=work.Characters[target.Character];var next=S2Rules.ProposeDamage(before,target.Part,amount,1);
            if(!HasExternalInjury(before,next))return;
            var plan=S4Plan(work);plan.Injuries[target.Character]=target;
            var session=work.Sessions.FirstOrDefault(s=>s.Character==target.Character);
            if(session?.SurvivalJob!=null&&session.SurvivalJob.BunkerId!=Guid.Empty)EditS3JobReservation(work.Realm,session.SurvivalJob,false);
            if(cause.Kind==S4MotionKind.Player&&cause.Character!=target.Character)
            {
                MarkS3Combat(next,contact.UnixSeconds);
                if(work.Characters.TryGetValue(cause.Character,out var source)&&source.BodyId==cause.Body&&source.Vitals.Life!=S2LifeState.Dead)
                {MarkS3Combat(source,contact.UnixSeconds);work.RequiredCharacterWrites.Add(source.CharacterId);}
            }
            work.Characters[target.Character]=next;work.RequiredCharacterWrites.Add(target.Character);
            if(next.Vitals.Life!=S2LifeState.Dead)return;
            S4VehiclePose safe=null;
            bool attached=target.SeatVehicle!=Guid.Empty&&session?.Player?.Avatar!=null&&s4LiveVehicles.TryGetValue(target.SeatVehicle,out var carrier)&&
                session.Player.Avatar.ServerHasVehicleSeat(carrier.Network.NetworkObjectId,target.SeatIndex)&&session.Player.Avatar.ServerVehicleSeatBindingId==target.SeatBinding;
            if(attached)
            {
                safe=ReserveS4VehicleExit(work,target.Character,target.SeatVehicle,true)??throw new InvalidOperationException("S4_COLLISION_NO_SAFE_BODY");
                next.X=safe.X;next.Y=safe.Y;next.Z=safe.Z;
            }
            var death=S2LifeRules.ProposeDeath(next,damageOperation,S1InventoryCatalog.DeterministicId(damageOperation,"corpse"),DateTimeOffset.FromUnixTimeSeconds(work.Now));
            work.Characters[target.Character]=death.Character;
            work.AdditionalEntities.Add(new EntityWrite(death.Corpse.Id,"corpse",0,S2Corpse.Format,death.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(death.Corpse.ExpiresUnixSeconds)));
            S4VehicleRules.DropCarriedParts(work.Realm.Vehicles,target.Character,target.Body,death.Corpse.Id);
            S4VehicleRules.ReleaseOccupant(work.Realm.Vehicles,target.Character,target.Body);
            if(safe!=null)plan.Exits.Add(new S4VehicleExit{Character=target.Character,Body=target.Body,Vehicle=target.SeatVehicle,Position=new Vector3(safe.X,safe.Y,safe.Z),Yaw=safe.Yaw});
        }
        Task StageS4VehicleCollisionDamage(S3Work work,S4CollisionContact contact,string fingerprint)
        {
            if(contact.Ballistic!=null){StageS4VehicleBallisticDamage(work,contact,fingerprint);return Task.CompletedTask;}
            var fleet=work.Realm.Vehicles;
            foreach(var target in contact.Vehicles())
            {
                // Для A/B входящий источник A — B, и наоборот. Стена/AI/пешеход не превращают свой кузов в PvP.
                var incoming=contact.Second!=null?(target.Vehicle==contact.First.Vehicle?contact.Second.Cause:contact.First.Cause):
                    contact.KnownEnvironment||contact.Pedestrian!=null?S4MotionCause.Environment:S4MotionCause.Unknown;
                double damaging=Math.Max(0,contact.Joules-target.FreeJoules);if(damaging<=0)continue;
                var current=fleet.Vehicles.Single(v=>v.Id==target.Vehicle);
                if(current.OwnerKind!=target.OwnerKind||current.OwnerId!=target.Owner||
                    !fleet.Parts.Any(p=>p.Id==target.Hull&&p.HolderId==target.Vehicle&&p.Location==S4VehiclePartLocation.Installed&&p.Kind==S4VehiclePartKind.Body))
                    throw new InvalidOperationException("S4_COLLISION_PROPERTY_GENERATION_FENCE");
                var seats=current.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>new S4VehicleSeat{Index=s.Index,CharacterId=s.CharacterId,BodyId=s.BodyId}).ToArray();
                var displaced=new List<Guid>();
                if(S4ContactDamagesProperty(incoming,target,contact.Epoch))
                    displaced=S4VehicleRules.ApplyCollisionDamage(fleet,S1InventoryCatalog.DeterministicId(work.Operation,"hull:"+target.Vehicle),target.Vehicle,target.Hull,
                        (float)Math.Min(100,damaging/target.BodyJoules),fingerprint,S4VehicleSettingsFor(work.Realm));
                var other=contact.Second==null?null:target.Vehicle==contact.First.Vehicle?contact.Second:contact.First;
                var occupantCause=other!=null?(other.DynamicAtImpact?incoming:target.Cause):
                    contact.NonPlayerActor?S4MotionCause.Environment:contact.KnownEnvironment||contact.Pedestrian!=null?target.Cause:S4MotionCause.Unknown;
                foreach(var occupant in target.Occupants)
                    StageS4ContactCharacterDamage(work,contact,occupant,occupantCause,(float)Math.Min(500,damaging/target.OccupantJoules),
                        S1InventoryCatalog.DeterministicId(work.Operation,"injury:"+occupant.Body));
                // Wreck освобождает фактических текущих occupants, но не ранит появившееся после контакта тело.
                foreach(var seat in seats.Where(s=>displaced.Contains(s.CharacterId)))
                    if(work.Characters[seat.CharacterId].BodyId==seat.BodyId&&work.Characters[seat.CharacterId].Vitals.Life!=S2LifeState.Dead)
                        StageS4VehicleRelease(work,seat.CharacterId,seat.BodyId,target.Vehicle,true);
            }
            if(contact.Pedestrian!=null)
            {
                double damaging=Math.Max(0,contact.Joules-contact.First.FreeJoules);
                StageS4ContactCharacterDamage(work,contact,contact.Pedestrian,contact.First.Cause,(float)Math.Min(500,damaging/contact.First.OccupantJoules),
                    S1InventoryCatalog.DeterministicId(work.Operation,"injury:"+contact.Pedestrian.Body));
            }
            return Task.CompletedTask;
        }
    }
}
