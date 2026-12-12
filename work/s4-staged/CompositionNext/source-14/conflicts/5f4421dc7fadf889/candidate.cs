using System;
using System.Collections.Generic;
using System.Linq;
using DevGame.World.Server;
using UnityEngine;
using Newtonsoft.Json;

namespace DevGame.S1.Server
{
    public enum S4ZoneIntentKind { Detector,ThrowBolt,PickupArtifact,MountArtifact,EquipBelt,UseRadiationMedicine,UsePsiMedicine,RechargeBattery,EquipProtection }
    public sealed class S4ZoneIntent
    {
        // Никаких client position, protection, radiation, BodyId, field generation.
        public Guid RequestId,ItemUid,ParentUid,OffhandUid;
        public S4ZoneIntentKind Kind;
        public bool Enabled,BoltOffhand;
        public int ActiveIndex;
        public Vector3 Aim;
    }
    public sealed class S4ZoneActor
    {
        public Guid ServerId,AdmissionId;
        public string Space;
        public bool CurrentAdmission,InputAllowed;
        public ExpeditionState Character;
        public long CharacterVersion;
        public Vector3 Position,Eye;
        public S2Environment Environment;
        public bool PoweredChargerInReach;
        public float RadiationPerSecond,PsiPerSecond;
        public bool PsiSource;
    }
    // Единственная trusted граница. Capture идёт из текущей Session/Avatar и server geometry, не из RPC.
    public interface IS4ZoneAuthority { S4ZoneActor Capture(Guid characterId); }
    public sealed class S4ZoneIntentProposal
    {
        public Guid OperationId,AdmissionId,BodyId;
        public long ExpectedCharacterVersion;
        public S4ZoneState Zone;
        public ExpeditionState Character;
        public WorldResourceMutation LegacyResourceMutation;
        public string Receipt;
    }
    public sealed class S4ZoneWorldFrame
    {
        public long StartMilliseconds,EndMilliseconds,TickSequence;
        public S4ZoneState Zone;
        public List<S4EventHarmWindow> Events;
        public List<S4AnomalyHarmWindow> Anomalies;
    }
    public sealed class S4ZoneBodyProposal
    {
        public Guid OperationId,AdmissionId,BodyId;
        public long ExpectedCharacterVersion;
        public S4ZoneState Zone;
        public ExpeditionState Character;
        public float WarningDistance;
        public S4ZoneBodyStep Presentation;
    }
    public sealed class S4ZoneServerBridge
    {
        readonly IS4ZoneAuthority authority;
        readonly S4ShelterQuery shelters;
        readonly Func<string,Vector3,float,bool> geometryReady;
        readonly Func<string,PhysicsScene> physicsScene;
        readonly int opaqueLayers;
        public S4ZoneServerBridge(IS4ZoneAuthority authority,S4ShelterQuery shelters,Func<string,Vector3,float,bool> geometryReady,Func<string,PhysicsScene> physicsScene,int opaqueLayers)
        {this.authority=authority??throw new ArgumentNullException(nameof(authority));this.shelters=shelters??throw new ArgumentNullException(nameof(shelters));this.geometryReady=geometryReady??throw new ArgumentNullException(nameof(geometryReady));this.physicsScene=physicsScene??throw new ArgumentNullException(nameof(physicsScene));if(opaqueLayers==0)throw new ArgumentException("S4_ZONE_COLLISION_LAYERS");this.opaqueLayers=opaqueLayers;}
        // Admission фиксируется в одной realm-транзакции с уже проверенным body; reconnect не обновляет WarnedEvent.
        public S4ZoneState Admit(S4ZoneState current,Guid actorId)
        {
            current.Validate();var actor=Capture(current,actorId,false);var z=current.Copy();var b=S4ZoneArtifactRules.Body(z,actor.Character);b.LastTickMilliseconds=z.RunningMilliseconds;
            if(z.Active!=null&&b.WarnedEvent!=z.Active.EventId){b.WarnedEvent=z.Active.EventId;b.EventAdmissionWarningEnds=checked(z.RunningMilliseconds+z.LiveSettings.WarningMilliseconds);}z.Validate();return z;
        }
        public S4ZoneIntentProposal Intent(S4ZoneState current,Guid actorId,S4ZoneIntent request)
        {
            current.Validate();if(request==null||request.RequestId==Guid.Empty||!Enum.IsDefined(typeof(S4ZoneIntentKind),request.Kind))throw new ArgumentException("S4_ZONE_INTENT");var actor=Capture(current,actorId);if(!actor.InputAllowed)throw new InvalidOperationException("S4_ZONE_INPUT_BLOCKED");S4ZoneArtifactRules.RequireConscious(actor.Character);
            Guid operation=Operation(current.ServerId,actorId,request.RequestId);
            var result=new S4ZoneIntentProposal{OperationId=operation,AdmissionId=actor.AdmissionId,BodyId=actor.Character.BodyId,ExpectedCharacterVersion=actor.CharacterVersion,Zone=current.Copy(),Character=actor.Character.Copy(),Receipt=JsonConvert.SerializeObject(new {version=1,kind="s4-zone-intent",actor=actorId,request.RequestId,payload=Payload(request)})};
            switch(request.Kind)
            {
                case S4ZoneIntentKind.Detector:result.Zone=S4ZoneArtifactRules.Detector(result.Zone,result.Character,request.Enabled,request.BoltOffhand,request.OffhandUid);break;
                case S4ZoneIntentKind.ThrowBolt:
                    var body=S4ZoneArtifactRules.Body(result.Zone,result.Character);if(body.DetectorActive&&!body.BoltOffhand)throw new InvalidOperationException("S4_BOLT_OFFHAND_BUSY");
                    if(!body.DetectorActive&&result.Character.HandsId!=Guid.Empty)throw new InvalidOperationException("S4_BOLT_NEEDS_FREE_HAND");
                    if(!Finite(request.Aim)||request.Aim.sqrMagnitude<.9f||request.Aim.sqrMagnitude>1.1f||result.Zone.Bolts.Count>=128)throw new InvalidOperationException("S4_BOLT_DIRECTION_OR_BUDGET");
                    Vector3 aim=request.Aim.normalized;Vector3 origin=actor.Eye+aim*.25f;if(!geometryReady(actor.Space,actor.Eye,1)||S4PhysicsQuery.Linecast(physicsScene(actor.Space),actor.Eye,origin,out _,opaqueLayers))throw new InvalidOperationException("S4_BOLT_ORIGIN_BLOCKED");
                    result.Zone.Bolts.Add(new S4ZoneBolt{Space=actor.Space,OperationId=operation,BodyId=result.Character.BodyId,Position=Point(origin),Velocity=Point(aim*16)});break;
                case S4ZoneIntentKind.PickupArtifact:
                    if(actor.Space!=S4InterestIndex.Surface)throw new InvalidOperationException("S4_FIELD_NOT_IN_ACTOR_SPACE");
                    var source=current.Fields.SelectMany(f=>f.Items).SingleOrDefault(i=>i.Item.Id==request.ItemUid)??throw new InvalidOperationException("S4_FIELD_ITEM_GONE");
                    var pickup=S4ZoneArtifactRules.Pickup(current,result.Character,request.ItemUid,Point(actor.Position),Visible(actor.Space,actor.Eye,Vector(source.Position)));result.Zone=pickup.Zone;result.Character=pickup.Character;
                    if(!string.IsNullOrEmpty(pickup.LegacyClaimKey))result.LegacyResourceMutation=WorldResourceMutation.Claim(pickup.LegacyClaimKey,pickup.LegacyClaimGeneration,pickup.LegacyClaimUid);break;
                case S4ZoneIntentKind.MountArtifact:result.Character=S4ZoneArtifactRules.Mount(result.Character,request.ItemUid,request.ParentUid,request.ActiveIndex);break;
                case S4ZoneIntentKind.EquipBelt:result.Character=S4ZoneArtifactRules.EquipBelt(result.Character,request.ItemUid,request.Enabled);break;
                case S4ZoneIntentKind.EquipProtection:result.Character=S4ZoneArtifactRules.EquipProtection(result.Character,request.ItemUid,request.Enabled);break;
                case S4ZoneIntentKind.UseRadiationMedicine:case S4ZoneIntentKind.UsePsiMedicine:
                    var medicine=S4ZoneArtifactRules.Medicine(current,result.Character,request.ItemUid,request.Kind==S4ZoneIntentKind.UsePsiMedicine);result.Zone=medicine.Zone;result.Character=medicine.Character;break;
                case S4ZoneIntentKind.RechargeBattery:result.Zone=S4ZoneArtifactRules.BeginBatteryRecharge(current,result.Character,request.ItemUid,Point(actor.Position),actor.PoweredChargerInReach);break;
                default:throw new ArgumentOutOfRangeException(nameof(request.Kind));
            }
            result.Zone.Validate();result.Character.Validate();return result;
        }
        // Один running clock; bounded phase history позволяет догнать temporarily busy body не более10с.
        public S4ZoneWorldFrame AdvanceWorld(S4ZoneState current,long runningMilliseconds,long unixSeconds,long sequence,IReadOnlyCollection<Guid> simulatedPlayers)
        {
            current.Validate();var z=current.Copy();var triggers=new HashSet<string>();
            foreach(var id in simulatedPlayers)
            {
                var actor=Capture(z,id,false);if(actor.Space!=S4InterestIndex.Surface||actor.Character.Vitals.Life==S2LifeState.Dead)continue;
                foreach(var a in z.Anomalies)if(a.Phase==S4AnomalyPhase.Rest&&Vector3.Distance(actor.Position,Vector(a.Center))<=a.TriggerRadius&&Visible(actor.Space,actor.Eye,Vector(a.Center)))triggers.Add(a.Id);
            }
            z=S4ZoneSimulation.Trigger(z,triggers);var events=S4ZoneEventRules.Advance(z,runningMilliseconds,unixSeconds,sequence);var anomalies=S4ZoneSimulation.AdvanceAnomalies(z,events.State);
            // Снаряд двигается реально во времени; это не мгновенный trace будущей дуги.
            StepBolts(anomalies.State,(runningMilliseconds-current.RunningMilliseconds)/1000f);
            foreach(var window in events.HarmWindows)
            {var tail=anomalies.State.RecentEvents.LastOrDefault(w=>w.EventId==window.EventId);if(tail!=null&&tail.EndMilliseconds==window.StartMilliseconds)tail.EndMilliseconds=window.EndMilliseconds;else anomalies.State.RecentEvents.Add(window);}
            foreach(var window in anomalies.Harm)
            {var tail=anomalies.State.RecentAnomalies.LastOrDefault(w=>w.AnomalyId==window.AnomalyId);if(tail!=null&&tail.EndMilliseconds==window.StartMilliseconds)tail.EndMilliseconds=window.EndMilliseconds;else anomalies.State.RecentAnomalies.Add(window);}
            anomalies.State.Validate();return new S4ZoneWorldFrame{StartMilliseconds=current.RunningMilliseconds,EndMilliseconds=runningMilliseconds,TickSequence=sequence,Zone=anomalies.State,Events=events.HarmWindows,Anomalies=anomalies.Harm};
        }
        public S4ZoneBodyProposal Body(S4ZoneState current,S4ZoneWorldFrame frame,Guid actorId)
        {
            current.Validate();if(frame==null||frame.Zone.ServerId!=current.ServerId||frame.TickSequence!=current.TickSequence||frame.EndMilliseconds!=current.RunningMilliseconds)throw new InvalidOperationException("S4_ZONE_FRAME_FENCE");var actor=Capture(current,actorId,false);var z=current.Copy();var body=S4ZoneArtifactRules.Body(z,actor.Character);
            if(body.LastTickMilliseconds==current.RunningMilliseconds)throw new InvalidOperationException("S4_ZONE_BODY_ALREADY_STEPPED");if(body.LastTickMilliseconds<frame.EndMilliseconds-10000)throw new InvalidOperationException("S4_ZONE_BODY_FRAME_GAP");
            float dt=(frame.EndMilliseconds-body.LastTickMilliseconds)/1000f;long bodyStart=body.LastTickMilliseconds;var exposure=new S4ZoneExposure{RadiationPerSecond=actor.RadiationPerSecond,PsiPerSecond=actor.PsiPerSecond,PsiSource=actor.PsiSource};
            foreach(var w in z.RecentAnomalies.Where(w=>actor.Space==S4InterestIndex.Surface&&w.EndMilliseconds>bodyStart))
            {
<<<<<<< work/s4-staged/CompositionNext/source-14/conflicts/5f4421dc7fadf889/ours.cs
                var a=z.Anomalies.Single(x=>x.Id==w.AnomalyId);if(Vector3.Distance(actor.Position,Vector(a.Center))>a.DamageRadius||!Visible(actor.Eye,Vector(a.Center)))continue;
                float seconds=(w.EndMilliseconds-Math.Max(bodyStart,w.StartMilliseconds))/1000f;exposure.DirectDamagePerSecond+=S4ZoneSimulation.DamagePerSecond(a.Family,z.LiveSettings)*seconds/dt;
=======
                var a=z.Anomalies.Single(x=>x.Id==w.AnomalyId);if(Vector3.Distance(actor.Position,Vector(a.Center))>a.DamageRadius||!Visible(actor.Space,actor.Eye,Vector(a.Center)))continue;
                float seconds=(w.EndMilliseconds-Math.Max(bodyStart,w.StartMilliseconds))/1000f;exposure.DirectDamagePerSecond+=S4ZoneSimulation.DamagePerSecond(a.Family)*seconds/dt;
>>>>>>> work/s4-staged/CompositionNext/source-14/conflicts/5f4421dc7fadf889/theirs.cs
            }
            foreach(var w in z.RecentEvents.Where(w=>w.EndMilliseconds>bodyStart))
            {
                float harmful=(w.EndMilliseconds-Math.Max(bodyStart,w.StartMilliseconds))/1000f;
                if(body.WarnedEvent!=w.EventId){body.WarnedEvent=w.EventId;body.EventAdmissionWarningEnds=checked(frame.StartMilliseconds+z.LiveSettings.WarningMilliseconds);}
                float exposed=0;if(frame.EndMilliseconds>body.EventAdmissionWarningEnds)
                {var shelter=shelters.Sample(actor.Space,actor.Eye);if(!shelter.GeometryReady)throw new InvalidOperationException("S4_ZONE_SHELTER_GEOMETRY_UNKNOWN");if(!shelter.Protected)exposed=(Math.Max(0,w.EndMilliseconds-Math.Max(bodyStart,Math.Max(w.StartMilliseconds,body.EventAdmissionWarningEnds))))/1000f;}
                if(w.Kind==S4ZoneEventKind.Emission){exposure.EmissionHarmSeconds+=harmful;exposure.EmissionExposedSeconds+=exposed;}else{exposure.PsiStormHarmSeconds+=harmful;exposure.PsiStormExposedSeconds+=exposed;}
            }
            // Игрок, видевший warning, не получает новую льготу при переходе warning→harm.
            if(z.Active?.Phase==S4ZoneEventPhase.Warning&&body.WarnedEvent!=z.Active.EventId){body.WarnedEvent=z.Active.EventId;body.EventAdmissionWarningEnds=z.Active.PhaseEndsMilliseconds;}
            var prepared=S4ZoneSimulation.PrepareBody(z,actor.Character,actor.Environment,exposure,Point(actor.Position),actor.PoweredChargerInReach);
            // Единственный физиологический tick вместо прежнего вызова StepSurvival.
            var next=S2Rules.ProposeTick(prepared.Character,dt,prepared.Environment);next.X=actor.Position.x;next.Y=actor.Position.y;next.Z=actor.Position.z;
            if(prepared.DirectDamage>0&&next.Vitals.Life!=S2LifeState.Dead)next=S2Rules.ProposeDamage(next,S2BodyPart.Chest,Math.Min(500,prepared.DirectDamage));
            return new S4ZoneBodyProposal{OperationId=S1InventoryCatalog.DeterministicId(current.ServerId,"s4-zone-body:"+next.BodyId.ToString("N")+":"+current.TickSequence),AdmissionId=actor.AdmissionId,BodyId=next.BodyId,ExpectedCharacterVersion=actor.CharacterVersion,Zone=prepared.Zone,Character=next,WarningDistance=actor.Space==S4InterestIndex.Surface?S4ZoneSimulation.WarningDistance(prepared.Zone,Point(actor.Position)):-1,Presentation=prepared};
        }
        // Только actor-private projection; никогда не отправлять клиенту весь Zone/Artifacts/hidden source positions.
        public S4ZonePublicFrame Projection(S4ZoneState current,Guid actorId,S4ZoneBodyStep lastStep)
        {
            current.Validate();var actor=Capture(current,actorId);var frame=new S4ZonePublicFrame{ServerId=current.ServerId,AdmissionId=actor.AdmissionId,TickSequence=current.TickSequence,RunningMilliseconds=current.RunningMilliseconds,WarningDistance=actor.Space==S4InterestIndex.Surface?S4ZoneSimulation.WarningDistance(current,Point(actor.Position)):-1,Radiation=actor.Character.Vitals.Radiation,Psi=actor.Character.Vitals.Psi,Symptoms=Math.Max(actor.Character.Vitals.Radiation,actor.Character.Vitals.Psi)>=25,Impairment=Math.Max(actor.Character.Vitals.Radiation,actor.Character.Vitals.Psi)>=50,ActionMultiplier=Math.Max(actor.Character.Vitals.Radiation,actor.Character.Vitals.Psi)>=50?.85f:1,DetectorWorking=lastStep!=null&&lastStep.DetectorWorking};
            if(current.Bodies.TryGetValue(actor.Character.BodyId,out var warningBody))frame.PersonalWarningEndsMilliseconds=warningBody.EventAdmissionWarningEnds;
            if(current.Active!=null){frame.EventId=current.Active.EventId;frame.EventKind=current.Active.Kind;frame.EventPhase=current.Active.Phase;frame.EventPhaseEndsMilliseconds=current.Active.PhaseEndsMilliseconds;}
            foreach(var anomaly in current.Anomalies)if(actor.Space==S4InterestIndex.Surface&&Vector3.Distance(actor.Position,Vector(anomaly.Center))<=60)frame.Anomalies.Add(new S4AnomalyVisualFrame{Id=anomaly.Id,Family=anomaly.Family,Phase=anomaly.Phase,Position=anomaly.Center.Copy(),PhaseEndsMilliseconds=anomaly.PhaseEndsMilliseconds});
            foreach(var field in current.Fields.Where(f=>actor.Space==S4InterestIndex.Surface))foreach(var item in field.Items)
            {
<<<<<<< work/s4-staged/CompositionNext/source-14/conflicts/5f4421dc7fadf889/ours.cs
                float distance=Vector3.Distance(actor.Position,Vector(item.Position));if(frame.DetectorWorking&&distance<=current.LiveSettings.DetectorMeters)frame.DetectorSignals.Add(new S4DetectorSignal{ItemUid=item.Item.Id,DistanceMeters=distance});
                if(item.Revealed&&distance<=current.LiveSettings.DetectorMeters&&Visible(actor.Eye,Vector(item.Position)))frame.PhysicalArtifacts.Add(new S4RevealedArtifactFrame{ItemUid=item.Item.Id,Position=item.Position.Copy()});
=======
                float distance=Vector3.Distance(actor.Position,Vector(item.Position));if(frame.DetectorWorking&&distance<=30)frame.DetectorSignals.Add(new S4DetectorSignal{ItemUid=item.Item.Id,DistanceMeters=distance});
                if(item.Revealed&&distance<=30&&Visible(actor.Space,actor.Eye,Vector(item.Position)))frame.PhysicalArtifacts.Add(new S4RevealedArtifactFrame{ItemUid=item.Item.Id,Position=item.Position.Copy()});
>>>>>>> work/s4-staged/CompositionNext/source-14/conflicts/5f4421dc7fadf889/theirs.cs
            }
            return frame;
        }
        void StepBolts(S4ZoneState z,float seconds)
        {
            foreach(var bolt in z.Bolts.ToArray())
            {
                float left=Math.Min(seconds,bolt.RemainingSeconds);bool stopped=false;
                while(left>0&&!stopped)
                {
                    float dt=Math.Min(.05f,left);left-=dt;Vector3 from=Vector(bolt.Position),velocity=Vector(bolt.Velocity);Vector3 to=from+velocity*dt+Vector3.down*(4.905f*dt*dt);velocity+=Vector3.down*(9.81f*dt);
                    if(!geometryReady(bolt.Space,from,Vector3.Distance(from,to)+.2f))throw new InvalidOperationException("S4_BOLT_GEOMETRY_UNKNOWN");
                    Vector3 delta=to-from;float maximum=delta.magnitude;if(physicsScene(bolt.Space).Raycast(from,delta.normalized,out var hit,maximum,opaqueLayers,QueryTriggerInteraction.Ignore)){maximum=hit.distance;stopped=true;}
                    S4Anomaly target=null;float first=maximum;
                    foreach(var a in z.Anomalies){if(bolt.Space!=S4InterestIndex.Surface||a.Phase!=S4AnomalyPhase.Rest)continue;float along=SegmentSphere(from,delta.normalized,maximum,Vector(a.Center),a.TriggerRadius);if(along>=0&&along<=first){target=a;first=along;}}
                    if(target!=null){var triggered=S4ZoneSimulation.Trigger(z,new[]{target.Id});z.Anomalies=triggered.Anomalies;stopped=true;}
                    bolt.Position=Point(stopped?from+delta.normalized*first:to);bolt.Velocity=Point(velocity);bolt.RemainingSeconds=Math.Max(0,bolt.RemainingSeconds-dt);
                }
                if(stopped||bolt.RemainingSeconds<=0)z.Bolts.Remove(bolt);
            }
        }
        public static Guid Operation(Guid world,Guid actor,Guid request)
        {if(world==Guid.Empty||actor==Guid.Empty||request==Guid.Empty)throw new ArgumentException("S4_ZONE_OPERATION_ID");return S1InventoryCatalog.DeterministicId(world,"s4-zone-intent:"+actor.ToString("N")+":"+request.ToString("N"));}
        // Root сравнивает эту каноническую строку с terminal receipt ДО исполнения/текущих mutable проверок.
        public static string Payload(S4ZoneIntent r)=>JsonConvert.SerializeObject(new {kind=(int)r.Kind,item=r.ItemUid,parent=r.ParentUid,offhand=r.OffhandUid,enabled=r.Enabled,bolt=r.BoltOffhand,index=r.ActiveIndex,aim=new[]{r.Aim.x,r.Aim.y,r.Aim.z}});
        S4ZoneActor Capture(S4ZoneState zone,Guid actorId,bool requireAdmission=true)
        {
            var a=authority.Capture(actorId);if(a==null||requireAdmission&&!a.CurrentAdmission||a.ServerId!=zone.ServerId||a.AdmissionId==Guid.Empty||a.Character==null||a.Character.CharacterId!=actorId||a.Character.BodyId==Guid.Empty||a.CharacterVersion<0||(a.Space!=S4InterestIndex.Surface&&!S4WorldBootstrap.TryRoom(a.Space,out _))||!Finite(a.Position)||!Finite(a.Eye))throw new InvalidOperationException("S4_ZONE_AUTHORITY_FENCE");a.Character.Validate();return a;
        }
        bool Visible(string space,Vector3 from,Vector3 to)
        {if(!geometryReady(space,from,Vector3.Distance(from,to)+.2f))throw new InvalidOperationException("S4_ZONE_GEOMETRY_UNKNOWN");return !S4PhysicsQuery.Linecast(physicsScene(space),from,to,out _,opaqueLayers);}
        static float SegmentSphere(Vector3 origin,Vector3 direction,float max,Vector3 center,float radius)
        {Vector3 oc=origin-center;float c=Vector3.Dot(oc,oc)-radius*radius;if(c<=0)return 0;float b=Vector3.Dot(oc,direction),d=b*b-c;if(d<0)return -1;float t=-b-Mathf.Sqrt(d);return t>=0&&t<=max?t:-1;}
        static bool Finite(Vector3 p)=>!float.IsNaN(p.x)&&!float.IsNaN(p.y)&&!float.IsNaN(p.z)&&!float.IsInfinity(p.x)&&!float.IsInfinity(p.y)&&!float.IsInfinity(p.z);
        public static S4ZonePoint Point(Vector3 p)=>new S4ZonePoint{X=p.x,Y=p.y,Z=p.z};
        public static Vector3 Vector(S4ZonePoint p)=>new Vector3(p.X,p.Y,p.Z);
    }
}
