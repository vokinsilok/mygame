using System;
using System.Collections.Generic;
using System.Linq;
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
            var p=vehicle.Pose;Vector3 position=new Vector3(p.X,p.Y,p.Z);
            if(!s4VehicleStreaming.IsCollisionReady(position,definition.IssueHalfExtents.magnitude+1))throw new InvalidOperationException("S4_VEHICLE_COLLISION_NOT_READY");
            var obj=Instantiate(definition.Prefab,position,Quaternion.Euler(p.Pitch,p.Yaw,p.Roll));
            var live=new S4LiveVehicle{Id=vehicle.Id,Content=definition,Object=obj,Body=obj.GetComponent<Rigidbody>(),Network=obj.GetComponent<NetworkObject>(),
                Motor=obj.GetComponent<S4VehicleServerMotor>(),Replica=obj.GetComponent<S4VehicleReplica>(),Frozen=true};
            live.Body.isKinematic=true;live.Network.SpawnWithObservers=false;live.Network.CheckObjectVisibility=peer=>S4VehicleObserver(vehicle.Id,peer);
            live.Replica.ServerSeatLost+=EnqueueS4VehicleSeatLoss;s4LiveVehicles.Add(vehicle.Id,live);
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
            while(s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId!=Guid.Empty))&&Time.realtimeSinceStartupAsDouble<deadline)
            {
                s4VehiclePumpRunning=true;await PumpS4VehicleCommit();
                if(s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId!=Guid.Empty)))await Task.Delay(25,lifetime.Token);
            }
            if(s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId!=Guid.Empty)))
            {Debug.LogError("S4_VEHICLE_STOP_UNSAVED_OCCUPANTS");return false;}
            foreach(var live in s4LiveVehicles.Values)live.Motor.UnbindServer();
            return true;
        }
        async Task StageS4VehicleCollisionDamage(S3Work work,S4LiveVehicle live)
        {
            int count=live.Collisions.Count;if(count==0)return;
            var plan=S4Plan(work);var fleet=work.Realm.Vehicles;var vehicle=fleet.Vehicles.Single(v=>v.Id==live.Id);
            var oldSeats=vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>new S4VehicleSeat{Index=s.Index,CharacterId=s.CharacterId,BodyId=s.BodyId}).ToArray();
            for(int i=0;i<count;i++)
            {
                var hit=live.Collisions[i];
                // Наблюдаемая потеря энергии по impulse · relative speed /2. Нет client damage field.
                double joules=.5d*Math.Abs(Vector3.Dot(hit.ImpulseNewtonSeconds,hit.RelativeVelocityMetresPerSecond));
                double damaging=Math.Max(0,joules-live.Content.CollisionFreeJoules);if(damaging<=0)continue;
                Guid damageOperation=S1InventoryCatalog.DeterministicId(work.Operation,"vehicle-impact:"+i);
                var body=fleet.Parts.Single(p=>p.HolderId==live.Id&&p.Location==S4VehiclePartLocation.Installed&&p.Kind==S4VehiclePartKind.Body);
                var observation=plan.Samples[live.Id].Observation;
                // Настоящие узлы/UID; cargo не уничтожается выдуманной процентной потерей.
                var displaced=S4VehicleRules.ApplyDamage(fleet,damageOperation,live.Id,new[]{new S4VehicleDamage{PartId=body.Id,Amount=(float)Math.Min(100,damaging/live.Content.JoulesPerBodyHp)}},
                    Array.Empty<Guid>(),observation,s4VehicleSettings);
                foreach(var seat in oldSeats)
                {
                    if(!work.Characters.TryGetValue(seat.CharacterId,out var before)||before.BodyId!=seat.BodyId)throw new InvalidOperationException("S4_VEHICLE_IMPACT_BODY_FENCE");
                    if(before.Vitals.Life==S2LifeState.Dead)continue;
                    var next=S2Rules.ProposeDamage(before,live.Content.ImpactBodyPart,(float)Math.Min(500,damaging/live.Content.JoulesPerOccupantHp),1);
                    MarkS3Combat(next,work.Now);work.Characters[seat.CharacterId]=next;work.RequiredCharacterWrites.Add(seat.CharacterId);
                    if(next.Vitals.Life==S2LifeState.Dead)
                    {
                        // Safe body placement и shared S2 corpse/денежная потеря — один world commit.
                        var safe=ReserveS4VehicleExit(work,seat.CharacterId,live.Id,true)??throw new InvalidOperationException("S4_VEHICLE_IMPACT_NO_SAFE_BODY");
                        next.X=safe.X;next.Y=safe.Y;next.Z=safe.Z;
                        Guid deathOperation=S1InventoryCatalog.DeterministicId(damageOperation,"death:"+seat.CharacterId);
                        var death=S2LifeRules.ProposeDeath(next,deathOperation,S1InventoryCatalog.DeterministicId(deathOperation,"corpse"),DateTimeOffset.FromUnixTimeSeconds(work.Now));
                        work.Characters[seat.CharacterId]=death.Character;
                        work.AdditionalEntities.Add(new EntityWrite(death.Corpse.Id,"corpse",0,S2Corpse.Format,death.Corpse.Encode(),false,DateTimeOffset.FromUnixTimeSeconds(death.Corpse.ExpiresUnixSeconds)));
                        S4VehicleRules.DropCarriedParts(fleet,seat.CharacterId,seat.BodyId,death.Corpse.Id);S4VehicleRules.ReleaseOccupant(fleet,seat.CharacterId,seat.BodyId);
                        plan.Exits.Add(new S4VehicleExit{Character=seat.CharacterId,Body=seat.BodyId,Vehicle=live.Id,Position=new Vector3(safe.X,safe.Y,safe.Z),Yaw=safe.Yaw});
                    }
                    else if(displaced.Contains(seat.CharacterId))StageS4VehicleRelease(work,seat.CharacterId,seat.BodyId,live.Id,true);
                    float hp=Math.Max(0,before.Vitals.Parts.Sum()-work.Characters[seat.CharacterId].Vitals.Parts.Sum());
                    if(hp>0)
                    {
                        var e=ResultEvent(S1InventoryCatalog.DeterministicId(damageOperation,"occupant:"+seat.CharacterId),work.Characters[seat.CharacterId],S3ProgressEventKind.WorldAction,S3Skill.None,Math.Max(1,(int)Math.Ceiling(hp)),"vehicle-impact-taken");
                        await VerifyS3EventUnclaimedAsync(e.Id);AddS3EventReceipt(work,e);StageS4TerritoryEvents(work,new[]{e});
                        ApplyProgress(work,S3ProgressRules.ApplyEvent(work.Realm.Progress,work.Characters,e.Actor,S1InventoryCatalog.DeterministicId(e.Id,"progress"),work.Now,e,ProgressAccess(work.Realm,e.Actor,work.Characters),ProgressSettings(work.Realm)));
                    }
                }
            }
            plan.Collisions[live.Id]=count;
        }
    }
}
