using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.S2.Communication;
using System.Globalization;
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
            public S4VehicleBallisticRig BallisticRig;
            public S4VehiclePhysicsSample Latest;
            public long PoseRevision=1, LastAccounting=-1,LastCheckpoint=-1;
            public double FuelMl, FluidMl;
            public int CommittedFuelMl=-1,CommittedFluidMl=-1;
            public bool Frozen, ProjectionPending;
            public Guid GrantedGeneration;
            public S4MotionCause Cause=S4MotionCause.Environment;
            public long CausePoseRevision=1,RestSince=-1;
            public double LastActiveIntent=-1;
            public bool LastIntentActive;
            public readonly List<S4CollisionContact> Collisions=new List<S4CollisionContact>();
        }
        // Только скалярные immutable значения: ни Unity object, ни mutable session/seat/Vector3 в receipt.
        readonly struct S4ContactPoint
        {
            public readonly float X,Y,Z;
            public S4ContactPoint(Vector3 p){X=p.x;Y=p.y;Z=p.z;}
            public Vector3 Vector()=>new Vector3(X,Y,Z);
        }
        enum S4MotionKind { Unknown, Environment, Player }
        sealed class S4MotionCause
        {
            public static readonly S4MotionCause Unknown=new S4MotionCause(S4MotionKind.Unknown);
            public static readonly S4MotionCause Environment=new S4MotionCause(S4MotionKind.Environment);
            public readonly S4MotionKind Kind;
            public readonly Guid Vehicle,Epoch,Character,Body,Session,Generation;
            public readonly ulong Sequence,Avatar;
            public readonly string Admission,Space;
            public readonly long SimulationMilliseconds;
            public readonly S4ContactPoint Position;
            public readonly bool ProtectedAtAttack;
            S4MotionCause(S4MotionKind kind){Kind=kind;}
            public S4MotionCause(S4LiveVehicle live,S4VehicleDriverIdentity driver,S4VehicleControlIntent input,long at,bool protectedAtAttack,ulong avatar,Vector3 driverPosition)
            {Kind=S4MotionKind.Player;Vehicle=live.Id;Epoch=input.RuntimeEpoch;Character=driver.CharacterId;Body=driver.BodyId;Session=driver.SessionId;
                Generation=input.ControlGeneration;Sequence=input.Sequence;Avatar=avatar;Admission=driver.Admission;Space=S4InterestIndex.Surface;
                SimulationMilliseconds=at;Position=new S4ContactPoint(driverPosition);ProtectedAtAttack=protectedAtAttack;}
        }
        sealed class S4ContactCharacter
        {
            public readonly Guid Character,Body,SeatVehicle,SeatBinding;
            public readonly int SeatIndex;
            public readonly ulong Avatar;
            public readonly string Admission,Space;
            public readonly S4ContactPoint Position;
            public readonly bool ProtectedAtImpact;
            public readonly S2BodyPart Part;
            public S4ContactCharacter(Session session,Vector3 position,bool protect,S2BodyPart part,Guid seatVehicle,int seatIndex)
            {Character=session.Character;Body=session.State.BodyId;Avatar=session.Player.Avatar.NetworkObjectId;Admission=S2Communication.AdmissionScope((string)session.Ticket?["session_id"],(string)session.Ticket?["generation"]);
                Space=S4InterestIndex.Surface;Position=new S4ContactPoint(position);ProtectedAtImpact=protect;Part=part;SeatVehicle=seatVehicle;SeatIndex=seatIndex;SeatBinding=seatVehicle==Guid.Empty?Guid.Empty:session.Player.Avatar.ServerVehicleSeatBindingId;}
        }
        sealed class S4ContactVehicle
        {
            public readonly Guid Vehicle,Epoch,Hull,Owner;
            public readonly long PoseRevision;
            public readonly S4VehicleOwnerKind OwnerKind;
            public readonly S4ContactPoint Position;
            public readonly bool ProtectedAtImpact;
            public readonly S4MotionCause InputCause,Cause;
            public readonly bool ActiveAtImpact,DynamicAtImpact;
            public readonly double FreeJoules,BodyJoules,OccupantJoules;
            public readonly IReadOnlyList<S4ContactCharacter> Occupants;
            public S4ContactVehicle(S4LiveVehicle live,S4Vehicle vehicle,Guid epoch,Guid hull,bool protect,IEnumerable<S4ContactCharacter> occupants)
            {Vehicle=vehicle.Id;Epoch=epoch;Hull=hull;Owner=vehicle.OwnerId;OwnerKind=vehicle.OwnerKind;PoseRevision=live.PoseRevision;
                Position=new S4ContactPoint(live.Body.position);ProtectedAtImpact=protect;InputCause=live.CausePoseRevision==live.PoseRevision?live.Cause:S4MotionCause.Unknown;
                DynamicAtImpact=!live.Body.isKinematic;Cause=DynamicAtImpact?InputCause:S4MotionCause.Environment;
                ActiveAtImpact=DynamicAtImpact&&live.LastIntentActive&&live.Motor.ControlGeneration==Cause.Generation&&Time.realtimeSinceStartupAsDouble-live.LastActiveIntent<=live.Motor.ControlDeadmanSeconds;
                FreeJoules=live.Content.CollisionFreeJoules;BodyJoules=live.Content.JoulesPerBodyHp;OccupantJoules=live.Content.JoulesPerOccupantHp;
                Occupants=Array.AsReadOnly(occupants.ToArray());}
            public S4ContactVehicle(S4ContactVehicle source,S4MotionCause cause)
            {Vehicle=source.Vehicle;Epoch=source.Epoch;Hull=source.Hull;Owner=source.Owner;OwnerKind=source.OwnerKind;PoseRevision=source.PoseRevision;
                Position=source.Position;ProtectedAtImpact=source.ProtectedAtImpact;InputCause=source.InputCause;Cause=cause;
                ActiveAtImpact=source.ActiveAtImpact;DynamicAtImpact=source.DynamicAtImpact;FreeJoules=source.FreeJoules;BodyJoules=source.BodyJoules;OccupantJoules=source.OccupantJoules;Occupants=source.Occupants;}
        }
        sealed class S4CollisionContact
        {
            public readonly Guid Id,World,Boot,Epoch,Coordinator;
            public readonly long SimulationMilliseconds,UnixSeconds,AcceptedOrder;
            public readonly double FixedTime,Joules;
            public readonly string Space;
            public readonly S4ContactPoint Impulse,RelativeVelocity,Point,Normal;
            public readonly S4ContactVehicle First,Second;
            public readonly S4ContactCharacter Pedestrian;
            public readonly S4VehicleBallisticImpact Ballistic;
            // Внешний неидентифицированный dynamic body не объявляется AI/окружением по догадке.
            public readonly bool KnownEnvironment,NonPlayerActor,Sealed;
            public readonly IReadOnlyList<Guid> ResolutionContacts;
            public S4CollisionContact(Guid id,Guid world,Guid boot,Guid coordinator,S4VehicleCollisionSample raw,S4ContactVehicle first,S4ContactVehicle second,S4ContactCharacter pedestrian,bool environment,bool nonPlayerActor,long order)
            {AcceptedOrder=order;Id=id;World=world;Boot=boot;Epoch=raw.RuntimeEpoch;Coordinator=coordinator;SimulationMilliseconds=raw.SimulationMilliseconds;
                UnixSeconds=DateTimeOffset.UtcNow.ToUnixTimeSeconds();FixedTime=raw.FixedTime;Joules=.5d*Math.Abs(Vector3.Dot(raw.ImpulseNewtonSeconds,raw.RelativeVelocityMetresPerSecond));
                Space=S4InterestIndex.Surface;Impulse=new S4ContactPoint(raw.ImpulseNewtonSeconds);RelativeVelocity=new S4ContactPoint(raw.RelativeVelocityMetresPerSecond);
                Point=new S4ContactPoint(raw.ContactPoint);Normal=new S4ContactPoint(raw.ContactNormal);First=first;Second=second;Pedestrian=pedestrian;KnownEnvironment=environment;NonPlayerActor=nonPlayerActor;ResolutionContacts=Array.AsReadOnly(Array.Empty<Guid>());}
            public S4CollisionContact(S4CollisionContact source,S4MotionCause first,S4MotionCause second,IEnumerable<Guid> resolution)
            {AcceptedOrder=source.AcceptedOrder;Id=source.Id;World=source.World;Boot=source.Boot;Epoch=source.Epoch;Coordinator=source.Coordinator;SimulationMilliseconds=source.SimulationMilliseconds;
                UnixSeconds=source.UnixSeconds;FixedTime=source.FixedTime;Joules=source.Joules;Space=source.Space;Impulse=source.Impulse;RelativeVelocity=source.RelativeVelocity;Point=source.Point;Normal=source.Normal;
                First=new S4ContactVehicle(source.First,first);Second=source.Second==null?null:new S4ContactVehicle(source.Second,second);Pedestrian=source.Pedestrian;
                KnownEnvironment=source.KnownEnvironment;NonPlayerActor=source.NonPlayerActor;Ballistic=source.Ballistic;Sealed=true;ResolutionContacts=Array.AsReadOnly(resolution.OrderBy(id=>id).ToArray());}
            public S4CollisionContact(Guid id,Guid world,Guid boot,Guid epoch,Guid coordinator,long at,string space,S4ContactVehicle target,S4VehicleBallisticImpact ballistic,Vector3 point,Vector3 normal,long order)
            {AcceptedOrder=order;Id=id;World=world;Boot=boot;Epoch=epoch;Coordinator=coordinator;SimulationMilliseconds=at;UnixSeconds=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                FixedTime=Time.fixedTimeAsDouble;Joules=ballistic.AbsorbedJoules;Space=space;First=target;Ballistic=ballistic;Point=new S4ContactPoint(point);Normal=new S4ContactPoint(normal);
                Sealed=true;ResolutionContacts=Array.AsReadOnly(Array.Empty<Guid>());}
            public IEnumerable<S4ContactVehicle> Vehicles(){yield return First;if(Second!=null)yield return Second;}
            public IEnumerable<S4ContactCharacter> Characters()=>Vehicles().SelectMany(v=>v.Occupants).Where(c=>Ballistic?.Rider==null||c.Body!=Ballistic.Rider.Body)
                .Concat(Pedestrian==null?Array.Empty<S4ContactCharacter>():new[]{Pedestrian}).Concat(Ballistic?.Rider==null?Array.Empty<S4ContactCharacter>():new[]{Ballistic.Rider});
        }
        long s4VehicleImpactSequence;
        readonly Dictionary<Guid,S4CollisionContact> s4PendingVehicleContacts=new Dictionary<Guid,S4CollisionContact>();
        bool HasS4VehicleContact(Guid vehicle)=>s4PendingVehicleContacts.Values.Any(c=>c.First.Vehicle==vehicle||c.Second?.Vehicle==vehicle);
        readonly Dictionary<Guid,S4LiveVehicle> s4LiveVehicles=new Dictionary<Guid,S4LiveVehicle>();
        readonly Dictionary<Guid,S4Vehicle> s4VehicleIndex=new Dictionary<Guid,S4Vehicle>();
        readonly Dictionary<Guid,Session> s4VehicleSessions=new Dictionary<Guid,Session>();
        readonly Queue<S4VehicleSeatLoss> s4SeatLosses=new Queue<S4VehicleSeatLoss>();
        readonly HashSet<Guid> s4VehicleReconcileCharacters=new HashSet<Guid>();
        readonly Dictionary<Guid,S4VehicleSeatLoss> s4LostBindings=new Dictionary<Guid,S4VehicleSeatLoss>();
        readonly Dictionary<Guid,GameObject> s4RetainedExitReservations=new Dictionary<Guid,GameObject>();
        readonly Dictionary<Guid,S4VehicleWorkContinuity> s4VehicleWork=new Dictionary<Guid,S4VehicleWorkContinuity>();
        S4VehicleState s4IndexedFleet;
        Dictionary<Guid,S4VehiclePublicParts> s4VisibleParts=new Dictionary<Guid,S4VehiclePublicParts>();
        S4VehicleSettings s4VisiblePartsSettings;
        ulong s4VisiblePartsSequence;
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
            var state=s3Realm?.Vehicles;var settings=state!=null?s4VehicleSettings:null;
            if(ReferenceEquals(state,s4IndexedFleet)&&ReferenceEquals(settings,s4VisiblePartsSettings))return;
            // This is the same immutable committed snapshot used by motor authority; never a pending work clone.
            var projected=new Dictionary<Guid,S4VehiclePublicParts>();
            if(state!=null&&settings!=null)
            {
                var installed=state.Parts.Where(part=>part.Location==S4VehiclePartLocation.Installed).ToLookup(part=>part.HolderId);
                foreach(var vehicle in state.Vehicles)
                {
                    var model=settings.Models.Single(m=>m.Id==vehicle.ModelId);var next=S4VehiclePublicParts.FromCommitted(model,installed[vehicle.Id]);
                    if(s4VisibleParts.TryGetValue(vehicle.Id,out var previous)&&previous.SameContent(next))next.Sequence=previous.Sequence;
                    else next.Sequence=checked(++s4VisiblePartsSequence);projected.Add(vehicle.Id,next);
                }
            }
            s4VisibleParts=projected;s4VisiblePartsSettings=settings;
            s4VehicleIndex.Clear();if(state!=null)foreach(var v in state.Vehicles)s4VehicleIndex.Add(v.Id,v);
            if(state!=null)
            {
                foreach(var live in s4LiveVehicles.Values){live.CommittedFuelMl=-1;live.CommittedFluidMl=-1;}
                foreach(var p in state.Parts)
                    if(p.Location==S4VehiclePartLocation.Installed&&s4LiveVehicles.TryGetValue(p.HolderId,out var live))
                    {if(p.Kind==S4VehiclePartKind.Fuel)live.CommittedFuelMl=p.FillMl;else if(p.Kind==S4VehiclePartKind.Fluid)live.CommittedFluidMl=p.FillMl;}
            }
            s4IndexedFleet=state;
            foreach(var live in s4LiveVehicles.Values)
                if(live.Replica!=null&&live.Replica.IsSpawned&&live.Replica.VehicleUid.Value.ToString()==live.Id.ToString("D")&&s4VisibleParts.TryGetValue(live.Id,out var visible))live.Replica.ServerPublishCommittedParts(live.Id,visible);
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
                Admission=S4VehicleAdmission(live),SenderClientId=sender,LeaseExpiresMonotonicSeconds=live.Authority.Deadline};session=live;return true;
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
            long combat=vehicle.LastCombatUnixSeconds;foreach(var occupant in vehicle.Seats)if(s4VehicleSessions.TryGetValue(occupant.CharacterId,out var live))combat=Math.Max(combat,Math.Max(0,live.State.CombatUntilUnixSeconds-120));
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
            bool continuousRest=live.LastAccounting>=0&&at>=live.LastAccounting&&at-live.LastAccounting<=1000&&live.Latest!=null&&live.Latest.PhysicsContinuity==sample.PhysicsContinuity;
            live.LastAccounting=at;live.Latest=sample;
            if(live.CausePoseRevision!=live.PoseRevision){live.Cause=S4MotionCause.Unknown;live.CausePoseRevision=live.PoseRevision;live.RestSince=-1;}
            bool rest=continuousRest&&sample.MotorStatus==S4VehicleMotorStatus.Simulating&&!live.Body.isKinematic&&!sample.ActiveControl&&
                sample.LinearVelocityMetresPerSecond.sqrMagnitude<.0025f&&sample.AngularVelocityRadiansPerSecond.sqrMagnitude<.0025f;
            if(!rest)live.RestSince=-1;
            else if(live.RestSince<0)live.RestSince=at;
            else if(at-live.RestSince>=1000){live.Cause=S4MotionCause.Environment;live.LastActiveIntent=-1;}
            if(s4VehicleIndex.TryGetValue(live.Id,out var vehicle))
            {
                if(!s4VisibleParts.TryGetValue(live.Id,out var visible))throw new InvalidOperationException("S4_PUBLIC_PARTS_COMMITTED_INDEX_MISSING");
                live.Replica.ServerPublishCommittedParts(live.Id,visible);live.Replica.ServerPublishMotion(sample,vehicle,live.PoseRevision);
            }
            if(S4SupplyBoundaryPending(live))live.Frozen=true;
        }
        bool IS4VehiclePhysicsAuthority.TryAcceptControlCause(Guid vehicleId,S4VehicleControlIntent input,S4VehicleDriverIdentity sender)
        {
            if(sender==null||!s4LiveVehicles.TryGetValue(vehicleId,out var live)||live.Frozen||live.Body==null||
                input.RuntimeEpoch!=s4VehicleEpoch||!TryS4LiveIdentity(sender.SenderClientId,out var actual,out var session)||
                actual.CharacterId!=sender.CharacterId||actual.BodyId!=sender.BodyId||actual.SessionId!=sender.SessionId||actual.Admission!=sender.Admission||
                !live.Motor.TryReadCurrentControl(input.RuntimeEpoch,actual,out var generation,out var sequence)||
                generation!=input.ControlGeneration||sequence>=input.Sequence||!s4VehicleIndex.TryGetValue(vehicleId,out var vehicle)||
                !vehicle.Seats.Any(s=>s.Index==0&&s.CharacterId==actual.CharacterId&&s.BodyId==actual.BodyId)||
                !session.Player.Avatar.ServerHasVehicleSeat(live.Network.NetworkObjectId,0)||!live.Motor.TryCaptureDriverPosition(out var driverPosition))return false;
            bool active=Math.Abs(input.Throttle)>.01f||Math.Abs(input.Steer)>.01f||Math.Abs(input.Pitch)>.01f||Math.Abs(input.Roll)>.01f||input.Collective>.01f;
            live.LastIntentActive=active;
            if(active)
            {
                live.Cause=new S4MotionCause(live,actual,input,S4VehicleNow,S4PlayerProtected(driverPosition,S4InterestIndex.Surface),session.Player.Avatar.NetworkObjectId,driverPosition);
                live.CausePoseRevision=live.PoseRevision;live.LastActiveIntent=Time.realtimeSinceStartupAsDouble;live.RestSince=-1;
            }
            // Neutral/seat loss/revoke не стирают уже продолжающийся coasting источник.
            return true;
        }
        S4ContactCharacter CaptureS4ContactCharacter(Session session,Vector3 position,S2BodyPart part,Guid vehicle,int seatIndex=-1)
        {
            if(session?.State==null||session.Player?.Avatar==null||!Vulnerable(session)||!session.Player.Avatar.IsSpawned||
                session.State.BodyId==Guid.Empty||session.State.Vitals.Life==S2LifeState.Dead||S4WorldEnabled&&S4CharacterSpace(session.Character)!=S4InterestIndex.Surface)return null;
            return new S4ContactCharacter(session,position,S4PlayerProtected(position,S4InterestIndex.Surface),part,vehicle,seatIndex);
        }
        S4ContactVehicle CaptureS4ContactVehicle(S4LiveVehicle live)
        {
            if(!s4VehicleIndex.TryGetValue(live.Id,out var vehicle)||vehicle.Location!=S4VehicleLocation.World||live.Network==null||!live.Network.IsSpawned||
                live.Motor.VehicleId!=live.Id||!live.Motor.TryCaptureCollisionFence(out var sample)||sample.Observation.RuntimeEpoch!=s4VehicleEpoch)
                throw new InvalidOperationException("S4_COLLISION_VEHICLE_FENCE");
            var occupants=new List<S4ContactCharacter>();
            foreach(var pose in sample.Seats)
            {
                var session=sessions.Values.FirstOrDefault(s=>s.Character==pose.CharacterId&&s.State?.BodyId==pose.BodyId);
                if(session?.Player?.Avatar==null||!session.Player.Avatar.ServerHasVehicleSeat(live.Network.NetworkObjectId,pose.SeatIndex))continue;
                var target=CaptureS4ContactCharacter(session,new Vector3(pose.Pose.X,pose.Pose.Y,pose.Pose.Z),live.Content.ImpactBodyPart,live.Id,pose.SeatIndex);
                if(target!=null)occupants.Add(target);
            }
            var hull=s3Realm.Vehicles.Parts.Single(p=>p.HolderId==live.Id&&p.Location==S4VehiclePartLocation.Installed&&p.Kind==S4VehiclePartKind.Body);
            return new S4ContactVehicle(live,vehicle,s4VehicleEpoch,hull.Id,S4PlayerProtected(live.Body.position,S4InterestIndex.Surface),occupants);
        }
        static bool SameS4MotionCause(S4MotionCause a,S4MotionCause b)=>a.Kind==b.Kind&&(a.Kind!=S4MotionKind.Player||
            a.Vehicle==b.Vehicle&&a.Epoch==b.Epoch&&a.Character==b.Character&&a.Body==b.Body&&a.Generation==b.Generation&&a.Sequence==b.Sequence);
        static S4MotionCause MergeS4PassiveCause(S4MotionCause previous,S4MotionCause incoming)
        {
            if(SameS4MotionCause(previous,incoming)||incoming.Kind==S4MotionKind.Environment)return previous;
            if(previous.Kind==S4MotionKind.Environment)return incoming;
            return S4MotionCause.Unknown;
        }
        S4CollisionContact SealS4ContactStep(S4CollisionContact selected)
        {
            if(selected.Sealed)return selected;
            // Physics dispatch уже завершён до Update pump. Только frozen values, не поздний driver lookup.
            var group=s4PendingVehicleContacts.Values.Where(c=>!c.Sealed&&c.FixedTime==selected.FixedTime&&c.Epoch==selected.Epoch).ToArray();
            var nodes=group.SelectMany(c=>c.Vehicles()).GroupBy(v=>v.Vehicle).ToDictionary(g=>g.Key,g=>g.First());
            var causes=nodes.ToDictionary(p=>p.Key,p=>p.Value.Cause);
            var edges=nodes.Keys.ToDictionary(id=>id,id=>new HashSet<Guid>());
            foreach(var c in group.Where(c=>c.Second!=null&&c.Impulse.Vector().sqrMagnitude>0))
            {edges[c.First.Vehicle].Add(c.Second.Vehicle);edges[c.Second.Vehicle].Add(c.First.Vehicle);}
            // Env -> один доказанный Player -> Unknown. Монотонный bounded обход, порядок callbacks не влияет.
            var queue=new Queue<Guid>(nodes.Keys.Where(id=>causes[id].Kind!=S4MotionKind.Environment));int steps=0;
            while(queue.Count>0)
            {
                if(++steps>nodes.Count*3)throw new InvalidOperationException("S4_COLLISION_CAUSALITY_BUDGET");
                var source=queue.Dequeue();
                foreach(var id in edges[source])
                {
                    if(nodes[id].ActiveAtImpact||!nodes[id].DynamicAtImpact)continue;
                    var merged=MergeS4PassiveCause(causes[id],causes[source]);
                    if(SameS4MotionCause(merged,causes[id]))continue;
                    causes[id]=merged;queue.Enqueue(id);
                }
            }
            var evidence=group.Select(c=>c.Id).ToArray();
            foreach(var c in group)
            {
                var sealedContact=new S4CollisionContact(c,causes[c.First.Vehicle],c.Second==null?null:causes[c.Second.Vehicle],evidence);
                s4PendingVehicleContacts[c.Id]=sealedContact;
                var carrier=s4LiveVehicles[c.First.Vehicle];int index=carrier.Collisions.FindIndex(old=>old.Id==c.Id);
                if(index<0)throw new InvalidOperationException("S4_COLLISION_QUEUE_BINDING");carrier.Collisions[index]=sealedContact;
            }
            foreach(var node in nodes.Values)
                if(s4LiveVehicles.TryGetValue(node.Vehicle,out var live)&&live.PoseRevision==node.PoseRevision&&node.DynamicAtImpact&&!node.ActiveAtImpact)
                {live.Cause=causes[node.Vehicle];live.CausePoseRevision=node.PoseRevision;live.RestSince=-1;}
            return s4PendingVehicleContacts[selected.Id];
        }
        void IS4VehiclePhysicsAuthority.PublishCollision(S4VehicleCollisionSample sample,Collider actualOtherCollider)
        {
            if(sample.ServerId!=worldId||sample.RuntimeEpoch!=s4VehicleEpoch||sample.ContactCount<=0||sample.ContactSequence==0||
                !double.IsFinite(sample.FixedTime)||sample.FixedTime<0||s4WorldCoordinator==Guid.Empty||stopping||
                !s4LiveVehicles.TryGetValue(sample.VehicleId,out var live)||sample.RestoreRevision!=live.PoseRevision)return;
            // После первого freeze в том же physics step ещё приходят другие callbacks. Не терять их.
            var otherMotor=actualOtherCollider==null?null:actualOtherCollider.GetComponentInParent<S4VehicleServerMotor>();
            S4LiveVehicle other=null;S4ContactCharacter pedestrian=null;bool environment=false,nonPlayerActor=false;
            if(otherMotor!=null)
            {
                if(otherMotor==live.Motor)return;
                if(!s4LiveVehicles.TryGetValue(otherMotor.VehicleId,out other)||other.Motor!=otherMotor||other.Object!=otherMotor.gameObject)
                    throw new InvalidOperationException("S4_COLLISION_OTHER_GENERATION");
            }
            else if(actualOtherCollider!=null)
            {
                var player=actualOtherCollider.GetComponentInParent<S1Player>();
                if(player!=null)
                {
                    var session=sessions.Values.FirstOrDefault(s=>s.Player==player);
                    // Пассажир не становится вторым pedestrian-contact собственной машины.
                    if(player.Avatar.VehicleSeated.Value)return;
                    pedestrian=CaptureS4ContactCharacter(session,player.transform.position,HitPart(player,sample.ContactPoint,player.GetComponent<CharacterController>()?.height??1.8f),Guid.Empty);
                }
                if(player==null)
                {
                    var agent=actualOtherCollider.GetComponentInParent<S4PopulationReplica>();var prop=actualOtherCollider.GetComponentInParent<S4WorldPropReplica>();
                    var propId=prop==null?Guid.Empty:s4PropReplicas.Where(p=>p.Value==prop).Select(p=>p.Key).FirstOrDefault();
                    bool aiProp=prop!=null&&prop.IsSpawned&&s4WorldProps!=null&&s4WorldProps.Props.Any(p=>p.Id==propId&&p.OwnerAgent!=Guid.Empty&&p.Attack!=Guid.Empty&&
                        (p.Stage==S4WorldPropStage.Flight||p.Stage==S4WorldPropStage.Settling)&&(byte)p.Stage==prop.Stage.Value);
                    nonPlayerActor=agent!=null&&s4PopulationReplicas.Values.Any(o=>o==agent.gameObject)&&agent.IsSpawned||aiProp;
                    bool staticProp=prop!=null&&prop.IsSpawned&&prop.Body.isKinematic&&!prop.AwaitingCommit&&s4WorldProps!=null&&
                        s4WorldProps.Props.Any(p=>p.Id==propId&&p.Stage==S4WorldPropStage.Idle);
                    environment=actualOtherCollider.attachedRigidbody==null||nonPlayerActor||staticProp;
                }
            }
            string pair=other!=null?string.Join(":",new[]{live.Id,other.Id}.OrderBy(id=>id).Select(id=>id.ToString("N"))):
                pedestrian!=null?live.Id.ToString("N")+":body:"+pedestrian.Body.ToString("N")+":"+pedestrian.Avatar.ToString(CultureInfo.InvariantCulture):
                live.Id.ToString("N")+":contact:"+sample.ContactSequence.ToString(CultureInfo.InvariantCulture);
            Guid id=S1InventoryCatalog.DeterministicId(s4VehicleEpoch,"s4-contact:"+sample.FixedTime.ToString("R",CultureInfo.InvariantCulture)+":"+pair);
            if(s4PendingVehicleContacts.ContainsKey(id))return; // Оба hull callbacks одной пары — один event.
            if(s4PendingVehicleContacts.Count>=1024||s4PendingVehicleContacts.Values.Count(c=>c.First.Vehicle==live.Id||c.Second?.Vehicle==live.Id)>=64||
                other!=null&&s4PendingVehicleContacts.Values.Count(c=>c.First.Vehicle==other.Id||c.Second?.Vehicle==other.Id)>=64)
            {QuarantineS4VehicleCollision();throw new InvalidOperationException("S4_COLLISION_BACKLOG");}
            var first=CaptureS4ContactVehicle(live);var second=other==null?null:CaptureS4ContactVehicle(other);
            if(other!=null&&other.Id.CompareTo(live.Id)<0){var swap=first;first=second;second=swap;}
            var contact=new S4CollisionContact(id,worldId,s4WorldBoot,s4WorldCoordinator,sample,first,second,pedestrian,environment,nonPlayerActor,checked(++s4VehicleImpactSequence));
            if(!double.IsFinite(contact.Joules))throw new InvalidOperationException("S4_COLLISION_ENERGY");
            // Static support below this vehicle's existing damage threshold has no injury,
            // property damage or cross-vehicle causality edge. Ordinary pose checkpoints
            // persist motion; freezing/releasing it here would create another Enter callback.
            if(other==null&&pedestrian==null&&environment&&!nonPlayerActor&&contact.Joules<=first.FreeJoules)return;
            if(live.Motor.TryCaptureTrustedSample(out var fresh))((IS4VehiclePhysicsAuthority)this).PublishPhysics(fresh);
            if(other!=null&&other.Motor.TryCaptureTrustedSample(out var otherFresh))((IS4VehiclePhysicsAuthority)this).PublishPhysics(otherFresh);
            s4PendingVehicleContacts.Add(id,contact);s4LiveVehicles[first.Vehicle].Collisions.Add(contact);live.Frozen=true;if(other!=null)other.Frozen=true;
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
