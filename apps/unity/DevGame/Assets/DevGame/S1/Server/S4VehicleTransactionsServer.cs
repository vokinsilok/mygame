using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.S2.Communication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevGame.Prototype.Core;
using DevGame.World.Server;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated
    {
        sealed class S4VehicleExit
        {
            public Guid Character,Body,Vehicle;
            public Vector3 Position;
            public float Yaw;
        }
        sealed class S4VehicleCommitPlan
        {
            public readonly Dictionary<Guid,S4VehiclePhysicsSample> Samples=new Dictionary<Guid,S4VehiclePhysicsSample>();
            public readonly Dictionary<Guid,Vector2Int> Supplies=new Dictionary<Guid,Vector2Int>();
            public readonly List<Guid> Contacts=new List<Guid>();
            public readonly Dictionary<Guid,S4ContactCharacter> Injuries=new Dictionary<Guid,S4ContactCharacter>();
            public readonly List<S4VehicleExit> Exits=new List<S4VehicleExit>();
            public readonly HashSet<Guid> ExplicitRestores=new HashSet<Guid>();
            public readonly HashSet<Guid> VehicleIds=new HashSet<Guid>();
        }
        // LockS3Work вызывает ДО установки Busy/await. Снимок physics — только настоящий motor.
        void CaptureS4VehiclesBeforeWork(IEnumerable<Guid> characters)
        {
            if(!s4VehiclesActivated||s4VehicleBooting)return;
            var ids=new HashSet<Guid>(characters);RefreshS4VehicleIndex();
            foreach(var v in s3Realm.Vehicles.Vehicles.Where(v=>v.Seats.Any(s=>ids.Contains(s.CharacterId))))
                if(s4LiveVehicles.TryGetValue(v.Id,out var live)&&!live.Frozen&&live.Motor.TryCaptureTrustedSample(out var sample))
                    ((IS4VehiclePhysicsAuthority)this).PublishPhysics(sample);
        }
        S4VehicleCommitPlan S4Plan(S3Work work)=>work.S4Vehicles??(work.S4Vehicles=new S4VehicleCommitPlan());
        IEnumerable<Guid> S4VehicleAffectedCharacters(Guid actor,JObject request)
        {
            if((string)request["action"]!="vehicle")yield break;
            var args=S3Args(request);if(!Guid.TryParse((string)args["vehicle"],out var id))yield break;
            var vehicle=s3Realm.Vehicles.Vehicles.SingleOrDefault(v=>v.Id==id);if(vehicle==null)yield break;
            foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))yield return seat.CharacterId;
        }
        void StageS4VehicleBoundary(S3Work work,Guid vehicleId,bool damage=false)
        {
            if(!damage&&HasS4VehicleContact(vehicleId))throw new InvalidOperationException("Столкновение транспорта ещё сохраняется");
            StageS4TerritoryBoundary(work);var plan=S4Plan(work);if(!plan.VehicleIds.Add(vehicleId))return;
            var vehicle=work.Realm.Vehicles.Vehicles.Single(v=>v.Id==vehicleId);
            if(vehicle.Seats.Any(s=>s.CharacterId!=Guid.Empty&&!work.Characters.ContainsKey(s.CharacterId)))throw new InvalidOperationException("S4_VEHICLE_OCCUPANT_WRITE_REQUIRED");
            if(vehicle.Location!=S4VehicleLocation.World)return;
            if(!s4LiveVehicles.TryGetValue(vehicleId,out var live)||live.Latest==null||live.Latest.Observation.RuntimeEpoch!=work.Realm.Vehicles.RuntimeEpoch)
                throw new InvalidOperationException("S4_VEHICLE_PHYSICS_NOT_READY");
            var sample=live.Latest;
            if(damage&&!live.Motor.TryCaptureCollisionFence(out sample))throw new InvalidOperationException("S4_COLLISION_CURRENT_PHYSICS_FENCE");
            if(!damage&&!stopping&&S4VehicleNow-sample.Observation.SimulationMilliseconds>1000)throw new InvalidOperationException("S4_VEHICLE_PHYSICS_STALE");
            live.Frozen=true;plan.Samples.Add(vehicleId,sample);
            S4VehicleRules.CapturePhysics(work.Realm.Vehicles,sample.Observation);
            S4VehicleRules.CaptureOccupants(work.Realm.Vehicles,vehicleId,work.Characters,
                sample.Seats.ToDictionary(s=>s.CharacterId,s=>s.Pose));
            int fuel=checked((int)Math.Floor(live.FuelMl)),fluid=checked((int)Math.Floor(live.FluidMl));
            S4VehicleRules.ConsumeSupplies(work.Realm.Vehicles,vehicleId,fuel,fluid);plan.Supplies.Add(vehicleId,new Vector2Int(fuel,fluid));
            S4VehicleRules.AdvanceSimulation(work.Realm.Vehicles,s4VehicleEpoch,sample.Observation.SimulationMilliseconds,s4VehicleSettings);
            foreach(var interrupted in s4VehicleWork.Values.Where(w=>w.Vehicle==vehicleId&&w.Interrupted))S4VehicleRules.InterruptWork(work.Realm.Vehicles,interrupted.Actor);
        }
        bool S4SupplyBoundaryPending(S4LiveVehicle live)
        {
            return live.CommittedFuelMl>0&&live.FuelMl>=live.CommittedFuelMl||live.CommittedFluidMl>0&&live.FluidMl>=live.CommittedFluidMl;
        }
        S4VehiclePose ReserveS4VehicleExit(S3Work work,Guid character,Guid vehicleId,bool allowWorldSpawn)
        {
            var vehicle=work.Realm.Vehicles.Vehicles.Single(v=>v.Id==vehicleId);var origin=vehicle.Pose;
            var runtime=s4LiveVehicles.TryGetValue(vehicleId,out var current)?current:null;
            float radius=runtime==null?2:Math.Max(runtime.Content.IssueHalfExtents.x,runtime.Content.IssueHalfExtents.z)+.8f;
            // Сервер выбирает реальные опоры вокруг hull, клиентские точки отсутствуют.
            for(int ring=0;ring<3;ring++)for(int sector=0;sector<12;sector++)
            {
                float angle=(origin.Yaw+sector*30)*Mathf.Deg2Rad,distance=radius+ring;
                var near=new Vector3(origin.X+Mathf.Sin(angle)*distance,origin.Y,origin.Z+Mathf.Cos(angle)*distance);
                if(S4WorldEnabled?!RequireS4Destination(work,character,Guid.Empty,near,2):!s4VehicleStreaming.IsCollisionReady(near,2))continue;
                int count=work.Reservations.Count;var safe=ReserveS3Point(work,character,new S3StoragePoint{X=near.x,Y=near.y,Z=near.z},false);
                if(safe==null)continue;
                // Обычный Exit ограничен настоящим VEH range. Boot/cleanup может выбрать available spawn.
                if(!allowWorldSpawn&&Vector3.Distance(new Vector3(safe.X,safe.Y,safe.Z),new Vector3(origin.X,origin.Y,origin.Z))>s4VehicleSettings.InteractionMeters*2)
                {DestroyS4LastReservation(work,count);continue;}
                return S4VehicleRules.PoseFromPhysics(safe.X,safe.Y,safe.Z,origin.Yaw);
            }
            if(!allowWorldSpawn)return null;
            var actor=work.Characters[character];var settings=SpawnSettings(work.Realm,character,work.Characters);
            var available=S3SpawnRules.Available(work.Realm.Spawn,work.Realm.Society,character,work.Now,SpawnAccess(work.Realm,character,actor),settings);
            foreach(var point in available.Points)
            {
                var definition=settings.Points.SingleOrDefault(p=>p.Id==point.Id);if(definition==null)continue;
                if(S4WorldEnabled&&definition.BunkerId!=Guid.Empty)continue; // Аварийный выход из транспорта остаётся на surface.
                if(S4WorldEnabled?!RequireS4Destination(work,character,Guid.Empty,new Vector3(definition.X,definition.Y,definition.Z),6):!s4VehicleStreaming.IsCollisionReady(new Vector3(definition.X,definition.Y,definition.Z),2))continue;
                var safe=ReserveS3Point(work,character,new S3StoragePoint{X=definition.X,Y=definition.Y,Z=definition.Z});
                if(safe!=null)return S4VehicleRules.PoseFromPhysics(safe.X,safe.Y,safe.Z,0);
            }
            return null;
        }
        void DestroyS4LastReservation(S3Work work,int from)
        {for(int i=work.Reservations.Count-1;i>=from;i--){var value=work.Reservations[i];foreach(var c in value.GetComponents<Collider>())c.enabled=false;Destroy(value);work.Reservations.RemoveAt(i);}}
        void StageS4VehicleRelease(S3Work work,Guid character,Guid body,Guid vehicleId,bool worldSpawn)
        {
            StageS4TerritoryBoundary(work);
            if(S4Plan(work).Exits.Any(e=>e.Character==character&&e.Body==body))return;
            var state=work.Characters[character];if(state.BodyId!=body)return;
            var pose=ReserveS4VehicleExit(work,character,vehicleId,worldSpawn)??throw new InvalidOperationException("S4_VEHICLE_NO_SAFE_EXIT");
            S4VehicleRules.ReleaseOccupant(work.Realm.Vehicles,character,body);state.X=pose.X;state.Y=pose.Y;state.Z=pose.Z;
            if(state.Death!=null&&state.Death.BodyId==body){state.Death.X=pose.X;state.Death.Y=pose.Y;state.Death.Z=pose.Z;}
            work.RequiredCharacterWrites.Add(character);S4Plan(work).Exits.Add(new S4VehicleExit{Character=character,Body=body,Vehicle=vehicleId,
                Position=new Vector3(pose.X,pose.Y,pose.Z),Yaw=pose.Yaw});
        }
        // Общая damage/death/body/restore граница. Вызывать до durable write, в том же work.
        void StageS4VehicleBodyChanges(S3Work work)
        {
            if(work.Realm?.Vehicles==null)return;
            foreach(var pair in work.Characters.ToArray())
            {
                var state=pair.Value;
                if(state.Death!=null&&state.Death.BodyId==state.BodyId)
                    S4VehicleRules.DropCarriedParts(work.Realm.Vehicles,state.CharacterId,state.BodyId,state.Death.CorpseId);
                foreach(var vehicle in work.Realm.Vehicles.Vehicles)
                    foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId==pair.Key).ToArray())
                    {
                        if(seat.BodyId!=state.BodyId){StageS4TerritoryBoundary(work);S4VehicleRules.ReleaseOccupant(work.Realm.Vehicles,pair.Key,seat.BodyId);continue;}
                        bool moved=work.Before.TryGetValue(pair.Key,out var bytes)&&S4Moved(ExpeditionState.Decode(bytes),state);
                        bool invalid=state.Vitals.Life==S2LifeState.Dead||state.Health<=0||s4VehicleReconcileCharacters.Contains(pair.Key)||
                            (string)work.Request?["action"]=="spawn-select"||moved;
                        if(!invalid)continue;
                        StageS4VehicleRelease(work,pair.Key,seat.BodyId,vehicle.Id,true);
                    }
            }
        }
        static bool S4Moved(ExpeditionState before,ExpeditionState after)
            =>Math.Abs(before.X-after.X)>.1f||Math.Abs(before.Y-after.Y)>.1f||Math.Abs(before.Z-after.Z)>.1f;
        void ValidateS4VehicleCommit(S3Work work)
        {
            if(s4VehicleSettings==null)return; // Старые world restore/deadline commits предшествуют vehicle bootstrap.
            StageS4VehicleBodyChanges(work);S4VehicleRules.Validate(work.Realm.Vehicles,S4VehicleSettingsFor(work.Realm));
            S4VehicleRules.ValidateCustody(work.Realm.Vehicles,work.Characters,null);
            foreach(var state in work.Characters.Values)
                if(S4VehicleRules.AdditionalCarriedGrams(work.Realm.Vehicles,state.CharacterId)>0&&(long)state.WeightGrams+S4VehicleRules.AdditionalCarriedGrams(work.Realm.Vehicles,state.CharacterId)>state.CarryLimitGrams)
                    throw new InvalidOperationException("S4_VEHICLE_CARRIED_PART_OVERWEIGHT");
            // Текущий doc8 ограничен настоящим store. Это НЕ обещание full fleet на100000UID.
            if(S3Bytes(work.Realm.Vehicles).Length>4*1024*1024)throw new InvalidOperationException("S4_VEHICLE_ENTITY_4MIB_MIGRATION_REQUIRED");
        }
        WorldTransaction PrepareS4VehicleEventCommit(S3Work work,WorldTransaction raw)
        {
            ValidateS4VehicleCommit(work);
            var entities=raw.Entities.Select(entity=>
            {
                if(entity.Kind!="corpse"||entity.Tombstone)return entity;
                var corpse=S2Corpse.Decode(entity.Payload);
                if(!work.Characters.TryGetValue(corpse.OwnerCharacterId,out var character)||character.Death==null||character.Death.CorpseId!=corpse.Id)return entity;
                var death=character.Death;
                if(corpse.X==death.X&&corpse.Y==death.Y&&corpse.Z==death.Z)return entity;
                var placed=corpse.WithPosition(death.X,death.Y,death.Z);
                return new EntityWrite(entity.EntityId,entity.Kind,entity.ExpectedVersion,S2Corpse.Format,placed.Encode(),false,entity.ExpiresAt);
            }).ToArray();
            return new WorldTransaction(raw.ServerId,raw.ActorCharacterId,raw.OperationId,raw.Characters,entities,raw.Result,raw.OptionalResourceMutation,raw.OptionalIdentityWrite);
        }
        // После durable ACK и публикации realm, ДО обычных SetServerState/restore40.
        void CompleteS4VehicleCommit(S3Work work)
        {
            RefreshS4VehicleIndex();var plan=work.S4Vehicles;if(plan==null)return;
            foreach(var contact in plan.Contacts)AcknowledgeS4VehicleContact(contact);
            PublishS4CollisionInjuries(plan.Injuries.Values);
            foreach(var exit in plan.Exits)
            {
                bool done=true;var session=sessions.Values.FirstOrDefault(s=>s.Character==exit.Character&&s.State?.BodyId==exit.Body);
                try
                {
                    if(session?.Player!=null)
                    {
                        var avatar=session.Player.Avatar;
                        if(avatar.VehicleSeated.Value||avatar.ServerVehicleExitPending)
                        {
                            done=s4LiveVehicles.TryGetValue(exit.Vehicle,out var live)&&live.Replica.ServerCompleteExit(exit.Character,exit.Body,exit.Position,exit.Yaw);
                            if(!done&&s4LostBindings.TryGetValue(exit.Character,out var lost)&&lost.BodyId==exit.Body&&lost.Avatar==avatar)
                                done=avatar.TryServerCompleteVehicleExit(lost.VehicleNetworkId,lost.SeatAttachmentId,exit.Position,exit.Yaw);
                        }
                    }
                }
                catch(Exception){done=false;}
                if(done){s4VehicleReconcileCharacters.Remove(exit.Character);s4LostBindings.Remove(exit.Character);ReleaseS4RetainedReservation(exit.Character);}
                else
                {
                    // Не освобождать резерв/капсулу по неуспешному runtime ACK.
                    s4VehicleReconcileCharacters.Add(exit.Character);
                    if(session?.Player!=null&&s4LiveVehicles.TryGetValue(exit.Vehicle,out var unresolved))
                        s4LostBindings[exit.Character]=new S4VehicleSeatLoss{VehicleId=exit.Vehicle,RuntimeEpoch=s4VehicleEpoch,CharacterId=exit.Character,BodyId=exit.Body,
                            Avatar=session.Player.Avatar,SeatAttachmentId=session.Player.Avatar.ServerVehicleSeatBindingId,VehicleNetworkId=unresolved.Network.NetworkObjectId,Reason="exit-runtime-retry"};
                    var reserve=work.Reservations.FirstOrDefault(r=>r!=null&&(r.transform.position-(exit.Position+Vector3.up*.9f)).sqrMagnitude<.01f);
                    if(reserve!=null){ReleaseS4RetainedReservation(exit.Character);s4RetainedExitReservations[exit.Character]=reserve;work.Reservations.Remove(reserve);}
                }
            }
            foreach(var id in plan.VehicleIds)
                if(s4LiveVehicles.TryGetValue(id,out var live))
                {
                    if(plan.Supplies.TryGetValue(id,out var spent)){live.FuelMl=Math.Max(0,live.FuelMl-spent.x);live.FluidMl=Math.Max(0,live.FluidMl-spent.y);}
                    if(plan.ExplicitRestores.Contains(id))live.PoseRevision=checked(live.PoseRevision+1);
                    live.LastAccounting=-1;live.Frozen=HasS4VehicleContact(live.Id);live.ProjectionPending=true;
                    live.LastCheckpoint=S4VehicleNow;
                    UpdateS4VehicleMass(live,work.Realm.Vehicles,work.Characters);
                }
            foreach(var id in s4VehicleWork.Keys.Where(id=>!work.Realm.Vehicles.Work.Any(w=>w.Id==id)).ToArray())
            {s4VehicleWork.Remove(id);s4VehicleOperationRolls.Remove(id);}
            ReconcileS4VehicleObjects();
        }
        void ProjectS4VehicleSeatsAfterUnlock(S3Work work)
        {
            if(work?.S4Vehicles==null||!s4VehiclesActivated)return;
            foreach(var id in work.S4Vehicles.VehicleIds)
                if(s4LiveVehicles.TryGetValue(id,out var live)&&s4VehicleIndex.TryGetValue(id,out var vehicle)&&vehicle.Location==S4VehicleLocation.World)
                {
                    if(!live.Frozen&&live.Motor.TryCaptureTrustedSample(out var sample))
                    {
                        try{live.Replica.ServerProjectCommittedSeats(vehicle,sample,ResolveS4VehicleBindings(vehicle));live.ProjectionPending=false;}
                        catch(Exception){live.ProjectionPending=true;}
                    }
                    if(live.ProjectionPending)foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))
                        if(sessions.Values.FirstOrDefault(s=>s.Character==seat.CharacterId)?.Player is S1Player player)player.Avatar.ServerMovementAllowed=false;
                }
        }
        void CompleteS4VehicleReload(IDictionary<Guid,ExpeditionState> characters)
        {
            if(!s4VehiclesActivated)return;
            var oldSeats=s4VehicleIndex.Values.SelectMany(v=>v.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>new {Vehicle=v.Id,Character=s.CharacterId,Body=s.BodyId})).ToArray();
            RefreshS4VehicleIndex();
            foreach(var pair in characters)
            {
                var session=sessions.Values.FirstOrDefault(s=>s.Character==pair.Key);var avatar=session?.Player?.Avatar;
                if(avatar==null||(!avatar.VehicleSeated.Value&&!avatar.ServerVehicleExitPending))continue;
                if(s3Realm.Vehicles.Vehicles.Any(v=>v.Seats.Any(s=>s.CharacterId==pair.Key&&s.BodyId==pair.Value.BodyId)))continue;
                var old=oldSeats.FirstOrDefault(s=>s.Character==pair.Key);
                if(old!=null&&s4LiveVehicles.TryGetValue(old.Vehicle,out var actual))
                {
                    actual.Replica.ServerCompleteExit(pair.Key,old.Body,new Vector3(pair.Value.X,pair.Value.Y,pair.Value.Z),0);
                    if(avatar.VehicleSeated.Value||avatar.ServerVehicleExitPending)
                        s4LostBindings[pair.Key]=new S4VehicleSeatLoss{VehicleId=old.Vehicle,RuntimeEpoch=s4VehicleEpoch,CharacterId=pair.Key,BodyId=old.Body,
                            Avatar=avatar,SeatAttachmentId=avatar.ServerVehicleSeatBindingId,VehicleNetworkId=actual.Network.NetworkObjectId,Reason="replay-runtime-retry"};
                }
                if(avatar.VehicleSeated.Value||avatar.ServerVehicleExitPending)s4VehicleReconcileCharacters.Add(pair.Key);
            }
            ReconcileS4VehicleObjects();
        }
        async Task RefreshS4VehicleCorpsesAfterAck(S3Work work)
        {
            foreach(var entity in work.AdditionalEntities.Where(e=>e.Kind=="corpse"&&!e.Tombstone))
            {
                var record=await store.ReadEntityAsync(worldId,entity.EntityId,lifetime.Token);
                if(record!=null&&!record.Tombstone)corpses[record.EntityId]=record;
            }
        }
        void ReleaseS4RetainedReservation(Guid character)
        {if(!s4RetainedExitReservations.TryGetValue(character,out var held))return;if(held!=null){foreach(var c in held.GetComponents<Collider>())c.enabled=false;Destroy(held);}s4RetainedExitReservations.Remove(character);}
        void AbortS4VehicleWork(S3Work work)
        {
            if(work?.S4Vehicles==null)return;
            foreach(var id in work.S4Vehicles.VehicleIds)if(s4LiveVehicles.TryGetValue(id,out var live))
            {live.LastAccounting=-1;live.Frozen=HasS4VehicleContact(live.Id);}
        }
        void UpdateS4VehicleMass(S4LiveVehicle live,S4VehicleState fleet,IDictionary<Guid,ExpeditionState> characters)
        {
            var vehicle=fleet.Vehicles.Single(v=>v.Id==live.Id);
            long grams=S4VehicleRules.CargoGrams(fleet,vehicle)+fleet.Parts.Where(p=>p.HolderId==vehicle.Id&&p.Location==S4VehiclePartLocation.Installed).Sum(p=>(long)p.WeightGrams);
            foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))
            {
                ExpeditionState state=characters!=null&&characters.TryGetValue(seat.CharacterId,out var captured)?captured:
                    s4VehicleSessions.TryGetValue(seat.CharacterId,out var session)?session.State:null;
                if(state==null||state.BodyId!=seat.BodyId){live.Frozen=true;return;}
                grams=checked(grams+(long)(live.Content.OccupantKg*1000)+state.WeightGrams+S4VehicleRules.AdditionalCarriedGrams(fleet,state.CharacterId));
            }
            live.Body.mass=live.Content.EmptyChassisKg+grams/1000f;
            live.CommittedFuelMl=fleet.Parts.Where(p=>p.HolderId==live.Id&&p.Location==S4VehiclePartLocation.Installed&&p.Kind==S4VehiclePartKind.Fuel).Select(p=>p.FillMl).DefaultIfEmpty(-1).Single();
            live.CommittedFluidMl=fleet.Parts.Where(p=>p.HolderId==live.Id&&p.Location==S4VehiclePartLocation.Installed&&p.Kind==S4VehiclePartKind.Fluid).Select(p=>p.FillMl).DefaultIfEmpty(-1).Single();
        }
        void AcknowledgeS4VehicleContact(Guid id)
        {
            s4PendingVehicleContacts.Remove(id);
            foreach(var live in s4LiveVehicles.Values)live.Collisions.RemoveAll(c=>c.Id==id);
        }
        void PublishS4CollisionInjuries(IEnumerable<S4ContactCharacter> injuries)
        {
            foreach(var hit in injuries)
            {
                var session=sessions.Values.FirstOrDefault(s=>s.Character==hit.Character&&s.State?.BodyId==hit.Body);
                if(session?.Player?.Avatar==null||session.Player.Avatar.NetworkObjectId!=hit.Avatar||
                    S2Communication.AdmissionScope((string)session.Ticket?["session_id"],(string)session.Ticket?["generation"])!=hit.Admission)continue;
                session.ExternalDamageRevision++;CancelExpeditionPending(session,"Действие прервано столкновением");
                // Reservation/craft уже сняты в том же durable clone; не запускать второй write после ACK.
                session.SurvivalJob=null;if(session.Player!=null)session.Player.ActionEnds.Value=0;
            }
        }
        void QuarantineS4VehicleCollision()
        {
            s4WorldEditQuarantined=true;s4WorldFailed=true;stopping=true;
            foreach(var session in sessions.Values){session.Authority?.Revoke();if(session.Player!=null)session.Player.Avatar.StopServerSimulation();}
            foreach(var live in s4LiveVehicles.Values)live.Frozen=true;
            game.Status="S4_VEHICLE_COLLISION_RECOVERY_REQUIRED";
            Debug.LogError("S4_VEHICLE_COLLISION_RECOVERY_REQUIRED: immutable contact/request retained; no rollback/refund/new operation");
        }
        async Task WatchS4VehicleContactDeadline(CancellationToken token)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10),token);
                if(!token.IsCancellationRequested&&!s4WorldEditQuarantined)QuarantineS4VehicleCollision();
            }
            catch(OperationCanceledException){}
        }
        async Task CommitS4VehicleContact(S4CollisionContact contact)
        {
            bool gate=false,lane=false,watching=false,committing=false;S3Work work=null;CancellationTokenSource deadlineWatch=null;
            try
            {
                // Тот же порядок, что world editor/frame: world gate -> существующий custom lane.
                gate=await s4WorldGate.WaitAsync(TimeSpan.FromSeconds(10),lifetime.Token);if(!gate)return;
                if(s4WorldFailed||s4WorldEditQuarantined||s4FrameQuarantined||contact.World!=worldId||contact.Boot!=s4WorldBoot||contact.Epoch!=s4VehicleEpoch)return;
                lane=await s3Lane.WaitAsync(TimeSpan.FromSeconds(10),lifetime.Token);if(!lane)return;
                s4WorldEditRunning=true;s4WorldEditBegan=Time.realtimeSinceStartupAsDouble;watching=true;
                // Нужен также во время graceful stopping, когда Update world watchdog уже не вызывается.
                deadlineWatch=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);_ = WatchS4VehicleContactDeadline(deadlineWatch.Token);
                var vehicles=contact.Vehicles().ToArray();
                var ids=contact.Characters().Select(c=>c.Character)
                    .Concat(vehicles.SelectMany(v=>s4VehicleIndex.TryGetValue(v.Vehicle,out var current)?current.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>s.CharacterId):Array.Empty<Guid>()))
                    .Concat(contact.Ballistic!=null?new[]{contact.Ballistic.Shooter}:vehicles.Select(v=>v.Cause).Where(c=>c.Kind==S4MotionKind.Player).Select(c=>c.Character))
                    .Append(contact.Coordinator).Distinct().ToArray();
                if(ids.Length>WorldTransaction.MaximumCharacters)throw new InvalidOperationException("S4_COLLISION_PARTICIPANT_BUDGET");
                Guid operation=S1InventoryCatalog.DeterministicId(worldId,"s4-vehicle-contact:"+contact.Id.ToString("D"));
                string fingerprint=S3Hash(S3Json(contact)),intent=S3Hash("S4_VEHICLE_CONTACT_1:"+fingerprint);
                // Receipt lookup до mutable body/part/pose validations: replay никогда не наносит урон ещё раз.
                var prior=await store.LoadWorldOperationAsync(worldId,operation,lifetime.Token);
                work=await LockS3Work(contact.Coordinator,operation,new JObject{["action"]="calendar-s4-vehicle-collision"},ids);
                if(prior!=null)
                {
                    var outcome=JObject.Parse(Encoding.UTF8.GetString(prior.Result));
                    var proof=await store.ReadEntityAsync(worldId,contact.Id,lifetime.Token);
                    if(proof==null||proof.Tombstone||proof.Kind!="s4-vehicle-contact")throw new InvalidOperationException("S4_COLLISION_RECEIPT_PROOF");
                    var savedProof=JObject.Parse(Encoding.UTF8.GetString(proof.Payload));
                    string originalFingerprint=(string)savedProof["fingerprint"];
                    bool canonical=(string)outcome["kind"]=="S3_INTENT_1"&&(string)outcome["intent"]==S3Hash("S4_VEHICLE_CONTACT_1:"+originalFingerprint)&&
                        (string)savedProof["contact"]?["Coordinator"]==prior.ActorCharacterId.ToString("D");
                    bool same=contact.Ballistic==null?prior.ActorCharacterId==contact.Coordinator&&originalFingerprint==fingerprint:
                        (string)savedProof["contact"]?["Ballistic"]?["Identity"]==contact.Ballistic.Identity;
                    // Тот же bullet/part receipt остаётся canonical и после ricochet/owner/epoch change/restart.
                    // Новый current snapshot не заменяет первый at-impact outcome и не наносит второй урон.
                    if(!canonical||!same)throw new InvalidOperationException("S4_COLLISION_OPERATION_BINDING");
                    if(!(savedProof["injuries"] is JArray injuries))throw new InvalidOperationException("S4_COLLISION_RECEIPT_PROOF");
                    work.S4MenuDurableAcknowledged=true; // Receipt подтверждён; любая ошибка публикации требует quarantine.
                    var result=await ReloadS3EventCommit(ids);
                    foreach(var session in work.Sessions)
                        AcceptSurvivor(session,result.Characters[session.Character],result.Versions[session.Character],"Столкновение уже сохранено");
                    foreach(var character in result.Characters.Values.Where(c=>c.Death!=null))
                    {var corpse=await store.ReadEntityAsync(worldId,character.Death.CorpseId,lifetime.Token);if(corpse!=null&&!corpse.Tombstone)corpses[corpse.EntityId]=corpse;}
                    bool sameRuntime=(string)savedProof["contact"]?["Boot"]==s4WorldBoot.ToString("D")&&(string)savedProof["contact"]?["Epoch"]==s4VehicleEpoch.ToString("D");
                    if(sameRuntime)PublishS4CollisionInjuries(contact.Characters().Where(c=>injuries.Any(j=>(string)j["Character"]==c.Character.ToString("D")&&
                        (string)j["Body"]==c.Body.ToString("D")&&(ulong?)j["Avatar"]==c.Avatar&&(string)j["Admission"]==c.Admission)));
                    AcknowledgeS4VehicleContact(contact.Id);
                    foreach(var captured in vehicles)if(s4LiveVehicles.TryGetValue(captured.Vehicle,out var live))
                    {live.Frozen=HasS4VehicleContact(live.Id);live.LastAccounting=-1;live.LastCheckpoint=S4VehicleNow;live.ProjectionPending=true;UpdateS4VehicleMass(live,s3Realm.Vehicles,result.Characters);S4Plan(work).VehicleIds.Add(live.Id);}
                    PublishS4BallisticVehicleUi(contact);return;
                }
                if(s4WorldEditQuarantined)throw new InvalidOperationException("S4_COLLISION_RECOVERY_REQUIRED");
                foreach(var captured in vehicles)
                {
                    if(!s4LiveVehicles.TryGetValue(captured.Vehicle,out var live)||captured.Epoch!=s4VehicleEpoch||live.PoseRevision!=captured.PoseRevision||
                        !work.Realm.Vehicles.Vehicles.Any(v=>v.Id==captured.Vehicle&&v.Location==S4VehicleLocation.World))
                        throw new InvalidOperationException("S4_COLLISION_LIVE_GENERATION_FENCE");
                    StageS4VehicleBoundary(work,captured.Vehicle,true);
                }
                await StageS4VehicleCollisionDamage(work,contact,fingerprint);
                S4Plan(work).Contacts.Add(contact.Id);
                work.AdditionalEntities.Add(new EntityWrite(contact.Id,"s4-vehicle-contact",0,1,
                    S3Bytes(new{fingerprint,contact,injuries=S4Plan(work).Injuries.Values.ToArray()})));
                work.Message=contact.Ballistic==null?"Столкновение сохранено":"Попадание по транспорту сохранено";
                double remaining=10-(Time.realtimeSinceStartupAsDouble-s4WorldEditBegan);
                if(remaining<=0){QuarantineS4VehicleCollision();throw new TimeoutException("S4_COLLISION_DEADLINE");}
                committing=true;await CommitS3Work(work,intent);PublishS4BallisticVehicleUi(contact);
            }
            catch(Exception error)
            {
                if(s4WorldEditQuarantined||work?.S4MenuDurableAcknowledged==true||committing&&(UncertainStoreFailure(error)||error is OperationCanceledException)||
                    error is InvalidOperationException binding&&(binding.Message=="S4_COLLISION_OPERATION_BINDING"||binding.Message=="S4_COLLISION_RECEIPT_PROOF"||binding.Message=="S4_COLLISION_LIVE_GENERATION_FENCE"||binding.Message=="S4_COLLISION_PROPERTY_GENERATION_FENCE"||binding.Message=="S4_COLLISION_CAUSALITY_BUDGET"||binding.Message=="S4_COLLISION_QUEUE_BINDING"))
                    QuarantineS4VehicleCollision();
                Debug.LogWarning("S4_VEHICLE_COLLISION_PENDING "+error.GetType().Name);
            }
            finally
            {
                if(deadlineWatch!=null){deadlineWatch.Cancel();deadlineWatch.Dispose();}
                // UNKNOWN держит те же тела/Busy/резервы/lane/gate до restart recovery.
                if(!s4WorldEditQuarantined)
                {UnlockS3Work(work);if(watching)s4WorldEditRunning=false;if(lane)s3Lane.Release();if(gate)s4WorldGate.Release();}
            }
        }
        async Task PumpS4VehicleCommit()
        {
            try
            {
                var contact=s4PendingVehicleContacts.Values.OrderBy(c=>c.AcceptedOrder).FirstOrDefault();
                if(contact!=null)
                {
                    try{contact=SealS4ContactStep(contact);}catch{QuarantineS4VehicleCollision();throw;}
                    await CommitS4VehicleContact(contact);return;
                }
                await s3Lane.WaitAsync(lifetime.Token);
                try
                {
                    if(s4VehicleWork.Values.Any(w=>w.Interrupted&&s3Realm.Vehicles.Vehicles.Any(v=>v.Id==w.Vehicle&&v.Location!=S4VehicleLocation.World)))
                    {await CheckpointS4VehicleStationTimers();return;}
                    var selected=s4LiveVehicles.Values.OrderByDescending(l=>l.Collisions.Count>0).ThenByDescending(l=>
                        s4VehicleIndex.TryGetValue(l.Id,out var v)&&v.Seats.Any(s=>s4VehicleReconcileCharacters.Contains(s.CharacterId))||s4LostBindings.Values.Any(b=>b.VehicleId==l.Id)).ThenBy(l=>l.LastCheckpoint).FirstOrDefault(l=>l.Latest!=null);
                    if(selected==null){await CheckpointS4VehicleStationTimers();return;}
                    var vehicle=s3Realm.Vehicles.Vehicles.Single(v=>v.Id==selected.Id);
                    var affected=vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty).Select(s=>s.CharacterId)
                        .Concat(s4LostBindings.Values.Where(b=>b.VehicleId==selected.Id).Select(b=>b.CharacterId))
                        .Concat(s4VehicleWork.Values.Where(w=>w.Vehicle==selected.Id&&w.Interrupted).Select(w=>w.Actor)).Distinct().ToArray();
                    Guid actor=affected.FirstOrDefault();if(actor==Guid.Empty)actor=await S4CommitCharacter();if(actor==Guid.Empty)return;
                    affected=affected.Append(actor).Distinct().ToArray();
                    Guid operation=Guid.NewGuid();string intent=S3Hash("S4_VEHICLE_CHECKPOINT_1:"+operation);
                    S3Work work=null;
                    try
                    {
                        work=await LockS3Work(actor,operation,new JObject{["action"]="calendar-s4-vehicles"},affected);
                        StageS4VehicleBoundary(work,selected.Id);
                        foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty&&s4VehicleReconcileCharacters.Contains(s.CharacterId)))
                            StageS4VehicleRelease(work,seat.CharacterId,seat.BodyId,vehicle.Id,true);
                        foreach(var lost in s4LostBindings.Values.Where(b=>b.VehicleId==selected.Id&&!vehicle.Seats.Any(s=>s.CharacterId==b.CharacterId)).ToArray())
                            StageS4VehicleRelease(work,lost.CharacterId,lost.BodyId,vehicle.Id,true);
                        work.Message="Транспорт сохранён";await CommitS3Work(work,intent);
                    }
                    finally{AbortS4VehicleWork(work);UnlockS3Work(work);}
                }
                finally{s3Lane.Release();}
            }
            catch(OperationCanceledException){}
            catch(Exception e){Debug.LogWarning("S4_VEHICLE_CHECKPOINT_PENDING "+e.GetType().Name);}
            finally{s4VehiclePumpRunning=false;}
        }
        // Когда все машины в гараже/эвакуации, отсутствие motor не останавливает server simulation clock.
        async Task CheckpointS4VehicleStationTimers()
        {
            if(!s3Realm.Vehicles.Vehicles.Any(v=>v.Location==S4VehicleLocation.Evacuating)&&!s4VehicleWork.Values.Any(w=>w.Interrupted))return;
            Guid actor=s4VehicleWork.Values.Where(w=>w.Interrupted).Select(w=>w.Actor).FirstOrDefault();
            if(actor==Guid.Empty)actor=await S4CommitCharacter();if(actor==Guid.Empty)return;
            Guid operation=Guid.NewGuid();S3Work work=null;
            try
            {
                work=await LockS3Work(actor,operation,new JObject{["action"]="calendar-s4-vehicle-stations"},new[]{actor});
                StageS4TerritoryBoundary(work);S4Plan(work);
                S4VehicleRules.AdvanceSimulation(work.Realm.Vehicles,s4VehicleEpoch,S4VehicleNow,s4VehicleSettings);
                foreach(var entry in s4VehicleWork.Values.Where(w=>w.Interrupted))S4VehicleRules.InterruptWork(work.Realm.Vehicles,entry.Actor);
                work.Message="Время эвакуации и мастерской сохранено";await CommitS3Work(work,S3Hash("S4_VEHICLE_STATION_CLOCK_1:"+operation));
            }
            finally{AbortS4VehicleWork(work);UnlockS3Work(work);}
        }
    }
}
