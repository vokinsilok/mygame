using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.Prototype.Core;
using Unity.Netcode;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace DevGame.S1.Server
{
    public sealed partial class S1Dedicated : IS4VehiclePhysicsAuthority
    {
        sealed class S4LiveVehicle
        {
            public Guid Id;
            public S4VehiclePrefab Content;
            public GameObject Object;
            public Rigidbody Body;
            public NetworkObject Network;
            public S4VehicleServerMotor Motor;
            public S4VehicleReplica Replica;
            public S4VehiclePhysicsSample Latest;
            public long PoseRevision=1, LastAccounting=-1,LastCheckpoint=-1;
            public double FuelMl, FluidMl;
            public int CommittedFuelMl=-1,CommittedFluidMl=-1;
            public bool Frozen, ProjectionPending;
            public Guid GrantedGeneration;
            public readonly List<S4VehicleCollisionSample> Collisions=new List<S4VehicleCollisionSample>();
        }
        readonly Dictionary<Guid,S4LiveVehicle> s4LiveVehicles=new Dictionary<Guid,S4LiveVehicle>();
        readonly Dictionary<Guid,S4Vehicle> s4VehicleIndex=new Dictionary<Guid,S4Vehicle>();
        readonly Dictionary<Guid,Session> s4VehicleSessions=new Dictionary<Guid,Session>();
        readonly Queue<S4VehicleSeatLoss> s4SeatLosses=new Queue<S4VehicleSeatLoss>();
        readonly HashSet<Guid> s4VehicleReconcileCharacters=new HashSet<Guid>();
        readonly Dictionary<Guid,S4VehicleSeatLoss> s4LostBindings=new Dictionary<Guid,S4VehicleSeatLoss>();
        readonly Dictionary<Guid,GameObject> s4RetainedExitReservations=new Dictionary<Guid,GameObject>();
        readonly Dictionary<Guid,S4VehicleWorkContinuity> s4VehicleWork=new Dictionary<Guid,S4VehicleWorkContinuity>();
        S4VehicleState s4IndexedFleet;
        S4VehicleSettings s4VehicleBaseSettings;
        S4VehicleContent s4VehicleContent;
        IPrototypeWorldStreaming s4VehicleStreaming;
        Guid s4VehicleEpoch=Guid.NewGuid();
        long s4VehicleClockOrigin;
        bool s4VehiclesActivated,s4VehiclePumpRunning,s4VehicleBooting=true;
        double s4VehicleNextCheckpoint;
        long S4VehicleNow=>Math.Max(s3Realm?.Vehicles?.LastSimulationMilliseconds??0,checked(S4Uptime-s4VehicleClockOrigin));

        void RefreshS4VehicleIndex()
        {
            var state=s3Realm?.Vehicles;if(ReferenceEquals(state,s4IndexedFleet))return;
            s4VehicleIndex.Clear();if(state!=null)foreach(var v in state.Vehicles)s4VehicleIndex.Add(v.Id,v);
            if(state!=null)
            {
                foreach(var live in s4LiveVehicles.Values){live.CommittedFuelMl=-1;live.CommittedFluidMl=-1;}
                foreach(var p in state.Parts)
                    if(p.Location==S4VehiclePartLocation.Installed&&s4LiveVehicles.TryGetValue(p.HolderId,out var live))
                    {if(p.Kind==S4VehiclePartKind.Fuel)live.CommittedFuelMl=p.FillMl;else if(p.Kind==S4VehiclePartKind.Fluid)live.CommittedFluidMl=p.FillMl;}
            }
            s4IndexedFleet=state;
        }
        bool TryS4LiveIdentity(ulong sender,out S4VehicleDriverIdentity identity,out Session session)
        {
            identity=null;session=null;
            if(s4VehicleBooting||!s3Ready||S4WorldEnabled&&sessions.TryGetValue(sender,out var spaceSession)&&S4CharacterSpace(spaceSession.Character)!=S4InterestIndex.Surface||!sessions.TryGetValue(sender,out var live)||!CurrentS3Admission(live)||
                live.Player.OwnerClientId!=sender||!live.Player.IsSpawned||!live.Player.Avatar.Ready.Value||
                live.State.BodyId==Guid.Empty||live.State.Health<=0||live.State.Vitals.Life!=S2LifeState.Conscious||live.State.Vitals.Sleeping||
                !Guid.TryParse((string)live.Ticket?["session_id"],out var sessionId)||sessionId==Guid.Empty||
                (string)live.Ticket?["server_id"]!=serverId||(long?)live.Ticket?["generation"]<=0)return false;
            identity=new S4VehicleDriverIdentity{CharacterId=live.Character,BodyId=live.State.BodyId,SessionId=sessionId,
                SenderClientId=sender,LeaseExpiresMonotonicSeconds=live.Authority.Deadline};session=live;return true;
        }
        bool IS4VehiclePhysicsAuthority.TryResolveInputSender(ulong sender,out S4VehicleDriverIdentity identity)
            =>TryS4LiveIdentity(sender,out identity,out _);
        bool IS4VehiclePhysicsAuthority.TryReadVehicle(Guid id,out S4VehiclePhysicsFrame frame)
        {
            frame=null;RefreshS4VehicleIndex();
            if(!s4VehiclesActivated||s4VehicleBooting||s3Realm==null||!s4VehicleIndex.TryGetValue(id,out var vehicle)||
                !s4LiveVehicles.TryGetValue(id,out var runtime)||runtime.Object==null||runtime.Body==null||s4VehicleSettings==null)return false;
            S4VehicleDriverIdentity driver=null;ExpeditionState character=null;
            var seat=vehicle.Seats.FirstOrDefault(s=>s.Index==0&&s.CharacterId!=Guid.Empty);
            if(seat!=null&&s4VehicleSessions.TryGetValue(seat.CharacterId,out var candidate)&&candidate.Player!=null&&
                TryS4LiveIdentity(candidate.Player.OwnerClientId,out var identity,out var current)&&ReferenceEquals(candidate,current)&&identity.BodyId==seat.BodyId)
            {driver=identity;character=current.State;}
            bool blocked=runtime.Frozen||stopping||vehicle.Seats.Any(s=>s.CharacterId!=Guid.Empty&&
                (s4VehicleReconcileCharacters.Contains(s.CharacterId)||s4VehicleSessions.TryGetValue(s.CharacterId,out var occupant)&&(occupant.Busy||occupant.Freezing||HasQueuedCombat(occupant))));
            long combat=0;foreach(var occupant in vehicle.Seats)if(s4VehicleSessions.TryGetValue(occupant.CharacterId,out var live))combat=Math.Max(combat,Math.Max(0,live.State.CombatUntilUnixSeconds-120));
            frame=new S4VehiclePhysicsFrame{State=s3Realm.Vehicles,Vehicle=vehicle,Society=s3Realm.Society,Settings=s4VehicleSettings,
                Driver=driver,DriverCharacter=character,SimulationMilliseconds=S4VehicleNow,UnixSeconds=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
                LastCombatUnixSeconds=combat,RestoreRevision=runtime.PoseRevision,TransactionPaused=blocked};return true;
        }
        bool IS4VehiclePhysicsAuthority.TrySampleWater(Vector3 point,out S4VehicleWaterSample sample)
        {sample=default;return s4VehicleContent!=null&&s4VehicleContent.TrySampleWater(point,out sample);}
        void IS4VehiclePhysicsAuthority.PublishPhysics(S4VehiclePhysicsSample sample)
        {
            // Unity callback: RAM + NGO public projection, без JSON/БД/await.
            if(sample?.Observation==null||sample.Observation.ServerId!=worldId||sample.Observation.RuntimeEpoch!=s4VehicleEpoch||
                !s4LiveVehicles.TryGetValue(sample.Observation.VehicleId,out var live)||live.Frozen||
                live.Latest!=null&&sample.Observation.SimulationMilliseconds<live.Latest.Observation.SimulationMilliseconds)return;
            long at=sample.Observation.SimulationMilliseconds;
            if(live.LastAccounting>=0&&at>live.LastAccounting)
            {
                long elapsed=at-live.LastAccounting;
                if(elapsed>1000){live.Frozen=true;Debug.LogError("S4_VEHICLE_ACCOUNTING_GAP");return;}
                // Трапеция/среднее не требуется: предыдущий server sample задаёт интервал удержанных controls.
                var previous=live.Latest;
                if(previous!=null&&s4VehicleIndex.TryGetValue(live.Id,out var committed)&&committed.EngineOn)
                {
                    double load=previous.Powered?Math.Max(Math.Abs(previous.Throttle),previous.Collective):0;
                    live.FuelMl+=elapsed/1000d*(live.Content.IdleFuelMlPerSecond+live.Content.FullLoadFuelMlPerSecond*load);
                    live.FluidMl+=elapsed/1000d*live.Content.FluidMlPerSecond;
                }
            }
            live.LastAccounting=at;live.Latest=sample;
            if(s4VehicleIndex.TryGetValue(live.Id,out var vehicle))live.Replica.ServerPublishMotion(sample,vehicle,live.PoseRevision);
            if(S4SupplyBoundaryPending(live))live.Frozen=true;
        }
        void IS4VehiclePhysicsAuthority.PublishCollision(S4VehicleCollisionSample sample)
        {
            if(sample.ServerId!=worldId||sample.RuntimeEpoch!=s4VehicleEpoch||sample.ContactCount<=0||
                !s4LiveVehicles.TryGetValue(sample.VehicleId,out var live)||live.Frozen)return;
            if(live.Collisions.Count>=64){live.Frozen=true;Debug.LogError("S4_VEHICLE_COLLISION_BACKLOG");return;}
            if(live.Motor.TryCaptureTrustedSample(out var fresh))((IS4VehiclePhysicsAuthority)this).PublishPhysics(fresh);
            live.Collisions.Add(sample);live.Frozen=true; // Critical lane обработает точный server event.
        }
        void EnqueueS4VehicleSeatLoss(S4VehicleSeatLoss loss)
        {
            if(loss.RuntimeEpoch!=s4VehicleEpoch||loss.CharacterId==Guid.Empty||loss.BodyId==Guid.Empty)return;
            if(s4SeatLosses.Count>=1024){Debug.LogError("S4_VEHICLE_SEAT_BACKLOG");_ = Shutdown();return;}
            s4SeatLosses.Enqueue(loss);
        }
        void StepS4VehicleRuntime()
        {
            if(!s4VehiclesActivated||s4VehicleBooting||!s3Ready)return;
            RefreshS4VehicleIndex();s4VehicleSessions.Clear();
            foreach(var session in sessions.Values.Where(s=>s.State!=null))s4VehicleSessions[session.Character]=session;
            while(s4SeatLosses.Count>0)
            {
                var loss=s4SeatLosses.Dequeue();var avatar=loss.Avatar;
                // Старый delayed callback не освобождает новую посадку/новое тело.
                if(avatar!=null&&avatar.ServerVehicleSeatBindingId!=loss.SeatAttachmentId)continue;
                if(s4VehicleSessions.TryGetValue(loss.CharacterId,out var current)&&current.State.BodyId!=loss.BodyId)continue;
                s4LostBindings[loss.CharacterId]=loss;s4VehicleReconcileCharacters.Add(loss.CharacterId);
            }
            foreach(var vehicle in s3Realm.Vehicles.Vehicles)
                foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))
                    if(!s4VehicleSessions.TryGetValue(seat.CharacterId,out var session)||session.Player==null||
                        !TryS4LiveIdentity(session.Player.OwnerClientId,out var identity,out _)||identity.BodyId!=seat.BodyId)
                        s4VehicleReconcileCharacters.Add(seat.CharacterId);
            StepS4VehicleWorkContinuity();
            foreach(var live in s4LiveVehicles.Values)
            {
                if(!s4VehicleIndex.TryGetValue(live.Id,out var vehicle)||vehicle.Location!=S4VehicleLocation.World)continue;
                if(live.ProjectionPending&&!live.Frozen&&!vehicle.Seats.Any(s=>s4VehicleSessions.TryGetValue(s.CharacterId,out var busy)&&busy.Busy))
                {
                    try{if(live.Motor.TryCaptureTrustedSample(out var fresh)){live.Latest=fresh;live.Replica.ServerProjectCommittedSeats(vehicle,fresh,ResolveS4VehicleBindings(vehicle));live.ProjectionPending=false;}}
                    catch(Exception){live.Frozen=true;foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))s4VehicleReconcileCharacters.Add(seat.CharacterId);}
                }
                PublishS4VehicleControlGrant(live,vehicle);RefreshS4VehicleObservers(live,vehicle);
            }
            foreach(var id in s4VehicleReconcileCharacters)
                if(s4VehicleSessions.TryGetValue(id,out var pending)&&pending.Player!=null)pending.Player.Avatar.ServerMovementAllowed=false;
            bool critical=s4VehicleReconcileCharacters.Count>0||s4VehicleWork.Values.Any(w=>w.Interrupted)||s4LiveVehicles.Values.Any(v=>v.Collisions.Count>0||S4SupplyBoundaryPending(v));
            if(!s4VehiclePumpRunning&&(critical||Time.realtimeSinceStartupAsDouble>=s4VehicleNextCheckpoint))
            {s4VehiclePumpRunning=true;s4VehicleNextCheckpoint=Time.realtimeSinceStartupAsDouble+2;_ = PumpS4VehicleCommit();}
        }
        Dictionary<Guid,S4VehicleAvatarBinding> ResolveS4VehicleBindings(S4Vehicle vehicle)
        {
            var result=new Dictionary<Guid,S4VehicleAvatarBinding>();
            foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))
            {
                if(!s4VehicleSessions.TryGetValue(seat.CharacterId,out var session)||session.Player==null||
                    !TryS4LiveIdentity(session.Player.OwnerClientId,out var identity,out _)||identity.BodyId!=seat.BodyId)throw new InvalidOperationException("S4_VEHICLE_SEAT_SESSION_CHANGED");
                result.Add(seat.CharacterId,new S4VehicleAvatarBinding{CharacterId=seat.CharacterId,BodyId=seat.BodyId,Avatar=session.Player.Avatar});
            }
            return result;
        }
        void PublishS4VehicleControlGrant(S4LiveVehicle live,S4Vehicle vehicle)
        {
            var generation=live.Motor.ControlGeneration;if(generation==live.GrantedGeneration)return;
            var seat=vehicle.Seats.FirstOrDefault(s=>s.Index==0&&s.CharacterId!=Guid.Empty);
            if(generation==Guid.Empty||seat==null||!s4VehicleSessions.TryGetValue(seat.CharacterId,out var driver)||driver.Player==null||
                !TryS4LiveIdentity(driver.Player.OwnerClientId,out var identity,out _)||identity.BodyId!=seat.BodyId)return;
            try
            {
                var grant=ProjectS4VehicleControl(driver,vehicle.Id,Guid.Empty);
                live.GrantedGeneration=generation;SendS3(driver,grant);
            }
            catch(InvalidOperationException){ } // Grant не выдаётся до совпадения seat/avatar/motor.
        }
        bool S4VehicleObserver(Guid id,ulong peer)
        {
            if(!s4VehicleIndex.TryGetValue(id,out var vehicle)||vehicle.Location!=S4VehicleLocation.World||
                !sessions.TryGetValue(peer,out var observer)||!CurrentS3Admission(observer)||observer.Player==null||S4WorldEnabled&&S4CharacterSpace(observer.Character)!=S4InterestIndex.Surface||
                (string)observer.Ticket?["server_id"]!=serverId)return false;
            if(vehicle.Seats.Any(s=>s.CharacterId==observer.Character&&s.BodyId==observer.State.BodyId))return true;
            var origin=s4LiveVehicles[id].Object.transform.position;
            return (observer.Player.transform.position-origin).sqrMagnitude<=400*400;
        }
        void RefreshS4VehicleObservers(S4LiveVehicle live,S4Vehicle vehicle)
        {
            if(S4WorldEnabled)return; // Единственный S4 publisher — S4NetworkInterest, включая occupants.
            if(!live.Network.IsSpawned)return;
            foreach(var peer in game.Network.ConnectedClientsIds)
            {
                if(peer==NetworkManager.ServerClientId)continue;
                bool allowed=S4VehicleObserver(vehicle.Id,peer);
                if(!allowed){if(live.Network.IsNetworkVisibleTo(peer))live.Network.NetworkHide(peer);continue;}
                // Одна public группа: occupant shell появляется до vehicle seat reference.
                foreach(var seat in vehicle.Seats.Where(s=>s.CharacterId!=Guid.Empty))
                    if(s4VehicleSessions.TryGetValue(seat.CharacterId,out var occupant)&&occupant.Player!=null)
                    {var body=occupant.Player.GetComponent<NetworkObject>();if(body.IsSpawned&&!body.IsNetworkVisibleTo(peer))body.NetworkShow(peer);}
                if(!live.Network.IsNetworkVisibleTo(peer))live.Network.NetworkShow(peer);
            }
        }
        void InstallS4VehicleMessages()
        {
            game.Network.CustomMessagingManager.RegisterNamedMessageHandler("s4-vehicle-control",(sender,reader)=>
            {
                if(reader.Length-reader.Position!=84||!TryS4LiveIdentity(sender,out _,out _))return;
                try
                {
                    reader.ReadValueSafe(out uint format);if(format!=1)return;
                    Guid id=ReadS4ControlGuid(ref reader),epoch=ReadS4ControlGuid(ref reader),generation=ReadS4ControlGuid(ref reader);
                    reader.ReadValueSafe(out ulong sequence);reader.ReadValueSafe(out float throttle);reader.ReadValueSafe(out float steer);reader.ReadValueSafe(out float brake);
                    reader.ReadValueSafe(out float pitch);reader.ReadValueSafe(out float roll);reader.ReadValueSafe(out float collective);
                    if(s4LiveVehicles.TryGetValue(id,out var live))live.Motor.TrySubmitInput(sender,new S4VehicleControlIntent{RuntimeEpoch=epoch,ControlGeneration=generation,
                        Sequence=sequence,Throttle=throttle,Steer=steer,Brake=brake,Pitch=pitch,Roll=roll,Collective=collective});
                }catch(OverflowException){}catch(InvalidOperationException){}
            });
        }
        static Guid ReadS4ControlGuid(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out ulong low);reader.ReadValueSafe(out ulong high);var bytes=new byte[16];
            Array.Copy(BitConverter.GetBytes(low),0,bytes,0,8);Array.Copy(BitConverter.GetBytes(high),0,bytes,8,8);return new Guid(bytes);
        }
    }
}
